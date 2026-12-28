using AdMng.Core.Extraction;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.MailAddresses;

/// <summary>
/// <em>E-mail addresses</em> from a very large container shown as a virtual list (VLV): rows still loading are not part of the
/// list of recipients, the operator is told how many, and a selection of only such rows is not "nothing selected" - which
/// would open the window on the whole container with its sub-OUs.
/// </summary>
public sealed class MailAddressesVirtualListTests
{
    private const string Masowe = "OU=Masowe,DC=contoso,DC=test";
    private const string Group = $"CN=GG-Masowe,{Masowe}";

    private static string UserDn(int i) => $"CN=Użytkownik {i:0000},{Masowe}";

    [Fact]
    public async Task SelectionWithRowsStillLoading_TakesTheLoadedRecipients_AndSaysHowManyWereLeftOut()
    {
        var (harness, shell, rows) = await OpenVirtualAsync();
        var document = shell.SelectedDocument!;
        List<ObjectRowViewModel> selected = [rows[4], rows[95], rows[2], rows[96]];
        Assert.Equal([false, true, false, true], selected.Select(r => r.IsPlaceholder));
        document.SelectedItem = selected[0];
        document.SelectedItems = selected;
        Assert.True(shell.ShowMailAddressesCommand.CanExecute(null));

        await shell.ShowMailAddressesCommand.ExecuteAsync(null);

        // The group is row 0, so row n is user n - 1; the list keeps the order of the list, not of the clicks.
        var source = Assert.IsType<ExtractionSource.Objects>(Assert.Single(harness.Dialogs.MailStarts).Source);
        Assert.Equal([UserDn(1), UserDn(3)], source.DistinguishedNames);
        Assert.Equal(
            (NotificationSeverity.Warning, "Rows still loading were not included: 2. For a whole container, use its menu in the tree."),
            harness.Notifications.Items[^1]);
    }

    [Fact]
    public async Task ASelectionOfOnlyRowsStillLoading_IsNoSource_AlsoNotTheContainerShown()
    {
        var (harness, shell, rows) = await OpenVirtualAsync();
        var document = shell.SelectedDocument!;
        Assert.True(shell.ShowMailAddressesCommand.CanExecute(null));
        var placeholder = rows[95];
        Assert.True(placeholder.IsPlaceholder);

        document.SelectedItems = new List<ObjectRowViewModel> { placeholder, rows[96], rows[97] };
        document.SelectedItem = placeholder;

        Assert.False(shell.ShowMailAddressesCommand.CanExecute(null));
        await shell.ShowMailAddressesCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.MailStarts);

        // One row, held only as the selected item.
        document.SelectedItems = null;
        Assert.False(shell.ShowMailAddressesCommand.CanExecute(null));

        // A container of the tree is still its own source.
        Assert.True(shell.ShowMailAddressesCommand.CanExecute(Masowe));
    }

    [Fact]
    public async Task OneGroup_WithRowsStillLoadingSelectedToo_IsNotOneGroup()
    {
        var (_, shell, rows) = await OpenVirtualAsync();
        var document = shell.SelectedDocument!;
        var group = rows[0];
        Assert.Equal(Group, group.Dn);
        document.SelectedItem = group;
        Assert.True(shell.ShowMemberMailAddressesCommand.CanExecute(null));

        document.SelectedItems = new List<ObjectRowViewModel> { group, rows[95] };

        Assert.False(shell.ShowMemberMailAddressesCommand.CanExecute(null));
    }

    private static async Task<(TestHarness Harness, ShellViewModel Shell, VirtualRowList Rows)> OpenVirtualAsync()
    {
        var harness = await TestHarness.ConnectedAsync(bulkUsers: 120);
        harness.Directory.Put(TestDirectory.Group(Group, "GG-Masowe", []));
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var document = shell.SelectedDocument!;
        document.VirtualThreshold = 50;
        document.VirtualPageSize = 10;
        await shell.NavigateAsync(ListLocation.ForContainer(Masowe));
        Assert.True(document.IsVirtual);
        var rows = document.VirtualRows!;
        Assert.All(Enumerable.Range(0, 10), i => Assert.NotNull(rows.GetLoaded(i)));

        // Rows further down stay "Loading…" for the whole test.
        harness.Directory.HoldVirtualList = _ => new TaskCompletionSource().Task;
        return (harness, shell, rows);
    }
}
