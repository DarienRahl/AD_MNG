using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.AccountReview;
using AdMng.Presentation.Tests.Connection;
using AdMng.Presentation.Tests.EventLogs;
using AdMng.Presentation.Wizards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The inactive accounts window (docs/dev/p3-inactive-wizard.md 4, 6, 8, 11) over the real engines and the fake directory:
/// nothing on open, the search and its reasons and boxes, the switches, the quarantine OU, the second read, the plan with
/// its confirmation, execution and undo, the exact last logon of the domain controllers, the settings and the failures.
/// </summary>
public sealed class InactiveAccountsViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static InactiveAccountRow Row(InactiveAccountsViewModel window, string name) => InactiveAccountsTestBed.Row(window, name);

    /// <summary>One inactive account of each reason, and an active one.</summary>
    private static void AddAccounts(InactiveAccountsTestBed bed)
    {
        bed.AddUser("Jan", "Zwykły");
        bed.AddUser("Nigdy", "Żaden", logonDaysAgo: null);
        bed.AddUser("Aktywna", "Osoba", logonDaysAgo: 10);
        bed.AddUser("Usługa", "Sieci", values: (Attr.ServicePrincipalName, "host/usluga"));
        bed.AddUser("Adam", "Admin", values: (Attr.AdminCount, 1));
        bed.Protect(bed.AddUser("Chroniona", "Łódź"));
        bed.AddUser("Nowa", "Świeża", logonDaysAgo: 120, values: (Attr.WhenCreated, bed.Now.AddDays(-150)));
        bed.AddUser("Hasło", "Zmienione", values: (Attr.PwdLastSet, bed.Now.AddDays(-10)));
        bed.AddUser("Już", "Opisany", values: (Attr.Description, "Kadry [Sternik AD quarantine 2026-01-01]"));
        bed.AddUser("Wyłączona", "Wcześniej", values: (Attr.UserAccountControl, 0x202));
        bed.AddComputer("WAW-STARY");
    }

    [Fact]
    public async Task NothingIsRead_OnOpen_AndTheWindowSaysWhatToDo()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        AddAccounts(bed);
        bed.Session.ClearOperations();

        using var window = bed.Open();
        await window.InitializeAsync();

        Assert.Empty(bed.Session.Operations);
        Assert.Equal("Inactive accounts", window.WindowTitle);
        Assert.False(window.IsComplete);
        Assert.Empty(window.Rows);
        Assert.Equal("Choose what to search and press Find.", window.Status.Current.Message);
        Assert.Equal("contoso.test", window.ScopeText);
        Assert.Equal(90, window.InactiveDays);
        Assert.Equal(180, window.RecentlyCreatedDays);
        Assert.Equal("(not chosen)", window.QuarantineText);
        Assert.Equal("Disabled: inactive account", window.NoteText);
        Assert.True(window.IncludeUsers);
        Assert.True(window.IncludeComputers);
        Assert.False(window.IncludeDisabled);
        Assert.True(window.ReadAgainCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.SelectSuggestedCommand.CanExecute(null));
        Assert.False(window.ClearCommand.CanExecute(null));
        Assert.False(window.CheckDomainControllersCommand.CanExecute(null));
        Assert.Contains("Microsoft 365", window.LogonHint, StringComparison.Ordinal);
        Assert.Equal("Inactive accounts (Details, 0 accounts, 0 included)", window.ToString());
    }

    [Fact]
    public async Task Find_ListsTheInactiveAccounts_AndChecksOnlyTheUnsuspicious()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        AddAccounts(bed);

        using var window = await bed.OpenAndFindAsync();

        Assert.Equal(
            ["Adam Admin", "Chroniona Łódź", "Hasło Zmienione", "Jan Zwykły", "Już Opisany", "Nigdy Żaden", "Nowa Świeża", "Usługa Sieci", "WAW-STARY"],
            InactiveAccountsTestBed.Names(window));
        Assert.Equal(["Jan Zwykły", "Nigdy Żaden", "WAW-STARY"], InactiveAccountsTestBed.Checked(window));
        Assert.Equal(3, window.IncludedCount);
        Assert.Equal(QuarantineReasons.ServiceAccount, Row(window, "Usługa Sieci").Reasons);
        Assert.Equal("Service account", Row(window, "Usługa Sieci").ReasonsText);
        Assert.Equal("Privileged account", Row(window, "Adam Admin").ReasonsText);
        Assert.Equal("Protected from accidental deletion (would not be moved)", Row(window, "Chroniona Łódź").ReasonsText);
        Assert.Equal("Already has a quarantine note", Row(window, "Już Opisany").ReasonsText);
        Assert.Equal("Created recently", Row(window, "Nowa Świeża").ReasonsText);
        Assert.Equal("Password changed recently", Row(window, "Hasło Zmienione").ReasonsText);
        var plain = Row(window, "Jan Zwykły");
        Assert.Empty(plain.ReasonsText);
        Assert.Equal("User", plain.TypeText);
        Assert.Equal("jan.zwykly", plain.SamAccountName);
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", plain.Path);
        Assert.Equal(bed.Now.AddDays(-200).ToString("d", CultureInfo.GetCultureInfo("en-US")), plain.LastLogonText);
        Assert.Empty(plain.ExactLastLogonText);
        Assert.Equal("never", Row(window, "Nigdy Żaden").LastLogonText);
        Assert.Equal("Computer", Row(window, "WAW-STARY").TypeText);
        Assert.Equal("Listed: 9. Checked: 3. Privileged: 1. Protected from deletion: 1.", window.Totals);
        Assert.Equal(window.Totals, window.Status.Current.Message);
        Assert.Empty(window.EmptyText);
        Assert.Empty(bed.Session.Writes);
        Assert.True(window.NextCommand.CanExecute(null));
        Assert.DoesNotContain("Jan", plain.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSwitches_AndTheBoxesOfTheOperator()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        AddAccounts(bed);
        using var window = await bed.OpenAndFindAsync();

        Row(window, "Jan Zwykły").IsIncluded = false;
        Row(window, "Adam Admin").IsIncluded = true;

        // The switches and M change only which rows are checked; the list is not read again.
        bed.Session.ClearOperations();
        window.ExcludeServiceAccounts = false;
        window.ExcludeRecentPasswordChange = false;
        window.RecentlyCreatedDays = 100;

        Assert.Empty(bed.Session.Operations);
        Assert.Equal(["Adam Admin", "Hasło Zmienione", "Nigdy Żaden", "Nowa Świeża", "Usługa Sieci", "WAW-STARY"], InactiveAccountsTestBed.Checked(window));
        Assert.Empty(Row(window, "Nowa Świeża").ReasonsText);

        // A privileged or protected account is never checked by Select suggested.
        window.SelectSuggestedCommand.Execute(null);
        Assert.False(Row(window, "Adam Admin").IsIncluded);
        Assert.False(Row(window, "Chroniona Łódź").IsIncluded);
        Assert.True(Row(window, "Jan Zwykły").IsIncluded);

        window.ClearCommand.Execute(null);
        Assert.Empty(InactiveAccountsTestBed.Checked(window));
        Assert.Equal(0, window.IncludedCount);
        Assert.False(window.NextCommand.CanExecute(null));

        window.RecentlyCreatedDays = -5;
        Assert.Equal(0, window.RecentlyCreatedDays);
    }

    [Fact]
    public async Task ABoxTheOperatorSet_Stays_WhileTheReasonsStay()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        AddAccounts(bed);
        using var window = await bed.OpenAndFindAsync();

        Row(window, "Jan Zwykły").IsIncluded = false;
        window.ExcludeServiceAccounts = false;
        Assert.False(Row(window, "Jan Zwykły").IsIncluded);

        Row(window, "Nowa Świeża").IsIncluded = true;
        window.RecentlyCreatedDays = 200;
        Assert.True(Row(window, "Nowa Świeża").IsIncluded);

        // Its reasons changed: the box follows the suggestion again.
        window.RecentlyCreatedDays = 100;
        window.RecentlyCreatedDays = 200;
        Assert.False(Row(window, "Nowa Świeża").IsIncluded);
    }

    [Fact]
    public async Task AChangeOfWhatIsSearched_DropsTheList()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        AddAccounts(bed);
        using var window = await bed.OpenAndFindAsync();

        window.IncludeComputers = false;

        Assert.False(window.IsComplete);
        Assert.Empty(window.Rows);
        Assert.Equal("Choose what to search and press Find.", window.Status.Current.Message);
        Assert.False(window.NextCommand.CanExecute(null));

        await InactiveAccountsTestBed.FindAsync(window);
        Assert.DoesNotContain("WAW-STARY", InactiveAccountsTestBed.Names(window));
        window.IncludeDisabled = true;
        Assert.Empty(window.Rows);
        await InactiveAccountsTestBed.FindAsync(window);
        Assert.Equal("Disabled", Row(window, "Wyłączona Wcześniej").StateText);
        window.InactiveDays = 210;
        Assert.Empty(window.Rows);
        await InactiveAccountsTestBed.FindAsync(window);
        Assert.Equal(["Nigdy Żaden"], InactiveAccountsTestBed.Names(window));
    }

    [Fact]
    public async Task TheScope_IsTheDomainOrOneContainer()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("W", "Kadrach", parentDn: bed.Company.EmployeesOu);
        bed.AddUser("W", "Dziale", parentDn: bed.Company.ItOu);
        bed.AddUser("W", "Firmie", parentDn: bed.Company.CompanyOu);
        using var window = await bed.OpenAndFindAsync(bed.Company.EmployeesOu);
        Assert.Equal("contoso.test/Firma/Pracownicy", window.ScopeText);
        Assert.Equal(["W Dziale", "W Kadrach"], InactiveAccountsTestBed.Names(window));
        Assert.True(window.UseWholeDomainCommand.CanExecute(null));

        // The containers below can be left out.
        window.IncludeSubcontainers = false;
        Assert.Empty(window.Rows);
        await InactiveAccountsTestBed.FindAsync(window);
        Assert.Equal(["W Kadrach"], InactiveAccountsTestBed.Names(window));

        window.UseWholeDomainCommand.Execute(null);
        Assert.Null(window.ContainerDn);
        Assert.Empty(window.Rows);
        Assert.False(window.UseWholeDomainCommand.CanExecute(null));
        await InactiveAccountsTestBed.FindAsync(window);
        Assert.Equal(["W Dziale", "W Firmie", "W Kadrach"], InactiveAccountsTestBed.Names(window));

        bed.Harness.Dialogs.PickedContainers.Enqueue(bed.Company.GroupsOu);
        await window.ChooseContainerCommand.ExecuteAsync(null);
        await InactiveAccountsTestBed.FindAsync(window);
        Assert.Empty(window.Rows);
        Assert.Equal("No inactive account matches.", window.EmptyText);

        // A chosen domain head means the whole domain.
        bed.Harness.Dialogs.PickedContainers.Enqueue(bed.Builder.DomainDn);
        await window.ChooseContainerCommand.ExecuteAsync(null);
        Assert.Null(window.ContainerDn);
    }

    [Fact]
    public async Task ChoosingTheQuarantineOu_RemovesTheAccountsInIt()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        bed.AddUser("Już", "Tam", parentDn: bed.Quarantine);
        using var window = await bed.OpenAndFindAsync();
        Assert.Equal(2, window.Rows.Count);

        await bed.ChooseQuarantineAsync(window);

        Assert.Equal("contoso.test/Firma/Kwarantanna", window.QuarantineText);
        Assert.Equal(["Jan Zwykły"], InactiveAccountsTestBed.Names(window));
        Assert.Equal("Listed: 1. Checked: 1.", window.Totals);

        // And it is not listed again.
        await InactiveAccountsTestBed.FindAsync(window);
        Assert.Equal(["Jan Zwykły"], InactiveAccountsTestBed.Names(window));
    }

    [Fact]
    public async Task Find_NeedsATypeAndAPeriodOfAtLeastThirtyDays()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        using var window = bed.Open();
        await window.InitializeAsync();
        bed.Session.ClearOperations();

        window.IncludeUsers = false;
        window.IncludeComputers = false;
        await window.ReadAgainCommand.ExecuteAsync(null);
        Assert.Equal("Choose users, computers or both.", window.Error);

        window.IncludeUsers = true;
        Assert.Null(window.Error);
        window.InactiveDays = 10;
        await window.ReadAgainCommand.ExecuteAsync(null);
        Assert.Equal("“Inactive for (days)” must be from 30 to 3650.", window.Error);
        Assert.False(window.IsComplete);
        Assert.Empty(bed.Session.Operations);
    }

    [Fact]
    public async Task Next_NeedsAQuarantineOuAndAValidNote()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();

        await window.NextCommand.ExecuteAsync(null);
        Assert.Equal("Choose the quarantine OU.", window.Error);

        // Neither the domain controllers' OU nor the domain itself can be chosen: nothing is chosen and no row is lost.
        foreach (var refused in new[] { bed.Builder.DomainControllersDn, bed.Builder.DomainDn })
        {
            await bed.ChooseQuarantineAsync(window, refused);
            Assert.StartsWith("The quarantine OU cannot be", window.Error, StringComparison.Ordinal);
            Assert.Equal("(not chosen)", window.QuarantineText);
            Assert.Single(window.Rows);
        }

        await bed.ChooseQuarantineAsync(window);
        window.NoteText = "Stare [Sternik AD quarantine 2000-01-01]";
        await window.NextCommand.ExecuteAsync(null);
        Assert.StartsWith("The note is one line", window.Error, StringComparison.Ordinal);
        Assert.True(window.IsDetailsStep);
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task Next_PlansDisableNoteAndMove_WithTypedConfirmation_AndUndoPutsItBack()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły", values: (Attr.Description, "Kadry, pokój 12"));
        var chroniona = bed.AddUser("Chroniona", "Łódź");
        bed.Protect(chroniona);
        var admin = bed.AddUser("Adam", "Admin", values: (Attr.AdminCount, 1));
        var pc = bed.AddComputer("WAW-STARY");
        using var window = await bed.OpenAndFindAsync();
        await bed.ChooseQuarantineAsync(window);
        Row(window, "Chroniona Łódź").IsIncluded = true;
        Row(window, "Adam Admin").IsIncluded = true;

        var preview = await InactiveAccountsTestBed.NextAsync(window);

        Assert.Equal("Disable and move inactive accounts (4)", preview.ChangeTitle);
        Assert.False(preview.IsExecuteDefault);
        Assert.Contains("The group policies of the quarantine OU apply to the moved objects.", preview.Notes);
        Assert.Contains(preview.Notes, n => n.StartsWith("The last logon was not checked on all domain controllers.", StringComparison.Ordinal));
        Assert.Contains("Privileged accounts in this plan: 1.", preview.Notes);
        Assert.Contains("Protected from deletion (disabled and noted, but not moved): 1.", preview.Notes);
        var text = WizardTestBed.PreviewText(preview);
        Assert.Contains("Protected from accidental deletion: it is disabled and noted, but not moved.", text, StringComparison.Ordinal);
        Assert.Contains("Privileged account (adminCount = 1", text, StringComparison.Ordinal);
        Assert.Equal(4, preview.Plan.ExecutableCount);

        // Moves: the number of objects is typed.
        await preview.ExecuteCommand.ExecuteAsync(null);
        var asked = Assert.Single(bed.Harness.Dialogs.TypedConfirmations);
        Assert.Equal("4", asked.Expected);
        Assert.Contains("contoso.test", asked.Message, StringComparison.Ordinal);
        Assert.Empty(bed.Session.Writes);
        Assert.True(preview.IsPreviewStep);

        bed.Harness.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await WizardTestBed.ExecuteAsync(preview);

        var moved = DistinguishedName.Parse(jan).WithParent(DistinguishedName.Parse(bed.Quarantine)).ToString();
        Assert.Equal(["Kadry, pokój 12 | Disabled: inactive account [Sternik AD quarantine 2026-10-13; from OU=IT,OU=Pracownicy,OU=Firma]"],
            bed.Session.GetValues(moved, Attr.Description).OfType<string>());
        Assert.Equal("514", Assert.Single(bed.Session.GetValues(moved, Attr.UserAccountControl)).ToString());
        Assert.Single(bed.Session.GetValues(chroniona, Attr.Description));
        Assert.Equal("514", Assert.Single(bed.Session.GetValues(chroniona, Attr.UserAccountControl)).ToString());
        Assert.NotEmpty(bed.Session.GetValues(DistinguishedName.Parse(pc).WithParent(DistinguishedName.Parse(bed.Quarantine)).ToString(), Attr.ObjectClass));
        Assert.NotEmpty(bed.Session.GetValues(DistinguishedName.Parse(admin).WithParent(DistinguishedName.Parse(bed.Quarantine)).ToString(), Attr.ObjectClass));
        Assert.True(window.ChangedDirectory);
        Assert.False(window.BackCommand.CanExecute(null));

        await WizardTestBed.UndoAsync(preview);

        Assert.Equal("Kadry, pokój 12", Assert.Single(bed.Session.GetValues(jan, Attr.Description)));
        Assert.Equal("512", Assert.Single(bed.Session.GetValues(jan, Attr.UserAccountControl)).ToString());
        Assert.Empty(bed.Session.GetValues(chroniona, Attr.Description));
        Assert.True(window.BackCommand.CanExecute(null));
    }

    [Fact]
    public async Task Next_WithoutTheOriginAndTheNoteText_WritesTheMarkerAlone()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();
        await bed.ChooseQuarantineAsync(window);
        window.NoteText = "  ";
        window.RecordOrigin = false;
        var preview = await InactiveAccountsTestBed.NextAsync(window);
        bed.Harness.Dialogs.TypedConfirmAnswers.Enqueue(true);

        await WizardTestBed.ExecuteAsync(preview);

        var moved = DistinguishedName.Parse(jan).WithParent(DistinguishedName.Parse(bed.Quarantine)).ToString();
        Assert.Equal("[Sternik AD quarantine 2026-10-13]", Assert.Single(bed.Session.GetValues(moved, Attr.Description)));
    }

    [Fact]
    public async Task Next_ReadsTheCheckedAccountsAgain_AndPlansNothingWhenOneChanged()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        var ola = bed.AddUser("Ola", "Gone");
        bed.AddUser("Ewa", "Stała");
        using var window = await bed.OpenAndFindAsync();
        await bed.ChooseQuarantineAsync(window);

        bed.Session.SetValues(jan, Attr.Description, "Kadry [Sternik AD quarantine 2026-09-01]");
        await bed.Session.DeleteAsync(ola, subtree: false, Ct);
        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.Equal(
            "Changed since they were listed: 2. They are no longer checked. Check the list and choose Next again.",
            window.Status.Current.Message);
        Assert.Equal(["Ewa Stała"], InactiveAccountsTestBed.Checked(window));
        Assert.True(Row(window, "Ola Gone").IsGone);
        Assert.False(Row(window, "Ola Gone").CanInclude);
        Assert.Equal("Deleted or moved since it was listed", Row(window, "Ola Gone").ReasonsText);
        Assert.Equal("Already has a quarantine note", Row(window, "Jan Zwykły").ReasonsText);
        Assert.Contains("Deleted or moved meanwhile: 1.", window.Totals, StringComparison.Ordinal);

        // Select suggested does not check the gone or the noted one; Next then plans the rest.
        window.SelectSuggestedCommand.Execute(null);
        Assert.Equal(["Ewa Stała"], InactiveAccountsTestBed.Checked(window));
        var preview = await InactiveAccountsTestBed.NextAsync(window);
        Assert.Single(preview.Plan.Objects);
    }

    [Fact]
    public async Task ANewerLogon_UnchecksTheAccountBeforeThePlan_AndSelectSuggestedDoesNotCheckItAgain()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        bed.AddUser("Ewa", "Stała");
        using var window = await bed.OpenAndFindAsync();
        await bed.ChooseQuarantineAsync(window);

        bed.Session.SetValues(jan, Attr.LastLogonTimestamp, ReviewScenario.FileTime(bed.Now.AddDays(-1)));
        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.False(Row(window, "Jan Zwykły").IsIncluded);
        Assert.Equal(bed.Now.AddDays(-1).ToString("d", CultureInfo.GetCultureInfo("en-US")), Row(window, "Jan Zwykły").LastLogonText);
        Assert.Equal("Logged on recently", Row(window, "Jan Zwykły").ReasonsText);

        // The account is active after all: Select suggested leaves it unchecked and the plan does not have it.
        window.SelectSuggestedCommand.Execute(null);
        Assert.Equal(["Ewa Stała"], InactiveAccountsTestBed.Checked(window));
        var preview = await InactiveAccountsTestBed.NextAsync(window);
        Assert.DoesNotContain("Jan", Assert.Single(preview.Plan.Objects).DistinguishedName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheQuarantine_IsAnOrganizationalUnitOrAContainer()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        var lostAndFound = $"CN=LostAndFound,{bed.Builder.DomainDn}";
        bed.Session.Seed(lostAndFound, new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "lostAndFound" } });
        using var window = await bed.OpenAndFindAsync();
        await bed.ChooseQuarantineAsync(window);

        foreach (var refused in new[] { bed.Builder.BuiltinDn, lostAndFound })
        {
            await bed.ChooseQuarantineAsync(window, refused);

            // The choice made before stays.
            Assert.StartsWith("The quarantine OU cannot be", window.Error, StringComparison.Ordinal);
            Assert.Equal("contoso.test/Firma/Kwarantanna", window.QuarantineText);
            Assert.Equal("OU=Kwarantanna,OU=Firma,{domain}", bed.Harness.Settings.Current.InactiveAccounts.QuarantineContainer);
        }

        // A plain container can take the objects.
        await bed.ChooseQuarantineAsync(window, bed.Builder.UsersDn);
        Assert.Null(window.Error);
        Assert.Equal("contoso.test/Users", window.QuarantineText);
    }

    [Fact]
    public async Task Next_ChecksTheQuarantineOuAgain()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();
        await bed.ChooseQuarantineAsync(window);
        await bed.Session.DeleteAsync(bed.Quarantine, subtree: false, Ct);

        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.StartsWith("The quarantine OU cannot be", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.DoesNotContain(bed.Session.Writes, w => w.Kind != FakeOperationKind.Delete);
    }

    [Fact]
    public async Task TheExactLastLogon_WithoutTheListOfDomainControllers_IsNotThatOfAllOfThem()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        DomainControllerSeed.Add(bed.Session, "dc02.contoso.test");
        using var window = await bed.OpenAndFindAsync();
        bed.Session.FailNext(
            FakeOperationKind.Search, $"CN=Sites,{bed.Session.Info.ConfigurationNamingContext}", DirectoryErrorKind.AccessDenied);

        await window.CheckDomainControllersCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Equal(
            "The list of domain controllers could not be read, so only the domain controller of this window was asked. Logged on recently after all: 0.",
            window.Status.Current.Message);
        await bed.ChooseQuarantineAsync(window);
        var preview = await InactiveAccountsTestBed.NextAsync(window);
        Assert.Contains(preview.Notes, n => n.StartsWith("The last logon was not checked on all", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(ControllerListUnreadTests.Unreadable), MemberType = typeof(ControllerListUnreadTests))]
    public async Task TheExactLastLogonCell_WithoutTheListOfDomainControllers_SaysTheOthersWereNotAsked(DirectoryErrorKind kind)
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var logon = bed.Now.AddDays(-200);
        bed.AddUser("Jan", "Zwykły", values: [(Attr.LastLogon, ReviewScenario.FileTime(logon))]);
        bed.AddUser("Ewa", "Stała");
        ControllerListUnreadTests.BreakDomainControllerList(bed.Session, kind);
        using var window = await bed.OpenAndFindAsync();

        await window.CheckDomainControllersCommand.ExecuteAsync(null);

        Assert.Equal(
            $"{TimeZoneInfo.ConvertTime(logon, bed.Harness.Time.LocalTimeZone).DateTime.ToString("g", CultureInfo.GetCultureInfo("en-US"))} (other DCs not asked)",
            InactiveAccountsTestBed.Row(window, "Jan Zwykły").ExactLastLogonText);
        Assert.Equal($"never on {bed.Session.Info.Server} (other DCs not asked)", InactiveAccountsTestBed.Row(window, "Ewa Stała").ExactLastLogonText);
    }

    [Fact]
    public async Task TheExactLastLogon_SeenByAnEarlierCheck_Stays_WhenThatDomainControllerDoesNotAnswer()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        var session = bed.Session;
        DomainControllerSeed.Add(session, "dc02.contoso.test");
        var down = false;
        bed.Harness.ConnectToServer = (_, server, _) =>
        {
            if (down)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "dc02 is down");
            }

            var other = new HookedSession(new FakeDomainControllerSession(session, server));
            other.Extra[jan] = (Attr.LastLogon, ReviewScenario.FileTime(bed.Now.AddDays(-2)));
            return Task.FromResult<IDirectorySession>(other);
        };
        using var window = await bed.OpenAndFindAsync();
        await window.CheckDomainControllersCommand.ExecuteAsync(null);
        Assert.False(Row(window, "Jan Zwykły").IsIncluded);

        down = true;
        await window.CheckDomainControllersCommand.ExecuteAsync(null);
        window.SelectSuggestedCommand.Execute(null);

        Assert.Equal(bed.Now.AddDays(-2).ToString("g", CultureInfo.GetCultureInfo("en-US")), Row(window, "Jan Zwykły").ExactLastLogonText);
        Assert.False(Row(window, "Jan Zwykły").IsIncluded);
    }

    [Fact]
    public async Task TheExactLastLogon_UnchecksTheAccountsThatLoggedOnElsewhere_AndNamesTheDcThatFailed()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        bed.AddUser("Ewa", "Stała");
        var session = bed.Session;
        DomainControllerSeed.Add(session, "dc02.contoso.test");
        DomainControllerSeed.Add(session, "dc03.contoso.test");
        bed.Harness.ConnectToServer = (_, server, _) =>
        {
            if (server == "dc03.contoso.test")
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "dc03 is down");
            }

            var other = new HookedSession(new FakeDomainControllerSession(session, server));
            other.Extra[jan] = (Attr.LastLogon, ReviewScenario.FileTime(bed.Now.AddDays(-2)));
            return Task.FromResult<IDirectorySession>(other);
        };
        using var window = await bed.OpenAndFindAsync();
        Assert.Equal(2, window.IncludedCount);
        var logs = new List<string>();
        window.Status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PageStatusHolder.Current))
            {
                logs.Add(window.Status.Current.Log.ToString());
            }
        };

        await window.CheckDomainControllersCommand.ExecuteAsync(null);

        Assert.Equal(
            "Last logon read on 2 of 3 domain controllers. Logged on recently after all: 1. Could not read from: dc03.contoso.test (The domain controller is not available).",
            window.Status.Current.Message);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.DoesNotContain(logs, l => l.Contains("dc0", StringComparison.OrdinalIgnoreCase));
        Assert.False(Row(window, "Jan Zwykły").IsIncluded);
        Assert.Equal("Logged on recently", Row(window, "Jan Zwykły").ReasonsText);
        Assert.Equal(bed.Now.AddDays(-2).ToString("g", CultureInfo.GetCultureInfo("en-US")), Row(window, "Jan Zwykły").ExactLastLogonText);
        Assert.Equal("never", Row(window, "Ewa Stała").ExactLastLogonText);
        Assert.True(Row(window, "Ewa Stała").IsIncluded);
        Assert.False(window.IsReadingDomainControllers);

        // A lower bound: the preview says that not every domain controller was checked.
        await bed.ChooseQuarantineAsync(window);
        var preview = await InactiveAccountsTestBed.NextAsync(window);
        Assert.Contains(preview.Notes, n => n.StartsWith("The last logon was not checked on all", StringComparison.Ordinal));
        Assert.Single(preview.Plan.Objects);
    }

    [Fact]
    public async Task TheExactLastLogon_OfEveryDc_LeavesNoNote_AndCanBeStopped()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        var session = bed.Session;
        DomainControllerSeed.Add(session, "dc02.contoso.test");
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = true;
        bed.Harness.ConnectToServer = async (_, server, ct) =>
        {
            if (hold)
            {
                asked.TrySetResult();
                await answer.Task.WaitAsync(ct).ConfigureAwait(false);
            }

            return new HookedSession(new FakeDomainControllerSession(session, server));
        };
        using var window = await bed.OpenAndFindAsync();

        var reading = window.CheckDomainControllersCommand.ExecuteAsync(null);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        // Nothing starts beside it; the status line has Stop.
        Assert.True(window.IsReadingDomainControllers);
        Assert.False(window.CanEdit);
        Assert.False(window.CanEditCriteria);
        Assert.False(window.ReadAgainCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.ClearCommand.CanExecute(null));
        var stop = Assert.IsType<PageStatusAction>(window.Status.Current.Action);
        stop.Command.Execute(stop.Parameter);
        await reading.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.Equal("Reading the last logon was stopped: the list was not changed.", window.Status.Current.Message);
        Assert.Empty(Row(window, "Jan Zwykły").ExactLastLogonText);
        Assert.False(window.IsReadingDomainControllers);
        Assert.True(window.NextCommand.CanExecute(null));
        var again = Assert.IsType<PageStatusAction>(window.Status.Current.Action);
        Assert.Same(window.CheckDomainControllersCommand, again.Command);

        hold = false;
        await window.CheckDomainControllersCommand.ExecuteAsync(null);
        Assert.Equal(
            "Last logon read on 2 of 2 domain controllers. Logged on recently after all: 0.", window.Status.Current.Message);
        await bed.ChooseQuarantineAsync(window);
        var preview = await InactiveAccountsTestBed.NextAsync(window);
        Assert.DoesNotContain(preview.Notes, n => n.StartsWith("The last logon was not checked", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFailedOrStoppedSearch_KeepsNothing_AndCanBeRunAgain()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        using var window = bed.Open();
        await window.InitializeAsync();
        bed.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);

        await window.ReadAgainCommand.ExecuteAsync(null);

        Assert.False(window.IsComplete);
        Assert.Empty(window.Rows);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("Could not read", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.False(window.NextCommand.CanExecute(null));
        var again = Assert.IsType<PageStatusAction>(window.Status.Current.Action);
        Assert.Same(window.ReadAgainCommand, again.Command);

        await InactiveAccountsTestBed.FindAsync(window);
        Assert.Single(window.Rows);
    }

    [Fact]
    public async Task TheEndOfTheSession_StopsEverything()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.False(window.ReadAgainCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.ChooseContainerCommand.CanExecute(null));
        Assert.False(window.ChooseQuarantineCommand.CanExecute(null));
        Assert.False(window.PropertiesCommand.CanExecute(window.Rows[0]));
    }

    [Fact]
    public async Task Properties_OfARow()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();
        Assert.False(window.PropertiesCommand.CanExecute(null));

        window.SelectedRow = window.Rows[0];
        await window.PropertiesCommand.ExecuteAsync(null);

        Assert.Equal([jan], bed.Harness.Dialogs.PropertiesShown);
    }

    [Fact]
    public async Task TheSettings_KeepTheQuarantineOuTheNoteAndTheDays_Only()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        var settings = bed.Harness.Settings;

        using (var window = await bed.OpenAndFindAsync())
        {
            // Untouched values are not stored: they follow the defaults.
            await bed.ChooseQuarantineAsync(window);
            Assert.Equal("OU=Kwarantanna,OU=Firma,{domain}", settings.Current.InactiveAccounts.QuarantineContainer);
            Assert.Null(settings.Current.InactiveAccounts.NoteText);
            Assert.Null(settings.Current.InactiveAccounts.InactiveDays);
            Assert.Null(settings.Current.InactiveAccounts.RecentlyCreatedDays);

            window.InactiveDays = 120;
            window.RecentlyCreatedDays = 30;
            window.NoteText = "Nie loguje się od dawna";
            window.ExcludeServiceAccounts = false;
            await InactiveAccountsTestBed.FindAsync(window);
        }

        var saved = settings.Current.InactiveAccounts;
        Assert.Equal(120, saved.InactiveDays);
        Assert.Equal(30, saved.RecentlyCreatedDays);
        Assert.Equal("Nie loguje się od dawna", saved.NoteText);
        var json = JsonSettingsStore.Serialize(settings.Current);
        Assert.DoesNotContain("Jan", json, StringComparison.Ordinal);
        Assert.DoesNotContain("excludeServiceAccounts", json, StringComparison.Ordinal);

        using var next = bed.Open();
        Assert.Equal(120, next.InactiveDays);
        Assert.Equal(30, next.RecentlyCreatedDays);
        Assert.Equal("Nie loguje się od dawna", next.NoteText);
        Assert.Equal("contoso.test/Firma/Kwarantanna", next.QuarantineText);
        Assert.True(next.ExcludeServiceAccounts);
    }

    [Fact]
    public void TheSettings_AreRepaired()
    {
        var settings = new InactiveAccountsSettings
        {
            QuarantineContainer = "  ",
            NoteText = "[Sternik AD quarantine 2026-01-01]",
            InactiveDays = 3,
            RecentlyCreatedDays = -1,
        };

        settings.Normalize();

        Assert.Null(settings.QuarantineContainer);
        Assert.Null(settings.NoteText);
        Assert.Equal(30, settings.InactiveDays);
        Assert.Equal(0, settings.RecentlyCreatedDays);
    }

    [Fact]
    public async Task TheTexts_FollowTheLanguage_AndTheNoteOfTheOperatorStays()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły", logonDaysAgo: null);
        using var window = await bed.OpenAndFindAsync();

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Nieaktywne konta", window.WindowTitle);
        Assert.Equal("Wyłączone: konto nieaktywne", window.NoteText);
        Assert.Equal("(nie wybrano)", window.QuarantineText);
        Assert.Equal("nigdy", window.Rows[0].LastLogonText);
        Assert.Equal("Użytkownik", window.Rows[0].TypeText);
        Assert.Equal("Na liście: 1. Zaznaczone: 1.", window.Totals);

        window.NoteText = "Własna notatka";
        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal("Własna notatka", window.NoteText);
    }
}
