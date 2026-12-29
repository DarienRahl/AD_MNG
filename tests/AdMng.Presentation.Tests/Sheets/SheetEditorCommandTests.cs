using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Sheets;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Services;
using AdMng.Presentation.Sheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Sheets;

/// <summary>The grid's operations of the sheet editor window: typing, the clipboard, the cell commands, the columns and
/// the reload with its conflicts.</summary>
public sealed class SheetEditorCommandTests
{
    private const string JanName = "Jan Kowalski";
    private const string LukaszName = "Łukasz Wiśniewski";

    private static IReadOnlyList<SheetCellRef> Column(SheetEditorViewModel window, string attribute) =>
        [SheetTestBed.At(window, JanName, attribute), SheetTestBed.At(window, LukaszName, attribute)];

    // ---- Typing -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Typing_MarksTheCell_AndTheCounts()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var cell = SheetTestBed.Cell(window, JanName, Attr.Title);
        var changed = new List<string?>();
        cell.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        cell.EditText = "  Kierownik  ";

        Assert.Equal("Kierownik", cell.Text);
        Assert.Equal("Kierownik", cell.EditText);
        Assert.True(cell.IsChanged);
        Assert.False(cell.IsInvalid || cell.IsConflict || cell.IsCheck || cell.IsReadOnly);
        Assert.Equal(SheetCellMark.Changed, cell.Mark);
        Assert.Equal("Value as read: Administrator systemów", cell.ToolTip);
        Assert.Contains(string.Empty, changed);
        Assert.Equal(new SheetCounts(1, 1, 0, 0, 0), window.Counts);
        Assert.Equal("Rows: 2. Changed cells: 1, objects: 1.", window.Status.Current.Message);
        Assert.True(window.UndoCommand.CanExecute(null));
        Assert.True(window.RevertCommand.CanExecute(null));
        Assert.True(window.NextCommand.CanExecute(null));

        // An empty value clears: the tool tip of a value that was none says so.
        var phone = SheetTestBed.Cell(window, JanName, Attr.TelephoneNumber);
        phone.EditText = "600 100 200";
        Assert.Equal("Value as read: (no value)", phone.ToolTip);

