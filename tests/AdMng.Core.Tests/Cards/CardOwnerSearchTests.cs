using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Tests.Batch;
using AdMng.Testing;

namespace AdMng.Core.Tests.Cards;

/// <summary>
/// <em>Find card owner</em> against the fake directory (design note docs/dev/phase3-card-lookup.md L5–L7, L14): one
/// server-side search of candidate forms, the check of what the DC returned, and the thorough read of every stored value.
/// </summary>
public class CardOwnerSearchTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (FakeDirectoryBuilder Builder, SampleCompany Company) Directory()
    {
        var builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(cards: true, cardAttributes: true));
        var company = builder.AddSampleCompany();
        builder.Session.ClearOperations();
        return (builder, company);
    }

    private static CardOwnerSearchRequest Request(string line, params string[] attributes) =>
        new(CardLookupQuery.Parse(line, CardInputFormat.Default), attributes.Length == 0 ? [Attr.SerialNumber] : attributes);

    private static IDirectoryReader ReadOnly(FakeDirectorySession session) => ReadOnlyDirectoryReader.Of(session);

    [Fact]
    public async Task OneOwner_IsFound_WithTheStoredValue_TheAttribute_AndTheReading()
    {
        var (builder, company) = Directory();
        builder.Session.SetValues(company.JanKowalski, Attr.SerialNumber, "04a1b2c3");

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3"), Ct);

        var owner = Assert.Single(result.Owners);
        Assert.Equal("Jan Kowalski", owner.Name);
        Assert.Equal(company.JanKowalski, owner.DistinguishedName);
        Assert.Equal("jan.kowalski", owner.Entry.GetString(Attr.SamAccountName));
        Assert.Equal("IT", owner.Entry.GetString(Attr.Department));
        var match = Assert.Single(owner.Matches);
        Assert.Equal((Attr.SerialNumber, "04a1b2c3", "hex", CardInputEncoding.Hex), (match.Attribute, match.StoredValue, match.Reading, match.Number!.Encoding));
        Assert.True(owner.IsConfirmed);
        Assert.False(result.LimitReached);
        Assert.False(result.Thorough);
        Assert.Equal(25, result.FormCount);
        Assert.Equal(
            [new CardSearchedAttribute(Attr.SerialNumber, CardAttributeKind.Text, CardSearchState.Searched, 25)],
            result.Attributes);
    }

    [Fact]
    public async Task TheSearch_IsOnePagedSubtreeSearchOfPersons_BuiltWithLdapFilter_WithoutPhotos()
    {
        var (builder, _) = Directory();

        await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3"), Ct);

        var search = Assert.Single(builder.Session.Operations).Search!;
        Assert.Equal(builder.DomainDn, search.BaseDn);
        Assert.Equal(SearchScope.Subtree, search.Scope);
        Assert.Equal(CardOwnerSearch.DefaultSizeLimit, search.SizeLimit);
        Assert.Equal(20, CardOwnerSearch.DefaultSizeLimit);
        var candidates = CardLookupCandidates.For(CardLookupQuery.Parse("04A1B2C3", CardInputFormat.Default), CardOutputFormat.Default);
        var serial = builder.Session.Schema.FindAttribute(Attr.SerialNumber)!;
        Assert.Equal(CardOwnerSearch.FilterFor([(Attr.SerialNumber, candidates.ValuesFor(serial))]), search.Filter);
        Assert.StartsWith("(&(objectCategory=person)(|(serialNumber=04A1B2C3)(serialNumber=04:A1:B2:C3)", search.Filter, StringComparison.Ordinal);
        Assert.Equal(
            LdapFilter.And(LdapFilter.Equal(Attr.ObjectCategory, "person"), LdapFilter.Or(candidates.ValuesFor(serial).Select(v => LdapFilter.Equal(Attr.SerialNumber, v)))),
            search.Filter);
        foreach (var attribute in CardOwnerSearch.ResultAttributes.Append(Attr.SerialNumber))
        {
            Assert.Contains(attribute, search.Attributes);
        }

        Assert.DoesNotContain(Attr.ThumbnailPhoto, search.Attributes);
        Assert.Contains(Attr.UserAccountControl, CardOwnerSearch.ResultAttributes);
        Assert.Contains(Attr.EmployeeId, CardOwnerSearch.ResultAttributes);
    }

    [Fact]
    public void TheFilter_EscapesEveryValue()
    {
        Assert.Equal(
            "(&(objectCategory=person)(|(admngTestCsnText=a\\2ab)(serialNumber=\\28x\\29)))",
            CardOwnerSearch.FilterFor([("admngTestCsnText", ["a*b"]), (Attr.SerialNumber, ["(x)"])]));
    }

    [Fact]
    public async Task TwoOwners_InTwoAttributes_AreBothFound_SortedByName()
    {
        var (builder, company) = Directory();
        builder.Session.SetValues(company.MalgorzataWojcik, FakeSchema.CsnText, "3283263748");
        builder.Session.SetValues(company.JanKowalski, Attr.SerialNumber, "04A1B2C3");

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3", Attr.SerialNumber, FakeSchema.CsnText), Ct);

        Assert.Equal(["Jan Kowalski", "Małgorzata Wójcik"], result.Owners.Select(o => o.Name));
        var malgorzata = Assert.Single(result.Owners[1].Matches);
        Assert.Equal((FakeSchema.CsnText, "3283263748", "decimal-reversed"), (malgorzata.Attribute, malgorzata.StoredValue, malgorzata.Reading));
        Assert.Single(builder.Session.Operations);
        Assert.Contains($"({FakeSchema.CsnText}=3283263748)", builder.Session.Operations[0].Search!.Filter, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoOwner_IsAnEmptyResult_ThatSaysWhatWasSearched()
    {
        var (builder, company) = Directory();
        builder.Session.SetValues(company.JanKowalski, Attr.SerialNumber, "0A0B0C0D");

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3", Attr.SerialNumber, FakeSchema.CsnPrintable), Ct);

        Assert.Empty(result.Owners);
        Assert.False(result.NothingSearched);
        Assert.Equal([Attr.SerialNumber, FakeSchema.CsnPrintable], result.Attributes.Select(a => a.Name));
        Assert.All(result.Attributes, a => Assert.Equal(CardSearchState.Searched, a.State));
    }

    [Fact]
    public async Task AContact_IsFound_AComputer_IsNot()
    {
        var (builder, company) = Directory();
        var contact = builder.AddContact("Żaneta", "Gość", company.SalesOu, new Dictionary<string, object?> { [Attr.SerialNumber] = "04:A1:B2:C3" });
        builder.Session.SetValues(company.Computer1, Attr.SerialNumber, "04A1B2C3");

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3"), Ct);

        var owner = Assert.Single(result.Owners);
        Assert.Equal(contact, owner.DistinguishedName);
        Assert.Equal(ObjectKind.Contact, owner.Entry.Kind);
        Assert.Equal("Żaneta Gość", owner.Name);
    }

    [Fact]
    public async Task TheSizeLimit_StopsAt20_AndSaysSo()
    {
        var (builder, company) = Directory();
        for (var i = 0; i < 21; i++)
        {
            builder.AddUser("Łucja", $"Żółkiewska {i:D2}", company.SalesOu, new Dictionary<string, object?> { [Attr.SerialNumber] = "04A1B2C3" });
        }

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3"), Ct);

        Assert.Equal(20, result.Owners.Count);
        Assert.True(result.LimitReached);
    }

    [Fact]
    public async Task ACaseExactAttribute_HoldingLowerCaseHex_IsFound()
    {
        // The fake matches Printable and IA5 case-insensitively; a CaseExact attribute is its lever for case-exact matching
        // (AD and Samba match Printable and IA5 case-exactly too), so the lower-case forms must be sent.
        var (builder, company) = Directory();
        builder.Session.SetValues(company.PawelLewandowski, FakeSchema.CsnCaseExact, "04-a1-b2-c3");

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3", FakeSchema.CsnCaseExact), Ct);

        var match = Assert.Single(Assert.Single(result.Owners).Matches);
        Assert.Equal(("04-a1-b2-c3", "hex"), (match.StoredValue, match.Reading));
    }

    [Fact]
    public async Task AHitThroughTheOtherReading_NamesThatNumber()
    {
        // The line 77705923 is also the decimal of 04 A1 B2 C3: a hit through it carries the decimal number (L8 tones).
        var (builder, company) = Directory();
        builder.Session.SetValues(company.JanKowalski, Attr.SerialNumber, "04A1B2C3");

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("77705923"), Ct);

        var match = Assert.Single(Assert.Single(result.Owners).Matches);
        Assert.Equal(("hex", CardInputEncoding.Decimal), (match.Reading, match.Number!.Encoding));
    }

    [Fact]
    public async Task TheSettingsFixedWidth_IsSearched_ByTheQuickSearch()
    {
        var (builder, company) = Directory();
        builder.Session.SetValues(company.JanKowalski, FakeSchema.CsnText, "000077705923");
        var request = Request("04A1B2C3", FakeSchema.CsnText) with
        {
            StoredFormat = new CardOutputFormat { Encoding = CardOutputEncoding.Decimal, Padding = CardDecimalPadding.Fixed, FixedWidth = 12 },
        };

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), request, Ct);

        Assert.Equal(("000077705923", "decimal"), Assert.Single(Assert.Single(result.Owners).Matches) is var m ? (m.StoredValue, m.Reading) : default);
    }

    [Fact]
    public async Task TheThoroughRead_FindsAWidthTheQuickSearchLacks_AndReadsTheOwnersEntry()
    {
        var (builder, company) = Directory();
        builder.Session.SetValues(company.MalgorzataWojcik, FakeSchema.CsnText, "0000077705923");
        builder.Session.SetValues(company.JanKowalski, Attr.SerialNumber, "0BB2C3D4");
        var request = Request("04A1B2C3", Attr.SerialNumber, FakeSchema.CsnText);
        var reader = ReadOnly(builder.Session);

        var quick = await CardOwnerSearch.FindAsync(reader, request, Ct);
        Assert.Empty(quick.Owners);
        builder.Session.ClearOperations();
        var progress = new SynchronousProgress<CardStoredValuesProgress>();

        var thorough = await CardOwnerSearch.SearchEveryValueAsync(reader, request, progress, Ct);

        Assert.True(thorough.Thorough);
        var owner = Assert.Single(thorough.Owners);
        Assert.Equal("Małgorzata Wójcik", owner.Name);
        Assert.Equal("Księgowość", owner.Entry.GetString(Attr.Department));
        var match = Assert.Single(owner.Matches);
        Assert.Equal((FakeSchema.CsnText, "0000077705923", "decimal", CardInputEncoding.Hex), (match.Attribute, match.StoredValue, match.Reading, match.Number!.Encoding));

        // One presence read per searched attribute (D12's read), then the owner's entry.
        Assert.Equal(
            [CardHolderIndex.FilterFor(Attr.SerialNumber), CardHolderIndex.FilterFor(FakeSchema.CsnText)],
            builder.Session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!.Filter));
        var get = Assert.Single(builder.Session.Operations, o => o.Kind == FakeOperationKind.Get);
        Assert.Equal(company.MalgorzataWojcik, get.DistinguishedName);
        Assert.DoesNotContain(Attr.ThumbnailPhoto, get.Attributes);
        Assert.Equal([(Attr.SerialNumber, 1), (FakeSchema.CsnText, 1)], progress.Values.Select(p => (p.Attribute, p.Read)));
    }

    [Fact]
    public async Task Stop_CancelsTheThoroughRead()
    {
        var (builder, company) = Directory();
        builder.Session.SetValues(company.JanKowalski, Attr.SerialNumber, "0BB2C3D4");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        builder.Session.BeforeOperation = _ => stop.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CardOwnerSearch.SearchEveryValueAsync(ReadOnly(builder.Session), Request("04A1B2C3"), null, stop.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3"), stop.Token));
    }

    [Fact]
    public async Task AnAttributeNotInTheSchema_OrOfAnUnsupportedKind_IsNotSearched_AndNeverReplacedBySerialNumber()
    {
        var builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(cards: true));
        var company = builder.AddSampleCompany();
        builder.Session.SetValues(company.JanKowalski, Attr.SerialNumber, "04A1B2C3");
        builder.Session.ClearOperations();

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3", "uLLegPracCSN", Attr.CountryCode), Ct);
        var thorough = await CardOwnerSearch.SearchEveryValueAsync(ReadOnly(builder.Session), Request("04A1B2C3", "uLLegPracCSN"), null, Ct);

        Assert.True(result.NothingSearched);
        Assert.Empty(result.Owners);
        Assert.Equal(
            [("uLLegPracCSN", CardSearchState.NotInSchema), (Attr.CountryCode, CardSearchState.Unsupported)],
            result.Attributes.Select(a => (a.Name, a.State)));
        Assert.True(thorough.NothingSearched);
        Assert.Empty(builder.Session.Operations);
    }

    [Fact]
    public async Task AnAttributeTooShortForEveryForm_IsNotSearched()
    {
        var schema = FakeSchema.Create(cards: true, cardAttributes: true);
        var tiny = new SchemaCatalog(
            schema.Attributes.Select(a => a.LdapName == FakeSchema.CsnText ? a with { RangeUpper = 4 } : a),
            schema.Classes);
        var builder = new FakeDirectoryBuilder(schema: tiny);

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), Request("04A1B2C3", FakeSchema.CsnText), Ct);

        Assert.Equal(CardSearchState.NoForm, Assert.Single(result.Attributes).State);
        Assert.True(result.NothingSearched);
    }

    [Fact]
    public async Task AnEntryNoReadingConfirms_IsStillShown_WithTheReadingExact()
    {
        // A DC matching rule the readings do not model (here: full-width digits a Unicode-aware DC folds).
        var entry = new DirectoryObject("CN=Łucja Żółkiewska,OU=Kadry,DC=contoso,DC=test",
        [
            new AttributeValues(Attr.ObjectGuid, [Guid.NewGuid().ToByteArray()]),
            new AttributeValues(Attr.ObjectClass, ["top", "person", "organizationalPerson", "user"]),
            new AttributeValues(Attr.DisplayName, ["Łucja Żółkiewska"]),
            new AttributeValues(FakeSchema.CsnText, ["０４Ａ１Ｂ２Ｃ３"]),
        ]);
        var reader = new ScriptedReader(FakeSchema.Create(cards: true, cardAttributes: true), entry);

        var result = await CardOwnerSearch.FindAsync(reader, Request("04A1B2C3", FakeSchema.CsnText), Ct);

        var owner = Assert.Single(result.Owners);
        Assert.False(owner.IsConfirmed);
        var match = Assert.Single(owner.Matches);
        Assert.Equal((FakeSchema.CsnText, "０４Ａ１Ｂ２Ｃ３", CardOwnerSearch.ExactReading), (match.Attribute, match.StoredValue, match.Reading));
        Assert.Null(match.Number);
    }

    [Fact]
    public async Task TheAttributes_AreAtMostThree_EachOnce()
    {
        var (builder, _) = Directory();
        var reader = ReadOnly(builder.Session);

        var result = await CardOwnerSearch.FindAsync(reader, Request("04A1B2C3", Attr.SerialNumber, "SERIALNUMBER", FakeSchema.CsnText), Ct);

        Assert.Equal([Attr.SerialNumber, FakeSchema.CsnText], result.Attributes.Select(a => a.Name));
        await Assert.ThrowsAsync<ArgumentException>(() => CardOwnerSearch.FindAsync(
            reader, Request("04A1B2C3", Attr.SerialNumber, FakeSchema.CsnText, FakeSchema.CsnPrintable, FakeSchema.CsnDigits), Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => CardOwnerSearch.FindAsync(reader, Request("Karta 12"), Ct));
    }

    [Fact]
    public async Task NothingPrintsACardValue_AName_OrADn()
    {
        var (builder, company) = Directory();
        builder.Session.SetValues(company.JanKowalski, Attr.SerialNumber, "04A1B2C3");
        var request = Request("04A1B2C3");

        var result = await CardOwnerSearch.FindAsync(ReadOnly(builder.Session), request, Ct);

        var owner = Assert.Single(result.Owners);
        foreach (var text in new[] { request.ToString(), result.ToString(), owner.ToString(), owner.Matches[0].ToString() })
        {
            Assert.DoesNotContain("04A1", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Kowalski", text, StringComparison.Ordinal);
            Assert.DoesNotContain("DC=", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>A reader whose every search returns the given entries (what a DC with another matching rule would).</summary>
    private sealed class ScriptedReader(ISchemaCatalog schema, params DirectoryObject[] entries) : IDirectoryReader
    {
        public SessionInfo Info { get; } = FakeDirectorySession.CreateInfo(FakeDirectoryBuilder.DefaultDomain);

        public ISchemaCatalog Schema => schema;

        public async IAsyncEnumerable<DirectoryObject> SearchAsync(DirectorySearch search, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            foreach (var entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return entry;
            }
        }

        public Task<DirectoryObject?> GetAsync(string distinguishedName, IReadOnlyList<string> attributes, CancellationToken cancellationToken) =>
            Task.FromResult(entries.FirstOrDefault(e => e.DistinguishedName == distinguishedName));

        public IAsyncEnumerable<string> GetAllValuesAsync(string distinguishedName, string attribute, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
