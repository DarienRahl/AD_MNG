using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.UpnSuffixes;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Wizards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The UPN suffix change window (docs/dev/p3-wizards.md 4, 9, 11) over the real engines and the fake directory: the rows and
/// their states, the choices and the filter, the plan into preview, execution, undo and <em>Back</em>, a failed or stopped
/// read and the global catalog.
/// </summary>
public sealed class UpnSuffixViewModelTests
{
    private const string Suffix = "firma.example";

    private static UpnAccountRow Row(UpnSuffixViewModel window, string name) => window.Rows.Single(r => r.Name == name);

    /// <summary>An OU "UPN" with one account of every state for the suffix <see cref="Suffix"/>.</summary>
    private static string AddAccounts(WizardTestBed bed)
    {
        var ou = bed.Builder.AddOu("UPN", bed.Company.CompanyOu);
        void Add(string given, string surname, params (string Key, object? Value)[] values) =>
            bed.Builder.AddUser(given, surname, ou, values.ToDictionary(v => v.Key, v => v.Value));

        Add("Jan", "Nowak");
        Add("Zofia", "Żak", (Attr.UserPrincipalName, "zofia.zak@old.example"), (Attr.UserAccountControl, 0x202));
        Add("Piotr", "Mazur", (Attr.UserPrincipalName, "piotr.mazur@firma.example"));
        Add("Ewa", "Wójcik", (Attr.UserPrincipalName, null));
        Add("Adam", "Bąk", (Attr.AdminCount, 1));
        Add("Olga", "Lis", (Attr.UserPrincipalName, "olga.lis@contoso.test"));
        Add("Ola", "Lis", (Attr.SamAccountName, "ola.lis2"), (Attr.UserPrincipalName, "olga.lis@old.example"));
        Add("Kron", "Bilet", (Attr.SamAccountName, "krbtgt"));
        Add("Usługa", "Sieci", (Attr.UserPrincipalName, "host/usluga@contoso.test"), (Attr.ServicePrincipalName, "host/usluga"));
        return ou;
    }

