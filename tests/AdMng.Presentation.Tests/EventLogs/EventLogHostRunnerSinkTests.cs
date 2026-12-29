using System.Collections.Concurrent;
using AdMng.Core.EventLogs;
using AdMng.Presentation.EventLogs;
using AdMng.Testing.EventLogs;

namespace AdMng.Presentation.Tests.EventLogs;

/// <summary>The optional sink of <see cref="EventLogHostRunner"/> (design note e3-hardening-readiness.md 6).</summary>
public class EventLogHostRunnerSinkTests
{
    private const string Jan = EventLogSamples.JanKowalski;

    private static EventLogQuery Query(params int[] eventIds) => new()
    {
        Channel = "Security",
        From = EventLogSamples.Morning.AddDays(-1),
        To = EventLogSamples.Morning.AddDays(1),
        EventIds = eventIds,
    };

    private static async Task<(EventLogHarness Harness, List<EventLogTarget> Targets, EventLogQuery Granted, EventLogQuery Failed)> CreateAsync()
    {
        var harness = await EventLogHarness.CreateAsync();
        harness.Connector.Add(
            EventLogSamples.TicketGranted(EventLogSamples.Dc01, 1, EventLogSamples.Morning, Jan, EventLogSamples.WawPc001Ip),
            EventLogSamples.TicketGranted(EventLogSamples.Dc02, 2, EventLogSamples.Morning.AddMinutes(1), Jan, EventLogSamples.WawPc001Ip),
            EventLogSamples.KerberosPreAuthFailed(EventLogSamples.Dc01, 3, EventLogSamples.Morning.AddMinutes(2), Jan, EventLogSamples.WawPc001Ip));
        var granted = Query(4768);
        var failed = Query(4771);
        List<EventLogTarget> targets = [new(EventLogHarness.Dc01, [granted, failed]), new(EventLogHarness.Dc02, [granted, failed])];
        return (harness, targets, granted, failed);
    }

    [Fact]
    public async Task WithoutASink_TheRecordsAreKept()
    {
        var (harness, targets, _, _) = await CreateAsync();

        var result = await harness.Services.CreateRunner().RunAsync(harness.Session, targets, null, TestContext.Current.CancellationToken);

        Assert.Equal(3, result.Records.Count);
        Assert.Equal((0, 0, 3), (result.Dropped, result.Delivered, result.Total));
        Assert.Equal([2, 1], result.Hosts.Select(h => h.Records));
    }

    [Fact]
    public async Task WithASink_EveryRecordGoesToIt_WithItsQueryObject_AndNoneIsKeptOrDropped()
    {
        var (harness, targets, granted, failed) = await CreateAsync();
        var seen = new ConcurrentBag<(EventLogQuery Query, long RecordId, string Host)>();

        // A limit of one record would drop with the buffer: the sink sees every record.
        var result = await harness.Services.CreateRunner(1).RunAsync(harness.Session, targets, null, TestContext.Current.CancellationToken,
            sink: (query, record) => seen.Add((query, record.RecordId, record.Host)));

        Assert.Empty(result.Records);
        Assert.Equal((0, 3, 3), (result.Dropped, result.Delivered, result.Total));
        Assert.Equal([2, 1], result.Hosts.Select(h => h.Records));
        Assert.Equal(3, seen.Count);
        Assert.All(seen, s => Assert.True(ReferenceEquals(s.Query, s.RecordId == 3 ? failed : granted)));
        Assert.Contains(seen, s => s.Host == EventLogHarness.Dc02);
        Assert.Equal(0, harness.Connector.OpenReaders);
    }
}
