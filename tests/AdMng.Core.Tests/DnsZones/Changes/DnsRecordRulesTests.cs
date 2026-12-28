using System.Net;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones.Changes;

public class DnsRecordRulesTests
{
    private static DnsZone Zone(string name, DnsZoneKind kind = DnsZoneKind.Forward, DnsZoneType? type = DnsZoneType.Primary) => new()
    {
        Dn = $"DC={name},CN=MicrosoftDNS,DC=DomainDnsZones,DC=contoso,DC=test",
        Name = name,
        Kind = kind,
        Partition = new DnsPartition
        {
            NamingContextDn = "DC=DomainDnsZones,DC=contoso,DC=test",
            Kind = DnsPartitionKind.Domain,
            Status = DnsPartitionStatus.Read,
        },
        Properties = type is { } zoneType ? DnsZoneProperties.Parse([FakeDnsData.Property(0x01, (uint)zoneType)]) : DnsZoneProperties.Empty,
    };

    private static DnsZone Forward => Zone("contoso.test");

    private static DnsZone Reverse => Zone("2.0.192.in-addr.arpa", DnsZoneKind.Reverse);

    [Theory]
    [InlineData(null, "@")]
    [InlineData("  ", "@")]
    [InlineData("@", "@")]
    [InlineData("CONTOSO.test", "@")]
    [InlineData("contoso.test.", "@")]
    [InlineData("www", "www")]
    [InlineData(" www ", "www")]
    [InlineData("www.contoso.test", "www")]
    [InlineData("www.contoso.test.", "www")]
    [InlineData("_ldap._tcp", "_ldap._tcp")]
    [InlineData("*", "*")]
    [InlineData("*.sklep", "*.sklep")]
    [InlineData("drukarka-łódź", "drukarka-łódź")]
    [InlineData("zz\u0041\u0328b", "zz\u0104b")]
    public void Names_AreRelativeToTheZone(string? typed, string expected)
    {
        Assert.True(DnsRecordRules.TryNormalizeName(Forward, typed, out var name));
        Assert.Equal(expected, name);
    }

    [Theory]
    [InlineData("www.other.test.")]
    [InlineData("www..sklep")]
    [InlineData(".www")]
    [InlineData("www.contoso.test..")]
    [InlineData("-www")]
    [InlineData("www-")]
    [InlineData("a b")]
    [InlineData("a*")]
    [InlineData("www.*")]
    [InlineData("a@b")]
    [InlineData("a\\b")]
    [InlineData("a\u0001")]
    public void InvalidNames_AreRefused(string typed) => Assert.False(DnsRecordRules.TryNormalizeName(Forward, typed, out _));

    [Fact]
    public void Labels_Have63BytesAndNamesHave253()
    {
        Assert.True(DnsRecordRules.TryNormalizeName(Forward, new string('a', 63), out _));
        Assert.False(DnsRecordRules.TryNormalizeName(Forward, new string('a', 64), out _));

        // 32 letters of two bytes each.
        Assert.False(DnsRecordRules.TryNormalizeName(Forward, new string('ł', 32), out _));

        var long3 = string.Join('.', Enumerable.Repeat(new string('a', 63), 3));
        var tail = 253 - long3.Length - 1 - ".contoso.test".Length;
        Assert.True(DnsRecordRules.TryNormalizeName(Forward, $"{long3}.{new string('b', tail)}", out _));
        Assert.False(DnsRecordRules.TryNormalizeName(Forward, $"{long3}.{new string('b', tail + 1)}", out _));
    }

