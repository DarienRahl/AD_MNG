using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Sheets;
using AdMng.Testing;

namespace AdMng.Core.Tests.Sheets;

/// <summary>Plans of the sheet through the real executor and rollback planner (docs/dev/p3-sheet-editor.md 6, 7).</summary>
public class SheetExecutionTests
{
    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();
    private readonly SheetFixture _f = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Sample => _f.Sample;

    private async Task<SheetDocument> EditedAsync()
    {
        var sheet = await _f.OpenAsync([Sample.JanKowalski, Sample.LukaszWisniewski], "title", "department", "mail");
        sheet.Set(SheetFixture.Cell(sheet, 0, "title"), "Kierownik IT");
        sheet.Set(SheetFixture.Cell(sheet, 0, "department"), string.Empty);
        sheet.Set(SheetFixture.Cell(sheet, 1, "title"), "Starszy programista");
        return sheet;
    }

    private Task<ChangePlan> PlanAsync(SheetDocument sheet) =>
        new SheetPlanner(_time).PlanAsync(_f.Session, sheet.ToPlanRequest("Arkusz"), null, null, Ct);

    private Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        new BatchExecutor(new InMemoryAuditLog(), _time).ExecuteAsync(_f.Session, plan, Fast, null, Ct);

    private IReadOnlyList<string> Values(string dn, string attribute) => _f.Session.GetValues(dn, attribute);

    [Fact]
    public async Task ExecutionWritesTheChangedCells_AndAReloadMakesThemClean_AndTheUndoRestoresThem()
    {
        var sheet = await EditedAsync();

        var result = await ExecuteAsync(await PlanAsync(sheet));

        Assert.Equal((2, 0), (result.SucceededCount, result.FailedCount));
        Assert.Equal(["Kierownik IT"], Values(Sample.JanKowalski, Attr.Title));
        Assert.Empty(Values(Sample.JanKowalski, Attr.Department));
        await _f.ReloadAsync(sheet);
        Assert.Equal(default, sheet.Counts());

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undo = await ExecuteAsync(rollback);

        Assert.Equal("Rollback: Arkusz", rollback.Title);
        Assert.Equal(2, undo.SucceededCount);
        Assert.Equal(["Administrator systemów"], Values(Sample.JanKowalski, Attr.Title));
        Assert.Equal(["IT"], Values(Sample.JanKowalski, Attr.Department));
        Assert.Equal(["Programista"], Values(Sample.LukaszWisniewski, Attr.Title));
    }

    [Fact]
    public async Task AValueChangedAfterThePlan_IsAConflict_AndTheCellStaysChangedAfterAReload()
    {
        var sheet = await EditedAsync();
        var plan = await PlanAsync(sheet);
        _f.Session.SetValues(Sample.LukaszWisniewski, Attr.Title, "Architekt");

        var result = await ExecuteAsync(plan);

        Assert.Equal((1, 1), (result.SucceededCount, result.FailedCount));
        var failed = Assert.Single(Assert.Single(result.Objects, o => o.Plan.DistinguishedName == Sample.LukaszWisniewski).Changes);
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, failed.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(["Architekt"], Values(Sample.LukaszWisniewski, Attr.Title));

        await _f.ReloadAsync(sheet);

        Assert.Equal(1, sheet.Counts().ChangedCells);
        Assert.Equal(SheetCellState.Changed | SheetCellState.Conflict, sheet.State(SheetFixture.Cell(sheet, 1, "title")));
        Assert.Equal(SheetCellState.None, sheet.State(SheetFixture.Cell(sheet, 0, "title")));
    }

    [Fact]
    public async Task AnObjectWithAnError_IsSkipped_AndTheOthersRun()
    {
        var sheet = await EditedAsync();
        _f.Session.SetValues(Sample.JanKowalski, Attr.Title, "Dyrektor");

        var result = await ExecuteAsync(await PlanAsync(sheet));

        Assert.Equal((1, 1), (result.SucceededCount, result.SkippedCount));
        Assert.Equal(["Dyrektor"], Values(Sample.JanKowalski, Attr.Title));
        Assert.Equal(["IT"], Values(Sample.JanKowalski, Attr.Department));
        Assert.Equal(["Starszy programista"], Values(Sample.LukaszWisniewski, Attr.Title));
    }
}
