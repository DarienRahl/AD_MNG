using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Directory.IntegrationTests.Infrastructure;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// <em>Find card owner</em> against the Samba lab (docs/dev/phase3-card-lookup.md, unit 1): card values written raw into
/// the lab's custom card attributes (<c>tools/testlab/add-card-schema.sh</c>) are found by the quick search and the thorough
/// read, how Samba matches each syntax is recorded, and the lookup time is reported. Card values are random per run, so
/// leftovers of other runs never match.
/// </summary>
/// <remarks>
/// The card schema changes the class <c>user</c> for every later suite, so CI adds it after the other lab suites and then
/// runs only this class with <c>ADMNG_TEST_CARD_SCHEMA=required</c> (a missing schema fails there instead of skipping).
/// </remarks>
public sealed class CardOwnerLookupLabTests(LabFixture lab)
{
    private const string CsnText = "admngTestCsnText";
    private const string CsnPrintable = "admngTestCsnPrintable";
    private const string SchemaVariable = "ADMNG_TEST_CARD_SCHEMA";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A random 4-byte card whose hex starts with a letter, so its lower and upper case differ.</summary>
    private static byte[] RandomCard()
    {
        var bytes = RandomNumberGenerator.GetBytes(4);
        bytes[0] = (byte)(0xA0 | (bytes[0] & 0x0F));
        return bytes;
    }

    private static string Decimal(byte[] bytes) => new BigInteger(bytes, isUnsigned: true, isBigEndian: true).ToString(CultureInfo.InvariantCulture);

    private static string Dashed(byte[] bytes) => string.Join("-", bytes.Select(b => b.ToString("x2", CultureInfo.InvariantCulture)));

    private static CardOwnerSearchRequest Request(byte[] card, params string[] attributes) =>
        new(CardLookupQuery.Parse(Convert.ToHexString(card), CardInputFormat.Default), attributes);

    /// <summary>Skips without the lab or without its card schema; with ADMNG_TEST_CARD_SCHEMA=required a missing schema fails.</summary>
    private void RequireCardSchema()
    {
        LabSettings.RequireLab();
        if (lab.Admin.Schema.FindAttribute(CsnText) is not null && lab.Admin.Schema.FindAttribute(CsnPrintable) is not null)
        {
            return;
        }

        const string Missing = "The lab has no card schema - run sudo tools/testlab/add-card-schema.sh (it changes user, so after the other lab suites).";
        Assert.False(string.Equals(Environment.GetEnvironmentVariable(SchemaVariable), "required", StringComparison.OrdinalIgnoreCase), Missing);
        Assert.Skip(Missing);
    }

    [Fact]
    public async Task ValuesWrittenRaw_AreFoundByTheQuickSearch_InEveryCardAttribute_AlsoForAContact()
    {
        RequireCardSchema();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Właściciele kart"));
        var lucja = await lab.CreateUserAsync(ou, "Łucja Żółkiewska");
        var jan = await lab.CreateUserAsync(ou, "Jan Kowalski");
        var zaneta = await lab.CreateContactAsync(ou, "Żaneta Gość");
        var card = RandomCard();
        var reversed = card.Reverse().ToArray();
        await lab.Admin.ModifyAsync(lucja, [AttributeModification.Replace(CsnPrintable, Dashed(card))], null, Ct);
        await lab.Admin.ModifyAsync(jan, [AttributeModification.Replace(CsnText, Decimal(reversed).PadLeft(10, '0'))], null, Ct);
        await lab.Admin.ModifyAsync(zaneta, [AttributeModification.Replace(Attr.SerialNumber, Convert.ToHexString(card))], null, Ct);

        var result = await CardOwnerSearch.FindAsync(
            ReadOnlyDirectoryReader.Of(lab.Admin), Request(card, Attr.SerialNumber, CsnText, CsnPrintable), Ct);

        Assert.Equal(
            [("Jan Kowalski", CsnText, "decimal-reversed"), ("Łucja Żółkiewska", CsnPrintable, "hex"), ("Żaneta Gość", Attr.SerialNumber, "hex")],
            result.Owners.Select(o => (o.Name, Assert.Single(o.Matches).Attribute, o.Matches[0].Reading)));
        Assert.Equal([true, true, true], result.Owners.Zip([jan, lucja, zaneta], (o, dn) => DistinguishedName.AreEqual(o.DistinguishedName, dn)));
        Assert.Equal(ObjectKind.Contact, result.Owners[2].Entry.Kind);
        Assert.All(result.Attributes, a => Assert.Equal(CardSearchState.Searched, a.State));
        Assert.False(result.LimitReached);
    }