    [Fact]
    public void InAReverseZone_AnAddressIsItsReverseName()
    {
        Assert.True(DnsRecordRules.TryNormalizeName(Reverse, "192.0.2.10", out var name));
        Assert.Equal("10", name);
        Assert.True(DnsRecordRules.TryNormalizeName(Reverse, "10", out name));
        Assert.Equal("10", name);
        Assert.False(DnsRecordRules.TryNormalizeName(Reverse, "192.0.3.10", out _));

        var ip6 = Zone("8.b.d.0.1.0.0.2.ip6.arpa", DnsZoneKind.Reverse);
        Assert.True(DnsRecordRules.TryNormalizeName(ip6, "2001:db8::25", out name));
        Assert.Equal("5.2" + string.Concat(Enumerable.Repeat(".0", 22)), name);

        var wide = Zone("10.in-addr.arpa", DnsZoneKind.Reverse);
        Assert.True(DnsRecordRules.TryNormalizeName(wide, "10.1.2.3", out name));
        Assert.Equal("3.2.1", name);

        // In a forward zone an address is a name of numbers.
        Assert.True(DnsRecordRules.TryNormalizeName(Forward, "192.0.2.10", out name));
        Assert.Equal("192.0.2.10", name);
    }

    [Theory]
    [InlineData("poczta.contoso.test", "poczta.contoso.test.")]
    [InlineData("poczta.contoso.test.", "poczta.contoso.test.")]
    [InlineData("serwer-plików", "serwer-plików.")]
    [InlineData("_sip.contoso.test", "_sip.contoso.test.")]
    public void Targets_AreFullNames(string typed, string expected)
    {
        Assert.True(DnsRecordRules.TryNormalizeTarget(typed, allowRoot: false, out var target));
        Assert.Equal(expected, target);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("192.0.2.10")]
    [InlineData("2001:db8::1")]
    [InlineData("*.contoso.test")]
    [InlineData("a..b")]
    [InlineData("a b.test")]
    public void InvalidTargets_AreRefused(string typed) => Assert.False(DnsRecordRules.TryNormalizeTarget(typed, allowRoot: false, out _));

    [Fact]
    public void TheRootIsATargetOfSrvOnly()
    {
        Assert.True(DnsRecordRules.TryNormalizeTarget(".", allowRoot: true, out var target));
        Assert.Equal(".", target);
        Assert.True(DnsRecordRules.IsValid(new DnsSrvSpec(0, 0, 0, ".")));
        Assert.False(DnsRecordRules.IsValid(new DnsHostSpec(DnsRecordType.CNAME, ".")));
        Assert.False(DnsRecordRules.IsSingleLabel("."));
        Assert.True(DnsRecordRules.IsSingleLabel("serwer."));
        Assert.False(DnsRecordRules.IsSingleLabel("serwer.contoso.test."));
    }

    [Fact]
    public void Addresses_AreWrittenInFull()
    {
        Assert.True(DnsRecordRules.TryParseIPv4("192.0.2.10", out var v4));
        Assert.Equal(IPAddress.Parse("192.0.2.10"), v4);
        Assert.False(DnsRecordRules.TryParseIPv4("192.0.2", out _));
        Assert.False(DnsRecordRules.TryParseIPv4("192.0.2.256", out _));
        Assert.False(DnsRecordRules.TryParseIPv4("2001:db8::1", out _));
        Assert.True(DnsRecordRules.TryParseIPv6("2001:db8::1", out var v6));
        Assert.Equal(IPAddress.Parse("2001:db8::1"), v6);
        Assert.False(DnsRecordRules.TryParseIPv6("fe80::1%3", out _));
        Assert.False(DnsRecordRules.TryParseIPv6("[2001:db8::1]", out _));
        Assert.False(DnsRecordRules.TryParseIPv6("192.0.2.10", out _));
        Assert.False(DnsRecordRules.IsValid(new DnsAddressSpec(IPAddress.Parse("fe80::1%3"))));
    }

    [Fact]
    public void Strings_Have255BytesAndNoControlCharacters()
    {
        Assert.True(DnsRecordRules.AreValidStrings(["v=spf1 -all", string.Empty]));
        Assert.True(DnsRecordRules.AreValidStrings([new string('a', 255)]));
        Assert.False(DnsRecordRules.AreValidStrings([new string('a', 256)]));
        Assert.False(DnsRecordRules.AreValidStrings([new string('ą', 128)]));
        Assert.False(DnsRecordRules.AreValidStrings(["a\tb"]));
        Assert.False(DnsRecordRules.AreValidStrings([]));
        Assert.False(DnsRecordRules.AreValidStrings([.. Enumerable.Repeat(new string('a', 255), 257)]));
        Assert.True(DnsRecordRules.AreValidStrings([.. Enumerable.Repeat(new string('a', 255), 255)]));
    }

