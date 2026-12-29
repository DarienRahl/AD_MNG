using System.Net;
using AdMng.Core.DnsZones;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones;

/// <summary>
/// <c>dnsRecord</c> vectors. The ones marked "Samba" were produced by Samba's own packer (<c>samba.dcerpc.dnsp</c>,
/// Ubuntu 24.04, serial 7 unless noted, rank 0xF0); the others follow the layouts of <c>MS-DNSP</c>.
/// </summary>
public class DnsRecordParserTests
{
    private const string SambaA = "0400010005f0000007000000000003840000000020753800c000020a";
    private const string SambaAaaa = "10001c0005f000000700000000000e10000000000000000020010db8000000000000000000000010";
    private const string SambaNs = "1500020005f00000070000000000038400000000000000001303046463303107636f6e746f736f047465737400";
    private const string SambaCname =
        "1f00050005f00000070000000000038400000000000000001d030e7365727765722d706c696bc3b37707636f6e746f736f047465737400";
    private const string SambaPtr = "1a000c0005f00000070000000000038400000000000000001803097761772d706330303107636f6e746f736f047465737400";
    private const string SambaMx = "19000f0005f0000007000000000003840000000000000000000a150306706f637a746107636f6e746f736f047465737400";
    private const string SambaSrv =
        "1b00210005f00000070000000000038400000000000000000000006401851303046463303107636f6e746f736f047465737400";
    private const string SambaSoa =
        "4400060005f000000700000000000e1000000000000000000000002a00000384000002580001518000000e101303046463303107636f6e746f73"
        + "6f04746573740019030a686f73746d617374657207636f6e746f736f047465737400";
    private const string SambaTxt =
        "2700100005f00000070000000000038400000000000000000b763d73706631202d616c6c1a5a61c5bcc3b3c582c4872067c499c59b6cc485206a"
        + "61c5bac584";
    private const string SambaHinfo = "0e000d0005f000000700000000000384000000000000000005494e54454c0757494e444f5753";
    private const string SambaTombstone = "0800000005f00000090000000000000000000000000000000000e73f4a10dc01";

    private static DnsRecord Parse(string hex) => DnsRecordParser.Parse(Convert.FromHexString(hex));

    private static DnsRecord OfType(DnsRecordType type, params byte[] data) => DnsRecordParser.Parse(FakeDnsData.Record((ushort)type, data));

    private static byte[] Name(string name) => FakeDnsData.CountName(name);

    [Fact]
    public void HeaderFields_AreReadFromTheSambaRecord()
    {
        var record = Parse(SambaA);

        Assert.Equal(DnsRecordType.A, record.Type);
        Assert.Equal("A", record.TypeName);
        Assert.Equal((byte)5, record.Version);
        Assert.Equal((byte)0xF0, record.Rank);
        Assert.Equal((ushort)0, record.Flags);
        Assert.Equal(7u, record.Serial);
        Assert.Equal(900u, record.TtlSeconds);
        Assert.Equal(TimeSpan.FromMinutes(15), record.Ttl);
        Assert.Equal(3_700_000u, record.TimestampHours);
        Assert.False(record.IsStatic);
        Assert.Equal(new DateTimeOffset(2023, 2, 4, 16, 0, 0, TimeSpan.Zero), record.Timestamp);
        Assert.False(record.IsMalformed);
        Assert.Equal(Convert.FromHexString(SambaA), record.Raw.ToArray());
    }

    [Theory]
    [InlineData(SambaA, DnsRecordType.A, "192.0.2.10")]
    [InlineData(SambaAaaa, DnsRecordType.AAAA, "2001:db8::10")]
    [InlineData(SambaNs, DnsRecordType.NS, "dc01.contoso.test.")]
    [InlineData(SambaCname, DnsRecordType.CNAME, "serwer-plików.contoso.test.")]
    [InlineData(SambaPtr, DnsRecordType.PTR, "waw-pc001.contoso.test.")]
    [InlineData(SambaMx, DnsRecordType.MX, "10 poczta.contoso.test.")]
    [InlineData(SambaSrv, DnsRecordType.SRV, "0 100 389 dc01.contoso.test.")]
    [InlineData(SambaSoa, DnsRecordType.SOA, "dc01.contoso.test. hostmaster.contoso.test. 42 900 600 86400 3600")]
    [InlineData(SambaTxt, DnsRecordType.TXT, "\"v=spf1 -all\" \"Zażółć gęślą jaźń\"")]
    [InlineData(SambaHinfo, DnsRecordType.HINFO, "\"INTEL\" \"WINDOWS\"")]
    public void SambaPackedRecords_HaveTheirText(string hex, DnsRecordType type, string text)
    {
        var record = Parse(hex);

        Assert.Equal(type, record.Type);
        Assert.False(record.IsMalformed);
        Assert.Equal(text, record.Data.Text);
    }

