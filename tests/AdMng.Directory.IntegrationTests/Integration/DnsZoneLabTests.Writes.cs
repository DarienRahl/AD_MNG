using System.Globalization;
using System.Net;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Core.Ldap;
using AdMng.Directory.IntegrationTests.Infrastructure;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// Track N, stage N2 (docs/dev/n2-dns-writes.md): records added, changed and deleted through the change plan in zones the
/// test makes with <c>samba-tool dns</c>, read back with <c>samba-tool dns query</c>.
/// </summary>
public sealed partial class DnsZoneLabTests
{
    private static async Task<(DnsZone Forward, DnsZone Reverse)> MakeZones(IDirectorySession session, string forward, string reverse)
    {
        await SambaTools.DnsAsync("zonecreate", [forward], Ct);
        await SambaTools.DnsAsync("zonecreate", [reverse], Ct);
        var catalog = await Catalog(session);
        return (catalog.Zones.Single(z => z.Name == forward), catalog.Zones.Single(z => z.Name == reverse));
    }

    private static async Task<BatchResult> Apply(IDirectorySession session, DnsRecordRequest request)
    {
        var plan = await new DnsRecordPlanner(TimeProvider.System).PlanAsync(session, request, Ct);
        var obj = Assert.Single(plan.Plan.Objects);
        Assert.DoesNotContain(obj.Issues, i => i.Severity == IssueSeverity.Error);
        return await Execute(session, plan.Plan);
    }

    private static async Task<BatchResult> Execute(IDirectorySession session, ChangePlan plan)
    {
        var result = await new BatchExecutor(new InMemoryAuditLog(), TimeProvider.System).ExecuteAsync(session, plan, null, null, Ct);
        var step = Assert.Single(Assert.Single(result.Objects).Changes);
        Assert.True(step.Succeeded, step.ErrorMessage);
        return result;
    }

    private static async Task<List<byte[]>> RecordBytes(IDirectorySession session, DnsZone zone, string name)
    {
        var node = await session.GetAsync(DistinguishedName.Parse(zone.Dn).Child("DC", name).ToString(), ["dnsRecord"], Ct);
        return node is not null && node.TryGet("dnsRecord", out var values) ? [.. values.Cast<byte[]>()] : [];
    }

    private static Task<string> Query(string zone, string name, string type) => SambaTools.DnsAsync("query", [zone, name, type], Ct);

    private static DnsAddressSpec Address(string address) => new(IPAddress.Parse(address));

