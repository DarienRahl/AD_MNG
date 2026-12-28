using AdMng.Core.ActiveDirectory;
using AdMng.Core.Sheets;
using AdMng.Testing;

namespace AdMng.Core.Tests.Sheets;

/// <summary>Reload and conflicts (docs/dev/p3-sheet-editor.md 6).</summary>
public class SheetReloadTests
{
    private readonly SheetFixture _f = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Sample => _f.Sample;

    private Task<SheetDocument> OpenAsync() =>
        _f.OpenAsync([Sample.JanKowalski, Sample.LukaszWisniewski], "title", "department", "description");

    private static SheetCellRef At(SheetDocument sheet, int row, string attribute) => SheetFixture.Cell(sheet, row, attribute);

    private void SetTitle(string dn, params string[] values) => _f.Session.SetValues(dn, Attr.Title, [.. values]);

    [Fact]
    public async Task Reload_TakesNewValuesIntoCleanCells_AndRenamesIntoTheRows()
    {
        var sheet = await OpenAsync();
        SetTitle(Sample.JanKowalski, "Dyrektor");
        var moved = await _f.Session.MoveAsync(Sample.LukaszWisniewski, Sample.SalesOu, "CN=Łukasz Nowak", Ct);

        Assert.Equal(0, await _f.ReloadAsync(sheet));

        Assert.Equal("Dyrektor", sheet.Text(At(sheet, 0, "title")));
        Assert.Equal(SheetCellState.None, sheet.State(At(sheet, 0, "title")));
        Assert.Equal(moved, sheet.Object(1).DistinguishedName);
        Assert.Equal("Łukasz Nowak", sheet.Text(new SheetCellRef(1, SheetCellRef.NameColumn)));
    }

    [Fact]
    public async Task Reload_LeavesOutGoneRows_AndCountsThem()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");
        sheet.Set(At(sheet, 1, "title"), "Szef");
        await _f.Session.DeleteAsync(Sample.JanKowalski, subtree: false, Ct);

        Assert.Equal(1, await _f.ReloadAsync(sheet));

