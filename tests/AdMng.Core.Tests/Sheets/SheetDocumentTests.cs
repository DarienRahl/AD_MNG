using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Sheets;
using AdMng.Testing;

namespace AdMng.Core.Tests.Sheets;

/// <summary>The grid operations of the sheet and their undo (docs/dev/p3-sheet-editor.md 5).</summary>
public class SheetDocumentTests
{
    private const string Hide = "msExchHideFromAddressLists";

    private readonly SheetFixture _f = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Sample => _f.Sample;

    /// <summary>Rows: 0 Jan, 1 Łukasz, 2 the computer, 3 the group.</summary>
    private Task<SheetDocument> OpenAsync() => _f.OpenAsync(
        [Sample.JanKowalski, Sample.LukaszWisniewski, Sample.Computer1, Sample.GroupIt],
        "title", "department", "description", "sAMAccountName", "telephoneNumber", Hide);

    private static SheetCellRef At(SheetDocument sheet, int row, string attribute) => SheetFixture.Cell(sheet, row, attribute);

    private static SheetCellRef[] Cells(SheetDocument sheet, string attribute, params int[] rows) =>
        [.. rows.Select(r => At(sheet, r, attribute))];

    [Fact]
    public async Task TheSheet_ShowsNamesAndValues_AndKnowsWhatCannotBeEdited()
    {
        var sheet = await OpenAsync();

        Assert.Equal((4, 6), (sheet.RowCount, sheet.ColumnCount));
        Assert.Equal("Jan Kowalski", sheet.Text(new SheetCellRef(0, SheetCellRef.NameColumn)));
        Assert.Equal("Administrator systemów", sheet.Text(At(sheet, 0, "title")));
        Assert.Equal(SheetReadOnlyReason.Name, sheet.ReadOnlyReason(new SheetCellRef(0, SheetCellRef.NameColumn)));
        Assert.Equal(SheetReadOnlyReason.ComputerLogon, sheet.ReadOnlyReason(At(sheet, 2, "sAMAccountName")));
        Assert.Equal(SheetReadOnlyReason.NotAllowed, sheet.ReadOnlyReason(At(sheet, 3, "title")));
        Assert.Equal(SheetReadOnlyReason.None, sheet.ReadOnlyReason(At(sheet, 2, "title")));
        Assert.Equal(SheetCellState.ReadOnly, sheet.State(At(sheet, 3, "department")));
        Assert.Equal(SheetCellState.None, sheet.State(At(sheet, 0, "title")));
        Assert.Equal(default, sheet.Counts());
        Assert.False(sheet.CanUndo);
    }

    [Fact]
    public async Task AnObjectWithSeveralValues_HasAReadOnlyCellThatShowsThem()
    {
        _f.Session.SetValues(Sample.GroupIt, Attr.Description, "Grupa IT", "Druga");

        var sheet = await OpenAsync();

        var cell = At(sheet, 3, "description");
        Assert.Equal(SheetReadOnlyReason.MultipleValues, sheet.ReadOnlyReason(cell));
        Assert.Equal("Grupa IT; Druga", sheet.Text(cell));
        Assert.Null(sheet.Value(cell));
        Assert.Null(sheet.ReadValue(cell));
        Assert.Empty(sheet.Set(cell, "x"));
        Assert.Empty(sheet.Clear([cell]));
    }

    [Fact]
    public async Task Typing_TrimsTheEnds_AndEmptyClears()
    {
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");

        Assert.Equal([title], sheet.Set(title, "  Kierownik IT  "));
        Assert.Equal("Kierownik IT", sheet.Text(title));
        Assert.Equal("Administrator systemów", sheet.ReadText(title));
        Assert.Equal(SheetCellState.Changed, sheet.State(title));

        sheet.Set(title, "   ");

        Assert.Equal(string.Empty, sheet.Text(title));
        Assert.Null(sheet.Value(title));
        Assert.Equal(SheetCellState.Changed, sheet.State(title));
    }

