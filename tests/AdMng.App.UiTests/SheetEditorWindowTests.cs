using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Sheets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// "Edit in a sheet" (docs/dev/p3-sheet-editor.md 10) through the real window over the fake directory: the columns built from
/// the view model, typing, pasting and the keys, the marks, the change plan in the window, the close question and the entry
/// points. The binding-error listener of the host is part of every assertion; the logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class SheetEditorWindowTests
{
    private const string Jan = "Jan Kowalski";
    private const string Lukasz = "Łukasz Wiśniewski";

    [Fact]
    public Task TheWindow_ShowsTheRows_AndTheColumnsOfTheViewModel() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync("pl");
        var window = await OpenAsync(context, context.Company.JanKowalski, context.Company.LukaszWisniewski);
        var viewModel = window.ViewModel;
        var grid = window.SheetGrid;

        Assert.Equal("Edycja w arkuszu – contoso.test", window.Title);
        Assert.Same(window.PageStatus, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, window.PageStatus.Status);
        Assert.True(window.SheetPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);
        Assert.False(window.NoRows.IsVisible);
        Assert.False(window.NextButton.IsEnabled);
        Assert.False(window.NextButton.IsDefault);
        Assert.False(window.UndoButton.IsEnabled);
        Assert.True(window.ReloadButton.IsEnabled);
        Assert.True(window.CloseButton.IsCancel);

        // One column per column of the view model after the frozen name column.
        Assert.Equal(viewModel.Columns.Count + 1, grid.Columns.Count);
        Assert.Equal("Nazwa", grid.Columns[0].Header);
        Assert.Equal(viewModel.Columns.Select(c => c.Header), grid.Columns.Skip(1).Select(c => (string)c.Header));
        Assert.Equal(1, grid.FrozenColumnCount);
        Assert.Equal(DataGridClipboardCopyMode.None, grid.ClipboardCopyMode);
        Assert.False(grid.CanUserSortColumns);
        Assert.False(grid.CanUserAddRows);
        Assert.True(grid.EnableRowVirtualization);
        Assert.True(grid.EnableColumnVirtualization);
        Assert.False(grid.IsReadOnly);
        Assert.Equal(2, grid.Items.Count);

        // The cells show the values; the row headers count, and a screen reader names a row by its object.
        Assert.Equal(Jan, Text(Cell(window, Jan, null)));
        Assert.Equal("Programista", Text(Cell(window, Lukasz, Attr.Title)));
        Assert.Equal(viewModel.Rows[0].DistinguishedName, Cell(window, Jan, null).ToolTip);
        var firstRow = Assert.IsType<DataGridRow>(grid.ItemContainerGenerator.ContainerFromIndex(0));
        Assert.Equal(1, firstRow.Header);
        Assert.Equal(Jan, AutomationProperties.GetName(firstRow));

        // The first value cell is the current one: a paste starts there, and its column can be removed.
        Assert.Same(grid.Columns[1], grid.CurrentCell.Column);
        Assert.True(window.RemoveColumnButton.IsEnabled);
        Assert.Same(viewModel.Columns[0], window.RemoveColumnButton.CommandParameter);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task Typing_Paste_AndTheToolbar_ChangeTheSheet_AndMarkTheCells() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new TableClipboard();
        var (context, dialogs) = await ContextAsync(clipboard);
        await using var _ = context;
        var window = await OpenAsync(context, context.Company.JanKowalski, context.Company.LukaszWisniewski, context.Company.GroupIt);
        var viewModel = window.ViewModel;
        var grid = window.SheetGrid;
        Assert.False(window.NextButton.IsEnabled);

        // Typing: Next is on while the editor is open, the value counts once it is committed.
        var box = await BeginEditAsync(window, Jan, Attr.Title);
        Assert.True(viewModel.IsCellBeingEdited);
        Assert.True(window.NextButton.IsEnabled);
        box.Text = "  Kierownik  ";
        Assert.True(grid.CommitEdit(DataGridEditingUnit.Row, true));
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(viewModel.IsCellBeingEdited);
        var changed = ViewModelCell(window, Jan, Attr.Title);
        Assert.Equal("Kierownik", changed.Text);
        Assert.Equal(SheetCellMark.Changed, changed.Mark);
        var cell = Cell(window, Jan, Attr.Title);
        Assert.Equal(Glyphs.Edit, cell.Tag);
        Assert.Equal(changed.ToolTip, cell.ToolTip);
        Assert.True(window.UndoButton.IsEnabled);
        Assert.True(window.NextButton.IsEnabled);

        // The editor does not open in a read-only cell: a group has no job title.
        var readOnly = Cell(window, "GG_IT", Attr.Title);
        Assert.Null(readOnly.Tag);
        grid.CurrentCell = new DataGridCellInfo(readOnly);
        Assert.False(grid.BeginEdit());
        Assert.False(viewModel.IsCellBeingEdited);

        // A block from Excel starts at the top left of the selection; an open editor is committed first.
        clipboard.Content = new ClipboardContent(null, null, null, "Analityk\r\nArchitekt\r\n");
        Select(window, (Jan, Attr.Title));
        ControlHost.Press(window.PasteButton);
        await UiWait.UntilAsync(() => ViewModelCell(window, Lukasz, Attr.Title).Text == "Architekt", "the pasted block");
        Assert.Equal("Analityk", ViewModelCell(window, Jan, Attr.Title).Text);
        Assert.Equal("Architekt", Text(Cell(window, Lukasz, Attr.Title)));

        // Copy, Fill down and Undo from the toolbar act on the selection.
        Select(window, (Jan, Attr.Title), (Lukasz, Attr.Title));
        ControlHost.Press(window.CopyButton);
        await UiWait.UntilAsync(() => clipboard.Text == "Analityk\r\nArchitekt\r\n", "the copied cells");
        ControlHost.Press(window.FillDownButton);
        await UiWait.UntilAsync(() => ViewModelCell(window, Lukasz, Attr.Title).Text == "Analityk", "filled down");
        ControlHost.Press(window.UndoButton);
        await UiWait.UntilAsync(() => ViewModelCell(window, Lukasz, Attr.Title).Text == "Architekt", "undone");
        Assert.True(window.RedoButton.IsEnabled);
        context.AssertHealthy();

        // Closing with changes asks; a typed value of an open editor counts, also for the title bar.
        dialogs.ConfirmAnswer = false;
        var pending = await BeginEditAsync(window, Jan, Attr.Department);
        pending.Text = "Sprzedaż";
        window.Close();
        await UiWait.UntilAsync(() => dialogs.Confirmations.Count == 1, "the close question");
        Assert.Contains("3", dialogs.Confirmations[0], StringComparison.Ordinal);
        Assert.Equal("Sprzedaż", ViewModelCell(window, Jan, Attr.Department).Text);
        Assert.True(window.IsVisible);

        dialogs.ConfirmAnswer = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => !window.IsVisible, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task TheKeys_ActOnTheSelection_AndAChangeOfTheDirectory_IsAConflict() => WpfTestHost.RunAsync(async () =>
    {
        var (context, dialogs) = await ContextAsync(new TableClipboard());
        await using var _ = context;
        var window = await OpenAsync(context, context.Company.JanKowalski, context.Company.LukaszWisniewski);
        var viewModel = window.ViewModel;
        window.Activate();
        await UiWait.UntilAsync(() => window.IsActive, "the window is active");

        // The keys of the grid are the window's (the combination is what counts: AltGr is Control with Alt and stays free).
        Assert.Same(viewModel.PasteCommand, window.CommandFor(Key.V, ModifierKeys.Control));
        Assert.Same(viewModel.CopyCommand, window.CommandFor(Key.C, ModifierKeys.Control));
        Assert.Same(viewModel.FillDownCommand, window.CommandFor(Key.D, ModifierKeys.Control));
        Assert.Same(viewModel.UndoCommand, window.CommandFor(Key.Z, ModifierKeys.Control));
        Assert.Same(viewModel.RedoCommand, window.CommandFor(Key.Y, ModifierKeys.Control));
        Assert.Same(viewModel.ReloadCommand, window.CommandFor(Key.F5, ModifierKeys.None));
        Assert.Null(window.CommandFor(Key.V, ModifierKeys.None));
        Assert.Null(window.CommandFor(Key.C, ModifierKeys.Control | ModifierKeys.Alt));

        using var keyboard = new SimulatedKeyboard();
        var cell = Cell(window, Lukasz, Attr.Title);
        Select(window, (Lukasz, Attr.Title));
        window.SheetGrid.CurrentCell = new DataGridCellInfo(cell);
        Keyboard.Focus(cell);
        await UiWait.UntilAsync(() => cell.IsKeyboardFocused, "the cell has the focus");

        Assert.True(keyboard.Press(Key.Delete).Handled);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Empty(ViewModelCell(window, Lukasz, Attr.Title).Text);

        // F5 reads again: the directory changed the value meanwhile, so the cell is in conflict until it is decided.
        context.Directory.Session.SetValues(context.Company.LukaszWisniewski, Attr.Title, "Tester");
        Assert.True(keyboard.Press(Key.F5).Handled);
        await UiWait.UntilAsync(() => ViewModelCell(window, Lukasz, Attr.Title).IsConflict && !viewModel.IsLoading, "the conflict");
        await UiTestSupport.WaitForIdleAsync();
        cell = Cell(window, Lukasz, Attr.Title);
        Assert.Equal(Glyphs.Warning, cell.Tag);
        Assert.False(window.NextButton.IsEnabled);
        Assert.True(window.KeepMineButton.IsEnabled);

        Select(window, (Lukasz, Attr.Title));
        ControlHost.Press(window.KeepMineButton);
        await UiWait.UntilAsync(() => !ViewModelCell(window, Lukasz, Attr.Title).IsConflict, "decided");
        Assert.True(window.NextButton.IsEnabled);
        context.AssertHealthy();

        dialogs.ConfirmAnswer = true;
        window.Close();
        await UiWait.UntilAsync(() => !window.IsVisible, "the window closed");
    });

    [Fact]
    public Task Next_ShowsThePlanInTheWindow_ExecuteWritesIt_UndoPutsItBack() => WpfTestHost.RunAsync(async () =>
    {
        var (context, dialogs) = await ContextAsync(new TableClipboard());
        await using var _ = context;
        var window = await OpenAsync(context, context.Company.JanKowalski, context.Company.LukaszWisniewski);
        var viewModel = window.ViewModel;
        var jan = context.Company.JanKowalski;
        var before = context.Directory.Session.GetValues(jan, Attr.Title).ToArray();
        ViewModelCell(window, Jan, Attr.Title).EditText = "Kierownik";

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);
        Assert.False(window.SheetPanel.IsVisible);
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.Same(preview.Status.Current, window.PageStatus.Status);
        Assert.Equal(preview.ChangeTitle, window.ChangeTitleText.Text);
        Assert.False(window.NextButton.IsVisible);
        Assert.True(window.BackButton.IsVisible);
        Assert.True(window.ExecuteButton.IsVisible);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.Equal("Close", window.CloseButton.Content);
        Assert.Empty(context.Directory.Session.Writes);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep, "the title was written");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(["Kierownik"], context.Directory.Session.GetValues(jan, Attr.Title));
        Assert.True(window.UndoChangesButton.IsVisible);

        ControlHost.Press(window.UndoChangesButton);
        await UiWait.UntilAsync(() => preview.IsRollbackPreview && preview.IsPreviewStep, "the undo plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && window.BackButton.IsEnabled, "the title was put back");
        Assert.Equal(before, context.Directory.Session.GetValues(jan, Attr.Title).ToArray());

        // Back reads the sheet again; what was undone stays an edit of the sheet.
        ControlHost.Press(window.BackButton);
        await UiWait.UntilAsync(() => viewModel.IsSheetStep && !viewModel.IsLoading, "the sheet again");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(window.SheetPanel.IsVisible);
        Assert.Equal(Glyphs.Edit, Cell(window, Jan, Attr.Title).Tag);
        context.AssertHealthy();

        dialogs.ConfirmAnswer = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => !window.IsVisible, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task AColumn_IsAddedAndRemoved_AndTheChoiceSurvivesALanguageChange() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var window = await OpenAsync(context, context.Company.JanKowalski);
        var viewModel = window.ViewModel;
        var columns = viewModel.Columns.Count;
        var choice = viewModel.AttributeChoices[0];
        Assert.Equal(viewModel.AttributeChoices.Count, window.AttributeBox.Items.Count);
        Assert.False(window.AddColumnButton.IsEnabled);

        window.AttributeBox.SelectedValue = choice.LdapName;
        Assert.Equal(choice.LdapName, viewModel.SelectedAttribute);
        Assert.True(window.AddColumnButton.IsEnabled);

        // A language change rebuilds the choices: the chosen one stays chosen, and the headers follow.
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(choice.LdapName, window.AttributeBox.SelectedValue);
        Assert.Equal("Nazwa", window.SheetGrid.Columns[0].Header);
        Assert.Equal(viewModel.Columns.Select(c => c.Header), window.SheetGrid.Columns.Skip(1).Select(c => (string)c.Header));
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiTestSupport.WaitForIdleAsync();

        ControlHost.Press(window.AddColumnButton);
        await UiWait.UntilAsync(() => viewModel.Columns.Count == columns + 1 && !viewModel.IsLoading, "the column was read");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(columns + 2, window.SheetGrid.Columns.Count);
        Assert.Equal(viewModel.Columns[^1].Header, window.SheetGrid.Columns[^1].Header);

        var last = window.SheetGrid.Columns[^1];
        window.SheetGrid.ScrollIntoView(viewModel.Rows[0], last);
        window.SheetGrid.CurrentCell = new DataGridCellInfo(viewModel.Rows[0], last);
        Assert.Same(viewModel.Columns[^1], window.RemoveColumnButton.CommandParameter);
        ControlHost.Press(window.RemoveColumnButton);
        await UiWait.UntilAsync(() => viewModel.Columns.Count == columns, "the column was removed");
        Assert.Equal(columns + 1, window.SheetGrid.Columns.Count);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task ARightClick_OnAnotherCell_SelectsIt() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var window = await OpenAsync(context, context.Company.JanKowalski, context.Company.LukaszWisniewski);
        Select(window, (Jan, Attr.Title));

        var cell = Cell(window, Lukasz, Attr.Department);
        var content = Assert.IsAssignableFrom<UIElement>(cell.Content);
        content.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right)
        {
            RoutedEvent = Mouse.PreviewMouseDownEvent,
        });
        await UiTestSupport.WaitForIdleAsync();

        var selected = Assert.Single(window.SelectedRefs());
        Assert.Equal((1, ViewModelColumn(window, Attr.Department)), (selected.Row, selected.Column));
        Assert.Same(window.SheetGrid.Columns[selected.Column + 1], window.SheetGrid.CurrentCell.Column);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task ManyRows_StayVirtualized() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var names = new List<string>();
        for (var i = 0; i < 1000; i++)
        {
            names.Add(context.Directory.AddUser("Ewa", $"Zając{i:D4}", context.Company.ItOu));
        }

        var window = await OpenAsync(context, [.. names]);

        Assert.Equal(1000, window.ViewModel.Rows.Count);
        Assert.Equal(1000, window.SheetGrid.Items.Count);
        Assert.Null(window.SheetGrid.ItemContainerGenerator.ContainerFromIndex(900));
        window.SheetGrid.ScrollIntoView(window.ViewModel.Rows[900]);
        window.SheetGrid.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync();
        var scrolled = Assert.IsType<DataGridRow>(window.SheetGrid.ItemContainerGenerator.ContainerFromIndex(900));
        Assert.Equal(901, scrolled.Header);
        Assert.Equal(window.ViewModel.Rows[900].Name, AutomationProperties.GetName(scrolled));
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task ASelectionWithoutRows_IsSaid() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var window = await OpenAsync(context, context.Company.ItOu);

        Assert.Empty(window.ViewModel.Rows);
        Assert.True(window.NoRows.IsVisible);
        Assert.Equal(window.ViewModel.EmptyText, window.NoRows.Message);
        Assert.False(window.NextButton.IsEnabled);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheCommand_IsInTheMenus_BeforeTheBatchEditor_AndOpensTheWindow() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var shell = main.Shell;
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == context.Company.JanKowalski);

        var list = main.SelectedListView!.ListControl;
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.sheetEditor");
        Assert.Same(shell.ShowSheetEditorCommand, item.Command);
        Assert.Equal("Edit in sheet…", item.Header);
        Assert.True(item.IsEnabled);
        menu.IsOpen = false;

        foreach (var ids in new[] { MenuIds(main.MainMenu), MenuIds(menu) })
        {
            Assert.Equal(ids.IndexOf("object.batchEdit") - 1, ids.IndexOf("object.sheetEditor"));
        }

        var opened = false;
        var drive = UiWait.DriveModalAsync<SheetEditorWindow>(async window =>
        {
            opened = true;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Equal([Jan], window.ViewModel.Rows.Select(r => r.Name));
            window.Close();
        });
        await shell.ShowSheetEditorCommand.ExecuteAsync(null);
        await drive;
        Assert.True(opened);
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>The sample company, connected.</summary>
    private static async Task<UiTestContext> CreateAsync(string language = "en")
    {
        var context = await UiTestContext.CreateAsync(language);
        await context.ConnectAsync();
        return context;
    }

    /// <summary>The sample company with scripted confirmations and a test clipboard, connected.</summary>
    private static async Task<(UiTestContext Context, TestDialogService Dialogs)> ContextAsync(TableClipboard clipboard)
    {
        var (context, dialogs) = await TestDialogService.CreateContextAsync(
            "en", services => services.Replace(ServiceDescriptor.Scoped<IClipboardService>(_ => clipboard)));
        await context.ConnectAsync();
        return (context, dialogs);
    }

    private static async Task<SheetEditorWindow> OpenAsync(UiTestContext context, params string[] dns)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSheetEditor(new SheetStart(dns));
        var window = (SheetEditorWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static SheetRowViewModel Row(SheetEditorWindow window, string name) => window.ViewModel.Rows.Single(r => r.Name == name);

    private static int ViewModelColumn(SheetEditorWindow window, string attribute) =>
        window.ViewModel.Columns.Single(c => c.Attribute == attribute).Index;

    private static SheetCellViewModel ViewModelCell(SheetEditorWindow window, string name, string attribute) =>
        Row(window, name).Cells[ViewModelColumn(window, attribute)];

    private static DataGridColumn Column(SheetEditorWindow window, string? attribute) =>
        attribute is null ? window.SheetGrid.Columns[0] : window.SheetGrid.Columns[ViewModelColumn(window, attribute) + 1];

    /// <summary>The realized cell of the grid (scrolled into view).</summary>
    private static DataGridCell Cell(SheetEditorWindow window, string name, string? attribute)
    {
        var row = Row(window, name);
        var column = Column(window, attribute);
        window.SheetGrid.ScrollIntoView(row, column);
        window.SheetGrid.UpdateLayout();
        DependencyObject? element = column.GetCellContent(row);
        while (element is not null and not DataGridCell)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        return Assert.IsType<DataGridCell>(element);
    }

    private static string Text(DataGridCell cell) => Assert.IsType<TextBlock>(cell.Content).Text;

    private static void Select(SheetEditorWindow window, params (string Name, string Attribute)[] cells)
    {
        window.SheetGrid.SelectedCells.Clear();
        foreach (var (name, attribute) in cells)
        {
            window.SheetGrid.SelectedCells.Add(new DataGridCellInfo(Row(window, name), Column(window, attribute)));
        }
    }

    /// <summary>Opens the editor of a cell and returns its text box.</summary>
    private static async Task<TextBox> BeginEditAsync(SheetEditorWindow window, string name, string attribute)
    {
        var cell = Cell(window, name, attribute);
        window.SheetGrid.CurrentCell = new DataGridCellInfo(cell);
        cell.Focus();
        Assert.True(window.SheetGrid.BeginEdit());
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        return Assert.IsType<TextBox>(Column(window, attribute).GetCellContent(Row(window, name)));
    }

    private static List<string> MenuIds(ItemsControl root)
    {
        var ids = new List<string>();
        Collect(root);
        return ids;

        void Collect(ItemsControl parent)
        {
            foreach (var item in parent.Items.OfType<MenuItem>())
            {
                if (CommandMenu.GetId(item) is { } id)
                {
                    ids.Add(id);
                }

                Collect(item);
            }
        }
    }
}