    [Fact]
    public void SambaPackedRecords_HaveTypedData()
    {
        Assert.Equal(IPAddress.Parse("192.0.2.10"), Assert.IsType<DnsAddressData>(Parse(SambaA).Data).Address);
        Assert.Equal(IPAddress.Parse("2001:db8::10"), Assert.IsType<DnsAddressData>(Parse(SambaAaaa).Data).Address);
        Assert.Equal("waw-pc001.contoso.test.", Assert.IsType<DnsNameData>(Parse(SambaPtr).Data).Name);
        var srv = Assert.IsType<DnsSrvData>(Parse(SambaSrv).Data);
        Assert.Equal((0, 100, 389, "dc01.contoso.test."), ((int)srv.Priority, (int)srv.Weight, (int)srv.Port, srv.Target));
        var soa = Assert.IsType<DnsSoaData>(Parse(SambaSoa).Data);
        Assert.Equal((42u, 900u, 600u, 86400u, 3600u), (soa.Serial, soa.Refresh, soa.Retry, soa.Expire, soa.MinimumTtl));
        Assert.Equal(("dc01.contoso.test.", "hostmaster.contoso.test."), (soa.PrimaryServer, soa.Responsible));
    }

    [Fact]
    public void ATombstone_HoldsTheTimeOfTheDeletion()
    {
        var record = Parse(SambaTombstone);

        Assert.Equal(DnsRecordType.Tombstone, record.Type);
        Assert.Equal("TOMBSTONE", record.TypeName);
        Assert.True(record.IsStatic);
        Assert.Null(record.Timestamp);
        var deletedAt = Assert.IsType<DnsTombstoneData>(record.Data).DeletedAt;
        Assert.Equal(DateTimeOffset.FromFileTime(134_000_000_000_000_000), deletedAt);
        Assert.Equal("2025-08-18 14:13:20Z", record.Data.Text);
    }

    [Fact]
    public void TheSampleBuilder_WritesWhatSambaWrites()
    {
        // The sample zones of the other tests come from FakeDnsData: it has to write the same bytes as Samba's packer.
        Assert.Equal(SambaA, Convert.ToHexStringLower(FakeDnsData.Record(1, IPAddress.Parse("192.0.2.10").GetAddressBytes(), 900, 3_700_000, 7)));
        Assert.Equal(SambaNs, Convert.ToHexStringLower(FakeDnsData.Record(2, Name("dc01.contoso.test"), 900, 0, 7)));
        Assert.Equal(SambaCname, Convert.ToHexStringLower(FakeDnsData.Record(5, Name("serwer-plików.contoso.test"), 900, 0, 7)));
    }

    [Theory]
    [InlineData(DnsRecordType.DNAME)]
    [InlineData(DnsRecordType.MD)]
    [InlineData(DnsRecordType.MF)]
    [InlineData(DnsRecordType.MB)]
    [InlineData(DnsRecordType.MG)]
    [InlineData(DnsRecordType.MR)]
    public void NameRecords_AreNames(DnsRecordType type)
    {
        var record = OfType(type, Name("example.contoso.test"));

        Assert.Equal("example.contoso.test.", Assert.IsType<DnsNameData>(record.Data).Name);
        Assert.False(record.IsMalformed);
    }

    [Theory]
    [InlineData(DnsRecordType.AFSDB, "1 afs.contoso.test.")]
    [InlineData(DnsRecordType.RT, "1 afs.contoso.test.")]
    public void PreferenceRecords_ShowThePreferenceAndTheName(DnsRecordType type, string expected) =>
        Assert.Equal(expected, OfType(type, [0, 1, .. Name("afs.contoso.test")]).Data.Text);

