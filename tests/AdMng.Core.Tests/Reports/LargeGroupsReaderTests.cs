using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Reports;
using AdMng.Testing;

namespace AdMng.Core.Tests.Reports;

public sealed class LargeGroupsReaderTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly FakeDirectorySession _session;

    public LargeGroupsReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _session = _builder.Build();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<Dictionary<string, GroupSize>> ReadAsync(string? baseDn = null, int pageSize = 500)
    {
        var counts = await PrimaryGroupCounts.ReadAsync(_session, pageSize, null, Token);
        return await LargeGroupsReader.ReadAsync(_session, baseDn ?? _builder.DomainDn, counts, pageSize, Token)
            .ToDictionaryAsync(g => g.DistinguishedName, cancellationToken: Token);
    }

    private uint RidOf(string dn) => AdConvert.GetRid(_session.GetValues(dn, Attr.ObjectSid).Single())!.Value;

    [Fact]
    public async Task Direct_members_are_the_member_values_and_the_primary_group_members()
    {
        var groups = await ReadAsync();

        var it = groups[_company.GroupIt];
        Assert.Equal((2, 0, 2), (it.MemberValues, it.PrimaryMembers, it.Total));
        Assert.Equal("GG_IT", it.Name);
        Assert.Equal("GG_IT", it.SamAccountName);
        Assert.True(it.IsSecurity);
        Assert.Equal(RidOf(_company.GroupIt), it.Rid);
        Assert.Equal(3, groups[_company.GroupAccounting].MemberValues);
        Assert.False(groups[_company.GroupAll].IsSecurity);
        Assert.Equal(3, groups[_company.GroupAll].Total);

        // Domain Users has no member values: the eight users of the company, Administrator, Guest and krbtgt.
        var users = groups[_builder.DomainUsersDn];
        Assert.Equal((0, 11), (users.MemberValues, users.PrimaryMembers));
        Assert.Equal(3, groups[_builder.DomainComputersDn].PrimaryMembers);
        Assert.Equal((1, 0), (groups[_builder.DomainAdminsDn].MemberValues, groups[_builder.DomainAdminsDn].PrimaryMembers));
    }

    [Fact]
    public async Task A_ranged_member_list_is_counted_to_the_end()
    {
        _session.MaxValueRange = 2;

        var groups = await ReadAsync();

        Assert.Equal(3, groups[_company.GroupAll].MemberValues);
        Assert.Equal(3, groups[_company.GroupSales].MemberValues);
        Assert.Equal(2, groups[_company.GroupIt].MemberValues);

        // Only the groups with more values than a range were read again.
        Assert.Equal(
            new[] { _company.GroupAccounting, _company.GroupSales, _company.GroupAll }.Order(StringComparer.Ordinal),
            _session.Operations.Where(o => o.Kind == FakeOperationKind.GetAllValues).Select(o => o.DistinguishedName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_builtin_group_has_no_rid_and_no_primary_members()
    {
        var administrators = _builder.AddGroup("Administratorzy", _builder.BuiltinDn, GroupScope.BuiltinLocal, members: [_builder.AdministratorDn],
            attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = "S-1-5-32-544" });
        _session.SetValues(_company.JanKowalski, Attr.PrimaryGroupId, 544);

        var group = (await ReadAsync())[administrators];

        Assert.Null(group.Rid);
        Assert.Equal((1, 0), (group.MemberValues, group.PrimaryMembers));
    }

    [Fact]
    public async Task A_container_base_narrows_the_groups_but_not_their_primary_members()
    {
        _session.SetValues(_company.JanKowalski, Attr.PrimaryGroupId, (long)RidOf(_company.GroupIt));

        var groups = await ReadAsync(_company.GroupsOu);

        Assert.Equal(4, groups.Count);
        Assert.Equal((2, 1, 3), (groups[_company.GroupIt].MemberValues, groups[_company.GroupIt].PrimaryMembers, groups[_company.GroupIt].Total));
    }

    [Fact]
    public async Task Only_the_needed_attributes_are_asked_for_in_small_pages()
    {
        await ReadAsync(pageSize: 1000);

        var searches = _session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!).ToList();
        Assert.Equal(2, searches.Count);
        Assert.Equal([Attr.PrimaryGroupId], searches[0].Attributes);
        Assert.Equal("(primaryGroupID=*)", searches[0].Filter);
        Assert.Equal(1000, searches[0].PageSize);
        Assert.Equal([Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.GroupType, Attr.Member], searches[1].Attributes);
        Assert.Equal("(objectCategory=group)", searches[1].Filter);
        Assert.Equal(LargeGroupsReader.MaxPageSize, searches[1].PageSize);
        Assert.All(searches, s => Assert.Equal(SearchScope.Subtree, s.Scope));
    }

    [Theory]
    [InlineData("DC=inna,DC=test")]
    [InlineData("OU=Firma,DC=child,DC=contoso,DC=test")]
    [InlineData("CN=Configuration,DC=contoso,DC=test")]
    [InlineData("CN=Sites,CN=Configuration,DC=contoso,DC=test")]
    [InlineData("DC=DomainDnsZones,DC=contoso,DC=test")]
    [InlineData("to nie jest DN")]
    public async Task A_base_outside_the_domain_is_refused_before_any_search(string baseDn)
    {
        var counts = await PrimaryGroupCounts.ReadAsync(_session, 500, null, Token);
        _session.ClearOperations();

        Assert.Throws<ArgumentException>(() => LargeGroupsReader.ReadAsync(_session, baseDn, counts, 500, Token));
        Assert.Empty(_session.Operations);
    }

    [Fact]
    public async Task Stopping_keeps_the_rows_read_so_far_complete()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var counts = await PrimaryGroupCounts.ReadAsync(_session, 500, null, Token);
        var rows = new List<GroupSize>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var group in LargeGroupsReader.ReadAsync(_session, _company.GroupsOu, counts, 500, stop.Token))
            {
                rows.Add(group);
                await stop.CancelAsync();
            }
        });

        Assert.Equal(2, Assert.Single(rows).MemberValues);
    }

    [Fact]
    public async Task A_group_deleted_while_its_range_is_read_is_left_out()
    {
        _session.MaxValueRange = 1;
        _session.FailNext(FakeOperationKind.GetAllValues, _company.GroupSales, DirectoryErrorKind.NoSuchObject);

        var groups = await ReadAsync();

        Assert.DoesNotContain(_company.GroupSales, groups.Keys);
        Assert.Equal(3, groups[_company.GroupAccounting].MemberValues);
    }

    [Fact]
    public async Task Another_failed_read_fails_the_report()
    {
        _session.MaxValueRange = 1;
        _session.FailNext(FakeOperationKind.GetAllValues, _company.GroupSales, DirectoryErrorKind.AccessDenied);

        var error = await Assert.ThrowsAsync<DirectoryException>(() => ReadAsync());

        Assert.Equal(DirectoryErrorKind.AccessDenied, error.Kind);
    }

    [Fact]
    public async Task Primary_group_counts_are_per_rid()
    {
        var progress = new List<int>();

        var counts = await PrimaryGroupCounts.ReadAsync(_session, 5, new SyncProgress<int>(progress.Add), Token);

        Assert.Equal(11, counts.Of(WellKnownRids.DomainUsers));
        Assert.Equal(3, counts.Of(WellKnownRids.DomainComputers));
        Assert.Equal(1, counts.Of(WellKnownRids.DomainControllers));
        Assert.Equal(0, counts.Of(WellKnownRids.DomainAdmins));
        Assert.Equal(15, counts.Accounts);
        Assert.Equal([5, 10, 15, 15], progress);
        Assert.Equal(WellKnownRids.DomainAdmins, counts.RidOf($"{_builder.DomainSid}-{WellKnownRids.DomainAdmins}"));
        Assert.Null(counts.RidOf("S-1-5-32-544"));
        Assert.Null(counts.RidOf("S-1-5-21-1-2-3-513"));
        Assert.Null(counts.RidOf(null));
        Assert.Equal("PrimaryGroupCounts(3 groups, 15 accounts)", counts.ToString());
    }

    [Fact]
    public async Task Stopping_the_primary_group_scan_gives_no_counts()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search)
            {
                stop.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => PrimaryGroupCounts.ReadAsync(_session, 500, null, stop.Token));
    }

    [Fact]
    public async Task ToString_names_nothing()
    {
        var text = (await ReadAsync())[_company.GroupIt].ToString();

        Assert.Equal("GroupSize(2 member values, 0 primary members)", text);
        Assert.DoesNotContain("GG_IT", string.Format(CultureInfo.InvariantCulture, "{0}", text), StringComparison.Ordinal);
    }

    /// <summary>Reports on the calling thread (<see cref="Progress{T}"/> would post to the thread pool).</summary>
    private sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
