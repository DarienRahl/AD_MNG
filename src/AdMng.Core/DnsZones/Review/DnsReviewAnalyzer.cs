using System.Globalization;
using AdMng.Core.Pki;

namespace AdMng.Core.DnsZones.Review;

/// <summary>The rules of the DNS security review (docs/dev/n1b-dns-security.md 3.2), pure.</summary>
public static class DnsReviewAnalyzer
{
    private const string AuthenticatedUsersSid = "S-1-5-11";

    /// <summary>The rights that let their holder take the zone over.</summary>
    private const DnsRight Takeover = DnsRight.FullControl | DnsRight.WriteDacl | DnsRight.WriteOwner;

    /// <summary>The record types that make <c>*</c> or <c>wpad</c> answer a client.</summary>
    private static readonly DnsRecordType[] AnswerTypes =
        [DnsRecordType.A, DnsRecordType.AAAA, DnsRecordType.CNAME, DnsRecordType.DNAME, DnsRecordType.NS];

    private static readonly string[] ProtectionNames = ["*", "wpad"];

    /// <summary>Judges <paramref name="snapshot"/>; most severe first.</summary>
    public static DnsReviewResult Analyze(DnsReviewSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var findings = new List<DnsFinding>();
        foreach (var zone in snapshot.Zones)
        {
            Owner(snapshot, zone, findings);
            Permissions(snapshot, zone, findings);
            DynamicUpdates(zone, findings);
            Records(snapshot, zone, findings);
            Aging(snapshot, zone, findings);
        }

        Groups(snapshot, findings);
        var ordered = findings
            .OrderByDescending(f => f.Severity)
            .ThenBy(f => f.Category)
            .ThenBy(f => f.Code, StringComparer.Ordinal)
            .ThenBy(f => f.ZoneName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.ZoneDn, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.RecordName, StringComparer.Ordinal)
            .ToList();
        return new DnsReviewResult(ordered, snapshot.Notices, snapshot.Zones.Count, snapshot.RecordsRead)
        {
            Trustees = snapshot.Trustees,
        };
    }

    private static DnsFinding OfZone(DnsZoneFacts zone, string code, PkiFindingSeverity severity, DnsFindingCategory category) => new()
    {
        Code = code,
        Severity = severity,
        Category = category,
        ZoneDn = zone.Dn,
        ZoneName = zone.Name,
        Arguments = [zone.Name],
    };

    private static DnsTrustee Trustee(DnsReviewSnapshot snapshot, string sid) =>
        snapshot.Trustees.TryGetValue(sid, out var trustee) ? trustee : new DnsTrustee(sid, null, PrincipalClass.Other);

    private static void Owner(DnsReviewSnapshot snapshot, DnsZoneFacts zone, List<DnsFinding> findings)
    {
        if (zone.OwnerSid is not { } sid)
        {
            return;
        }

        var owner = Trustee(snapshot, sid);
        if (owner.Class == PrincipalClass.Tier0)
        {
            return;
        }

        var severity = owner.IsOtherDomain ? PkiFindingSeverity.Info
            : owner.Class == PrincipalClass.Broad ? PkiFindingSeverity.High
            : PkiFindingSeverity.Medium;
        findings.Add(OfZone(zone, DnsFindingCodes.ZoneOwnerUnexpected, severity, DnsFindingCategory.Permissions) with
        {
            Arguments = [zone.Name, owner.Name ?? owner.Sid],
            Principals = [Principal(owner, null)],
            TotalCount = 1,
            Notes = owner.IsOtherDomain ? DnsFindingNotes.OtherDomain : DnsFindingNotes.None,
        });
    }

