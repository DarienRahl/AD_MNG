using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Wizards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The "copy memberships" window (docs/dev/p3-wizards.md 5, 9, 11) over the real engines and the fake directory: the groups
/// and targets, the object picker, the plan into preview, execution, undo and <em>Back</em>, a failed read and the session.
/// </summary>
public sealed class CopyMembershipsViewModelTests
{
    /// <summary>
    /// Anna is a member of GG_IT (with Jan), an open project group and a protected one; Jan and the workstation are the
    /// targets.
    /// </summary>
    private sealed class Bed
    {
        private Bed(WizardTestBed bed)
        {
            Test = bed;
            var builder = bed.Builder;
            var company = bed.Company;
            Project = builder.AddGroup("GG_Projekt_Żółw", company.GroupsOu);
            Protected = builder.AddGroup("GG_Admini_Serwerów", company.GroupsOu, attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
            builder.AddMembers(company.GroupIt, bed.Anna);
            builder.AddMembers(Project, bed.Anna);
            builder.AddMembers(Protected, bed.Anna);
            bed.Session.ClearOperations();
        }

        public WizardTestBed Test { get; }

        public string Project { get; }

        public string Protected { get; }

        public string Jan => Test.Company.JanKowalski;

        public string GroupIt => Test.Company.GroupIt;

        public static async Task<Bed> CreateAsync(CultureInfo? culture = null) => new(await WizardTestBed.CreateAsync(culture));

        public Task<CopyMembershipsViewModel> OpenAsync(params string[] targets) => Test.OpenMembershipsAsync(Test.Anna, targets);

        public bool IsMember(string group, string account) =>
            Test.Session.GetValues(group, Attr.Member).Contains(account, StringComparer.OrdinalIgnoreCase);
    }

    private static MembershipGroupRow Group(CopyMembershipsViewModel window, string name) => window.Groups.Single(g => g.Name == name);

    [Fact]
    public async Task TheSourceItsGroupsAndTheTargets_AreRead()
    {
        var bed = await Bed.CreateAsync();
        var company = bed.Test.Company;

        using var window = await bed.OpenAsync(bed.Jan, bed.Test.Anna, company.Computer1);

        Assert.True(window.IsReady);
        Assert.Equal("Copy memberships: Anna Kowalska", window.WindowTitle);
        Assert.Equal("Anna Kowalska", window.SourceName);
        Assert.Equal("anna.kowalska", window.SourceLogonName);
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", window.SourcePath);
        Assert.Equal(["GG_Admini_Serwerów", "GG_IT", "GG_Projekt_Żółw"], window.Groups.Select(g => g.Name).Order(StringComparer.OrdinalIgnoreCase));

        // The source is not a target even when it was selected.
        Assert.Equal([bed.Jan, company.Computer1], window.Targets.Select(t => t.DistinguishedName));
        Assert.Equal("User", window.Targets[0].KindText);
        Assert.All(window.Targets, t => Assert.True(t.CanReceive));

        var protectedRow = Group(window, "GG_Admini_Serwerów");
        Assert.True(protectedRow.IsPrivileged);
        Assert.False(protectedRow.IsSelected);
        Assert.Equal("Privileged group: check it to include it.", protectedRow.Note);
        Assert.Equal("contoso.test/Firma/Grupy", protectedRow.Path);
        Assert.True(Group(window, "GG_Projekt_Żółw").IsSelected);
        var it = Group(window, "GG_IT");
        Assert.Equal(1, it.AlreadyInCount);
        Assert.Equal("Already a member: 1 of 2", it.AlreadyText);
        Assert.Equal("Already a member: 0 of 2", protectedRow.AlreadyText);
        Assert.Equal("Groups: 3, chosen: 2. Accounts to add: 2.", window.Status.Current.Message);
        Assert.Contains(window.NotCopied, r => r.Name == "Domain Users");
        Assert.True(window.NextCommand.CanExecute(null));
        Assert.Empty(bed.Test.Session.Writes);
        Assert.Equal(0, bed.Test.Harness.Connector.GlobalCatalogConnectCount);
    }

    [Fact]
    public async Task ThePicker_AddsAccountsOnce_NeverTheSource_AndOnesCanBeRemoved()
    {
        var bed = await Bed.CreateAsync();
        var company = bed.Test.Company;
        using var window = await bed.OpenAsync();
        Assert.Empty(window.Targets);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.Empty(Group(window, "GG_IT").AlreadyText);
        bed.Test.Harness.Dialogs.PickedObjects.Enqueue([bed.Test.Anna, bed.Jan, company.Computer1]);

        await window.AddTargetsCommand.ExecuteAsync(null);

        Assert.Equal([bed.Jan, company.Computer1], window.Targets.Select(t => t.DistinguishedName));
        Assert.Equal("The source account cannot be a target.", window.Error);
        Assert.Equal(1, Group(window, "GG_IT").AlreadyInCount);
        Assert.True(window.NextCommand.CanExecute(null));

        bed.Test.Harness.Dialogs.PickedObjects.Enqueue([bed.Jan]);
        await window.AddTargetsCommand.ExecuteAsync(null);
        Assert.Equal(2, window.Targets.Count);
        Assert.Null(window.Error);

        window.RemoveTargetCommand.Execute(window.Targets.Single(t => t.DistinguishedName == bed.Jan));

        Assert.Equal([company.Computer1], window.Targets.Select(t => t.DistinguishedName));
        Assert.Equal(0, Group(window, "GG_IT").AlreadyInCount);
        Assert.Equal("Groups: 3, chosen: 2. Accounts to add: 1.", window.Status.Current.Message);
    }

