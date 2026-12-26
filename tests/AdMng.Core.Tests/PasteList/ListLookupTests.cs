using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.PasteList;

public sealed class ListLookupTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly FakeDirectorySession _session;

    public ListLookupTests()
    {
        _company = _builder.AddSampleCompany();
        _session = _builder.Build();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ListEntry[] Entries(params string[] texts) => [.. texts.Select(t => ListEntry.Parse(t)!)];

    private async Task<List<ListLookupResult>> LookupAsync(string[] texts, ListLookupOptions? options = null, IDirectoryReader? reader = null) =>
        [.. (await ListLookup.ReadAsync(reader ?? _session, Entries(texts), options ?? new ListLookupOptions(), Token).ToListAsync(Token)).SelectMany(b => b)];

    private async Task<ListLookupResult> OneAsync(string text, ListLookupOptions? options = null, IDirectoryReader? reader = null) =>
        Assert.Single(await LookupAsync([text], options, reader));

    private static ListLookupOptions Of(ListContent content) => new() { Content = content };

    private IReadOnlyList<DirectorySearch> Searches => [.. _session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!)];

    [Theory]
    [InlineData("jan.kowalski", "sAMAccountName")]
    [InlineData("JAN.KOWALSKI", "sAMAccountName")]
    [InlineData("jan.kowalski@contoso.test", "userPrincipalName", "mail")]
    [InlineData("Jan Kowalski <Jan.Kowalski@contoso.test>", "userPrincipalName", "mail")]
    [InlineData("CONTOSO\\jan.kowalski", "sAMAccountName")]
    [InlineData("contoso\\jan.kowalski", "sAMAccountName")]
    [InlineData("Jan Kowalski", "displayName", "name")]
    public async Task Automatic_finds_each_shape(string text, params string[] attributes)
    {
        var result = await OneAsync(text);

        Assert.Equal(ListLookupStatus.Found, result.Status);
        var match = Assert.Single(result.Matches);
        Assert.Equal(_company.JanKowalski, match.Item.DistinguishedName);
        Assert.Equal(attributes, match.Attributes);
        Assert.Equal(1, result.TotalCount);
    }

    [Fact]
    public async Task A_dn_is_found_also_with_spaces_after_commas()
    {
        var spaced = _company.JanKowalski.Replace(",", ", ", StringComparison.Ordinal);

        var results = await LookupAsync([_company.JanKowalski, spaced.ToUpperInvariant()]);

        Assert.All(results, r => Assert.Equal(ListLookupStatus.Found, r.Status));
        Assert.Equal(["distinguishedName"], results[0].Matches[0].Attributes);
    }

    [Fact]
    public async Task The_item_holds_the_values_shown_and_marks_disabled_accounts()
    {
        _session.SetValues(_company.ZbigniewKazmierczak, Attr.EmployeeId, "0042");

        var item = (await OneAsync("0042")).Matches[0].Item;

        Assert.Equal(ObjectKind.User, item.Kind);
        Assert.Equal("Zbigniew Kaźmierczak", item.Name);
        Assert.Equal("zbigniew.kazmierczak", item.LogonName);
        Assert.Equal("zbigniew.kazmierczak@contoso.test", item.Upn);
        Assert.Equal("zbigniew.kazmierczak@contoso.test", item.Mail);
        Assert.Equal("Księgowość", item.Department);
        Assert.Equal("0042", item.EmployeeId);
        Assert.True(item.IsDisabled);
        Assert.Equal(_session.Snapshot(_company.ZbigniewKazmierczak)!.ObjectGuid, item.Id);
    }

    [Fact]
    public async Task A_secondary_and_a_primary_proxy_address_match_and_an_x500_does_not()
    {
        _session.SetValues(_company.JanKowalski, Attr.ProxyAddresses, "SMTP:jk@contoso.test", "smtp:j.kowalski@contoso.test", "X500:other@contoso.test");

        var results = await LookupAsync(["jk@contoso.test", "J.Kowalski@contoso.test", "other@contoso.test"]);

        Assert.Equal([ListLookupStatus.Found, ListLookupStatus.Found, ListLookupStatus.NotFound], results.Select(r => r.Status));
        Assert.Equal(["proxyAddresses"], results[0].Matches[0].Attributes);
    }

    [Fact]
    public async Task Two_objects_are_ambiguous_and_nothing_is_chosen()
    {
        var other = _builder.AddContact("Jan", "Nowak", _company.SalesOu, new Dictionary<string, object?> { [Attr.DisplayName] = "Jan Kowalski" });

        var result = await OneAsync("Jan Kowalski");

        Assert.Equal(ListLookupStatus.Ambiguous, result.Status);
        Assert.Equal(2, result.TotalCount);
        var dns = result.Matches.Select(m => m.Item.DistinguishedName).ToList();
        Assert.Contains(_company.JanKowalski, dns);
        Assert.Contains(other, dns);
    }

    [Theory]
    [InlineData("jan.kowalsk")]
    [InlineData("nikt@contoso.test")]
    [InlineData("CN=Nikt,OU=IT,DC=contoso,DC=test")]
    [InlineData("*")]
    [InlineData("jan.*")]
    [InlineData("Jan Kowalski)(objectClass=*")]
    public async Task Nothing_matches(string text)
    {
        var result = await OneAsync(text);

        Assert.Equal(ListLookupStatus.NotFound, result.Status);
        Assert.Empty(result.Matches);
    }

    [Fact]
    public async Task Special_characters_are_literals()
    {
        var odd = _builder.AddContact("Ewa", "Zielińska", _company.SalesOu, new Dictionary<string, object?> { [Attr.DisplayName] = "Zespół (A) *\\ B" });

        var result = await OneAsync("Zespół (A) *\\ B");

        Assert.Equal(odd, Assert.Single(result.Matches).Item.DistinguishedName);
    }

    [Fact]
    public async Task A_computer_is_found_with_or_without_its_dollar()
    {
        var results = await LookupAsync(["WAW-PC001", "waw-pc002$", "CONTOSO\\KRK-LT001"]);

        Assert.All(results, r => Assert.Equal(ObjectKind.Computer, r.Matches[0].Item.Kind));
        Assert.Equal([_company.Computer1, _company.Computer2, _company.Laptop], results.Select(r => r.Matches[0].Item.DistinguishedName));
    }

    [Fact]
    public async Task The_types_narrow_the_search()
    {
        var users = new ListLookupOptions { Types = ExtractionObjectTypes.Users };

        Assert.Equal(ListLookupStatus.NotFound, (await OneAsync("GG_IT", users)).Status);
        Assert.Equal(ListLookupStatus.NotFound, (await OneAsync("WAW-PC001", users)).Status);
        Assert.Equal(ListLookupStatus.Found, (await OneAsync("GG_IT", new ListLookupOptions { Types = ExtractionObjectTypes.Groups })).Status);
        Assert.Equal(ListLookupStatus.NotFound, (await OneAsync(_company.ItOu)).Status);
    }

    [Theory]
    [InlineData("OTHER\\jan.kowalski")]
    [InlineData("CN=Jan Kowalski,OU=IT,DC=other,DC=test")]
    [InlineData("CN=Jan Kowalski,DC=child,DC=contoso,DC=test")]
    public async Task Another_domain_is_not_searched(string text)
    {
        var result = await OneAsync(text);

        Assert.Equal(ListLookupStatus.OtherDomain, result.Status);
        Assert.Empty(Searches);
    }

    [Fact]
    public async Task Without_a_netbios_name_only_the_first_label_is_this_domain()
    {
        _session.Info = _session.Info with { DomainNetBiosName = null };

        var results = await LookupAsync(["contoso\\jan.kowalski", "CORP\\jan.kowalski"]);

        Assert.Equal([ListLookupStatus.Found, ListLookupStatus.OtherDomain], results.Select(r => r.Status));
    }

    [Theory]
    [InlineData(ListContent.LogonName, "jan.kowalski", ListLookupStatus.Found)]
    [InlineData(ListContent.LogonName, "CONTOSO\\jan.kowalski", ListLookupStatus.Found)]
    [InlineData(ListContent.LogonName, "OTHER\\jan.kowalski", ListLookupStatus.OtherDomain)]
    [InlineData(ListContent.LogonName, "a\\b\\c", ListLookupStatus.NotValid)]
    [InlineData(ListContent.LogonName, "CN=Jan Kowalski,DC=contoso,DC=test", ListLookupStatus.NotValid)]
    [InlineData(ListContent.Upn, "jan.kowalski@contoso.test", ListLookupStatus.Found)]
    [InlineData(ListContent.Upn, "jan.kowalski", ListLookupStatus.NotValid)]
    [InlineData(ListContent.Mail, "jan.kowalski@contoso.test", ListLookupStatus.Found)]
    [InlineData(ListContent.Mail, "Jan Kowalski", ListLookupStatus.NotValid)]
    [InlineData(ListContent.EmployeeId, "jan.kowalski", ListLookupStatus.NotFound)]
    [InlineData(ListContent.Name, "Jan Kowalski", ListLookupStatus.Found)]
    [InlineData(ListContent.Name, "jan.kowalski", ListLookupStatus.NotFound)]
    [InlineData(ListContent.DistinguishedName, "Jan Kowalski", ListLookupStatus.NotValid)]
    [InlineData(ListContent.DistinguishedName, "CN=Jan Kowalski,OU=IT", ListLookupStatus.NotValid)]
    public async Task A_fixed_choice_searches_its_attributes(ListContent content, string text, ListLookupStatus status)
    {
        Assert.Equal(status, (await OneAsync(text, Of(content))).Status);
    }

    [Fact]
    public async Task The_fixed_dn_choice_and_employee_id_find()
    {
        _session.SetValues(_company.JanKowalski, Attr.EmployeeId, "1001");

        Assert.Equal(ListLookupStatus.Found, (await OneAsync(_company.JanKowalski, Of(ListContent.DistinguishedName))).Status);
        Assert.Equal(ListLookupStatus.Found, (await OneAsync("1001", Of(ListContent.EmployeeId))).Status);
    }

    [Fact]
    public async Task A_too_long_entry_is_not_searched()
    {
        var result = await OneAsync(new string('x', ListEntry.MaxLength + 1));

        Assert.Equal(ListLookupStatus.NotValid, result.Status);
        Assert.Empty(Searches);
    }

    [Fact]
    public async Task Indexed_attributes_share_a_search_and_each_other_one_has_its_own()
    {
        await LookupAsync(["jan.kowalski", "anna.nowak@contoso.test"], new ListLookupOptions { PageSize = 77 });

        var filters = Searches.Select(s => s.Filter).ToList();
        Assert.Equal(3, filters.Count);
        var indexed = Assert.Single(filters, f => f.Contains("(userPrincipalName=", StringComparison.Ordinal));
        Assert.Contains("(sAMAccountName=jan.kowalski)", indexed, StringComparison.Ordinal);
        Assert.Contains("(displayName=jan.kowalski)", indexed, StringComparison.Ordinal);
        Assert.Contains("(mail=anna.nowak@contoso.test)", indexed, StringComparison.Ordinal);
        Assert.DoesNotContain("employeeID", indexed, StringComparison.Ordinal);
        Assert.DoesNotContain("proxyAddresses", indexed, StringComparison.Ordinal);
        Assert.Single(filters, f => f.Contains("(employeeID=jan.kowalski)", StringComparison.Ordinal));
        Assert.Single(filters, f => f.Contains("(proxyAddresses=smtp:anna.nowak@contoso.test)", StringComparison.Ordinal));
        Assert.All(Searches, s => Assert.Equal(77, s.PageSize));
        Assert.All(Searches, s => Assert.Equal(_session.Info.DefaultNamingContext, s.BaseDn));
    }

    [Fact]
    public async Task A_confidential_identifier_is_neither_searched_nor_read()
    {
        var fake = FakeSchema.Create();
        var schema = new SchemaCatalog(
            [.. fake.Attributes.Select(a => a.LdapName == Attr.EmployeeId ? a with { IsConfidential = true } : a)], fake.Classes);
        var builder = new FakeDirectoryBuilder(schema: schema);
        builder.AddSampleCompany();
        var session = builder.Build();
        session.SetValues($"CN=Jan Kowalski,OU=IT,OU=Pracownicy,OU=Firma,{builder.DomainDn}", Attr.EmployeeId, "1001");

        var results = await LookupAsync(["1001", "jan.kowalski"], reader: session);

        Assert.Equal([ListLookupStatus.NotFound, ListLookupStatus.Found], results.Select(r => r.Status));
        Assert.Null(results[1].Matches[0].Item.EmployeeId);
        Assert.All(session.Operations.Where(o => o.Search is not null), o => Assert.DoesNotContain("employeeID", o.Search!.Filter, StringComparison.Ordinal));
        Assert.All(session.Operations.Where(o => o.Search is not null), o => Assert.DoesNotContain(Attr.EmployeeId, o.Search!.Attributes));
        Assert.Equal(["employeeID"], ListLookup.ConfidentialAttributes(schema));

        // With nothing left to search, an entry is not checked: it gets no result.
        Assert.Empty(await LookupAsync(["1001"], Of(ListContent.EmployeeId), session));
    }

    [Fact]
    public async Task Many_entries_are_read_in_batches_in_their_order()
    {
        var texts = Enumerable.Range(0, 120).Select(i => i == 60 ? "jan.kowalski" : $"nikt{i}").ToArray();

        var batches = await ListLookup.ReadAsync(_session, Entries(texts), new ListLookupOptions(), Token).ToListAsync(Token);

        Assert.Equal([50, 50, 20], batches.Select(b => b.Count));
        Assert.Equal(texts, batches.SelectMany(b => b).Select(r => r.Entry.Value));
        Assert.Equal(ListLookupStatus.Found, batches[1][10].Status);
    }

    [Fact]
    public async Task At_most_fifty_candidates_with_the_total()
    {
        for (var i = 0; i < 55; i++)
        {
            _builder.AddContact("Adam", $"Kopia{i:D2}", _company.SalesOu, new Dictionary<string, object?> { [Attr.DisplayName] = "Adam Kopia" });
        }

        var result = await OneAsync("Adam Kopia");

        Assert.Equal(ListLookupStatus.Ambiguous, result.Status);
        Assert.Equal(55, result.TotalCount);
        Assert.Equal(ListLookup.MaxCandidates, result.Matches.Count);
        Assert.Equal(50, result.Matches.Select(m => m.Item.Id).Distinct().Count());
    }

    [Fact]
    public async Task Cancellation_keeps_the_finished_batches()
    {
        var entries = Entries([.. Enumerable.Range(0, 120).Select(i => $"nikt{i}")]);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var finished = new List<ListLookupResult>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var batch in ListLookup.ReadAsync(_session, entries, new ListLookupOptions(), stop.Token))
            {
                finished.AddRange(batch);
                await stop.CancelAsync();
            }
        });

        Assert.Equal(50, finished.Count);
    }

    [Fact]
    public async Task A_looser_server_match_is_asked_again_one_by_one()
    {
        var anna = _builder.AddUser("Anna", "Nowak-Kowalska", _company.SalesOu);
        var loose = new LooseReader(_session, "Anna Nowak Kowalska", "Anna Nowak-Kowalska");

        var results = await LookupAsync(["jan.kowalski", "Anna Nowak Kowalska"], reader: loose);

        Assert.Equal([ListLookupStatus.Found, ListLookupStatus.Found], results.Select(r => r.Status));
        var match = Assert.Single(results[1].Matches);
        Assert.Equal(anna, match.Item.DistinguishedName);
        Assert.Equal(["displayName", "name"], match.Attributes);

        // Only the unmatched entry is asked again, one value at a time.
        Assert.DoesNotContain(loose.Filters.Skip(2), f => f.Contains("jan.kowalski", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unclaimed_object_that_belongs_to_nobody_changes_nothing()
    {
        // The first search also returns an object nobody asked for; asked one by one, the server finds nothing.
        var strays = new LooseReader(_session, "-", "-") { Extra = _company.GrazynaDabrowska };

        var results = await LookupAsync(["nikt", "anna.nowak"], reader: strays);

        Assert.All(results, r => Assert.Equal(ListLookupStatus.NotFound, r.Status));
        Assert.True(strays.Filters.Count > 2);
    }

    [Fact]
    public async Task Bad_options_are_refused_before_any_search()
    {
        Assert.Throws<ArgumentException>(() => ListLookup.ReadAsync(_session, [], new ListLookupOptions { Types = ExtractionObjectTypes.None }, Token));
        Assert.Throws<ArgumentException>(() => ListLookup.ReadAsync(_session, [], new ListLookupOptions { Content = (ListContent)99 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => ListLookup.ReadAsync(_session, [], new ListLookupOptions { PageSize = 0 }, Token));
        Assert.Empty(await ListLookup.ReadAsync(_session, [], new ListLookupOptions(), Token).ToListAsync(Token));
    }

    [Fact]
    public async Task Results_print_kinds_and_counts_only()
    {
        var result = await OneAsync("jan.kowalski");

        foreach (var text in new[] { result.ToString(), result.Matches[0].ToString(), result.Matches[0].Item.ToString(), result.Entry.ToString() })
        {
            Assert.DoesNotContain("kowalski", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>A server that compares one value more loosely than the program: the search is made for another one.</summary>
    private sealed class LooseReader(IDirectoryReader inner, string asked, string stored) : IDirectoryReader
    {
        public List<string> Filters { get; } = [];

        /// <summary>An object the first search returns although nobody asked for it.</summary>
        public string? Extra { get; init; }

        public SessionInfo Info => inner.Info;

        public ISchemaCatalog Schema => inner.Schema;

        public async IAsyncEnumerable<DirectoryObject> SearchAsync(DirectorySearch search, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var first = Filters.Count == 0;
            Filters.Add(search.Filter);
            var sent = search with { Filter = search.Filter.Replace($"={asked})", $"={stored})", StringComparison.Ordinal) };
            await foreach (var found in inner.SearchAsync(sent, cancellationToken))
            {
                yield return found;
            }

            if (first && Extra is not null && await inner.GetAsync(Extra, search.Attributes, cancellationToken) is { } extra)
            {
                yield return extra;
            }
        }

        public Task<DirectoryObject?> GetAsync(string distinguishedName, IReadOnlyList<string> attributes, CancellationToken cancellationToken) =>
            inner.GetAsync(distinguishedName, attributes, cancellationToken);

        public IAsyncEnumerable<string> GetAllValuesAsync(string distinguishedName, string attribute, CancellationToken cancellationToken) =>
            inner.GetAllValuesAsync(distinguishedName, attribute, cancellationToken);
    }
}
