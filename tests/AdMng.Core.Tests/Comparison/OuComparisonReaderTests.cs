using AdMng.Core.ActiveDirectory;
using AdMng.Core.Comparison;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.Comparison;

/// <summary>Two offices of one domain, built as copies of each other with differences, compared by <see cref="OuComparisonReader"/>.</summary>
public sealed class OuComparisonReaderTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly FakeDirectorySession _session;
    private readonly string _root;
    private readonly string _krakow;
    private readonly string _gdansk;

    public OuComparisonReaderTests()
    {
        _session = _builder.Build();
        _root = _builder.AddOu("Oddziały");
        _krakow = _builder.AddOu("Kraków", _root);
        _gdansk = _builder.AddOu("Gdańsk", _root);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private OuComparisonRequest Request(string? a = null, string? b = null) =>
        new() { BaseDnA = a ?? _krakow, BaseDnB = b ?? _gdansk };

    private async Task<List<OuComparisonRow>> CompareAsync(OuComparisonRequest? request = null, IProgress<OuComparisonProgress>? progress = null)
    {
        var rows = new List<OuComparisonRow>();
        await foreach (var row in OuComparisonReader.ReadAsync(_session, request ?? Request(), progress, Token))
        {
            rows.Add(row);
        }

        return rows;
    }

    private static OuComparisonRow Single(IEnumerable<OuComparisonRow> rows, string name) => Assert.Single(rows, r => r.Name == name);

    private static AttributeComparison Difference(OuComparisonRow row, string attribute) =>
        Assert.Single(row.Differences, d => string.Equals(d.Name, attribute, StringComparison.OrdinalIgnoreCase));

    private static string[] States(IEnumerable<OuComparisonRow> rows) =>
        [.. rows.Select(r => $"{r.SubPath}|{r.Name}|{r.Kind}|{r.State}").Order(StringComparer.Ordinal)];

    /// <summary>The same user in both offices, with the same compared attributes.</summary>
    private (string A, string B) UserInBoth(string givenName, string surname, string? parentA = null, string? parentB = null) =>
        (_builder.AddUser(givenName, surname, parentA ?? _krakow), _builder.AddUser(givenName, surname, parentB ?? _gdansk));

    // ---------------------------------------------------------------- states and matching

    [Fact]
    public async Task Objects_are_only_in_one_side_or_different_or_the_same()
    {
        var accountingA = _builder.AddOu("Księgowość", _krakow);
        var accountingB = _builder.AddOu("Księgowość", _gdansk);
        _builder.AddOu("Magazyn", _gdansk);

        UserInBoth("Łucja", "Żak");
        var gabriela = UserInBoth("Gabriela", "Grupowa");
        var zenon = UserInBoth("Zenon", "Gęsior");
        _session.SetValues(zenon.A, Attr.Title, "Specjalista");
        _session.SetValues(zenon.B, Attr.Title, "Starszy specjalista");
        _session.SetValues(zenon.B, Attr.Department, "Zakupy");
        _builder.AddUser("Paweł", "Śliwa", _krakow);
        _builder.AddUser("Żaneta", "Ćwik", _gdansk);
        _builder.AddGroup("GG_Dział", _krakow, members: [gabriela.A]);
        _builder.AddGroup("GG_Dział", _gdansk, members: [gabriela.B]);
        _builder.AddComputer("WRO-PC01", accountingA);
        _builder.AddComputer("WRO-PC01", accountingB);
        _builder.AddContact("Anna", "Dąbek", accountingA);
        _builder.AddContact("Anna", "Dąbek", accountingB);

        var rows = await CompareAsync();

        Assert.Equal(
            new[]
            {
                "Księgowość|Anna Dąbek|Contact|Same",
                "Księgowość|WRO-PC01|Computer|Same",
                "|GG_Dział|Group|Different",
                "|Gabriela Grupowa|User|Different",
                "|Księgowość|OrganizationalUnit|Same",
                "|Magazyn|OrganizationalUnit|OnlyB",
                "|Paweł Śliwa|User|OnlyA",
                "|Zenon Gęsior|User|Different",
                "|Łucja Żak|User|Same",
                "|Żaneta Ćwik|User|OnlyB",
            }.Order(StringComparer.Ordinal),
            States(rows));

        var different = Single(rows, "Zenon Gęsior");
        Assert.Equal(new[] { Attr.Title, Attr.Department }, different.Differences.Select(d => d.Name));
        Assert.Equal((zenon.A, zenon.B), (different.DistinguishedNameA, different.DistinguishedNameB));
        Assert.Equal(AttributeComparisonState.OnlyB, Difference(different, Attr.Department).State);

        // DNs of one domain are compared exactly: the namesake of Kraków is not the one of Gdańsk, neither as a member nor
        // as the group a user is in.
        Assert.Equal(AttributeComparisonState.Different, Difference(Single(rows, "GG_Dział"), Attr.Member).State);
        Assert.Equal(AttributeComparisonState.Different, Difference(Single(rows, "Gabriela Grupowa"), Attr.MemberOf).State);

        var same = Single(rows, "Łucja Żak");
        Assert.Empty(same.Differences);
        var onlyA = Single(rows, "Paweł Śliwa");
        Assert.Null(onlyA.DistinguishedNameB);
        Assert.NotNull(onlyA.DistinguishedNameA);
        Assert.Empty(onlyA.Differences);
        var onlyB = Single(rows, "Żaneta Ćwik");
        Assert.Null(onlyB.DistinguishedNameA);
        Assert.NotNull(onlyB.DistinguishedNameB);

        Assert.Empty(_session.Writes);
    }

    [Fact]
    public async Task A_row_of_B_comes_as_it_is_read_and_the_rows_only_in_A_come_last()
    {
        _builder.AddUser("Adam", "Tylko-A", _krakow);
        UserInBoth("Barbara", "Wspólna");
        _builder.AddUser("Celina", "Tylko-B", _gdansk);

        var rows = await CompareAsync();

        Assert.Equal(new[] { "Barbara Wspólna", "Celina Tylko-B", "Adam Tylko-A" }, rows.Select(r => r.Name));
    }

    [Fact]
    public async Task Objects_are_matched_by_the_path_below_the_base_the_name_and_the_kind_ignoring_case()
    {
        var itA = _builder.AddOu("IT", _krakow);
        var helpA = _builder.AddOu("Pomoc", itA);
        var itB = _builder.AddOu("it", _gdansk);
        var helpB = _builder.AddOu("POMOC", itB);
        var otherB = _builder.AddOu("Inne", _gdansk);
        _builder.AddUser("Jan", "Kowalski", helpA);
        _builder.AddUser("JAN", "KOWALSKI", helpB, new Dictionary<string, object?> { [Attr.DisplayName] = "Jan Kowalski" });
        _builder.AddUser("Ewa", "Przeniesiona", helpA);
        _builder.AddUser("Ewa", "Przeniesiona", otherB);

        var rows = await CompareAsync();

        var jan = Single(rows, "Jan Kowalski");
        Assert.Equal((OuComparisonState.Same, "IT/Pomoc"), (jan.State, jan.SubPath));
        Assert.Equal((OuComparisonState.Same, "IT"), (Single(rows, "Pomoc").State, Single(rows, "Pomoc").SubPath));
        var ewa = rows.Where(r => r.Name == "Ewa Przeniesiona").ToList();
        Assert.Equal(2, ewa.Count);
        Assert.Equal((OuComparisonState.OnlyB, "Inne"), (ewa[0].State, ewa[0].SubPath));
        Assert.Equal((OuComparisonState.OnlyA, "IT/Pomoc"), (ewa[1].State, ewa[1].SubPath));
    }

    [Fact]
    public async Task A_container_and_an_OU_of_one_name_are_different_places()
    {
        var unitA = _builder.AddOu("Serwery", _krakow);
        var containerB = _builder.AddContainer("Serwery", _gdansk);
        _builder.AddComputer("SRV01", unitA);
        _builder.AddComputer("SRV01", containerB);

        var rows = await CompareAsync();

        Assert.Equal(new[] { "Serwery|SRV01|Computer|OnlyA", "Serwery|SRV01|Computer|OnlyB", "|Serwery|OrganizationalUnit|OnlyA" }
            .Order(StringComparer.Ordinal), States(rows));
    }

    [Fact]
    public async Task A_user_and_an_inetOrgPerson_of_one_name_are_not_matched()
    {
        _builder.AddUser("Olga", "Nowak", _krakow);
        _builder.AddUser("Olga", "Nowak", _gdansk, new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", ObjectClasses.User, ObjectClasses.InetOrgPerson },
        });

        var rows = await CompareAsync();

        Assert.Equal(new[] { "|Olga Nowak|InetOrgPerson|OnlyB", "|Olga Nowak|User|OnlyA" }.Order(StringComparer.Ordinal), States(rows));
    }

    [Fact]
    public async Task One_level_compares_only_the_objects_directly_in_the_bases()
    {
        var subA = _builder.AddOu("Młodsi", _krakow);
        _builder.AddOu("Młodsi", _gdansk);
        _builder.AddUser("Igor", "Głębszy", subA);
        UserInBoth("Iwona", "Płytka");

        var oneLevel = await CompareAsync(Request() with { IncludeSubOus = false });
        var subtree = await CompareAsync();

        Assert.Equal(new[] { "|Iwona Płytka|User|Same", "|Młodsi|OrganizationalUnit|Same" }.Order(StringComparer.Ordinal), States(oneLevel));
        Assert.Equal(
            new[] { "Młodsi|Igor Głębszy|User|OnlyA", "|Iwona Płytka|User|Same", "|Młodsi|OrganizationalUnit|Same" }.Order(StringComparer.Ordinal),
            States(subtree));
        Assert.Equal(
            new[] { SearchScope.OneLevel, SearchScope.OneLevel, SearchScope.Subtree, SearchScope.Subtree },
            _session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!.Scope));
    }

    [Fact]
    public async Task One_level_may_compare_a_container_with_its_child()
    {
        var child = _builder.AddOu("Nowy układ", _krakow);
        _builder.AddUser("Lena", "Nowa", child);
        _builder.AddUser("Leon", "Stary", _krakow);

        var rows = await CompareAsync(Request(_krakow, child) with { IncludeSubOus = false });

        Assert.Equal(
            new[] { "|Lena Nowa|User|OnlyB", "|Leon Stary|User|OnlyA", "|Nowy układ|OrganizationalUnit|OnlyA" }.Order(StringComparer.Ordinal),
            States(rows));
    }

    [Fact]
    public async Task Account_options_and_times_are_compared_by_value()
    {
        var disabled = UserInBoth("Dorota", "Wyłączona");
        _session.SetValues(disabled.B, Attr.UserAccountControl, (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable));
        var never = UserInBoth("Edward", "Bezterminowy");
        _session.SetValues(never.A, Attr.AccountExpires, 0);
        _session.SetValues(never.B, Attr.AccountExpires, AdConvert.FileTimeNever);

        var rows = await CompareAsync();

        Assert.Equal(new[] { Attr.UserAccountControl }, Single(rows, "Dorota Wyłączona").Differences.Select(d => d.Name));
        Assert.Equal(OuComparisonState.Same, Single(rows, "Edward Bezterminowy").State);
    }

    [Fact]
    public async Task Memberships_show_in_memberOf_and_the_primary_group()
    {
        var shared = _builder.AddGroup("GG_Wspólna", _root);
        var extra = _builder.AddGroup("GG_Dodatkowa", _root);
        var user = UserInBoth("Filip", "Członek");
        _builder.AddMembers(shared, user.A, user.B);
        _builder.AddMembers(extra, user.B);
        _session.SetValues(user.B, Attr.PrimaryGroupId, 514);

        var row = Single(await CompareAsync(), "Filip Członek");

        Assert.Equal(new[] { Attr.MemberOf, Attr.PrimaryGroupId }, row.Differences.Select(d => d.Name));
        var memberOf = Difference(row, Attr.MemberOf);
        Assert.Equal((1, 0, 1), (memberOf.CommonCount, memberOf.OnlyACount, memberOf.OnlyBCount));
    }

    [Fact]
    public async Task Only_the_chosen_attributes_are_compared_and_none_compares_presence_only()
    {
        var user = UserInBoth("Grzegorz", "Wybrany");
        _session.SetValues(user.A, Attr.Description, "Stary opis");
        _session.SetValues(user.A, Attr.ScriptPath, "logon.bat");

        var profile = await CompareAsync(Request() with { Attributes = ["SCRIPTPATH", Attr.HomeDrive] });
        var none = await CompareAsync(Request() with { Attributes = [] });

        Assert.Equal(new[] { Attr.ScriptPath }, Assert.Single(profile).Differences.Select(d => d.Name));
        Assert.Equal(OuComparisonState.Same, Assert.Single(none).State);
        var searches = _session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!).ToList();
        Assert.Equal(new[] { Attr.ObjectClass, Attr.ScriptPath, Attr.HomeDrive }, searches[0].Attributes);
        Assert.Equal(new[] { Attr.ObjectClass }, searches[2].Attributes);
    }

    [Fact]
    public async Task A_confidential_attribute_is_compared_by_presence_and_masked()
    {
        var schema = FakeSchema.Create();
        var builder = new FakeDirectoryBuilder(schema: new SchemaCatalog(
            schema.Attributes.Select(a => a.LdapName == Attr.Description ? a with { IsConfidential = true } : a), schema.Classes));
        var a = builder.AddOu("Kadry");
        var b = builder.AddOu("Płace");
        builder.AddUser("Halina", "Tajna", a, new Dictionary<string, object?> { [Attr.Description] = "sekret A" });
        builder.AddUser("Halina", "Tajna", b, new Dictionary<string, object?> { [Attr.Description] = "sekret B" });
        builder.AddUser("Henryk", "Tajny", a, new Dictionary<string, object?> { [Attr.Description] = "sekret C" });
        builder.AddUser("Henryk", "Tajny", b);

        var rows = await OuComparisonReader.ReadAsync(builder.Build(), Request(a, b), null, Token).ToListAsync(Token);

        Assert.Equal(OuComparisonState.Same, Single(rows, "Halina Tajna").State);
        var description = Difference(Single(rows, "Henryk Tajny"), Attr.Description);
        Assert.True(description.IsSecret);
        Assert.Equal(SecretAttributes.Mask, Assert.Single(description.ValuesA).Value);
    }

    // ---------------------------------------------------------------- the searches

    [Fact]
    public async Task One_paged_search_per_base_asks_for_the_five_kinds_and_the_chosen_attributes()
    {
        await CompareAsync(Request() with { PageSize = 250 });

        var searches = _session.Operations.Select(o => o.Search!).ToList();
        Assert.Equal(new[] { _krakow, _gdansk }, searches.Select(s => s.BaseDn));
        Assert.All(searches, s =>
        {
            Assert.Equal(
                "(|(|(sAMAccountType=805306368)(sAMAccountType=805306369)(objectCategory=group)"
                + "(&(objectCategory=person)(objectClass=contact)))(objectCategory=organizationalUnit))",
                s.Filter);
            Assert.Null(LdapFilter.Validate(s.Filter));
            Assert.Equal([Attr.ObjectClass, .. OuComparisonAttributes.Defaults], s.Attributes);
            Assert.Equal(250, s.PageSize);
            Assert.Equal(SearchScope.Subtree, s.Scope);
        });
    }

    [Fact]
    public async Task Names_with_filter_and_DN_characters_are_only_names()
    {
        const string name = "Dział (nowy)*, \\ a/b";
        var a = _builder.AddOu(name, _krakow);
        var b = _builder.AddOu(name, _gdansk);
        _builder.AddGroup("GG (test)*, 1+1", a);
        _builder.AddGroup("GG (test)*, 1+1", b);

        var rows = await CompareAsync(Request(a, b));
        var whole = await CompareAsync();

        var group = Assert.Single(rows);
        Assert.Equal(("GG (test)*, 1+1", "", OuComparisonState.Same), (group.Name, group.SubPath, group.State));
        Assert.Equal("Dział (nowy)*, \\ a\\/b", Single(whole, "GG (test)*, 1+1").SubPath);
        Assert.Equal(OuComparisonState.Same, Single(whole, name).State);
        Assert.Equal(new[] { a, b }, _session.Operations.Take(2).Select(o => o.Search!.BaseDn));
        Assert.Single(_session.Operations.Select(o => o.Search!.Filter).Distinct());
    }

    // ---------------------------------------------------------------- ranged values

    /// <summary>The range of the fake DC: larger than the object classes (at most five), smaller than the member lists.</summary>
    private const int Range = 5;

    /// <summary>
    /// A group pair that differs only in a member beyond the first range, unmatched groups with as many members and a
    /// user pair without ranged values.
    /// </summary>
    private (string A, string B) RangedGroups()
    {
        var members = Enumerable.Range(1, 7).Select(i => _builder.AddUser("Konto", $"Numer{i}", _root)).ToArray();
        var a = _builder.AddGroup("GG_Duża", _krakow, members: members[..6]);
        var b = _builder.AddGroup("GG_Duża", _gdansk, members: [.. members[..5], members[6]]);
        _builder.AddGroup("GG_Tylko_A", _krakow, members: members);
        _builder.AddGroup("GG_Tylko_B", _gdansk, members: members);
        UserInBoth("Kamil", "Zwykły");
        _session.MaxValueRange = Range;
        return (a, b);
    }

    [Fact]
    public async Task A_ranged_member_list_is_completed_after_the_searches_for_matched_objects_only()
    {
        var (a, b) = RangedGroups();

        var rows = await CompareAsync();
        var member = Difference(Single(rows, "GG_Duża"), Attr.Member);
        Assert.Equal((5, 1, 1), (member.CommonCount, member.OnlyACount, member.OnlyBCount));
        Assert.False(member.IsTruncated);

        // The matched pair waits for the end of B's search; the rows only in A still come last.
        Assert.Equal(new[] { "GG_Tylko_B", "Kamil Zwykły", "GG_Duża", "GG_Tylko_A" }.Order(), rows.Select(r => r.Name).Order());
        Assert.Equal("GG_Duża", rows[^2].Name);
        Assert.Equal("GG_Tylko_A", rows[^1].Name);

        var operations = _session.Operations.ToList();
        var reads = operations.Where(o => o.Kind == FakeOperationKind.GetAllValues).ToList();
        Assert.Equal(new[] { a, b }, reads.Select(o => o.DistinguishedName));
        Assert.All(reads, o => Assert.Equal(new[] { Attr.Member }, o.Attributes));
        Assert.True(operations.FindLastIndex(o => o.Kind == FakeOperationKind.Search)
            < operations.FindIndex(o => o.Kind == FakeOperationKind.GetAllValues));
    }

    [Fact]
    public async Task A_ranged_memberOf_is_completed()
    {
        var groups = Enumerable.Range(1, 6).Select(i => _builder.AddGroup($"GG_{i}", _root)).ToArray();
        var user = UserInBoth("Ludwik", "Wielokrotny");
        foreach (var group in groups[..5])
        {
            _builder.AddMembers(group, user.A, user.B);
        }

        _builder.AddMembers(groups[5], user.B);
        _session.MaxValueRange = Range;

        var row = Single(await CompareAsync(), "Ludwik Wielokrotny");

        var memberOf = Difference(row, Attr.MemberOf);
        Assert.Equal((5, 0, 1), (memberOf.CommonCount, memberOf.OnlyACount, memberOf.OnlyBCount));
        Assert.Equal(new[] { user.B }, _session.Operations.Where(o => o.Kind == FakeOperationKind.GetAllValues).Select(o => o.DistinguishedName));
    }

    [Theory]
    [InlineData(true, false, "OnlyB")]
    [InlineData(false, true, "OnlyA")]
    [InlineData(true, true, null)]
    public async Task An_object_deleted_before_its_values_are_read_is_left_out(bool deletedA, bool deletedB, string? expected)
    {
        var (a, b) = RangedGroups();
        if (deletedA)
        {
            _session.FailNext(FakeOperationKind.GetAllValues, a, DirectoryErrorKind.NoSuchObject);
        }

        if (deletedB)
        {
            _session.FailNext(FakeOperationKind.GetAllValues, b, DirectoryErrorKind.NoSuchObject);
        }

        var rows = await CompareAsync();

        var row = rows.Where(r => r.Name == "GG_Duża").Select(r => r.State.ToString()).SingleOrDefault();
        Assert.Equal(expected, row);
        Assert.Equal(expected is null ? 3 : 4, rows.Count);
    }

    // ---------------------------------------------------------------- refusals, failures, stop

    [Theory]
    [InlineData("OU=KRAKÓW,OU=oddziały,DC=contoso,DC=test", "OU=Kraków,OU=Oddziały,DC=contoso,DC=test", true, OuComparisonRefusal.SameBase)]
    [InlineData("OU=Kraków,OU=Oddziały,DC=contoso,DC=test", "OU=Kraków, OU=Oddziały, DC=contoso, DC=test", false, OuComparisonRefusal.SameBase)]
    [InlineData("OU=Oddziały,DC=contoso,DC=test", "OU=Kraków,OU=Oddziały,DC=contoso,DC=test", true, OuComparisonRefusal.NestedBases)]
    [InlineData("OU=Kraków,OU=Oddziały,DC=contoso,DC=test", "DC=contoso,DC=test", true, OuComparisonRefusal.NestedBases)]
    [InlineData("OU=Oddziały,DC=contoso,DC=test", "OU=Kraków,OU=Oddziały,DC=contoso,DC=test", false, null)]
    [InlineData("OU=Kraków,OU=Oddziały,DC=contoso,DC=test", "OU=Gdańsk,OU=Oddziały,DC=contoso,DC=test", true, null)]
    [InlineData("OU=Kraków,OU=Oddziały,DC=contoso,DC=test", "OU=Firma,DC=inna,DC=test", true, OuComparisonRefusal.OutsideDomain)]
    [InlineData("OU=Firma,DC=child,DC=contoso,DC=test", "OU=Gdańsk,OU=Oddziały,DC=contoso,DC=test", true, OuComparisonRefusal.OutsideDomain)]
    [InlineData("OU=Kraków,OU=Oddziały,DC=contoso,DC=test", "CN=Configuration,DC=contoso,DC=test", false, OuComparisonRefusal.OutsideDomain)]
    [InlineData("OU=Kraków,OU=Oddziały,DC=contoso,DC=test", "DC=DomainDnsZones,DC=contoso,DC=test", false, OuComparisonRefusal.OutsideDomain)]
    [InlineData("to nie jest DN", "OU=Gdańsk,OU=Oddziały,DC=contoso,DC=test", true, OuComparisonRefusal.OutsideDomain)]
    [InlineData("", "OU=Gdańsk,OU=Oddziały,DC=contoso,DC=test", true, OuComparisonRefusal.OutsideDomain)]
    public void Bases_that_cannot_be_compared_are_refused_before_any_search(string a, string b, bool subtree, OuComparisonRefusal? expected)
    {
        var request = Request(a, b) with { IncludeSubOus = subtree };

        Assert.Equal(expected, OuComparisonReader.Check(_session, request));

        if (expected is not null)
        {
            Assert.Throws<ArgumentException>(() => OuComparisonReader.ReadAsync(_session, request, null, Token));
        }

        Assert.Empty(_session.Operations);
    }

    [Theory]
    [InlineData("unicodePwd")]
    [InlineData("msLAPS-Password")]
    [InlineData("objectClass)(objectClass=*")]
    public void An_attribute_outside_the_list_is_refused_before_any_search(string attribute)
    {
        var request = Request() with { Attributes = [Attr.Description, attribute] };

        Assert.Throws<ArgumentException>(() => OuComparisonReader.ReadAsync(_session, request, null, Token));
        Assert.Empty(_session.Operations);
    }

    [Fact]
    public void A_page_size_below_one_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OuComparisonReader.ReadAsync(_session, Request() with { PageSize = 0 }, null, Token));
        Assert.Empty(_session.Operations);
    }

    [Fact]
    public async Task A_base_that_does_not_exist_fails_the_read()
    {
        _builder.AddUser("Maria", "Sama", _krakow);
        var rows = new List<OuComparisonRow>();

        var error = await Assert.ThrowsAsync<DirectoryException>(async () =>
        {
            await foreach (var row in OuComparisonReader.ReadAsync(_session, Request(_krakow, $"OU=Brak,{_root}"), null, Token))
            {
                rows.Add(row);
            }
        });

        Assert.Equal(DirectoryErrorKind.NoSuchObject, error.Kind);
        Assert.Empty(rows);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_failed_search_returns_no_row_only_in_A(int failingSearch)
    {
        _builder.AddUser("Maria", "Sama", _krakow);
        UserInBoth("Marek", "Wspólny");
        _session.FailNext(FakeOperationKind.Search, failingSearch == 1 ? _krakow : _gdansk, DirectoryErrorKind.ServerUnavailable);
        var rows = new List<OuComparisonRow>();

        await Assert.ThrowsAsync<DirectoryException>(async () =>
        {
            await foreach (var row in OuComparisonReader.ReadAsync(_session, Request(), null, Token))
            {
                rows.Add(row);
            }
        });

        Assert.Empty(rows);
    }

    [Fact]
    public async Task Stopping_after_a_row_returns_no_row_only_in_A()
    {
        _builder.AddUser("Adam", "Tylko-A", _krakow);
        UserInBoth("Barbara", "Wspólna");
        _builder.AddUser("Celina", "Tylko-B", _gdansk);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var rows = new List<OuComparisonRow>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var row in OuComparisonReader.ReadAsync(_session, Request(), null, stop.Token))
            {
                rows.Add(row);
                await stop.CancelAsync();
            }
        });

        Assert.Equal("Barbara Wspólna", Assert.Single(rows).Name);
    }

    [Fact]
    public async Task Stopping_after_the_last_row_of_B_returns_no_row_only_in_A()
    {
        _builder.AddUser("Adam", "Tylko-A", _krakow);
        _builder.AddUser("Celina", "Tylko-B", _gdansk);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var rows = new List<OuComparisonRow>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var row in OuComparisonReader.ReadAsync(_session, Request(), null, stop.Token))
            {
                rows.Add(row);
                await stop.CancelAsync();
            }
        });

        Assert.Equal(OuComparisonState.OnlyB, Assert.Single(rows).State);
    }

    [Theory]
    [InlineData(FakeOperationKind.Search, 1)]
    [InlineData(FakeOperationKind.Search, 2)]
    [InlineData(FakeOperationKind.GetAllValues, 1)]
    public async Task Stopping_during_a_read_ends_it(FakeOperationKind kind, int which)
    {
        RangedGroups();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var seen = 0;
        _session.BeforeOperation = operation =>
        {
            if (operation.Kind == kind && ++seen == which)
            {
                stop.Cancel();
            }
        };
        var rows = new List<OuComparisonRow>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var row in OuComparisonReader.ReadAsync(_session, Request(), null, stop.Token))
            {
                rows.Add(row);
            }
        });

        Assert.DoesNotContain(rows, r => r.State == OuComparisonState.OnlyA || r.Name == "GG_Duża");
    }

    // ---------------------------------------------------------------- progress and privacy

    [Fact]
    public async Task Progress_counts_the_objects_read_from_A_and_B()
    {
        for (var i = 1; i <= 5; i++)
        {
            _builder.AddUser("Osoba", $"A{i}", _krakow);
        }

        for (var i = 1; i <= 3; i++)
        {
            _builder.AddUser("Osoba", $"B{i}", _gdansk);
        }

        var reports = new List<OuComparisonProgress>();

        await CompareAsync(Request() with { PageSize = 2 }, new SyncProgress(reports.Add));

        Assert.Equal(
            new[]
            {
                new OuComparisonProgress(2, 0), new(4, 0), new(5, 0), new(5, 2), new(5, 3),
            },
            reports);
    }

    [Fact]
    public async Task Rows_and_requests_say_nothing_of_names_and_values_in_ToString()
    {
        var user = UserInBoth("Norbert", "Poufny");
        _session.SetValues(user.A, Attr.Title, "Dyrektor");

        var row = Assert.Single(await CompareAsync());

        Assert.Equal("OuComparisonRow(Different, User, 1 differences)", row.ToString());
        Assert.Equal($"OuComparisonRequest(sub-OUs True, {OuComparisonAttributes.Defaults.Count} attributes)", Request().ToString());
    }

    private sealed class SyncProgress(Action<OuComparisonProgress> report) : IProgress<OuComparisonProgress>
    {
        public void Report(OuComparisonProgress value) => report(value);
    }
}
