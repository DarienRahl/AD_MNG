using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Reports;
using AdMng.Testing;

namespace AdMng.Core.Tests.Reports;

public sealed class ContainerCountReaderTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly FakeDirectorySession _session;

    public ContainerCountReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _session = _builder.Build();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<IReadOnlyList<ContainerCount>> ReadAsync(string baseDn, IProgress<int>? progress = null, int pageSize = 500) =>
        ContainerCountReader.ReadAsync(_session, baseDn, pageSize, progress, Token);

    private static ContainerCount Row(IReadOnlyList<ContainerCount> rows, string dn) =>
        Assert.Single(rows, r => DistinguishedName.AreEqual(r.DistinguishedName, dn));

    [Fact]
    public async Task Objects_directly_and_with_sub_containers_in_tree_order()
    {
        var rows = await ReadAsync(_company.CompanyOu);

        Assert.Equal(
            [_company.CompanyOu, _company.GroupsOu, _company.ComputersOu, _company.EmployeesOu, _company.ItOu, _company.AccountingOu, _company.SalesOu],
            rows.Select(r => r.DistinguishedName));
        Assert.Equal([0, 1, 1, 1, 2, 2, 2], rows.Select(r => r.Depth));
        Assert.All(rows, r => Assert.True(r.IsOrganizationalUnit));

        Assert.Equal(new ObjectTally(0, 0, 0, 0), Row(rows, _company.CompanyOu).Direct);
        Assert.Equal(new ObjectTally(8, 3, 4, 0), Row(rows, _company.CompanyOu).WithSubcontainers);
        Assert.Equal(new ObjectTally(0, 0, 0, 0), Row(rows, _company.EmployeesOu).Direct);
        Assert.Equal(new ObjectTally(8, 0, 0, 0), Row(rows, _company.EmployeesOu).WithSubcontainers);
        Assert.Equal(new ObjectTally(2, 0, 0, 0), Row(rows, _company.ItOu).Direct);

        // Zbigniew is disabled and still counted.
        Assert.Equal(new ObjectTally(3, 0, 0, 0), Row(rows, _company.AccountingOu).WithSubcontainers);
        Assert.Equal(new ObjectTally(0, 0, 4, 0), Row(rows, _company.GroupsOu).Direct);
        Assert.Equal(new ObjectTally(0, 3, 0, 0), Row(rows, _company.ComputersOu).Direct);
        Assert.Equal(15, Row(rows, _company.CompanyOu).WithSubcontainers.Total);
    }

    [Fact]
    public async Task An_empty_unit_has_a_row_and_an_empty_container_has_none()
    {
        var empty = _builder.AddOu("Pusta", _company.CompanyOu);
        _builder.AddContainer("Pusty kontener", _company.CompanyOu);

        var rows = await ReadAsync(_company.CompanyOu);

        Assert.Equal(default, Row(rows, empty).WithSubcontainers);
        Assert.DoesNotContain(rows, r => r.DistinguishedName.Contains("kontener", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Containers_that_are_no_units_appear_when_they_or_something_below_hold_objects()
    {
        var outer = _builder.AddContainer("Usługi", _builder.UsersDn);
        var inner = _builder.AddContainer("Zasoby", outer);
        _builder.AddUser("Jacek", "Zając", inner);

        var rows = await ReadAsync(_builder.DomainDn);

        var domain = Row(rows, _builder.DomainDn);
        Assert.Equal((0, false), (domain.Depth, domain.IsOrganizationalUnit));
        Assert.Equal(_builder.DomainDn, rows[0].DistinguishedName);

        // CN=Users: Administrator, Guest, krbtgt and the three default groups; with Jacek below.
        var users = Row(rows, _builder.UsersDn);
        Assert.Equal((1, false), (users.Depth, users.IsOrganizationalUnit));
        Assert.Equal(new ObjectTally(3, 0, 3, 0), users.Direct);
        Assert.Equal(new ObjectTally(4, 0, 3, 0), users.WithSubcontainers);
        Assert.Equal(default, Row(rows, outer).Direct);
        Assert.Equal(new ObjectTally(1, 0, 0, 0), Row(rows, outer).WithSubcontainers);
        Assert.Equal(new ObjectTally(1, 0, 0, 0), Row(rows, inner).Direct);
        Assert.Equal(3, Row(rows, inner).Depth);
        Assert.Equal(new ObjectTally(0, 1, 0, 0), Row(rows, _builder.DomainControllersDn).Direct);

        // CN=Computers and CN=Builtin hold nothing counted: no row.
        Assert.DoesNotContain(rows, r => DistinguishedName.AreEqual(r.DistinguishedName, _builder.ComputersDn));
        Assert.DoesNotContain(rows, r => DistinguishedName.AreEqual(r.DistinguishedName, _builder.BuiltinDn));

        // All users and groups of the domain, once.
        Assert.Equal(new ObjectTally(12, 4, 7, 0), domain.WithSubcontainers);
    }

    [Fact]
    public async Task Contacts_are_counted_and_names_with_commas_stay_one_container()
    {
        var ou = _builder.AddOu("Dział (A*B), Łódź", _company.CompanyOu);
        _builder.AddContact("Ewa", "Zielińska", ou);
        _builder.AddUser("Żaneta", "Ćwik", ou);

        var rows = await ReadAsync(ou);

        var row = Assert.Single(rows);
        Assert.True(DistinguishedName.AreEqual(ou, row.DistinguishedName));
        Assert.Equal(new ObjectTally(1, 0, 0, 1), row.Direct);
        Assert.Equal(row.Direct, row.WithSubcontainers);
        Assert.Contains("Dział (A*B)\\, Łódź", Row(await ReadAsync(_company.CompanyOu), ou).DistinguishedName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_base_that_is_a_container_is_a_row_of_its_own()
    {
        var rows = await ReadAsync(_builder.UsersDn);

        var row = Assert.Single(rows);
        Assert.Equal((0, false), (row.Depth, row.IsOrganizationalUnit));
        Assert.Equal(6, row.Direct.Total);
    }

    [Fact]
    public async Task Two_searches_that_ask_for_no_more_than_needed()
    {
        var progress = new List<int>();

        await ReadAsync(_company.CompanyOu, new SyncProgress(progress.Add), pageSize: 10);

        var searches = _session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!).ToList();
        Assert.Equal(2, searches.Count);
        Assert.Equal("(objectCategory=organizationalUnit)", searches[0].Filter);
        Assert.Empty(searches[0].Attributes);
        Assert.Equal([Attr.ObjectClass], searches[1].Attributes);
        Assert.All(searches, s => Assert.Equal((_company.CompanyOu, SearchScope.Subtree, 10), (s.BaseDn, s.Scope, s.PageSize)));
        Assert.Equal([10, 15], progress);
    }

    [Theory]
    [InlineData("DC=inna,DC=test")]
    [InlineData("OU=Firma,DC=child,DC=contoso,DC=test")]
    [InlineData("CN=Configuration,DC=contoso,DC=test")]
    [InlineData("")]
    public async Task A_base_outside_the_domain_is_refused_before_any_search(string baseDn)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => ReadAsync(baseDn));
        Assert.Empty(_session.Operations);
    }

    [Fact]
    public async Task Stopping_gives_no_rows()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        _session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search && operation.Search!.Attributes.Count > 0)
            {
                stop.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ContainerCountReader.ReadAsync(_session, _company.CompanyOu, 500, null, stop.Token));
    }

    [Fact]
    public async Task ToString_names_nothing()
    {
        var row = Row(await ReadAsync(_company.ItOu), _company.ItOu);

        Assert.Equal("ContainerCount(depth 0, 2 direct, 2 with subcontainers)", row.ToString());
    }

    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
