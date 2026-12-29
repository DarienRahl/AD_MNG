using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.AccountReview;
using AdMng.Presentation.Tests.Connection;
using AdMng.Presentation.Tests.EventLogs;
using AdMng.Presentation.Wizards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The delete after quarantine window (docs/dev/p3-inactive-delete.md 4, 5) over the real engines and the fake directory:
/// nothing on open, the list and why accounts stay, nothing checked, the child object switch, the second read at Next and
/// again before Execute, the typed count, the second question without the AD Recycle Bin, no Undo, settings and failures.
/// </summary>
public sealed class QuarantineDeleteViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static QuarantineDeleteRow Row(QuarantineDeleteViewModel window, string name) => QuarantineDeleteTestBed.Row(window, name);

    /// <summary>One account of each kind of remark and block, and accounts that are not listed.</summary>
    private static string AddAccounts(QuarantineDeleteTestBed bed)
    {
        bed.AddUser("Jan", "Zwykły");
        bed.AddUser("Usługa", "Sieci", values: (Attr.ServicePrincipalName, "host/usluga"));
        bed.AddUser("Adam", "Admin", values: (Attr.AdminCount, 1));
        bed.Inner.Protect(bed.AddUser("Chroniona", "Łódź"));
        bed.AddUser("Wrócił", "Z Urlopu", values: (Attr.LastLogonTimestamp, bed.Now.AddDays(-3)));
        bed.AddUser("Świeży", "Żuk", noteDaysAgo: 30);
        bed.AddUser("Włączony", "Ktoś", values: (Attr.UserAccountControl, 0x200));
        bed.Inner.AddUser("Bez", "Adnotacji", parentDn: bed.Quarantine, values: (Attr.UserAccountControl, 0x202));
        bed.AddComputer("WAW-PUSTY");
        var computer = bed.AddComputer("WAW-BITLOCKER");
        bed.AddRecoveryKey(computer);
        bed.AddRecoveryKey(computer);
        return computer;
    }

    [Fact]
    public async Task NothingIsRead_OnOpen_AndTheWindowSaysWhatToDo()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        AddAccounts(bed);
        bed.Session.ClearOperations();

        using var window = bed.Open();
        await window.InitializeAsync();

        Assert.Empty(bed.Session.Operations);
        Assert.Equal("Delete quarantined accounts", window.WindowTitle);
        Assert.Equal("Choose the quarantine OU and press Find.", window.Status.Current.Message);
        Assert.Equal("(not chosen)", window.QuarantineText);
        Assert.Equal(90, window.Days);
        Assert.False(window.DeleteChildren);
        Assert.False(window.IsRecycleBinOff);
        Assert.Empty(window.RecycleBinText);
        Assert.False(window.IsComplete);
        Assert.Empty(window.Rows);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.SelectEligibleCommand.CanExecute(null));
        Assert.False(window.ClearCommand.CanExecute(null));
        Assert.True(window.ChooseQuarantineCommand.CanExecute(null));

        await window.ReadAgainCommand.ExecuteAsync(null);
        Assert.Equal("Choose the quarantine OU.", window.Error);
        Assert.Empty(bed.Session.Operations);
        Assert.Equal("Delete quarantined accounts (Details, 0 accounts, 0 included)", window.ToString());
    }

    [Fact]
    public async Task Find_ListsTheOldNotedAccounts_WithWhyTheyStay_AndChecksNothing()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        AddAccounts(bed);

        using var window = await bed.OpenAndFindAsync();

        Assert.Equal(
            ["Adam Admin", "Chroniona Łódź", "Jan Zwykły", "Usługa Sieci", "WAW-BITLOCKER", "WAW-PUSTY", "Wrócił Z Urlopu"],
            QuarantineDeleteTestBed.Names(window));
        Assert.Empty(QuarantineDeleteTestBed.Checked(window));
        Assert.Equal(0, window.IncludedCount);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.Equal("Listed: 7. Checked: 0. Not deleted here: 3. Noted too recently (not listed): 1.", window.Totals);
        Assert.Equal(window.Totals, window.Status.Current.Message);
        Assert.Empty(window.EmptyText);

        var plain = Row(window, "Jan Zwykły");
        Assert.True(plain.CanInclude);
        Assert.Empty(plain.ReasonsText);
        Assert.Equal("User", plain.TypeText);
        Assert.Equal("jan.zwykly", plain.SamAccountName);
        Assert.Equal("contoso.test/Firma/Kwarantanna", plain.Path);
        var culture = CultureInfo.GetCultureInfo("en-US");
        Assert.Equal(bed.Now.AddDays(-120).ToString("d", culture), plain.NotedOnText);
        Assert.Equal(bed.Now.AddDays(-200).ToString("d", culture), plain.LastLogonText);
        Assert.Empty(plain.ExactLastLogonText);
        Assert.Empty(plain.ChildrenText);

        Assert.False(Row(window, "Adam Admin").CanInclude);
        Assert.Equal("Privileged account", Row(window, "Adam Admin").ReasonsText);
        Assert.False(Row(window, "Chroniona Łódź").CanInclude);
        Assert.Equal("Protected from accidental deletion", Row(window, "Chroniona Łódź").ReasonsText);
        Assert.False(Row(window, "Wrócił Z Urlopu").CanInclude);
        Assert.Equal("Logged on since the note", Row(window, "Wrócił Z Urlopu").ReasonsText);

        // A box, but not for Select all eligible.
        Assert.True(Row(window, "Usługa Sieci").CanInclude);
        Assert.False(Row(window, "Usługa Sieci").IsEligible);
        Assert.Equal("Service account: check it by hand", Row(window, "Usługa Sieci").ReasonsText);

        // Child objects: no box while the switch is off.
        var bitlocker = Row(window, "WAW-BITLOCKER");
        Assert.False(bitlocker.CanInclude);
        Assert.Equal(2, bitlocker.ChildCount);
        Assert.Equal("BitLocker Recovery Information: 2", bitlocker.ChildrenText);
        Assert.Equal("Has child objects: switch on “Also delete child objects”", bitlocker.ReasonsText);
        bitlocker.IsIncluded = true;
        Assert.False(bitlocker.IsIncluded);

        Assert.Empty(bed.Session.Writes);
        Assert.DoesNotContain("Jan", plain.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("WAW", bitlocker.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectEligible_ChecksOnlyRowsWithoutRemarks_AndTheSwitchGivesChildRowsABox()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        AddAccounts(bed);
        using var window = await bed.OpenAndFindAsync();

        window.SelectEligibleCommand.Execute(null);
        Assert.Equal(["Jan Zwykły", "WAW-PUSTY"], QuarantineDeleteTestBed.Checked(window));
        Assert.Equal(2, window.IncludedCount);

        window.DeleteChildren = true;
        var bitlocker = Row(window, "WAW-BITLOCKER");
        Assert.True(bitlocker.CanInclude);
        Assert.False(bitlocker.IsIncluded);
        Assert.Equal("Has child objects: check it by hand", bitlocker.ReasonsText);
        window.SelectEligibleCommand.Execute(null);
        Assert.False(bitlocker.IsIncluded);

        QuarantineDeleteTestBed.Check(window, "WAW-BITLOCKER", "Usługa Sieci");
        window.SelectEligibleCommand.Execute(null);
        Assert.Equal(["Jan Zwykły", "Usługa Sieci", "WAW-BITLOCKER", "WAW-PUSTY"], QuarantineDeleteTestBed.Checked(window));
        Assert.Equal(4, window.IncludedCount);
        Assert.Contains("Checked: 4.", window.Totals, StringComparison.Ordinal);

        // Switched off: the box goes, and it is not checked again when the switch comes back.
        window.DeleteChildren = false;
        Assert.False(bitlocker.IsIncluded);
        window.DeleteChildren = true;
        Assert.False(bitlocker.IsIncluded);

        window.ClearCommand.Execute(null);
        Assert.Empty(QuarantineDeleteTestBed.Checked(window));
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task Find_NeedsAnAllowedOuAndDaysInRange_AndAChangeDropsTheList()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        bed.AddUser("Ewa", "Stała", noteDaysAgo: 40);
        using var window = bed.Open();
        await window.InitializeAsync();

        foreach (var refused in new[] { bed.Builder.DomainDn, bed.Builder.DomainControllersDn, bed.Builder.BuiltinDn })
        {
            await bed.ChooseQuarantineAsync(window, refused);
            Assert.StartsWith("The quarantine OU cannot be", window.Error, StringComparison.Ordinal);
            Assert.Equal("(not chosen)", window.QuarantineText);
        }

        await bed.ChooseQuarantineAsync(window);
        Assert.Null(window.Error);
        window.Days = 10;
        await window.ReadAgainCommand.ExecuteAsync(null);
        Assert.Equal("“In quarantine for more than (days)” must be from 30 to 3650.", window.Error);
        Assert.False(window.IsComplete);

        window.Days = 90;
        await QuarantineDeleteTestBed.FindAsync(window);
        Assert.Equal(["Jan Zwykły"], QuarantineDeleteTestBed.Names(window));

        window.Days = 30;
        Assert.False(window.IsComplete);
        Assert.Empty(window.Rows);
        await QuarantineDeleteTestBed.FindAsync(window);
        Assert.Equal(["Ewa Stała", "Jan Zwykły"], QuarantineDeleteTestBed.Names(window));

        await bed.ChooseQuarantineAsync(window, bed.Inner.Company.GroupsOu);
        Assert.Empty(window.Rows);
        await QuarantineDeleteTestBed.FindAsync(window);
        Assert.Empty(window.Rows);
        Assert.Equal("No account in the quarantine has a note old enough to be listed.", window.EmptyText);

        // The OU can be gone by the time of Find.
        await bed.ChooseQuarantineAsync(window);
        await bed.Session.DeleteAsync(bed.Quarantine, subtree: true, Ct);
        await window.ReadAgainCommand.ExecuteAsync(null);
        Assert.StartsWith("The quarantine OU cannot be", window.Error, StringComparison.Ordinal);
        Assert.False(window.IsComplete);
    }

    [Fact]
    public async Task Next_ReadsTheAccountsAgain_AndPlansNothingWhenOneChanged()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        var ola = bed.AddUser("Ola", "Włączona");
        var ewa = bed.AddUser("Ewa", "Usunięta");
        var piotr = bed.AddUser("Piotr", "Opis");
        var ala = bed.AddUser("Ala", "Logowana");
        bed.AddUser("Stała", "Osoba");
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);
        Assert.Equal(6, window.IncludedCount);

        bed.Session.SetValues(jan, Attr.Description, bed.Note(1));
        bed.Session.SetValues(ola, Attr.UserAccountControl, "512");
        await bed.Session.DeleteAsync(ewa, subtree: false, Ct);
        bed.Session.SetValues(piotr, Attr.Description, "Kadry", bed.Note(120));
        bed.Session.SetValues(ala, Attr.LastLogonTimestamp, ReviewScenario.FileTime(bed.Now.AddDays(-1)));
        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.Equal(
            "Changed since they were listed: 5. They are no longer checked. Check the list and choose Next again.",
            window.Status.Current.Message);
        Assert.Equal(["Stała Osoba"], QuarantineDeleteTestBed.Checked(window));
        Assert.True(Row(window, "Ola Włączona").IsGone);
        Assert.True(Row(window, "Ewa Usunięta").IsGone);
        Assert.False(Row(window, "Ewa Usunięta").CanInclude);
        Assert.Equal("Deleted, moved, enabled or its note removed since it was listed", Row(window, "Ewa Usunięta").ReasonsText);
        Assert.Equal("Logged on since the note", Row(window, "Ala Logowana").ReasonsText);
        Assert.False(Row(window, "Ala Logowana").CanInclude);
        Assert.False(Row(window, "Jan Zwykły").IsIncluded);
        Assert.Contains("No longer as listed: 2.", window.Totals, StringComparison.Ordinal);
        Assert.DoesNotContain(bed.Session.Writes, w => w.Kind == FakeOperationKind.Delete && w.ToString()!.Contains("Jan", StringComparison.Ordinal));

        // The rest can still be planned.
        var preview = await QuarantineDeleteTestBed.NextAsync(window);
        Assert.Single(preview.Plan.Objects);
    }

    [Fact]
    public async Task Next_ChecksTheQuarantineOuAgain()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();
        QuarantineDeleteTestBed.Check(window, "Jan Zwykły");
        await bed.Session.DeleteAsync(bed.Quarantine, subtree: true, Ct);

        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.StartsWith("The quarantine OU cannot be", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
    }

    [Fact]
    public async Task Next_PlansDeletes_TypedCountAlways_NoUndo_AndExecutes()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        var empty = bed.AddComputer("WAW-PUSTY");
        var computer = bed.AddComputer("WAW-BITLOCKER");
        var key = bed.AddRecoveryKey(computer);
        using var window = await bed.OpenAndFindAsync();
        window.DeleteChildren = true;
        QuarantineDeleteTestBed.Check(window, "Jan Zwykły", "WAW-PUSTY", "WAW-BITLOCKER");

        var preview = await QuarantineDeleteTestBed.NextAsync(window);

        Assert.Equal("Delete quarantined accounts (3)", preview.ChangeTitle);
        Assert.False(preview.IsExecuteDefault);
        Assert.Equal(3, preview.Plan.ExecutableCount);
        Assert.All(preview.Plan.Objects, o => Assert.Equal(ChangeAction.Delete, Assert.Single(o.Changes).Action));
        Assert.Equal(
            [false, false, true],
            preview.Plan.Objects.OrderBy(o => o.DisplayName == "WAW-BITLOCKER").ThenBy(o => o.DisplayName).Select(o => o.Changes[0].DeleteSubtree));
        Assert.Contains(
            "The program cannot undo a delete. Only the AD Recycle Bin can bring the objects back, child objects together with their parent.",
            preview.Notes);
        Assert.Contains("BitLocker recovery information objects deleted together with the computers: 1.", preview.Notes);
        Assert.Contains(preview.Notes, n => n.StartsWith("The list of domain controllers could not be read", StringComparison.Ordinal));
        Assert.Contains("Child objects deleted together with this account: 1.", WizardTestBed.PreviewText(preview), StringComparison.Ordinal);
        Assert.Equal("contoso.test/Firma/Kwarantanna", window.QuarantineText);

        // Even three objects are typed.
        await preview.ExecuteCommand.ExecuteAsync(null);
        var asked = Assert.Single(bed.Inner.Harness.Dialogs.TypedConfirmations);
        Assert.Equal("3", asked.Expected);
        Assert.Contains("contoso.test", asked.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Recycle Bin is not enabled", asked.Message, StringComparison.Ordinal);
        Assert.Empty(bed.Session.Writes);

        await bed.ExecuteAsync(preview);

        Assert.True(preview.IsResultsStep);
        Assert.All(new[] { jan, empty, computer, key }, dn => Assert.False(bed.Session.Exists(dn), dn));
        Assert.True(bed.Session.Exists(bed.Quarantine));
        Assert.Empty(bed.Inner.Harness.Dialogs.ConfirmDestructive);
        Assert.False(preview.UndoCommand.CanExecute(null));
        Assert.Null(preview.Status.Current.Action);
        Assert.True(window.ChangedDirectory);
        Assert.False(window.BackCommand.CanExecute(null));
        Assert.Contains(bed.Inner.Harness.AuditLog.Entries, e => e.Action == nameof(ChangeAction.Delete) && e.Succeeded);
    }

    [Fact]
    public async Task ThePreview_SaysHowLongTheRecycleBinKeepsObjects()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        var parent = bed.Session.Info.ConfigurationNamingContext;
        bed.Session.Seed(parent, new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "configuration" } });
        foreach (var name in new[] { "Services", "Windows NT" })
        {
            parent = bed.Session.Seed($"CN={name},{parent}", new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "container" } });
        }

        bed.Session.Seed($"CN=Directory Service,{parent}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "nTDSService" },
            [Attr.MsDsDeletedObjectLifetime] = 180,
            [Attr.TombstoneLifetime] = 180,
        });
        using var window = await bed.OpenAndFindAsync();
        QuarantineDeleteTestBed.Check(window, "Jan Zwykły");

        var preview = await QuarantineDeleteTestBed.NextAsync(window);

        Assert.Contains(
            "The program cannot undo a delete. Only the AD Recycle Bin can bring the objects back, for 180 days, child objects together with their parent.",
            preview.Notes);
    }

    [Theory]
    [InlineData("en-US", "Warning: the AD Recycle Bin is not enabled", "The AD Recycle Bin is not enabled. The accounts (2) of the domain contoso.test")]
    [InlineData("pl-PL", "Uwaga: Kosz usługi Active Directory nie jest włączony", "Kosz usługi Active Directory nie jest włączony. Konta w domenie contoso.test (2)")]
    public async Task WithoutTheRecycleBin_TheWindowWarns_AndExecuteAsksTwice(string culture, string warning, string question)
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync(CultureInfo.GetCultureInfo(culture));
        var jan = bed.AddUser("Jan", "Zwykły");
        var ewa = bed.AddUser("Ewa", "Stała");
        bed.Session.Info = bed.Session.Info with { RecycleBinEnabled = false };
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);

        Assert.True(window.IsRecycleBinOff);
        Assert.StartsWith(warning, window.RecycleBinText, StringComparison.Ordinal);
        var preview = await QuarantineDeleteTestBed.NextAsync(window);
        Assert.StartsWith(warning, preview.Notes[0], StringComparison.Ordinal);
        Assert.DoesNotContain(preview.Notes, n => n.Contains("cannot undo", StringComparison.Ordinal) || n.Contains("nie może cofnąć", StringComparison.Ordinal));

        // No: nothing is deleted. It is a destructive question, so Enter declines.
        await bed.ExecuteAsync(preview);
        var dialogs = bed.Inner.Harness.Dialogs;
        Assert.StartsWith(warning, Assert.Single(dialogs.TypedConfirmations).Message, StringComparison.Ordinal);
        Assert.Contains(dialogs.Shown, s => s.StartsWith("confirm:" + question, StringComparison.Ordinal));
        Assert.Equal([true], dialogs.ConfirmDestructive);
        Assert.Empty(bed.Session.Writes);
        Assert.True(preview.IsPreviewStep);
        Assert.True(preview.ExecuteCommand.CanExecute(null));

        dialogs.ConfirmAnswers.Enqueue(true);
        await bed.ExecuteAsync(preview);

        Assert.True(preview.IsResultsStep);
        Assert.False(bed.Session.Exists(jan));
        Assert.False(bed.Session.Exists(ewa));
        Assert.False(preview.UndoCommand.CanExecute(null));
    }

    [Fact]
    public async Task BeforeExecute_AChangeSinceThePlan_DeletesNothing()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        var ewa = bed.AddUser("Ewa", "Stała");
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);
        var preview = await QuarantineDeleteTestBed.NextAsync(window);

        bed.Session.SetValues(jan, Attr.UserAccountControl, "512");
        await bed.ExecuteAsync(preview);

        Assert.True(preview.IsPreviewStep);
        Assert.Empty(bed.Session.Writes);
        Assert.True(bed.Session.Exists(ewa));
        Assert.Equal(
            "Changed since the plan was made: 1. Nothing was deleted. Choose Back and check the list.", preview.Status.Current.Message);
        Assert.Equal(PageStatusKind.Attention, preview.Status.Current.Kind);
        Assert.False(preview.ExecuteCommand.CanExecute(null));

        Assert.True(window.BackCommand.CanExecute(null));
        window.BackCommand.Execute(null);
        Assert.True(window.IsDetailsStep);
        Assert.True(Row(window, "Jan Zwykły").IsGone);
        Assert.Equal(["Ewa Stała"], QuarantineDeleteTestBed.Checked(window));
        var again = await QuarantineDeleteTestBed.NextAsync(window);
        Assert.Single(again.Plan.Objects);
    }

    [Fact]
    public async Task BeforeExecute_AChildAddedSinceThePlan_DeletesNothing()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var computer = bed.AddComputer("WAW-PUSTY");
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);
        var preview = await QuarantineDeleteTestBed.NextAsync(window);

        var key = bed.AddRecoveryKey(computer);
        await bed.ExecuteAsync(preview);

        Assert.True(bed.Session.Exists(computer));
        Assert.True(bed.Session.Exists(key));
        Assert.StartsWith("Changed since the plan was made", preview.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(1, Row(window, "WAW-PUSTY").ChildCount);
        Assert.False(Row(window, "WAW-PUSTY").IsIncluded);
    }

    [Fact]
    public async Task BeforeExecute_AFailedRead_DeletesNothing_AndCanBeTriedAgain()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);
        var preview = await QuarantineDeleteTestBed.NextAsync(window);
        bed.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);

        await bed.ExecuteAsync(preview);

        Assert.True(bed.Session.Exists(jan));
        Assert.Equal(PageStatusKind.Error, preview.Status.Current.Kind);
        Assert.StartsWith("The accounts could not be read again, so nothing was deleted", preview.Status.Current.Message, StringComparison.Ordinal);
        Assert.True(preview.ExecuteCommand.CanExecute(null));

        await bed.ExecuteAsync(preview);
        Assert.False(bed.Session.Exists(jan));
    }

    [Fact]
    public async Task BeforeExecute_CanBeStopped_AndGoingBackMeanwhileDeletesNothing()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        var session = bed.Session;
        DomainControllerSeed.Add(session, "dc02.contoso.test");
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hold = false;
        bed.Inner.Harness.ConnectToServer = async (_, server, ct) =>
        {
            if (hold)
            {
                asked.TrySetResult();
                await answer.Task.WaitAsync(ct).ConfigureAwait(false);
            }

            return new HookedSession(new FakeDomainControllerSession(session, server));
        };
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);
        var preview = await QuarantineDeleteTestBed.NextAsync(window);

        hold = true;
        bed.Inner.Harness.Dialogs.TypedConfirmAnswers.Enqueue(true);
        var executing = preview.ExecuteCommand.ExecuteAsync(null);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal("Reading the accounts again…", preview.Status.Current.Message);
        Assert.False(preview.ExecuteCommand.CanExecute(null));
        // What makes the window's Execute button the Cancel of this read, although the step is still the preview.
        Assert.True(preview.Status.IsWorking);
        Assert.True(preview.IsPreviewStep);
        var stop = Assert.IsType<PageStatusAction>(preview.Status.Current.Action);
        stop.Command.Execute(stop.Parameter);
        await executing.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.True(bed.Session.Exists(jan));
        Assert.Equal("Reading the accounts again was stopped: nothing was deleted.", preview.Status.Current.Message);
        Assert.False(preview.Status.IsWorking);
        Assert.True(preview.IsPreviewStep);
        Assert.True(preview.ExecuteCommand.CanExecute(null));

        // Back while the accounts are read: the preview is gone, nothing runs.
        asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Inner.Harness.Dialogs.TypedConfirmAnswers.Enqueue(true);
        var second = preview.ExecuteCommand.ExecuteAsync(null);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        window.BackCommand.Execute(null);
        Assert.True(window.IsDetailsStep);
        answer.TrySetResult();
        await second.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.True(bed.Session.Exists(jan));
    }

    [Fact]
    public async Task ADomainControllerThatFails_OnlyAddsANote()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        DomainControllerSeed.Add(bed.Session, "dc02.contoso.test");
        DomainControllerSeed.Add(bed.Session, "dc03.contoso.test");
        var session = bed.Session;
        bed.Inner.Harness.ConnectToServer = (_, server, _) => server == "dc03.contoso.test"
            ? throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "dc03 is down")
            : Task.FromResult<IDirectorySession>(new HookedSession(new FakeDomainControllerSession(session, server)));
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);

        var preview = await QuarantineDeleteTestBed.NextAsync(window);

        Assert.Contains(
            "The exact last logon was read on 2 of 3 domain controllers: an account that signed in only on one of the others may still be in use.",
            preview.Notes);
        Assert.Equal("never", Row(window, "Jan Zwykły").ExactLastLogonText);
        await bed.ExecuteAsync(preview);
        Assert.False(bed.Session.Exists(jan));
    }

    [Theory]
    [MemberData(nameof(ControllerListUnreadTests.Unreadable), MemberType = typeof(ControllerListUnreadTests))]
    public async Task BeforeExecute_WithTheListOfDomainControllersLost_DeletesNothing(DirectoryErrorKind kind)
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        var session = bed.Session;
        DomainControllerSeed.Add(session, "dc02.contoso.test");
        bed.Inner.Harness.ConnectToServer = (_, server, _) => Task.FromResult<IDirectorySession>(new FakeDomainControllerSession(session, server));
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);
        var preview = await QuarantineDeleteTestBed.NextAsync(window);
        ControllerListUnreadTests.BreakDomainControllerList(session, kind);

        await bed.ExecuteAsync(preview);

        Assert.True(session.Exists(jan));
        Assert.False(preview.ExecuteCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Attention, preview.Status.Current.Kind);
        Assert.StartsWith("The last logon could not be checked again on every domain controller", preview.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Quarantine.Delete.FewerDomainControllers", preview.Status.Current.Log.ToString());

        // The next preview says that only the window's DC was asked, so does the column, and it runs.
        window.BackCommand.Execute(null);
        var again = await QuarantineDeleteTestBed.NextAsync(window);
        Assert.Contains("The list of domain controllers could not be read: only the domain controller of this window was asked about the last logon.", again.Notes);
        Assert.Equal($"never on {session.Info.Server} (other DCs not asked)", QuarantineDeleteTestBed.Row(window, "Jan Zwykły").ExactLastLogonText);
        await bed.ExecuteAsync(again);
        Assert.False(session.Exists(jan));
    }

    [Fact]
    public async Task BeforeExecute_WithADomainControllerThatStoppedAnswering_DeletesNothing()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        var session = bed.Session;
        DomainControllerSeed.Add(session, "dc02.contoso.test");
        var down = false;
        bed.Inner.Harness.ConnectToServer = (_, server, _) => down
            ? throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "dc02 is down")
            : Task.FromResult<IDirectorySession>(new FakeDomainControllerSession(session, server));
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);
        var preview = await QuarantineDeleteTestBed.NextAsync(window);
        down = true;

        await bed.ExecuteAsync(preview);

        Assert.True(session.Exists(jan));
        Assert.False(preview.ExecuteCommand.CanExecute(null));
        Assert.Equal("Quarantine.Delete.FewerDomainControllers", preview.Status.Current.Log.ToString());
    }

    [Theory]
    [MemberData(nameof(ControllerListUnreadTests.Unreadable), MemberType = typeof(ControllerListUnreadTests))]
    public async Task TheExactLastLogonCell_WithoutTheListOfDomainControllers_SaysTheOthersWereNotAsked(DirectoryErrorKind kind)
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var logon = bed.Now.AddDays(-200);
        bed.AddUser("Jan", "Zwykły", values: [(Attr.LastLogon, ReviewScenario.FileTime(logon))]);
        bed.AddUser("Ewa", "Stała");
        ControllerListUnreadTests.BreakDomainControllerList(bed.Session, kind);
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);

        await QuarantineDeleteTestBed.NextAsync(window);

        Assert.Equal(
            $"{TimeZoneInfo.ConvertTime(logon, bed.Inner.Harness.Time.LocalTimeZone).DateTime.ToString("g", CultureInfo.GetCultureInfo("en-US"))} (other DCs not asked)",
            QuarantineDeleteTestBed.Row(window, "Jan Zwykły").ExactLastLogonText);
        Assert.Equal($"never on {bed.Session.Info.Server} (other DCs not asked)", QuarantineDeleteTestBed.Row(window, "Ewa Stała").ExactLastLogonText);
    }

    [Fact]
    public async Task ALogonOnAnotherDomainController_StopsNext()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        bed.AddUser("Ewa", "Stała");
        var session = bed.Session;
        DomainControllerSeed.Add(session, "dc02.contoso.test");
        bed.Inner.Harness.ConnectToServer = (_, server, _) =>
        {
            var other = new HookedSession(new FakeDomainControllerSession(session, server));
            other.Extra[jan] = (Attr.LastLogon, ReviewScenario.FileTime(bed.Now.AddDays(-2)));
            return Task.FromResult<IDirectorySession>(other);
        };
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);

        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.StartsWith("Changed since they were listed: 1.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Logged on since the note", Row(window, "Jan Zwykły").ReasonsText);
        Assert.Equal(bed.Now.AddDays(-2).ToString("g", CultureInfo.GetCultureInfo("en-US")), Row(window, "Jan Zwykły").ExactLastLogonText);
        Assert.Equal("never", Row(window, "Ewa Stała").ExactLastLogonText);
        Assert.Equal(["Ewa Stała"], QuarantineDeleteTestBed.Checked(window));
    }

    [Fact]
    public async Task TheSettings_KeepTheOuAndTheDaysOnly()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        var settings = bed.Inner.Harness.Settings;

        using (var window = await bed.OpenAndFindAsync())
        {
            Assert.Equal("OU=Kwarantanna,OU=Firma,{domain}", settings.Current.InactiveAccounts.QuarantineContainer);
            Assert.Null(settings.Current.InactiveAccounts.DeleteAfterDays);
            window.DeleteChildren = true;
            window.Days = 45;
            await QuarantineDeleteTestBed.FindAsync(window);
            Assert.Equal(45, settings.Current.InactiveAccounts.DeleteAfterDays);
            window.Days = 5;
            await window.ReadAgainCommand.ExecuteAsync(null);
            Assert.Equal(45, settings.Current.InactiveAccounts.DeleteAfterDays);
        }

        using var again = bed.Open();
        Assert.Equal(45, again.Days);
        Assert.Equal("contoso.test/Firma/Kwarantanna", again.QuarantineText);
        Assert.False(again.DeleteChildren);

        // Values of a hand-edited file are brought into range.
        var repaired = new InactiveAccountsSettings { DeleteAfterDays = 1 };
        repaired.Normalize();
        Assert.Equal(QuarantineDeleteRules.MinDays, repaired.DeleteAfterDays);
    }

    [Fact]
    public async Task TheEndOfTheSession_StopsEverything()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();
        window.SelectEligibleCommand.Execute(null);
        var preview = await QuarantineDeleteTestBed.NextAsync(window);

        await bed.Inner.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.False(preview.ExecuteCommand.CanExecute(null));
        Assert.False(window.ReadAgainCommand.CanExecute(null));
        Assert.False(window.ChooseQuarantineCommand.CanExecute(null));
        Assert.False(window.SelectEligibleCommand.CanExecute(null));
        Assert.False(window.PropertiesCommand.CanExecute(window.Rows[0]));
        Assert.False(window.BackCommand.CanExecute(null));
    }

    [Fact]
    public async Task Properties_AndTheLanguage()
    {
        var bed = await QuarantineDeleteTestBed.CreateAsync();
        var jan = bed.AddUser("Jan", "Zwykły");
        using var window = await bed.OpenAndFindAsync();
        Assert.False(window.PropertiesCommand.CanExecute(null));

        window.SelectedRow = window.Rows[0];
        await window.PropertiesCommand.ExecuteAsync(null);
        Assert.Equal([jan], bed.Inner.Harness.Dialogs.PropertiesShown);

        bed.Inner.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal("Usuwanie kont z kwarantanny", window.WindowTitle);
        Assert.Equal("Użytkownik", Row(window, "Jan Zwykły").TypeText);
        Assert.StartsWith("Na liście", window.Totals, StringComparison.Ordinal);
    }
}