    [Fact]
    public async Task TheAccounts_AreListedWithTheirNames_AndNothingIsEvaluatedWithoutASuffix()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);

        using var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));

        Assert.Equal("UPN suffix change", window.WindowTitle);
        Assert.True(window.IsComplete);
        Assert.Equal(9, window.Rows.Count);
        Assert.All(window.Rows, r => Assert.Null(r.State));
        Assert.All(window.Rows, r => Assert.False(r.IsIncluded));
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.Equal("Accounts: 9. Disabled: 1. Choose the new suffix.", window.Totals);
        Assert.Equal(window.Totals, window.Status.Current.Message);
        Assert.Equal("zofia.zak@old.example", Row(window, "Zofia Żak").CurrentUpn);
        Assert.True(Row(window, "Zofia Żak").IsDisabled);
        Assert.Empty(Row(window, "Ewa Wójcik").CurrentUpn);
        Assert.Equal("contoso.test/Firma/UPN", Row(window, "Jan Nowak").Path);

        // The domain first, then the other suffixes of the forest; the counts are those of the list.
        Assert.Equal(["contoso.test", "contoso.example", "firma.example"], window.SuffixChoices.Select(c => c.Suffix));
        Assert.Equal(5, window.SuffixChoices[0].Accounts);
        Assert.Equal(1, window.SuffixChoices[2].Accounts);
        Assert.Equal("contoso.test (5)", window.SuffixChoices[0].Label);
        Assert.Equal(["", "contoso.test", "old.example", "firma.example"], window.FromChoices.Select(c => c.Suffix));
        Assert.Equal("Any suffix", window.FromChoices[0].Label);
        Assert.Equal(9, window.FromChoices[0].Accounts);
        Assert.Equal("New logon names and addresses are checked in the whole forest (one domain).", window.ScopeNote);
        Assert.Contains("keytabs", window.DependencyNote, StringComparison.Ordinal);
        Assert.Empty(bed.Session.Writes);
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);
    }

    [Fact]
    public async Task EveryAccount_GetsItsState_AndOnlyTheUnprotectedOnesStartChecked()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        using var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));

        window.NewSuffix = "@Firma.example";

        Assert.Equal(UpnAccountState.WillChange, Row(window, "Jan Nowak").State);
        Assert.Equal("jan.nowak@Firma.example", Row(window, "Jan Nowak").NewUpn);
        Assert.True(Row(window, "Jan Nowak").IsIncluded);
        Assert.Equal(UpnAccountState.WillChange, Row(window, "Zofia Żak").State);
        Assert.True(Row(window, "Zofia Żak").IsIncluded);
        Assert.Equal(UpnAccountState.SameSuffix, Row(window, "Piotr Mazur").State);
        Assert.Equal(UpnAccountState.NoUpn, Row(window, "Ewa Wójcik").State);
        Assert.Equal(UpnAccountState.Protected, Row(window, "Adam Bąk").State);
        Assert.False(Row(window, "Adam Bąk").IsIncluded);
        Assert.True(Row(window, "Adam Bąk").CanInclude);
        Assert.Equal(UpnAccountState.Duplicate, Row(window, "Olga Lis").State);
        Assert.Equal(UpnAccountState.Duplicate, Row(window, "Ola Lis").State);
        Assert.False(Row(window, "Olga Lis").IsIncluded);
        Assert.Equal(UpnAccountState.Krbtgt, Row(window, "Kron Bilet").State);
        Assert.False(Row(window, "Kron Bilet").CanInclude);
        Assert.Equal(UpnAccountState.ServicePrincipal, Row(window, "Usługa Sieci").State);
        Assert.Contains("service principal names", Row(window, "Usługa Sieci").Note, StringComparison.Ordinal);
        Assert.Equal("Disabled.", Row(window, "Zofia Żak").Note);
        Assert.Equal("Will change", Row(window, "Jan Nowak").StateText);
        Assert.Equal(2, window.IncludedCount);
        Assert.Equal("Accounts: 9. Will change: 2. Not checked: 1. Skipped: 4. Conflicts: 2. Disabled: 1.", window.Totals);
        Assert.True(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheFilter_AndAnInvalidSuffix()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        using var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));
        window.NewSuffix = Suffix;

        window.FromSuffix = "old.example";

        Assert.Equal(UpnAccountState.OtherSuffix, Row(window, "Jan Nowak").State);
        Assert.Equal(UpnAccountState.WillChange, Row(window, "Zofia Żak").State);

        // Olga Lis is filtered out, so no other account gets the new name of Ola Lis any more.
        Assert.Equal(UpnAccountState.OtherSuffix, Row(window, "Olga Lis").State);
        Assert.Equal(UpnAccountState.WillChange, Row(window, "Ola Lis").State);
        Assert.Equal(2, window.IncludedCount);

        window.NewSuffix = "not a suffix";

        Assert.Equal("“not a suffix” is not a valid UPN suffix.", window.Error);
        Assert.All(window.Rows, r => Assert.Null(r.State));
        Assert.Equal(0, window.IncludedCount);
        Assert.False(window.NextCommand.CanExecute(null));

        window.NewSuffix = Suffix;
        Assert.Null(window.Error);
    }

    [Fact]
    public async Task ABoxTheOperatorSet_Stays_WhileTheStateStays()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        using var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));
        window.NewSuffix = Suffix;

        Row(window, "Jan Nowak").IsIncluded = false;
        Row(window, "Adam Bąk").IsIncluded = true;
        Assert.Equal(2, window.IncludedCount);
        Assert.Equal("Accounts: 9. Will change: 2. Not checked: 1. Skipped: 4. Conflicts: 2. Disabled: 1.", window.Totals);

        window.NewSuffix = "contoso.example";

        Assert.False(Row(window, "Jan Nowak").IsIncluded);
        Assert.True(Row(window, "Adam Bąk").IsIncluded);
        Assert.True(Row(window, "Piotr Mazur").IsIncluded);

        // The state changed (a skipped account now changes), so its box starts again.
        Assert.Equal(UpnAccountState.WillChange, Row(window, "Piotr Mazur").State);
    }

    [Fact]
    public async Task Next_Preview_Execute_Undo_AndBack()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        using var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);
        window.NewSuffix = Suffix;
        var jan = Row(window, "Jan Nowak").DistinguishedName;
        var zofia = Row(window, "Zofia Żak").DistinguishedName;

        var preview = await WizardTestBed.NextAsync(window);

        Assert.Equal("UPN suffix change to @firma.example", preview.ChangeTitle);
        Assert.Equal(new[] { jan, zofia }.Order(), preview.Plan.Objects.Select(o => o.DistinguishedName).Order());
        Assert.Contains("New logon names and addresses are checked in the whole forest (one domain).", preview.Notes);
        Assert.Contains(window.DependencyNote, preview.Notes);
        Assert.False(preview.IsExecuteDefault);
        Assert.Empty(bed.Session.Writes);

        await WizardTestBed.ExecuteAsync(preview);

        Assert.Equal("jan.nowak@firma.example", bed.Value(jan, Attr.UserPrincipalName));
        Assert.Equal("zofia.zak@firma.example", bed.Value(zofia, Attr.UserPrincipalName));
        Assert.False(window.BackCommand.CanExecute(null));

        await WizardTestBed.UndoAsync(preview);

        Assert.Equal("jan.nowak@contoso.test", bed.Value(jan, Attr.UserPrincipalName));
        Assert.Equal("zofia.zak@old.example", bed.Value(zofia, Attr.UserPrincipalName));
        Assert.True(window.BackCommand.CanExecute(null));
        window.BackCommand.Execute(null);
        Assert.True(window.IsDetailsStep);
        Assert.Equal(9, window.Rows.Count);
        Assert.Equal(window.Totals, window.Status.Current.Message);

        await window.CancelCommand.ExecuteAsync(null);
        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task TheSource_IsSaid_AndASourceWithoutAccountsSaysSo()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        var empty = bed.Builder.AddOu("Pusta", bed.Company.CompanyOu);

        using var container = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));
        using var level = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou, SearchScope.OneLevel));
        using var selection = await bed.OpenSuffixAsync(UpnSuffixStart.ForSelection([bed.Anna, bed.Company.Computer1]));
        using var group = await bed.OpenSuffixAsync(UpnSuffixStart.ForGroup(bed.Company.GroupIt));
        using var direct = await bed.OpenSuffixAsync(UpnSuffixStart.ForGroup(bed.Company.GroupIt, nested: false));
        using var nothing = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(empty));

        Assert.Equal("Source: contoso.test/Firma/UPN, with sub-OUs.", container.SourceText);
        Assert.Equal("Source: contoso.test/Firma/UPN, without sub-OUs.", level.SourceText);
        Assert.Equal("Source: the selection, objects: 2.", selection.SourceText);
        Assert.Equal("Source: members of GG_IT, also through nested groups.", group.SourceText);
        Assert.Equal("Source: direct members of GG_IT.", direct.SourceText);
        Assert.Empty(container.EmptyText);
        Assert.True(nothing.IsComplete);
        Assert.Empty(nothing.Rows);
        Assert.Equal("There is no user or inetOrgPerson account to change.", nothing.EmptyText);
        Assert.False(nothing.NextCommand.CanExecute(null));

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Źródło: contoso.test/Firma/UPN wraz z jednostkami podrzędnymi.", container.SourceText);
        Assert.Equal("Nie ma tu kont użytkowników ani inetOrgPerson do zmiany.", nothing.EmptyText);
    }

    /// <summary>
    /// A combo box whose items are replaced loses its selection, and an editable one then reports an empty text to the view
    /// model. That is not a choice of the operator: what was chosen, and the boxes set for it, stay.
    /// </summary>
    [Fact]
    public async Task ReplacedChoices_ThatReportAnEmptyText_LoseNeitherTheSuffixNorTheBoxes()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        using var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));
        window.NewSuffix = Suffix;
        window.FromSuffix = "old.example";
        Row(window, "Zofia Żak").IsIncluded = false;
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UpnSuffixViewModel.SuffixChoices))
            {
                window.NewSuffix = string.Empty;
            }

            if (e.PropertyName == nameof(UpnSuffixViewModel.FromChoices))
            {
                window.FromSuffix = null!;
            }
        };

        // Another language replaces the items of both boxes.
        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal(Suffix, window.NewSuffix);
        Assert.Equal("old.example", window.FromSuffix);
        Assert.Equal(UpnAccountState.WillChange, Row(window, "Ola Lis").State);
        Assert.Equal(UpnAccountState.WillChange, Row(window, "Zofia Żak").State);
        Assert.False(Row(window, "Zofia Żak").IsIncluded);
        Assert.Equal(1, window.IncludedCount);

        // And an operator's own empty text still counts.
        window.NewSuffix = string.Empty;
        Assert.All(window.Rows, r => Assert.Null(r.State));
    }

    [Fact]
    public async Task ASelectionOfAList_CountsWhatIsNotAUser()
    {
        var bed = await WizardTestBed.CreateAsync();

        using var window = await bed.OpenSuffixAsync(
            UpnSuffixStart.ForSelection([bed.Anna, bed.Company.Computer1, bed.Company.GroupIt, "CN=Nobody," + bed.Company.ItOu]));

        Assert.Equal(["Anna Kowalska"], window.Rows.Select(r => r.Name));
        Assert.Equal("Accounts: 1. Not included (not a user, or gone): 3. Choose the new suffix.", window.Totals);
    }

    [Fact]
    public async Task ALargeList_ArrivesInSteps()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = bed.Builder.AddOu("Duża", bed.Company.CompanyOu);
        for (var i = 0; i < UpnSuffixViewModel.RowsPerStep * 2 + 5; i++)
        {
            bed.Builder.AddUser("Jan", i.ToString("000", CultureInfo.InvariantCulture), ou);
        }

        var before = bed.Harness.Dispatcher.BackgroundInvokeCount;
        using var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));

        Assert.Equal(UpnSuffixViewModel.RowsPerStep * 2 + 5, window.Rows.Count);
        Assert.Equal(3, bed.Harness.Dispatcher.BackgroundInvokeCount - before);
    }

    [Fact]
    public async Task Stop_LeavesNoHalfList_AndAFailedReadCanBeReadAgain()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = operation =>
            operation.Kind == FakeOperationKind.Search && operation.DistinguishedName == ou ? gate.Task : Task.CompletedTask;
        using var window = bed.Harness.Factory.CreateUpnSuffixChange(UpnSuffixStart.ForContainer(ou));

        var opening = window.InitializeAsync();
        await Dialogs.B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        Assert.True(window.IsLoading);
        window.Status.CancelCommand.Execute(null);
        gate.SetResult();
        await opening;

        Assert.False(window.IsComplete);
        Assert.Empty(window.Rows);
        Assert.Equal("Reading was stopped. Nothing is planned from a part of the data.", window.Status.Current.Message);

        bed.Session.BeforeOperationAsync = null;
        bed.Session.FailNext(FakeOperationKind.Search, ou, DirectoryErrorKind.AccessDenied);
        await window.ReadAgainCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("Could not read the data", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Empty(window.Rows);

        await window.ReadAgainCommand.ExecuteAsync(null);

        Assert.True(window.IsComplete);
        Assert.Equal(9, window.Rows.Count);
    }

    [Fact]
    public async Task InAForestOfSeveralDomains_TheGlobalCatalogFindsTheOwner_AndClosesWithTheWindow()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        var (child, catalog) = bed.AddChildDomain();
        child.AddUser("Adam", "Nowicki", attributes: new Dictionary<string, object?> { [Attr.UserPrincipalName] = "jan.nowak@firma.example" });
        var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));
        Assert.Equal(1, bed.Harness.Connector.GlobalCatalogConnectCount);
        Assert.Equal("New logon names and addresses are checked in the whole forest (global catalog on dc01.contoso.test).", window.ScopeNote);
        Assert.Contains(window.SuffixChoices, c => c.Suffix == "child.contoso.test");
        window.NewSuffix = Suffix;

        var preview = await WizardTestBed.NextAsync(window);

        Assert.Equal(1, preview.Plan.ErrorCount);
        Assert.Contains("already used", WizardTestBed.PreviewText(preview), StringComparison.Ordinal);
        Assert.Contains("Objects with errors stay unchanged: 1.", preview.Notes);
        await WizardTestBed.ExecuteAsync(preview);
        Assert.Equal("jan.nowak@contoso.test", bed.Value(Row(window, "Jan Nowak").DistinguishedName, Attr.UserPrincipalName));
        Assert.Equal("zofia.zak@firma.example", bed.Value(Row(window, "Zofia Żak").DistinguishedName, Attr.UserPrincipalName));

        window.Dispose();
        await Dialogs.B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
        Assert.Empty(window.Rows);
    }

    [Fact]
    public async Task Next_WaitsForTheGlobalCatalogThatIsStillConnecting_AndALateOneIsClosed()
    {
        var bed = await WizardTestBed.CreateAsync();
        var ou = AddAccounts(bed);
        var (child, catalog) = bed.AddChildDomain();
        child.AddUser("Adam", "Nowicki", attributes: new Dictionary<string, object?> { [Attr.UserPrincipalName] = "jan.nowak@firma.example" });
        var gate = bed.Harness.Connector.GlobalCatalogGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var window = bed.Harness.Factory.CreateUpnSuffixChange(UpnSuffixStart.ForContainer(ou));
        var opening = window.InitializeAsync();
        await Dialogs.B2Harness.WaitUntilAsync(() => window.IsComplete && window.ScopeNote == "Connecting to the global catalog…");
        window.NewSuffix = Suffix;

        var next = window.NextCommand.ExecuteAsync(null);
        Assert.False(next.IsCompleted);
        Assert.True(window.IsBusy);
        gate.SetResult();
        await next;
        await opening;

        Assert.Equal(1, Assert.IsType<Presentation.Changes.ChangePlanPreviewViewModel>(window.Preview).Plan.ErrorCount);

        var lateGate = bed.Harness.Connector.GlobalCatalogGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var late = new BulkCreate.GlobalCatalogSessionDouble(new FakeGlobalCatalogReader(bed.Session, child.Session));
        bed.Harness.Connector.GlobalCatalogSession = late;
        var closed = bed.Harness.Factory.CreateUpnSuffixChange(UpnSuffixStart.ForContainer(ou));
        var lateOpening = closed.InitializeAsync();
        await Dialogs.B2Harness.WaitUntilAsync(() => closed.ScopeNote is not null);

        closed.Dispose();
        lateGate.SetResult();
        await lateOpening;

        await Dialogs.B2Harness.WaitUntilAsync(() => late.IsDisposed);
        Assert.Null(closed.Catalog.Reader);
        Assert.False(catalog.IsDisposed);
    }

    [Fact]
    public async Task WhenTheSessionEnds_NothingMoreIsPlanned_AndTheTextsFollowTheLanguage()
    {
        var bed = await WizardTestBed.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        var ou = AddAccounts(bed);
        using var window = await bed.OpenSuffixAsync(UpnSuffixStart.ForContainer(ou));
        window.NewSuffix = Suffix;
        Assert.Equal("Do zmiany", Row(window, "Jan Nowak").StateText);
        Assert.Equal("Zmiana sufiksu UPN", window.WindowTitle);

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Will change", Row(window, "Jan Nowak").StateText);
        Assert.StartsWith("Accounts: 9.", window.Totals, StringComparison.Ordinal);
        Assert.DoesNotContain("Nowak", window.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Nowak", Row(window, "Jan Nowak").ToString(), StringComparison.Ordinal);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.ReadAgainCommand.CanExecute(null));
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);
        Assert.Null(window.ScopeNote);
    }
}
