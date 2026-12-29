using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Review;
using AdMng.Core.Model;
using AdMng.Core.Pki;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones.Review;

public class DnsReviewTests
{
    private const byte Inherit = SecurityDescriptorAce.ContainerInheritFlag;

    private static readonly string Other = "S-1-5-21-999999999-888888888-777777777-1101";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (FakeDirectoryBuilder Builder, SampleDnsReview Sample) Lab()
    {
        var builder = new FakeDirectoryBuilder();
        return (builder, builder.AddSampleDnsReview());
    }

    private static Task<DnsReviewSnapshot> Read(FakeDirectoryBuilder builder, DnsReviewOptions? options = null) =>
        DnsReviewReader.ReadAsync(builder.Session, options ?? new DnsReviewOptions(), FakeDirectoryBuilder.DnsSampleNow, null, Ct);

    private static async Task<DnsReviewResult> Review(FakeDirectoryBuilder builder, DnsReviewOptions? options = null) =>
        DnsReviewAnalyzer.Analyze(await Read(builder, options));

    private static List<DnsFinding> Of(DnsReviewResult result, string code) => [.. result.Findings.Where(f => f.Code == code)];

    private static List<DnsFinding> Of(DnsReviewResult result, string code, string zone) =>
        [.. result.Findings.Where(f => f.Code == code && f.ZoneName == zone)];

    private static IEnumerable<string> Notices(DnsReviewResult result) =>
        result.Notices.Select(n => $"{n.Code} {string.Join(' ', n.Arguments)}".TrimEnd());

    private static string AdminsSid(FakeDirectoryBuilder builder) => $"{builder.DomainSid}-{WellKnownRids.DomainAdmins}";

    private static string Sid(FakeDirectoryBuilder builder, string dn) => builder.Session.Snapshot(dn)!.ObjectSid!;

    /// <summary>A zone whose only entries are the administrators' and, optionally, <paramref name="aces"/>.</summary>
    private static void Zone(FakeDirectoryBuilder builder, string zoneDn, params FakeAce[] aces) =>
        builder.Session.SeedAttributes(zoneDn, new Dictionary<string, object?>
        {
            [Attr.NtSecurityDescriptor] = FakeSecurityDescriptor.Build(AdminsSid(builder), null, [FakeAce.FullControl(AdminsSid(builder)), .. aces]),
        });

    private static void Properties(FakeDirectoryBuilder builder, string zoneDn, byte update) =>
        builder.Session.SetValues(zoneDn, "dNSProperty", FakeDnsData.Property(0x01, 1u), FakeDnsData.Property(0x02, [update]));

    private static string Node(string zoneDn, string name) => $"DC={name},{zoneDn}";

    [Fact]
    public async Task TheSampleForest_GivesExactlyTheExpectedFindings()
    {
        var (builder, sample) = Lab();

        var result = await Review(builder);

        Assert.Equal(
            [
                "High DnsAdminsMembers",
                "High NonsecureDynamicUpdate 2.0.192.in-addr.arpa",
                "High ProtectionRecordAnswers contoso.test *",
                "High RecordsWritableByBroad contoso.test",
                "High ZoneWritableByBroad stara-firma.test",
                "Medium DnsUpdateProxyMembers",
                "Medium SensitiveRecordWritable aplikacje.test @",
                "Medium ZoneDelegated aplikacje.test",
                "Medium ZoneOwnerUnexpected aplikacje.test",
                "Low AgingOffStaleRecords 2.0.192.in-addr.arpa",
                "Low ProtectionRecordMissing aplikacje.test *",
                "Low ProtectionRecordMissing aplikacje.test wpad",
                "Low ProtectionRecordMissing contoso.test wpad",
                "Low ProtectionRecordMissing stara-firma.test *",
                "Low ProtectionRecordMissing stara-firma.test wpad",
                "Info AccountsCanCreateRecords 2.0.192.in-addr.arpa",
                "Info AccountsCanCreateRecords _msdcs.contoso.test",
                "Info AccountsCanCreateRecords aplikacje.test",
                "Info AccountsCanCreateRecords contoso.test",
            ],
            result.Findings
                .Select(f => $"{f.Severity} {f.Code} {f.ZoneName} {f.RecordName}".TrimEnd())
                .OrderByDescending(s => Enum.Parse<PkiFindingSeverity>(s.Split(' ')[0]))
                .ThenBy(s => s.Split(' ', 2)[1], StringComparer.Ordinal)
                .ToList());
        Assert.Equal(7, result.ZonesChecked);
        Assert.True(result.RecordsChecked > 0);
        Assert.Empty(builder.Session.Writes);
        Assert.Equal(sample.Dns.ForwardZone, Of(result, DnsFindingCodes.RecordsWritableByBroad)[0].ZoneDn);
    }