    [Fact]
    public async Task AReadOnlyAccount_FindsTheOwner()
    {
        // A reception or security desk with a read-only account (question 5 of the note): the lookup needs read rights only.
        RequireCardSchema();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Recepcja"));
        var dn = await lab.CreateUserAsync(ou, "Grażyna Dąbrowska");
        var card = RandomCard();
        await lab.Admin.ModifyAsync(dn, [AttributeModification.Replace(CsnText, Convert.ToHexString(card))], null, Ct);
        await using var reader = await LabFixture.ConnectAsync(LabSettings.Plain(LabSettings.ReaderUser), LabSettings.ReaderPassword, cancellationToken: Ct);

        var result = await CardOwnerSearch.FindAsync(ReadOnlyDirectoryReader.Of(reader), Request(card, Attr.SerialNumber, CsnText), Ct);

        Assert.True(DistinguishedName.AreEqual(dn, Assert.Single(result.Owners).DistinguishedName));
    }

    [Fact]
    public async Task TheThoroughRead_FindsAWidthTheQuickSearchLacks()
    {
        RequireCardSchema();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Pełne przeszukanie"));
        var dn = await lab.CreateUserAsync(ou, "Zbigniew Kaźmierczak");
        var card = RandomCard();
        var stored = Decimal(card).PadLeft(13, '0');
        await lab.Admin.ModifyAsync(dn, [AttributeModification.Replace(CsnText, stored)], null, Ct);
        var reader = ReadOnlyDirectoryReader.Of(lab.Admin);
        var request = Request(card, Attr.SerialNumber, CsnText);

        var quick = await CardOwnerSearch.FindAsync(reader, request, Ct);
        var thorough = await CardOwnerSearch.SearchEveryValueAsync(reader, request, null, Ct);

        Assert.DoesNotContain(quick.Owners, o => DistinguishedName.AreEqual(o.DistinguishedName, dn));
        var owner = Assert.Single(thorough.Owners);
        Assert.True(DistinguishedName.AreEqual(dn, owner.DistinguishedName));
        Assert.Equal((CsnText, stored, "decimal"), (owner.Matches[0].Attribute, owner.Matches[0].StoredValue, owner.Matches[0].Reading));
    }

