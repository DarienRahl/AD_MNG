using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Reports;
using AdMng.Testing;

namespace AdMng.Core.Tests.Reports;

public sealed class NestedMemberCounterTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly FakeDirectorySession _session;

    public NestedMemberCounterTests()
    {
        _company = _builder.AddSampleCompany();
        _session = _builder.Build();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<NestedMemberCounts> CountAsync(string groupDn)
    {
        var counts = await PrimaryGroupCounts.ReadAsync(_session, 500, null, Token);
        var group = await LargeGroupsReader.ReadAsync(_session, _builder.DomainDn, counts, 500, Token)
            .SingleAsync(g => g.DistinguishedName == groupDn, Token);
        _session.ClearOperations();
        return await NestedMemberCounter.CountAsync(_session, group, counts, 500, Token);
    }

    private long RidOf(string dn) => AdConvert.GetRid(_session.GetValues(dn, Attr.ObjectSid).Single())!.Value;

    [Fact]
    public async Task Members_of_nested_groups_and_their_types()
    {
        var all = await CountAsync(_company.GroupAll);

        Assert.Equal(new NestedMemberCounts(8, 0, 3, 0, 0), all);
        Assert.Equal(11, all.Total);
    }

    [Fact]
    public async Task A_cycle_primary_members_of_a_nested_group_and_not_the_group_itself()
    {
        var inner = _builder.AddGroup("Zespół wewnętrzny", _company.GroupsOu, members: [_company.JanKowalski, _company.Computer1]);
        var contact = _builder.AddContact("Ewa", "Zielińska", _company.SalesOu);
        var outer = _builder.AddGroup("Zespół nadrzędny", _company.GroupsOu, members: [inner, contact]);

        // A cycle: the outer group is a member of the inner one.
        _builder.AddMembers(inner, outer);

        // Łukasz and the laptop have the inner group as their primary group: they are not in member.
        _session.SetValues(_company.LukaszWisniewski, Attr.PrimaryGroupId, RidOf(inner));
        _session.SetValues(_company.Laptop, Attr.PrimaryGroupId, RidOf(inner));

        var result = await CountAsync(outer);

        Assert.Equal(new NestedMemberCounts(2, 2, 1, 1, 0), result);
    }

    [Fact]
    public async Task Only_primary_groups_that_somebody_has_are_in_the_filter()
    {
        var empty = _builder.AddGroup("Pusta", _company.GroupsOu);
        var used = _builder.AddGroup("Używana", _company.GroupsOu);
        var outer = _builder.AddGroup("Zewnętrzna", _company.GroupsOu, members: [empty, used]);
        _session.SetValues(_company.JanKowalski, Attr.PrimaryGroupId, RidOf(used));

        var result = await CountAsync(outer);

        Assert.Equal(new NestedMemberCounts(1, 0, 2, 0, 0), result);
        var searches = _session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!).ToList();
        Assert.Equal(2, searches.Count);
        Assert.Equal([Attr.ObjectSid], searches[0].Attributes);
        Assert.Equal([Attr.ObjectClass], searches[1].Attributes);
        Assert.Equal(
            LdapFilter.Or(LdapFilter.InChain(Attr.MemberOf, outer), LdapFilter.Equal(Attr.PrimaryGroupId, RidOf(used))),
            searches[1].Filter);
        Assert.All(searches, s => Assert.Equal(_builder.DomainDn, s.BaseDn));
        Assert.All(searches, s => Assert.Equal(SearchScope.Subtree, s.Scope));
    }

    [Fact]
    public async Task The_primary_group_of_the_domain_users_counts_its_accounts()
    {
        var result = await CountAsync(_builder.DomainUsersDn);

        Assert.Equal(new NestedMemberCounts(11, 0, 0, 0, 0), result);
    }

    [Fact]
    public async Task A_group_without_nested_groups_or_primary_members_asks_for_its_members_only()
    {
        var result = await CountAsync(_company.GroupIt);

        Assert.Equal(new NestedMemberCounts(2, 0, 0, 0, 0), result);
        var last = _session.Operations.Last(o => o.Kind == FakeOperationKind.Search).Search!;
        Assert.Equal(LdapFilter.InChain(Attr.MemberOf, _company.GroupIt), last.Filter);
    }

    [Fact]
    public async Task Stopping_gives_no_counts()
    {
        var counts = await PrimaryGroupCounts.ReadAsync(_session, 500, null, Token);
        var group = await LargeGroupsReader.ReadAsync(_session, _company.GroupsOu, counts, 500, Token)
            .FirstAsync(g => g.DistinguishedName == _company.GroupAll, Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search && operation.Search!.Attributes.Contains(Attr.ObjectClass))
            {
                stop.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NestedMemberCounter.CountAsync(_session, group, counts, 500, stop.Token));
    }
}
