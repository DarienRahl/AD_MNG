using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones.Review;
using AdMng.Core.Pki;
using AdMng.Core.Security;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>
/// The DNS security review of Track N, stage N1b (docs/dev/n1b-dns-security.md 4.2) over the weak sample: rows, chips and
/// filters, the actions, export, Stop, session change and language switch. The Core rules are tested in AdMng.Core.Tests.
/// </summary>
public sealed class DnsReviewDocumentTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static DnsReviewRowViewModel Row(DnsReviewDocumentViewModel document, string code, string? zone = null) =>
        document.Rows.Single(r => r.Code == code && (zone is null || r.ZoneText == zone));

    private static void Check(DnsReviewDocumentViewModel document, PkiFindingSeverity severity, bool selected) =>
        document.Chips.Single(c => c.Severity == severity).IsSelected = selected;

    [Fact]
    public async Task Reviews_TheZones_MostSevereFirst_WithChipsNotesAndASummary()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();

        Assert.Equal("DNS security review", document.Title);
        Assert.False(document.HasError);
        Assert.False(document.IsLoading);
        Assert.True(document.HasResult);
        Assert.NotEmpty(document.Rows);
        Assert.Equal(document.TotalCount, document.Rows.Count);
        Assert.Equal(document.Rows.OrderByDescending(r => r.Severity).Select(r => r.Severity), document.Rows.Select(r => r.Severity));
        Assert.Empty(harness.Session.Writes);
        Assert.Contains(document.Rows, r => r.Code == DnsFindingCodes.ZoneWritableByBroad && r.ZoneText == "stara-firma.test");
        Assert.Contains(document.Rows, r => r.Code == DnsFindingCodes.ProtectionRecordAnswers && r.RecordText == "*");
        Assert.Contains(document.Rows, r => r.Code == DnsFindingCodes.DnsAdminsMembers);
        Assert.Contains(document.Rows, r => r.Code == DnsFindingCodes.DnsUpdateProxyMembers);

        // Every row has all its texts, without a missing key.
        foreach (var row in document.Rows)
        {
            foreach (var text in new[] { row.SeverityText, row.CategoryText, row.Title, row.Message, row.Explanation, row.Recommendation, row.ObjectText })
            {
                Assert.False(string.IsNullOrWhiteSpace(text), row.Code);
                Assert.DoesNotContain("[Dns", text, StringComparison.Ordinal);
                Assert.DoesNotContain("{0}", text, StringComparison.Ordinal);
            }
        }

        Assert.Equal(5, document.Chips.Count);
        Assert.Equal(PkiFindingSeverity.Critical, document.Chips[0].Severity);
        Assert.All(document.Chips, c => Assert.Equal(document.Rows.Count(r => r.Severity == c.Severity), c.Count));
        Assert.Equal("High: " + document.Rows.Count(r => r.Severity == PkiFindingSeverity.High), document.Chips.Single(c => c.Severity == PkiFindingSeverity.High).Text);

        Assert.Matches($"^Findings: {document.Rows.Count} · zones: 7 · records: [1-9][0-9]*$", document.LoadedText);
        Assert.Contains(document.Notes, n => n.Contains("DomainDnsZones.oddzial.contoso.test", StringComparison.Ordinal) && n.Contains("DC02, DC03", StringComparison.Ordinal));
        Assert.Contains(document.Notes, n => n.StartsWith("Zone contoso.test: names without readable records", StringComparison.Ordinal));
        Assert.True(document.HasNotes);
        Assert.StartsWith("Reads the permissions", document.ScopeNote, StringComparison.Ordinal);
        Assert.False(document.IsFiltered);
        Assert.Equal(string.Empty, document.FilterText);
        Assert.Equal(EmptyListState.None, document.EmptyState);
        Assert.Equal(document.LoadedText, document.Status.Current.Message);
    }

    [Fact]
    public async Task ARow_SaysWhatWhyAndWhatToDo_AndListsWhoWithTheirRights()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();

        var writable = Row(document, DnsFindingCodes.ZoneWritableByBroad, "stara-firma.test");
        Assert.Equal("A broad group can change the zone", writable.Title);
        Assert.Contains("stara-firma.test", writable.Message, StringComparison.Ordinal);
        Assert.Equal("Permissions", writable.CategoryText);
        Assert.Equal("stara-firma.test", writable.ObjectText);
        var principal = Assert.Single(writable.Principals);
        Assert.Equal("Authenticated Users · Broad group · Write records and settings, Create records", principal.Text);
        Assert.Null(principal.Dn);
        Assert.Equal("Authenticated Users", writable.AccountsText);
        Assert.Contains("The rights also reach the records of the zone (inheritance).", writable.NoteLines);
        Assert.True(writable.CanShowRecords);
        Assert.False(writable.CanOpen);

        var owner = Row(document, DnsFindingCodes.ZoneOwnerUnexpected);
        Assert.Equal("The owner of the zone aplikacje.test is Ewa Błaszczyk, which is not Tier 0.", owner.Message);
        Assert.Equal("Ewa Błaszczyk · Account or group outside Tier 0 · owner", Assert.Single(owner.Principals).Text);
        Assert.Equal(harness.ReviewSample!.EwaBlaszczyk, owner.OpenDn);

        var records = Row(document, DnsFindingCodes.RecordsWritableByBroad);
        Assert.Equal(["waw-pc002.contoso.test"], records.Examples);
        Assert.Equal(string.Empty, records.MoreExamplesText);

        var wildcard = Row(document, DnsFindingCodes.ProtectionRecordAnswers);
        Assert.Equal("contoso.test · *", wildcard.ObjectText);
        Assert.Equal("The record * of the zone contoso.test answers clients (A).", wildcard.Message);

        var admins = Row(document, DnsFindingCodes.DnsAdminsMembers);
        Assert.Equal("DnsAdmins", admins.ObjectText);
        Assert.Equal(string.Empty, admins.ZoneText);
        Assert.False(admins.CanShowRecords);
        Assert.Equal("Open group", admins.OpenText);
        Assert.Equal(harness.ReviewSample.DnsAdmins, admins.OpenDn);
        Assert.Contains(admins.Members, m => m.Text == "Henryk Żuławski · User · through GG_DNS_Operatorzy" && m.Dn == harness.ReviewSample.HenrykZulawski);
        Assert.Contains("Henryk Żuławski", admins.AccountsText, StringComparison.Ordinal);
        Assert.Equal("DNS groups", admins.CategoryText);
    }

    [Fact]
    public async Task Chips_ZoneAndSearch_NarrowTheList_AndClearFiltersShowsEverything()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();
        var total = document.Rows.Count;

        Check(document, PkiFindingSeverity.High, true);
        Assert.All(document.Rows, r => Assert.Equal(PkiFindingSeverity.High, r.Severity));
        Assert.Equal(PkiFindingSeverity.High, document.SeverityFilter);
        Assert.True(document.IsFiltered);
        Assert.Equal($"Shown: {document.Rows.Count} of {total}", document.FilterText);
        Assert.All(document.Chips.Where(c => c.Severity != PkiFindingSeverity.High), c => Assert.False(c.IsSelected));

        // Checking another one moves the filter; unchecking it shows everything.
        Check(document, PkiFindingSeverity.Low, true);
        Assert.False(document.Chips.Single(c => c.Severity == PkiFindingSeverity.High).IsSelected);
        Assert.All(document.Rows, r => Assert.Equal(PkiFindingSeverity.Low, r.Severity));
        Check(document, PkiFindingSeverity.Low, false);
        Assert.Equal(total, document.Rows.Count);

        Check(document, PkiFindingSeverity.Critical, true);
        Assert.Empty(document.Rows);
        Assert.Equal("No finding matches the filters.", document.EmptyState.Message);
        Check(document, PkiFindingSeverity.Critical, false);

        Assert.Equal("All zones", document.ZoneOptions[0].Text);
        Assert.Equal(document.ZoneOptions[0], document.SelectedZone);
        document.SelectedZone = document.ZoneOptions.Single(o => o.Text == "contoso.test");
        Assert.All(document.Rows, r => Assert.Equal("contoso.test", r.ZoneText));
        Assert.DoesNotContain(document.Rows, r => r.Code == DnsFindingCodes.DnsAdminsMembers);
        Assert.True(document.IsFiltered);
        var inZone = document.Rows.Count;

        // Without diacritics, case ignored; the filters combine.
        document.SearchText = "BLASZCZYK";
        Assert.Empty(document.Rows);
        document.SelectedZone = document.ZoneOptions[0];
        Assert.Equal(DnsFindingCodes.ZoneOwnerUnexpected, Assert.Single(document.Rows).Code);
        document.SearchText = "zulawski";
        Assert.Equal(DnsFindingCodes.DnsAdminsMembers, Assert.Single(document.Rows).Code);
        document.SelectedZone = document.ZoneOptions.Single(o => o.Text == "contoso.test");
        document.SearchText = "wpad";
        Assert.Contains(document.Rows, r => r.RecordText == "wpad");
        Assert.True(document.Rows.Count < inZone);

        Check(document, PkiFindingSeverity.Low, true);
        var changed = new List<string?>();
        document.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        document.ClearFiltersCommand.Execute(null);
        Assert.Contains(nameof(DnsReviewDocumentViewModel.SeverityFilter), changed);
        Assert.Equal(total, document.Rows.Count);
        Assert.Equal(string.Empty, document.SearchText);
        Assert.Equal(document.ZoneOptions[0], document.SelectedZone);
        Assert.Null(document.SeverityFilter);
        Assert.False(document.IsFiltered);
        Assert.All(document.Chips, c => Assert.False(c.IsSelected));
    }

    [Fact]
    public async Task TheSelection_FollowsTheFinding_ThroughFiltersAndARefresh_AndIsSaidOnTheStatusLine()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();

        document.SelectedRow = Row(document, DnsFindingCodes.ZoneOwnerUnexpected);
        Assert.Equal("aplikacje.test", document.SelectionText);
        Assert.Contains("aplikacje.test", document.Status.Current.Message, StringComparison.Ordinal);

        Check(document, PkiFindingSeverity.Medium, true);
        Assert.Equal(DnsFindingCodes.ZoneOwnerUnexpected, document.SelectedRow!.Code);
        Check(document, PkiFindingSeverity.High, true);
        Assert.Null(document.SelectedRow);
        document.ClearFiltersCommand.Execute(null);

        // A new read drops the selection with the data.
        document.SelectedRow = Row(document, DnsFindingCodes.ZoneOwnerUnexpected);
        await document.RefreshAsync();
        Assert.Null(document.SelectedRow);
        Assert.NotEmpty(document.Rows);
    }

    [Fact]
    public async Task ShowRecords_AsksForTheZone_AndNotForAGroupOrAForwarder()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        // A forwarder has a finding only when something is wrong with it.
        harness.Builder.SetDnsZoneAcl(
            harness.Sample.ForwarderZone, harness.ReviewSample!.DnsAdminsSid, harness.Sample.ZoneOwnerSid,
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.WriteProperty, harness.ReviewSample.ZoneEditorsSid));
        using var document = await harness.OpenReviewAsync();

        Assert.False(document.ShowRecordsCommand.CanExecute(null));
        document.SelectedRow = Row(document, DnsFindingCodes.DnsAdminsMembers);
        Assert.False(document.ShowRecordsCommand.CanExecute(null));
        document.SelectedRow = Row(document, DnsFindingCodes.ZoneDelegated, "partner.test");
        Assert.False(document.ShowRecordsCommand.CanExecute(null));

        document.SelectedRow = Row(document, DnsFindingCodes.RecordsWritableByBroad);
        Assert.True(document.ShowRecordsCommand.CanExecute(null));
        document.ShowRecordsCommand.Execute(null);
        var request = Assert.Single(harness.Requests);
        Assert.Equal(harness.Sample.ForwardZone, request.ZoneDn);
        Assert.Equal("contoso.test", request.ZoneName);

        // A row can be passed, whatever is selected.
        document.ShowRecordsCommand.Execute(Row(document, DnsFindingCodes.ZoneWritableByBroad));
        Assert.Equal(harness.Sample.LegacyZone, harness.Requests[^1].ZoneDn);
    }

    [Fact]
    public async Task OpenAccount_OpensTheGroup_TheFirstAccount_OrTheLinePicked()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();

        Assert.False(document.OpenAccountCommand.CanExecute(null));
        var admins = Row(document, DnsFindingCodes.DnsAdminsMembers);
        document.SelectedRow = admins;
        await document.OpenAccountCommand.ExecuteAsync(null);
        await document.OpenAccountCommand.ExecuteAsync(admins.Members.Single(m => m.Dn == harness.ReviewSample!.HenrykZulawski));

        document.SelectedRow = Row(document, DnsFindingCodes.ZoneDelegated);
        await document.OpenAccountCommand.ExecuteAsync(null);
        Assert.Equal(
            [harness.ReviewSample!.DnsAdmins, harness.ReviewSample.HenrykZulawski, harness.ReviewSample.ZoneEditors],
            harness.B2.Dialogs.PropertiesShown);

        // Authenticated Users is not an object of the domain to open.
        document.SelectedRow = Row(document, DnsFindingCodes.ZoneWritableByBroad);
        Assert.False(document.OpenAccountCommand.CanExecute(null));
        Assert.False(document.OpenAccountCommand.CanExecute(document.SelectedRow.Principals[0]));
    }

    [Fact]
    public async Task TheViewsProperties_FollowTheSelectionAndTheLanguage()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();
        var changed = new List<string?>();
        document.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        Assert.False(document.HasSelection);
        Assert.Equal("Open account", document.OpenText);

        document.SelectedRow = Row(document, DnsFindingCodes.DnsAdminsMembers);
        Assert.True(document.HasSelection);
        Assert.Equal("Open group", document.OpenText);
        Assert.Contains(nameof(DnsReviewDocumentViewModel.HasSelection), changed);
        Assert.Contains(nameof(DnsReviewDocumentViewModel.OpenText), changed);

        document.SelectedRow = null;
        Assert.Equal("Open account", document.OpenText);
        changed.Clear();
        harness.B2.Localizer.SetCulture(Polish);
        Assert.Equal("Otwórz konto", document.OpenText);
        Assert.Contains(nameof(DnsReviewDocumentViewModel.OpenText), changed);
    }

    [Fact]
    public async Task Copy_PutsTheDetailsWithHeadingsOnTheClipboard()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();

        Assert.False(document.CopyCommand.CanExecute(null));
        document.SelectedRow = Row(document, DnsFindingCodes.ZoneWritableByBroad);
        document.CopyCommand.Execute(null);

        var text = harness.B2.Clipboard.Text!;
        Assert.StartsWith("High · Permissions · A broad group can change the zone", text, StringComparison.Ordinal);
        Assert.Contains("What was found", text, StringComparison.Ordinal);
        Assert.Contains("Why it matters", text, StringComparison.Ordinal);
        Assert.Contains("What to do", text, StringComparison.Ordinal);
        Assert.Contains("Authenticated Users · Broad group", text, StringComparison.Ordinal);
        Assert.Equal(("Finding copied to the clipboard.", NotificationSeverity.Info), (harness.B2.Notifications.Items[0].Message, harness.B2.Notifications.Items[0].Severity));
        Assert.DoesNotContain("Members", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_WritesTheShownRows_WithFormulaProtection()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        var container = harness.Sample.ForwardZone[(harness.Sample.ForwardZone.IndexOf(',', StringComparison.Ordinal) + 1)..];
        var zone = harness.Builder.AddDnsZone(container, "=SUMA(A1)", [FakeDnsData.Property(0x01, 1u), FakeDnsData.Property(0x02, [1])]);
        harness.Builder.SetDnsZoneAcl(zone, harness.ReviewSample!.DnsAdminsSid, harness.Sample.ZoneOwnerSid);
        using var document = await harness.OpenReviewAsync();
        using var file = DnsHarness.CsvFile();
        harness.B2.Files.NextSavePath = file.Path;

        Check(document, PkiFindingSeverity.High, true);
        await document.ExportCsvCommand.ExecuteAsync(null);

        var lines = await File.ReadAllLinesAsync(file.Path, TestContext.Current.CancellationToken);
        Assert.Equal(1 + document.Rows.Count, lines.Length);
        Assert.StartsWith("Severity,Area,Zone,Record,Finding,What was found,Why it matters,What to do", lines[0], StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith("High,Dynamic updates,'=SUMA(A1),", StringComparison.Ordinal));
        Assert.StartsWith("DNS security review – contoso.test_", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);

        harness.B2.Files.NextSavePath = Path.Combine(Path.GetTempPath(), $"admng-missing-{Guid.NewGuid():N}", "x.csv");
        await document.ExportCsvCommand.ExecuteAsync(null);
        Assert.Single(harness.B2.Dialogs.Errors);

        document.SearchText = "nie-ma-takiej";
        Assert.False(document.ExportCsvCommand.CanExecute(null));
    }

    [Fact]
    public async Task Stop_ShowsNothing_AndOffersToCheckAgain()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = harness.Factory.CreateReview();
        var stoppable = false;
        var progress = string.Empty;
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.DistinguishedName.Contains("2.0.192.in-addr.arpa", StringComparison.OrdinalIgnoreCase))
            {
                progress = document.ProgressText;
                stoppable = document.StopCommand.CanExecute(null);
                document.StopCommand.Execute(null);
                Assert.False(document.StopCommand.CanExecute(null));
            }
        };

        await document.LoadAsync();

        Assert.True(stoppable);
        Assert.StartsWith("Checking DNS security – records: zones 0 of 5, records 0", progress, StringComparison.Ordinal);
        Assert.Empty(document.Rows);
        Assert.Empty(document.Notes);
        Assert.Empty(document.Chips);
        Assert.False(document.HasResult);
        Assert.False(document.HasError);
        Assert.False(document.IsLoading);
        Assert.False(document.StopCommand.CanExecute(null));
        Assert.Equal(string.Empty, document.LoadedText);
        Assert.Equal(EmptyListState.None, document.EmptyState);
        Assert.Equal(PageStatusKind.Attention, document.Status.Current.Kind);
        Assert.Equal("Checking DNS security was stopped: there are no results. Press “Check again” to run it again.", document.Status.Current.Message);
        Assert.Equal("Check again", document.Status.Current.Action!.Label);

        harness.Session.BeforeOperation = null;
        await document.RefreshAsync();

        Assert.NotEmpty(document.Rows);
        Assert.NotEqual(PageStatusKind.Attention, document.Status.Current.Kind);
    }

    [Fact]
    public async Task AFailedRead_SaysSoWithRetry()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.DistinguishedName.StartsWith("CN=Partitions", StringComparison.Ordinal))
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "down");
            }
        };
        using var document = await harness.OpenReviewAsync();

        Assert.True(document.HasError);
        Assert.Empty(document.Rows);
        Assert.Equal(EmptyListState.None, document.EmptyState);
        Assert.Equal(PageStatusKind.Error, document.Status.Current.Kind);
        Assert.StartsWith("Could not check DNS security", document.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(harness.B2.Localizer[L.Common.Retry], document.Status.Current.Action!.Label);

        harness.Session.BeforeOperation = null;
        await document.RefreshAsync();

        Assert.False(document.HasError);
        Assert.NotEmpty(document.Rows);
    }

    [Fact]
    public async Task ASessionChange_DropsTheFindings_AndTheNewDomainIsReviewed()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();
        document.SelectedZone = document.ZoneOptions.Single(o => o.Text == "contoso.test");

        await harness.B2.Sessions.DisconnectAsync();

        Assert.Empty(document.Rows);
        Assert.Empty(document.Notes);
        Assert.Empty(document.Chips);
        Assert.Single(document.ZoneOptions);
        Assert.False(document.HasResult);
        Assert.Equal(0, document.TotalCount);
        Assert.Equal(harness.B2.Localizer[L.Errors.NotConnected], document.Error);
        Assert.Equal(string.Empty, document.LoadedText);
        Assert.False(document.OpenAccountCommand.CanExecute(null));

        // A domain without any zone or DNS group: the groups that are missing are said, not taken as safe.
        await harness.B2.ReconnectAsync(new FakeDirectoryBuilder().Session);
        await B2Harness.WaitUntilAsync(() => !document.IsLoading && !document.HasError);

        Assert.Empty(document.Rows);
        Assert.Equal(document.ZoneOptions[0], document.SelectedZone);
        Assert.False(document.IsFiltered);
        Assert.Equal("No findings, but some things were not checked – see the notes.", document.EmptyState.Message);
        Assert.Contains(document.Notes, n => n.StartsWith("The group DnsAdmins was not found", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ADomainWithoutZones_AndWithItsDnsGroupsEmpty_SaysThereAreNoZones()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        var other = new FakeDirectoryBuilder();
        other.AddDnsCrossRef("CONTOSO", other.DomainDn, systemFlags: 3);
        other.AddGroup("DnsAdmins", other.UsersDn, GroupScope.DomainLocal, attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = other.NextSid() });
        other.AddGroup("DnsUpdateProxy", other.UsersDn, attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = other.NextSid() });
        await harness.B2.ReconnectAsync(other.Session);
        using var document = await harness.OpenReviewAsync();

        Assert.Empty(document.Notes);
        Assert.Empty(document.Rows);
        Assert.Equal("No DNS zones are stored in Active Directory.", document.EmptyState.Message);
        Assert.Equal("Findings: 0 · zones: 0 · records: 0", document.LoadedText);
    }

    [Fact]
    public async Task ALanguageSwitch_RewritesTheTexts_WithoutReadingAgain()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = await harness.OpenReviewAsync();
        document.SelectedRow = Row(document, DnsFindingCodes.ZoneOwnerUnexpected);
        Check(document, PkiFindingSeverity.Medium, true);
        var shown = document.Rows.Count;
        var operations = harness.Session.Operations.Count;

        harness.B2.Localizer.SetCulture(Polish);

        Assert.Equal(operations, harness.Session.Operations.Count);
        Assert.Equal("Przegląd bezpieczeństwa DNS", document.Title);
        Assert.Equal(shown, document.Rows.Count);
        Assert.Equal(DnsFindingCodes.ZoneOwnerUnexpected, document.SelectedRow!.Code);
        Assert.Equal("Właścicielem strefy aplikacje.test jest Ewa Błaszczyk – konto lub grupa spoza Tier 0.", document.SelectedRow.Message);
        Assert.Equal("Średnia", document.SelectedRow.SeverityText);
        Assert.StartsWith("Średnie: ", document.Chips.Single(c => c.Severity == PkiFindingSeverity.Medium).Text, StringComparison.Ordinal);
        Assert.True(document.Chips.Single(c => c.Severity == PkiFindingSeverity.Medium).IsSelected);
        Assert.StartsWith("Pokazane: ", document.FilterText, StringComparison.Ordinal);
        Assert.StartsWith("Uwagi: ", document.LoadedText, StringComparison.Ordinal);
        Assert.Equal("Wszystkie strefy", document.ZoneOptions[0].Text);
        Assert.Contains(document.Notes, n => n.StartsWith("Kontroler domeny nie przechowuje partycji DNS", StringComparison.Ordinal));
        Assert.StartsWith("Odczytuje przez LDAP", document.ScopeNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSettings_DecideWhenAComputerIsInactive()
    {
        const string Name = "40.2.0.192.in-addr.arpa";
        var harness = await DnsHarness.CreateForReviewAsync();
        harness.Builder.AddComputer("WAW-NOWY", attributes: new Dictionary<string, object?>
        {
            [Attr.LastLogonTimestamp] = FakeDirectoryBuilder.DnsSampleNow.AddDays(-50),
        });
        var node = harness.Builder.AddDnsNode(
            harness.Sample.ReverseZone, "40", [FakeDnsData.Ptr("waw-nowy.contoso.test", FakeDnsData.Hours(FakeDirectoryBuilder.DnsSampleNow.AddDays(-50)))]);
        harness.Builder.SetDnsNodeAcl(node, harness.ReviewSample!.DnsAdminsSid, "S-1-5-18");
        using var document = await harness.OpenReviewAsync();
        Assert.DoesNotContain(Name, Row(document, DnsFindingCodes.AgingOffStaleRecords).Examples);

        harness.B2.Settings.Current.InactiveDays = 30;
        await document.RefreshAsync();

        Assert.Contains(Name, Row(document, DnsFindingCodes.AgingOffStaleRecords).Examples);
    }

    [Fact]
    public async Task ToString_AndTheStatusLog_ShowNoDirectoryData()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        using var document = harness.Factory.CreateReview();
        PageStatusLog? log = null;
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.DistinguishedName.Contains("in-addr.arpa", StringComparison.OrdinalIgnoreCase))
            {
                log ??= document.Status.Current.Log;
            }
        };
        await document.LoadAsync();
        var texts = new List<string> { document.ToString()!, DnsReviewRows.HeadingsFor(harness.B2.Localizer).ToString() };
        texts.AddRange(document.Rows.Select(r => r.ToString()));
        texts.AddRange(document.Rows.SelectMany(r => r.Principals.Concat(r.Members)).Select(a => a.ToString()));
        texts.AddRange(document.ZoneOptions.Select(o => o.ToString()));
        texts.AddRange(document.Chips.Select(c => c.ToString()));

        foreach (var text in texts)
        {
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("waw-", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Błaszczyk", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DC=", text, StringComparison.Ordinal);
            Assert.DoesNotContain("S-1-", text, StringComparison.Ordinal);
        }

        Assert.StartsWith("DnsReview.", log!.Key, StringComparison.Ordinal);
        Assert.NotEmpty(log.Counts);
    }

    [Fact]
    public async Task CreateReview_IsNotLoaded_AndClosingTheTabDropsEverything()
    {
        var harness = await DnsHarness.CreateForReviewAsync();
        var idle = harness.Factory.CreateReview();
        Assert.False(idle.HasResult);
        Assert.False(idle.IsLoading);
        Assert.Empty(idle.Rows);
        idle.Dispose();

        var document = await harness.OpenReviewAsync();
        document.Dispose();

        Assert.Empty(document.Rows);
        Assert.False(document.HasResult);
        Assert.Empty(document.Notes);
    }
}
