using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Reports;
using AdMng.Testing;

namespace AdMng.Core.Tests.Reports;

public sealed class MembershipReportReaderTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly FakeDirectorySession _session;

    public MembershipReportReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _session = _builder.Build();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<MembershipReport> ReadAsync(params string[] accounts) =>
        MembershipReportReader.ReadAsync(_session, accounts, 500, null, Token);

    private static string[] Lines(ReportAccount account) =>
        [.. account.Memberships.Select(m => $"{m.Group.Name} {m.How}: {string.Join(" > ", m.Path.Select(s => s.Name))}")];

    private long RidOf(string dn) => AdConvert.GetRid(_session.GetValues(dn, Attr.ObjectSid).Single())!.Value;

    [Fact]
    public async Task Direct_primary_and_nested_through_a_distribution_group_with_paths()
    {
        var report = await ReadAsync(_company.JanKowalski, _company.MalgorzataWojcik);

        var jan = report.Accounts[0];
        Assert.Equal(("Jan Kowalski", "jan.kowalski", false), (jan.Name, jan.SamAccountName, jan.IsDisabled));
        Assert.Equal(
            [
                "DL_Wszyscy Nested: Jan Kowalski > GG_IT > DL_Wszyscy",
                "Domain Users Primary: Jan Kowalski > Domain Users",
                "GG_IT Direct: Jan Kowalski > GG_IT",
            ],
            Lines(jan));
        Assert.Equal(PrivilegePathStepKind.PrimaryGroup, jan.Memberships[1].Path[1].Kind);
        Assert.Equal(_company.GroupIt, jan.Memberships[2].Path[1].Dn);

        // Each group once, by name; the matrix asks an account for its membership in a group.
        Assert.Equal(["DL_Wszyscy", "Domain Users", "GG_IT", "GG_Ksiegowosc"], report.Groups.Select(g => g.Name));
        var all = report.Groups[0];
        Assert.False(all.IsSecurity);
        Assert.Equal(MembershipHow.Nested, jan.MembershipOf(all)!.How);
        Assert.Equal(MembershipHow.Nested, report.Accounts[1].MembershipOf(all)!.How);
        Assert.Null(jan.MembershipOf(report.Groups[3]));
        Assert.Equal((0, 0), (report.LeftOut, report.NotRead));
    }

    [Fact]
    public async Task A_primary_group_nested_in_another_group()
    {
        var domain = _builder.AddGroup("Wszyscy z domeny", _company.GroupsOu, GroupScope.DomainLocal, members: [_builder.DomainUsersDn]);

        var report = await ReadAsync(_company.PawelLewandowski);

        var paweł = Assert.Single(report.Accounts);
        var through = paweł.Memberships.Single(m => m.Group.DistinguishedName == domain);
        Assert.Equal(MembershipHow.Nested, through.How);
        Assert.Equal(["Paweł Lewandowski", "Domain Users", "Wszyscy z domeny"], through.Path.Select(s => s.Name));
        Assert.Equal(PrivilegePathStepKind.PrimaryGroup, through.Path[1].Kind);
    }

    [Fact]
    public async Task A_cycle_of_groups_ends_and_the_direct_group_stays_direct()
    {
        var first = _builder.AddGroup("Koło A", _company.GroupsOu, members: [_company.ZanetaSzymanska]);
        var second = _builder.AddGroup("Koło B", _company.GroupsOu, members: [first]);
        _builder.AddMembers(first, second);

        var report = await ReadAsync(_company.ZanetaSzymanska);

        var lines = Lines(report.Accounts[0]);
        Assert.Contains("Koło A Direct: Żaneta Szymańska > Koło A", lines);
        Assert.Contains("Koło B Nested: Żaneta Szymańska > Koło A > Koło B", lines);
    }

    [Fact]
    public async Task The_shortest_path_wins()
    {
        // Jan is in GG_IT, which is in "Poziom 2", which is in "Cel"; he is also in "Cel" himself.
        var middle = _builder.AddGroup("Poziom 2", _company.GroupsOu, members: [_company.GroupIt]);
        var target = _builder.AddGroup("Cel", _company.GroupsOu, members: [middle, _company.JanKowalski]);

        var jan = (await ReadAsync(_company.JanKowalski)).Accounts[0];

        Assert.Equal(MembershipHow.Direct, jan.Memberships.Single(m => m.Group.DistinguishedName == target).How);
        Assert.Equal(MembershipHow.Nested, jan.Memberships.Single(m => m.Group.DistinguishedName == middle).How);
    }

    [Fact]
    public async Task Groups_that_the_dc_does_not_return_are_counted_as_not_read()
    {
        // A group of another domain (not in this partition) and one the operator may not see, both listing the user.
        _session.Seed("DC=inna,DC=test", new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "domain", "domainDNS" } });
        _session.Seed("CN=Obca,DC=inna,DC=test", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "group" },
            [Attr.Member] = new[] { _company.JanKowalski },
        });
        var hidden = _builder.AddGroup("Ukryta", _company.GroupsOu, members: [_company.JanKowalski]);
        _session.HideAttributes(hidden, Attr.DistinguishedName);

        var report = await ReadAsync(_company.JanKowalski);

        Assert.Equal(2, report.NotRead);
        Assert.Equal(["DL_Wszyscy", "Domain Users", "GG_IT"], report.Groups.Select(g => g.Name));
    }

    [Fact]
    public async Task A_missing_primary_group_is_not_read()
    {
        _session.SetValues(_company.JanKowalski, Attr.PrimaryGroupId, 4242);

        var report = await ReadAsync(_company.JanKowalski);

        Assert.Equal(1, report.NotRead);
        Assert.DoesNotContain(report.Accounts[0].Memberships, m => m.How == MembershipHow.Primary);
    }

    [Fact]
    public async Task What_is_no_user_is_left_out_and_the_order_is_kept()
    {
        var contact = _builder.AddContact("Ewa", "Zielińska", _company.SalesOu);
        var person = _builder.AddUser("Jacek", "Wróbel", _company.SalesOu, new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user", "inetOrgPerson" },
        });

        var report = await ReadAsync(
            _company.ZbigniewKazmierczak,
            _company.Computer1,
            _company.GroupIt,
            contact,
            $"CN=Nikt,{_company.ItOu}",
            "CN=Obcy,DC=inna,DC=test",
            "to nie jest DN",
            person,
            _company.JanKowalski,
            _company.JanKowalski.ToUpperInvariant());

        Assert.Equal([_company.ZbigniewKazmierczak, person, _company.JanKowalski], report.Accounts.Select(a => a.DistinguishedName));
        Assert.True(report.Accounts[0].IsDisabled);

        // Computer, group, contact, a missing object, another domain and a text that is no DN.
        Assert.Equal(6, report.LeftOut);
    }

    [Fact]
    public async Task An_account_list_is_at_most_200_and_checked_before_any_search()
    {
        var names = Enumerable.Range(0, MembershipReportReader.MaxAccounts)
            .Select(i => string.Create(CultureInfo.InvariantCulture, $"CN=Osoba {i},{_company.ItOu}"))
            .ToList();

        // Exactly the limit, with one name twice, is read.
        var report = await MembershipReportReader.ReadAsync(_session, [.. names, names[0]], 500, null, Token);
        Assert.Equal(MembershipReportReader.MaxAccounts, report.LeftOut);

        _session.ClearOperations();
        await Assert.ThrowsAsync<ArgumentException>(() => MembershipReportReader.ReadAsync(_session, [.. names, _company.JanKowalski], 500, null, Token));
        Assert.Empty(_session.Operations);
    }

    [Fact]
    public async Task Ranged_member_of_is_completed_for_accounts_and_groups()
    {
        // Jan is directly in five new groups and GG_IT; "Zespół 1" is in five groups itself.
        var direct = Enumerable.Range(1, 5)
            .Select(i => _builder.AddGroup(string.Create(CultureInfo.InvariantCulture, $"Zespół {i}"), _company.GroupsOu, members: [_company.JanKowalski]))
            .ToList();
        var above = Enumerable.Range(1, 5)
            .Select(i => _builder.AddGroup(string.Create(CultureInfo.InvariantCulture, $"Dział {i}"), _company.GroupsOu, members: [direct[0]]))
            .ToList();

        // More values than the DC returns at once (four: the objectClass values of a user still come whole).
        _session.MaxValueRange = 4;

        var report = await ReadAsync(_company.JanKowalski);

        var groups = report.Accounts[0].Memberships.ToDictionary(m => m.Group.DistinguishedName, m => m.How);
        Assert.All(direct, dn => Assert.Equal(MembershipHow.Direct, groups[dn]));
        Assert.All(above, dn => Assert.Equal(MembershipHow.Nested, groups[dn]));
        Assert.Equal(13, groups.Count); // with GG_IT, DL_Wszyscy and Domain Users
        Assert.Equal(
            [_company.JanKowalski, direct[0]],
            _session.Operations.Where(o => o.Kind == FakeOperationKind.GetAllValues).Select(o => o.DistinguishedName));
    }

    [Fact]
    public async Task Each_group_is_read_once_without_the_chain_rule_and_with_the_needed_attributes_only()
    {
        await ReadAsync(_company.JanKowalski, _company.LukaszWisniewski, _company.MalgorzataWojcik, _company.PawelLewandowski);

        var searches = _session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!).ToList();

        // The accounts, the primary group, the direct groups and the one group above them.
        Assert.Equal(4, searches.Count);
        Assert.DoesNotContain(searches, s => s.Filter.Contains(LdapFilter.MatchingRuleInChain, StringComparison.Ordinal));
        Assert.Equal(
            [Attr.ObjectClass, Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.PrimaryGroupId, Attr.MemberOf, Attr.UserAccountControl],
            searches[0].Attributes);
        Assert.All(searches.Skip(1), s => Assert.Equal(
            [Attr.ObjectClass, Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.GroupType, Attr.MemberOf], s.Attributes));
        var asked = searches.Skip(2).SelectMany(s => s.Filter.Split("(distinguishedName=").Skip(1)).ToList();
        Assert.Equal(4, asked.Count);
        Assert.Equal(asked.Count, asked.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task No_accounts_read_nothing()
    {
        var report = await ReadAsync();

        Assert.Empty(report.Accounts);
        Assert.Empty(report.Groups);
        Assert.Empty(_session.Operations);
    }

    [Fact]
    public async Task Progress_counts_what_was_read_and_stopping_gives_no_report()
    {
        var progress = new List<int>();
        await MembershipReportReader.ReadAsync(_session, [_company.JanKowalski], 500, new SyncProgress(progress.Add), Token);
        Assert.Equal(1, progress[0]);
        Assert.Equal(progress.Order(), progress);

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var searches = 0;
        _session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search && ++searches == 3)
            {
                stop.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => MembershipReportReader.ReadAsync(_session, [_company.JanKowalski], 500, null, stop.Token));
    }

    [Fact]
    public async Task ToString_counts_and_names_nothing()
    {
        var report = await ReadAsync(_company.JanKowalski);

        Assert.Equal("MembershipReport(1 accounts, 3 groups, 0 left out, 0 not read)", report.ToString());
        Assert.Equal("ReportAccount(3 groups)", report.Accounts[0].ToString());
        Assert.Equal("ReportGroup(distribution)", report.Groups[0].ToString());
        Assert.Equal("ReportMembership(Nested, 3 steps)", report.Accounts[0].Memberships[0].ToString());
        Assert.Equal(PrimaryGroupLine(), report.Accounts[0].Memberships[1].ToString());

        static string PrimaryGroupLine() => "ReportMembership(Primary, 2 steps)";
    }

    [Fact]
    public async Task A_primary_group_of_one_account_that_another_is_listed_in_is_direct_for_the_other()
    {
        var group = _builder.AddGroup("Kadry", _company.GroupsOu, members: [_company.GrazynaDabrowska]);
        _session.SetValues(_company.ZbigniewKazmierczak, Attr.PrimaryGroupId, RidOf(group));

        var report = await ReadAsync(_company.ZbigniewKazmierczak, _company.GrazynaDabrowska);

        var reported = Assert.Single(report.Groups, g => g.DistinguishedName == group);
        Assert.Equal(MembershipHow.Primary, report.Accounts[0].MembershipOf(reported)!.How);
        Assert.Equal(MembershipHow.Direct, report.Accounts[1].MembershipOf(reported)!.How);
    }

    private sealed class SyncProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
