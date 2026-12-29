using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.GroupSync;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;
using static AdMng.Core.Tests.GroupSync.GroupSyncScenario;

namespace AdMng.Core.Tests.GroupSync;

public sealed class GroupSyncPlanBuilderTests
{
    private readonly GroupSyncScenario _s = new();

    private SampleCompany Company => _s.Company;

    private FakeDirectorySession Session => _s.Session;

    private static ChangePlanner Planner => new(new TemplateEngine(), new PasswordGenerator(), TimeProvider.System);

    private Task<ChangePlan> BuildAsync(
        GroupSyncComparison comparison, bool removeMissing, bool acknowledged = false, IProgress<int>? progress = null) =>
        GroupSyncPlanBuilder.BuildAsync(Session, Planner, comparison, removeMissing, acknowledged, null, "Sync", progress, Token);

    private Task<GroupSyncComparison> SwapAsync() =>
        _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.JanKowalski, Company.MalgorzataWojcik, Company.GrazynaDabrowska));

    private IReadOnlyList<string> MembersOfIt => Session.GetValues(Company.GroupIt, Attr.Member);

    private static IEnumerable<ChangeAction> Actions(ChangePlan plan) => plan.Objects.SelectMany(o => o.Changes).Select(c => c.Action);

    [Fact]
    public async Task Adds_come_first_and_removing_is_a_choice()
    {
        var comparison = await SwapAsync();

        var adding = await BuildAsync(comparison, removeMissing: false);
        var both = await BuildAsync(comparison, removeMissing: true);

        Assert.Equal([ChangeAction.AddMember, ChangeAction.AddMember], Actions(adding));
        Assert.Equal([ChangeAction.AddMember, ChangeAction.AddMember, ChangeAction.RemoveMember], Actions(both));
        Assert.Equal("Sync", both.Title);
        Assert.Equal(Session.Info.Server, both.Server);
        Assert.All(both.Objects.SelectMany(o => o.Changes), c => Assert.Equal(Company.GroupIt, c.TargetDn));
    }

    [Fact]
    public async Task Execution_adds_and_deletes_single_values_of_member_and_undo_swaps_them()
    {
        var plan = await BuildAsync(await SwapAsync(), removeMissing: true);
        var executor = new BatchExecutor(new InMemoryAuditLog(), TimeProvider.System);
        Session.ClearOperations();

        var result = await executor.ExecuteAsync(Session, plan, new BatchOptions { MaxDegreeOfParallelism = 1 }, null, Token);

        Assert.Equal(3, result.SucceededCount);
        var modifications = Session.Writes.SelectMany(w => w.Modifications!).ToList();
        Assert.All(modifications, m =>
        {
            Assert.Equal(Attr.Member, m.Attribute);
            Assert.NotEqual(ModificationOperation.Replace, m.Operation);
            Assert.Single(m.Values);
        });
        Assert.Equal(
            Ordered(Company.JanKowalski, Company.MalgorzataWojcik, Company.GrazynaDabrowska), MembersOfIt.Order(StringComparer.Ordinal));

        var undo = new RollbackPlanner().CreateRollbackPlan(result);
        Assert.Equal(1, undo.Objects.Count(o => o.Changes.Single().Action == ChangeAction.AddMember));
        Assert.Equal(2, undo.Objects.Count(o => o.Changes.Single().Action == ChangeAction.RemoveMember));
        await executor.ExecuteAsync(Session, undo, null, null, Token);

        Assert.Equal(Ordered(Company.JanKowalski, Company.LukaszWisniewski), MembersOfIt.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task What_was_done_meanwhile_is_a_no_op_and_a_new_member_stays()
    {
        var comparison = await SwapAsync();
        _s.AddMember(Company.GroupIt, Company.MalgorzataWojcik, Company.PawelLewandowski);

        var plan = await BuildAsync(comparison, removeMissing: true);

        Assert.DoesNotContain(plan.Objects.SelectMany(o => o.Changes), c => c.TargetDn != Company.GroupIt);
        Assert.Equal(2, plan.ExecutableCount);
        Assert.Contains(plan.Objects, o => o.DistinguishedName == Company.MalgorzataWojcik && o.IsNoOp);
        Assert.DoesNotContain(plan.Objects, o => o.DistinguishedName == Company.PawelLewandowski);
    }

    [Fact]
    public async Task Blocked_removals_are_refused_and_adding_still_works()
    {
        var (rows, entries) = await _s.LookupAsync("malgorzata.wojcik");
        var comparison = await _s.CompareAsync(Company.GroupIt, GroupSyncDesired.FromList(rows, entries, lookupCompleted: false));

        await Assert.ThrowsAsync<InvalidOperationException>(() => BuildAsync(comparison, removeMissing: true, acknowledged: true));
        var plan = await BuildAsync(comparison, removeMissing: false);

        Assert.Equal([ChangeAction.AddMember], Actions(plan));
    }

    [Fact]
    public async Task Removals_with_gaps_need_the_acknowledgement()
    {
        var (rows, entries) = await _s.LookupAsync("jan.kowalski\nnikt");
        var comparison = await _s.CompareAsync(Company.GroupIt, GroupSyncDesired.FromList(rows, entries, lookupCompleted: true));
        Session.ClearOperations();

        await Assert.ThrowsAsync<InvalidOperationException>(() => BuildAsync(comparison, removeMissing: true));
        Assert.Empty(Session.Operations);

        Assert.Equal([ChangeAction.RemoveMember], Actions(await BuildAsync(comparison, removeMissing: true, acknowledged: true)));
    }

    [Fact]
    public async Task A_comparison_without_differences_gives_an_empty_plan()
    {
        var comparison = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.JanKowalski, Company.LukaszWisniewski));

        var plan = await BuildAsync(comparison, removeMissing: true);

        Assert.Empty(plan.Objects);
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task Progress_counts_through_both_parts()
    {
        var reported = new List<int>();
        var progress = new SynchronousProgress(reported.Add);

        await BuildAsync(await SwapAsync(), removeMissing: true, progress: progress);

        Assert.Equal([1, 2, 3], reported);
    }

    private sealed class SynchronousProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