    [Fact]
    public async Task Typing_WhatIsThereAlready_ChangesNothing()
    {
        _f.Session.SetValues(Sample.JanKowalski, Attr.Title, " z odstępami ");
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");

        Assert.Empty(sheet.Set(title, " z odstępami "));

        // The ends trimmed away leave the same text for the cell that has no such spaces.
        var department = At(sheet, 0, "department");
        Assert.Empty(sheet.Set(department, "  IT "));
        Assert.Empty(sheet.Set(department, "IT"));
        Assert.False(sheet.CanUndo);
    }

    [Fact]
    public async Task ACaseChange_IsAChange_AndTypingTheOldValueBack_MakesTheCellCleanAgain()
    {
        var sheet = await OpenAsync();
        var department = At(sheet, 0, "department");

        sheet.Set(department, "it");

        Assert.Equal(SheetCellState.Changed, sheet.State(department));
        sheet.Set(department, "IT");
        Assert.Equal(SheetCellState.None, sheet.State(department));
        Assert.Equal(default, sheet.Counts());
    }

    [Theory]
    [InlineData("PRAWDA", "TRUE")]
    [InlineData("prawda", "TRUE")]
    [InlineData("true", "TRUE")]
    [InlineData("1", "TRUE")]
    [InlineData("Fałsz", "FALSE")]
    [InlineData("0", "FALSE")]
    public async Task ABooleanCell_AcceptsTheWordsAndNumbers(string typed, string written)
    {
        var sheet = await OpenAsync();
        var cell = At(sheet, 0, Hide);

        sheet.Set(cell, typed);

        Assert.Equal(written, sheet.Value(cell));
        Assert.Equal(SheetCellState.Changed, sheet.State(cell));
        Assert.Null(sheet.Issue(cell));
    }

    [Fact]
    public async Task AnInvalidValue_IsMarked_WithItsReason()
    {
        var sheet = await OpenAsync();
        var hidden = At(sheet, 0, Hide);
        var sam = At(sheet, 0, "sAMAccountName");
        var department = At(sheet, 1, "department");
        var groupSam = At(sheet, 3, "sAMAccountName");

        sheet.Set(hidden, "może");
        sheet.Set(sam, "bardzo.dlugi.login.ponad20");
        sheet.Set(department, new string('x', 65));
        sheet.Set(groupSam, "GG_grupa_o_dluzszej_nazwie_niz_20");

        Assert.Equal(SheetCellState.Changed | SheetCellState.Invalid, sheet.State(hidden));
        Assert.Equal(IssueCodes.InvalidValue, sheet.Issue(hidden)!.Code);
        Assert.Equal(IssueCodes.TooLong, sheet.Issue(sam)!.Code);
        Assert.Equal(IssueCodes.TooLong, sheet.Issue(department)!.Code);
        Assert.Null(sheet.Issue(groupSam));
        Assert.Equal(new SheetCounts(4, 3, 3, 0, 0), sheet.Counts());
    }

    [Fact]
    public async Task ReadOnlyCells_IgnoreTyping()
    {
        var sheet = await OpenAsync();

        Assert.Empty(sheet.Set(At(sheet, 2, "sAMAccountName"), "NOWY$"));
        Assert.Empty(sheet.Set(At(sheet, 3, "title"), "x"));
        Assert.Empty(sheet.Set(new SheetCellRef(0, SheetCellRef.NameColumn), "x"));
        Assert.Equal(default, sheet.Counts());
    }

    [Fact]
    public async Task Undo_AndRedo_TakeOneCommandAtATime()
    {
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");
        var department = At(sheet, 0, "department");
        sheet.Set(title, "Pierwszy");
        sheet.Set(title, "Drugi");
        sheet.Set(department, "Kadry");

        Assert.Equal([department], sheet.Undo());
        Assert.Equal("IT", sheet.Text(department));
        Assert.Equal([title], sheet.Undo());
        Assert.Equal("Pierwszy", sheet.Text(title));
        Assert.True(sheet.CanRedo);
        Assert.Equal([title], sheet.Redo());
        Assert.Equal("Drugi", sheet.Text(title));

        sheet.Set(title, "Trzeci");

        Assert.False(sheet.CanRedo);
        Assert.Empty(sheet.Redo());
        sheet.Undo();
        sheet.Undo();
        sheet.Undo();
        Assert.Equal("Administrator systemów", sheet.Text(title));
        Assert.Empty(sheet.Undo());
    }

