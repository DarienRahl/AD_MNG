using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using H = AdMng.Presentation.Tests.RareTabs.RareTabsHarness;

namespace AdMng.Presentation.Tests.RareTabs;

/// <summary>The password replication policy of a read-only domain controller: lists, confirmations, the lazy revealed list.</summary>
public class PasswordReplicationPageTests
{
    private static async Task<(H Harness, PropertySheetViewModel Sheet, PasswordReplicationPageViewModel Page)> OpenAsync()
    {
        var harness = await H.CreateAsync();
        var sheet = await harness.OpenAsync(harness.Sample.Rodc);
        return (harness, sheet, H.Page<PasswordReplicationPageViewModel>(sheet, L.Pages.PasswordReplication));
    }

    private static IEnumerable<string> Names(IEnumerable<PrincipalRowViewModel> rows) => rows.Select(r => r.Name);

    /// <summary>Picks <paramref name="dns"/> in the picker that <paramref name="add"/> opens.</summary>
    private static async Task PickAsync(H harness, Func<Task> add, params string[] dns)
    {
        harness.B2.Dialogs.PickedObjects.Enqueue(dns);
        await add();
    }

    private static Func<Task> Allow(PasswordReplicationPageViewModel page) => () => page.AddAllowedCommand.ExecuteAsync(null);

    private static Func<Task> Deny(PasswordReplicationPageViewModel page) => () => page.AddDeniedCommand.ExecuteAsync(null);

