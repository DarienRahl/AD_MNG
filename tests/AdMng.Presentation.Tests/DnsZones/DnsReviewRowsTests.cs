using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using AdMng.Core.DnsZones.Review;
using AdMng.Core.Model;
using AdMng.Core.Pki;
using AdMng.Core.PrivilegedAccess;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>The pure rows of the DNS security review (hand-made results) and its resource keys in both languages.</summary>
public sealed partial class DnsReviewRowsTests
{
    private const string AuthenticatedUsers = "S-1-5-11";
    private const string OtherDomainSid = "S-1-5-21-999999999-888888888-777777777-1101";

    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");
    private static readonly HashSet<string> NoZones = new(StringComparer.OrdinalIgnoreCase);

    private static DnsReviewRows Rows(string culture, DnsReviewResult result, IReadOnlySet<string>? forwarders = null, int limit = 20) =>
        new(new ResxLocalizer(CultureInfo.GetCultureInfo(culture)), result, forwarders ?? NoZones, limit);

    private static DnsReviewResult Result(params DnsFinding[] findings) => new(findings, [], 1, 1);

    private static DnsReviewResult Noted(params DnsReviewNotice[] notices) => new([], notices, 1, 1);

    private static DnsFinding Finding(string code, params string[] arguments) => new()
    {
        Code = code,
        Severity = PkiFindingSeverity.High,
        Category = DnsFindingCategory.Permissions,
        ZoneDn = "DC=contoso.test,DC=DomainDnsZones",
        ZoneName = "contoso.test",
        Arguments = arguments,
    };

    [Fact]
    public void WellKnownPrincipals_AreNamed_AndOtherDomainsKeepTheirSid()
    {
        var owner = Finding(DnsFindingCodes.ZoneOwnerUnexpected, "contoso.test", AuthenticatedUsers) with
        {
            Principals =
            [
                new PkiPrincipal(AuthenticatedUsers, null, PrincipalClass.Broad, -1, true, null),
                new PkiPrincipal(OtherDomainSid, null, PrincipalClass.Other, -1, false, nameof(DnsRight.FullControl)),
            ],
        };

        var row = Rows("en-US", Result(owner)).Rows()[0];

        Assert.Equal("The owner of the zone contoso.test is Authenticated Users, which is not Tier 0.", row.Message);
        Assert.Equal(
            ["Authenticated Users · Broad group · owner", OtherDomainSid + " · another domain · Full control"],
            row.Principals.Select(p => p.Text));
        Assert.Equal("Authenticated Users, " + OtherDomainSid, row.AccountsText);
        Assert.Null(row.OpenDn);
    }