    [Theory]
    [InlineData(DnsRecordType.MINFO, "a.contoso.test. b.contoso.test.")]
    [InlineData(DnsRecordType.RP, "a.contoso.test. b.contoso.test.")]
    public void MailboxRecords_ShowTwoNames(DnsRecordType type, string expected) =>
        Assert.Equal(expected, OfType(type, [.. Name("a.contoso.test"), .. Name("b.contoso.test")]).Data.Text);

    [Fact]
    public void StringRecords_AreQuotedStrings()
    {
        Assert.Equal("\"311061700956\"", OfType(DnsRecordType.X25, FakeDnsData.CharacterString("311061700956")).Data.Text);
        Assert.Equal("\"150862028003217\" \"004\"", OfType(DnsRecordType.ISDN,
            [.. FakeDnsData.CharacterString("150862028003217"), .. FakeDnsData.CharacterString("004")]).Data.Text);
    }

    [Fact]
    public void NapTr_ShowsItsFields()
    {
        var record = OfType(DnsRecordType.NAPTR,
        [
            0, 100, 0, 10,
            .. FakeDnsData.CharacterString("S"), .. FakeDnsData.CharacterString("SIP+D2U"), .. FakeDnsData.CharacterString(string.Empty),
            .. Name("_sip._udp.contoso.test"),
        ]);

        Assert.Equal("100 10 \"S\" \"SIP+D2U\" \"\" _sip._udp.contoso.test.", record.Data.Text);
    }

    [Fact]
    public void DnsSecRecords_HaveTheirText()
    {
        Assert.Equal("12345 8 2 ABCD", OfType(DnsRecordType.DS, 0x30, 0x39, 8, 2, 0xAB, 0xCD).Data.Text);
        Assert.Equal("257 3 8 AwEAAQ==", OfType(DnsRecordType.DNSKEY, 1, 1, 3, 8, 3, 1, 0, 1).Data.Text);
        Assert.Equal("1 1 2 AABB", OfType(DnsRecordType.TLSA, 1, 1, 2, 0xAA, 0xBB).Data.Text);
        Assert.Equal("AAEBAg==", OfType(DnsRecordType.DHCID, 0, 1, 1, 2).Data.Text);
        Assert.Equal("1 0 10 AABB", OfType(DnsRecordType.NSEC3PARAM, 1, 0, 0, 10, 2, 0xAA, 0xBB).Data.Text);
        Assert.Equal("1 0 0 -", OfType(DnsRecordType.NSEC3PARAM, 1, 0, 0, 0, 0).Data.Text);
    }

    [Fact]
    public void Rrsig_ShowsTheCoveredTypeTheTimesAndTheSigner()
    {
        var record = OfType(DnsRecordType.RRSIG,
        [
            0, 1, 8, 2, 0, 0, 0x0E, 0x10, // covers A, algorithm 8, 2 labels, original TTL 3600
            0x6B, 0x36, 0xEC, 0x80, 0x6B, 0x0E, 0x0E, 0x00, // expiration, inception
            0x30, 0x39, // key tag
            .. Name("contoso.test"), 1, 2, 3,
        ]);

        Assert.Equal("A 8 2 3600 20270101000000 20261201000000 12345 contoso.test. AQID", record.Data.Text);
    }

    [Fact]
    public void Nsec_AndNsec3_ShowTheTypesOfTheBitmaps()
    {
        // Window 0 with A (1), NS (2), SOA (6), RRSIG (46), NSEC (47); window 1 with CAA (257).
        byte[] bitmap = [0, 6, 0x62, 0x00, 0x00, 0x00, 0x00, 0x03, 1, 1, 0x40];
        var nsec = OfType(DnsRecordType.NSEC, [.. Name("z.contoso.test"), .. bitmap]);
        Assert.Equal("z.contoso.test. A NS SOA RRSIG NSEC CAA", nsec.Data.Text);

        byte[] hash = [.. Enumerable.Range(1, 20).Select(i => (byte)i)];
        var nsec3 = OfType(DnsRecordType.NSEC3, [1, 1, 0, 1, 2, 20, 0xCA, 0xFE, .. hash, 0, 1, 0x40]);
        Assert.Equal("1 1 1 CAFE 041061050O3GG28A1C60Q3GF208H44OK A", nsec3.Data.Text);
    }

