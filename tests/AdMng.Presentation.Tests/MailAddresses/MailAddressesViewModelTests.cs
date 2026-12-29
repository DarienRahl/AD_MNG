using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.MailAddresses;
using AdMng.Core.Schema;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.MailAddresses;
using AdMng.Presentation.PropertySheets;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.MailAddresses;

/// <summary>
/// The mail addresses window (docs/dev/p3-mail-addresses.md 9, 11) over the real engines and the fake directory: what it
/// reads, the domain choices, every action into the preview, execution and undo, the global catalog and closing.
/// </summary>
public sealed class MailAddressesViewModelTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly string[] JanProxy = ["SMTP:jan.kowalski@contoso.test", "smtp:jkowalski@contoso.test", "X500:/o=Contoso/cn=jk"];

    private static void Choose(MailAddressesViewModel window, MailAction action, string domain = "", string template = "")
    {
        window.Action = action;
        window.Domain = domain;
        window.LocalPartTemplate = template;
    }

    private static string PreviewText(ChangePlanPreviewViewModel preview) => string.Join(" | ", preview.Rows.Select(r => r.IssueText));

    // ---- Reading --------------------------------------------------------------------------------------------

    [Fact]
    public async Task AnOu_IsReadWithItsAddresses_TotalsAndDomainChoices()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = bed.Create(MailAddressesStart.ForContainer(bed.ItOu));
        Assert.Equal("E-mail addresses", window.WindowTitle);
        Assert.Empty(window.Rows);
        Assert.False(window.NextCommand.CanExecute(null));

        await window.InitializeAsync();

        Assert.True(window.IsComplete);
        Assert.False(window.IsLoading);
        Assert.True(window.CanEdit);
        Assert.Equal(2, window.Rows.Count);
        Assert.Equal(2, window.IncludedCount);
        var jan = MailAddressesTestBed.Row(window, "Jan Kowalski");
        Assert.Equal("jan.kowalski@contoso.test", jan.Primary);
        Assert.Equal("jan.kowalski@contoso.test", jan.Mail);
        Assert.Equal(1, jan.AliasCount);
        Assert.False(jan.HasFindings);
        Assert.Empty(jan.FindingsText);
        Assert.Equal("User", jan.KindText);
        Assert.True(jan.IsIncluded);

        Assert.Equal("Recipients: 2.", window.Totals);
        Assert.Equal(window.Totals, window.Status.Current.Message);
        Assert.Equal("New addresses are checked in the whole forest (one domain).", window.ScopeNote);
        Assert.StartsWith("An Exchange email address policy", window.ExchangeNote, StringComparison.Ordinal);

        // The domain of the addresses first with its count, the forest's suffix with none.
        Assert.Equal(["contoso.test", "firma.example"], window.DomainChoices.Select(d => d.Domain));
        Assert.Equal(2, window.DomainChoices[0].Recipients);
        Assert.Equal("contoso.test (2)", window.DomainChoices[0].Label);
        Assert.Equal(0, window.DomainChoices[1].Recipients);

        // Nothing is written by reading, and the single domain forest opens no global catalog.
        Assert.Empty(bed.Session.Writes);
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);
        Assert.False(window.HasGlobalCatalog);
    }

    [Fact]
    public async Task ASelection_LeavesOutOtherKindsAndGoneObjects()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        var company = bed.Harness.Company;
        bed.Set(company.GroupIt, "it@contoso.test", "SMTP:it@contoso.test");

        using var window = await bed.OpenAsync(MailAddressesStart.ForSelection(
            [bed.Jan, company.Computer1, "CN=Nobody," + bed.ItOu, company.GroupIt]));

        Assert.Equal(["Jan Kowalski", "GG_IT"], window.Rows.Select(r => r.Name));
        Assert.Equal("Recipients: 2. Not included (not a user, group or contact, or gone): 2.", window.Totals);
    }

    [Fact]
    public async Task Findings_AreShownAndCounted_InTheLanguageOfTheUi()
    {
        var bed = await MailAddressesTestBed.CreateAsync(Polish);
        bed.AddInPostOu("Zofia", "Żak", null);
        bed.AddInPostOu("Łukasz", "Wójcik", "lukasz@contoso.test");
        bed.AddInPostOu("Anna", "Mazur", "anna@contoso.test", "SMTP:anna@contoso.test", "SMTP:a.mazur@contoso.test");
        bed.AddInPostOu("Piotr", "Kaczmarek", "old@contoso.test", "SMTP:piotr@contoso.test");

        using var window = await bed.OpenAsync(MailAddressesStart.ForContainer(bed.PostOu!));

        Assert.Equal(MailFindings.NoAddress, MailAddressesTestBed.Row(window, "Zofia Żak").Findings);
        Assert.Equal(MailFindings.NoPrimary, MailAddressesTestBed.Row(window, "Łukasz Wójcik").Findings);
        Assert.Equal(MailFindings.SeveralPrimaries, MailAddressesTestBed.Row(window, "Anna Mazur").Findings);
        Assert.Equal(MailFindings.MailDiffers, MailAddressesTestBed.Row(window, "Piotr Kaczmarek").Findings);
        Assert.Equal("Brak adresu e-mail", MailAddressesTestBed.Row(window, "Zofia Żak").FindingsText);
        Assert.Equal("Użytkownik", MailAddressesTestBed.Row(window, "Zofia Żak").KindText);
        Assert.Equal(
            "Odbiorcy: 4. Bez żadnego adresu: 1. Bez adresu głównego: 1. Z kilkoma adresami głównymi: 1. Atrybut mail inny niż adres główny: 1.",
            window.Totals);
        Assert.Equal("Adresy e-mail", window.WindowTitle);

        // The other language: the rows, the totals and the actions follow.
        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal("No e-mail address", MailAddressesTestBed.Row(window, "Zofia Żak").FindingsText);
        Assert.StartsWith("Recipients: 4.", window.Totals, StringComparison.Ordinal);
        Assert.Contains(window.Actions, a => a.Text == "Add an alias");
        Assert.Equal(MailAction.AddAlias, window.Action);
    }

    [Fact]
    public async Task ALargeList_ArrivesInSteps()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        var ou = bed.Harness.Builder.AddOu("Duża", bed.Harness.Company.CompanyOu);
        for (var i = 0; i < MailAddressesViewModel.RowsPerStep * 2 + 5; i++)
        {
            bed.Harness.Builder.AddUser("Jan", i.ToString("000", CultureInfo.InvariantCulture), ou);
        }

        var before = bed.Harness.Dispatcher.BackgroundInvokeCount;
        using var window = await bed.OpenAsync(MailAddressesStart.ForContainer(ou));

        Assert.Equal(MailAddressesViewModel.RowsPerStep * 2 + 5, window.Rows.Count);
        Assert.Equal(3, bed.Harness.Dispatcher.BackgroundInvokeCount - before);
    }

    [Fact]
    public async Task Stop_LeavesNoHalfList_AndTheListCanBeReadAgain()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = operation =>
            operation.Kind == FakeOperationKind.Search && operation.DistinguishedName == bed.ItOu ? gate.Task : Task.CompletedTask;
        using var window = bed.Create(MailAddressesStart.ForContainer(bed.ItOu));

        var opening = window.InitializeAsync();
        await Dialogs.B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        Assert.True(window.IsLoading);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.ReadAgainCommand.CanExecute(null));

        window.Status.CancelCommand.Execute(null);
        gate.SetResult();
        await opening;

        Assert.False(window.IsComplete);
        Assert.Empty(window.Rows);
        Assert.Equal("Reading was stopped. Read the list again to make changes.", window.Status.Current.Message);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.Equal("Read again", window.Status.Current.Action!.Label);

        bed.Session.BeforeOperationAsync = null;
        await window.ReadAgainCommand.ExecuteAsync(null);

        Assert.True(window.IsComplete);
        Assert.Equal(2, window.Rows.Count);
        Assert.Equal(window.Totals, window.Status.Current.Message);
    }

    [Fact]
    public async Task AFailedRead_SaysWhy_AndOffersToReadAgain()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        bed.Session.FailNext(FakeOperationKind.Search, bed.ItOu, DirectoryErrorKind.AccessDenied);

        using var window = await bed.OpenAsync();

        Assert.False(window.IsComplete);
        Assert.Empty(window.Rows);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("Could not read the recipients", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.False(window.NextCommand.CanExecute(null));

        await window.ReadAgainCommand.ExecuteAsync(null);

        Assert.True(window.IsComplete);
        Assert.Equal(2, window.Rows.Count);
    }

    // ---- The fields ------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheFieldsAreThoseOfTheAction_AndWrongInputIsSaidOnNext()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();

        Assert.Equal(Enum.GetValues<MailAction>(), window.Actions.Select(a => a.Value));
        Assert.True(window.NeedsDomain && window.NeedsLocalPart && !window.NeedsKeepOld);
        window.Action = MailAction.SetPrimary;
        Assert.True(window.NeedsDomain && window.NeedsLocalPart && window.NeedsKeepOld);
        Assert.True(window.KeepOldAsAlias);
        window.Action = MailAction.RemoveDomain;
        Assert.True(window.NeedsDomain && !window.NeedsLocalPart && !window.NeedsKeepOld);
        Assert.Null(window.ScopeNote);
        window.Action = MailAction.Hide;
        Assert.False(window.NeedsDomain);
        Assert.Null(window.ScopeNote);
        Assert.Null(window.ExchangeNote);

        window.Action = MailAction.AddAlias;
        await window.NextCommand.ExecuteAsync(null);
        Assert.Equal("Type or choose the domain.", window.Error);
        Assert.True(window.IsDetailsStep);

        window.Domain = "two@signs";
        Assert.Null(window.Error);
        await window.NextCommand.ExecuteAsync(null);
        Assert.Equal("“two@signs” is not a valid e-mail domain.", window.Error);

        Choose(window, MailAction.AddAlias, "contoso.example", "{sn|nonsense}");
        await window.NextCommand.ExecuteAsync(null);
        Assert.Equal(window.Error, new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"))[L.Batch.InvalidTemplate]);
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task HideAndShow_AreOfferedOnlyWhenTheSchemaHasTheAttribute()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        var full = FakeSchema.CreateForMail();
        var schema = new SchemaCatalog(full.Attributes.Where(a => a.LdapName != Attr.HideFromAddressLists), full.Classes);
        var other = new FakeDirectoryBuilder(timeProvider: bed.Harness.Time, schema: schema);
        var company = other.AddSampleCompany();
        await bed.Harness.ReconnectAsync(other.Session);

        using var window = bed.Create(MailAddressesStart.ForContainer(company.ItOu));

        Assert.Equal(
            [MailAction.AddAlias, MailAction.SetPrimary, MailAction.RemoveDomain, MailAction.AlignMail],
            window.Actions.Select(a => a.Value));
    }

    // ---- The actions ------------------------------------------------------------------------------------------

    [Fact]
    public async Task AddAlias_PreviewExecuteAndUndo()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);
        Choose(window, MailAction.AddAlias, "@contoso.example");

        var preview = await MailAddressesTestBed.NextAsync(window);

        Assert.Equal(2, preview.Plan.Objects.Count);
        Assert.Contains("contoso.example", preview.ChangeTitle, StringComparison.Ordinal);
        Assert.Contains("New addresses are checked in the whole forest (one domain).", preview.Notes);
        Assert.Contains(window.ExchangeNote!, preview.Notes);
        Assert.False(preview.IsExecuteDefault);
        Assert.Empty(bed.Session.Writes);
        Assert.True(window.BackCommand.CanExecute(null));
        Assert.Same(preview.Status, window.Status.Front);

        await MailAddressesTestBed.ExecuteAsync(preview);

        Assert.Equal([.. JanProxy, "smtp:jan.kowalski@contoso.example"], bed.Proxy(bed.Jan));
        Assert.Equal("jan.kowalski@contoso.test", bed.Mail(bed.Jan));
        Assert.Equal(
            ["SMTP:lukasz.wisniewski@contoso.test", "smtp:lukasz.wisniewski@contoso.example"], bed.Proxy(bed.Lukasz));
        Assert.True(window.ChangedDirectory);
        Assert.False(window.BackCommand.CanExecute(null));

        preview.UndoCommand.Execute(null);
        Assert.False(window.BackCommand.CanExecute(null));
        await MailAddressesTestBed.ExecuteAsync(preview);

        Assert.Equal(JanProxy, bed.Proxy(bed.Jan));
        Assert.Equal(["SMTP:lukasz.wisniewski@contoso.test"], bed.Proxy(bed.Lukasz));
        Assert.True(window.BackCommand.CanExecute(null));
        Assert.True(window.ChangedDirectory);

        // The undo of the undo writes the values again: no way back then.
        preview.UndoCommand.Execute(null);
        await MailAddressesTestBed.ExecuteAsync(preview);
        Assert.Contains("smtp:jan.kowalski@contoso.example", bed.Proxy(bed.Jan));
        Assert.False(window.BackCommand.CanExecute(null));

        await window.CancelCommand.ExecuteAsync(null);
        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task Back_BeforeAnythingRan_ReturnsToTheFields()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);
        Choose(window, MailAction.AddAlias, "contoso.example");
        await MailAddressesTestBed.NextAsync(window);
        Assert.False(window.CanEdit);

        window.BackCommand.Execute(null);

        Assert.True(window.IsDetailsStep);
        Assert.Null(window.Preview);
        Assert.Null(window.Status.Front);
        Assert.True(window.CanEdit);
        Assert.Equal(2, window.Rows.Count);
        Assert.Equal(window.Totals, window.Status.Current.Message);
        Assert.False(window.BackCommand.CanExecute(null));

        await window.CancelCommand.ExecuteAsync(null);
        Assert.Equal([false], closed);
    }

    [Fact]
    public async Task AnExecutionThatWroteNothing_LeavesTheWayBack()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Choose(window, MailAction.AddAlias, "contoso.example");
        var preview = await MailAddressesTestBed.NextAsync(window);
        bed.Session.FailNext(FakeOperationKind.Modify, bed.Jan, DirectoryErrorKind.AccessDenied);
        bed.Session.FailNext(FakeOperationKind.Modify, bed.Lukasz, DirectoryErrorKind.AccessDenied);

        await preview.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(2, preview.Result!.FailedCount);
        Assert.False(window.ChangedDirectory);
        Assert.True(window.BackCommand.CanExecute(null));
        window.BackCommand.Execute(null);
        Assert.True(window.IsDetailsStep);
        Assert.False(window.ChangedDirectory);
    }

    [Fact]
    public async Task ThePreviewsClose_ClosesTheWindowWithWhetherSomethingWasWritten()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);
        Choose(window, MailAction.AddAlias, "contoso.example");
        var preview = await MailAddressesTestBed.NextAsync(window);
        await MailAddressesTestBed.ExecuteAsync(preview);

        await preview.CloseCommand.ExecuteAsync(null);

        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task Stop_DuringTheCheck_PlansNothing()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Choose(window, MailAction.AddAlias, "contoso.example");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = operation => operation.Kind == FakeOperationKind.Get ? gate.Task : Task.CompletedTask;

        var next = window.NextCommand.ExecuteAsync(null);
        await Dialogs.B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        Assert.False(window.ReadAgainCommand.CanExecute(null));
        window.Status.CancelCommand.Execute(null);
        gate.SetResult();
        await next;

        Assert.True(window.IsDetailsStep);
        Assert.Null(window.Preview);
        Assert.Equal("The check was stopped.", window.Status.Current.Message);
        Assert.Empty(bed.Session.Writes);

        bed.Session.BeforeOperationAsync = null;
        await MailAddressesTestBed.NextAsync(window);
    }

    [Fact]
    public async Task ARecipientThatIsUnchecked_IsNotPlanned()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Choose(window, MailAction.AddAlias, "contoso.example");

        MailAddressesTestBed.Row(window, "Łukasz Wiśniewski").IsIncluded = false;

        Assert.Equal(1, window.IncludedCount);
        Assert.Equal("Recipients: 2. Left out by you: 1.", window.Totals);
        var preview = await MailAddressesTestBed.NextAsync(window);
        Assert.Equal(bed.Jan, Assert.Single(preview.Plan.Objects).DistinguishedName);

        window.BackCommand.Execute(null);
        MailAddressesTestBed.Row(window, "Jan Kowalski").IsIncluded = false;
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task SetPrimary_WithATemplate_MovesTheOldAddressOrDropsIt()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Choose(window, MailAction.SetPrimary, "contoso.example", "{givenName|nodiacritics|lower}.{sn|nodiacritics|lower}");
        window.KeepOldAsAlias = false;

        var preview = await MailAddressesTestBed.NextAsync(window);
        await MailAddressesTestBed.ExecuteAsync(preview);

        Assert.Equal(["smtp:jkowalski@contoso.test", "X500:/o=Contoso/cn=jk", "SMTP:jan.kowalski@contoso.example"], bed.Proxy(bed.Jan));
        Assert.Equal("jan.kowalski@contoso.example", bed.Mail(bed.Jan));
        Assert.Equal(["SMTP:lukasz.wisniewski@contoso.example"], bed.Proxy(bed.Lukasz));
    }

    [Fact]
    public async Task RemoveDomain_DropsItsAliases_AndKeepsThePrimaryWithAWarning()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Choose(window, MailAction.RemoveDomain, "CONTOSO.test");

        var preview = await MailAddressesTestBed.NextAsync(window);

        Assert.Contains("The primary address is in CONTOSO.test and stays.", PreviewText(preview), StringComparison.Ordinal);
        await MailAddressesTestBed.ExecuteAsync(preview);
        Assert.Equal(["SMTP:jan.kowalski@contoso.test", "X500:/o=Contoso/cn=jk"], bed.Proxy(bed.Jan));
        Assert.Equal(["SMTP:lukasz.wisniewski@contoso.test"], bed.Proxy(bed.Lukasz));
    }

    [Fact]
    public async Task AlignMail_SetsMailToThePrimaryAddress()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        bed.Set(bed.Jan, "stary@contoso.test", JanProxy);
        using var window = await bed.OpenAsync();
        Assert.Equal(MailFindings.MailDiffers, MailAddressesTestBed.Row(window, "Jan Kowalski").Findings);
        window.Action = MailAction.AlignMail;

        var preview = await MailAddressesTestBed.NextAsync(window);
        await MailAddressesTestBed.ExecuteAsync(preview);

        Assert.Equal("jan.kowalski@contoso.test", bed.Mail(bed.Jan));
        Assert.Equal(JanProxy, bed.Proxy(bed.Jan));
        Assert.Equal("lukasz.wisniewski@contoso.test", bed.Mail(bed.Lukasz));
    }

    [Fact]
    public async Task HideAndShow_WriteTheAttribute_AndNothingToChangeStaysOnTheFields()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        bed.Set(bed.Harness.Company.GroupIt, "it@contoso.test", "SMTP:it@contoso.test");
        using var window = await bed.OpenAsync(MailAddressesStart.ForSelection([bed.Jan, bed.Harness.Company.GroupIt]));
        window.Action = MailAction.Hide;

        var preview = await MailAddressesTestBed.NextAsync(window);
        Assert.Empty(preview.Notes);
        await MailAddressesTestBed.ExecuteAsync(preview);
        Assert.Equal(["TRUE"], bed.Session.GetValues(bed.Jan, Attr.HideFromAddressLists));
        Assert.Equal(["TRUE"], bed.Session.GetValues(bed.Harness.Company.GroupIt, Attr.HideFromAddressLists));

        using var again = await bed.OpenAsync(MailAddressesStart.ForSelection([bed.Jan, bed.Harness.Company.GroupIt]));
        Assert.All(again.Rows, r => Assert.True(r.IsHidden));
        again.Action = MailAction.Hide;
        await again.NextCommand.ExecuteAsync(null);
        Assert.True(again.IsDetailsStep);
        Assert.Equal("Nothing to change: the recipients already have what was asked.", again.Status.Current.Message);

        again.Action = MailAction.Show;
        var show = await MailAddressesTestBed.NextAsync(again);
        await MailAddressesTestBed.ExecuteAsync(show);
        Assert.Empty(bed.Session.GetValues(bed.Jan, Attr.HideFromAddressLists));
        Assert.Empty(bed.Session.GetValues(bed.Harness.Company.GroupIt, Attr.HideFromAddressLists));
    }

    [Fact]
    public async Task APolicyRecipient_IsCountedInTheNoteAndWarnedInThePreview()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        bed.Session.SetValues(bed.Jan, MailAddressRules.PoliciesIncludedAttribute, "{11111111-1111-1111-1111-111111111111}");
        using var window = await bed.OpenAsync();
        Assert.True(MailAddressesTestBed.Row(window, "Jan Kowalski").PolicyApplies);
        Assert.EndsWith("Recipients under an email address policy: 1.", window.ExchangeNote, StringComparison.Ordinal);
        Choose(window, MailAction.AddAlias, "contoso.example");

        var preview = await MailAddressesTestBed.NextAsync(window);

        Assert.Contains("An email address policy covers the recipient and may overwrite the change.", PreviewText(preview), StringComparison.Ordinal);
    }

    // ---- The global catalog ----------------------------------------------------------------------------------

    [Fact]
    public async Task InAForestOfSeveralDomains_TheGlobalCatalogFindsTheOwner()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        var (child, catalog) = bed.AddChildDomain();
        child.AddUser("Adam", "Nowicki", attributes: new Dictionary<string, object?>
        {
            [Attr.ProxyAddresses] = new[] { "SMTP:jan.kowalski@contoso.example" },
        });
        using var window = await bed.OpenAsync();
        Assert.True(window.HasGlobalCatalog);
        Assert.Equal(1, bed.Harness.Connector.GlobalCatalogConnectCount);
        Assert.Equal("New addresses are checked in the whole forest (global catalog on dc01.contoso.test).", window.ScopeNote);
        Choose(window, MailAction.AddAlias, "contoso.example");

        var preview = await MailAddressesTestBed.NextAsync(window);

        Assert.Equal(1, preview.Plan.ErrorCount);
        Assert.Contains("“jan.kowalski@contoso.example” is already used by Adam Nowicki.", PreviewText(preview), StringComparison.Ordinal);
        Assert.Contains("Recipients with errors stay unchanged: 1.", preview.Notes);
        Assert.Contains(window.ScopeNote!, preview.Notes);

        // The recipient with an error is left as it was; the other one gets its alias.
        await MailAddressesTestBed.ExecuteAsync(preview);
        Assert.Equal(JanProxy, bed.Proxy(bed.Jan));
        Assert.Contains("smtp:lukasz.wisniewski@contoso.example", bed.Proxy(bed.Lukasz));

        window.Dispose();
        await Dialogs.B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
        Assert.False(window.HasGlobalCatalog);
    }

    [Fact]
    public async Task WithoutAReadyGlobalCatalog_TheForestIsCheckedInThisDomainOnly()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        bed.AddChildDomain(globalCatalogReady: false);
        using var window = await bed.OpenAsync();
        Choose(window, MailAction.AddAlias, "contoso.example");
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);
        Assert.Equal("New addresses are checked in this domain only.", window.ScopeNote);

        var preview = await MailAddressesTestBed.NextAsync(window);

        Assert.Contains(bed.Harness.Localizer["Issue." + MailIssueCodes.CheckedInDomainOnly], PreviewText(preview), StringComparison.Ordinal);
        Assert.Contains("New addresses are checked in this domain only.", preview.Notes);
    }

    [Fact]
    public async Task TheNoteSaysWhatWasSearched_WhenTheCheckCouldNotReadTheForest()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        bed.AddChildDomain();
        using var window = await bed.OpenAsync();
        Assert.True(window.HasGlobalCatalog);
        Choose(window, MailAction.AddAlias, "contoso.example");

        // The window knows the forest and has its global catalog; the planner reads the forest again, and that fails.
        bed.Session.FailNext(FakeOperationKind.Search, $"CN=Partitions,{bed.ConfigurationDn}", DirectoryErrorKind.AccessDenied);
        var preview = await MailAddressesTestBed.NextAsync(window);

        Assert.Contains(bed.Harness.Localizer["Issue." + MailIssueCodes.CheckedInDomainOnly], PreviewText(preview), StringComparison.Ordinal);
        Assert.Contains("New addresses are checked in this domain only.", preview.Notes);
        Assert.DoesNotContain(window.ScopeNote!, preview.Notes);
    }

    [Fact]
    public async Task AGlobalCatalogThatCannotBeOpened_LeavesThisDomainOnly()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        bed.AddChildDomain();
        bed.Harness.Connector.GlobalCatalogError = new DirectoryException(DirectoryErrorKind.ServerUnavailable, "No global catalog.");

        using var window = await bed.OpenAsync();

        Assert.False(window.HasGlobalCatalog);
        Assert.Equal("New addresses are checked in this domain only.", window.ScopeNote);
        Assert.Equal(1, bed.Harness.Connector.GlobalCatalogConnectCount);
    }

    [Fact]
    public async Task Next_WaitsForTheGlobalCatalogThatIsStillConnecting()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        var (child, _) = bed.AddChildDomain();
        child.AddUser("Adam", "Nowicki", attributes: new Dictionary<string, object?>
        {
            [Attr.ProxyAddresses] = new[] { "SMTP:jan.kowalski@contoso.example" },
        });
        var gate = bed.Harness.Connector.GlobalCatalogGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var window = bed.Create(MailAddressesStart.ForContainer(bed.ItOu));
        await window.InitializeAsync();
        Assert.Equal("Connecting to the global catalog…", window.ScopeNote);
        Choose(window, MailAction.AddAlias, "contoso.example");

        var next = window.NextCommand.ExecuteAsync(null);
        Assert.False(next.IsCompleted);
        Assert.True(window.IsBusy);
        gate.SetResult();
        await next;

        var preview = Assert.IsType<ChangePlanPreviewViewModel>(window.Preview);
        Assert.Equal(1, preview.Plan.ErrorCount);
        Assert.Contains("New addresses are checked in the whole forest (global catalog on dc01.contoso.test).", preview.Notes);
    }

    [Fact]
    public async Task WhenTheSessionEnds_TheGlobalCatalogCloses_AndNothingMoreIsPlanned()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        var (_, catalog) = bed.AddChildDomain();
        using var window = await bed.OpenAsync();
        Assert.True(window.HasGlobalCatalog);

        await bed.Harness.Sessions.DisconnectAsync();

        await Dialogs.B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
        Assert.True(window.IsSessionEnded);
        Assert.False(window.HasGlobalCatalog);
        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.ReadAgainCommand.CanExecute(null));
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);
        Assert.Null(window.ScopeNote);
    }

    [Fact]
    public async Task ALateGlobalCatalog_IsClosedWithoutAWindow()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        var (_, catalog) = bed.AddChildDomain();
        var gate = bed.Harness.Connector.GlobalCatalogGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var window = bed.Create(MailAddressesStart.ForContainer(bed.ItOu));
        await window.InitializeAsync();

        window.Dispose();
        gate.SetResult();

        await Dialogs.B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
        Assert.False(window.HasGlobalCatalog);
        Assert.Empty(window.Rows);
    }

    // ---- What the view relies on -----------------------------------------------------------------------------

    [Fact]
    public async Task TheTypedDomain_Stays_WhenTheChoicesAreReplaced()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = bed.Create(MailAddressesStart.ForContainer(bed.ItOu));
        Choose(window, MailAction.AddAlias, "nowa.example");

        // An editable combo box clears its text, and writes that back, when its items are replaced.
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MailAddressesViewModel.DomainChoices))
            {
                window.Domain = string.Empty;
            }
        };
        await window.InitializeAsync();

        Assert.NotEmpty(window.DomainChoices);
        Assert.Equal("nowa.example", window.Domain);

        bed.Harness.Localizer.SetCulture(Polish);
        Assert.Equal("nowa.example", window.Domain);
    }

    [Fact]
    public async Task ASourceWithoutRecipients_SaysSo_OnceItWasRead()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = bed.Create(MailAddressesStart.ForContainer(bed.Harness.Company.ComputersOu));
        Assert.Empty(window.EmptyText);

        await window.InitializeAsync();

        Assert.Empty(window.Rows);
        Assert.Equal("There are no users, groups or contacts here.", window.EmptyText);
        bed.Harness.Localizer.SetCulture(Polish);
        Assert.Equal("Nie ma tu użytkowników, grup ani kontaktów.", window.EmptyText);

        using var other = await bed.OpenAsync();
        Assert.Empty(other.EmptyText);
    }

    [Fact]
    public async Task ARow_SaysWhatExchangeSaysAboutIt_InBothLanguages()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        bed.Session.SetValues(bed.Jan, Attr.HideFromAddressLists, ["TRUE"]);
        bed.Session.SetValues(bed.Jan, MailAddressRules.RecipientDisplayTypeAttribute, [1073741824]);
        using var window = await bed.OpenAsync();
        var jan = MailAddressesTestBed.Row(window, "Jan Kowalski");

        Assert.Equal("Hidden from address lists, Email address policy", jan.MarksText);
        Assert.Empty(MailAddressesTestBed.Row(window, "Łukasz Wiśniewski").MarksText);

        bed.Harness.Localizer.SetCulture(Polish);
        Assert.Equal("Poza listami adresów, Zasada adresów e-mail", jan.MarksText);
    }

    // ---- Privacy ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task ToStrings_HoldNoNameAddressOrDomain()
    {
        var bed = await MailAddressesTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var start = MailAddressesStart.ForSelection([bed.Jan]);
        var texts = string.Join(" ", [
            window.ToString(), start.ToString(), .. window.Rows.Select(r => r.ToString()), .. window.DomainChoices.Select(d => d.ToString())]);

        Assert.DoesNotContain("Kowalski", texts, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("contoso", texts, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(bed.Jan, texts, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStart_TakesOnlyKindsWithAMailAddress()
    {
        var start = new MailAddressesStart(
            new ExtractionSource.Objects(["CN=a,DC=contoso,DC=test"]), ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers);

        Assert.Equal(ExtractionObjectTypes.Users, start.Types);
        Assert.Throws<ArgumentException>(() => new MailAddressesStart(start.Source, ExtractionObjectTypes.Computers));
    }

    [Fact]
    public void ProxyAddressesTabAndCore_ReadAValueAlike()
    {
        foreach (var value in new[] { "SMTP:a@contoso.test", "smtp:b@contoso.test", "X500:/o=x", "SIP:c@contoso.test", "bez-typu", ":d" })
        {
            var tab = ProxyAddressViewModel.Parse(value);
            var core = ProxyAddress.Parse(value);
            Assert.Equal((core.Prefix, core.Address, core.Type, core.IsPrimary, core.IsSmtp), (tab.Prefix, tab.Address, tab.Type, tab.IsPrimary, tab.IsSmtp));
            Assert.Equal(value, tab.Value);
            Assert.Equal(value, tab.ToString());
        }
    }
}
