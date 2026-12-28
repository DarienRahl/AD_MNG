using AdMng.Core.Directory;
using AdMng.Core.DnsZones.Review;
using AdMng.Core.Ldap;
using AdMng.Core.Pki;
using AdMng.Directory.IntegrationTests.Infrastructure;
using AdMng.Testing;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>Track N, stage N1b (docs/dev/n1b-dns-security.md): the security review against the lab's zones.</summary>
public sealed partial class DnsZoneLabTests
{
    private static async Task<DnsReviewResult> ReviewAsync(IDirectorySession session) =>
        DnsReviewAnalyzer.Analyze(await DnsReviewReader.ReadAsync(session, new DnsReviewOptions(), DateTimeOffset.UtcNow, null, Ct));

    [Fact]
    public async Task TheProvisionedZones_HaveNoFalsePermissionFindings()
    {
        var session = await Session();
        var provisioned = new[] { LabSettings.DomainDns, $"_msdcs.{LabSettings.DomainDns}", "RootDNSServers" };

        var result = await ReviewAsync(session);

        Assert.DoesNotContain(result.Findings, f => provisioned.Contains(f.ZoneName, StringComparer.OrdinalIgnoreCase)
            && f.Category is DnsFindingCategory.Permissions or DnsFindingCategory.DynamicUpdates
            && f.Severity > PkiFindingSeverity.Info);
        Assert.DoesNotContain(result.Notices, n => n.Code is DnsReviewNoticeCode.ZoneAclNotRead or DnsReviewNoticeCode.ZoneOwnerNotRead
            or DnsReviewNoticeCode.RecordAclNotRead or DnsReviewNoticeCode.ZoneRecordsNotRead or DnsReviewNoticeCode.DnsAdminsNotFound
            or DnsReviewNoticeCode.DnsUpdateProxyNotFound or DnsReviewNoticeCode.ForestDomainsNotRead or DnsReviewNoticeCode.DomainSidNotRead);
        Assert.True(result.ZonesChecked >= provisioned.Length);
        Assert.True(result.RecordsChecked > 0);
    }

    [Fact]
    public async Task AZoneWithWeakSettings_GivesTheExpectedCodes()
    {
        var session = await Session();
        SambaTools.RequireSambaTool();
        var name = $"admngit-rv-{Suffix}.test";
        var zoneDn = DistinguishedName.Parse(DomainDnsZonesContainer).Child("DC", name).ToString();
        var wildcardDn = DistinguishedName.Parse(zoneDn).Child("DC", "*").ToString();
        var apexDn = DistinguishedName.Parse(zoneDn).Child("DC", "@").ToString();
        using var tools = SambaTools.Create();
        try
        {
            await session.AddAsync(zoneDn, Values(("objectClass", ["top", "dnsZone"]),
                ("dNSProperty", [FakeDnsData.Property(0x01, 1u), FakeDnsData.Property(0x02, [1])])), Ct);
            await session.AddAsync(apexDn, Values(("objectClass", ["top", "dnsNode"]),
                ("dnsRecord", [FakeDnsData.Ns($"dc01.{LabSettings.DomainDns}")])), Ct);
            await session.AddAsync(wildcardDn, Values(("objectClass", ["top", "dnsNode"]),
                ("dnsRecord", [FakeDnsData.A("198.51.100.99")])), Ct);

            // Authenticated Users may write the zone and, through inheritance, its records.
            await tools.AddAceAsync(zoneDn, "(A;CI;WP;;;AU)", Ct);

            var result = await ReviewAsync(session);

            var codes = result.Findings.Where(f => DistinguishedName.AreEqual(f.ZoneDn, zoneDn))
                .Select(f => (f.Code, f.RecordName, f.Severity))
                .ToList();
            Assert.Contains((DnsFindingCodes.NonsecureDynamicUpdate, null, PkiFindingSeverity.High), codes);
            Assert.Contains((DnsFindingCodes.ZoneWritableByBroad, null, PkiFindingSeverity.High), codes);
            Assert.Contains((DnsFindingCodes.ProtectionRecordAnswers, "*", PkiFindingSeverity.High), codes);
            Assert.Contains((DnsFindingCodes.ProtectionRecordMissing, "wpad", PkiFindingSeverity.Low), codes);
            Assert.DoesNotContain(codes, c => c.Code == DnsFindingCodes.ProtectionRecordMissing && c.RecordName == "*");

            // From the record's own access list: the DC put the zone's inheritable entry there.
            var answers = result.Findings.Single(f => f.Code == DnsFindingCodes.ProtectionRecordAnswers && DistinguishedName.AreEqual(f.ZoneDn, zoneDn));
            Assert.Contains(answers.Principals, p => p.Sid == "S-1-5-11");
        }
        finally
        {
            await Delete(session, zoneDn);
        }
    }
}