    private static void Permissions(DnsReviewSnapshot snapshot, DnsZoneFacts zone, List<DnsFinding> findings)
    {
        if (zone.Grants is not { } grants)
        {
            return;
        }

        var create = new List<(DnsTrustee Trustee, DnsZoneGrant Grant)>();
        var broad = new List<(DnsTrustee Trustee, DnsZoneGrant Grant)>();
        var delegated = new List<(DnsTrustee Trustee, DnsZoneGrant Grant)>();
        var foreign = new List<(DnsTrustee Trustee, DnsZoneGrant Grant)>();
        foreach (var grant in grants)
        {
            var trustee = Trustee(snapshot, grant.Sid);
            var rights = grant.All;
            if (rights == DnsRight.None || trustee.Class == PrincipalClass.Tier0)
            {
                continue;
            }

            var list = trustee.Class == PrincipalClass.Broad
                ? rights == DnsRight.CreateRecords && !trustee.IsAnyone ? create : broad
                : trustee.IsOtherDomain ? foreign : delegated;
            list.Add((trustee, grant));
        }

        // Only forward and reverse zones hold records that computers register; elsewhere "may only create" says nothing.
        if (zone.Kind is DnsZoneKind.Forward or DnsZoneKind.Reverse)
        {
            Add(create, DnsFindingCodes.AccountsCanCreateRecords, _ => PkiFindingSeverity.Info,
                create.TrueForAll(h => h.Trustee.Sid == AuthenticatedUsersSid) ? DnsFindingNotes.FactorySetting : DnsFindingNotes.None);
        }

        Add(broad, DnsFindingCodes.ZoneWritableByBroad,
            holders => holders.Any(h => (h.Grant.All & Takeover) != 0) ? PkiFindingSeverity.Critical : PkiFindingSeverity.High,
            DnsFindingNotes.None);
        Add(delegated, DnsFindingCodes.ZoneDelegated, _ => PkiFindingSeverity.Medium, DnsFindingNotes.None);
        Add(foreign, DnsFindingCodes.ZoneDelegated, _ => PkiFindingSeverity.Info, DnsFindingNotes.OtherDomain);

        void Add(
            List<(DnsTrustee Trustee, DnsZoneGrant Grant)> holders,
            string code,
            Func<List<(DnsTrustee Trustee, DnsZoneGrant Grant)>, PkiFindingSeverity> severity,
            DnsFindingNotes notes)
        {
            if (holders.Count == 0)
            {
                return;
            }

            // A new name is not inherited into records, so only other rights say "applies to records".
            if (code != DnsFindingCodes.AccountsCanCreateRecords && holders.Exists(h => h.Grant.OnRecords != DnsRight.None))
            {
                notes |= DnsFindingNotes.AppliesToRecords;
            }

            findings.Add(OfZone(zone, code, severity(holders), DnsFindingCategory.Permissions) with
            {
                Principals = Principals(holders.Select(h => (h.Trustee, h.Grant.All))),
                TotalCount = holders.Count,
                Notes = notes,
            });
        }
    }

    private static void DynamicUpdates(DnsZoneFacts zone, List<DnsFinding> findings)
    {
        if (zone.Kind is DnsZoneKind.Forward or DnsZoneKind.Reverse && zone.DynamicUpdate == DnsDynamicUpdate.NonsecureAndSecure)
        {
            findings.Add(OfZone(
                zone,
                DnsFindingCodes.NonsecureDynamicUpdate,
                zone.IsDomainZone ? PkiFindingSeverity.Critical : PkiFindingSeverity.High,
                DnsFindingCategory.DynamicUpdates));
        }
    }

    private static void Records(DnsReviewSnapshot snapshot, DnsZoneFacts zone, List<DnsFinding> findings)
    {
        if (zone.BroadWriters is { } writers)
        {
            findings.Add(OfZone(zone, DnsFindingCodes.RecordsWritableByBroad, PkiFindingSeverity.High, DnsFindingCategory.Permissions) with
            {
                Arguments = [zone.Name, Number(writers.Count)],
                Principals = Principals(writers.Grants.Select(g => (Trustee(snapshot, g.Sid), g.Rights))),
                Examples = writers.Examples,
                TotalCount = writers.Count,
            });
        }

        foreach (var record in zone.Sensitive)
        {
            SensitiveWriters(snapshot, zone, record, findings);
        }

        if (zone.Kind != DnsZoneKind.Forward)
        {
            return;
        }

        foreach (var name in ProtectionNames)
        {
            Protection(snapshot, zone, name, findings);
        }
    }

    private static void SensitiveWriters(DnsReviewSnapshot snapshot, DnsZoneFacts zone, DnsSensitiveRecord record, List<DnsFinding> findings)
    {
        var holders = (record.Writers ?? [])
            .Select(g => (Trustee: Trustee(snapshot, g.Sid), g.Rights))
            .Where(h => h.Rights != DnsRight.None && h.Trustee.Class != PrincipalClass.Tier0)
            .ToList();
        if (holders.Count == 0)
        {
            return;
        }

        var severity = holders.Exists(h => h.Trustee.Class == PrincipalClass.Broad) ? PkiFindingSeverity.High
            : holders.TrueForAll(h => h.Trustee.IsOtherDomain) ? PkiFindingSeverity.Info
            : PkiFindingSeverity.Medium;
        findings.Add(OfZone(zone, DnsFindingCodes.SensitiveRecordWritable, severity, DnsFindingCategory.Permissions) with
        {
            RecordName = record.Name,
            Arguments = [zone.Name, record.Name],
            Principals = Principals(holders),
            TotalCount = holders.Count,
            Notes = holders.Exists(h => h.Trustee.IsOtherDomain) ? DnsFindingNotes.OtherDomain : DnsFindingNotes.None,
        });
    }