    [Fact]
    public void Nsec3_OfAnotherAlgorithmOrLength_StaysBytes()
    {
        byte[] hash = [.. Enumerable.Repeat((byte)7, 20)];
        var otherAlgorithm = OfType(DnsRecordType.NSEC3, [2, 0, 0, 0, 0, 20, .. hash]);
        var shortHash = OfType(DnsRecordType.NSEC3, [1, 0, 0, 0, 0, 19, .. hash.AsSpan(1).ToArray()]);

        Assert.All(new[] { otherAlgorithm, shortHash }, record =>
        {
            Assert.True(record.IsMalformed);
            Assert.IsType<DnsRawData>(record.Data);
        });
    }

    [Fact]
    public void AnUnknownType_IsKeptByteForByte_AsRfc3597()
    {
        var record = DnsRecordParser.Parse(FakeDnsData.Record(65280, [0xDE, 0xAD]));

        Assert.Equal((DnsRecordType)65280, record.Type);
        Assert.Equal("TYPE65280", record.TypeName);
        Assert.Equal(@"\# 2 dead", record.Data.Text);
        Assert.Equal(new byte[] { 0xDE, 0xAD }, Assert.IsType<DnsRawData>(record.Data).Data.ToArray());
        Assert.False(record.IsMalformed);
    }

    [Theory]
    [InlineData(DnsRecordType.Wins)]
    [InlineData(DnsRecordType.WinsReverse)]
    [InlineData(DnsRecordType.NULL)]
    [InlineData(DnsRecordType.LOC)]
    public void AKnownTypeWithoutATextForm_ShowsItsNameAndTheBytes(DnsRecordType type)
    {
        var record = OfType(type, 1, 2, 3);

        Assert.DoesNotContain("TYPE", record.TypeName, StringComparison.Ordinal);
        Assert.Equal(@"\# 3 010203", record.Data.Text);
        Assert.False(record.IsMalformed);
    }

    [Theory]
    [InlineData(DnsRecordType.A, "0a000001ff")]
    [InlineData(DnsRecordType.A, "")]
    [InlineData(DnsRecordType.AAAA, "0a000001")]
    [InlineData(DnsRecordType.CNAME, "0500010161")] // the length says 5 bytes, there are 3
    [InlineData(DnsRecordType.CNAME, "0302016100")] // two labels announced, one there
    [InlineData(DnsRecordType.CNAME, "0301016101")] // no terminating zero
    [InlineData(DnsRecordType.PTR, "03010161000000")] // bytes after the name
    [InlineData(DnsRecordType.SOA, "00000001")]
    [InlineData(DnsRecordType.SRV, "000000640185")]
    [InlineData(DnsRecordType.TXT, "0a41")]
    [InlineData(DnsRecordType.HINFO, "0141")]
    [InlineData(DnsRecordType.Tombstone, "0000")]
    [InlineData(DnsRecordType.DS, "30390802")]
    [InlineData(DnsRecordType.NSEC, "030101610000 21")]
    public void DataThatDoesNotFitItsType_IsKeptAsBytes(DnsRecordType type, string data)
    {
        var bytes = Convert.FromHexString(data.Replace(" ", string.Empty, StringComparison.Ordinal));

        var record = OfType(type, bytes);

        Assert.True(record.IsMalformed);
        Assert.Equal(bytes, Assert.IsType<DnsRawData>(record.Data).Data.ToArray());
    }

    [Fact]
    public void AValueShorterThanTheHeader_HasNoType()
    {
        foreach (var length in new[] { 0, 1, 23 })
        {
            var bytes = Enumerable.Repeat((byte)0xAB, length).ToArray();

            var record = DnsRecordParser.Parse(bytes);

            Assert.Equal(DnsRecordType.Unreadable, record.Type);
            Assert.True(record.IsMalformed);
            Assert.Equal(bytes, record.Raw.ToArray());
            Assert.Equal(bytes, Assert.IsType<DnsRawData>(record.Data).Data.ToArray());
        }
    }

    [Fact]
    public void ADeclaredLengthBeyondTheValue_KeepsTheRestAsBytes()
    {
        var value = Convert.FromHexString(SambaA)[..^1];

        var record = DnsRecordParser.Parse(value);

        Assert.Equal(DnsRecordType.A, record.Type);
        Assert.True(record.IsMalformed);
        Assert.Equal(new byte[] { 0xC0, 0x00, 0x02 }, Assert.IsType<DnsRawData>(record.Data).Data.ToArray());
    }

