using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Pending;

public sealed class PendingPlanComposerTests
{
    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;
    private readonly PendingPlanComposer _composer;

    public PendingPlanComposerTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _company = _builder.AddSampleCompany();
        _composer = new PendingPlanComposer(new TemplateEngine(), new PasswordGenerator(), _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private Guid GuidOf(string dn) => Session.Snapshot(dn)!.ObjectGuid!.Value;

    /// <summary>A change of the object at <paramref name="dn"/> as a command reads it.</summary>
    private PendingChange Change(string dn, params BatchOperation[] operations)
    {
        var obj = Session.Snapshot(dn)!;
        return new PendingChange(new PendingTarget(obj.ObjectGuid!.Value, obj.DistinguishedName, obj.Name, obj.Kind), operations);
    }

    private Task<ChangePlan> ComposeAsync(params PendingChange[] changes) => _composer.ComposeAsync(Session, changes, null, null, Ct);

    private async Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        await new BatchExecutor(new InMemoryAuditLog(), _time).ExecuteAsync(Session, plan, Fast, null, Ct);

    private static IEnumerable<string> Codes(ObjectPlan plan) =>
        plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues)).Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code);

    [Fact]
    public async Task Each_object_gets_its_own_operations_in_order_one_at_a_time_and_nothing_is_written()
    {
        var plan = await ComposeAsync(
            Change(_company.JanKowalski,
                new RemoveValuesOperation(Attr.Mail, ["jan.kowalski@contoso.test"]),
                new SetValuesOperation(Attr.Title, ["Kierownik"]),
                new ClearAttributeOperation(Attr.Department)),
            Change(_company.ZbigniewKazmierczak, new SetAccountEnabledOperation(true)),
            Change(_company.ZanetaSzymanska, new UnlockAccountOperation()),
            Change(_company.PawelLewandowski, new AddToGroupsOperation([_company.GroupIt]), new RemoveFromGroupsOperation([_company.GroupSales])),
            Change(_company.MalgorzataWojcik, new MoveOperation(_company.SalesOu)),
            Change(_company.GrazynaDabrowska, new RenameOperation("Grażyna Nowak")),
            Change(_company.Computer1, new DeleteOperation()));

        Assert.Equal(7, plan.Objects.Count);
        Assert.True(plan.OneAtATime);
        Assert.False(plan.Sequential);
        Assert.Equal(Session.Info.Server, plan.Server);
        Assert.Equal(_time.GetUtcNow(), plan.CreatedAt);
        Assert.Equal(7, plan.ExecutableCount);
        Assert.All(plan.Objects, o => Assert.NotNull(o.ObjectGuid));
        Assert.Equal(
            [GuidOf(_company.JanKowalski), GuidOf(_company.ZbigniewKazmierczak), GuidOf(_company.ZanetaSzymanska)],
            plan.Objects.Take(3).Select(o => o.ObjectGuid!.Value));
        Assert.Equal([ChangeAction.Modify, ChangeAction.Modify], plan.Objects[0].Changes.Select(c => c.Action));
        Assert.Equal([ChangeAction.AddMember, ChangeAction.RemoveMember], plan.Objects[3].Changes.Select(c => c.Action));
        Assert.Equal(ChangeAction.Move, Assert.Single(plan.Objects[4].Changes).Action);
        Assert.Equal(ChangeAction.Rename, Assert.Single(plan.Objects[5].Changes).Action);
        Assert.Equal(ChangeAction.Delete, Assert.Single(plan.Objects[6].Changes).Action);
        Assert.Empty(Session.Writes);
    }

    [Fact]
    public async Task The_plan_runs_and_its_rollback_restores_what_can_be_restored()
    {
        var plan = await ComposeAsync(
            Change(_company.JanKowalski, new SetValuesOperation(Attr.Title, ["Kierownik"])),
            Change(_company.ZbigniewKazmierczak, new SetAccountEnabledOperation(true)),
            Change(_company.PawelLewandowski, new AddToGroupsOperation([_company.GroupIt])),
            Change(_company.MalgorzataWojcik, new MoveOperation(_company.SalesOu)));

        var result = await ExecuteAsync(plan);

        Assert.Equal(4, result.SucceededCount);
        Assert.Equal(["Kierownik"], Session.GetValues(_company.JanKowalski, Attr.Title));
        Assert.Contains(_company.GroupIt, Session.GetValues(_company.PawelLewandowski, Attr.MemberOf), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(
            plan.Objects.Select(o => o.ObjectGuid),
            result.Objects.Select(o => o.Plan.ObjectGuid));

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undone = await ExecuteAsync(rollback);

        Assert.Equal(4, undone.SucceededCount);
        Assert.Equal(["Administrator systemów"], Session.GetValues(_company.JanKowalski, Attr.Title));
        Assert.DoesNotContain(_company.GroupIt, Session.GetValues(_company.PawelLewandowski, Attr.MemberOf), StringComparer.OrdinalIgnoreCase);
        Assert.NotNull(Session.Snapshot(_company.MalgorzataWojcik));
    }

    [Fact]
    public async Task Braces_in_an_added_value_and_in_a_new_name_stay_braces()
    {
        const string Value = "a {givenName} b {{c}} }";
        var plan = await ComposeAsync(Change(
            _company.JanKowalski,
            new AddValuesOperation(Attr.Description, [TemplateLiteral.Escape(Value)]),
            new RenameOperation(TemplateLiteral.Escape("Jan {x}"))));

        var changes = Assert.Single(plan.Objects).Changes;
        var description = Assert.Single(Assert.Single(changes, c => c.Action == ChangeAction.Modify).Attributes);
        Assert.Equal([Value], description.NewValues);
        Assert.Equal(@"CN=Jan {x}", Assert.Single(changes, c => c.Action == ChangeAction.Rename).TargetDn);
    }

    [Fact]
    public async Task A_moved_object_is_found_by_its_objectGUID()
    {
        var change = Change(_company.JanKowalski, new SetValuesOperation(Attr.Title, ["Kierownik"]));
        var moved = await Session.MoveAsync(_company.JanKowalski, _company.SalesOu, "CN=Jan Kowalski", Ct);

        var plan = await ComposeAsync(change);

        var obj = Assert.Single(plan.Objects);
        Assert.False(obj.HasErrors);
        Assert.Equal(moved, obj.DistinguishedName);
        Assert.Equal(change.Target.ObjectGuid, obj.ObjectGuid);
    }

    [Fact]
    public async Task Another_object_at_the_old_DN_is_not_changed()
    {
        var change = Change(_company.JanKowalski, new SetValuesOperation(Attr.Title, ["Kierownik"]));
        var moved = await Session.MoveAsync(_company.JanKowalski, _company.SalesOu, "CN=Jan Kowalski", Ct);
        var replacement = _builder.AddUser("Jan", "Kowalski", _company.ItOu, new Dictionary<string, object?>
        {
            [Attr.SamAccountName] = "jan.nowy",
            [Attr.UserPrincipalName] = "jan.nowy@contoso.test",
        });
        Assert.Equal(_company.JanKowalski, replacement);

        var plan = await ComposeAsync(change);

        Assert.Equal(moved, Assert.Single(plan.Objects).DistinguishedName);
    }

    [Fact]
    public async Task A_deleted_object_is_a_not_found_error_with_its_name()
    {
        var change = Change(_company.JanKowalski, new SetValuesOperation(Attr.Title, ["Kierownik"]));
        await Session.DeleteAsync(_company.JanKowalski, subtree: false, Ct);

        var plan = await ComposeAsync(change);

        var obj = Assert.Single(plan.Objects);
        Assert.Equal([IssueCodes.NotFound], Codes(obj));
        Assert.Equal("Jan Kowalski", obj.DisplayName);
        Assert.Equal(ObjectKind.User, obj.Kind);
        Assert.Equal(change.Target.ObjectGuid, obj.ObjectGuid);
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task A_missing_group_or_target_container_is_the_planners_error()
    {
        var plan = await ComposeAsync(
            Change(_company.JanKowalski, new AddToGroupsOperation([$"CN=GG_Brak,{_company.GroupsOu}"])),
            Change(_company.LukaszWisniewski, new MoveOperation($"OU=Brak,{_company.CompanyOu}")));

        Assert.All(plan.Objects, o => Assert.Equal([IssueCodes.NotFound], Codes(o)));
    }

    [Fact]
    public async Task The_planner_checks_across_objects_apply()
    {
        var plan = await ComposeAsync(
            Change(_company.JanKowalski, new SetValuesOperation(Attr.Mail, ["ten.sam@contoso.test"])),
            Change(_company.LukaszWisniewski, new SetValuesOperation(Attr.Mail, ["ten.sam@contoso.test"])),
            Change(_company.MalgorzataWojcik, new RenameOperation("Ta sama"), new MoveOperation(_company.ItOu)),
            Change(_company.GrazynaDabrowska, new RenameOperation("Ta sama"), new MoveOperation(_company.ItOu)));

        Assert.All(plan.Objects, o => Assert.Contains(IssueCodes.DuplicateInBatch, Codes(o)));
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task An_object_that_needs_one_the_plan_takes_away_gets_an_error_and_the_other_runs()
    {
        var plan = await ComposeAsync(
            Change(_company.JanKowalski, new SetValuesOperation(Attr.Title, ["Kierownik"])),
            Change(_company.ItOu, new RenameOperation("Informatyka")),
            Change(_company.PawelLewandowski, new AddToGroupsOperation([_company.GroupIt])),
            Change(_company.GroupIt, new DeleteOperation()));

        Assert.Equal([IssueCodes.PendingPlanConflict], Codes(plan.Objects[0]));
        Assert.Empty(Codes(plan.Objects[1]));
        Assert.Equal([IssueCodes.PendingPlanConflict], Codes(plan.Objects[2]));
        Assert.Empty(Codes(plan.Objects[3]));
        Assert.Equal(2, plan.ExecutableCount);
    }

    [Fact]
    public async Task A_conflict_is_found_where_the_object_is_now()
    {
        var jan = Change(_company.JanKowalski, new SetValuesOperation(Attr.Title, ["Kierownik"]));
        var sales = Change(_company.SalesOu, new RenameOperation("Handel"));
        await Session.MoveAsync(_company.JanKowalski, _company.SalesOu, "CN=Jan Kowalski", Ct);

        var plan = await ComposeAsync(jan, sales);

        Assert.Equal([IssueCodes.PendingPlanConflict], Codes(plan.Objects[0]));
    }

    [Fact]
    public async Task Nothing_to_change_is_a_no_op()
    {
        var plan = await ComposeAsync(Change(_company.JanKowalski, new SetAccountEnabledOperation(true), new SetValuesOperation(Attr.City, ["Warszawa"])));

        var obj = Assert.Single(plan.Objects);
        Assert.True(obj.IsNoOp);
        Assert.False(obj.HasErrors);
    }

    [Fact]
    public async Task A_protected_account_is_refused_as_in_the_batch_editor()
    {
        var plan = await ComposeAsync(Change(_builder.AdministratorDn, new SetAccountEnabledOperation(false)));

        Assert.Equal([IssueCodes.ProtectedObject], Codes(Assert.Single(plan.Objects)));
    }

    [Fact]
    public async Task The_composer_refuses_passwords_and_an_object_twice()
    {
        var change = Change(_company.JanKowalski, new ResetPasswordOperation(PasswordMode.GenerateUnique));

        await Assert.ThrowsAsync<ArgumentException>(() => ComposeAsync(change));
        var twice = Change(_company.JanKowalski, new UnlockAccountOperation());
        await Assert.ThrowsAsync<ArgumentException>(() => ComposeAsync(twice, twice));
    }

    [Fact]
    public async Task The_progress_counts_the_objects_and_a_cancel_stops()
    {
        var reported = new List<int>();
        var changes = new[] { Change(_company.JanKowalski, new UnlockAccountOperation()), Change(_company.LukaszWisniewski, new UnlockAccountOperation()) };

        await _composer.ComposeAsync(Session, changes, null, new SyncProgress(reported.Add), Ct);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Assert.Equal([1, 2], reported);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _composer.ComposeAsync(Session, changes, null, null, cancelled.Token));
    }

    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
