using AdMng.Core.DnsZones;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones;

public class DnsAgingTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static DnsRecord Record(DateTimeOffset? timestamp) => DnsRecordParser.Parse(
        FakeDnsData.A("192.0.2.1", timestamp: timestamp is { } t ? FakeDnsData.Hours(t) : 0));

    private static DnsZoneProperties Zone(bool aging = true, uint? noRefresh = 24, uint? refresh = 48, DateTimeOffset? after = null)
    {
        var values = new List<byte[]> { FakeDnsData.Property(0x40, aging ? 1u : 0u) };
        if (noRefresh is { } n)
        {
            values.Add(FakeDnsData.Property(0x10, n));
        }

        if (refresh is { } r)
        {
            values.Add(FakeDnsData.Property(0x20, r));
        }

        if (after is { } a)
        {
            values.Add(FakeDnsData.Property(0x12, FakeDnsData.Hours(a)));
        }

        return DnsZoneProperties.Parse(values.Select(v => (ReadOnlyMemory<byte>)v));
    }

    [Fact]
    public void ARecordOlderThanNoRefreshPlusRefresh_IsStale()
    {
        var stale = DnsAging.Evaluate(Record(Now.AddHours(-73)), Zone(), Now);
        var fresh = DnsAging.Evaluate(Record(Now.AddHours(-71)), Zone(), Now);
        var exactly = DnsAging.Evaluate(Record(Now.AddHours(-72)), Zone(), Now);

        Assert.Equal(new DnsAgingState(true, Now.AddHours(-1)), stale);
        Assert.Equal(new DnsAgingState(false, Now.AddHours(1)), fresh);
        Assert.Equal(new DnsAgingState(false, Now), exactly);
    }

    [Fact]
    public void TheZoneDateLaterThanTheRecords_Wins()
    {
        var later = Now.AddDays(3);

        var state = DnsAging.Evaluate(Record(Now.AddDays(-100)), Zone(after: later), Now);
        var past = DnsAging.Evaluate(Record(Now.AddDays(-100)), Zone(after: Now.AddDays(-99)), Now);

        Assert.Equal(new DnsAgingState(false, later), state);
        Assert.Equal(new DnsAgingState(true, Now.AddDays(-97)), past);
    }

    [Fact]
    public void MissingIntervals_Are168Hours()
    {
        var zone = Zone(noRefresh: null, refresh: null);

        Assert.True(DnsAging.Evaluate(Record(Now.AddHours(-337)), zone, Now).IsStale);
        Assert.False(DnsAging.Evaluate(Record(Now.AddHours(-335)), zone, Now).IsStale);
    }

    [Fact]
    public void AgingOff_AStaticRecord_OrATombstone_IsNeverStale()
    {
        var old = Record(Now.AddDays(-1000));
        var tombstone = DnsRecordParser.Parse(FakeDnsData.Tombstone(Now.AddDays(-1000)));

        Assert.Equal(default, DnsAging.Evaluate(old, Zone(aging: false), Now));
        Assert.Equal(default, DnsAging.Evaluate(old, DnsZoneProperties.Empty, Now));
        Assert.Equal(default, DnsAging.Evaluate(Record(null), Zone(), Now));
        Assert.Equal(default, DnsAging.Evaluate(tombstone, Zone(), Now));
    }
}
