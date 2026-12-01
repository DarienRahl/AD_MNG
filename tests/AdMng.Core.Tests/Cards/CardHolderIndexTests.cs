using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Tests.Batch;
using AdMng.Testing;

namespace AdMng.Core.Tests.Cards;

public class CardHolderIndexTests
{
    private static readonly CardUid Card = new(Convert.FromHexString("04A1B2C3"));
    private static readonly Guid Anna = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Jan = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CardHolderIndex IndexOf(params (Guid Guid, string Name, string[] Values)[] holders)
    {
        var index = new CardHolderIndex(Attr.SerialNumber);
        foreach (var (guid, name, values) in holders)
        {
            index.Add(new CardHolder(guid, $"CN={name},OU=Pracownicy,DC=contoso,DC=test", name, values));
        }

        return index;
    }

    [Theory]
    [InlineData("04a1b2c3", "hex")]
    [InlineData("04-A1-B2-C3", "hex")]
    [InlineData("4A1B2C3", "hex")]
    [InlineData("C3B2A104", "hex-reversed")]
    [InlineData("3283263748", "decimal-reversed")]
    [InlineData("0077705923", "decimal")]
    [InlineData("77705923", "decimal")]
    public void AStoredValue_IsFoundByTheScannedBytes_InAnyFormat(string stored, string reading)
    {
        var index = IndexOf((Anna, "Anna Nowak", [stored]));

        var match = Assert.Single(index.Find(Card));

        Assert.Equal(Anna, match.Holder.ObjectGuid);
        Assert.Equal("Anna Nowak", match.Holder.Name);
        Assert.Equal(stored, match.StoredValue);
        Assert.Equal(reading, match.Reading);
    }

    [Fact]
    public void ADroppedZeroOfAThreeByteValue_IsFound()
    {
        var index = IndexOf((Anna, "Anna Nowak", ["A1B2C3"]));

        var match = Assert.Single(index.Find(new CardUid(Convert.FromHexString("00A1B2C3"))));

        Assert.Equal("A1B2C3", match.StoredValue);
        Assert.Equal("hex", match.Reading);
    }

    [Theory]
    [InlineData("0A")]
    [InlineData("0A0B")]
    [InlineData("0A0B0C")]
    [InlineData("0A0B0C0D0E")]
    [InlineData("0A0B0C0D0E0F")]
    [InlineData("0A0B0C0D0E0F1A1B")]
    [InlineData("0A0B0C0D0E0F1A1B1C")]
    public void AUidOfAnotherLength_IsFoundByItsBytes_InTheDefaultFormat_AndWithoutLeadingZeros(string hex)
    {
        // "Accept other lengths" (D7): the index pads a stored hex value to 4, 7 or 10 bytes, so the scanned bytes are
        // looked up padded in the same way, and the program's own default-format value is found.
        var uid = new CardUid(Convert.FromHexString(hex));
        Assert.True(CardUidFormatter.TryFormat(uid, CardOutputFormat.Default, out var written));
        var trimmed = written.TrimStart('0');
        var index = IndexOf((Anna, "Anna Nowak", [written]), (Jan, "Jan Kowalski", [trimmed]));

        var matches = index.Find(uid);

        Assert.Equal([(Anna, written, "hex"), (Jan, trimmed, "hex")], matches.Select(m => (m.Holder.ObjectGuid, m.StoredValue, m.Reading)));
        Assert.Equal(CardUidKeyer.Instance.KeysOf(written).First().Key, CardUidKeyer.KeyOf(uid));
    }

    [Theory]
    [InlineData("04A1B2C3")]
    [InlineData("04526F1A2B3C80")]
    [InlineData("04526F1A2B3C80112233")]
    public void TheKeyOfAMifareUid_IsItsBytes(string hex)
    {
        Assert.Equal(hex, CardUidKeyer.KeyOf(new CardUid(Convert.FromHexString(hex))));
    }

    [Fact]
    public void TheAmbiguityExample_IsReportedWithItsStoredValueAndReading()
    {
        // 77 70 59 23 stored as hex "77705923" is also the decimal reading of 04 A1 B2 C3.
        var index = IndexOf((Anna, "Anna Nowak", ["77705923"]));

        var other = Assert.Single(index.Find(Card));
        var own = Assert.Single(index.Find(new CardUid(Convert.FromHexString("77705923"))));

        Assert.Equal(("77705923", "decimal"), (other.StoredValue, other.Reading));
        Assert.Equal(("77705923", "hex"), (own.StoredValue, own.Reading));
    }