    [Fact]
    public async Task RecordsWrittenThroughTheChangePlan_AreReadBySambaTool()
    {
        var session = await Session();
        SambaTools.RequireSambaTool();
        var forwardName = $"admngit-wr-{Suffix}.test";
        var octet = Random.Shared.Next(1, 250).ToString(CultureInfo.InvariantCulture);
        var reverseName = $"{octet}.19.198.in-addr.arpa";
        try
        {
            var (forward, reverse) = await MakeZones(session, forwardName, reverseName);
            var address = $"198.19.{octet}.10";

            var added = await Apply(session, DnsRecordRequest.Add(forward.Dn, "www", Address(address), 1200));
            await Apply(session, DnsRecordRequest.Add(forward.Dn, "www", Address("2001:db8::10")));
            await Apply(session, DnsRecordRequest.Add(forward.Dn, "alias", new DnsHostSpec(DnsRecordType.CNAME, $"www.{forwardName}.")));
            await Apply(session, DnsRecordRequest.Add(forward.Dn, "opis", new DnsTextSpec(["v=spf1 -all", "Zażółć gęślą jaźń"])));
            await Apply(session, DnsRecordRequest.Add(forward.Dn, "@", new DnsMxSpec(10, $"www.{forwardName}.")));
            await Apply(session, DnsRecordRequest.Add(forward.Dn, "_ldap._tcp", new DnsSrvSpec(0, 100, 389, $"www.{forwardName}.")));
            await Apply(session, DnsRecordRequest.Add(reverse.Dn, "10", new DnsHostSpec(DnsRecordType.PTR, $"www.{forwardName}.")));

            var www = await Query(forwardName, "www", "ALL");
            Assert.Contains($"A: {address}", www, StringComparison.Ordinal);
            Assert.Contains("AAAA: 2001:0db8:0000:0000:0000:0000:0000:0010", www, StringComparison.Ordinal);
            Assert.Contains("ttl=1200", www, StringComparison.Ordinal);
            Assert.Contains($"CNAME: www.{forwardName}.", await Query(forwardName, "alias", "CNAME"), StringComparison.Ordinal);
            var text = await Query(forwardName, "opis", "TXT");
            Assert.Contains("v=spf1 -all", text, StringComparison.Ordinal);
            Assert.Contains("Zażółć gęślą jaźń", text, StringComparison.Ordinal);
            Assert.Contains($"MX: www.{forwardName}. (10)", await Query(forwardName, "@", "MX"), StringComparison.Ordinal);
            Assert.Contains($"SRV: www.{forwardName}. (389, 0, 100)", await Query(forwardName, "_ldap._tcp", "SRV"), StringComparison.Ordinal);
            // samba-tool prints a PTR target without its final dot.
            Assert.Contains($"PTR: www.{forwardName} (", await Query(reverseName, "10", "PTR"), StringComparison.Ordinal);
            Assert.Single(await Nodes(session, forward, "www." + forwardName));

            // Change, then undo: the old bytes come back.
            var before = await RecordBytes(session, forward, "www");
            var changed = await Apply(session, DnsRecordRequest.Change(
                forward.Dn, added.Objects[0].FinalDn, before.Single(v => DnsRecordParser.Parse(v).Type == DnsRecordType.A), Address($"198.19.{octet}.11")));
            Assert.Contains($"A: 198.19.{octet}.11", await Query(forwardName, "www", "A"), StringComparison.Ordinal);
            await Execute(session, new RollbackPlanner().CreateRollbackPlan(changed));
            Assert.Equal(
                before.Select(Convert.ToHexString).Order(StringComparer.Ordinal),
                (await RecordBytes(session, forward, "www")).Select(Convert.ToHexString).Order(StringComparer.Ordinal));

            // The last record becomes a tombstone, the undo restores it.
            var alias = await RecordBytes(session, forward, "alias");
            var aliasDn = DistinguishedName.Parse(forward.Dn).Child("DC", "alias").ToString();
            var deleted = await Apply(session, DnsRecordRequest.Delete(forward.Dn, aliasDn, alias[0]));
            var node = Assert.Single(await Nodes(session, forward, "alias." + forwardName));
            Assert.True(node.IsTombstoned);
            Assert.DoesNotContain("Name=alias", await Query(forwardName, "@", "ALL"), StringComparison.Ordinal);
            await Execute(session, new RollbackPlanner().CreateRollbackPlan(deleted));
            Assert.Contains($"CNAME: www.{forwardName}.", await Query(forwardName, "alias", "CNAME"), StringComparison.Ordinal);

            // Adding to the deleted name of another record brings it back.
            var opis = await RecordBytes(session, forward, "opis");
            var opisDn = DistinguishedName.Parse(forward.Dn).Child("DC", "opis").ToString();
            await Apply(session, DnsRecordRequest.Delete(forward.Dn, opisDn, opis[0]));
            await Apply(session, DnsRecordRequest.Add(forward.Dn, "opis", Address($"198.19.{octet}.30")));
            Assert.Contains($"A: 198.19.{octet}.30", await Query(forwardName, "opis", "ALL"), StringComparison.Ordinal);
        }
        finally
        {
            await Remove(forwardName);
            await Remove(reverseName);
        }
    }

    [Fact]
    public async Task ARecordChangedMeanwhileBySambaTool_IsAConflict()
    {
        var session = await Session();
        SambaTools.RequireSambaTool();
        var forwardName = $"admngit-cf-{Suffix}.test";
        try
        {
            await SambaTools.DnsAsync("zonecreate", [forwardName], Ct);
            var zone = (await Catalog(session)).Zones.Single(z => z.Name == forwardName);
            await SambaTools.DnsAsync("add", [forwardName, "serwer", "A", "198.51.100.1"], Ct);
            var values = await RecordBytes(session, zone, "serwer");
            var dn = DistinguishedName.Parse(zone.Dn).Child("DC", "serwer").ToString();
            var plan = await new DnsRecordPlanner(TimeProvider.System).PlanAsync(
                session, DnsRecordRequest.Change(zone.Dn, dn, values[0], Address("198.51.100.2")), Ct);

            await SambaTools.DnsAsync("add", [forwardName, "serwer", "A", "198.51.100.3"], Ct);
            var result = await new BatchExecutor(new InMemoryAuditLog(), TimeProvider.System).ExecuteAsync(session, plan.Plan, null, null, Ct);

            var step = Assert.Single(Assert.Single(result.Objects).Changes);
            Assert.False(step.Succeeded);
            Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, step.ErrorMessage, StringComparison.Ordinal);
            var query = await Query(forwardName, "serwer", "A");
            Assert.Contains("A: 198.51.100.1", query, StringComparison.Ordinal);
            Assert.DoesNotContain("A: 198.51.100.2", query, StringComparison.Ordinal);
        }
        finally
        {
            await Remove(forwardName);
        }
    }
}