    [Fact]
    public async Task Undo_KeepsAHundredSteps()
    {
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");
        for (var i = 0; i < SheetDocument.MaxUndoSteps + 10; i++)
        {
            sheet.Set(title, $"Wersja {i}");
        }

        var undone = 0;
        while (sheet.Undo().Count > 0)
        {
            undone++;
        }

        Assert.Equal(SheetDocument.MaxUndoSteps, undone);
        Assert.Equal("Wersja 9", sheet.Text(title));
    }

    [Fact]
    public async Task Paste_WritesTheBlockFromTheTopLeftOfTheSelection()
    {
        var sheet = await OpenAsync();
        SheetCellRef[] selection = [At(sheet, 1, "department"), At(sheet, 0, "title")];

        var result = sheet.Paste(selection, "Analityk\tKadry\r\nTester\tKontrola\r\n");

        Assert.Equal(4, result.Written);
        Assert.False(result.Rejected);
        Assert.Equal(("Analityk", "Kadry"), (sheet.Text(At(sheet, 0, "title")), sheet.Text(At(sheet, 0, "department"))));
        Assert.Equal(("Tester", "Kontrola"), (sheet.Text(At(sheet, 1, "title")), sheet.Text(At(sheet, 1, "department"))));
        Assert.Equal(4, sheet.Undo().Count);
        Assert.Equal("Administrator systemów", sheet.Text(At(sheet, 0, "title")));
    }

    [Fact]
    public async Task Paste_AddsNoRowsOrColumns_AndCountsTheRest()
    {
        var sheet = await OpenAsync();

        var result = sheet.Paste([At(sheet, 3, Hide)], "TRUE\tpoza\r\nFALSE\t\r\n");

        Assert.Equal(1, result.Written);
        Assert.Equal("TRUE", sheet.Text(At(sheet, 3, Hide)));
        Assert.Equal(2, result.Outside);
    }

    [Fact]
    public async Task Paste_OfOneCellIntoASelection_FillsEveryCellThatCanBeEdited()
    {
        var sheet = await OpenAsync();
        var selection = Cells(sheet, "title", 0, 1, 2, 3).Append(new SheetCellRef(0, SheetCellRef.NameColumn)).ToList();

        var result = sheet.Paste(selection, "Konsultant\r\n");

        Assert.Equal(3, result.Written);
        Assert.Equal(2, result.ReadOnly);
        Assert.Equal(["Konsultant", "Konsultant", "Konsultant"], new[] { 0, 1, 2 }.Select(r => sheet.Text(At(sheet, r, "title"))));
    }

    [Fact]
    public async Task Paste_BlankCellsChangeNothing()
    {
        var sheet = await OpenAsync();

        var result = sheet.Paste([At(sheet, 0, "title")], "\tKadry\r\n  \t\r\n");

        Assert.Equal(1, result.Written);
        Assert.Equal("Administrator systemów", sheet.Text(At(sheet, 0, "title")));
        Assert.Equal("Programista", sheet.Text(At(sheet, 1, "title")));
        Assert.Equal("Kadry", sheet.Text(At(sheet, 0, "department")));
        var blankFill = sheet.Paste(Cells(sheet, "title", 0, 1), "\r\n");
        Assert.Equal(0, blankFill.Written);
    }

    [Fact]
    public async Task Paste_NormalizesCells_AndRemovesTheExportApostrophe()
    {
        var sheet = await OpenAsync();

        sheet.Paste([At(sheet, 0, "title")], "'=Kierownik\u00a0 Projektu\ufeff \t\"Kadry\r\ni płace\"");

        Assert.Equal("=Kierownik Projektu", sheet.Text(At(sheet, 0, "title")));
        Assert.Equal("Kadry\r\ni płace", sheet.Text(At(sheet, 0, "department")));
    }