    [Fact]
    public void ASelfHit_CarriesTheHoldersGuid_AndEveryHolderIsListed()
    {
        var index = IndexOf((Anna, "Anna Nowak", ["0A0B0C0D", "04A1B2C3"]), (Jan, "Jan Kowalski", ["3283263748"]));

        var matches = index.Find(Card);

        Assert.Equal(2, index.Count);
        Assert.Equal([Anna, Jan], matches.Select(m => m.Holder.ObjectGuid));
        Assert.Equal(["04A1B2C3", "3283263748"], matches.Select(m => m.StoredValue));
        Assert.Empty(index.Find(new CardUid(Convert.FromHexString("0BB2C3D4"))));
    }

    [Fact]
    public void FindValue_UsesEveryReadingOfTheValue_AndFindsEqualAsSentText()
    {
        var index = IndexOf((Anna, "Anna Nowak", ["04A1B2C3"]), (Jan, "Jan Kowalski", ["Karta-12 X"]));

        Assert.Equal(Anna, Assert.Single(index.FindValue("3283263748")).Holder.ObjectGuid);
        var text = Assert.Single(index.FindValue("karta 12x"));
        Assert.Equal((Jan, "Karta-12 X", "text"), (text.Holder.ObjectGuid, text.StoredValue, text.Reading));
    }

    [Fact]
    public void NothingPrintsAValue()
    {
        var holder = new CardHolder(Anna, "CN=Anna Nowak,DC=contoso,DC=test", "Anna Nowak", ["04A1B2C3"]);
        var match = new CardHolderMatch(holder, "04A1B2C3", "hex");

        Assert.DoesNotContain("04A1B2C3", holder.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Anna", holder.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("04A1B2C3", match.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadAsync_SearchesPersonsWithTheAttribute_OnceAndPaged_AndReadsNoComputer()
    {
        var builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(cards: true));
        var company = builder.AddSampleCompany();
        var session = builder.Session;
        session.SetValues(company.JanKowalski, Attr.SerialNumber, "04a1b2c3");
        session.SetValues(company.MalgorzataWojcik, Attr.SerialNumber, "3283263748", "0A0B0C0D");
        session.SetValues(company.Computer1, Attr.SerialNumber, "04A1B2C3");
        var contact = builder.AddContact("Żaneta", "Gość", company.SalesOu, new Dictionary<string, object?> { [Attr.SerialNumber] = "04:A1:B2:C3" });
        session.ClearOperations();
        var progress = new SynchronousProgress<int>();

        var index = await CardHolderIndex.ReadAsync(session, Attr.SerialNumber, progress, Ct);

        var search = Assert.Single(session.Operations).Search!;
        Assert.Equal(session.Info.DefaultNamingContext, search.BaseDn);
        Assert.Equal(SearchScope.Subtree, search.Scope);
        Assert.Equal("(&(objectCategory=person)(serialNumber=*))", search.Filter);
        Assert.True(search.PageSize > 0);
        Assert.Contains(Attr.ObjectGuid, search.Attributes);
        Assert.Contains(Attr.SerialNumber, search.Attributes);
        Assert.Equal(3, index.Count);
        var matches = index.Find(Card);
        Assert.Equal(
            new[] { company.JanKowalski, company.MalgorzataWojcik, contact }.Order(StringComparer.Ordinal),
            matches.Select(m => m.Holder.DistinguishedName).Order(StringComparer.Ordinal));
        Assert.Equal("Małgorzata Wójcik", Assert.Single(matches, m => m.Holder.DistinguishedName == company.MalgorzataWojcik).Holder.Name);
        Assert.DoesNotContain(matches, m => m.Holder.DistinguishedName == company.Computer1);
        Assert.Equal(3, progress.Values[^1]);
    }

    [Fact]
    public async Task ReadAsync_ReportsEachCountOnce_WhenTheHoldersFillTheLastStep()
    {
        var builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(cards: true));
        var company = builder.AddSampleCompany();
        for (var i = 0; i < 100; i++)
        {
            builder.AddUser("Łucja", $"Żak {i}", company.SalesOu, new Dictionary<string, object?> { [Attr.SerialNumber] = $"{i:X8}" });
        }

        var progress = new SynchronousProgress<int>();

        var index = await CardHolderIndex.ReadAsync(builder.Session, Attr.SerialNumber, progress, Ct);

        Assert.Equal(100, index.Count);
        Assert.Equal([100], progress.Values);
    }

    [Fact]
    public void TheFilter_IsBuiltWithLdapFilter()
    {
        Assert.Equal("(&(objectCategory=person)(employeeID=*))", CardHolderIndex.FilterFor(Attr.EmployeeId));
    }
}
