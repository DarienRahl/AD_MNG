using System.Net;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones.Changes;

/// <summary>
/// The encoder as the inverse of <see cref="DnsRecordParser"/> (docs/dev/n2-dns-writes.md 3.1). The "Samba" values were
/// produced by Samba's own packer (<c>samba.dcerpc.dnsp</c>), as in <see cref="DnsRecordParserTests"/>.
/// </summary>
public class DnsRecordEncoderTests
{
    private const string SambaA = "0400010005f0000007000000000003840000000020753800c000020a";
    private const string SambaAaaa = "10001c0005f000000700000000000e10000000000000000020010db8000000000000000000000010";
    private const string SambaCname =
        "1f00050005f00000070000000000038400000000000000001d030e7365727765722d706c696bc3b37707636f6e746f736f047465737400";
    private const string SambaPtr = "1a000c0005f00000070000000000038400000000000000001803097761772d706330303107636f6e746f736f047465737400";
    private const string SambaMx = "19000f0005f0000007000000000003840000000000000000000a150306706f637a746107636f6e746f736f047465737400";
    private const string SambaSrv =
        "1b00210005f00000070000000000038400000000000000000000006401851303046463303107636f6e746f736f047465737400";
    private const string SambaTxt =
        "2700100005f00000070000000000038400000000000000000b763d73706631202d616c6c1a5a61c5bcc3b3c582c4872067c499c59b6cc485206a"
        + "61c5bac584";
    private const string SambaTombstone = "0800000005f00000090000000000000000000000000000000000e73f4a10dc01";

    private static readonly DnsRecordHeader Header = new()
    {
        Serial = 42,
        TtlSeconds = 1200,
    };

    public static TheoryData<string> SambaValues => [SambaA, SambaAaaa, SambaCname, SambaPtr, SambaMx, SambaSrv, SambaTxt];

    public static TheoryData<DnsRecordSpec> Specs =>
    [
        new DnsAddressSpec(IPAddress.Parse("192.0.2.10")),
        new DnsAddressSpec(IPAddress.Parse("2001:db8::10")),
        new DnsHostSpec(DnsRecordType.CNAME, "serwer-plików.contoso.test."),
        new DnsHostSpec(DnsRecordType.PTR, "waw-pc001.contoso.test."),
        new DnsMxSpec(10, "poczta.contoso.test."),
        new DnsSrvSpec(0, 100, 389, "dc01.contoso.test."),
        new DnsSrvSpec(65535, 0, 0, "."),
        new DnsTextSpec(["v=spf1 -all", "Zażółć gęślą jaźń", string.Empty, "\"cytat\" i \\ ukośnik"]),
    ];

    [Theory]
    [MemberData(nameof(SambaValues))]
    public void SambaPackedRecords_AreDecodedAndWrittenBackByteForByte(string hex)
    {
        var record = DnsRecordParser.Parse(Convert.FromHexString(hex));

        var spec = DnsRecordSpec.TryDecode(record);

        Assert.NotNull(spec);
        Assert.Equal(record.Type, spec.Type);
        Assert.Equal(hex, Convert.ToHexStringLower(DnsRecordEncoder.Encode(spec, DnsRecordHeader.Of(record))));
    }

    [Theory]
    [MemberData(nameof(Specs), DisableDiscoveryEnumeration = true)]
    public void WhatIsEncoded_IsParsedAndDecodedAgain(DnsRecordSpec spec)
    {
        var value = DnsRecordEncoder.Encode(spec, Header);

        var record = DnsRecordParser.Parse(value);

        Assert.False(record.IsMalformed);
        Assert.Equal((spec.Type, 42u, 1200u, 0u), (record.Type, record.Serial, record.TtlSeconds, record.TimestampHours));
        Assert.Equal(((byte)5, (byte)0xF0, (ushort)0), (record.Version, record.Rank, record.Flags));
        var decoded = DnsRecordSpec.TryDecode(record);
        Assert.NotNull(decoded);
        Assert.True(spec.SameData(decoded));
        Assert.Equal(value, DnsRecordEncoder.Encode(decoded, DnsRecordHeader.Of(record)));
    }

    [Fact]
    public void TheEncoder_WritesWhatTheSampleZonesHold()
    {
        Assert.Equal(
            FakeDnsData.A("192.0.2.10", 1200),
            DnsRecordEncoder.Encode(new DnsAddressSpec(IPAddress.Parse("192.0.2.10")), new DnsRecordHeader { Serial = 1, TtlSeconds = 1200 }));
        Assert.Equal(
            FakeDnsData.Mx(10, "poczta.contoso.test"),
            DnsRecordEncoder.Encode(new DnsMxSpec(10, "poczta.contoso.test."), new DnsRecordHeader { Serial = 1, TtlSeconds = 3600 }));
        Assert.Equal(
            FakeDnsData.Txt("Zażółć gęślą jaźń", "v=spf1 -all"),
            DnsRecordEncoder.Encode(new DnsTextSpec(["Zażółć gęślą jaźń", "v=spf1 -all"]), new DnsRecordHeader { Serial = 1, TtlSeconds = 3600 }));
    }