    [Fact]
    public async Task Paste_SkipsAndCountsReadOnlyErrorsAndTooLongValues()
    {
        var sheet = await OpenAsync();
        var block = string.Join("\r\n",
            "#N/D!\t" + new string('x', 65),
            "#ARG!\tKadry",
            "Koordynator\tKadry",
            "Kierownik\tKadry");

        var result = sheet.Paste([At(sheet, 0, "title")], block);

        Assert.Equal(2, result.Errors);
        Assert.Equal(1, result.TooLong);
        Assert.Equal(2, result.ReadOnly);
        Assert.Equal(3, result.Written);
        Assert.Equal("Programista", sheet.Text(At(sheet, 1, "title")));
        Assert.Equal("Koordynator", sheet.Text(At(sheet, 2, "title")));
    }

    [Fact]
    public async Task Paste_ChecksTheSamAccountNameLimitOfTheObjectKind()
    {
        var sheet = await OpenAsync();
        var name = "bardzo.dlugi.login.ponad20";

        var result = sheet.Paste(Cells(sheet, "sAMAccountName", 0, 3), name);

        Assert.Equal(1, result.TooLong);
        Assert.Equal(1, result.Written);
        Assert.Equal(name, sheet.Text(At(sheet, 3, "sAMAccountName")));
    }

    [Fact]
    public async Task Paste_MarksScientificNotation()
    {
        var sheet = await OpenAsync();

        var result = sheet.Paste([At(sheet, 0, "telephoneNumber")], "4,8E+10");

        Assert.Equal((1, 1), (result.Written, result.Scientific));
        Assert.Equal(SheetCellState.Changed | SheetCellState.Check, sheet.State(At(sheet, 0, "telephoneNumber")));
        Assert.Equal(1, sheet.Counts().CheckCells);
    }

    [Fact]
    public async Task ACopyPastedBack_ChangesNothing()
    {
        _f.Session.SetValues(Sample.JanKowalski, Attr.Description, "Linia 1\r\nLinia 2  i  spacje ");
        _f.Session.SetValues(Sample.JanKowalski, Attr.Title, "=HYPERLINK(1)");
        _f.Session.SetValues(Sample.JanKowalski, Attr.TelephoneNumber, "+48 22 123 45 67");
        _f.Session.SetValues(Sample.LukaszWisniewski, Attr.Department, "\"Społem\"");
        _f.Session.SetValues(Sample.GroupIt, Attr.Description, "a", "b");
        var sheet = await OpenAsync();
        SheetCellRef[] all = [new(0, SheetCellRef.NameColumn), new(3, sheet.ColumnCount - 1)];

        var copy = sheet.CopyText(all);
        var result = sheet.Paste(all, copy);

        Assert.False(result.Rejected);
        Assert.Equal(0, result.Written);
        Assert.Equal(0, result.ReadOnly);
        Assert.Equal(default, sheet.Counts());
    }

    [Fact]
    public async Task Paste_StartingInTheNameColumn_MustRepeatTheNames()
    {
        var sheet = await OpenAsync();
        var start = new SheetCellRef(0, SheetCellRef.NameColumn);

        var sorted = sheet.Paste([start], "Łukasz Wiśniewski\tX\r\nJan Kowalski\tY\r\n");

        Assert.Equal((0, 0, true), (sorted.MismatchRow, sorted.Written, sorted.Rejected));
        Assert.False(sheet.CanUndo);

        var shifted = sheet.Paste([start], "Jan Kowalski\tX\r\nJan Kowalski\tY\r\n");

        Assert.Equal(1, shifted.MismatchRow);
        Assert.Equal(default, sheet.Counts());

        var right = sheet.Paste([start], "Jan Kowalski\tSzef\r\nŁukasz Wiśniewski\tZastępca\r\n\r\n");

        Assert.False(right.Rejected);
        Assert.Equal(2, right.Written);
        Assert.Equal("Zastępca", sheet.Text(At(sheet, 1, "title")));
    }