    [Fact]
    public void BytesAfterTheDeclaredLength_AreIgnored()
    {
        var record = DnsRecordParser.Parse([.. Convert.FromHexString(SambaA), 0xFF, 0xFF]);

        Assert.Equal("192.0.2.10", record.Data.Text);
        Assert.False(record.IsMalformed);
    }

    [Fact]
    public void EveryTruncationOfEverySambaRecord_IsDecodedWithoutThrowing()
    {
        foreach (var hex in new[] { SambaA, SambaAaaa, SambaNs, SambaCname, SambaPtr, SambaMx, SambaSrv, SambaSoa, SambaTxt, SambaHinfo, SambaTombstone })
        {
            var full = Convert.FromHexString(hex);
            for (var length = 0; length < full.Length; length++)
            {
                var record = DnsRecordParser.Parse(full.AsSpan(0, length));

                Assert.True(record.IsMalformed, $"{record.TypeName} at {length}");
                _ = record.Data.Text;
            }
        }
    }

    [Fact]
    public void RandomInput_NeverThrows()
    {
        var random = new Random(2026);
        for (var i = 0; i < 20_000; i++)
        {
            var bytes = new byte[random.Next(0, 80)];
            random.NextBytes(bytes);
            if (bytes.Length >= 4)
            {
                // Half of the inputs name a type that has a decoder, with a length that fits.
                bytes[0] = (byte)Math.Max(0, bytes.Length - 24);
                bytes[1] = 0;
                if (i % 2 == 0)
                {
                    bytes[2] = (byte)random.Next(0, 60);
                    bytes[3] = 0;
                }
            }

            var record = DnsRecordParser.Parse(bytes);

            Assert.Equal(bytes, record.Raw.ToArray());
            _ = record.Data.Text;
            _ = record.Timestamp;
        }
    }

    [Fact]
    public void ControlCharactersAndInvalidUtf8_AreEscaped()
    {
        // A right-to-left override, a new line, a tab, a NUL, a dot and a backslash inside one label, and a broken byte.
        byte[] label = [.. "a"u8, 0xE2, 0x80, 0xAE, 0x0A, 0x09, 0x00, .. "b.c\\d"u8, 0xFF];
        byte[] name = [(byte)(label.Length + 2), 1, (byte)label.Length, .. label, 0];

        var cname = OfType(DnsRecordType.CNAME, name);
        var txt = OfType(DnsRecordType.TXT, [(byte)label.Length, .. label]);

        Assert.Equal(@"a\226\128\174\010\009\000b\.c\\d\255.", cname.Data.Text);
        Assert.Equal("\"a\\226\\128\\174\\010\\009\\000b.c\\\\d\\255\"", txt.Data.Text);
    }

    [Fact]
    public void TheRootName_IsADot() => Assert.Equal(".", OfType(DnsRecordType.NS, 1, 0, 0).Data.Text);

    [Fact]
    public void TimesBeyondTheCalendar_AreNoTime()
    {
        var record = DnsRecordParser.Parse(FakeDnsData.Record(1, [192, 0, 2, 1], timestamp: uint.MaxValue));
        var tombstone = OfType(DnsRecordType.Tombstone, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x7F);

        Assert.Null(record.Timestamp);
        Assert.False(record.IsStatic);
        Assert.Null(Assert.IsType<DnsTombstoneData>(tombstone.Data).DeletedAt);
    }

    [Theory]
    [InlineData("A", DnsRecordType.A)]
    [InlineData("srv", DnsRecordType.SRV)]
    [InlineData("WINS", DnsRecordType.Wins)]
    [InlineData("TYPE65280", (DnsRecordType)65280)]
    [InlineData("tombstone", DnsRecordType.Tombstone)]
    public void TypeNames_AreReadBack(string text, DnsRecordType type)
    {
        Assert.True(DnsRecordTypes.TryParse(text, out var parsed));
        Assert.Equal(type, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?")]
    [InlineData("TYPE70000")]
    [InlineData("nic")]
    public void OtherTexts_AreNotTypes(string text) => Assert.False(DnsRecordTypes.TryParse(text, out _));

    [Fact]
    public void ToString_ShowsNoData()
    {
        var record = Parse(SambaCname);

        Assert.Equal("DnsRecord(CNAME)", record.ToString());
        Assert.Equal(nameof(DnsNameData), record.Data.ToString());
    }
}
