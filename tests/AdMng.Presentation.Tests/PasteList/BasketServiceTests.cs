using System.Net;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.PasteList;
using AdMng.Presentation.Changes;
using AdMng.Presentation.PasteList;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.PasteList;

public sealed class BasketServiceTests
{
    private static CancellationToken Token => PasteListTestBed.Token;

    private static IEnumerable<string> Dns(BasketService basket) => basket.Items.Select(i => i.DistinguishedName);

    private static DirectoryChange Moved(string from, string to) => new(DirectoryChangeKind.Moved, from, to);

    [Fact]
    public async Task AddAsync_ReadsByDn_RefusesOtherKinds_AndCountsWhatIsMissing()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        var contact = bed.Harness.Builder.AddContact("Anna", "Zielińska");
        var changed = 0;
        bed.Basket.Changed += (_, _) => changed++;

        var result = await bed.Basket.AddAsync(
            [bed.Jan, bed.Company.Computer1, bed.Company.GroupIt, contact, bed.Company.ItOu, "CN=Nikt,DC=contoso,DC=test", bed.Jan], Token);

        Assert.Equal(new BasketAddResult(4, 0, 1, 0), result.Result);
        Assert.Equal(1, result.Missing);
        Assert.Equal([bed.Jan, bed.Company.Computer1, bed.Company.GroupIt, contact], Dns(bed.Basket));
        Assert.Equal(1, changed);
        Assert.True(bed.Basket.Contains(bed.Basket.Items[0].Id));
    }

    [Fact]
    public async Task ChangesOfTheWindow_AreFollowed_AlsoBelowAMovedContainer()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.AddToBasketAsync(bed.Jan, bed.Lukasz, bed.Company.MalgorzataWojcik);
        var changed = 0;
        bed.Basket.Changed += (_, _) => changed++;
        var newOu = $"OU=Informatyka,{bed.Company.EmployeesOu}";

        bed.Harness.Changes.Publish([Moved(bed.Company.ItOu, newOu), new(DirectoryChangeKind.Deleted, bed.Company.AccountingOu)]);

        Assert.Equal([$"CN=Jan Kowalski,{newOu}", $"CN=Łukasz Wiśniewski,{newOu}"], Dns(bed.Basket));
        Assert.Equal(1, changed);

        // A rename gives the object its new name; a change of another object changes nothing.
        bed.Harness.Changes.Publish([Moved($"CN=Jan Kowalski,{newOu}", $"CN=Jan Nowak,{newOu}")]);
        bed.Harness.Changes.Publish([new(DirectoryChangeKind.Modified, $"CN=Jan Nowak,{newOu}"), new(DirectoryChangeKind.Deleted, bed.Company.SalesOu)]);

        Assert.Equal("Jan Nowak", bed.Basket.Items[0].Name);
        Assert.Equal(2, changed);
    }

    [Fact]
    public async Task TheBasket_IsKeptOnAnotherDomainController_AndClearedOnDisconnect()
    {
        using var bed = await PasteListTestBed.CreateAsync(onDomainController: true);
        await bed.AddToBasketAsync(bed.Jan);
        var changed = 0;
        bed.Basket.Changed += (_, _) => changed++;

        await bed.Harness.Sessions.SwitchDomainControllerAsync("dc02.contoso.test", null, Token);

        Assert.Equal([bed.Jan], Dns(bed.Basket));
        Assert.Equal(0, changed);
        Assert.Equal([bed.Jan], (await bed.Basket.RefreshAsync(Token)).Items.Select(i => i.DistinguishedName));

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.Empty(bed.Basket.Items);
        Assert.Equal(1, changed);
        Assert.Equal(default, bed.Basket.Add([new BasketItem { Id = Guid.NewGuid(), DistinguishedName = bed.Jan, Kind = Core.Model.ObjectKind.User, Name = "Jan" }]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => bed.Basket.AddAsync([bed.Jan], Token));
    }

    [Theory]
    [InlineData("DC=fabrikam,DC=test", null)]
    [InlineData(null, "CONTOSO\\inny.operator")]
    public async Task AnotherDomain_OrAnotherIdentity_ClearsTheBasket(string? namingContext, string? identity)
    {
        using var bed = await PasteListTestBed.CreateAsync(onDomainController: true);
        await bed.AddToBasketAsync(bed.Jan);
        bed.Harness.NextSession = new FakeDomainControllerSession(
            bed.Session,
            "dc02.contoso.test",
            i => i with { DefaultNamingContext = namingContext ?? i.DefaultNamingContext, BoundIdentity = identity ?? i.BoundIdentity });

        await bed.Harness.Sessions.ConnectAsync(new ConnectionOptions { Domain = "contoso.test" }, (NetworkCredential?)null, Token);

        Assert.Empty(bed.Basket.Items);
    }

    [Fact]
    public async Task Refresh_TakesCurrentData_AndRemovesWhatIsGone()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.AddToBasketAsync(bed.Jan, bed.Lukasz, bed.Company.MalgorzataWojcik);
        var changed = 0;
        bed.Basket.Changed += (_, _) => changed++;

        // Nothing changed: no event.
        var same = await bed.Basket.RefreshAsync(Token);
        Assert.Equal((3, 0, 0), (same.Items.Count, same.Gone, changed));

        // Changed elsewhere: no notification reaches the window.
        var moved = await bed.Session.MoveAsync(bed.Jan, bed.Company.SalesOu, null, Token);
        await bed.Session.DeleteAsync(bed.Lukasz, subtree: false, Token);
        bed.Session.SetValues(bed.Company.MalgorzataWojcik, Attr.Department, "Zarząd");

        var outcome = await bed.Basket.RefreshAsync(Token);

        Assert.Equal(1, outcome.Gone);
        Assert.Equal([moved, bed.Company.MalgorzataWojcik], outcome.Items.Select(i => i.DistinguishedName));
        Assert.Equal("Zarząd", outcome.Items[1].Department);
        Assert.Equal(outcome.Items, bed.Basket.Items);
        Assert.Equal(1, changed);
    }

    [Fact]
    public async Task Refresh_OfAnEmptyBasket_SearchesNothing()
    {
        using var bed = await PasteListTestBed.CreateAsync();

        var outcome = await bed.Basket.RefreshAsync(Token);

        Assert.Empty(outcome.Items);
        Assert.Empty(bed.Session.Operations);
    }

    [Fact]
    public async Task AChangeOfTheWindowDuringARead_MakesItReadAgain()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.AddToBasketAsync(bed.Jan);
        bed.Session.ClearOperations();
        var moved = $"CN=Jan Kowalski,{bed.Company.SalesOu}";
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.HoldSearch(1, reached, release);

        var refresh = bed.Basket.RefreshAsync(Token);
        await reached.Task.WaitAsync(Token);
        bed.Harness.Changes.Publish([Moved(bed.Jan, moved)]);
        release.SetResult();
        await refresh;

        // The first answer may be older than the move: it is not applied, the objects are read a second time.
        Assert.Equal(2, bed.Session.Operations.Count(o => o.Kind == FakeOperationKind.Search));
    }

    [Fact]
    public async Task Refresh_ThrowsWhenTheSessionEndedMeanwhile_AndAFailedSearchKeepsTheBasket()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.AddToBasketAsync(bed.Jan);

        bed.FailSearches();
        await Assert.ThrowsAsync<DirectoryException>(() => bed.Basket.RefreshAsync(Token));
        Assert.Single(bed.Basket.Items);
        bed.Session.BeforeOperation = null;

        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.HoldSearch(1, reached, release);
        var refresh = bed.Basket.RefreshAsync(Token);
        await reached.Task.WaitAsync(Token);
        await bed.Harness.Sessions.DisconnectAsync();
        release.SetResult();

        await Assert.ThrowsAnyAsync<Exception>(() => refresh);
        Assert.Empty(bed.Basket.Items);
    }

    [Fact]
    public async Task Dispose_UnsubscribesAndForgets()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.AddToBasketAsync(bed.Jan);
        var changed = 0;
        bed.Basket.Changed += (_, _) => changed++;

        bed.Basket.Dispose();
        bed.Basket.Dispose();
        bed.Harness.Changes.Publish([new(DirectoryChangeKind.Deleted, bed.Jan)]);
        await bed.Harness.Sessions.DisconnectAsync();

        Assert.Equal(0, changed);
        Assert.Equal(0, bed.Basket.Count);
        Assert.Throws<ObjectDisposedException>(() => bed.Basket.Add([]));
    }

    [Fact]
    public async Task ToString_ShowsNoValue()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.AddToBasketAsync(bed.Jan);

        var texts = new[]
        {
            bed.Basket.ToString(),
            (await bed.Basket.RefreshAsync(Token)).ToString(),
        };

        Assert.All(texts, t => Assert.DoesNotContain("Kowalski", t, StringComparison.OrdinalIgnoreCase));
    }
}