    [Fact]
    public async Task Paste_ExtraRowsBeyondTheSheet_AreNotAMismatch()
    {
        var sheet = await OpenAsync();

        var result = sheet.Paste([new SheetCellRef(3, SheetCellRef.NameColumn)], "GG_IT\r\nJan Kowalski\tx\r\n");

        Assert.False(result.Rejected);
        Assert.Equal(2, result.Outside);
    }

    [Fact]
    public async Task Paste_WithNoTextOrSelection_DoesNothing()
    {
        var sheet = await OpenAsync();

        Assert.Equal(0, sheet.Paste([At(sheet, 0, "title")], null).Written);
        Assert.Equal(0, sheet.Paste([At(sheet, 0, "title")], string.Empty).Written);
        Assert.Equal(0, sheet.Paste([], "x").Written);
        Assert.Throws<ArgumentOutOfRangeException>(() => sheet.Paste([new SheetCellRef(9, 0)], "x"));
    }

    [Fact]
    public async Task FillDown_TakesTheTopSelectedCellOfEachColumn()
    {
        var sheet = await OpenAsync();
        var selection = Cells(sheet, "title", 2, 0, 1).Concat(Cells(sheet, "department", 1, 2, 3)).ToList();
        sheet.Set(At(sheet, 0, "title"), "Szef");

        var changed = sheet.FillDown(selection);

        // Title: rows 1 and 2 take row 0. Department: row 2 takes row 1; the group cannot hold one.
        Assert.Equal(3, changed.Count);
        Assert.Equal(["Szef", "Szef", "Szef"], new[] { 0, 1, 2 }.Select(r => sheet.Text(At(sheet, r, "title"))));
        Assert.Equal("IT", sheet.Text(At(sheet, 2, "department")));
        Assert.Equal(3, sheet.Undo().Count);
        Assert.Equal("Szef", sheet.Text(At(sheet, 0, "title")));
    }

    [Fact]
    public async Task FillDown_FromACellThatCannotHoldTheValue_LeavesTheColumn()
    {
        // The group comes first: it has no title, so filling down from it must not clear the titles below.
        var sheet = await _f.OpenAsync([Sample.GroupIt, Sample.JanKowalski, Sample.LukaszWisniewski], "title", "description");
        _f.Session.SetValues(Sample.GroupIt, Attr.Description, "Grupa", "IT");
        await _f.ReloadAsync(sheet);

        var changed = sheet.FillDown(Cells(sheet, "title", 0, 1, 2).Concat(Cells(sheet, "description", 0, 1, 2)).ToList());

        Assert.Empty(changed);
        Assert.Equal("Administrator systemów", sheet.Text(At(sheet, 1, "title")));
        Assert.Empty(sheet.FillDown(Cells(sheet, "title", 1)));
    }

    [Fact]
    public async Task FillDown_FromTheSamOfAComputer_WritesTheAccountsThatCanTakeIt()
    {
        var sheet = await _f.OpenAsync([Sample.Computer1, Sample.JanKowalski, Sample.Computer2], "sAMAccountName");

        var changed = sheet.FillDown(Cells(sheet, "sAMAccountName", 0, 1, 2));

        // The computer's own name cannot be typed over, but it can be read: the user takes it, the other computer does not.
        Assert.Equal([At(sheet, 1, "sAMAccountName")], changed);
        Assert.Equal("WAW-PC001$", sheet.Text(At(sheet, 1, "sAMAccountName")));
        Assert.Equal("WAW-PC002$", sheet.Text(At(sheet, 2, "sAMAccountName")));
    }

