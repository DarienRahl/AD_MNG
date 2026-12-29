using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Core.GroupPolicy.Security;

namespace AdMng.Core.Tests.EventLogs.Analysis;

/// <summary>The queries of the hardening readiness check (design note e3-hardening-readiness.md 2.2).</summary>
public sealed class HardeningQueriesTests
{
    private static readonly DateTimeOffset To = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void EveryQueryBuilds()
    {
        var from = To.AddDays(-1);
        var queries = HardeningQueries.Security(HardeningParts.All, from, To).Concat(HardeningQueries.DirectoryService(HardeningParts.All, from, To)).ToList();

        Assert.Equal(Enum.GetValues<HardeningQueryKind>(), queries.Select(q => q.Kind).Order());
        foreach (var query in queries)
        {
            Assert.NotEmpty(EventQueryXml.Build(query.Query));
            Assert.Equal(
                query.Kind is HardeningQueryKind.LdapBind or HardeningQueryKind.LdapSummary ? HardeningQueries.DirectoryServiceChannel : "Security",
                query.Query.Channel);
        }
    }

    [Fact]
    public void SecurityQueries_AskForTheWeakValuesOfTheCheckedParts()
    {
        var from = To.AddHours(-1);
        var kerberos = HardeningQueries.Security(HardeningParts.Kerberos, from, To);
        var ntlm = HardeningQueries.Security(HardeningParts.Ntlm, from, To);

        Assert.Equal(
            [HardeningQueryKind.KerberosTicket, HardeningQueryKind.KerberosSessionKey, HardeningQueryKind.KerberosPreAuthentication, HardeningQueryKind.KerberosRefused],
            kerberos.Select(q => q.Kind));
        Assert.Equal([HardeningQueryKind.NtlmLogon, HardeningQueryKind.NtlmValidation], ntlm.Select(q => q.Kind));
        Assert.Empty(HardeningQueries.Security(HardeningParts.Ldap, from, To));
        Assert.Empty(HardeningQueries.Security(HardeningParts.None, from, To));

        var weak = new[] { "0x1", "0x3", "0x17", "0x18" };
        AssertData(kerberos[0], [4768, 4769], "TicketEncryptionType", weak);
        AssertData(kerberos[1], [4768, 4769], "SessionKeyEncryptionType", weak);
        AssertData(kerberos[2], [4768], "PreAuthEncryptionType", weak);
        AssertData(kerberos[3], [4768, 4769], "Status", ["0xE", "0xe"]);
        AssertData(ntlm[0], [4624], "LmPackageName", ["NTLM V1", "NTLM V2", "LM"]);
        Assert.Equal([4776], ntlm[1].Query.EventIds);
        Assert.Empty(ntlm[1].Query.Data);
        Assert.Equal(EventAuditOutcome.Success, ntlm[1].Query.Outcome);
        Assert.All(kerberos.Concat(ntlm), q => Assert.Equal((from, To), (q.Query.From, q.Query.To)));
    }

    [Theory]
    [InlineData(1, 25)]
    [InlineData(24, 25)]
    [InlineData(168, 168)]
    public void LdapSummaries_StartAtLeast25HoursBeforeTheEnd(int rangeHours, int summaryHours)
    {
        var from = To.AddHours(-rangeHours);
        var queries = HardeningQueries.DirectoryService(HardeningParts.Ldap, from, To);

        Assert.Equal([HardeningQueryKind.LdapBind, HardeningQueryKind.LdapSummary], queries.Select(q => q.Kind));
        Assert.Equal([2889], queries[0].Query.EventIds);
        Assert.Equal(from, queries[0].Query.From);
        Assert.Equal([2886, 2887, 2888], queries[1].Query.EventIds);
        Assert.Equal(To.AddHours(-summaryHours), queries[1].Query.From);
        Assert.Equal(To, queries[1].Query.To);
        Assert.Empty(HardeningQueries.DirectoryService(HardeningParts.Kerberos | HardeningParts.Ntlm, from, To));
    }

    [Fact]
    public void Requirements_AreTheAuditSettingsOfTheCheckedParts()
    {
        Assert.Equal(
            [
                (4768, "KerberosAuthenticationService", EventAuditOutcome.Success),
                (4769, "KerberosServiceTicketOperations", EventAuditOutcome.Success),
                (4768, "KerberosAuthenticationService", EventAuditOutcome.Failure),
                (4769, "KerberosServiceTicketOperations", EventAuditOutcome.Failure),
                (4776, "CredentialValidation", EventAuditOutcome.Success),
                (4624, "Logon", EventAuditOutcome.Success),
            ],
            HardeningQueries.Requirements(HardeningParts.All).Select(r => (r.EventId, r.Subcategory.Id, r.Outcome)));
        Assert.Empty(HardeningQueries.Requirements(HardeningParts.Ldap));
        Assert.Equal(2, HardeningQueries.Requirements(HardeningParts.Ntlm).Count);
        Assert.All(HardeningQueries.Requirements(HardeningParts.All), r => Assert.Contains(r.Subcategory, SecuritySettingsCatalog.AuditSubcategories));
    }

    [Fact]
    public void WindowThatEndsBeforeItStarts_IsRejected()
    {
        Assert.Throws<ArgumentException>(() => HardeningQueries.Security(HardeningParts.All, To, To.AddSeconds(-1)));
        Assert.Throws<ArgumentException>(() => HardeningQueries.DirectoryService(HardeningParts.All, To, To.AddSeconds(-1)));
    }

    private static void AssertData(HardeningQuery query, int[] eventIds, string name, string[] values)
    {
        Assert.Equal(eventIds, query.Query.EventIds);
        var condition = Assert.Single(query.Query.Data);
        Assert.Equal(name, condition.Name);
        Assert.Equal(values, condition.Values);
    }
}
