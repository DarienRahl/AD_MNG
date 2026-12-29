using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Sheets;
using AdMng.Testing;

namespace AdMng.Core.Tests.Sheets;

/// <summary>Reading the rows (docs/dev/p3-sheet-editor.md 4).</summary>
public class SheetReaderTests
{
    private readonly SheetFixture _f = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SampleCompany Sample => _f.Sample;

    private List<FakeOperation> Searches => [.. _f.Session.Operations.Where(o => o.Kind == FakeOperationKind.Search)];

    [Fact]
    public async Task Read_GivesUsersComputersGroupsAndContacts_InTheOrderOfTheList()
    {
        var contact = _f.Builder.AddContact("Zofia", "Zając", Sample.ItOu);
        string[] dns = [Sample.GroupIt, Sample.ItOu, Sample.Computer1, contact, Sample.JanKowalski, Sample.JanKowalski.ToUpperInvariant()];

        var rows = await _f.ReadAsync(dns, "displayName", "title");

        Assert.Equal(["GG_IT", "WAW-PC001", "Zofia Zając", "Jan Kowalski"], rows.Select(r => r.Name));
        Assert.Equal(
            [_f.GuidOf(Sample.GroupIt), _f.GuidOf(Sample.Computer1), _f.GuidOf(contact), _f.GuidOf(Sample.JanKowalski)],
            rows.Select(r => r.ObjectGuid));
        var jan = rows[3];
        Assert.Equal(["Administrator systemów"], jan.GetValues("title"));
        Assert.Equal(["Jan Kowalski"], jan.GetValues("DisplayName"));
        Assert.Contains("user", jan.ObjectClasses);
        Assert.Empty(rows[1].GetValues("title"));
        Assert.True(rows[1].WasRead("title"));
        Assert.False(rows[1].WasRead("department"));
    }

    [Fact]
    public async Task Read_AsksForTheIdentityAndTheColumnsOnly()
    {
        await _f.ReadAsync([Sample.JanKowalski], "title", "mail");

        var search = Assert.Single(Searches);
        Assert.Equal(["objectGUID", "objectClass", "name", "title", "mail"], search.Attributes);
    }

    [Fact]
    public async Task Read_SearchesInBatchesOfAHundredNames()
    {
        var users = Enumerable.Range(0, 120).Select(i => _f.Builder.AddUser("Ewa", $"Nowak{i:D3}", Sample.ItOu)).ToList();
        _f.Session.ClearOperations();

        var rows = await _f.ReadAsync(users, "title");

        Assert.Equal(120, rows.Count);
        Assert.Equal(2, Searches.Count);
        Assert.Equal(users.Select(u => _f.GuidOf(u)), rows.Select(r => r.ObjectGuid));
    }

    [Fact]
    public async Task Read_TakesTheFirstFiveThousandNamesOnly()
    {
        var names = Enumerable.Range(0, SheetAttributes.MaxRows)
            .Select(i => $"CN=Brak {i},{Sample.ItOu}")
            .Append(Sample.JanKowalski);
        _f.Session.ClearOperations();

        var rows = await _f.ReadAsync(names, "title");

        Assert.Empty(rows);
        Assert.Equal(SheetAttributes.MaxRows / 100, Searches.Count);
    }

    [Theory]
    [InlineData("unicodePwd")]
    [InlineData("ms-Mcs-AdmPwd")]
    [InlineData(FakeSchema.CsnSecret)]
    [InlineData("member")]
    [InlineData("*")]
    public async Task Read_RefusesAnAttributeThatIsNoColumn_BeforeAnySearch(string attribute)
    {
        _f.Session.ClearOperations();

        await Assert.ThrowsAsync<ArgumentException>(() => _f.ReadAsync([Sample.JanKowalski], "title", attribute));
        await Assert.ThrowsAsync<ArgumentException>(() => _f.ReadAgainAsync([_f.GuidOf(Sample.JanKowalski)], attribute));

        Assert.Empty(Searches);
    }

    [Fact]
    public async Task ReadAgain_FindsRenamedAndMovedObjects_AndLeavesDeletedOnesOut()
    {
        var jan = _f.GuidOf(Sample.JanKowalski);
        var lukasz = _f.GuidOf(Sample.LukaszWisniewski);
        var moved = await _f.Session.MoveAsync(Sample.JanKowalski, Sample.SalesOu, "CN=Jan Kowalski-Nowak", Ct);
        await _f.Session.DeleteAsync(Sample.LukaszWisniewski, subtree: false, Ct);

        var rows = await _f.ReadAgainAsync([lukasz, jan, jan], "title");

        var row = Assert.Single(rows);
        Assert.Equal(jan, row.ObjectGuid);
        Assert.Equal(moved, row.DistinguishedName);
        Assert.Equal("Jan Kowalski-Nowak", row.Name);
        Assert.Equal(["Administrator systemów"], row.GetValues("title"));
    }

    [Fact]
    public async Task ReadAgain_SearchesByGuidInBatchesOfFifty_InTheOrderOfTheIds()
    {
        var users = Enumerable.Range(0, 60).Select(i => _f.Builder.AddUser("Ewa", $"Nowak{i:D3}", Sample.ItOu)).ToList();
        var ids = users.Select(u => _f.GuidOf(u)).Reverse().ToList();
        _f.Session.ClearOperations();

        var rows = await _f.ReadAgainAsync(ids, "title");

        Assert.Equal(ids, rows.Select(r => r.ObjectGuid));
        Assert.Equal(2, Searches.Count);
        Assert.Contains(LdapFilter.EqualGuid(Attr.ObjectGuid, ids[0]), Searches[0].Search!.Filter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStoppedRead_Throws_InsteadOfEndingWithHalfAList()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _f.Session.BeforeOperation = _ => stop.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in SheetReader.ReadAsync(_f.Session, [Sample.JanKowalski], ["title"], stop.Token))
            {
            }
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in SheetReader.ReadAgainAsync(_f.Session, [Guid.NewGuid()], ["title"], stop.Token))
            {
            }
        });
    }

    [Fact]
    public async Task AFailedRead_Throws()
    {
        _f.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.ServerUnavailable);

        await Assert.ThrowsAsync<DirectoryException>(() => _f.ReadAsync([Sample.JanKowalski], "title"));
    }

    [Fact]
    public async Task TheRowsNameNoValue()
    {
        var row = Assert.Single(await _f.ReadAsync([Sample.JanKowalski], "title"));

        Assert.Equal("SheetObject(1 attributes)", row.ToString());
    }
}
