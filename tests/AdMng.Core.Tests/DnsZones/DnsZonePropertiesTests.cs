using System.Net;
using AdMng.Core.DnsZones;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones;

/// <summary><c>dNSProperty</c> values: the ones marked "Samba" were produced by Samba's <c>samba.dcerpc.dnsp</c> packer.</summary>
public class DnsZonePropertiesTests
{
    private const string SambaType = "04000000000000000000000001000000010000000400000000000000";
    private const string SambaUpdate = "01000000000000000000000001000000020000000200000000";
    private const string SambaAging = "04000000000000000000000001000000400000000100000000000000";
    private const string SambaNoRefresh = "04000000000000000000000001000000100000004800000000000000";
    private const string SambaRefresh = "04000000000000000000000001000000200000006000000000000000";
    private const string SambaEnabled = "04000000000000000000000001000000120000002075380000000000";
    private const string SambaScavenging = "0c0000000000000000000000010000001100000002000000c0000235c000023600000000";
    private const string SambaMasters = "0c0000000000000000000000010000008100000002000000c0000235c000023600000000";

    private static DnsZoneProperties Parse(params IEnumerable<string> values) =>
        DnsZoneProperties.Parse(values.Select(v => (ReadOnlyMemory<byte>)Convert.FromHexString(v)));

    private static DnsZoneProperties Parse(params byte[][] values) =>
        DnsZoneProperties.Parse(values.Select(v => (ReadOnlyMemory<byte>)v));

    [Fact]
    public void TheSambaProperties_AreRead()
    {
        var properties = Parse(SambaType, SambaUpdate, SambaAging, SambaNoRefresh, SambaRefresh, SambaEnabled, SambaScavenging, SambaMasters);

        Assert.Equal(DnsZoneType.Forwarder, properties.ZoneType);
        Assert.Equal(DnsDynamicUpdate.SecureOnly, properties.DynamicUpdate);
        Assert.True(properties.AgingEnabled);
        Assert.Equal(TimeSpan.FromHours(72), properties.NoRefreshInterval);
        Assert.Equal(TimeSpan.FromHours(96), properties.RefreshInterval);
        Assert.Equal(new DateTimeOffset(2023, 2, 4, 16, 0, 0, TimeSpan.Zero), properties.ScavengeableAfter);
        Assert.Equal(["192.0.2.53", "192.0.2.54"], properties.ScavengingServers.Select(a => a.ToString()));
        Assert.Equal(["192.0.2.53", "192.0.2.54"], properties.MasterServers.Select(a => a.ToString()));
        Assert.Empty(properties.OtherProperties);
    }

    [Fact]
    public void TheAddressArray_WinsOverTheIPv4List()
    {
        var properties = Parse(
            FakeDnsData.Property(0x81, FakeDnsData.Ip4Array("192.0.2.1")),
            FakeDnsData.Property(0x91, FakeDnsData.AddressArray("192.0.2.2", "2001:db8::53")),
            FakeDnsData.Property(0x90, FakeDnsData.AddressArray("192.0.2.3")),
            FakeDnsData.Property(0x11, FakeDnsData.Ip4Array("192.0.2.4")));

        Assert.Equal([IPAddress.Parse("192.0.2.2"), IPAddress.Parse("2001:db8::53")], properties.MasterServers);
        Assert.Equal([IPAddress.Parse("192.0.2.3")], properties.ScavengingServers);
    }

    [Fact]
    public void TheAddressArrayBytes_AreTheOnesSambaReads()
    {
        // The layout samba.dcerpc.dnsp.DnsProperty unpacks: 32-byte header, then 64-byte addresses (IPv4 at 4, IPv6 at 8).
        var array = FakeDnsData.AddressArray("192.0.2.10", "2001:db8::10");

        Assert.Equal(32 + (2 * 64), array.Length);
        Assert.Equal("0200000002000000", Convert.ToHexString(array, 0, 8));
        Assert.Equal("02000035C000020A", Convert.ToHexString(array, 32, 8));
        Assert.Equal("170000350000000020010DB8", Convert.ToHexString(array, 96, 12));
    }

    [Fact]
    public void UnknownNumbers_AreKept()
    {
        var properties = Parse(FakeDnsData.Property(0x08, [1, 2, 3, 4, 5, 6, 7, 8]), FakeDnsData.Property(0x83, 1u));

        Assert.Equal([0x08u, 0x83u], properties.OtherProperties.Select(p => p.Id));
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, properties.OtherProperties[0].Data.ToArray());
        Assert.Null(properties.ZoneType);
    }

    [Fact]
    public void EmptyAndShortValues_AreIgnored()
    {
        var whole = FakeDnsData.Property(0x01, 1u);
        var properties = Parse(
            [],
            whole[..19],
            FakeDnsData.Property(0x02, []),
            FakeDnsData.Property(0x40, [1, 0]),     // 2 bytes are no number
            whole[..22],                            // the data length exceeds the value
            FakeDnsData.Property(0x91, [1, 0, 0]),  // too short for an address array
            FakeDnsData.Property(0x81, [1]));       // too short for an IPv4 array

        Assert.Null(properties.ZoneType);
        Assert.Null(properties.DynamicUpdate);
        Assert.False(properties.AgingEnabled);
        Assert.Empty(properties.MasterServers);
    }

    [Fact]
    public void ACountBeyondTheArray_ReadsOnlyWhatIsThere()
    {
        var properties = Parse(FakeDnsData.Property(0x81, [200, 0, 0, 0, 192, 0, 2, 1, 9]));

        Assert.Equal([IPAddress.Parse("192.0.2.1")], properties.MasterServers);
    }

    [Fact]
    public void HugeIntervals_AreCapped_AndRandomInputNeverThrows()
    {
        var properties = Parse(FakeDnsData.Property(0x10, uint.MaxValue), FakeDnsData.Property(0x12, uint.MaxValue));
        Assert.Equal(TimeSpan.FromHours(1_000_000), properties.NoRefreshInterval);
        Assert.Null(properties.ScavengeableAfter);

        var random = new Random(2026);
        for (var i = 0; i < 5_000; i++)
        {
            var bytes = new byte[random.Next(0, 120)];
            random.NextBytes(bytes);
            if (bytes.Length >= 20)
            {
                BitConverter.TryWriteBytes(bytes.AsSpan(0, 4), (uint)random.Next(0, bytes.Length - 19));
                BitConverter.TryWriteBytes(bytes.AsSpan(16, 4), (uint)random.Next(0, 0x95));
            }

            _ = Parse(bytes);
        }
    }

    [Fact]
    public void ToString_ShowsCountsOnly() =>
        Assert.Equal("DnsZoneProperties(Forwarder, 2 masters, 0 other)", Parse(SambaType, SambaMasters).ToString());
}
