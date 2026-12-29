using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Sheets;

/// <summary>
/// <em>Edytuj w arkuszu…</em> (docs/dev/p3-sheet-editor.md 10): the command <c>object.sheetEditor</c> (no shortcut, directly
/// before the batch editor) and what the window is opened with.
/// </summary>
public sealed class SheetEditorEntryPointTests
{
    [Theory]
    [InlineData("en-US", "Edit in sheet…")]
    [InlineData("pl-PL", "Edytuj w arkuszu…")]
    public async Task TheCommand_IsAnObjectCommand_WithNoShortcut_DirectlyBeforeTheBatchEditor(string culture, string title)
    {
        var (harness, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));

        var command = shell.CommandPalette.Find("object.sheetEditor")!;

        Assert.Equal(L.CommandCategories.Object, command.CategoryKey);
        Assert.Equal(string.Empty, command.Shortcut);
        Assert.Same(shell.ShowSheetEditorCommand, command.Command);
        Assert.Equal(title, harness.Localizer[command.TitleKey]);
        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("object.batchEdit") - 1, ids.IndexOf("object.sheetEditor"));
    }

    [Theory]
    [InlineData("pl-PL", "arkusz")]
    [InlineData("en-US", "sheet")]
    public async Task ThePalette_FindsTheCommand(string culture, string query)
    {
        var (harness, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.JanKowalski);

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == "object.sheetEditor");
    }

    [Fact]
    public async Task ItNeedsASelectionThatCanBeRows_AndSaysWhyNot()
    {
        var (harness, shell) = await ConnectedAsync();
        var command = shell.CommandPalette.Find("object.sheetEditor")!;
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.EmployeesOu));
        var document = shell.SelectedDocument!;

        // Nothing selected, then an organizational unit: nothing that can be a row.
        Assert.False(shell.ShowSheetEditorCommand.CanExecute(null));
        Assert.Equal("Select users, computers, groups or contacts", command.DisabledReason!(null));
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.SalesOu);
        Assert.False(shell.ShowSheetEditorCommand.CanExecute(null));
        await shell.ShowSheetEditorCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.SheetStarts);

        // A computer, a group or a user is enough, also beside other objects.
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ComputersOu));
        document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.Computer1);
        Assert.True(shell.ShowSheetEditorCommand.CanExecute(null));
        Assert.Null(command.DisabledReason!(null));
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.GroupsOu));
        document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.GroupIt);
        Assert.True(shell.ShowSheetEditorCommand.CanExecute(null));
    }

    [Fact]
    public async Task ItOpensTheWindow_WithTheSelectionInTheListsOrder()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var document = shell.SelectedDocument!;
        var first = document.Items[0];
        var second = document.Items[1];
        document.SelectedItems = new ObservableCollection<object> { second, first };

        await shell.ShowSheetEditorCommand.ExecuteAsync(null);

        var start = Assert.Single(harness.Dialogs.SheetStarts);
        Assert.Equal([first.Dn, second.Dn], start.DistinguishedNames);
    }

    [Fact]
    public async Task WithoutAConnection_ItCannotRun()
    {
        var harness = TestHarness.Disconnected();
        var shell = harness.CreateShell();

        Assert.False(shell.ShowSheetEditorCommand.CanExecute(null));
        await shell.ShowSheetEditorCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.SheetStarts);
    }

    private static async Task<(B2Harness Harness, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (harness, shell);
    }
}