    [Fact]
    public async Task Clear_EmptiesTheSelectedCells_AndRevert_PutsBackWhatWasRead()
    {
        var sheet = await OpenAsync();
        var selection = Cells(sheet, "title", 0, 1, 3).Append(new SheetCellRef(0, SheetCellRef.NameColumn)).ToList();

        Assert.Equal(2, sheet.Clear(selection).Count);
        Assert.Equal(string.Empty, sheet.Text(At(sheet, 0, "title")));
        Assert.Equal(2, sheet.Counts().ChangedCells);

        Assert.Equal(2, sheet.Revert(selection).Count);
        Assert.Equal("Programista", sheet.Text(At(sheet, 1, "title")));
        Assert.Equal(default, sheet.Counts());
        Assert.Empty(sheet.Revert(selection));
        Assert.Equal(2, sheet.Undo().Count);
        Assert.Equal(2, sheet.Counts().ChangedCells);
    }

    [Fact]
    public async Task CopyText_GivesTheRectangleAroundTheSelection_SafeForASpreadsheet()
    {
        _f.Session.SetValues(Sample.JanKowalski, Attr.Title, "@cmd|' /c calc'!A1");
        _f.Session.SetValues(Sample.LukaszWisniewski, Attr.Title, "Linia 1\r\nLinia\t2");
        var sheet = await OpenAsync();

        var text = sheet.CopyText([At(sheet, 1, "department"), new SheetCellRef(0, SheetCellRef.NameColumn)]);

        Assert.Equal(
            "Jan Kowalski\t'@cmd|' /c calc'!A1\tIT\r\nŁukasz Wiśniewski\tLinia 1  Linia 2\tIT\r\n",
            text);
        Assert.Equal("Programista", (await OpenWithTitleAsync()).CopyText([At(sheet, 1, "title")]));
        Assert.Equal(string.Empty, sheet.CopyText([]));
    }

    private async Task<SheetDocument> OpenWithTitleAsync()
    {
        _f.Session.SetValues(Sample.LukaszWisniewski, Attr.Title, "Programista");
        return await OpenAsync();
    }