    private static void Protection(DnsReviewSnapshot snapshot, DnsZoneFacts zone, string name, List<DnsFinding> findings)
    {
        var record = zone.Sensitive.FirstOrDefault(r => r.Name == name);
        if (record is null || (!record.IsLive && !record.IsEmpty))
        {
            // _msdcs holds service names only; a zone whose records were not read cannot say a record is missing.
            if (zone.RecordsRead && !zone.Name.StartsWith("_msdcs.", StringComparison.OrdinalIgnoreCase))
            {
                findings.Add(OfZone(zone, DnsFindingCodes.ProtectionRecordMissing, PkiFindingSeverity.Low, DnsFindingCategory.ProtectionRecords) with
                {
                    RecordName = name,
                    Arguments = [zone.Name, name],
                    TotalCount = 1,
                    Notes = name == "wpad" ? DnsFindingNotes.QueryBlockListMayBlock : DnsFindingNotes.None,
                });
            }

            return;
        }

        if (!record.IsLive || !record.Types.Any(AnswerTypes.Contains))
        {
            return;
        }

        var owner = record.OwnerSid is { } sid ? Trustee(snapshot, sid) : null;
        var ownerUnexpected = owner is { Class: not PrincipalClass.Tier0 };
        // The record's own list says who may write it, inherited entries included (none when inheritance is turned off).
        // Only when it was not read is it assumed to inherit what the zone gives on every record.
        var held = record.AllWriters is { } own
            ? own.Select(g => (Trustee: Trustee(snapshot, g.Sid), g.Rights))
            : (zone.Grants ?? []).Select(g => (Trustee: Trustee(snapshot, g.Sid), Rights: g.OnRecords));
        var writers = held
            .Where(h => h.Trustee.Class == PrincipalClass.Broad && h.Rights != DnsRight.None)
            .GroupBy(h => h.Trustee.Sid, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.First().Trustee, g.Aggregate(DnsRight.None, (all, h) => DnsAclEvaluator.Combine(all, h.Rights))))
            .ToList();
        var high = writers.Count > 0 || owner is { Class: not PrincipalClass.Tier0, IsOtherDomain: false };
        var principals = new List<PkiPrincipal>();
        if (ownerUnexpected)
        {
            principals.Add(Principal(owner!, null));
        }

        principals.AddRange(Principals(writers));
        findings.Add(OfZone(zone, DnsFindingCodes.ProtectionRecordAnswers,
            high ? PkiFindingSeverity.High : PkiFindingSeverity.Medium, DnsFindingCategory.ProtectionRecords) with
        {
            RecordName = name,
            Arguments = [zone.Name, name, string.Join(", ", record.Types.Where(AnswerTypes.Contains).Select(DnsRecordTypes.Name))],
            Principals = principals,
            TotalCount = 1,
            Notes = owner is { IsOtherDomain: true } ? DnsFindingNotes.OtherDomain : DnsFindingNotes.None,
        });
    }

    private static void Aging(DnsReviewSnapshot snapshot, DnsZoneFacts zone, List<DnsFinding> findings)
    {
        if (!zone.AgingEnabled && zone.StaleRecords > 0 && zone.StaleRecords >= snapshot.StaleThreshold)
        {
            findings.Add(OfZone(zone, DnsFindingCodes.AgingOffStaleRecords, PkiFindingSeverity.Low, DnsFindingCategory.Aging) with
            {
                Arguments = [zone.Name, Number(zone.StaleRecords)],
                Examples = zone.StaleExamples,
                TotalCount = zone.StaleRecords,
            });
        }
    }

    private static void Groups(DnsReviewSnapshot snapshot, List<DnsFinding> findings)
    {
        if (snapshot.DnsAdmins is { MemberCount: > 0 } admins)
        {
            var severity = admins.HasBroadMember ? PkiFindingSeverity.Critical
                : admins.AllMembersTier0 ? PkiFindingSeverity.Info
                : PkiFindingSeverity.High;
            findings.Add(OfGroup(admins, DnsFindingCodes.DnsAdminsMembers, severity));
        }

        if (snapshot.DnsUpdateProxy is { MemberCount: > 0 } proxy)
        {
            var severity = proxy.HasBroadMember ? PkiFindingSeverity.Critical
                : proxy.HasDomainController ? PkiFindingSeverity.High
                : PkiFindingSeverity.Medium;
            findings.Add(OfGroup(proxy, DnsFindingCodes.DnsUpdateProxyMembers, severity));
        }
    }

    private static DnsFinding OfGroup(DnsGroupFacts group, string code, PkiFindingSeverity severity) => new()
    {
        Code = code,
        Severity = severity,
        Category = DnsFindingCategory.Groups,
        GroupDn = group.Dn,
        Arguments = [group.Name, Number(group.MemberCount)],
        Members = group.Members,
        TotalCount = group.MemberCount,
    };

    private static PkiPrincipal Principal(DnsTrustee trustee, DnsRight? right) =>
        new(trustee.Sid, trustee.Name, trustee.Class, -1, !trustee.IsOtherDomain, right?.ToString());

    /// <summary>One principal per trustee and right, broad trustees first.</summary>
    private static List<PkiPrincipal> Principals(IEnumerable<(DnsTrustee Trustee, DnsRight Rights)> holders) =>
    [
        .. holders
            .OrderByDescending(h => h.Trustee.Class == PrincipalClass.Broad)
            .ThenBy(h => h.Trustee.Name ?? h.Trustee.Sid, StringComparer.OrdinalIgnoreCase)
            .SelectMany(h => DnsAclEvaluator.Split(h.Rights).Select(right => Principal(h.Trustee, right))),
    ];

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