    /// <summary>
    /// Recorded behaviour of the lab: the card attributes as the schema loader reads them (none indexed), and how Samba
    /// matches each syntax – why the lookup always sends both cases (L5).
    /// </summary>
    [Fact]
    public async Task SambasMatching_PerSyntax_AndTheSchemaOfTheCardAttributes_AreRecorded()
    {
        RequireCardSchema();
        var schema = lab.Admin.Schema;
        var text = schema.FindAttribute(CsnText)!;
        var printable = schema.FindAttribute(CsnPrintable)!;
        Assert.Equal((AttributeSyntax.UnicodeString, true, 1L, 64L, false), (text.Syntax, text.IsSingleValued, text.RangeLower, text.RangeUpper, text.IsIndexed));
        Assert.Equal((AttributeSyntax.PrintableString, false, 1L, 64L, false), (printable.Syntax, printable.IsSingleValued, printable.RangeLower, printable.RangeUpper, printable.IsIndexed));
        Assert.Equal((CardAttributeKind.Text, CardAttributeKind.Text), (CardAttributeKinds.Of(text), CardAttributeKinds.Of(printable)));
        Assert.Contains(CsnText, schema.GetAllowedAttributes(["top", "person", "organizationalPerson", ObjectClasses.User]), StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(CsnText, schema.GetAllowedAttributes(["top", "person", "organizationalPerson", ObjectClasses.Contact]), StringComparer.OrdinalIgnoreCase);

        var ou = await lab.CreateOuAsync(TestNames.Unique("Wielkość liter"));
        var dn = await lab.CreateUserAsync(ou, "Paweł Lewandowski");
        var lower = Convert.ToHexString(RandomCard()).ToLowerInvariant();
        await lab.Admin.ModifyAsync(dn, [AttributeModification.Replace(CsnText, lower), AttributeModification.Replace(CsnPrintable, lower)], null, Ct);

        Assert.Single(await SearchAsync(ou, LdapFilter.Equal(CsnText, lower)));
        Assert.Single(await SearchAsync(ou, LdapFilter.Equal(CsnPrintable, lower)));
        var upperText = await SearchAsync(ou, LdapFilter.Equal(CsnText, lower.ToUpperInvariant()));
        var upperPrintable = await SearchAsync(ou, LdapFilter.Equal(CsnPrintable, lower.ToUpperInvariant()));
        TestContext.Current.SendDiagnosticMessage(
            $"Samba equality matching of the other case: Unicode String {(upperText.Count == 1 ? "found" : "not found")}, Printable String {(upperPrintable.Count == 1 ? "found" : "not found")}.");
        Assert.Single(upperText);       // Unicode String: case-insensitive, as in AD
        Assert.Empty(upperPrintable);   // Printable String: case-exact, as serialNumber (CardAssignmentLabTests)
    }

    /// <summary>
    /// The lookup time on the lab, reported, not asserted (L5: under 1 s on 20 000 persons with an unindexed attribute is a
    /// pilot measurement, A20). Set the lab up with LAB_BULK_USERS=20000 for the note's measurement.
    /// </summary>
    [Fact]
    public async Task TheLookupTime_IsReported()
    {
        RequireCardSchema();
        var reader = ReadOnlyDirectoryReader.Of(lab.Admin);
        var persons = 0;
        await foreach (var _ in lab.Admin.SearchAsync(new DirectorySearch { BaseDn = LabSettings.DomainDn, Filter = LdapFilter.Equal(Attr.ObjectCategory, "person") }, Ct))
        {
            persons++;
        }

        var request = Request(RandomCard(), Attr.SerialNumber, CsnText, CsnPrintable);
        await CardOwnerSearch.FindAsync(reader, request, Ct); // warm-up
        var quick = Stopwatch.StartNew();
        var result = await CardOwnerSearch.FindAsync(reader, request, Ct);
        quick.Stop();
        var thorough = Stopwatch.StartNew();
        await CardOwnerSearch.SearchEveryValueAsync(reader, request, null, Ct);
        thorough.Stop();

        TestContext.Current.SendDiagnosticMessage(string.Create(CultureInfo.InvariantCulture,
            $"Find card owner on {persons} persons, 3 unindexed attributes, {result.Attributes.Sum(a => a.Terms)} terms: quick search {quick.Elapsed.TotalMilliseconds:F0} ms, thorough read {thorough.Elapsed.TotalMilliseconds:F0} ms."));
        Assert.Empty(result.Owners);
    }

    private async Task<List<DirectoryObject>> SearchAsync(string baseDn, string filter)
    {
        var found = new List<DirectoryObject>();
        await foreach (var entry in lab.Admin.SearchAsync(new DirectorySearch { BaseDn = baseDn, Filter = filter }, Ct))
        {
            found.Add(entry);
        }

        return found;
    }
}
