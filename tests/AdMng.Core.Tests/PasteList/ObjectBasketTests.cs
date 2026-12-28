using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Testing;

namespace AdMng.Core.Tests.PasteList;

public sealed class ObjectBasketTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly FakeDirectorySession _session;

    public ObjectBasketTests()
    {
        _company = _builder.AddSampleCompany();
        _session = _builder.Build();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ObjectBasket> BasketOfAsync(params string[] dns)
    {
        var basket = new ObjectBasket();
        basket.Add((await BasketReader.ReadByDnAsync(_session, dns, Token)).Items);
        return basket;
    }

    private static string[] Dns(ObjectBasket basket) => [.. basket.Items.Select(i => i.DistinguishedName)];

    private static BasketItem Item(int number, ObjectKind kind = ObjectKind.User) => new()
    {
        Id = new Guid(number, 1, 2, [0, 0, 0, 0, 0, 0, 0, 0]),
        DistinguishedName = $"CN=Osoba {number},OU=IT,DC=contoso,DC=test",
        Kind = kind,
        Name = $"Osoba {number}",
    };

    [Fact]
    public void Unique_by_guid_in_the_order_added()
    {
        var basket = new ObjectBasket();

        var first = basket.Add([Item(1), Item(2)]);
        var second = basket.Add([Item(3), Item(1) with { Mail = "osoba1@contoso.test" }]);

        Assert.Equal(new BasketAddResult(2, 0, 0, 0), first);
        Assert.Equal(new BasketAddResult(1, 1, 0, 0), second);
        Assert.Equal(["Osoba 1", "Osoba 2", "Osoba 3"], basket.Items.Select(i => i.Name));
        Assert.Equal("osoba1@contoso.test", basket.Items[0].Mail);
        Assert.True(basket.Contains(Item(3).Id));
    }

    [Fact]
    public void Only_users_computers_groups_and_contacts_are_taken()
    {
        var basket = new ObjectBasket();

        var result = basket.Add(
        [
            Item(1, ObjectKind.User), Item(2, ObjectKind.InetOrgPerson), Item(3, ObjectKind.Computer), Item(4, ObjectKind.Group),
            Item(5, ObjectKind.Contact), Item(6, ObjectKind.GroupManagedServiceAccount), Item(7, ObjectKind.OrganizationalUnit),
            Item(8, ObjectKind.Container), Item(9, ObjectKind.Unknown),
        ]);

        Assert.Equal(6, result.Added);
        Assert.Equal(3, result.Refused);
        Assert.Equal(ExtractionObjectTypes.Computers, basket.Items[5].ObjectType);
    }

    [Fact]
    public void Items_beyond_the_limit_are_counted()
    {
        var basket = new ObjectBasket();

        var result = basket.Add(Enumerable.Range(0, ObjectBasket.MaxItems + 3).Select(i => Item(i)));
        var again = basket.Add([Item(0), Item(ObjectBasket.MaxItems + 1)]);

        Assert.Equal(ObjectBasket.MaxItems, basket.Count);
        Assert.Equal(3, result.Full);
        Assert.Equal(new BasketAddResult(0, 1, 0, 1), again);
    }

    [Fact]
    public void Remove_and_clear()
    {
        var basket = new ObjectBasket();
        basket.Add([Item(1), Item(2), Item(3)]);
        var before = basket.Items;

        Assert.Equal(1, basket.Remove([Item(2).Id, Guid.NewGuid()]));
        Assert.Equal(["Osoba 1", "Osoba 3"], basket.Items.Select(i => i.Name));
        Assert.Equal(3, before.Count);
        Assert.False(basket.Contains(Item(2).Id));
        Assert.Equal(1, basket.Add([Item(3)]).AlreadyThere);

        basket.Clear();

        Assert.Equal(0, basket.Count);
        Assert.Empty(basket.Items);
    }

    [Fact]
    public async Task A_deleted_container_takes_what_is_below_it()
    {
        var basket = await BasketOfAsync(_company.JanKowalski, _company.PawelLewandowski, _company.LukaszWisniewski);

        Assert.Equal(0, basket.RemoveDn("CN=Nikt,DC=contoso,DC=test"));
        Assert.Equal(1, basket.RemoveDn(_company.PawelLewandowski.ToUpperInvariant()));
        Assert.Equal(2, basket.RemoveDn(_company.ItOu));
        Assert.Equal(0, basket.Count);
    }

    [Fact]
    public async Task A_moved_or_renamed_object_gets_its_new_dn()
    {
        var basket = await BasketOfAsync(_company.JanKowalski, _company.PawelLewandowski);
        var renamed = $"CN=Jan Nowak,{_company.SalesOu}";

        Assert.Equal(1, basket.MoveDn(_company.JanKowalski, renamed));

        Assert.Equal([renamed, _company.PawelLewandowski], Dns(basket));
        Assert.Equal("Jan Nowak", basket.Items[0].Name);
    }

    [Fact]
    public async Task A_moved_parent_moves_everything_below_it()
    {
        var basket = await BasketOfAsync(_company.JanKowalski, _company.PawelLewandowski, _company.LukaszWisniewski);
        var newOu = $"OU=Informatyka,{_company.CompanyOu}";

        Assert.Equal(2, basket.MoveDn(_company.ItOu, newOu));

        Assert.Equal([$"CN=Jan Kowalski,{newOu}", _company.PawelLewandowski, $"CN=Łukasz Wiśniewski,{newOu}"], Dns(basket));
        Assert.Equal("Jan Kowalski", basket.Items[0].Name);
    }

    [Fact]
    public async Task Read_by_dn_keeps_the_order_and_counts_the_missing()
    {
        var read = await BasketReader.ReadByDnAsync(
            _session,
            [_company.PawelLewandowski, "CN=Nikt,OU=IT,DC=contoso,DC=test", _company.GroupIt, "not a dn", _company.JanKowalski, _company.ItOu, _company.JanKowalski],
            Token);

        Assert.Equal(3 + 1, read.Items.Count);
        Assert.Equal(2, read.Missing);
        Assert.Equal([_company.PawelLewandowski, _company.GroupIt, _company.JanKowalski, _company.ItOu], read.Items.Select(i => i.DistinguishedName));
        var basket = new ObjectBasket();
        Assert.Equal(1, basket.Add(read.Items).Refused);
        Assert.Equal(3, basket.Count);
    }

    [Fact]
    public async Task A_refresh_takes_over_moves_and_drops_the_gone()
    {
        var basket = await BasketOfAsync(_company.JanKowalski, _company.PawelLewandowski, _company.LukaszWisniewski, _company.GroupIt);
        var moved = await _session.MoveAsync(_company.JanKowalski, _company.SalesOu, null, Token);
        await _session.DeleteAsync(_company.PawelLewandowski, subtree: false, Token);
        _session.SetValues(_company.LukaszWisniewski, Attr.Department, "Sprzedaż");
        _session.ClearOperations();

        var refresh = await BasketReader.RefreshAsync(_session, basket.Items, Token);

        Assert.Single(refresh.Gone);
        Assert.Equal(1, basket.Apply(refresh));
        Assert.Equal([moved, _company.LukaszWisniewski, _company.GroupIt], Dns(basket));
        Assert.Equal("Sprzedaż", basket.Items[1].Department);
        var search = Assert.Single(_session.Operations, o => o.Kind == FakeOperationKind.Search).Search!;
        Assert.Contains("(objectGUID=", search.Filter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refresh_reads_fifty_per_search()
    {
        var items = Enumerable.Range(0, 120).Select(i => Item(i)).ToList();

        var refresh = await BasketReader.RefreshAsync(_session, items, Token);

        Assert.Equal(120, refresh.Gone.Count);
        Assert.Equal(3, _session.Operations.Count(o => o.Kind == FakeOperationKind.Search));
    }

    [Fact]
    public async Task A_failed_refresh_removes_nothing()
    {
        var basket = await BasketOfAsync(_company.JanKowalski);
        _session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.ServerUnavailable);

        await Assert.ThrowsAsync<DirectoryException>(() => BasketReader.RefreshAsync(_session, basket.Items, Token));

        Assert.Equal(1, basket.Count);
    }

    [Fact]
    public async Task Everything_prints_counts_only()
    {
        var basket = await BasketOfAsync(_company.JanKowalski);
        var read = await BasketReader.ReadByDnAsync(_session, [_company.JanKowalski], Token);
        var refresh = await BasketReader.RefreshAsync(_session, basket.Items, Token);

        foreach (var text in new[] { basket.ToString(), basket.Items[0].ToString(), read.ToString(), refresh.ToString() })
        {
            Assert.DoesNotContain("Kowalski", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