    [Theory]
    [InlineData(DnsFindingCodes.ZoneDelegated, "Accounts or groups of another domain, which could not be identified, have rights to the zone contoso.test.")]
    [InlineData(DnsFindingCodes.ZoneOwnerUnexpected, "The owner of the zone contoso.test is S-1-5-21-999999999-888888888-777777777-1101, an account of another domain that could not be identified.")]
    [InlineData(DnsFindingCodes.SensitiveRecordWritable, "Accounts of another domain, which could not be identified, may change the record wpad of the zone contoso.test.")]
    public void ATrusteeOfAnotherDomain_IsNotSaidToBeOutsideTierZero(string code, string expected)
    {
        string[] arguments = code switch
        {
            DnsFindingCodes.ZoneOwnerUnexpected => ["contoso.test", OtherDomainSid],
            DnsFindingCodes.SensitiveRecordWritable => ["contoso.test", "wpad"],
            _ => ["contoso.test"],
        };
        var unidentified = Finding(code, arguments) with
        {
            Severity = PkiFindingSeverity.Info,
            Notes = DnsFindingNotes.OtherDomain | DnsFindingNotes.AppliesToRecords,
        };

        // A finding that also names accounts of this domain keeps the plain message.
        var mixed = unidentified with { Severity = PkiFindingSeverity.Medium };

        var english = Rows("en-US", Result(unidentified, mixed)).Rows();
        var polish = Rows("pl-PL", Result(unidentified, mixed)).Rows();

        Assert.Equal(expected, english[0].Message);
        Assert.Contains("Tier 0", english[1].Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Tier 0", polish[0].Message, StringComparison.Ordinal);
        Assert.Contains("Tier 0", polish[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMemberOfAnotherDomain_IsSaidSo_AndIsNotOpened()
    {
        var group = "CN=DnsAdmins,CN=Users,DC=contoso,DC=test";
        var finding = new DnsFinding
        {
            Code = DnsFindingCodes.DnsAdminsMembers,
            Severity = PkiFindingSeverity.High,
            Category = DnsFindingCategory.Groups,
            GroupDn = group,
            Arguments = ["DnsAdmins", "1"],
            TotalCount = 1,
            Members = [new DnsGroupMember("CN=Jan Kowalski,CN=Users,DC=oddzial,DC=contoso,DC=test", "Jan Kowalski", ObjectKind.Unknown) { IsOtherDomain = true }],
        };

        var line = Assert.Single(Rows("en-US", Result(finding)).Rows()[0].Members);
        var polish = Assert.Single(Rows("pl-PL", Result(finding)).Rows()[0].Members);

        Assert.Equal("Jan Kowalski · member of another domain, type and members not read", line.Text);
        Assert.Null(line.Dn);
        Assert.Equal("Jan Kowalski · z innej domeny, typu i członków nie odczytano", polish.Text);
        var notes = Rows("en-US", Noted(new DnsReviewNotice(DnsReviewNoticeCode.OtherDomainMembersNotExpanded, ["DnsAdmins", "1200"]))).Notices();
        Assert.Equal(
            "The group DnsAdmins has members from other domains of the forest (1,200): only their names are listed; what they are and whom they contain was not checked.",
            Assert.Single(notes));
    }

    [Fact]
    public void TheRightsOfOneTrustee_MakeOneLine_AndTheirDnComesFromTheResult()
    {
        const string Sid = "S-1-5-21-1-2-3-1200";
        var finding = Finding(DnsFindingCodes.ZoneDelegated, "contoso.test") with
        {
            Principals =
            [
                new PkiPrincipal(Sid, "GG_DNS", PrincipalClass.Other, -1, true, nameof(DnsRight.WriteDacl)),
                new PkiPrincipal(Sid, "GG_DNS", PrincipalClass.Other, -1, true, nameof(DnsRight.Delete)),
            ],
        };
        var result = Result(finding) with
        {
            Trustees = new Dictionary<string, DnsTrustee>(StringComparer.OrdinalIgnoreCase)
            {
                [Sid] = new DnsTrustee(Sid, "GG_DNS", PrincipalClass.Other) { Dn = "CN=GG_DNS,DC=contoso,DC=test" },
            },
        };

        var row = Rows("pl-PL", result).Rows()[0];

        var line = Assert.Single(row.Principals);
        Assert.Equal("GG_DNS · Konto lub grupa spoza Tier 0 · Zmiana uprawnień, Usuwanie", line.Text);
        Assert.Equal("CN=GG_DNS,DC=contoso,DC=test", line.Dn);
        Assert.Equal(line.Dn, row.OpenDn);
    }

    [Fact]
    public void Counts_AreWrittenInTheUiCulture()
    {
        var finding = Finding(DnsFindingCodes.RecordsWritableByBroad, "contoso.test", "12345") with
        {
            Examples = ["a.contoso.test", "b.contoso.test"],
            TotalCount = 12345,
        };

        var english = Rows("en-US", Result(finding)).Rows()[0];
        var polish = Rows("pl-PL", Result(finding)).Rows()[0];

        Assert.Equal("Records in the zone contoso.test that a broad group can change: 12,345.", english.Message);
        Assert.Equal("and 12,343 more", english.MoreExamplesText);
        Assert.Equal($"i jeszcze {12343.ToString("N0", Polish)}", polish.MoreExamplesText);
        Assert.Contains(12345.ToString("N0", Polish), polish.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(20, 2, "")]
    [InlineData(2, 2, "Only the first 2 names are listed.")]
    public void StaleRecords_OnlySayTheNamesAreCut_WhenTheLimitWasReached(int limit, int listed, string expected)
    {
        var finding = Finding(DnsFindingCodes.AgingOffStaleRecords, "contoso.test", "5") with
        {
            Examples = [.. Enumerable.Range(0, listed).Select(i => $"n{i}.contoso.test")],
            TotalCount = 5,
        };

        Assert.Equal(expected, Rows("en-US", Result(finding), limit: limit).Rows()[0].MoreExamplesText);
    }

    [Fact]
    public void Members_CarryKindFlagsAndPath_AndTheRestIsCounted()
    {
        var group = "CN=DnsAdmins,CN=Users,DC=contoso,DC=test";
        var finding = new DnsFinding
        {
            Code = DnsFindingCodes.DnsAdminsMembers,
            Severity = PkiFindingSeverity.Critical,
            Category = DnsFindingCategory.Groups,
            GroupDn = group,
            Arguments = ["DnsAdmins", "3000"],
            TotalCount = 3000,
            Members =
            [
                new DnsGroupMember("CN=S-1-5-11,CN=ForeignSecurityPrincipals,DC=contoso,DC=test", AuthenticatedUsers, ObjectKind.ForeignSecurityPrincipal)
                {
                    IsBroad = true,
                },
                new DnsGroupMember("CN=DC01,DC=contoso,DC=test", "DC01", ObjectKind.Computer)
                {
                    IsDomainController = true,
                    IsDisabled = true,
                    IsTier0Otherwise = true,
                    Path =
                    [
                        new PrivilegePathStep("CN=DC01,DC=contoso,DC=test", "DC01", PrivilegePathStepKind.Account),
                        new PrivilegePathStep("CN=Domain Controllers", "Domain Controllers", PrivilegePathStepKind.PrimaryGroup),
                        new PrivilegePathStep(group, "DnsAdmins", PrivilegePathStepKind.Group),
                    ],
                },
            ],
        };

        var row = Rows("en-US", Result(finding)).Rows()[0];

        Assert.Equal(
            [
                "Authenticated Users · Foreign Security Principal · broad group, listed instead of its members",
                "DC01 · Computer · disabled account · domain controller · Tier 0 through another group too · through Domain Controllers (primary group)",
            ],
            row.Members.Select(m => m.Text));
        Assert.Equal("and 2,998 more", row.MoreMembersText);
        Assert.Equal("The group DnsAdmins has members: 3,000.", row.Message);
        Assert.Equal("Authenticated Users, DC01", row.AccountsText);
        Assert.Equal(group, row.OpenDn);
        Assert.False(row.CanShowRecords);
    }

    [Fact]
    public void AConditionalForwarder_HasNoRecordsToShow()
    {
        var finding = Finding(DnsFindingCodes.ZoneDelegated, "contoso.test");

        Assert.True(Rows("en-US", Result(finding)).Rows()[0].CanShowRecords);
        Assert.False(Rows("en-US", Result(finding), new HashSet<string> { finding.ZoneDn! }).Rows()[0].CanShowRecords);
    }

    [Fact]
    public void Notes_NameThePartitionHolders_AndCutALongListOfOneKind()
    {
        var zones = Enumerable.Range(1, 13)
            .Select(i => new DnsReviewNotice(DnsReviewNoticeCode.ZoneOwnerNotRead, [$"z{i}.test"]))
            .ToArray();

        var lines = Rows(
            "en-US",
            Noted(
            [
                .. zones,
                new DnsReviewNotice(DnsReviewNoticeCode.PartitionNotHeld, ["DomainDnsZones.contoso.test", string.Empty]),
                new DnsReviewNotice(DnsReviewNoticeCode.RecordsTruncated, ["contoso.test", "1500"]),
            ])).Notices();

        Assert.Equal("The domain controller does not hold the DNS partition DomainDnsZones.contoso.test; its zones were not checked.", lines[0]);
        Assert.Equal("Zone z1.test: its owner could not be read.", lines[1]);
        Assert.Equal("Zone z10.test: its owner could not be read.", lines[10]);
        Assert.Equal("More notes of this kind: 3", lines[11]);
        Assert.Equal("Zone contoso.test: names with more records than were read: 1,500.", lines[12]);
        Assert.Equal(13, lines.Count);
    }

    [Fact]
    public void EveryNoticeCode_HasAText()
    {
        var lines = Rows(
            "en-US",
            Noted([.. Enum.GetValues<DnsReviewNoticeCode>().Select(code => new DnsReviewNotice(code, ["a", "1"]))])).Notices();

        Assert.Equal(Enum.GetValues<DnsReviewNoticeCode>().Length, lines.Count);
        Assert.All(lines, line => Assert.False(line.StartsWith('['), line));
    }

    [Fact]
    public void EveryDynamicKey_ExistsInBothLanguages()
    {
        var keys = DnsReviewText.AllKeys().ToList();
        keys.AddRange(Enum.GetValues<PkiFindingSeverity>().Select(Presentation.Pki.PkiTextKeys.SeverityKey));
        var resources = new ResourceManager(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("pl") })
        {
            var set = resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
            Assert.All(keys, key => Assert.False(string.IsNullOrEmpty(set.GetString(key)), $"{key} ({culture.Name})"));
        }
    }

    [Fact]
    public void EveryMessage_TakesExactlyTheArgumentsOfItsCode_InBothLanguages()
    {
        var resources = new ResourceManager(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

        Assert.Equal(DnsFindingCodes.All.Order(StringComparer.Ordinal), DnsReviewText.ArgumentCounts.Keys.Order(StringComparer.Ordinal));
        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("pl") })
        {
            var set = resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
            var messages = DnsFindingCodes.All.Select(code => (Code: code, Key: DnsReviewText.MessageKey(code)))
                .Concat(DnsReviewText.UnidentifiedCodes.Select(code => (Code: code, Key: DnsReviewText.UnidentifiedMessageKey(code))));
            foreach (var (code, key) in messages)
            {
                var placeholders = Placeholder().Matches(set.GetString(key)!)
                    .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
                    .Distinct()
                    .Order()
                    .ToList();

                Assert.Equal(Enumerable.Range(0, DnsReviewText.ArgumentCounts[code]), placeholders);
            }

            // Titles, explanations and recommendations take none.
            foreach (var key in DnsFindingCodes.All.SelectMany(code => new[]
                     {
                         DnsReviewText.TitleKey(code), DnsReviewText.ExplanationKey(code), DnsReviewText.RecommendationKey(code),
                     }))
            {
                Assert.False(Placeholder().IsMatch(set.GetString(key)!), key);
            }
        }
    }

    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex Placeholder();
}