    [Fact]
    public async Task ATargetThatCannotReceive_SaysWhy_AndIsNotPlanned()
    {
        var bed = await Bed.CreateAsync();

        using var window = await bed.OpenAsync(bed.Jan, bed.GroupIt, "CN=Nobody," + bed.Test.Company.ItOu);

        var group = window.Targets.Single(t => t.DistinguishedName == bed.GroupIt);
        Assert.False(group.CanReceive);
        Assert.Equal("The operation does not apply to this object.", group.Note);
        Assert.False(window.Targets.Single(t => t.Name == "Nobody").CanReceive);
        Assert.Equal("Groups: 3, chosen: 2. Accounts to add: 1.", window.Status.Current.Message);

        var preview = await WizardTestBed.NextAsync(window);

        Assert.Equal(bed.Jan, Assert.Single(preview.Plan.Objects).DistinguishedName);
    }

    [Fact]
    public async Task Next_AddsOnly_Undo_RemovesWhatWasAdded_AndBack()
    {
        var bed = await Bed.CreateAsync();
        using var window = await bed.OpenAsync(bed.Jan);
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);

        var preview = await WizardTestBed.NextAsync(window);

        Assert.Equal("Copy memberships of Anna Kowalska", preview.ChangeTitle);
        Assert.False(preview.IsExecuteDefault);
        Assert.Empty(bed.Test.Session.Writes);

        await WizardTestBed.ExecuteAsync(preview);

        Assert.True(bed.IsMember(bed.Project, bed.Jan));
        Assert.True(bed.IsMember(bed.GroupIt, bed.Jan));
        Assert.False(bed.IsMember(bed.Protected, bed.Jan));
        Assert.False(window.BackCommand.CanExecute(null));

        await WizardTestBed.UndoAsync(preview);

        // GG_IT already had Jan: the undo leaves him in it.
        Assert.False(bed.IsMember(bed.Project, bed.Jan));
        Assert.True(bed.IsMember(bed.GroupIt, bed.Jan));
        Assert.True(window.BackCommand.CanExecute(null));
        window.BackCommand.Execute(null);
        Assert.True(window.IsDetailsStep);
        Assert.Equal(3, window.Groups.Count);

        await window.CancelCommand.ExecuteAsync(null);
        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task APrivilegedGroupThatIsChecked_IsAWarning_AndNothingToChangeStaysOnTheFields()
    {
        var bed = await Bed.CreateAsync();
        using var window = await bed.OpenAsync(bed.Jan);
        Group(window, "GG_Admini_Serwerów").IsSelected = true;

        var preview = await WizardTestBed.NextAsync(window);

        Assert.Contains("The account joins the privileged group “GG_Admini_Serwerów”.", WizardTestBed.PreviewText(preview), StringComparison.Ordinal);
        window.BackCommand.Execute(null);

        Group(window, "GG_Admini_Serwerów").IsSelected = false;
        Group(window, "GG_Projekt_Żółw").IsSelected = false;
        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.Equal("There is nothing to change.", window.Status.Current.Message);

        Group(window, "GG_IT").IsSelected = false;
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task ASourceThatCannotBeCopied_SaysWhy()
    {
        var bed = await Bed.CreateAsync();

        using var window = await bed.Test.OpenMembershipsAsync(bed.GroupIt, bed.Jan);

        Assert.False(window.IsReady);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("The memberships of “GG_IT” cannot be copied", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.False(window.AddTargetsCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task AFailedRead_KeepsTheChosenAccounts_ForTheNextTry()
    {
        var bed = await Bed.CreateAsync();
        bed.Test.Session.FailNext(FakeOperationKind.Get, bed.Test.Anna, DirectoryErrorKind.AccessDenied);

        using var window = await bed.OpenAsync(bed.Jan);

        Assert.False(window.IsReady);
        Assert.StartsWith("Could not read the data", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Empty(window.Targets);

        await window.ReadAgainCommand.ExecuteAsync(null);

        Assert.True(window.IsReady);
        Assert.Equal([bed.Jan], window.Targets.Select(t => t.DistinguishedName));
    }

    [Fact]
    public async Task AccountsThatCannotBeRead_AreNotAdded()
    {
        var bed = await Bed.CreateAsync();
        using var window = await bed.OpenAsync();
        bed.Test.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);
        bed.Test.Harness.Dialogs.PickedObjects.Enqueue([bed.Jan]);

        await window.AddTargetsCommand.ExecuteAsync(null);

        Assert.Empty(window.Targets);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.True(window.CanEdit);
    }

    [Fact]
    public async Task TheTextsFollowTheLanguage_AndTheSessionEnds()
    {
        var bed = await Bed.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        using var window = await bed.OpenAsync(bed.Jan);
        Assert.Equal("Kopiowanie członkostw: Anna Kowalska", window.WindowTitle);
        Assert.Equal("Należy już: 1 z 1", Group(window, "GG_IT").AlreadyText);
        Assert.Equal("Użytkownik", window.Targets[0].KindText);

        bed.Test.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Already a member: 1 of 1", Group(window, "GG_IT").AlreadyText);
        Assert.Equal("User", window.Targets[0].KindText);
        Assert.DoesNotContain("Anna", window.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Jan", window.Targets[0].ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("GG_IT", Group(window, "GG_IT").ToString(), StringComparison.Ordinal);

        await bed.Test.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.False(window.CanEdit);
        Assert.False(window.AddTargetsCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);
    }
}