    [Fact]
    public async Task TheFindings_CarryZoneRecordArgumentsAndPrincipals()
    {
        var (builder, sample) = Lab();

        var result = await Review(builder);

        var delegated = Assert.Single(Of(result, DnsFindingCodes.ZoneDelegated));
        Assert.Equal(DnsFindingCategory.Permissions, delegated.Category);
        Assert.Equal(["aplikacje.test"], delegated.Arguments);
        var principal = Assert.Single(delegated.Principals);
        Assert.Equal(("GG_DNS_Strefy", nameof(DnsRight.WriteProperties), PrincipalClass.Other, -1, true),
            (principal.Name, principal.Right, principal.Class, principal.AccountCount, principal.IsResolved));
        Assert.Equal(1, delegated.TotalCount);
        Assert.Equal(DnsFindingNotes.AppliesToRecords, delegated.Notes);
        Assert.Equal(sample.ZoneEditors, result.Trustees[principal.Sid].Dn);

        var owner = Assert.Single(Of(result, DnsFindingCodes.ZoneOwnerUnexpected));
        Assert.Equal(["aplikacje.test", "Ewa Błaszczyk"], owner.Arguments);
        Assert.Equal(sample.EwaBlaszczyk, result.Trustees[sample.EwaSid].Dn);

        var writable = Assert.Single(Of(result, DnsFindingCodes.ZoneWritableByBroad));
        Assert.Equal(DnsFindingNotes.AppliesToRecords, writable.Notes);
        Assert.Equal(
            [("S-1-5-11", nameof(DnsRight.WriteProperties)), ("S-1-5-11", nameof(DnsRight.CreateRecords))],
            writable.Principals.Select(p => (p.Sid, p.Right!)));

        var records = Assert.Single(Of(result, DnsFindingCodes.RecordsWritableByBroad));
        Assert.Equal(["contoso.test", "1"], records.Arguments);
        Assert.Equal(["waw-pc002.contoso.test"], records.Examples);
        Assert.Equal(1, records.TotalCount);

        var answers = Assert.Single(Of(result, DnsFindingCodes.ProtectionRecordAnswers));
        Assert.Equal(["contoso.test", "*", "A"], answers.Arguments);
        Assert.Equal(sample.Dns.ComputerSid, Assert.Single(answers.Principals).Sid);

        var missing = Of(result, DnsFindingCodes.ProtectionRecordMissing);
        Assert.All(missing, f => Assert.Equal(f.RecordName == "wpad" ? DnsFindingNotes.QueryBlockListMayBlock : DnsFindingNotes.None, f.Notes));

        var aging = Assert.Single(Of(result, DnsFindingCodes.AgingOffStaleRecords));
        Assert.Equal(["2.0.192.in-addr.arpa", "2"], aging.Arguments);
        Assert.Equal(
            ["30.2.0.192.in-addr.arpa", "31.2.0.192.in-addr.arpa"],
            aging.Examples.Order(StringComparer.Ordinal));

        var create = Of(result, DnsFindingCodes.AccountsCanCreateRecords, "contoso.test");
        Assert.Equal(DnsFindingNotes.FactorySetting, Assert.Single(create).Notes);

        var admins = Assert.Single(Of(result, DnsFindingCodes.DnsAdminsMembers));
        Assert.Equal((DnsFindingCategory.Groups, sample.DnsAdmins, 2), (admins.Category, admins.GroupDn, admins.TotalCount));
        Assert.Equal(["DnsAdmins", "2"], admins.Arguments);
        var henryk = admins.Members.Single(m => m.Dn == sample.HenrykZulawski);
        Assert.Equal((ObjectKind.User, false, false, false), (henryk.Kind, henryk.IsBroad, henryk.IsTier0Otherwise, henryk.IsDomainController));
        Assert.Equal(["Henryk Żuławski", "GG_DNS_Operatorzy", "DnsAdmins"], henryk.Path.Select(s => s.Name));
        Assert.True(admins.Members.Single(m => m.Dn == builder.AdministratorDn).IsTier0Otherwise);
        Assert.Equal(henryk, admins.Members[0]);

        var proxy = Assert.Single(Of(result, DnsFindingCodes.DnsUpdateProxyMembers));
        Assert.Equal(sample.DhcpServer, Assert.Single(proxy.Members).Dn);
    }

    [Fact]
    public async Task WhatCouldNotBeChecked_IsSaid()
    {
        var (builder, _) = Lab();

        var result = await Review(builder);

        Assert.Equal(
            [
                "DynamicUpdateNotKnown aplikacje.test",
                "DynamicUpdateNotKnown stara-firma.test",
                "NamesOutsideDomainNotJudged 2.0.192.in-addr.arpa 1",
                "PartitionNotHeld DomainDnsZones.oddzial.contoso.test DC02, DC03",
                "RecordsWithoutData contoso.test 1",
            ],
            Notices(result).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ACleanZone_WithFactoryLists_GivesOnlyInformation()
    {
        var (builder, sample) = Lab();

        var result = await Review(builder);

        var msdcs = result.Findings.Where(f => f.ZoneDn == sample.Dns.MsdcsZone).ToList();
        Assert.Equal([DnsFindingCodes.AccountsCanCreateRecords], msdcs.Select(f => f.Code));
        Assert.All(msdcs, f => Assert.Equal(PkiFindingSeverity.Info, f.Severity));
    }

    [Fact]
    public async Task NonsecureUpdates_AreCriticalForTheDomainZoneAndMsdcs()
    {
        var (builder, sample) = Lab();
        Properties(builder, sample.Dns.ForwardZone, 1);
        Properties(builder, sample.Dns.MsdcsZone, 1);
        Properties(builder, sample.Dns.LegacyZone, 1);

        var result = await Review(builder);

        Assert.Equal(PkiFindingSeverity.Critical, Assert.Single(Of(result, DnsFindingCodes.NonsecureDynamicUpdate, "contoso.test")).Severity);
        Assert.Equal(PkiFindingSeverity.Critical, Assert.Single(Of(result, DnsFindingCodes.NonsecureDynamicUpdate, "_msdcs.contoso.test")).Severity);
        Assert.Equal(PkiFindingSeverity.High, Assert.Single(Of(result, DnsFindingCodes.NonsecureDynamicUpdate, "stara-firma.test")).Severity);
        Assert.Empty(Of(result, DnsFindingCodes.NonsecureDynamicUpdate, "aplikacje.test"));
        Assert.Equal(DnsFindingCategory.DynamicUpdates, result.Findings[0].Category);
    }

    [Theory]
    [InlineData(DirectoryAccessMask.FullControl, PkiFindingSeverity.Critical)]
    [InlineData(DirectoryAccessMask.WriteDacl, PkiFindingSeverity.Critical)]
    [InlineData(DirectoryAccessMask.WriteOwner, PkiFindingSeverity.Critical)]
    [InlineData(DirectoryAccessMask.WriteProperty, PkiFindingSeverity.High)]
    [InlineData(DirectoryAccessMask.Delete, PkiFindingSeverity.High)]
    public async Task ABroadTrustee_WithMoreThanCreate_MayWriteTheZone(int mask, PkiFindingSeverity severity)
    {
        var (builder, sample) = Lab();
        Zone(builder, sample.Dns.MsdcsZone, new FakeAce(FakeAce.AccessAllowed, 0, mask, $"{builder.DomainSid}-{WellKnownRids.DomainUsers}"));

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.ZoneWritableByBroad, "_msdcs.contoso.test"));
        Assert.Equal(severity, finding.Severity);
        Assert.Equal(DnsFindingNotes.None, finding.Notes);
        Assert.Empty(Of(result, DnsFindingCodes.AccountsCanCreateRecords, "_msdcs.contoso.test"));
    }