    [Fact]
    public void Ttl_IsAtMostTheLargestSignedNumber()
    {
        Assert.True(DnsRecordRules.IsValidTtl(0));
        Assert.True(DnsRecordRules.IsValidTtl(int.MaxValue));
        Assert.False(DnsRecordRules.IsValidTtl((uint)int.MaxValue + 1));
    }

    [Fact]
    public void TheProposedTtl_IsTheMinimumOfTheSoaRecord()
    {
        var apex = new[] { DnsRecordParser.Parse(FakeDnsData.Soa("dc01.contoso.test", "hostmaster.contoso.test")) };

        Assert.Equal(3600u, DnsRecordRules.ProposedTtl(apex));
        Assert.Equal(3600u, DnsRecordRules.ProposedTtl([DnsRecordParser.Parse(FakeDnsData.A("192.0.2.10"))]));
    }

    [Fact]
    public void OnlyForwardAndReversePrimaryZones_AreEdited()
    {
        Assert.True(DnsRecordRules.CanEdit(Forward));
        Assert.True(DnsRecordRules.CanEdit(Reverse));
        Assert.False(DnsRecordRules.CanEdit(Zone("partner.test", DnsZoneKind.ConditionalForwarder, DnsZoneType.Forwarder)));
        Assert.False(DnsRecordRules.CanEdit(Zone("stub.test", DnsZoneKind.Stub, DnsZoneType.Stub)));
        Assert.False(DnsRecordRules.CanEdit(Zone("RootDNSServers", DnsZoneKind.RootHints, DnsZoneType.Cache)));
        Assert.False(DnsRecordRules.CanEdit(Zone("..TrustAnchors", DnsZoneKind.TrustAnchors)));
        Assert.False(DnsRecordRules.CanEdit(Zone("..Deleted-old.test", DnsZoneKind.Deleted)));
        Assert.False(DnsRecordRules.CanEdit(Zone("contoso.test", type: null)));
        Assert.False(DnsRecordRules.CanEdit(Zone("contoso.test", type: DnsZoneType.Secondary)));
    }

    [Theory]
    [InlineData("@", "contoso.test", DnsNameProtection.Apex)]
    [InlineData("@", "_msdcs.contoso.test", DnsNameProtection.Apex)]
    [InlineData("www", "_msdcs.contoso.test", DnsNameProtection.Locator)]
    [InlineData("_ldap._tcp", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("_kerberos._udp", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("_kpasswd._tcp.dc", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("_gc._tcp", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("_ldap._tcp.Default-First-Site-Name._sites", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("gc._msdcs", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("gc", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("DomainDnsZones", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("_ldap._tcp.ForestDnsZones", "contoso.test", DnsNameProtection.Locator)]
    [InlineData("DC01", "contoso.test", DnsNameProtection.DomainController)]
    [InlineData("_http._tcp", "contoso.test", DnsNameProtection.None)]
    [InlineData("_ldap", "contoso.test", DnsNameProtection.None)]
    [InlineData("www", "contoso.test", DnsNameProtection.None)]
    [InlineData("dc01", "partner.test", DnsNameProtection.None)]
    public void ProtectedNames_AreTheApexTheLocatorsAndTheDomainControllers(string node, string zone, object expected) =>
        Assert.Equal((DnsNameProtection)expected, DnsProtectedNames.Of(node, zone, ["dc01.contoso.test."]));

    [Theory]
    [InlineData("*", true)]
    [InlineData("*.sklep", true)]
    [InlineData("WPAD", true)]
    [InlineData("wpad.sklep", true)]
    [InlineData("www", false)]
    [InlineData("sklep.wpad", false)]
    public void WildcardAndWpad_AreTheFirstLabel(string node, bool expected) => Assert.Equal(expected, DnsProtectedNames.IsWildcardOrWpad(node));
}
