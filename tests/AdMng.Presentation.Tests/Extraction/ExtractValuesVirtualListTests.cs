using AdMng.Presentation.Extraction;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Extraction;

/// <summary>
/// <em>Extract values</em> from a very large container shown as a virtual list (VLV): a selection of only rows still loading
/// is not "nothing selected" - which would open the window on the whole container.
/// </summary>
public sealed class ExtractValuesVirtualListTests
{
    private const string Masowe = "OU=Masowe,DC=contoso,DC=test";
    private const string Group = $"CN=GG-Masowe,{Masowe}";

    [Fact]
    public async Task ASelectionOfOnlyRowsStillLoading_IsNoSource_AlsoNotTheContainerShown()
    {
        var (harness, shell, rows) = await OpenVirtualAsync();
        var document = shell.SelectedDocument!;
        Assert.True(shell.ExtractValuesCommand.CanExecute(null));
        var placeholder = rows[95];
        Assert.True(placeholder.IsPlaceholder);

        document.SelectedItems = new List<ObjectRowViewModel> { placeholder, rows[96] };
        document.SelectedItem = placeholder;

        Assert.False(shell.ExtractValuesCommand.CanExecute(null));
        await shell.ExtractValuesCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.ExtractionStarts);

        // A container of the tree is still its own source.
        Assert.True(shell.ExtractValuesCommand.CanExecute(Masowe));
    }

    [Fact]
    public async Task OneGroup_WithRowsStillLoadingSelectedToo_IsNotOneGroup()
    {
        var (harness, shell, rows) = await OpenVirtualAsync();
        var document = shell.SelectedDocument!;
        var group = rows[0];
        Assert.Equal(Group, group.Dn);
        document.SelectedItem = group;
        Assert.True(shell.ExtractMemberValuesCommand.CanExecute(null));

        document.SelectedItems = new List<ObjectRowViewModel> { group, rows[95] };

        Assert.False(shell.ExtractMemberValuesCommand.CanExecute(null));

        // The selection itself is still a source, and the program says what it left out.
        await shell.ExtractValuesCommand.ExecuteAsync(null);
        var start = Assert.Single(harness.Dialogs.ExtractionStarts);
        Assert.Equal(ExtractionSourceKind.Selection, start.Kind);
        Assert.Equal([Group], start.Selection);
        Assert.Equal(NotificationSeverity.Warning, harness.Notifications.Items[^1].Item1);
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
