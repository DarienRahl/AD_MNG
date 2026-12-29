using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Model;
using AdMng.Core.Tests.MailAddresses;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Copying;

public sealed class MembershipCopyTests
{
    private readonly MailTestBed _bed = new();
    private readonly string _source;
    private readonly string _project;
    private readonly string _protected;
    private readonly string _backup;
    private readonly string _primary;

    public MembershipCopyTests()
    {
        var company = _bed.Company;
        _project = Builder.AddGroup("GG_Projekt_Żółw", company.GroupsOu);
        _protected = Builder.AddGroup("GG_Admini", company.GroupsOu, attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        _backup = Builder.AddGroup("Backup Operators", Builder.BuiltinDn, GroupScope.BuiltinLocal,
            attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = "S-1-5-32-551" });
        _primary = Builder.AddGroup("GG_Pracownicy", company.GroupsOu);
        _source = Builder.AddUser("Anna", "Nowak", company.ItOu);
        foreach (var group in new[] { company.GroupIt, _project, _protected, _backup, Builder.DomainUsersDn })
        {
            Builder.AddMembers(group, _source);
        }

        Session.SetValues(_source, Attr.PrimaryGroupId, RidOf(_primary).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectoryBuilder Builder => _bed.Builder;

    private FakeDirectorySession Session => _bed.Session;

    private string Jan => _bed.Company.JanKowalski;

    private string Lukasz => _bed.Company.LukaszWisniewski;

    private uint RidOf(string group) => AdConvert.GetRid(Session.GetValues(group, Attr.ObjectSid)[0])!.Value;

    private static MembershipCopyReader Reader => new();

    private MembershipCopyPlanner Planner => new(_bed.Planner);

    private Task<MembershipSource> ReadSourceAsync() => Reader.ReadSourceAsync(Session, _source, Ct);

    private Task<IReadOnlyList<MembershipTarget>> ReadTargetsAsync(params string[] dns) => Reader.ReadTargetsAsync(Session, dns, Ct);

    private async Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, IReadOnlyList<string>? groups = null)
    {
        var source = await ReadSourceAsync();
        return await Planner.PlanAsync(Session, source, await ReadTargetsAsync([.. targets]),
            groups ?? [.. source.Groups.Where(g => g.SelectedByDefault).Select(g => g.DistinguishedName)], null, "Członkostwa", null, Ct);
    }

    private bool IsMember(string group, string account) => Session.GetValues(group, Attr.Member).Contains(account);

    private static IEnumerable<ValidationIssue> Issues(ObjectPlan plan) => plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues));

    // ------------------------------------------------------------------ the source

    [Fact]
    public async Task TheSource_GroupsWithPrivilegedOnes_PrimaryAndDomainUsersAreNotCopied()
    {
        var source = await ReadSourceAsync();

        Assert.True(source.CanCopy);
        Assert.Empty(source.Issues);
        Assert.Equal(["Backup Operators", "GG_Admini", "GG_IT", "GG_Projekt_Żółw"], source.Groups.Select(g => g.Name));
        Assert.Equal([true, true, false, false], source.Groups.Select(g => g.IsPrivileged));
        Assert.Equal([false, false, true, true], source.Groups.Select(g => g.SelectedByDefault));
        Assert.Equal(["GG_Pracownicy", "Domain Users"], source.NotCopied.Select(g => g.Name));
        Assert.True(source.NotCopied[0].IsPrimary);
    }

    [Fact]
    public async Task TheSource_ReadsManyGroupsInRanges()
    {
        for (var i = 1; i <= 4; i++)
        {
            Builder.AddMembers(Builder.AddGroup($"GG_Dodatkowa_{i}", _bed.Company.GroupsOu), _source);
        }

        Session.MaxValueRange = 5;

        Assert.Equal(8, (await ReadSourceAsync()).Groups.Count);
    }

    [Fact]
    public async Task TheSource_GroupsOfOtherDomainsAreCounted()
    {
        // A group of another naming context: the domain's search by DN does not find it.
        Session.Seed("DC=other,DC=test", new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "domain", "domainDNS" } });
        Session.Seed("CN=Obcy,DC=other,DC=test", new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "group" }, [Attr.Member] = _source });

        var source = await ReadSourceAsync();

        var issue = Assert.Single(source.Issues);
        Assert.Equal((UserCopyIssueCodes.GroupNotRead, IssueSeverity.Warning, "1"), (issue.Code, issue.Severity, issue.Arguments[0]));
        Assert.True(source.CanCopy);
        Assert.Equal(4, source.Groups.Count);
    }

    [Fact]
    public async Task TheSource_CanBeAComputer_ButNoGroupOrContact()
    {
        var computer = await Reader.ReadSourceAsync(Session, _bed.Company.Computer1, Ct);
        var group = await Reader.ReadSourceAsync(Session, _project, Ct);
        var missing = await Reader.ReadSourceAsync(Session, $"CN=Nikt,{_bed.Company.ItOu}", Ct);

        Assert.True(computer.CanCopy);
        Assert.Equal(ObjectKind.Computer, computer.Kind);
        Assert.Equal(["Domain Computers"], computer.NotCopied.Select(g => g.Name));
        Assert.Equal(IssueCodes.NotApplicable, Assert.Single(group.Issues).Code);
        Assert.Equal(IssueCodes.NotFound, Assert.Single(missing.Issues).Code);
        Assert.False(group.CanCopy);
    }

    // ------------------------------------------------------------------ the targets

    [Fact]
    public async Task TheTargets_InTheirOrder_WithTheirMemberships()
    {
        var missing = $"CN=Nikt,{_bed.Company.ItOu}";

        var targets = await ReadTargetsAsync(Lukasz, _bed.Company.Computer1, _project, missing, Jan, Lukasz);

        Assert.Equal([Lukasz, _bed.Company.Computer1, _project, missing, Jan], targets.Select(t => t.DistinguishedName));
        Assert.Equal([true, true, false, false, true], targets.Select(t => t.CanReceive));
        Assert.Equal(IssueCodes.NotApplicable, Assert.Single(targets[2].Issues).Code);
        Assert.Equal(IssueCodes.NotFound, Assert.Single(targets[3].Issues).Code);

        var source = await ReadSourceAsync();
        var it = source.Groups.Single(g => g.Name == "GG_IT");
        Assert.True(targets[0].IsMemberOf(it));
        Assert.True(targets[4].IsMemberOf(it));
        Assert.False(targets[1].IsMemberOf(it));
    }

    [Fact]
    public async Task TheTargets_APrimaryGroupCounts_AndRangedMembershipsAreComplete()
    {
        Session.SetValues(Jan, Attr.PrimaryGroupId, RidOf(_primary).ToString(System.Globalization.CultureInfo.InvariantCulture));
        for (var i = 1; i <= 5; i++)
        {
            Builder.AddMembers(Builder.AddGroup($"GG_Dodatkowa_{i}", _bed.Company.GroupsOu), Jan);
        }

        Session.MaxValueRange = 5;

        var target = Assert.Single(await ReadTargetsAsync(Jan));

        var primary = (await ReadSourceAsync()).NotCopied[0];
        Assert.True(target.IsMemberOf(primary));
        Assert.True(target.MemberOf.Count > 5);
    }

    // ------------------------------------------------------------------ the plan

    [Fact]
    public async Task OnlyMembershipsAreAdded_AnExistingOneStays_AndUndoRemovesOnlyTheAdded()
    {
        var plan = await PlanAsync([Jan, _bed.Company.Computer1]);

        Assert.Equal(0, plan.ErrorCount);
        Assert.All(plan.Objects.SelectMany(o => o.Changes), c => Assert.Equal(ChangeAction.AddMember, c.Action));

        // Jan is in GG_IT already: only the project group is new for him.
        Assert.Equal([_project], plan.Objects[0].Changes.Select(c => c.TargetDn));
        Assert.Equal(2, plan.Objects[1].Changes.Count);
        var result = await _bed.ExecuteAsync(plan);
        Assert.Equal(0, result.FailedCount);
        Assert.True(IsMember(_project, Jan));
        Assert.True(IsMember(_bed.Company.GroupIt, _bed.Company.Computer1));

        await _bed.UndoAsync(result);

        Assert.False(IsMember(_project, Jan));
        Assert.True(IsMember(_bed.Company.GroupIt, Jan));
        Assert.False(IsMember(_bed.Company.GroupIt, _bed.Company.Computer1));
        Assert.True(IsMember(_project, _source));
    }

    [Fact]
    public async Task APrivilegedGroup_IsAWarningOnTheAccountsThatJoinIt()
    {
        Builder.AddMembers(_protected, Lukasz);
        var source = await ReadSourceAsync();

        var plan = await PlanAsync([Jan, Lukasz], [.. source.Groups.Select(g => g.DistinguishedName)]);

        var jan = plan.Objects[0];
        var warnings = Issues(jan).Where(i => i.Code == UserCopyIssueCodes.PrivilegedGroupIncluded).ToList();
        Assert.Equal(["Backup Operators", "GG_Admini"], warnings.Select(w => w.Arguments[0]).Order(StringComparer.Ordinal));
        Assert.All(warnings, w => Assert.Equal((IssueSeverity.Warning, Attr.MemberOf), (w.Severity, w.Attribute)));
        Assert.Equal(["Backup Operators"],
            Issues(plan.Objects[1]).Where(i => i.Code == UserCopyIssueCodes.PrivilegedGroupIncluded).Select(w => w.Arguments[0]));
    }

    [Fact]
    public async Task TheSourceIsNeverATarget_ThePrimaryGroupAndDomainUsersAreNeverAdded()
    {
        var source = await ReadSourceAsync();
        var everything = source.Groups.Concat(source.NotCopied).Select(g => g.DistinguishedName).ToList();

        var plan = await PlanAsync([_source, Jan], everything);

        var jan = Assert.Single(plan.Objects);
        Assert.Equal(Jan, jan.DistinguishedName);
        Assert.DoesNotContain(jan.Changes, c => c.TargetDn == _primary || c.TargetDn == Builder.DomainUsersDn);
        Assert.Equal(3, jan.Changes.Count);
    }

    [Fact]
    public async Task WithoutAnAccountOrAGroup_NothingIsPlanned()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => PlanAsync([_source]));
        await Assert.ThrowsAsync<ArgumentException>(() => PlanAsync([_project]));
        await Assert.ThrowsAsync<ArgumentException>(() => PlanAsync([Jan], []));
    }

    [Fact]
    public async Task ToStrings_ShowNoValues()
    {
        var source = await ReadSourceAsync();
        var target = Assert.Single(await ReadTargetsAsync(Jan));

        var texts = new[] { source.ToString(), target.ToString() }
            .Concat(source.Groups.Concat(source.NotCopied).Select(g => g.ToString()));

        Assert.All(texts, t => Assert.DoesNotMatch("(?i)anna|nowak|kowalski|GG_|contoso|CN=|S-1-5", t));
    }
}