    [Fact]
    public async Task CopyText_OfAColumnKeepsAnEmptyLastCell()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 1, "title"), string.Empty);

        var text = sheet.CopyText(Cells(sheet, "title", 0, 1));

        Assert.Equal("Administrator systemów\r\n\r\n", text);
        var other = await OpenAsync();
        other.Paste([At(other, 0, "department")], text);
        Assert.Equal("Administrator systemów", other.Text(At(other, 0, "department")));
        Assert.Equal("IT", other.Text(At(other, 1, "department")));
    }

    [Fact]
    public async Task AddColumn_TakesTheValuesRead_AndKeepsEditsAndHistory()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");
        await _f.Session.DeleteAsync(Sample.LukaszWisniewski, subtree: false, Ct);

        sheet.AddColumn("company", await _f.ReadAgainAsync(sheet.ObjectGuids, "company"));

        Assert.Equal(7, sheet.ColumnCount);
        Assert.Equal(SheetFixture.Company, sheet.Text(At(sheet, 0, "company")));
        Assert.Equal(SheetReadOnlyReason.NotRead, sheet.ReadOnlyReason(At(sheet, 1, "company")));
        Assert.Equal(SheetReadOnlyReason.NotAllowed, sheet.ReadOnlyReason(At(sheet, 3, "company")));
        Assert.Equal("Szef", sheet.Text(At(sheet, 0, "title")));
        Assert.True(sheet.CanUndo);
        Assert.Single(sheet.Undo());
        Assert.Equal("Administrator systemów", sheet.Text(At(sheet, 0, "title")));
    }

    [Fact]
    public async Task AddColumn_RefusesWhatIsNoColumnOrThereAlready()
    {
        var sheet = await OpenAsync();
        var values = await _f.ReadAgainAsync(sheet.ObjectGuids, "company");

        Assert.Throws<InvalidOperationException>(() => sheet.AddColumn("TITLE", values));
        Assert.Throws<ArgumentException>(() => sheet.AddColumn("unicodePwd", values));
        Assert.Throws<ArgumentException>(() => sheet.AddColumn("mail", values));
        Assert.Equal(6, sheet.ColumnCount);
    }

    [Fact]
    public async Task RemoveColumn_TakesItsEditsAndTheHistoryAway()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");
        sheet.Set(At(sheet, 0, "department"), "Kadry");

        sheet.RemoveColumn(0);

        Assert.Equal("department", sheet.Columns[0]);
        Assert.Equal(1, sheet.Counts().ChangedCells);
        Assert.False(sheet.CanUndo);
        Assert.Throws<ArgumentOutOfRangeException>(() => sheet.RemoveColumn(5));
    }

    [Fact]
    public async Task ASheet_HasAtMostTwentyColumnsAndFiveThousandRows_AndNamesAreUnique()
    {
        var rows = await _f.ReadAsync([Sample.JanKowalski], "title");

        Assert.Throws<ArgumentException>(() => new SheetDocument(rows, ["title", "TITLE"], _f.Schema));
        Assert.Throws<ArgumentException>(() => new SheetDocument(rows, ["department"], _f.Schema));
        Assert.Throws<ArgumentException>(() => new SheetDocument([rows[0], rows[0]], ["title"], _f.Schema));
        var columns = SheetAttributes.Offered([rows[0].ObjectClasses], _f.Schema).Take(SheetAttributes.MaxColumns + 1).ToList();
        Assert.Equal(SheetAttributes.MaxColumns + 1, columns.Count);
        var wide = await _f.ReadAsync([Sample.JanKowalski], [.. columns]);
        Assert.Throws<ArgumentException>(() => new SheetDocument(wide, columns, _f.Schema));
        var full = new SheetDocument(wide, columns.Take(SheetAttributes.MaxColumns), _f.Schema);
        Assert.Throws<InvalidOperationException>(() => full.AddColumn(columns[^1], wide));

        var many = Enumerable.Range(0, SheetAttributes.MaxRows + 1)
            .Select(_ => new SheetObject(Guid.NewGuid(), Sample.JanKowalski, "Jan Kowalski", rows[0].ObjectClasses,
                new Dictionary<string, IReadOnlyList<string>> { ["title"] = [] }));
        Assert.Throws<ArgumentException>(() => new SheetDocument(many, ["title"], _f.Schema));
    }

    [Fact]
    public async Task FiveThousandRows_AreOneSheet()
    {
        var classes = (await _f.ReadAsync([Sample.JanKowalski], "title"))[0].ObjectClasses;
        var rows = Enumerable.Range(0, SheetAttributes.MaxRows)
            .Select(i => new SheetObject(Guid.NewGuid(), $"CN=Osoba {i},{Sample.ItOu}", $"Osoba {i}", classes,
                new Dictionary<string, IReadOnlyList<string>> { ["title"] = ["Stażysta"], ["department"] = [] }))
            .ToList();
        var sheet = new SheetDocument(rows, ["title", "department"], _f.Schema);
        var all = Enumerable.Range(0, sheet.RowCount).Select(r => At(sheet, r, "title")).ToList();

        sheet.Set(all[0], "Kierownik");
        var changed = sheet.FillDown(all);

        Assert.Equal(SheetAttributes.MaxRows - 1, changed.Count);
        Assert.Equal(new SheetCounts(SheetAttributes.MaxRows, SheetAttributes.MaxRows, 0, 0, 0), sheet.Counts());
        Assert.Equal(SheetAttributes.MaxRows - 1, sheet.Undo().Count);
        Assert.Equal(1, sheet.Counts().ChangedCells);
        Assert.Single(sheet.ToPlanRequest("x").Objects);
    }

    [Fact]
    public async Task NothingNamesAValue()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Tajny tytuł");
        var request = sheet.ToPlanRequest("Zmiany");
        var result = sheet.Paste([At(sheet, 1, "title")], "Inny tytuł");

        Assert.Equal("SheetDocument(4 rows, 6 columns)", sheet.ToString());
        Assert.Equal("SheetPlanRequest(1 objects)", request.ToString());
        Assert.Equal("SheetObjectEdit(1 cells)", request.Objects[0].ToString());
        Assert.Equal("SheetCellEdit()", request.Objects[0].Cells[0].ToString());
        Assert.DoesNotContain("tytuł", result.ToString(), StringComparison.Ordinal);
    }
}
