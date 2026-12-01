using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch;

/// <summary>
/// Plans of the value planner through the real executor and rollback planner (design note
/// docs/dev/phase3-card-assignment.md D13, D14): every step is a compare-and-swap of the whole value set.
/// </summary>
public class ValueAssignmentExecutionTests
{
    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;

    public ValueAssignmentExecutionTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time, schema: FakeSchema.Create(cards: true));
        _company = _builder.AddSampleCompany();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private string Jan => _company.JanKowalski;

    private Task<ChangePlan> PlanAsync(string value, ValueAssignmentKind kind = ValueAssignmentKind.Replace)
    {
        var guid = Guid.Parse(Assert.Single(Session.GetValues(Jan, Attr.ObjectGuid)));
        var request = new ValueAssignmentRequest(Attr.SerialNumber, [new ValueAssignment(guid, Jan, value, 1) { Kind = kind }])
        {
            Title = "Assign cards (serialNumber)",
            Uniqueness = CardUidKeyer.Instance,
        };
        return new ValueAssignmentPlanner(_time).PlanAsync(Session, request, null, null, Ct);
    }

    private Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        new BatchExecutor(new InMemoryAuditLog(), _time).ExecuteAsync(Session, plan, Fast, null, Ct);

    private IReadOnlyList<string> Cards() => Session.GetValues(Jan, Attr.SerialNumber);

    [Fact]
    public async Task AWholeSetSwap_FailsAsAConflict_WhenTheSameCardWasAddedMeanwhile()
    {
        Session.SetValues(Jan, Attr.SerialNumber, "0A0B0C0D");
        var plan = await PlanAsync("04A1B2C3", ValueAssignmentKind.Add);
        Session.SetValues(Jan, Attr.SerialNumber, "0A0B0C0D", "04A1B2C3");

        var result = await ExecuteAsync(plan);

        Assert.Equal(0, result.SucceededCount);
        var step = Assert.Single(Assert.Single(result.Objects).Changes);
        Assert.False(step.Succeeded);
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, step.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(["0A0B0C0D", "04A1B2C3"], Cards());
    }

    [Fact]
    public async Task AWholeSetSwap_FailsAsAConflict_WhenAValueItReadWasChanged()
    {
        Session.SetValues(Jan, Attr.SerialNumber, "0A0B0C0D");
        var plan = await PlanAsync("04A1B2C3");
        Session.SetValues(Jan, Attr.SerialNumber, "0E0F1011");

        var result = await ExecuteAsync(plan);

        Assert.Equal(1, result.FailedCount);
        Assert.Equal(["0E0F1011"], Cards());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0A0B0C0D")]
    public async Task AWholeSetSwap_KeepsADifferentValueAddedMeanwhile_NextToTheCard(string? oldCard)
    {
        // The strict delete names only the values the plan read: another value is not a conflict and stays (the guide says so).
        string[] before = oldCard is null ? [] : [oldCard];
        Session.SetValues(Jan, Attr.SerialNumber, before);
        var plan = await PlanAsync("04A1B2C3");
        Session.SetValues(Jan, Attr.SerialNumber, [.. before, "0BB2C3D4"]);

        var result = await ExecuteAsync(plan);

        Assert.Equal(1, result.SucceededCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Equal(["04A1B2C3", "0BB2C3D4"], Cards().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task UndoOfAFirstCard_IsAClearOfExactlyTheCard_AndKeepsAValueAnotherOperatorAdded()
    {
        var result = await ExecuteAsync(await PlanAsync("04A1B2C3"));
        Assert.Equal(1, result.SucceededCount);
        Assert.Equal(["04A1B2C3"], Cards());
        Session.SetValues(Jan, Attr.SerialNumber, "04A1B2C3", "0BB2C3D4");

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undo = await ExecuteAsync(rollback);

        Assert.Equal("Rollback: Assign cards (serialNumber)", rollback.Title);
        var change = Assert.Single(Assert.Single(Assert.Single(rollback.Objects).Changes).Attributes);
        Assert.Equal(AttributeChangeKind.Clear, change.Kind);
        Assert.Equal(["04A1B2C3"], change.OldValues);
        Assert.Equal(1, undo.SucceededCount);
        Assert.Equal(["0BB2C3D4"], Cards());
    }

    [Fact]
    public async Task UndoOfAReplacedCard_RestoresTheOldCard_AndKeepsAValueAnotherOperatorAdded()
    {
        Session.SetValues(Jan, Attr.SerialNumber, "0A0B0C0D");
        var result = await ExecuteAsync(await PlanAsync("04A1B2C3"));
        Session.SetValues(Jan, Attr.SerialNumber, "04A1B2C3", "0BB2C3D4");

        var undo = await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(result));

        Assert.Equal(1, undo.SucceededCount);
        Assert.Equal(["0A0B0C0D", "0BB2C3D4"], Cards().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Undo_FailsRatherThanRemoveAValueSomeoneElseWroteSince()
    {
        var result = await ExecuteAsync(await PlanAsync("04A1B2C3"));
        Session.SetValues(Jan, Attr.SerialNumber, "0BB2C3D4");

        var undo = await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(result));

        Assert.Equal(1, undo.FailedCount);
        Assert.Equal(["0BB2C3D4"], Cards());
    }
}
