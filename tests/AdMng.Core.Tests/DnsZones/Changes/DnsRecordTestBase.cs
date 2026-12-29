using System.Net;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Core.Ldap;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones.Changes;

/// <summary>The sample zones of <see cref="FakeDirectoryBuilder.AddSampleDns"/> and the planner and executor on them.</summary>
public abstract class DnsRecordTestBase
{
    protected static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    protected DnsRecordTestBase()
    {
        Time = new ManualTimeProvider(FakeDirectoryBuilder.DnsSampleNow);
        Builder = new FakeDirectoryBuilder(timeProvider: Time);
        Sample = Builder.AddSampleDns();
    }

    protected ManualTimeProvider Time { get; }

    protected FakeDirectoryBuilder Builder { get; }

    protected SampleDns Sample { get; }

    protected InMemoryAuditLog Audit { get; } = new();

    protected FakeDirectorySession Session => Builder.Session;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected static string NodeDn(string zoneDn, string name) => DistinguishedName.Parse(zoneDn).Child("DC", name).ToString();

    /// <summary>The <c>dnsRecord</c> values of a node, as bytes.</summary>
    protected List<byte[]> Records(string nodeDn) =>
        Session.Snapshot(nodeDn) is { } node && node.TryGet("dnsRecord", out var values) ? [.. values.Cast<byte[]>()] : [];

    protected string? Tombstoned(string nodeDn) => Session.Snapshot(nodeDn)?.GetString("dNSTombstoned");

    protected byte[] ValueOf(string nodeDn, DnsRecordType type) =>
        Records(nodeDn).Single(value => DnsRecordParser.Parse(value).Type == type);

    protected static string[] Texts(IEnumerable<ReadOnlyMemory<byte>> values) =>
        [.. values.Select(v => DnsRecordParser.Parse(v.Span)).Select(r => $"{r.TypeName} {r.Data.Text}")];

    protected static string[] Texts(IEnumerable<byte[]> values) => Texts(values.Select(v => (ReadOnlyMemory<byte>)v));

    protected static DnsAddressSpec Address(string address) => new(IPAddress.Parse(address));

    protected Task<DnsRecordPlan> PlanAsync(DnsRecordRequest request) => new DnsRecordPlanner(Time).PlanAsync(Session, request, Ct);

    protected Task<DnsRecordPlan> AddAsync(string zoneDn, string name, DnsRecordSpec spec, uint? ttl = null) =>
        PlanAsync(DnsRecordRequest.Add(zoneDn, name, spec, ttl));

    protected Task<DnsRecordPlan> ChangeAsync(string zoneDn, string name, byte[] old, DnsRecordSpec spec, uint? ttl = null) =>
        PlanAsync(DnsRecordRequest.Change(zoneDn, NodeDn(zoneDn, name), old, spec, ttl));

    protected Task<DnsRecordPlan> DeleteAsync(string zoneDn, string name, byte[] old) =>
        PlanAsync(DnsRecordRequest.Delete(zoneDn, NodeDn(zoneDn, name), old));

    protected Task<BatchResult> ExecuteAsync(ChangePlan plan) => new BatchExecutor(Audit, Time).ExecuteAsync(Session, plan, Fast, null, Ct);

    protected static ObjectPlan Object(DnsRecordPlan plan) => Assert.Single(plan.Plan.Objects);

    protected static DnsRecordChange Step(DnsRecordPlan plan)
    {
        var step = Assert.Single(Object(plan).Changes);
        Assert.Equal(ChangeAction.WriteDnsRecords, step.Action);
        return Assert.IsType<DnsRecordChange>(step.Dns);
    }

    protected static string[] Codes(DnsRecordPlan plan) => [.. Object(plan).Issues.Select(i => i.Code)];

    protected static string[] Errors(DnsRecordPlan plan) =>
        [.. Object(plan).Issues.Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code)];
}
