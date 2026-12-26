using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Formatting;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.Extraction;

public sealed class ExtractionReaderTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly FakeDirectorySession _session;

    public ExtractionReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _session = _builder.Build();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<List<ExtractedObject>> ReadAsync(ExtractionRequest request, IDirectoryReader? reader = null) =>
        await ExtractionReader.ReadAsync(reader ?? _session, request, new AttributeFormatter(_session.Schema), Polish, Token).ToListAsync(Token);

    private static ExtractionRequest Request(ExtractionSource source, params ExtractionColumn[] columns) => new()
    {
        Source = source,
        Columns = columns.Length == 0 ? [ExtractionColumn.Of(Attr.SamAccountName)] : columns,
    };

    private ExtractionSource.Query Company(SearchScope scope = SearchScope.Subtree) => new(_company.CompanyOu, scope);

    private static string[] Logins(IEnumerable<ExtractedObject> objects) => [.. objects.Select(o => o.SamAccountName!).Order(StringComparer.Ordinal)];

    [Fact]
    public async Task Enabled_users_only_by_default()
    {
        var objects = await ReadAsync(Request(Company()));

        Assert.Equal(7, objects.Count);
        Assert.DoesNotContain(objects, o => o.DistinguishedName == _company.ZbigniewKazmierczak);
    }

    [Theory]
    [InlineData(ExtractionObjectTypes.Users, false, 8)]
    [InlineData(ExtractionObjectTypes.Computers, true, 3)]
    [InlineData(ExtractionObjectTypes.Groups, true, 4)]
    [InlineData(ExtractionObjectTypes.Contacts, true, 1)]
    [InlineData(ExtractionObjectTypes.Users | ExtractionObjectTypes.Contacts, true, 8)]
    [InlineData(ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts, false, 16)]
    public async Task Types_and_enabled_only_narrow_the_accounts_only(ExtractionObjectTypes types, bool enabledOnly, int expected)
    {
        // A contact has no account state: "enabled only" keeps it.
        _builder.AddContact("Ewa", "Zielińska", _company.SalesOu);

        var objects = await ReadAsync(Request(Company()) with { Types = types, EnabledOnly = enabledOnly });

        Assert.Equal(expected, objects.Count);
    }

    [Fact]
    public async Task A_disabled_computer_is_left_out_when_enabled_only()
    {
        _session.SetValues(_company.Laptop, Attr.UserAccountControl, (int)(UserAccountControl.WorkstationTrustAccount | UserAccountControl.AccountDisable));

        var objects = await ReadAsync(Request(Company()) with { Types = ExtractionObjectTypes.Computers });

        Assert.Equal(2, objects.Count);
    }

    [Fact]
    public async Task One_level_and_subtree()
    {
        Assert.Empty(await ReadAsync(Request(new ExtractionSource.Query(_company.EmployeesOu, SearchScope.OneLevel))));
        Assert.Equal(7, (await ReadAsync(Request(new ExtractionSource.Query(_company.EmployeesOu, SearchScope.Subtree)))).Count);
        Assert.Equal(2, (await ReadAsync(Request(new ExtractionSource.Query(_company.ItOu, SearchScope.OneLevel)))).Count);
    }

    [Fact]
    public async Task The_extra_filter_is_anded_and_values_stay_escaped()
    {
        var objects = await ReadAsync(Request(Company()) with { ExtraFilter = LdapFilter.Equal(Attr.Department, "IT") });

        Assert.Equal(["jan.kowalski", "lukasz.wisniewski"], Logins(objects));
    }

    [Fact]
    public async Task Members_of_a_group_nested_or_direct()
    {
        var nested = await ReadAsync(Request(new ExtractionSource.GroupMembers(_company.GroupAll)) with { EnabledOnly = false });
        var direct = await ReadAsync(Request(new ExtractionSource.GroupMembers(_company.GroupAll, Nested: false)) with { EnabledOnly = false });
        var directGroups = await ReadAsync(Request(new ExtractionSource.GroupMembers(_company.GroupAll, Nested: false)) with { Types = ExtractionObjectTypes.Groups });

        Assert.Equal(8, nested.Count);
        Assert.Empty(direct);
        Assert.Equal(3, directGroups.Count);
        Assert.Contains(_session.Operations, o => o.Search?.Filter.Contains("memberOf:1.2.840.113556.1.4.1941:=", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Members_include_those_whose_primary_group_it_is()
    {
        // Domain Users has no member values: its members point at it with primaryGroupID.
        var objects = await ReadAsync(Request(new ExtractionSource.GroupMembers(_builder.DomainUsersDn)));

        Assert.Equal(8, objects.Count);
        Assert.Contains(objects, o => o.SamAccountName == "Administrator");
        Assert.Contains(objects, o => o.SamAccountName == "jan.kowalski");
        var search = _session.Operations.Last(o => o.Kind == FakeOperationKind.Search).Search!;
        Assert.Contains("(primaryGroupID=513)", search.Filter, StringComparison.Ordinal);
        Assert.Equal(_builder.DomainDn, search.BaseDn);
    }

    [Fact]
    public async Task A_missing_group_fails_the_read()
    {
        var error = await Assert.ThrowsAsync<DirectoryException>(() => ReadAsync(Request(new ExtractionSource.GroupMembers($"CN=Brak,{_company.GroupsOu}"))));

        Assert.Equal(DirectoryErrorKind.NoSuchObject, error.Kind);
    }

    [Fact]
    public async Task Names_with_commas_brackets_stars_and_diacritics_are_escaped()
    {
        var ou = _builder.AddOu("Dział (A*B), Łódź", _company.CompanyOu);
        var user = _builder.AddUser("Żaneta", "Ćwik", ou, new Dictionary<string, object?> { [Attr.Mail] = "z.cwik@contoso.test" });
        var group = _builder.AddGroup("Zespół (IT), *Łódź*", ou, members: [user]);

        var byGroup = await ReadAsync(Request(new ExtractionSource.GroupMembers(group), ExtractionColumn.Of(Attr.Mail)));
        var byNames = await ReadAsync(Request(new ExtractionSource.Objects([user]), ExtractionColumn.Of(Attr.Mail)));
        var byOu = await ReadAsync(Request(new ExtractionSource.Query(ou, SearchScope.OneLevel), ExtractionColumn.Of(Attr.Mail)));

        foreach (var result in new[] { byGroup, byNames, byOu })
        {
            Assert.Equal(["z.cwik@contoso.test"], Assert.Single(result).Values[0]);
        }
    }

    [Fact]
    public async Task A_list_keeps_its_order_and_leaves_out_what_is_gone_or_of_another_type()
    {
        var source = new ExtractionSource.Objects(
        [
            _company.ZanetaSzymanska,
            _company.JanKowalski,
            $"CN=Nikt,{_company.ItOu}",
            _company.Computer1,
            "CN=Obcy,DC=inna,DC=test",
            "to nie jest DN",
            _company.PawelLewandowski,
            _company.JanKowalski.ToUpperInvariant(),
        ]);

        var objects = await ReadAsync(Request(source));

        Assert.Equal([_company.ZanetaSzymanska, _company.JanKowalski, _company.PawelLewandowski], objects.Select(o => o.DistinguishedName));
        // Seven different names asked for, three of them read: four are not included.
        Assert.Equal(7, source.DistinguishedNames.Count);
        Assert.Equal(4, source.DistinguishedNames.Count - objects.Count);
    }

    [Fact]
    public async Task An_empty_list_reads_nothing()
    {
        Assert.Empty(await ReadAsync(Request(new ExtractionSource.Objects([]))));
        Assert.Empty(_session.Operations);
    }

    [Fact]
    public async Task More_objects_than_a_page_and_than_a_batch_of_names()
    {
        var ou = _builder.AddOu("Dużo", _company.CompanyOu);
        var users = Enumerable.Range(0, 230)
            .Select(i => _builder.AddUser("Osoba", string.Create(CultureInfo.InvariantCulture, $"Nr{i:000}"), ou))
            .ToList();

        var bySearch = await ReadAsync(Request(new ExtractionSource.Query(ou, SearchScope.Subtree)) with { PageSize = 100 });

        Assert.Equal(230, bySearch.Count);
        Assert.Equal(100, _session.Operations.Single(o => o.Kind == FakeOperationKind.Search).Search!.PageSize);

        _session.ClearOperations();
        var order = users.AsEnumerable().Reverse().ToList();
        var byNames = await ReadAsync(Request(new ExtractionSource.Objects(order)));

        Assert.Equal(order, byNames.Select(o => o.DistinguishedName));
        Assert.Equal(3, _session.Operations.Count(o => o.Kind == FakeOperationKind.Search));
    }

    [Fact]
    public async Task Ranged_values_are_read_to_the_end()
    {
        var addresses = Enumerable.Range(1, 5).Select(i => $"smtp:alias{i}@contoso.test").ToArray();
        _session.SetValues(_company.JanKowalski, Attr.ProxyAddresses, [.. addresses]);
        _session.MaxValueRange = 2;

        var objects = await ReadAsync(Request(
            new ExtractionSource.Objects([_company.JanKowalski]),
            ExtractionColumn.Of(Attr.ProxyAddresses, MultivalueMode.EachValue)));

        Assert.Equal(addresses, Assert.Single(objects).Values[0]);
        Assert.Contains(_session.Operations, o => o.Kind == FakeOperationKind.GetAllValues);
    }

    [Fact]
    public async Task Values_are_formatted_like_the_lists_and_the_special_columns_come_from_the_name()
    {
        var objects = await ReadAsync(Request(
            new ExtractionSource.Objects([_company.JanKowalski]),
            new ExtractionColumn(ExtractionColumnKind.DomainLogon),
            new ExtractionColumn(ExtractionColumnKind.DistinguishedName),
            new ExtractionColumn(ExtractionColumnKind.CanonicalPath),
            ExtractionColumn.Of(Attr.ObjectGuid),
            ExtractionColumn.Of(Attr.ObjectSid),
            ExtractionColumn.Of(Attr.UserAccountControl),
            ExtractionColumn.Of(Attr.Description)));

        var values = Assert.Single(objects).Values;
        Assert.Equal([@"CONTOSO\jan.kowalski"], values[0]);
        Assert.Equal([_company.JanKowalski], values[1]);
        Assert.Equal(["contoso.test/Firma/Pracownicy/IT/Jan Kowalski"], values[2]);
        Assert.True(Guid.TryParse(Assert.Single(values[3]), out _));
        Assert.StartsWith(_builder.DomainSid, Assert.Single(values[4]), StringComparison.Ordinal);
        Assert.Contains("NORMAL_ACCOUNT", Assert.Single(values[5]), StringComparison.Ordinal);
        Assert.Empty(values[6]);
    }

    [Fact]
    public async Task Only_the_needed_attributes_are_requested()
    {
        await ReadAsync(Request(Company(), ExtractionColumn.Of(Attr.Mail), new ExtractionColumn(ExtractionColumnKind.DistinguishedName)));

        var search = _session.Operations.Single(o => o.Kind == FakeOperationKind.Search).Search!;
        Assert.Equal([Attr.Mail, Attr.SamAccountName], search.Attributes);
    }

    [Fact]
    public async Task A_client_check_leaves_objects_out_and_gets_its_attributes()
    {
        var request = Request(Company(), ExtractionColumn.Of(Attr.Mail)) with
        {
            ClientCheck = obj => obj.GetString(Attr.Department) == "IT" && obj.Kind == ObjectKind.User,
            ClientCheckAttributes = [Attr.Department],
        };

        var objects = await ReadAsync(request);

        Assert.Equal(["jan.kowalski", "lukasz.wisniewski"], Logins(objects));
        var search = _session.Operations.Single(o => o.Kind == FakeOperationKind.Search).Search!;
        Assert.Equal([Attr.Mail, Attr.SamAccountName, Attr.Department, Attr.ObjectClass], search.Attributes);
    }

    [Theory]
    [InlineData("unicodePwd")]
    [InlineData("userPassword")]
    [InlineData("msLAPS-Password")]
    [InlineData("thumbnailPhoto")]
    [InlineData("nTSecurityDescriptor")]
    [InlineData("contosoNotatka")]
    [InlineData("nieznanyAtrybut")]
    [InlineData("*")]
    [InlineData("member;range=0-1")]
    public void Secret_confidential_binary_and_unknown_columns_are_refused_before_any_search(string attribute)
    {
        var schema = SchemaWithConfidentialNote();
        var session = new FakeDirectoryBuilder(schema: schema).Build();

        Assert.Throws<ArgumentException>(() => ExtractionReader.ReadAsync(
            session,
            Request(new ExtractionSource.Query("DC=contoso,DC=test", SearchScope.Subtree), ExtractionColumn.Of(attribute)),
            new AttributeFormatter(schema),
            Polish,
            Token));
        Assert.Empty(session.Operations);
    }

    [Fact]
    public void Domain_logon_needs_the_NetBIOS_name()
    {
        _session.Info = _session.Info with { DomainNetBiosName = null };

        Assert.Throws<ArgumentException>(() => ExtractionReader.ReadAsync(
            _session,
            Request(Company(), new ExtractionColumn(ExtractionColumnKind.DomainLogon)),
            new AttributeFormatter(_session.Schema),
            Polish,
            Token));
    }

    [Fact]
    public void A_request_without_types_or_columns_is_refused()
    {
        var formatter = new AttributeFormatter(_session.Schema);

        Assert.Throws<ArgumentException>(() => ExtractionReader.ReadAsync(_session, Request(Company()) with { Types = ExtractionObjectTypes.None }, formatter, Polish, Token));
        Assert.Throws<ArgumentException>(() => ExtractionReader.ReadAsync(_session, Request(Company()) with { Columns = [] }, formatter, Polish, Token));
        Assert.Throws<ArgumentException>(() => ExtractionReader.ReadAsync(
            _session, Request(Company(), new ExtractionColumn((ExtractionColumnKind)99)), formatter, Polish, Token));
        Assert.Empty(_session.Operations);
    }

    [Fact]
    public async Task Stopping_throws_instead_of_ending_with_a_part()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var names = Enumerable.Range(0, 130).Select(i => _builder.AddUser("Ktoś", string.Create(CultureInfo.InvariantCulture, $"Nr{i:000}"), _company.ItOu)).ToList();
        var searches = 0;
        _session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search && ++searches == 2)
            {
                stop.Cancel();
            }
        };

        var read = new List<ExtractedObject>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var obj in ExtractionReader.ReadAsync(_session, Request(new ExtractionSource.Objects(names)), new AttributeFormatter(_session.Schema), Polish, stop.Token))
            {
                read.Add(obj);
            }
        });

        Assert.Equal(100, read.Count);
    }

    [Fact]
    public async Task Stopping_after_the_last_object_still_gives_no_result()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var request = Request(new ExtractionSource.Objects([_company.JanKowalski]));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var obj in ExtractionReader.ReadAsync(_session, request, new AttributeFormatter(_session.Schema), Polish, stop.Token))
            {
                stop.Cancel();
            }
        });
    }

    [Fact]
    public async Task A_failed_read_throws()
    {
        _session.FailNext(FakeOperationKind.Search, _company.CompanyOu, DirectoryErrorKind.ServerUnavailable);

        await Assert.ThrowsAsync<DirectoryException>(() => ReadAsync(Request(Company())));
    }

    [Fact]
    public async Task The_types_holding_values_print_counts_only()
    {
        var source = new ExtractionSource.Objects([_company.JanKowalski]);
        var request = Request(source, ExtractionColumn.Of(Attr.Mail)) with { ExtraFilter = LdapFilter.Equal(Attr.Sn, "Kowalski") };
        var objects = await ReadAsync(request);

        foreach (var text in new[]
        {
            source.ToString(), request.ToString(), objects[0].ToString(),
            new ExtractionSource.Query(_company.ItOu, SearchScope.Subtree).ToString(),
            new ExtractionSource.GroupMembers(_company.GroupIt).ToString(),
        })
        {
            Assert.DoesNotContain("Kowalski", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal static SchemaCatalog SchemaWithConfidentialNote()
    {
        var fake = FakeSchema.Create();
        var note = new AttributeDefinition { LdapName = "contosoNotatka", Syntax = AttributeSyntax.UnicodeString, IsConfidential = true };
        return new SchemaCatalog([.. fake.Attributes, note], fake.Classes);
    }
}