        // Typing the value as read makes the cell clean again.
        cell.EditText = "Administrator systemów";
        Assert.False(cell.IsChanged);
        Assert.Equal(new SheetCounts(1, 1, 0, 0, 0), window.Counts);
    }

    [Fact]
    public async Task AnUnchangedEditorAndAReadOnlyCell_ChangeNothing()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync(bed.Jan, bed.Sample.GroupIt);
        var title = SheetTestBed.Cell(window, "GG_IT", Attr.Title);
        var cell = SheetTestBed.Cell(window, JanName, Attr.DisplayName);

        cell.EditText = JanName;
        title.EditText = "Kierownik";

        Assert.Empty(title.Text);
        Assert.False(window.UndoCommand.CanExecute(null));
        Assert.Equal(default, window.Counts);
    }

    [Fact]
    public async Task AnInvalidValueAndScientificNotation_AreMarkedWithTheReason()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var phone = SheetTestBed.Cell(window, JanName, Attr.TelephoneNumber);
        var name = SheetTestBed.Cell(window, JanName, Attr.DisplayName);

        phone.EditText = "4,8E+10";
        name.EditText = new string('x', 300);

        Assert.True(phone.IsCheck);
        Assert.Equal(SheetCellMark.Check, phone.Mark);
        Assert.Contains("scientific notation", phone.ToolTip, StringComparison.Ordinal);
        Assert.True(name.IsInvalid);
        Assert.Equal(SheetCellMark.Invalid, name.Mark);
        Assert.Contains("is too long", name.ToolTip, StringComparison.Ordinal);
        Assert.Equal("Rows: 2. Changed cells: 2, objects: 1. Invalid values: 1. To check: 1.", window.Status.Current.Message);
    }

    // ---- The clipboard ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Paste_WritesTheBlockAndSaysWhatItDid()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        bed.Clipboard("Kierownik\tIT\r\nTester\tQA\r\n");

        window.PasteCommand.Execute(SheetTestBed.Cells(SheetTestBed.At(window, JanName, Attr.Title)));

        Assert.Equal("Kierownik", SheetTestBed.Cell(window, JanName, Attr.Title).Text);
        Assert.Equal("Tester", SheetTestBed.Cell(window, LukaszName, Attr.Title).Text);
        Assert.Equal("QA", SheetTestBed.Cell(window, LukaszName, Attr.Department).Text);
        Assert.False(SheetTestBed.Cell(window, JanName, Attr.Department).IsChanged);
        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
        Assert.Equal("Pasted cells: 3.", window.Status.Current.Message);

        // One undo step; the next command takes the message off and the counts are back.
        window.UndoCommand.Execute(null);
        Assert.Equal(default, window.Counts);
        Assert.Equal("Rows: 2.", window.Status.Current.Message);
        window.RedoCommand.Execute(null);
        Assert.Equal(3, window.Counts.ChangedCells);
    }

    [Fact]
    public async Task Paste_SkipsReadOnlyCellsAndSaysSo_AndOneCellFillsTheSelection()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync(bed.Jan, bed.Sample.GroupIt);
        bed.Clipboard("Dział IT");

        window.PasteCommand.Execute(SheetTestBed.Cells(
            SheetTestBed.At(window, JanName, Attr.Title), SheetTestBed.At(window, "GG_IT", Attr.Title)));

        Assert.Equal("Dział IT", SheetTestBed.Cell(window, JanName, Attr.Title).Text);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Equal("Pasted cells: 1. Read-only cells skipped: 1.", window.Status.Current.Message);
    }

    [Fact]
    public async Task Paste_ThroughTheNamesOfOtherRows_IsRefusedAsAWhole()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        bed.Clipboard($"{LukaszName}\tX\r\n{JanName}\tY\r\n");

        window.PasteCommand.Execute(SheetTestBed.Cells(new SheetCellRef(0, SheetCellRef.NameColumn)));

        Assert.Equal(default, window.Counts);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.StartsWith("Nothing was pasted: the name in row 1", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, null, "Select the cells first.")]
    [InlineData(false, null, "The clipboard holds no text.")]
    [InlineData(false, "", "The clipboard holds no text.")]
    [InlineData(false, "   ", "Nothing to paste: the pasted cells are blank or hold the values the sheet already has.")]
    public async Task Paste_WithNothingToDo_SaysWhy(bool noSelection, string? text, string expected)
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        bed.Harness.Clipboard.Formatted = text is null ? null : new ClipboardContent(null, null, null, text);
        var selection = noSelection ? [] : SheetTestBed.Cells(SheetTestBed.At(window, JanName, Attr.Title));

        window.PasteCommand.Execute(selection);

        Assert.Equal(expected, window.Status.Current.Message);
        Assert.Equal(default, window.Counts);
    }

    [Fact]
    public async Task Copy_PutsTheRectangleOnTheClipboard_WithFormulasProtected()
    {
        var bed = await SheetTestBed.CreateAsync();
        bed.Session.SetValues(bed.Lukasz, Attr.Title, "=1+1");
        using var window = await bed.OpenAsync();

        window.CopyCommand.Execute(SheetTestBed.Cells(
            new SheetCellRef(0, SheetCellRef.NameColumn), SheetTestBed.At(window, LukaszName, Attr.Title)));

        Assert.Equal(
            $"{JanName}\t{JanName}\tAdministrator systemów\r\n{LukaszName}\t{LukaszName}\t'=1+1\r\n",
            bed.Harness.Clipboard.Text);
        Assert.Equal("Cells copied: 6.", Assert.Single(bed.Harness.Notifications.Items).Message);

        // One empty cell replaces what was there, so that a paste does not bring the old block.
        window.CopyCommand.Execute(SheetTestBed.Cells(SheetTestBed.At(window, JanName, Attr.TelephoneNumber)));
        Assert.Equal(string.Empty, bed.Harness.Clipboard.Text);
    }

    // ---- Cell commands ----------------------------------------------------------------------------------------

    [Fact]
    public async Task FillDown_Clear_Revert_UndoAndRedo()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var lukasz = SheetTestBed.Cell(window, LukaszName, Attr.Title);

        window.FillDownCommand.Execute(Column(window, Attr.Title));
        Assert.Equal("Administrator systemów", lukasz.Text);

        window.ClearCommand.Execute(Column(window, Attr.Title));
        Assert.Empty(lukasz.Text);
        Assert.Equal(2, window.Counts.ChangedCells);

        window.RevertCommand.Execute(Column(window, Attr.Title));
        Assert.Equal("Programista", lukasz.Text);
        Assert.Equal(default, window.Counts);
        Assert.False(window.NextCommand.CanExecute(null));

        window.UndoCommand.Execute(null);
        Assert.Empty(lukasz.Text);
        Assert.True(window.RedoCommand.CanExecute(null));
        window.RedoCommand.Execute(null);
        Assert.Equal("Programista", lukasz.Text);
    }

    [Fact]
    public async Task ACommandWithoutCells_AsksForThem_AndCellsOutsideTheSheetAreLeftOut()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();

        window.ClearCommand.Execute(null);
        Assert.Equal("Select the cells first.", window.Status.Current.Message);

        window.ClearCommand.Execute(SheetTestBed.Cells(new SheetCellRef(7, 0), new SheetCellRef(0, 99)));
        Assert.Equal(default, window.Counts);

        window.ClearCommand.Execute(SheetTestBed.Cells(new SheetCellRef(7, 0), SheetTestBed.At(window, JanName, Attr.Title)));
        Assert.Equal(1, window.Counts.ChangedCells);
    }

    // ---- Columns ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task AColumn_IsAddedByReadingThatAttributeOnly_AndEditsStay()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        SheetTestBed.Cell(window, JanName, Attr.Title).EditText = "Kierownik";
        bed.Session.ClearOperations();

        window.SelectedAttribute = Attr.Mail;
        Assert.True(window.AddColumnCommand.CanExecute(null));
        await window.AddColumnCommand.ExecuteAsync(null);

        Assert.Equal(Attr.Mail, window.Columns[^1].Attribute);
        Assert.Equal(window.Columns.Count - 1, window.Columns[^1].Index);
        Assert.All(window.Rows, r => Assert.Equal(window.Columns.Count, r.Cells.Count));
        Assert.Equal("jan.kowalski@contoso.test", SheetTestBed.Cell(window, JanName, Attr.Mail).Text);
        Assert.Equal("Kierownik", SheetTestBed.Cell(window, JanName, Attr.Title).Text);
        Assert.StartsWith("Column added:", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Null(window.SelectedAttribute);
        Assert.DoesNotContain(window.AttributeChoices, c => c.LdapName == Attr.Mail);
        Assert.False(window.AddColumnCommand.CanExecute(null));
        Assert.True(window.UndoCommand.CanExecute(null));
        Assert.DoesNotContain(bed.Session.Operations, o => o.Kind == FakeOperationKind.Modify);
    }

    [Fact]
    public async Task AColumnOfAnObjectThatIsGone_GetsReadOnlyCells()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await bed.Session.DeleteAsync(bed.Lukasz, false, TestContext.Current.CancellationToken);

        window.SelectedAttribute = Attr.Mail;
        await window.AddColumnCommand.ExecuteAsync(null);

        var cell = SheetTestBed.Cell(window, LukaszName, Attr.Mail);
        Assert.True(cell.IsReadOnly);
        Assert.Contains("Reload the sheet", cell.ToolTip, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("Objects not found: 1.", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStoppedOrFailedColumnRead_AddsNothing()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var columns = window.Columns.Count;
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = operation => operation.Kind == FakeOperationKind.Search ? gate.Task : Task.CompletedTask;
        window.SelectedAttribute = Attr.Mail;

        var adding = window.AddColumnCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        Assert.False(window.CanEdit);
        window.StopCommand.Execute(null);
        gate.SetResult();
        await adding;

        Assert.Equal(columns, window.Columns.Count);
        Assert.Equal("Reading was stopped. The column was not added.", window.Status.Current.Message);
        Assert.True(window.CanEdit);

        bed.Session.BeforeOperationAsync = null;
        bed.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);
        await window.AddColumnCommand.ExecuteAsync(null);

        Assert.Equal(columns, window.Columns.Count);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("Could not read the column", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RemovingAColumnWithChanges_AsksFirst()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        SheetTestBed.Cell(window, JanName, Attr.Title).EditText = "Kierownik";
        var title = window.Columns[SheetTestBed.Column(window, Attr.Title)];
        var count = window.Columns.Count;
        Assert.True(window.RemoveColumnCommand.CanExecute(title));
        Assert.False(window.RemoveColumnCommand.CanExecute(null));

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await window.RemoveColumnCommand.ExecuteAsync(title);
        Assert.Equal(count, window.Columns.Count);
        Assert.Contains("Remove the column", Assert.Single(bed.Harness.Dialogs.Shown), StringComparison.Ordinal);

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(true);
        await window.RemoveColumnCommand.ExecuteAsync(window.Columns[SheetTestBed.Column(window, Attr.Title)]);

        Assert.Equal(count - 1, window.Columns.Count);
        Assert.DoesNotContain(window.Columns, c => c.Attribute == Attr.Title);
        Assert.All(window.Rows, r => Assert.Equal(window.Columns.Count, r.Cells.Count));
        Assert.Equal(default, window.Counts);
        Assert.False(window.UndoCommand.CanExecute(null));
        Assert.Contains(window.AttributeChoices, c => c.LdapName == Attr.Title);
        Assert.Equal("IT", SheetTestBed.Cell(window, JanName, Attr.Department).Text);
        Assert.False(window.RemoveColumnCommand.CanExecute(title));

        // A column without changes goes without a question.
        await window.RemoveColumnCommand.ExecuteAsync(window.Columns[0]);
        Assert.Equal(count - 2, window.Columns.Count);
        Assert.Equal(2, bed.Harness.Dialogs.Shown.Count);
    }

    // ---- Reload and conflicts ---------------------------------------------------------------------------------

    [Fact]
    public async Task Reload_MarksAValueChangedInTheDirectory_UntilItIsDecided()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var jan = SheetTestBed.Cell(window, JanName, Attr.Title);
        var lukasz = SheetTestBed.Cell(window, LukaszName, Attr.Title);
        jan.EditText = "Kierownik";
        lukasz.EditText = "Tester";
        bed.Session.SetValues(bed.Jan, Attr.Title, "Dyrektor");
        bed.Session.SetValues(bed.Lukasz, Attr.Title, "Architekt");
        bed.Session.SetValues(bed.Lukasz, Attr.Department, "Utrzymanie");

        await window.ReloadCommand.ExecuteAsync(null);

        Assert.Same(jan, SheetTestBed.Cell(window, JanName, Attr.Title));
        Assert.True(jan.IsConflict);
        Assert.Equal(SheetCellMark.Conflict, jan.Mark);
        Assert.Contains("Value in the directory: Dyrektor.", jan.ToolTip, StringComparison.Ordinal);
        Assert.Equal("Utrzymanie", SheetTestBed.Cell(window, LukaszName, Attr.Department).Text);
        Assert.Equal(2, window.Counts.ConflictCells);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.True(window.KeepMineCommand.CanExecute(null));
        Assert.False(window.UndoCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("Values changed in the directory: 2.", window.Status.Current.Message, StringComparison.Ordinal);

        window.KeepMineCommand.Execute(SheetTestBed.Cells(SheetTestBed.At(window, JanName, Attr.Title)));
        window.RevertCommand.Execute(SheetTestBed.Cells(SheetTestBed.At(window, LukaszName, Attr.Title)));

        Assert.False(jan.IsConflict);
        Assert.Equal("Kierownik", jan.Text);
        Assert.Equal("Architekt", lukasz.Text);
        Assert.False(lukasz.IsChanged);
        Assert.True(window.NextCommand.CanExecute(null));
        Assert.False(window.KeepMineCommand.CanExecute(null));
    }

    [Fact]
    public async Task Reload_TakesOutRowsThatAreGone()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        SheetTestBed.Cell(window, LukaszName, Attr.Title).EditText = "Tester";
        await bed.Session.DeleteAsync(bed.Jan, false, TestContext.Current.CancellationToken);

        await window.ReloadCommand.ExecuteAsync(null);

        var row = Assert.Single(window.Rows);
        Assert.Equal(LukaszName, row.Name);
        Assert.Equal(0, row.Index);
        Assert.Equal("Tester", SheetTestBed.Cell(window, LukaszName, Attr.Title).Text);
        Assert.Contains("Removed from the sheet because they are gone: 1.", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStoppedOrFailedReload_ChangesNothing()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        SheetTestBed.Cell(window, JanName, Attr.Title).EditText = "Kierownik";
        bed.Session.SetValues(bed.Jan, Attr.Title, "Dyrektor");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = operation => operation.Kind == FakeOperationKind.Search ? gate.Task : Task.CompletedTask;

        var reload = window.ReloadCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        window.StopCommand.Execute(null);
        gate.SetResult();
        await reload;

        Assert.Equal("Reading was stopped. The sheet is as it was.", window.Status.Current.Message);
        Assert.False(SheetTestBed.Cell(window, JanName, Attr.Title).IsConflict);
        Assert.True(window.UndoCommand.CanExecute(null));

        bed.Session.BeforeOperationAsync = null;
        bed.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);
        await window.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.False(SheetTestBed.Cell(window, JanName, Attr.Title).IsConflict);
        Assert.Equal("Read again", window.Status.Current.Action!.Label);
    }
}