        Assert.Equal(1, sheet.RowCount);
        Assert.Equal("Łukasz Wiśniewski", sheet.Object(0).Name);
        Assert.Equal(1, sheet.Counts().ChangedCells);
        Assert.False(sheet.CanUndo);
    }

    [Fact]
    public async Task Reload_KeepsEditsTheDirectoryDidNotTouch()
    {
        var sheet = await OpenAsync();
        sheet.Set(At(sheet, 0, "title"), "Szef");

        await _f.ReloadAsync(sheet);

        Assert.Equal("Szef", sheet.Text(At(sheet, 0, "title")));
        Assert.Equal(SheetCellState.Changed, sheet.State(At(sheet, 0, "title")));
        Assert.Equal("Szef", sheet.ToPlanRequest("t").Objects[0].Cells[0].Value);
    }

    [Fact]
    public async Task Reload_OfAValueChangedMeanwhile_MarksAConflict_ThatTheOperatorDecides()
    {
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");
        sheet.Set(title, "Szef");
        SetTitle(Sample.JanKowalski, "Dyrektor");

        await _f.ReloadAsync(sheet);

        Assert.Equal(SheetCellState.Changed | SheetCellState.Conflict, sheet.State(title));
        Assert.Equal("Dyrektor", sheet.ReadText(title));
        Assert.Equal("Szef", sheet.Text(title));
        Assert.Equal(1, sheet.Counts().ConflictCells);
        Assert.Throws<InvalidOperationException>(() => sheet.ToPlanRequest("t"));

        // Typing or pasting over the cell is no decision.
        sheet.Set(title, "Prezes");
        Assert.Equal(SheetCellState.Changed | SheetCellState.Conflict, sheet.State(title));
        sheet.Paste([title], "Kierownik");
        Assert.Equal(SheetCellState.Changed | SheetCellState.Conflict, sheet.State(title));
        sheet.Clear([title]);
        Assert.Equal(SheetCellState.Changed | SheetCellState.Conflict, sheet.State(title));
        sheet.Set(title, "Szef");

        Assert.Equal([title], sheet.KeepMine([title]));

        Assert.Equal(SheetCellState.Changed, sheet.State(title));
        var edit = Assert.Single(Assert.Single(sheet.ToPlanRequest("t").Objects).Cells);
        Assert.Equal(("Dyrektor", "Szef"), (edit.Expected, edit.Value));
        Assert.Equal([title], sheet.Undo());
        Assert.Equal(1, sheet.Counts().ConflictCells);
    }

    [Fact]
    public async Task Revert_OfAConflict_TakesTheDirectoryValue()
    {
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");
        sheet.Set(title, "Szef");
        SetTitle(Sample.JanKowalski, "Dyrektor");
        await _f.ReloadAsync(sheet);

        sheet.Revert([title]);

        Assert.Equal("Dyrektor", sheet.Text(title));
        Assert.Equal(SheetCellState.None, sheet.State(title));
        Assert.Empty(sheet.ToPlanRequest("t").Objects);
    }

    [Fact]
    public async Task SettingTheDirectoryValue_ResolvesAConflict()
    {
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");
        sheet.Set(title, "Szef");
        SetTitle(Sample.JanKowalski, "Dyrektor");
        await _f.ReloadAsync(sheet);

        sheet.Set(title, "Dyrektor");

        Assert.Equal(SheetCellState.None, sheet.State(title));
        Assert.Equal(default, sheet.Counts());
    }

    [Fact]
    public async Task Reload_OfAValueThatIsTheEditedOne_LeavesTheCellClean()
    {
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");
        var department = At(sheet, 0, "department");
        sheet.Set(title, "Szef");
        sheet.Set(department, string.Empty);
        SetTitle(Sample.JanKowalski, "Szef");
        _f.Session.SetValues(Sample.JanKowalski, Attr.Department);

        await _f.ReloadAsync(sheet);

        Assert.Equal(SheetCellState.None, sheet.State(title));
        Assert.Equal(SheetCellState.None, sheet.State(department));
        Assert.Equal(default, sheet.Counts());
    }

    [Fact]
    public async Task AConflictStays_UntilDecided_AcrossReloads()
    {
        var sheet = await OpenAsync();
        var title = At(sheet, 0, "title");
        sheet.Set(title, "Szef");
        SetTitle(Sample.JanKowalski, "Dyrektor");
        await _f.ReloadAsync(sheet);

        await _f.ReloadAsync(sheet);

        Assert.Equal(1, sheet.Counts().ConflictCells);
        SetTitle(Sample.JanKowalski, "Szef");
        await _f.ReloadAsync(sheet);
        Assert.Equal(default, sheet.Counts());
    }

    [Fact]
    public async Task ACellThatGetsSeveralValues_IsAConflict_AndCanOnlyBeReverted()
    {
        var sheet = await OpenAsync();
        var description = At(sheet, 0, "description");
        sheet.Set(description, "Nowy opis");
        _f.Session.SetValues(Sample.JanKowalski, Attr.Description, "a", "b");

        await _f.ReloadAsync(sheet);

        Assert.Equal(SheetReadOnlyReason.MultipleValues, sheet.ReadOnlyReason(description));
        Assert.Equal(SheetCellState.ReadOnly | SheetCellState.Changed | SheetCellState.Conflict, sheet.State(description));
        Assert.Empty(sheet.KeepMine([description]));
        Assert.Empty(sheet.Set(description, "x"));
        Assert.Single(sheet.Revert([description]));
        Assert.Equal("a; b", sheet.Text(description));
        Assert.Equal(default, sheet.Counts());
    }

    [Fact]
    public async Task Reload_WithoutAColumn_IsRefused()
    {
        var sheet = await OpenAsync();
        var read = await _f.ReadAgainAsync(sheet.ObjectGuids, "title");

        Assert.Throws<ArgumentException>(() => sheet.Rebase(read));
        Assert.Equal(2, sheet.RowCount);
    }
}