    [Fact]
    public async Task Load_ListsBothListsByName_AndReadsNoRevealedAccount()
    {
        var (harness, sheet, page) = await OpenAsync();

        Assert.Equal(["Allowed RODC Password Replication Group"], Names(page.Allowed));
        Assert.Equal(
            ["Account Operators", "Administrators", "Backup Operators", "Denied RODC Password Replication Group", "Server Operators"],
            Names(page.Denied));
        Assert.Empty(page.Revealed);
        Assert.False(harness.ReadRevealedList());
        Assert.False(sheet.HasChanges);
        Assert.Equal("Allowed: 1, denied: 5", page.Status.Current.Message);
        Assert.All(page.Allowed.Concat(page.Denied), r => Assert.False(r.IsInBothLists));
        Assert.DoesNotContain("Operators", string.Concat(page.Denied.Select(r => r.ToString())), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SelectingTheRevealedList_ReadsItWithNames_AndRefreshReadsAgain()
    {
        var (harness, _, page) = await OpenAsync();

        page.SelectedListIndex = PasswordReplicationPageViewModel.RevealedListIndex;
        await B2Harness.WaitUntilAsync(() => page.IsRevealedLoaded);

        Assert.True(harness.ReadRevealedList());
        Assert.Equal(["FIL-PC01", "Grażyna Kąkol"], page.Revealed.Select(r => r.Name));
        Assert.Equal("Accounts: 2", page.RevealedStatus.Current.Message);
        Assert.False(page.IsRevealedEmpty);
        Assert.False(page.IsRevealedLoading);
        Assert.DoesNotContain("FIL", page.Revealed[0].ToString()!, StringComparison.Ordinal);

        harness.Session.SetValues(harness.Sample.Rodc, Attr.RevealedList, harness.Sample.CachedComputer);
        await page.RefreshRevealedCommand.ExecuteAsync(null);

        Assert.Equal(["FIL-PC01"], page.Revealed.Select(r => r.Name));
    }

    [Fact]
    public async Task CopyRevealed_CopiesTheSelectedNames()
    {
        var (harness, _, page) = await OpenAsync();
        page.SelectedListIndex = PasswordReplicationPageViewModel.RevealedListIndex;
        await B2Harness.WaitUntilAsync(() => page.IsRevealedLoaded);
        Assert.False(page.CopyRevealedCommand.CanExecute(null));

        page.SelectedRevealed = page.Revealed[1];
        page.CopyRevealedCommand.Execute(null);

        Assert.Equal("Grażyna Kąkol", harness.B2.Clipboard.Text);
    }

    [Fact]
    public async Task AFailedRevealedRead_SaysSo_AndRetryReadsIt()
    {
        var (harness, _, page) = await OpenAsync();
        harness.Session.FailNext(FakeOperationKind.GetAllValues, harness.Sample.Rodc, DirectoryErrorKind.ServerUnavailable);

        page.SelectedListIndex = PasswordReplicationPageViewModel.RevealedListIndex;
        await B2Harness.WaitUntilAsync(() => page.RevealedError is not null);

        Assert.False(page.IsRevealedLoaded);
        Assert.NotEqual(string.Empty, page.RevealedStatus.Current.Message);

        await page.RefreshRevealedCommand.ExecuteAsync(null);

        Assert.Null(page.RevealedError);
        Assert.Equal(2, page.Revealed.Count);
    }

    [Fact]
    public async Task AllowingAnOrdinaryGroup_IsStagedWithoutAQuestion_AndAppliedAsAnAddition()
    {
        var (harness, sheet, page) = await OpenAsync();
        var braces = harness.B2.Builder.AddGroup("GG_{Filia}", harness.Sample.Ou);

        await PickAsync(harness, Allow(page), braces);

        Assert.Empty(harness.B2.Dialogs.Shown);
        var row = Assert.Single(page.Allowed, r => r.State == MembershipState.PendingAdd);
        Assert.Equal("GG_{Filia}", row.Name);
        Assert.Equal("To be added", row.StatusText);
        Assert.True(sheet.HasChanges);
        harness.Session.ClearOperations();
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal([harness.Sample.AllowedGroup, braces], harness.Values(harness.Sample.Rodc, Attr.RevealOnDemandGroup));
        var modification = Assert.Single(harness.Session.Writes).Modifications.Single();
        Assert.Equal(ModificationOperation.Add, modification.Operation);
        Assert.False(sheet.HasChanges);
        Assert.Empty(sheet.Issues);
        Assert.Contains("GG_{Filia}", Names(page.Allowed));
    }

    [Fact]
    public async Task AllowingAPrivilegedPrincipal_IsConfirmed_AndDecliningStagesNothing()
    {
        var (harness, sheet, page) = await OpenAsync();
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(false);

        await PickAsync(harness, Allow(page), harness.B2.Builder.DomainAdminsDn, harness.Sample.UnixUsersGroup);

        Assert.False(sheet.HasChanges);
        Assert.Contains("Domain Admins", Assert.Single(harness.B2.Dialogs.Shown), StringComparison.Ordinal);
        Assert.True(Assert.Single(harness.B2.Dialogs.ConfirmDestructive));

        harness.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        await PickAsync(harness, Allow(page), harness.B2.Builder.DomainAdminsDn);

        Assert.True(sheet.HasChanges);
        Assert.True(await sheet.ApplyChangesAsync());
        var warning = Assert.Single(sheet.Issues);
        Assert.False(warning.IsError);
        Assert.Contains("Domain Admins", warning.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ABroadGroup_IsConfirmedToo_AndDenyingAPrivilegedOneIsNot()
    {
        var (harness, _, page) = await OpenAsync();
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(false);

        await PickAsync(harness, Allow(page), harness.B2.Builder.DomainUsersDn);
        await PickAsync(harness, Deny(page), harness.B2.Builder.DomainAdminsDn);

        Assert.Single(harness.B2.Dialogs.Shown);
        Assert.Contains("Domain Admins", Names(page.Denied));
        Assert.DoesNotContain("Domain Users", Names(page.Allowed));
    }

    [Fact]
    public async Task RemovingADefaultDenyEntry_IsConfirmed()
    {
        var (harness, sheet, page) = await OpenAsync();
        var denied = Assert.Single(page.Denied, r => r.Dn == harness.Sample.DeniedGroup);
        page.SelectedDenied = denied;
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(false);

        await page.RemoveDeniedCommand.ExecuteAsync(null);

        Assert.Equal(MembershipState.Unchanged, denied.State);
        Assert.False(sheet.HasChanges);
        Assert.True(Assert.Single(harness.B2.Dialogs.ConfirmDestructive));

        harness.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        page.SelectedDenied = denied;
        await page.RemoveDeniedCommand.ExecuteAsync(null);

        Assert.Equal(MembershipState.PendingRemove, denied.State);
        Assert.Equal("To be removed", denied.StatusText);
        Assert.Equal("Allowed: 1, denied: 4", page.Status.Current.Message);

        // Removing again undoes the removal, without a question.
        page.SelectedDenied = denied;
        await page.RemoveDeniedCommand.ExecuteAsync(null);
        Assert.Equal(MembershipState.Unchanged, denied.State);
        Assert.Equal(2, harness.B2.Dialogs.Shown.Count);
    }

    [Fact]
    public async Task RemovalsAreWrittenAsRemovals()
    {
        var (harness, sheet, page) = await OpenAsync();
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        page.SelectedAllowed = page.Allowed[0];
        await page.RemoveAllowedCommand.ExecuteAsync(null);
        page.SelectedDenied = Assert.Single(page.Denied, r => r.Dn == harness.Sample.BackupOperators);
        await page.RemoveDeniedCommand.ExecuteAsync(null);
        harness.Session.ClearOperations();

        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Empty(harness.Values(harness.Sample.Rodc, Attr.RevealOnDemandGroup));
        Assert.Equal(4, harness.Values(harness.Sample.Rodc, Attr.NeverRevealGroup).Count);
        Assert.All(
            harness.Session.Writes.SelectMany(w => w.Modifications),
            m => Assert.Equal(ModificationOperation.Delete, m.Operation));
        Assert.Empty(page.Allowed);
    }

    [Fact]
    public async Task AnAdditionAndARemovalOnOneList_WriteThoseValuesOnly()
    {
        var (harness, sheet, page) = await OpenAsync();
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        page.SelectedDenied = Assert.Single(page.Denied, r => r.Dn == harness.Sample.BackupOperators);
        await page.RemoveDeniedCommand.ExecuteAsync(null);
        await PickAsync(harness, Deny(page), harness.Sample.UnixUsersGroup);
        var shown = harness.Values(harness.Sample.Rodc, Attr.NeverRevealGroup).ToList();
        harness.Session.ClearOperations();

        Assert.True(await sheet.ApplyChangesAsync());

        var modifications = Assert.Single(harness.Session.Writes).Modifications;
        Assert.Equal(
            [(ModificationOperation.Delete, 1), (ModificationOperation.Add, 1)],
            modifications.Select(m => (m.Operation, m.Values.Count)));
        Assert.Equal(
            [.. shown.Where(v => v != harness.Sample.BackupOperators), harness.Sample.UnixUsersGroup],
            harness.Values(harness.Sample.Rodc, Attr.NeverRevealGroup));
        var script = Assert.Single(harness.B2.PowerShell.Entries).Script;
        Assert.DoesNotContain("-Replace", script, StringComparison.Ordinal);
        Assert.Contains("-Remove @{'msDS-NeverRevealGroup'=", script, StringComparison.Ordinal);
        Assert.Contains("-Add @{'msDS-NeverRevealGroup'=", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APrincipalInBothLists_IsMarked_AndAPendingAddIsRemovedWithoutAQuestion()
    {
        var (harness, sheet, page) = await OpenAsync();

        await PickAsync(harness, Allow(page), harness.Sample.UnixUsersGroup);
        await PickAsync(harness, Deny(page), harness.Sample.UnixUsersGroup);

        var allowed = Assert.Single(page.Allowed, r => r.Dn == harness.Sample.UnixUsersGroup);
        var denied = Assert.Single(page.Denied, r => r.Dn == harness.Sample.UnixUsersGroup);
        Assert.Equal("Also in the denied list: denied", allowed.BothText);
        Assert.Equal("Also in the allowed list: the denial wins", denied.BothText);

        page.SelectedDenied = denied;
        await page.RemoveDeniedCommand.ExecuteAsync(null);

        Assert.DoesNotContain(page.Denied, r => r.Dn == harness.Sample.UnixUsersGroup);
        Assert.False(Assert.Single(page.Allowed, r => r.Dn == harness.Sample.UnixUsersGroup).IsInBothLists);
        Assert.Empty(harness.B2.Dialogs.Shown);
        Assert.True(sheet.HasChanges);
    }

    [Fact]
    public async Task PickingAgainWhatIsThere_AddsNothing_AndRestoresARemoval()
    {
        var (harness, sheet, page) = await OpenAsync();

        await PickAsync(harness, Allow(page), harness.Sample.AllowedGroup);
        Assert.False(sheet.HasChanges);

        page.SelectedAllowed = page.Allowed[0];
        await page.RemoveAllowedCommand.ExecuteAsync(null);
        Assert.True(sheet.HasChanges);

        await PickAsync(harness, Allow(page), harness.Sample.AllowedGroup);

        Assert.False(sheet.HasChanges);
        Assert.Empty(harness.B2.Dialogs.Shown);
    }

    [Fact]
    public async Task Revert_DropsTheStagedChanges()
    {
        var (harness, sheet, page) = await OpenAsync();
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        await PickAsync(harness, Allow(page), harness.Sample.UnixUsersGroup);
        page.SelectedDenied = page.Denied[0];
        await page.RemoveDeniedCommand.ExecuteAsync(null);

        page.Revert();

        Assert.False(sheet.HasChanges);
        Assert.Single(page.Allowed);
        Assert.Equal(5, page.Denied.Count);
        Assert.All(page.Denied, r => Assert.Equal(string.Empty, r.StatusText));
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task WithoutPermission_TheListsCannotBeChanged()
    {
        var harness = await H.CreateAsync();
        harness.Session.SetPermissions(harness.Sample.Rodc, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>([Attr.NeverRevealGroup], StringComparer.OrdinalIgnoreCase),
        });
        var sheet = await harness.OpenAsync(harness.Sample.Rodc);
        var page = H.Page<PasswordReplicationPageViewModel>(sheet, L.Pages.PasswordReplication);

        Assert.False(page.CanEditAllowed);
        Assert.Equal("You do not have permission to change this value.", page.AllowedReadOnlyReason);
        Assert.True(page.CanEditDenied);
        page.SelectedAllowed = page.Allowed[0];
        Assert.False(page.AddAllowedCommand.CanExecute(null));
        Assert.False(page.RemoveAllowedCommand.CanExecute(null));
        Assert.True(page.AddDeniedCommand.CanExecute(null));
    }

    [Fact]
    public async Task WhenTheSessionEnds_NothingIsReadOrChanged()
    {
        var (harness, _, page) = await OpenAsync();
        page.SelectedAllowed = page.Allowed[0];

        await harness.B2.Sessions.DisconnectAsync();

        Assert.False(page.AddAllowedCommand.CanExecute(null));
        Assert.False(page.AddDeniedCommand.CanExecute(null));
        Assert.False(page.RemoveAllowedCommand.CanExecute(null));
        Assert.False(page.RefreshRevealedCommand.CanExecute(null));
    }

    [Fact]
    public async Task Refresh_OfTheSheet_ReadsTheRevealedListAgain_WhenItIsShown()
    {
        var (harness, sheet, page) = await OpenAsync();
        page.SelectedListIndex = PasswordReplicationPageViewModel.RevealedListIndex;
        await B2Harness.WaitUntilAsync(() => page.IsRevealedLoaded);
        harness.Session.SetValues(harness.Sample.Rodc, Attr.RevealedList, harness.Sample.CachedUser);

        await sheet.LoadAsync();

        Assert.Equal(["Grażyna Kąkol"], page.Revealed.Select(r => r.Name));
    }
}
