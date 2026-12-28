using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.GroupSync;
using AdMng.Core.PasteList;
using AdMng.Presentation.GroupSync;
using static AdMng.Presentation.Tests.GroupSync.GroupSyncTestBed;

namespace AdMng.Presentation.Tests.GroupSync;

/// <summary>The group, a list source, the comparison and removing (docs/dev/p3-group-sync.md 3, 6, 7 and 11).</summary>
public sealed class GroupSyncViewModelTests
{
    [Fact]
    public async Task ANewWindow_HasNoGroup_AndUsersOnly()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = bed.Create();

        Assert.True(window.IsSetupStep);
        Assert.False(window.HasGroup);
        Assert.Equal("(not chosen)", window.GroupText);
        Assert.Equal(GroupSyncSourceKind.List, window.SourceKind);
        Assert.True(window.IncludeUsers);
        Assert.False(window.IncludeComputers || window.IncludeGroups || window.IncludeContacts);
        Assert.Equal(window.Types, window.List.Types);
        Assert.False(window.EnabledOnly);
        Assert.False(window.RemoveMissing);
        Assert.False(window.HasComparison);
        Assert.False(window.CompareCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.BackCommand.CanExecute(null));
        Assert.True(window.PickGroupCommand.CanExecute(null));
        Assert.Same(window.List.Status, window.Status.Front);
        Assert.Empty(bed.Session.Operations);
    }

    [Fact]
    public async Task SelectGroup_ReadsItsNameLocationAndPrivilege()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = bed.Create();

        await window.SelectGroupAsync(bed.Company.GroupIt);

        Assert.Equal("GG_IT", window.GroupText);
        Assert.Equal("contoso.test/Firma/Grupy", window.GroupLocation);
        Assert.Null(window.PrivilegeWarning);
        Assert.Equal(GroupSyncPrivilegeLevel.None, window.PrivilegeLevel);
        Assert.False(window.IsReadingGroup);

        await window.SelectGroupAsync(bed.Harness.Builder.DomainAdminsDn);

        Assert.Equal(GroupSyncPrivilegeLevel.Privileged, window.PrivilegeLevel);
        Assert.Contains("Domain Admins is a privileged group", window.PrivilegeWarning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectGroup_OfAGroupInAPrivilegedOne_SaysThroughWhich()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var nested = bed.Harness.Builder.AddGroup("Zastępcy", bed.Company.GroupsOu);
        bed.Harness.Builder.AddMembers(bed.Harness.Builder.DomainAdminsDn, nested);
        using var window = bed.Create();

        await window.SelectGroupAsync(nested);

        Assert.Equal(GroupSyncPrivilegeLevel.Privileged, window.PrivilegeLevel);
        Assert.Equal(
            "The group Zastępcy belongs to the privileged group Domain Admins: its members have the rights of that group.",
            window.PrivilegeWarning);
    }

    [Fact]
    public async Task SelectGroup_OfAnythingElse_LeavesNone()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();

        await window.SelectGroupAsync(bed.Jan);

        Assert.False(window.HasGroup);
        Assert.Null(window.GroupDn);
        Assert.Contains("not a group of this domain", window.Status.Current.Message, StringComparison.Ordinal);
        await ListAsync(window, "jan.kowalski");
        Assert.False(window.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task PickGroup_SelectsTheGroupTheOperatorChose()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = bed.Create();

        await window.PickGroupCommand.ExecuteAsync(null);
        Assert.False(window.HasGroup);

        bed.Harness.Dialogs.PickedObjects.Enqueue([bed.Company.GroupSales]);
        await window.PickGroupCommand.ExecuteAsync(null);

        Assert.Equal("GG_Sprzedaz", window.GroupText);
    }

    [Fact]
    public async Task AList_GivesAddKeepRemoveAndUnresolvedRows()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await ListAsync(window, "jan.kowalski\nmalgorzata.wojcik\nnikt");

        await CompareAsync(window);

        Assert.Equal(["Małgorzata Wójcik"], Names(window, GroupSyncRowResult.Add));
        Assert.Equal(["Łukasz Wiśniewski"], Names(window, GroupSyncRowResult.Remove));
        Assert.Equal(["Jan Kowalski"], Names(window, GroupSyncRowResult.Keep));
        Assert.Equal(["nikt"], Names(window, GroupSyncRowResult.Unresolved));
        Assert.Empty(Names(window, GroupSyncRowResult.LeftAlone));
        Assert.Equal(1, window.AddCount);
        Assert.Equal(1, window.RemoveCount);
        Assert.Equal(1, window.KeepCount);
        Assert.Equal(0, window.LeftAloneCount);
        Assert.Equal(1, window.UnresolvedCount);
        Assert.Equal("To add: 1. Staying: 1. Not in the source: 1. Left alone: 0. Unresolved entries: 1.", window.Summary);
        Assert.Equal(window.Summary, window.Status.Current.Message);
        Assert.Equal(["Not found: 1."], window.GapTexts);
        Assert.Null(window.Status.Front);

        var unresolved = Row(window, "nikt");
        Assert.Equal("Unresolved", unresolved.ResultText);
        Assert.Equal("Not found", unresolved.ReasonText);
        Assert.Equal(string.Empty, unresolved.TypeText);
        var add = Row(window, "Małgorzata Wójcik");
        Assert.Equal("User", add.TypeText);
        Assert.Equal("malgorzata.wojcik", add.LogonName);
        Assert.Equal("contoso.test/Firma/Pracownicy/Księgowość", add.Location);
        Assert.False(add.IsDisabled);
    }

    [Fact]
    public async Task TheFilter_LimitsTheRowsToOneResult()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");

        Assert.Equal(["All (3)", "To add (1)", "Not in the source (1)", "Stays (1)", "Left alone (0)", "Unresolved (0)"],
            window.ResultFilters.Select(f => f.Text));
        window.ResultFilter = GroupSyncRowResult.Remove;
        Assert.Equal(["Łukasz Wiśniewski"], window.Rows.Select(r => r.Name));

        window.ResultFilter = null;
        Assert.Equal(3, window.Rows.Count);
    }

    [Fact]
    public async Task RemovingIsOffByDefault_AndNextPlansTheAddsOnly()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");

        Assert.True(window.CanRemoveMissing);
        Assert.False(window.RemoveMissing);
        Assert.Equal("Remove the members that are not in the source (1)", window.RemoveMissingText);
        Assert.False(window.NeedsAcknowledgement);
        Assert.Null(window.RemovalNote);

        var preview = await NextAsync(window);

        var step = Assert.Single(Assert.Single(preview.Plan.Objects).Changes);
        Assert.Equal(ChangeAction.AddMember, step.Action);
        Assert.Equal(["Members that are not in the source stay in the group: 1."], preview.Notes);
        Assert.False(preview.IsExecuteDefault);
        Assert.Same(preview.Status, window.Status.Front);
        await ExecuteAsync(preview);
        Assert.Empty(bed.Harness.Dialogs.TypedConfirmations);
        Assert.Equal(Ordered(bed.Jan, bed.Lukasz, bed.Malgorzata), bed.Members(bed.Company.GroupIt));
    }

    [Fact]
    public async Task Removing_WithoutGaps_TakesNoAcknowledgement_AndAddsComeFirst()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");

        window.RemoveMissing = true;

        Assert.False(window.NeedsAcknowledgement);
        Assert.Null(window.RemovesAllWarning);
        var preview = await NextAsync(window);
        Assert.Equal(
            [ChangeAction.AddMember, ChangeAction.RemoveMember],
            preview.Plan.Objects.SelectMany(o => o.Changes).Select(c => c.Action));
        Assert.All(preview.Plan.Objects.SelectMany(o => o.Changes), c => Assert.Empty(c.Attributes));
        await ExecuteAsync(preview);
        Assert.Equal(Ordered(bed.Jan, bed.Malgorzata), bed.Members(bed.Company.GroupIt));
    }

    [Fact]
    public async Task Removing_WithUnresolvedEntries_NeedsTheAcknowledgement()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nnikt\n??");

        Assert.Equal(GroupSyncPrivilegeLevel.None, window.PrivilegeLevel);
        Assert.Contains("Members they stand for would be removed", window.RemovalNote, StringComparison.Ordinal);
        Assert.False(window.NeedsAcknowledgement);
        Assert.False(window.NextCommand.CanExecute(null));

        window.RemoveMissing = true;

        Assert.True(window.NeedsAcknowledgement);
        Assert.Equal(
            "I understand: unresolved entries: 2, parts of the list left out: 0. Members they stand for will be removed.",
            window.AcknowledgeText);
        Assert.False(window.NextCommand.CanExecute(null));

        window.AcknowledgeGaps = true;

        var preview = await NextAsync(window);
        Assert.Contains("Removing although there are unresolved entries: 2", preview.Notes.Single(), StringComparison.Ordinal);
        await ExecuteAsync(preview);
        Assert.Equal([bed.Jan], bed.Members(bed.Company.GroupIt));
    }

    [Fact]
    public async Task ANewComparison_StartsWithoutRemoving_AndWithoutTheAcknowledgement()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nnikt");
        window.RemoveMissing = true;
        window.AcknowledgeGaps = true;

        await CompareAsync(window);

        Assert.False(window.RemoveMissing);
        Assert.False(window.AcknowledgeGaps);
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task AStoppedLookup_BlocksRemoving_AndStillAdds()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        window.List.Text = "malgorzata.wojcik";
        await window.List.PendingRead;
        bed.FailSearches();
        await window.List.FindCommand.ExecuteAsync(null);
        bed.Session.BeforeOperation = null;

        await CompareAsync(window);

        Assert.False(window.CanRemoveMissing);
        window.RemoveMissing = true;
        Assert.False(window.RemoveMissing);
        Assert.Contains("the list was not looked up to the end", window.RemovalNote, StringComparison.Ordinal);
        Assert.Equal(["Not checked: 1."], window.GapTexts);
        Assert.Equal(2, window.RemoveCount);
    }

    [Fact]
    public async Task AListThatWasNotLookedUp_CannotBeCompared()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();

        window.List.Text = "jan.kowalski";
        await window.List.PendingRead;
        Assert.False(window.CompareCommand.CanExecute(null));

        await window.List.FindCommand.ExecuteAsync(null);
        Assert.True(window.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnEntryThatMatchesMoreThanIsListed_BlocksRemoving()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var builder = bed.Harness.Builder;
        var ou = builder.AddOu("Imiennicy", bed.Company.CompanyOu);
        for (var i = 0; i <= ListLookup.MaxCandidates; i++)
        {
            builder.AddUser("Anna", $"Nowak{i:00}", ou, new Dictionary<string, object?>
            {
                [Attr.DisplayName] = "Anna Nowak",
                [Attr.SamAccountName] = $"anna.nowak{i:00}",
            });
        }

        using var window = await bed.OpenAsync();
        await ListAsync(window, "jan.kowalski\nAnna Nowak");
        Assert.True(window.List.Rows[1].IsAmbiguous);
        window.List.Rows[1].Candidates[0].IsChecked = true;

        await CompareAsync(window);

        Assert.False(window.CanRemoveMissing);
        Assert.Contains("an entry matches more objects than are listed", window.RemovalNote, StringComparison.Ordinal);
        Assert.Equal(["An entry matches more objects than are listed (at most 50)."], window.GapTexts);
    }

    [Fact]
    public async Task AnUndecidedCandidate_IsLeftAlone_AndCheckingItDecides()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var ou = bed.Harness.Builder.AddOu("Poczta", bed.Company.CompanyOu);
        var namesake = bed.Harness.Builder.AddUser("Jan", "Kowalski", ou, new Dictionary<string, object?>
        {
            [Attr.SamAccountName] = "jan.kowalski2",
            [Attr.UserPrincipalName] = "jan.kowalski2@contoso.test",
        });
        using var window = await bed.OpenAsync();
        await ListAsync(window, "Jan Kowalski\nmalgorzata.wojcik");
        Assert.True(window.List.Rows[0].IsAmbiguous);

        await CompareAsync(window);

        var undecided = window.Rows.Single(r => r.DistinguishedName == bed.Jan);
        Assert.Equal(GroupSyncRowResult.LeftAlone, undecided.Result);
        Assert.Equal(GroupSyncKeepReason.AmbiguousCandidate, undecided.Reason);
        Assert.Equal("Matches an ambiguous entry of the list", undecided.ReasonText);
        Assert.Equal(["Łukasz Wiśniewski"], Names(window, GroupSyncRowResult.Remove));
        Assert.Equal(["Jan Kowalski"], Names(window, GroupSyncRowResult.Unresolved));
        Assert.Contains("Ambiguous, nothing chosen: 1.", window.GapTexts);

        // The operator chooses the namesake: the comparison is old.
        window.List.Rows[0].Candidates.Single(c => c.Item.DistinguishedName == namesake).IsChecked = true;
        Assert.False(window.HasComparison);
        Assert.True(window.IsSetupStep);

        await CompareAsync(window);

        Assert.Equal([namesake, bed.Malgorzata], window.Rows.Where(r => r.Result == GroupSyncRowResult.Add).Select(r => r.DistinguishedName));
        Assert.Equal(2, window.RemoveCount);
        Assert.Empty(window.GapTexts);
    }

    [Fact]
    public async Task AGroupThatMatchesTheSource_SaysSo()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();

        using var window = await bed.ComparedAsync("jan.kowalski\nlukasz.wisniewski");

        Assert.Equal("There is nothing to add or remove.", window.Status.Current.Message);
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task NextWithNothingLeftToDo_ShowsNoPlan()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");

        // Someone else added the member meanwhile.
        bed.Harness.Builder.AddMembers(bed.Company.GroupIt, bed.Malgorzata);
        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsComparisonStep);
        Assert.Equal("There is nothing to change.", window.Status.Current.Message);
        Assert.Null(window.Preview);
    }

    [Fact]
    public async Task Back_GoesToTheSetup_AndThePlanBackToTheComparison()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("malgorzata.wojcik");
        await NextAsync(window);

        window.BackCommand.Execute(null);

        Assert.True(window.IsComparisonStep);
        Assert.Null(window.Preview);
        Assert.Null(window.Status.Front);
        Assert.Equal(window.Summary, window.Status.Current.Message);

        window.BackCommand.Execute(null);

        Assert.True(window.IsSetupStep);
        Assert.Same(window.List.Status, window.Status.Front);
        Assert.False(window.BackCommand.CanExecute(null));
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task TheTexts_FollowTheLanguage()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nnikt");
        var polish = CultureInfo.GetCultureInfo("pl-PL");

        bed.Harness.Localizer.SetCulture(polish);

        Assert.Equal("Synchronizacja członków grupy", window.WindowTitle);
        Assert.Equal("Nierozpoznany", Row(window, "nikt").ResultText);
        Assert.Equal("Nie znaleziono", Row(window, "nikt").ReasonText);
        Assert.Equal(["Nieznalezione: 1."], window.GapTexts);
        Assert.StartsWith("Do dodania: 0.", window.Summary, StringComparison.Ordinal);
        Assert.Equal("Wszystkie (3)", window.ResultFilters[0].Text);
        Assert.Contains("zostaliby usunięci", window.RemovalNote, StringComparison.Ordinal);
        Assert.Equal(window.Summary, window.Status.Current.Message);
    }
}