    [Theory]
    [InlineData("S-1-1-0")]
    [InlineData("S-1-5-7")]
    [InlineData("S-1-5-32-546")]
    public async Task Anyone_WhoMayOnlyCreate_IsAWarning_NotAFactorySetting(string sid)
    {
        var (builder, sample) = Lab();
        Zone(builder, sample.Dns.MsdcsZone, new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.CreateChild, sid));

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.ZoneWritableByBroad, "_msdcs.contoso.test"));
        Assert.Equal(PkiFindingSeverity.High, finding.Severity);
        Assert.Empty(Of(result, DnsFindingCodes.AccountsCanCreateRecords, "_msdcs.contoso.test"));
    }

    [Fact]
    public async Task AGroupWithDomainUsersNested_IsBroad()
    {
        var (builder, sample) = Lab();
        var everybody = builder.AddGroup("GG_Wszyscy", $"OU=Grupy,{builder.DomainDn}", members: [builder.DomainUsersDn]);
        var nested = builder.AddGroup("GG_Wszyscy_Wyżej", $"OU=Grupy,{builder.DomainDn}", members: [everybody]);
        Zone(builder, sample.Dns.MsdcsZone, new FakeAce(FakeAce.AccessAllowed, Inherit, DirectoryAccessMask.MappedWrite, Sid(builder, nested)));

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.ZoneWritableByBroad, "_msdcs.contoso.test"));
        Assert.Equal(PrincipalClass.Broad, Assert.Single(finding.Principals).Class);
        Assert.Empty(Of(result, DnsFindingCodes.ZoneDelegated, "_msdcs.contoso.test"));
    }

    [Fact]
    public async Task TierZeroTrustees_AreNeverReported_AlsoWhenFoundByTheirMembership()
    {
        var (builder, sample) = Lab();
        var dcSid = Sid(builder, builder.DomainControllerDn);
        var henrykSid = Sid(builder, sample.HenrykZulawski);
        Zone(builder, sample.Dns.MsdcsZone,
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, "S-1-5-9"),
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, sample.DnsAdminsSid),
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, dcSid),
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, henrykSid));
        builder.Session.SeedAttributes(sample.Dns.MsdcsZone, new Dictionary<string, object?>
        {
            [Attr.NtSecurityDescriptor] = FakeSecurityDescriptor.Build(henrykSid, null,
                new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, dcSid),
                new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, sample.DnsAdminsSid)),
        });
        var apex = Node(sample.Dns.CustomZone, "@");
        builder.SetDnsNodeAcl(apex, sample.DnsAdminsSid, "S-1-5-18",
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, dcSid),
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl, henrykSid));

        var result = await Review(builder);

        Assert.DoesNotContain(result.Findings, f => f.ZoneName == "_msdcs.contoso.test");
        Assert.Empty(Of(result, DnsFindingCodes.SensitiveRecordWritable));
    }

    [Fact]
    public async Task ADelegatedUser_IsReported_WithItsName()
    {
        var (builder, sample) = Lab();
        Zone(builder, sample.Dns.MsdcsZone, new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.MappedWrite, sample.EwaSid));

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.ZoneDelegated, "_msdcs.contoso.test"));
        Assert.Equal("Ewa Błaszczyk", Assert.Single(finding.Principals).Name);
        Assert.Equal(PkiFindingSeverity.Medium, finding.Severity);
    }

    [Fact]
    public async Task ASidOfAnotherDomain_StaysUnnamed_AndIsInformation()
    {
        var (builder, sample) = Lab();
        builder.Session.SeedAttributes(sample.Dns.MsdcsZone, new Dictionary<string, object?>
        {
            [Attr.NtSecurityDescriptor] = FakeSecurityDescriptor.Build(Other, null,
                new FakeAce(FakeAce.AccessAllowed, Inherit, DirectoryAccessMask.FullControl, Other),
                new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.MappedWrite, sample.EwaSid)),
        });

        var result = await Review(builder);

        var delegated = Of(result, DnsFindingCodes.ZoneDelegated, "_msdcs.contoso.test");
        Assert.Equal([PkiFindingSeverity.Medium, PkiFindingSeverity.Info], delegated.Select(f => f.Severity));
        var foreign = delegated[1];
        Assert.Equal(DnsFindingNotes.OtherDomain | DnsFindingNotes.AppliesToRecords, foreign.Notes);
        Assert.Equal((false, (string?)null), (foreign.Principals[0].IsResolved, foreign.Principals[0].Name));
        var owner = Assert.Single(Of(result, DnsFindingCodes.ZoneOwnerUnexpected, "_msdcs.contoso.test"));
        Assert.Equal((PkiFindingSeverity.Info, DnsFindingNotes.OtherDomain), (owner.Severity, owner.Notes));
    }

    [Fact]
    public async Task AnEnterpriseAdminOfAnotherDomain_IsTierZeroByItsRid()
    {
        var (builder, sample) = Lab();
        Zone(builder, sample.Dns.MsdcsZone, new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.FullControl,
            $"S-1-5-21-999999999-888888888-777777777-{WellKnownRids.EnterpriseAdmins}"));

        var result = await Review(builder);

        Assert.Empty(Of(result, DnsFindingCodes.ZoneDelegated, "_msdcs.contoso.test"));
    }

    [Theory]
    [InlineData("S-1-5-11", PkiFindingSeverity.High)]
    [InlineData("user", PkiFindingSeverity.Medium)]
    public async Task AZoneOwner_OutsideTierZero_IsReported(string owner, PkiFindingSeverity severity)
    {
        var (builder, sample) = Lab();
        builder.SetDnsZoneAcl(sample.Dns.MsdcsZone, sample.DnsAdminsSid, owner == "user" ? sample.EwaSid : owner);

        var result = await Review(builder);

        Assert.Equal(severity, Assert.Single(Of(result, DnsFindingCodes.ZoneOwnerUnexpected, "_msdcs.contoso.test")).Severity);
    }

    [Fact]
    public async Task RecordsWritableByBroad_CountOwnEntries_NotInheritedOnes_AndKeepSomeNames()
    {
        var (builder, sample) = Lab();
        var authenticated = new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.MappedWrite, "S-1-5-11");
        var inherited = authenticated with { Flags = Inherit | SecurityDescriptorAce.InheritedFlag };
        foreach (var name in new[] { "dc01", "poczta", "notatki" })
        {
            builder.SetDnsNodeAcl(Node(sample.Dns.ForwardZone, name), sample.DnsAdminsSid, "S-1-5-18", authenticated);
        }

        builder.SetDnsNodeAcl(Node(sample.Dns.ForwardZone, "waw-pc001"), sample.DnsAdminsSid, "S-1-5-18", inherited);
        builder.SetDnsNodeAcl(Node(sample.Dns.ForwardZone, "@"), sample.DnsAdminsSid, "S-1-5-18");

        var result = await Review(builder, new DnsReviewOptions { ExampleLimit = 2 });

        var finding = Assert.Single(Of(result, DnsFindingCodes.RecordsWritableByBroad));
        Assert.Equal(4, finding.TotalCount);
        Assert.Equal(2, finding.Examples.Count);
        Assert.All(finding.Principals, p => Assert.Equal("S-1-5-11", p.Sid));
    }

    [Theory]
    [InlineData("S-1-5-11", PkiFindingSeverity.High)]
    [InlineData("user", PkiFindingSeverity.Medium)]
    public async Task AWritableApexWildcardOrWpad_IsReported(string who, PkiFindingSeverity severity)
    {
        var (builder, sample) = Lab();
        var sid = who == "user" ? sample.EwaSid : who;
        builder.SetDnsNodeAcl(sample.WildcardNode, sample.DnsAdminsSid, "S-1-5-18",
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.MappedWrite, sid));

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.SensitiveRecordWritable, "contoso.test"));
        Assert.Equal(("*", severity), (finding.RecordName, finding.Severity));
        Assert.DoesNotContain("*", Of(result, DnsFindingCodes.RecordsWritableByBroad, "contoso.test").SelectMany(f => f.Examples));
    }

    [Fact]
    public async Task AWildcard_AnsweringWithATierZeroOwner_IsMedium_UnlessABroadGroupMayWriteIt()
    {
        var (builder, sample) = Lab();
        builder.SetDnsNodeAcl(sample.WildcardNode, sample.DnsAdminsSid, "S-1-5-18");

        var owned = await Review(builder);
        var medium = Assert.Single(Of(owned, DnsFindingCodes.ProtectionRecordAnswers));
        Assert.Equal((PkiFindingSeverity.Medium, DnsFindingCategory.ProtectionRecords), (medium.Severity, medium.Category));
        Assert.Empty(medium.Principals);

        // The zone's inheritable entry is in the record's own list too, as the DC puts it there.
        var zoneAce = new FakeAce(FakeAce.AccessAllowed, Inherit, DirectoryAccessMask.MappedWrite, "S-1-5-11");
        builder.SetDnsZoneAcl(sample.Dns.ForwardZone, sample.DnsAdminsSid, AdminsSid(builder), zoneAce);
        builder.SetDnsNodeAcl(sample.WildcardNode, sample.DnsAdminsSid, "S-1-5-18",
            zoneAce with { Flags = Inherit | SecurityDescriptorAce.InheritedFlag });
        var writable = await Review(builder);

        var high = Assert.Single(Of(writable, DnsFindingCodes.ProtectionRecordAnswers));
        Assert.Equal(PkiFindingSeverity.High, high.Severity);
        Assert.Equal("S-1-5-11", Assert.Single(high.Principals).Sid);

        // It is reported on the zone, not as an entry of the record.
        Assert.Empty(Of(writable, DnsFindingCodes.SensitiveRecordWritable, "contoso.test"));
    }

    [Fact]
    public async Task AWildcard_WithInheritanceTurnedOff_DoesNotGetTheZoneEntries()
    {
        var (builder, sample) = Lab();
        builder.SetDnsZoneAcl(sample.Dns.ForwardZone, sample.DnsAdminsSid, AdminsSid(builder),
            new FakeAce(FakeAce.AccessAllowed, Inherit, DirectoryAccessMask.MappedWrite, "S-1-5-11"));
        builder.SetDnsNodeAcl(sample.WildcardNode, sample.DnsAdminsSid, "S-1-5-18");

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.ProtectionRecordAnswers));
        Assert.Equal(PkiFindingSeverity.Medium, finding.Severity);
        Assert.Empty(finding.Principals);
        Assert.NotEmpty(Of(result, DnsFindingCodes.ZoneWritableByBroad, "contoso.test"));
    }

    [Fact]
    public async Task AWildcard_WhoseListIsNotRead_IsAssumedToInheritTheZoneEntries()
    {
        var (builder, sample) = Lab();
        builder.SetDnsZoneAcl(sample.Dns.ForwardZone, sample.DnsAdminsSid, AdminsSid(builder),
            new FakeAce(FakeAce.AccessAllowed, Inherit, DirectoryAccessMask.MappedWrite, "S-1-5-11"));
        builder.Session.SeedAttributes(sample.WildcardNode, new Dictionary<string, object?> { [Attr.NtSecurityDescriptor] = null });

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.ProtectionRecordAnswers));
        Assert.Equal(PkiFindingSeverity.High, finding.Severity);
        Assert.Equal("S-1-5-11", Assert.Single(finding.Principals).Sid);
        Assert.Contains("RecordAclNotRead contoso.test 1", Notices(result));
    }

    [Fact]
    public async Task AccountsCanCreateRecords_IsOnlySaidOfForwardAndReverseZones()
    {
        var (builder, _) = Lab();

        var result = await Review(builder);

        Assert.Equal(
            ["2.0.192.in-addr.arpa", "_msdcs.contoso.test", "aplikacje.test", "contoso.test"],
            Of(result, DnsFindingCodes.AccountsCanCreateRecords).Select(f => f.ZoneName!).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("A")]
    [InlineData("AAAA")]
    [InlineData("CNAME")]
    public async Task AWpadThatAnswers_IsReported(string type)
    {
        var (builder, sample) = Lab();
        var record = type switch
        {
            "A" => FakeDnsData.A("192.0.2.77"),
            "AAAA" => FakeDnsData.Aaaa("2001:db8::77"),
            _ => FakeDnsData.Cname("dc01.contoso.test"),
        };
        var node = builder.AddDnsNode(sample.Dns.ForwardZone, "wpad", [record]);
        builder.SetDnsNodeAcl(node, sample.DnsAdminsSid, "S-1-5-18");

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.ProtectionRecordAnswers, "contoso.test"), f => f.RecordName == "wpad");
        Assert.Equal(type, finding.Arguments[2]);
        Assert.Empty(Of(result, DnsFindingCodes.ProtectionRecordMissing, "contoso.test"));
    }

    [Fact]
    public async Task ATextRecord_IsProtection_ATombstoneIsNot_AnEmptyNodeIsNotChecked()
    {
        var (builder, sample) = Lab();
        builder.Session.SetValues(sample.WildcardNode, "dnsRecord", FakeDnsData.Txt("ochrona"));
        var wpad = builder.AddDnsNode(sample.Dns.ForwardZone, "wpad", [FakeDnsData.Tombstone(FakeDirectoryBuilder.DnsSampleNow)], tombstoned: true);
        builder.SetDnsNodeAcl(wpad, sample.DnsAdminsSid, "S-1-5-18");

        var protectedZone = await Review(builder);

        Assert.Empty(Of(protectedZone, DnsFindingCodes.ProtectionRecordAnswers));
        var missing = Assert.Single(Of(protectedZone, DnsFindingCodes.ProtectionRecordMissing, "contoso.test"));
        Assert.Equal("wpad", missing.RecordName);

        var empty = builder.AddDnsNode(sample.Dns.LegacyZone, "wpad", []);
        builder.SetDnsNodeAcl(empty, sample.DnsAdminsSid, "S-1-5-18");
        var unchecked_ = await Review(builder);

        Assert.Equal(["*"], Of(unchecked_, DnsFindingCodes.ProtectionRecordMissing, "stara-firma.test").Select(f => f.RecordName!));
        Assert.Contains("ProtectionRecordNotChecked stara-firma.test wpad", Notices(unchecked_));
    }

    [Fact]
    public async Task ReverseZonesAndMsdcs_HaveNoMissingRecordFindings()
    {
        var (builder, _) = Lab();

        var result = await Review(builder);

        Assert.DoesNotContain(Of(result, DnsFindingCodes.ProtectionRecordMissing),
            f => f.ZoneName == "2.0.192.in-addr.arpa" || f.ZoneName == "_msdcs.contoso.test");
    }

    [Fact]
    public async Task AgingOff_IsAFindingFromTheThreshold_AndNeverWithAgingOn()
    {
        var (builder, sample) = Lab();
        Assert.Empty(Of(await Review(builder, new DnsReviewOptions { StaleThreshold = 3 }), DnsFindingCodes.AgingOffStaleRecords));

        // The forward zone has aging on: its old record of waw-pc002 is scavenging's business.
        builder.Session.SetValues(Node(sample.Dns.ForwardZone, "waw-pc002"), "dnsRecord",
            FakeDnsData.A("192.0.2.22", timestamp: FakeDnsData.Hours(FakeDirectoryBuilder.DnsSampleNow.AddDays(-300))));
        Assert.Empty(Of(await Review(builder), DnsFindingCodes.AgingOffStaleRecords, "contoso.test"));

        builder.Session.SetValues(sample.Dns.ForwardZone, "dNSProperty", FakeDnsData.Property(0x01, 1u), FakeDnsData.Property(0x02, [2]));
        var off = await Review(builder);
        var finding = Assert.Single(Of(off, DnsFindingCodes.AgingOffStaleRecords, "contoso.test"));
        Assert.Contains("waw-pc002.contoso.test", finding.Examples);

        // waw-pc001 has an enabled computer that logged on three days ago.
        Assert.DoesNotContain("waw-pc001.contoso.test", finding.Examples);
    }

    [Fact]
    public async Task ADisabledOrInactiveComputer_DoesNotServeAName_InactiveDaysDecides()
    {
        var (builder, sample) = Lab();

        var strict = Assert.Single(Of(await Review(builder), DnsFindingCodes.AgingOffStaleRecords));
        var lenient = Assert.Single(Of(await Review(builder, new DnsReviewOptions { InactiveDays = 400 }), DnsFindingCodes.AgingOffStaleRecords));
        Assert.Equal((2, 1), (strict.TotalCount, lenient.TotalCount));

        builder.Session.SetValues(sample.Pc001, Attr.UserAccountControl,
            (int)(UserAccountControl.WorkstationTrustAccount | UserAccountControl.AccountDisable));
        Assert.Equal(3, Assert.Single(Of(await Review(builder), DnsFindingCodes.AgingOffStaleRecords)).TotalCount);
    }

    [Fact]
    public async Task DnsAdmins_ThatAreAllTierZeroAnyway_AreInformation()
    {
        var (builder, sample) = Lab();
        builder.Session.SetValues(sample.DnsAdmins, Attr.Member, builder.AdministratorDn);

        var finding = Assert.Single(Of(await Review(builder), DnsFindingCodes.DnsAdminsMembers));

        Assert.Equal((PkiFindingSeverity.Info, 1), (finding.Severity, finding.TotalCount));
    }

    [Fact]
    public async Task DnsAdmins_WithDomainUsers_IsCritical_AndListsTheGroupInstead()
    {
        var (builder, sample) = Lab();
        builder.AddMembers(sample.DnsAdmins, builder.DomainUsersDn);

        var finding = Assert.Single(Of(await Review(builder), DnsFindingCodes.DnsAdminsMembers));

        Assert.Equal(PkiFindingSeverity.Critical, finding.Severity);
        var broad = finding.Members[0];
        Assert.Equal((builder.DomainUsersDn, ObjectKind.Group, true), (broad.Dn, broad.Kind, broad.IsBroad));
        Assert.Equal(["Domain Users", "DnsAdmins"], broad.Path.Select(s => s.Name));

        // Domain Users has every user: they are not listed one by one.
        Assert.Equal(3, finding.TotalCount);
    }

    [Fact]
    public async Task DnsAdmins_ByPrimaryGroup_AndAFewKeptOfMany_AreCounted()
    {
        var (builder, sample) = Lab();
        var operatorsRid = AdConvert.GetRid(Sid(builder, sample.DnsOperators))!.Value;
        var primary = builder.AddUser("Jan", "Kowalski", $"OU=Pracownicy,{builder.DomainDn}", new Dictionary<string, object?>
        {
            [Attr.PrimaryGroupId] = operatorsRid,
        });

        var finding = Assert.Single(Of(await Review(builder, new DnsReviewOptions { ExampleLimit = 1 }), DnsFindingCodes.DnsAdminsMembers));

        Assert.Equal((3, 1), (finding.TotalCount, finding.Members.Count));
        Assert.Equal(PkiFindingSeverity.High, finding.Severity);
        var all = Assert.Single(Of(await Review(builder), DnsFindingCodes.DnsAdminsMembers));
        var member = all.Members.Single(m => m.Dn == primary);
        Assert.Equal(PrivilegePathStepKind.PrimaryGroup, member.Path[1].Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DnsAdmins_WithMembersOfOtherDomains_AreListedUnexpanded_AndNeverAllTierZero(bool alsoATierZeroMember)
    {
        var (builder, sample) = Lab();
        const string child = "CN=Jan Kowalski,CN=Users,DC=oddzial,DC=contoso,DC=test";
        const string tree = "CN=Helpdesk oddziału,CN=Users,DC=firma,DC=test";
        string[] local = alsoATierZeroMember ? [builder.AdministratorDn] : [];
        builder.Session.SetValues(sample.DnsAdmins, Attr.Member, [.. local, child, tree]);

        var result = await Review(builder);

        var finding = Assert.Single(Of(result, DnsFindingCodes.DnsAdminsMembers));
        Assert.Equal((PkiFindingSeverity.High, 2 + local.Length), (finding.Severity, finding.TotalCount));
        var other = finding.Members.Where(m => m.IsOtherDomain).OrderBy(m => m.Name, StringComparer.Ordinal).ToList();
        Assert.Equal([(tree, "Helpdesk oddziału"), (child, "Jan Kowalski")], other.Select(m => (m.Dn, m.Name)));
        Assert.All(other, m =>
        {
            Assert.Equal((ObjectKind.Unknown, false, false), (m.Kind, m.IsTier0Otherwise, m.IsBroad));
            Assert.Equal([m.Name, "DnsAdmins"], m.Path.Select(s => s.Name));
        });
        Assert.Contains("OtherDomainMembersNotExpanded DnsAdmins 2", Notices(result));
    }

    [Fact]
    public async Task DnsAdmins_WithAMemberOfAnotherDomainInANestedGroup_AreCountedOnce()
    {
        var (builder, sample) = Lab();
        const string child = "CN=Jan Kowalski,CN=Users,DC=oddzial,DC=contoso,DC=test";
        builder.Session.SetValues(sample.DnsOperators, Attr.Member, sample.HenrykZulawski, child);
        builder.Session.SetValues(sample.DnsAdmins, Attr.Member, builder.AdministratorDn, sample.DnsOperators, child.ToUpperInvariant());

        var result = await Review(builder, new DnsReviewOptions { ExampleLimit = 1 });
        var all = await Review(builder);

        var finding = Assert.Single(Of(all, DnsFindingCodes.DnsAdminsMembers));
        Assert.Equal(3, finding.TotalCount);
        Assert.Single(finding.Members, m => m.IsOtherDomain);
        Assert.Contains("OtherDomainMembersNotExpanded DnsAdmins 1", Notices(all));
        Assert.Equal(3, Assert.Single(Of(result, DnsFindingCodes.DnsAdminsMembers)).TotalCount);

        // Only in the nested group: the path goes through it.
        builder.Session.SetValues(sample.DnsAdmins, Attr.Member, sample.DnsOperators);
        var nested = Assert.Single(Of(await Review(builder), DnsFindingCodes.DnsAdminsMembers));
        Assert.Equal(
            ["Jan Kowalski", "GG_DNS_Operatorzy", "DnsAdmins"],
            nested.Members.Single(m => m.IsOtherDomain).Path.Select(s => s.Name));
    }

    [Theory]
    [InlineData("dc", PkiFindingSeverity.High)]
    [InlineData("users", PkiFindingSeverity.Critical)]
    [InlineData("none", null)]
    [InlineData("plain", PkiFindingSeverity.Medium)]
    public async Task DnsUpdateProxy_IsJudgedByItsMembers(string members, object? severity)
    {
        var (builder, sample) = Lab();
        switch (members)
        {
            case "dc":
                builder.AddMembers(sample.DnsUpdateProxy, builder.DomainControllerDn);
                break;
            case "users":
                builder.AddMembers(sample.DnsUpdateProxy, "CN=S-1-5-11,CN=ForeignSecurityPrincipals," + builder.DomainDn);
                break;
            case "none":
                builder.Session.SetValues(sample.DnsUpdateProxy, Attr.Member);
                break;
        }

        var result = await Review(builder);

        if (severity is null)
        {
            Assert.Empty(Of(result, DnsFindingCodes.DnsUpdateProxyMembers));
        }
        else
        {
            Assert.Equal((PkiFindingSeverity)severity, Assert.Single(Of(result, DnsFindingCodes.DnsUpdateProxyMembers)).Severity);
        }
    }

    [Fact]
    public async Task DnsAdminsWithoutMembers_OrMissing_IsNoFinding_AndAMissingGroupIsSaid()
    {
        var (builder, sample) = Lab();
        builder.Session.SetValues(sample.DnsAdmins, Attr.Member);
        Assert.Empty(Of(await Review(builder), DnsFindingCodes.DnsAdminsMembers));

        await builder.Session.DeleteAsync(sample.DnsAdmins, subtree: false, Ct);
        await builder.Session.DeleteAsync(sample.DnsUpdateProxy, subtree: false, Ct);
        var result = await Review(builder);

        Assert.Empty(Of(result, DnsFindingCodes.DnsAdminsMembers));
        Assert.Contains("DnsAdminsNotFound", Notices(result));
        Assert.Contains("DnsUpdateProxyNotFound", Notices(result));
    }

    [Fact]
    public async Task UnreadableAccessLists_AreSaid_NeverTakenAsSafe()
    {
        var (builder, sample) = Lab();
        builder.Session.SeedAttributes(sample.Dns.LegacyZone, new Dictionary<string, object?> { [Attr.NtSecurityDescriptor] = null });
        builder.Session.SeedAttributes(Node(sample.Dns.ForwardZone, "dc01"), new Dictionary<string, object?> { [Attr.NtSecurityDescriptor] = null });

        var result = await Review(builder);

        Assert.Empty(Of(result, DnsFindingCodes.ZoneWritableByBroad));
        Assert.DoesNotContain(result.Findings, f => f.ZoneName == "stara-firma.test" && f.Category == DnsFindingCategory.Permissions);
        Assert.Contains("ZoneAclNotRead stara-firma.test", Notices(result));
        Assert.Contains("ZoneOwnerNotRead stara-firma.test", Notices(result));
        Assert.Contains("RecordAclNotRead contoso.test 1", Notices(result));
    }

    [Fact]
    public void ADescriptorWithoutADacl_GivesTheOwnerButNoEntries_NeverAnEmptyList()
    {
        const string owner = "S-1-5-18";
        var full = FakeSecurityDescriptor.Build(owner, null);
        var ownerOnly = FakeSecurityDescriptor.Merge(null, full, SecurityDescriptorRights.Owner)!;

        var (readOwner, aces) = DnsOwner.Read(Descriptor(ownerOnly));
        var (_, empty) = DnsOwner.Read(Descriptor(full));

        Assert.Equal((owner, true, true), (readOwner, aces is null, empty is { Count: 0 }));
        Assert.Equal((null, null), DnsOwner.Read(Descriptor([1, 2, 3])));

        static DirectoryObject Descriptor(byte[] value) =>
            new("DC=x", [new AttributeValues(Attr.NtSecurityDescriptor, [value])]);
    }

    [Fact]
    public async Task AZoneWhoseRecordsCannotBeRead_IsSaid_AndHasNoRecordFindings()
    {
        var (builder, sample) = Lab();
        builder.Session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search && operation.DistinguishedName == sample.Dns.LegacyZone)
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "test");
            }
        };

        var result = await Review(builder);

        Assert.Contains("ZoneRecordsNotRead stara-firma.test", Notices(result));
        Assert.Empty(Of(result, DnsFindingCodes.ProtectionRecordMissing, "stara-firma.test"));
        Assert.NotEmpty(Of(result, DnsFindingCodes.ZoneWritableByBroad, "stara-firma.test"));
    }

    [Fact]
    public async Task AZoneWithoutAnyNode_IsNotSaidToMissRecords()
    {
        var (builder, sample) = Lab();
        await builder.Session.DeleteAsync(Node(sample.Dns.LegacyZone, "www"), subtree: false, Ct);

        var result = await Review(builder);

        Assert.Contains("ZoneRecordsNotRead stara-firma.test", Notices(result));
        Assert.Empty(Of(result, DnsFindingCodes.ProtectionRecordMissing, "stara-firma.test"));
    }

    [Theory]
    [InlineData("(sAMAccountType=", "ComputersNotRead")]
    [InlineData("(objectSid=", "TrusteesNotRead")]
    [InlineData("(memberOf=CN=", "GroupMembersNotRead DnsAdmins")]
    [InlineData("(systemFlags:", "ForestDomainsNotRead")]
    public async Task ASearchTheAccountMayNotRun_IsSaid(string filter, string notice)
    {
        var (builder, _) = Lab();
        builder.Session.BeforeOperation = operation =>
        {
            if (operation.Search?.Filter?.Contains(filter, StringComparison.Ordinal) == true)
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "test");
            }
        };

        var result = await Review(builder);

        Assert.Contains(notice, Notices(result));
        if (notice == "ComputersNotRead")
        {
            Assert.Empty(Of(result, DnsFindingCodes.AgingOffStaleRecords));
        }
    }

    [Fact]
    public async Task PartitionsTheAccountMayNotRead_AreSaid()
    {
        var (builder, _) = Lab();
        builder.Session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Get
                && (operation.DistinguishedName == $"CN=MicrosoftDNS,{builder.ForestDnsZonesDn}"
                    || operation.DistinguishedName == $"DC=Aplikacje,{builder.DomainDn}"))
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "test");
            }
        };

        var result = await Review(builder);

        Assert.Contains("PartitionAccessDenied ForestDnsZones.contoso.test", Notices(result));
        Assert.Contains("CustomPartitionNotRead Aplikacje.contoso.test", Notices(result));
        Assert.Empty(Of(result, DnsFindingCodes.ZoneDelegated));
    }

    [Fact]
    public async Task ANameWithMoreRecordsThanWereRead_AndADomainWithoutSid_AreSaid()
    {
        var (builder, sample) = Lab();
        var big = builder.AddDnsNode(sample.Dns.ForwardZone, "duzo",
            [.. Enumerable.Range(1, 9).Select(i => FakeDnsData.A($"192.0.2.{100 + i}"))]);
        builder.SetDnsNodeAcl(big, sample.DnsAdminsSid, "S-1-5-18");
        builder.Session.MaxValueRange = 8;
        builder.Session.SeedAttributes(builder.DomainDn, new Dictionary<string, object?> { [Attr.ObjectSid] = null });

        var result = await Review(builder);

        Assert.Contains("RecordsTruncated contoso.test 1", Notices(result));
        Assert.Contains("DomainSidNotRead", Notices(result));
    }

    [Fact]
    public async Task ALostConnection_IsNotAResult()
    {
        var (builder, sample) = Lab();
        builder.Session.BeforeOperation = operation =>
        {
            if (operation.DistinguishedName == sample.Dns.CustomZone)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "test");
            }
        };

        await Assert.ThrowsAsync<DirectoryException>(() => Read(builder));
    }

    [Fact]
    public async Task Cancelling_StopsTheRun()
    {
        var (builder, sample) = Lab();
        using var cancel = new CancellationTokenSource();
        builder.Session.BeforeOperation = operation =>
        {
            if (operation.DistinguishedName == sample.Dns.CustomZone)
            {
                cancel.Cancel();
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DnsReviewReader.ReadAsync(
            builder.Session, new DnsReviewOptions(), FakeDirectoryBuilder.DnsSampleNow, null, cancel.Token));
    }

    [Fact]
    public async Task ProgressGoesThroughTheStages_AndCountsZonesAndRecords()
    {
        var (builder, _) = Lab();
        var seen = new List<DnsReviewProgress>();

        var snapshot = await DnsReviewReader.ReadAsync(
            builder.Session, new DnsReviewOptions(), FakeDirectoryBuilder.DnsSampleNow, new SynchronousProgress(seen.Add), Ct);

        Assert.Equal(
            [DnsReviewStage.Zones, DnsReviewStage.Principals, DnsReviewStage.Computers, DnsReviewStage.Records, DnsReviewStage.Groups],
            seen.Select(p => p.Stage).Distinct());
        // Said before the first zone's records are read, not only after it.
        Assert.Equal(0, seen.First(p => p.Stage == DnsReviewStage.Records).ZonesDone);
        var last = seen.Last(p => p.Stage == DnsReviewStage.Records);
        Assert.Equal((last.ZoneCount, snapshot.RecordsRead), (last.ZonesDone, last.RecordsRead));
    }

    [Fact]
    public async Task TheRecords_AreReadOncePerZone_WithOwnerAndDaclOfTheZoneAndRecords()
    {
        var (builder, sample) = Lab();
        builder.Session.ClearOperations();

        await Read(builder);

        var searches = builder.Session.Operations.Where(o => o.Search is not null).Select(o => o.Search!).ToList();
        var records = searches.Where(s => s.Filter == "(objectClass=dnsNode)").ToList();
        Assert.Equal(5, records.Count);
        Assert.Equal(records.Count, records.Select(s => s.BaseDn).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(records, s => Assert.Equal(SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl, s.SecurityDescriptorParts));
        var zones = searches.Where(s => s.Filter == "(objectClass=dnsZone)").ToList();
        Assert.All(zones, s => Assert.Equal(SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl, s.SecurityDescriptorParts));
        Assert.DoesNotContain(sample.Dns.ForwarderZone, records.Select(s => s.BaseDn));
    }

    [Fact]
    public async Task ToStringNeverShowsDirectoryData()
    {
        var (builder, _) = Lab();
        var snapshot = await Read(builder);
        var result = DnsReviewAnalyzer.Analyze(snapshot);

        var texts = new List<string?> { snapshot.ToString(), result.ToString(), snapshot.DnsAdmins!.ToString() };
        texts.AddRange(snapshot.Zones.Select(z => z.ToString()));
        texts.AddRange(snapshot.Zones.SelectMany(z => z.Grants ?? []).Select(g => g.ToString()));
        texts.AddRange(snapshot.Zones.SelectMany(z => z.Sensitive).Select(s => s.ToString()));
        texts.AddRange(snapshot.Zones.Select(z => z.BroadWriters).OfType<DnsRecordWriters>().Select(w => w.ToString()));
        texts.AddRange(snapshot.Trustees.Values.Select(t => t.ToString()));
        texts.AddRange(result.Findings.Select(f => f.ToString()));
        texts.AddRange(result.Findings.SelectMany(f => f.Members).Select(m => m.ToString()));
        texts.AddRange(result.Findings.SelectMany(f => f.Principals).Select(p => p.ToString()));
        texts.AddRange(result.Notices.Select(n => n.ToString()));
        texts.Add(new DnsGroupMember("CN=Jan,DC=oddzial,DC=contoso,DC=test", "Jan", ObjectKind.Unknown) { IsOtherDomain = true }.ToString());

        Assert.All(texts, text =>
        {
            Assert.DoesNotContain("contoso", text!, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("S-1-5", text!, StringComparison.Ordinal);
            Assert.DoesNotContain("Żuławski", text!, StringComparison.Ordinal);
            Assert.DoesNotContain("waw-pc", text!, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task AForestWithoutDnsZones_GivesNoFindingsAndNoFailure()
    {
        var builder = new FakeDirectoryBuilder();

        var result = await Review(builder);

        Assert.Empty(result.Findings);
        Assert.Equal(0, result.ZonesChecked);
    }

    private sealed class SynchronousProgress(Action<DnsReviewProgress> report) : IProgress<DnsReviewProgress>
    {
        public void Report(DnsReviewProgress value) => report(value);
    }
}
