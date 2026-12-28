using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.RareTabs;

/// <summary>The fake domain with the rare tab schema, and plan, execute and roll back through the real Core engines.</summary>
public abstract class RareTabTestBase
{
    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();

    protected RareTabTestBase()
    {
        Builder = FakeDirectoryBuilder.WithRareTabs(_time);
        Sample = Builder.AddRareTabsSample();
    }

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected FakeDirectoryBuilder Builder { get; }

    protected RareTabsSample Sample { get; }

    protected FakeDirectorySession Session => Builder.Session;

    protected TimeProvider Time => _time;

    protected Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, PlanningOptions? options, params BatchOperation[] operations) =>
        new ChangePlanner(new TemplateEngine(), new PasswordGenerator(), _time)
            .PlanAsync(Session, new BatchRequest(targets, operations) { Title = "Test" }, options, null, Ct);

    protected Task<ChangePlan> PlanAsync(string target, params BatchOperation[] operations) => PlanAsync([target], null, operations);

    protected async Task<BatchResult> ExecuteAsync(ChangePlan plan)
    {
        var result = await new BatchExecutor(new InMemoryAuditLog(), _time).ExecuteAsync(Session, plan, Fast, null, Ct);
        Assert.Equal(0, result.FailedCount);
        return result;
    }

    /// <summary>Plans, executes and returns the result.</summary>
    protected async Task<BatchResult> ApplyAsync(string target, params BatchOperation[] operations) =>
        await ExecuteAsync(await PlanAsync(target, operations));

    protected async Task RollbackAsync(BatchResult result) => await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(result));

    protected async Task<DirectoryObject> ReadAsync(string dn, IReadOnlyList<string> attributes) =>
        (await Session.GetAsync(dn, attributes, Ct))!;

    protected static IEnumerable<ValidationIssue> AllIssues(ChangePlan plan) =>
        plan.Objects.SelectMany(o => o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)));

    protected IReadOnlyList<string> Values(string dn, string attribute) => Session.GetValues(dn, attribute);
}