    [Fact]
    public void AHeader_IsKept()
    {
        var header = new DnsRecordHeader { Version = 5, Rank = 0x70, Flags = 0x1234, Serial = 7, TtlSeconds = 0x01020304, TimestampHours = 3_700_000 };

        var record = DnsRecordParser.Parse(DnsRecordEncoder.Encode(new DnsAddressSpec(IPAddress.Parse("198.51.100.1")), header));

        Assert.Equal(header, DnsRecordHeader.Of(record));
        Assert.Equal("04000100057034120700000001020304000000002075380", Convert.ToHexStringLower(record.Raw.Span[..24])[..47]);
    }

    [Fact]
    public void ATombstone_HoldsTheTimeAndNothingElse()
    {
        var at = new DateTimeOffset(2026, 12, 20, 12, 30, 0, TimeSpan.Zero);

        var record = DnsRecordParser.Parse(DnsRecordEncoder.Tombstone(at));

        Assert.Equal(DnsRecordType.Tombstone, record.Type);
        Assert.Equal(at, Assert.IsType<DnsTombstoneData>(record.Data).DeletedAt);
        Assert.Equal(((byte)5, (byte)0, 0u, 0u, 0u), (record.Version, record.Rank, record.Serial, record.TtlSeconds, record.TimestampHours));
        Assert.Equal(FakeDnsData.Tombstone(at)[24..], record.Raw.Span[24..].ToArray());
    }

    [Fact]
    public void ATombstoneOfSamba_HasTheSameData()
    {
        var samba = DnsRecordParser.Parse(Convert.FromHexString(SambaTombstone));
        var at = Assert.IsType<DnsTombstoneData>(samba.Data).DeletedAt!.Value;

        Assert.Equal(samba.Raw.Span[24..].ToArray(), DnsRecordEncoder.Tombstone(at)[24..]);
        Assert.Null(DnsRecordSpec.TryDecode(samba));
    }

    [Theory]
    [InlineData("a.b")]
    [InlineData("a\\b")]
    [InlineData("a\u0001b")]
    [InlineData("a\u200eb")]
    public void ALabelThatCannotBeWrittenBack_IsNotDecoded(string label)
    {
        // The wire form holds the label as it is; the parser shows it escaped, so it cannot be written back.
        var data = new List<byte>();
        var name = FakeDnsData.CharacterString(label).Concat(FakeDnsData.CharacterString("test")).Append((byte)0).ToArray();
        data.AddRange([(byte)name.Length, 2, .. name]);
        var record = DnsRecordParser.Parse(FakeDnsData.Record((ushort)DnsRecordType.CNAME, [.. data]));

        Assert.False(record.IsMalformed);
        Assert.Null(DnsRecordSpec.TryDecode(record));
    }

    [Fact]
    public void RecordsThatCannotBeWrittenBack_AreNotDecoded()
    {
        static DnsRecordSpec? Decode(byte[] value) => DnsRecordSpec.TryDecode(DnsRecordParser.Parse(value));

        // TXT: not UTF-8, a control character, no string.
        Assert.Null(Decode(FakeDnsData.Record(16, [1, 0xFF])));
        Assert.Null(Decode(FakeDnsData.Txt("a\nb")));
        Assert.Null(Decode(FakeDnsData.Record(16, [])));

        // Reserved header bytes, trailing bytes, another version's data length, an unsupported type, truncated data.
        var reserved = FakeDnsData.A("192.0.2.10");
        reserved[16] = 1;
        Assert.Null(Decode(reserved));
        Assert.Null(Decode([.. FakeDnsData.A("192.0.2.10"), 0]));
        Assert.Null(Decode(FakeDnsData.Ns("dc01.contoso.test")));
        Assert.Null(Decode(FakeDnsData.Soa("dc01.contoso.test", "hostmaster.contoso.test")));
        Assert.Null(Decode(FakeDnsData.A("192.0.2.10")[..26]));
        Assert.Null(Decode([1, 2, 3]));
    }

    [Fact]
    public void DataIsCompared_AsDnsComparesIt()
    {
        var host = new DnsHostSpec(DnsRecordType.CNAME, "WWW.Contoso.test.");

        Assert.True(host.SameData(new DnsHostSpec(DnsRecordType.CNAME, "www.contoso.test.")));
        Assert.False(host.SameData(new DnsHostSpec(DnsRecordType.PTR, "www.contoso.test.")));
        Assert.False(new DnsTextSpec(["A"]).SameData(new DnsTextSpec(["a"])));
        Assert.True(new DnsSrvSpec(1, 2, 3, "dc01.contoso.test.").SameData(new DnsSrvSpec(1, 2, 3, "DC01.contoso.test.")));
        Assert.False(new DnsMxSpec(1, "a.test.").SameData(new DnsMxSpec(2, "a.test.")));
    }

    [Fact]
    public void TheEncoder_RefusesWhatDoesNotFit()
    {
        Assert.Throws<ArgumentException>(() => DnsRecordEncoder.Encode(new DnsHostSpec(DnsRecordType.CNAME, "a..test."), Header));
        Assert.Throws<ArgumentException>(() => DnsRecordEncoder.Encode(new DnsTextSpec([new string('a', 256)]), Header));
        Assert.Throws<ArgumentException>(() => DnsRecordEncoder.Encode(new DnsTextSpec([.. Enumerable.Repeat(new string('a', 255), 300)]), Header));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DnsHostSpec(DnsRecordType.NS, "dc01.contoso.test."));
    }

    [Fact]
    public void Specs_PrintTheirTypeOnly() =>
        Assert.Equal("DnsRecordSpec(MX)", new DnsMxSpec(10, "poczta.contoso.test.").ToString());
}
