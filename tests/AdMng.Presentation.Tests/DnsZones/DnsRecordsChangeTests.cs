using System.Globalization;
using AdMng.Core.DnsZones;
using AdMng.Core.Ldap;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Localization;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>
/// Add, change and delete of the records tabs (docs/dev/n2-dns-writes.md 6), over the real planner and executor and the
/// fake directory: the commands and why they are off, the preview, the typed confirmation, the read after the change.
/// </summary>
public sealed class DnsRecordsChangeTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static string NodeDn(string zoneDn, string name) => DistinguishedName.Parse(zoneDn).Child("DC", name).ToString();

    private static List<byte[]> Records(DnsHarness harness, string nodeDn) =>
        harness.Session.Snapshot(nodeDn) is { } node && node.TryGet("dnsRecord", out var values) ? [.. values.Cast<byte[]>()] : [];

    private static DnsRecordRowViewModel Row(DnsRecordsDocumentViewModel document, string name, DnsRecordType? type = null) =>
        document.Rows.Single(row => row.Name == name && (type is null || row.Type == type));

    private static async Task<(DnsHarness Harness, DnsRecordsDocumentViewModel Document)> ForwardAsync()
    {
        var harness = await DnsHarness.CreateAsync();
        return (harness, await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test"));
    }

    [Fact]
    public async Task TheCommands_SayWhyTheyAreOff()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        Assert.Null(document.AddRecordDisabledReason);
        Assert.True(document.AddRecordCommand.CanExecute(null));
        Assert.Equal("Select a record.", document.ChangeRecordDisabledReason);
        Assert.Equal("Select a record.", document.DeleteRecordDisabledReason);
        Assert.False(document.ChangeRecordCommand.CanExecute(null));
        var changed = new List<string?>();
        document.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        document.SelectedRow = Row(document, "poczta", DnsRecordType.A);

        Assert.Null(document.ChangeRecordDisabledReason);
        Assert.Null(document.DeleteRecordDisabledReason);
        Assert.True(document.ChangeRecordCommand.CanExecute(null));
        Assert.True(document.DeleteRecordCommand.CanExecute(null));
        Assert.Contains(nameof(document.ChangeRecordDisabledReason), changed);

        document.SelectedRow = Row(document, "stary-serwer");
        Assert.Equal("This record is deleted.", document.ChangeRecordDisabledReason);
        Assert.False(document.DeleteRecordCommand.CanExecute(null));

        document.SelectedRow = Row(document, "@", DnsRecordType.NS);
        Assert.Equal("Records of type NS cannot be changed or deleted here.", document.DeleteRecordDisabledReason);
        Assert.False(document.ChangeRecordCommand.CanExecute(null));
    }

    [Fact]
    public async Task ARecordThatCannotBeWrittenBackExactly_CanOnlyBeDeleted()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Builder.AddDnsNode(harness.Sample.ForwardZone, "surowy", [FakeDnsData.Txt("a\u0001b")]);
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");

        document.SelectedRow = Row(document, "surowy");

        Assert.Equal("This record cannot be written back exactly. Delete it and add it again.", document.ChangeRecordDisabledReason);
        Assert.False(document.ChangeRecordCommand.CanExecute(null));
        Assert.True(document.DeleteRecordCommand.CanExecute(null));
    }

    [Fact]
    public async Task ZonesThatCannotBeEdited_AndSearches_HaveTheirOwnReasons()
    {
        var harness = await DnsHarness.CreateAsync();
        using var hints = await harness.OpenZoneAsync(harness.Sample.RootHintsZone, "RootDNSServers");
        Assert.Equal(
            "Records can be changed only in a forward or reverse primary zone stored in Active Directory.", hints.AddRecordDisabledReason);
        hints.SelectedRow = hints.Rows.First(row => row.Type == DnsRecordType.A);
        Assert.Equal(hints.AddRecordDisabledReason, hints.DeleteRecordDisabledReason);

        using var search = await harness.OpenRecordsAsync(DnsRecordsRequest.ForSearch(new DnsSearchQuery { Text = "poczta" }));
        Assert.Equal("To add a record, open the records of its zone.", search.AddRecordDisabledReason);
        search.SelectedRow = search.Rows.First(row => row.Name == "poczta" && row.Type == DnsRecordType.A);
        Assert.Null(search.ChangeRecordDisabledReason);
        Assert.Null(search.DeleteRecordDisabledReason);
    }

    [Fact]
    public async Task WhileTheTabIsRead_AndWithoutAConnection_NothingCanBeChanged()
    {
        var harness = await DnsHarness.CreateAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = operation => operation.DistinguishedName.Equals(harness.Sample.ForwardZone, StringComparison.OrdinalIgnoreCase)
            && operation.Kind == FakeOperationKind.Search ? gate.Task : Task.CompletedTask;
        using var document = harness.Factory.CreateRecords(DnsRecordsRequest.ForZone(harness.Sample.ForwardZone, "contoso.test"));

        var loading = document.LoadAsync();

        Assert.True(document.IsLoading);
        Assert.Equal("Wait until the records are read.", document.AddRecordDisabledReason);
        Assert.False(document.AddRecordCommand.CanExecute(null));
        gate.SetResult();
        await loading;
        Assert.Null(document.AddRecordDisabledReason);

        await harness.B2.Sessions.DisconnectAsync();

        Assert.Equal(harness.B2.Localizer[L.Errors.NotConnected], document.AddRecordDisabledReason);
        Assert.False(document.AddRecordCommand.CanExecute(null));
        Assert.False(document.ChangeRecordCommand.CanExecute(null));
        Assert.False(document.DeleteRecordCommand.CanExecute(null));
    }

    [Fact]
    public async Task AddingARecord_PreviewsRunsAndReadsTheTabAgain()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        var published = new List<DirectoryChange>();
        harness.B2.Changes.Changed += (_, e) => published.AddRange(e.Changes);
        string? proposed = null;
        harness.Dialogs.FillEditor = editor =>
        {
            proposed = editor.TtlText;
            editor.Name = "sklep";
            editor.AddressText = "192.0.2.60";
        };

        await document.AddRecordCommand.ExecuteAsync(null);

        Assert.Equal("3600", proposed);
        var preview = Assert.Single(harness.Dialogs.Previews);
        Assert.Equal("Add DNS record sklep.contoso.test (A)", preview.Title);
        Assert.Contains("The change is written to dc01.contoso.test.", preview.Notes);
        Assert.Equal(3, preview.Notes.Count);
        Assert.Equal(
            [("A record", string.Empty, "192.0.2.60 · TTL 3600 s · static"), ("Name", string.Empty, "new name")],
            preview.Rows.Select(row => (row.Attribute, row.Before, row.After)));
        Assert.Contains("your account", preview.Rows[0].IssueText, StringComparison.Ordinal);
        Assert.Contains("Add-DnsServerResourceRecordA", preview.PowerShell, StringComparison.Ordinal);
        Assert.True(preview.CouldExecute);
        Assert.False(preview.ExecutesByEnter);
        Assert.Empty(harness.B2.Dialogs.TypedConfirmations);

        var node = NodeDn(harness.Sample.ForwardZone, "sklep");
        Assert.Equal("192.0.2.60", DnsRecordParser.Parse(Assert.Single(Records(harness, node))).Data.Text);
        Assert.Equal(DirectoryChangeKind.Created, Assert.Single(published).Kind);
        Assert.Equal(("sklep", "192.0.2.60"), (document.SelectedRow?.Name, document.SelectedRow?.DataText));
        Assert.False(document.IsChanging);
        Assert.True(document.AddRecordCommand.CanExecute(null));
        Assert.Contains(harness.B2.AuditLog.Entries, entry => entry.Attribute == "dnsRecord");
    }

    [Fact]
    public async Task ChangingARecord_ShowsBeforeAndAfter_AndWarns()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        document.SelectedRow = Row(document, "waw-pc001");
        harness.Dialogs.FillEditor = editor => editor.AddressText = "192.0.2.99";

        await document.ChangeRecordCommand.ExecuteAsync(null);

        var preview = Assert.Single(harness.Dialogs.Previews);
        Assert.Equal("Change DNS record waw-pc001.contoso.test (A)", preview.Title);
        Assert.False(preview.ExecutesByEnter);
        var row = Assert.Single(preview.Rows);
        Assert.Equal("A record", row.Attribute);
        Assert.StartsWith("192.0.2.21 · TTL 1200 s · dynamic, ", row.Before, StringComparison.Ordinal);
        Assert.Equal("192.0.2.99 · TTL 1200 s · static", row.After);
        Assert.Equal(RowSeverity.Warning, row.Severity);
        Assert.Contains("register it again", row.IssueText, StringComparison.Ordinal);
        Assert.Contains("becomes static", row.IssueText, StringComparison.Ordinal);
        Assert.Equal("192.0.2.99", DnsRecordParser.Parse(Assert.Single(Records(harness, NodeDn(harness.Sample.ForwardZone, "waw-pc001")))).Data.Text);
        Assert.Equal("192.0.2.99", document.SelectedRow?.DataText);
    }

    [Fact]
    public async Task OfSeveralRecordsOfOneType_TheAddedOrChangedOneIsSelected()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Builder.AddDnsNode(harness.Sample.ForwardZone, "serwery", [FakeDnsData.A("192.0.2.1"), FakeDnsData.A("192.0.2.2")]);
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");
        document.SelectedRow = document.Rows.Single(row => row.Name == "serwery" && row.DataText == "192.0.2.2");
        harness.Dialogs.FillEditor = editor => editor.AddressText = "192.0.2.3";

        await document.ChangeRecordCommand.ExecuteAsync(null);

        Assert.Equal(("serwery", "192.0.2.3"), (document.SelectedRow?.Name, document.SelectedRow?.DataText));

        harness.Dialogs.FillEditor = editor =>
        {
            editor.Name = "serwery";
            editor.AddressText = "192.0.2.4";
        };

        await document.AddRecordCommand.ExecuteAsync(null);

        Assert.Equal(("serwery", "192.0.2.4"), (document.SelectedRow?.Name, document.SelectedRow?.DataText));
    }

    [Fact]
    public async Task AfterAnUndoneChange_TheOldRecordIsSelected()
    {
        var harness = await DnsHarness.CreateAsync();
        harness.Builder.AddDnsNode(harness.Sample.ForwardZone, "serwery", [FakeDnsData.A("192.0.2.1"), FakeDnsData.A("192.0.2.2")]);
        using var document = await harness.OpenZoneAsync(harness.Sample.ForwardZone, "contoso.test");
        document.SelectedRow = document.Rows.Single(row => row.Name == "serwery" && row.DataText == "192.0.2.2");
        harness.Dialogs.UndoAfterExecute = true;
        harness.Dialogs.FillEditor = editor => editor.AddressText = "192.0.2.3";

        await document.ChangeRecordCommand.ExecuteAsync(null);

        Assert.Equal(("serwery", "192.0.2.2"), (document.SelectedRow?.Name, document.SelectedRow?.DataText));
    }

    [Fact]
    public async Task DeletingARecord_AsksForItsName()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        var node = NodeDn(harness.Sample.ForwardZone, "waw-pc002");
        document.SelectedRow = Row(document, "waw-pc002");

        harness.B2.Dialogs.TypedConfirmAnswers.Enqueue(false);
        await document.DeleteRecordCommand.ExecuteAsync(null);

        var (_, message, expected) = Assert.Single(harness.B2.Dialogs.TypedConfirmations);
        Assert.Equal("waw-pc002.contoso.test", expected);
        Assert.Contains("(domain contoso.test)", message, StringComparison.Ordinal);
        Assert.Contains("Type \"waw-pc002.contoso.test\" to confirm.", message, StringComparison.Ordinal);
        Assert.Empty(harness.Session.Writes);
        Assert.Empty(harness.Dialogs.Editors);

        harness.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await document.DeleteRecordCommand.ExecuteAsync(null);

        var preview = harness.Dialogs.Previews[1];
        Assert.Equal("Delete DNS record waw-pc002.contoso.test (A)", preview.Title);
        Assert.False(preview.ExecutesByEnter);
        Assert.Equal(["A record", "Name"], preview.Rows.Select(row => row.Attribute));
        Assert.Equal("in use", preview.Rows[1].Before);
        Assert.Equal((string.Empty, "deleted"), (preview.Rows[0].After, preview.Rows[1].After));
        Assert.Equal("TRUE", harness.Session.Snapshot(node)!.GetString("dNSTombstoned"));
        Assert.True(Row(document, "waw-pc002").IsDeleted);
        Assert.Null(document.SelectedRow);
    }

    [Fact]
    public async Task UndoingAnAddedRecord_AsksForTheNameToo()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        harness.Dialogs.UndoAfterExecute = true;
        harness.Dialogs.FillEditor = editor =>
        {
            editor.Name = "sklep";
            editor.AddressText = "192.0.2.60";
        };
        harness.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);

        await document.AddRecordCommand.ExecuteAsync(null);

        // Only the undo, which deletes, asks.
        var (_, message, expected) = Assert.Single(harness.B2.Dialogs.TypedConfirmations);
        Assert.Equal("sklep.contoso.test", expected);
        Assert.Contains("Type \"sklep.contoso.test\" to confirm.", message, StringComparison.Ordinal);
        var preview = Assert.Single(harness.Dialogs.Previews);
        Assert.Equal(
            [("A record", "192.0.2.60 · TTL 3600 s · static", string.Empty), ("Name", "in use", "deleted")],
            preview.UndoRows.Select(row => (row.Attribute, row.Before, row.After)));
        Assert.Equal("TRUE", harness.Session.Snapshot(NodeDn(harness.Sample.ForwardZone, "sklep"))!.GetString("dNSTombstoned"));
        Assert.Null(document.SelectedRow);
    }

    [Fact]
    public async Task AProtectedName_IsTypedForAChange_AndForItsUndo()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        document.SelectedRow = Row(document, "@", DnsRecordType.A);
        harness.Dialogs.UndoAfterExecute = true;
        harness.Dialogs.FillEditor = editor => editor.AddressText = "192.0.2.11";
        harness.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        harness.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);

        await document.ChangeRecordCommand.ExecuteAsync(null);

        Assert.Equal(["contoso.test", "contoso.test"], harness.B2.Dialogs.TypedConfirmations.Select(c => c.Expected));
        Assert.Contains("the zone itself", Assert.Single(harness.Dialogs.Previews).Rows[0].IssueText, StringComparison.Ordinal);
        Assert.Contains(
            Records(harness, NodeDn(harness.Sample.ForwardZone, "@")),
            value => DnsRecordParser.Parse(value).Data.Text == "192.0.2.10");
    }

    [Fact]
    public async Task AnError_IsShownInThePreview_AndNothingRuns()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        harness.Dialogs.FillEditor = editor =>
        {
            editor.Name = "dc01";
            editor.AddressText = "192.0.2.10";
        };
        var reads = harness.Session.Operations.Count;

        await document.AddRecordCommand.ExecuteAsync(null);

        var preview = Assert.Single(harness.Dialogs.Previews);
        Assert.False(preview.CouldExecute);
        Assert.Contains("already has this record", preview.Rows[0].IssueText, StringComparison.Ordinal);
        Assert.Empty(harness.Session.Writes);
        Assert.True(harness.Session.Operations.Count > reads);
        Assert.Equal(14, document.Rows.Count);
    }

    [Fact]
    public async Task AChangeMadeElsewhere_IsAConflict_AndTheTabIsReadAgain()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        var node = NodeDn(harness.Sample.ForwardZone, "waw-pc002");
        document.SelectedRow = Row(document, "waw-pc002");
        harness.Dialogs.FillEditor = editor => editor.AddressText = "192.0.2.98";
        harness.Dialogs.BeforeExecute = async _ => await harness.Session.ModifyAsync(
            node,
            [Core.Directory.AttributeModification.Replace("dnsRecord", FakeDnsData.A("192.0.2.33"))],
            Core.Directory.ModifyOptions.Default,
            TestContext.Current.CancellationToken);

        await document.ChangeRecordCommand.ExecuteAsync(null);

        var result = Assert.Single(Assert.Single(harness.Dialogs.Previews).Results);
        Assert.True(result.IsFailure);
        Assert.Equal(harness.B2.Localizer[L.Errors.Conflict], result.Message);
        Assert.Equal("192.0.2.33", Row(document, "waw-pc002").DataText);

        // Neither the old value nor the new one is there: the record set elsewhere is not selected in their place.
        Assert.Null(document.SelectedRow);
    }

    [Fact]
    public async Task Stop_WhileTheChangeIsPrepared_SaysThatNothingChanged()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        var node = NodeDn(harness.Sample.ForwardZone, "waw-pc002");
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = operation =>
        {
            if (!operation.DistinguishedName.Equals(node, StringComparison.OrdinalIgnoreCase))
            {
                return Task.CompletedTask;
            }

            reached.TrySetResult();
            return gate.Task;
        };
        document.SelectedRow = Row(document, "waw-pc002");

        var deleting = document.DeleteRecordCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        Assert.True(document.IsChanging);
        Assert.Equal("Another change is being prepared or previewed.", document.DeleteRecordDisabledReason);
        Assert.Equal("Preparing “Delete DNS record waw-pc002.contoso.test (A)”…", document.Status.Current.Message);
        document.Status.CancelCommand.Execute(null);
        gate.SetResult();
        await deleting;

        Assert.Empty(harness.Dialogs.Previews);
        Assert.Empty(harness.Session.Writes);
        Assert.Equal("Stopped. Nothing was changed.", document.Status.Current.Message);
        Assert.False(document.IsChanging);
    }

    [Fact]
    public async Task ASessionThatEndedWhileTheEditorWasOpen_PlansNothing()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        harness.Dialogs.FillEditor = editor => editor.AddressText = "192.0.2.60";
        harness.Dialogs.AfterEditor = () => harness.B2.Sessions.DisconnectAsync();

        await document.AddRecordCommand.ExecuteAsync(null);

        Assert.Empty(harness.Dialogs.Previews);
        Assert.Empty(harness.Session.Writes);
        Assert.False(document.IsChanging);
    }

    [Fact]
    public async Task ACancelledEditor_PlansNothing()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        var reads = harness.Session.Operations.Count;

        await document.AddRecordCommand.ExecuteAsync(null);

        Assert.Single(harness.Dialogs.Editors);
        Assert.Empty(harness.Dialogs.Previews);
        Assert.Equal(reads, harness.Session.Operations.Count);
        Assert.False(document.IsChanging);
    }

    [Fact]
    public async Task ALanguageSwitch_RewritesTheReasons()
    {
        var (harness, document) = await ForwardAsync();
        using var _ = document;
        document.SelectedRow = Row(document, "stary-serwer");

        harness.B2.Localizer.SetCulture(Polish);

        Assert.Equal("Ten rekord jest usunięty.", document.ChangeRecordDisabledReason);
    }
}
