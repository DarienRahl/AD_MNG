using System.Globalization;
using System.Text;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.DnsZones.Changes;

/// <summary>A plan of one record change and what the operator has to type before it runs.</summary>
/// <param name="Plan">The plan: one object (the node) with at most one step.</param>
/// <param name="TypedConfirmation">
/// The full name of the record for a deletion or a protected name (<see cref="DnsProtectedNames"/>), else null.
/// </param>
public sealed record DnsRecordPlan(ChangePlan Plan, string? TypedConfirmation)
{
    /// <summary>Counts only (no directory data).</summary>
    public override string ToString() => $"DnsRecordPlan({Plan.Objects.Count} objects, confirmation {TypedConfirmation is not null})";
}

/// <summary>
/// Plans the change of one record (docs/dev/n2-dns-writes.md 2 to 4): reads the zone, the node, the apex, the rights, the
/// domain controller names and the owner of the node again from the session's DC, checks, and builds the values to remove and
/// to add. Nothing is written and nothing is kept.
/// </summary>
public sealed class DnsRecordPlanner(TimeProvider timeProvider)
{
    private static readonly string[] NodeAttributes =
        [Attr.ObjectClass, Attr.Name, DnsAttributes.DnsRecord, DnsAttributes.DnsTombstoned, Attr.NtSecurityDescriptor];

    private static readonly string[] ApexAttributes = [DnsAttributes.DnsRecord];

    private static readonly string[] OwnerAttributes = [Attr.ObjectClass];

    private static readonly string[] HostNameAttributes = [Attr.DnsHostName];

    private static readonly string[] ServiceAccountClasses =
    [
        "computer", ObjectClasses.ManagedServiceAccount, ObjectClasses.GroupManagedServiceAccount,
        ObjectClasses.DelegatedManagedServiceAccount,
    ];

    private readonly TimeProvider _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

    /// <summary>Plans <paramref name="request"/>; problems are issues of the plan's object, errors of the DC propagate.</summary>
    /// <exception cref="ArgumentException">The request misses its data (spec, old value) or names no node.</exception>
    public async Task<DnsRecordPlan> PlanAsync(IDirectorySession session, DnsRecordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        if (request.NodeName.Length == 0)
        {
            throw new ArgumentException("The request names no node.", nameof(request));
        }

        if (request.Operation != DnsRecordOperation.Delete && request.Spec is null)
        {
            throw new ArgumentException("The request has no data.", nameof(request));
        }

        if (request.Operation != DnsRecordOperation.Add && request.OldValue.IsEmpty)
        {
            throw new ArgumentException("The request names no record.", nameof(request));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var zoneDn = DistinguishedName.Parse(request.ZoneDn);
        var draft = new Draft
        {
            Session = session,
            Request = request,
            NodeDn = zoneDn.Child("DC", request.NodeName).ToString(),
        };

        var zone = await DnsZoneCatalogReader.ReadZoneAsync(session, request.ZoneDn, cancellationToken).ConfigureAwait(false);
        draft.ZoneName = zone?.Name ?? DnsText.Printable(zoneDn.IsRoot ? string.Empty : zoneDn.Leaf.Value);
        if (zone is null || !DnsRecordRules.CanEdit(zone))
        {
            draft.Error(DnsIssueCodes.ZoneNotEditable, "The zone is not a forward or reverse primary zone stored in Active Directory.");
            return Finish(draft, null);
        }

        draft.Zone = zone;
        CheckRequest(draft);
        if (draft.HasErrors)
        {
            return Finish(draft, null);
        }

        var node = await ReadNodeAsync(session, draft.NodeDn, cancellationToken).ConfigureAwait(false);
        draft.Node = node;
        if (node is not null && !node.IsNode)
        {
            draft.Error(DnsIssueCodes.NameInvalid, "An object of another class has this name.", null, draft.FullName);
        }
        else if (node is { IsTruncated: true })
        {
            draft.Error(DnsIssueCodes.NodeTruncated, "The name has more records than can be read at once.");
        }

        var apexDn = zoneDn.Child("DC", "@").ToString();
        var soa = request.Operation == DnsRecordOperation.Delete
            ? null
            : await ReadSoaAsync(session, apexDn, cancellationToken).ConfigureAwait(false);
        if (request.Operation != DnsRecordOperation.Delete && soa is null)
        {
            draft.Error(DnsIssueCodes.SoaNotReadable, "The SOA record of the zone cannot be read.");
        }

        if (draft.HasErrors)
        {
            return Finish(draft, null);
        }

        var change = Build(draft, soa);
        if (change is null)
        {
            return Finish(draft, null);
        }

        await CheckRightsAsync(draft, change, cancellationToken).ConfigureAwait(false);
        var domainControllers = await DomainControllerNamesAsync(session, cancellationToken).ConfigureAwait(false);
        var protection = DnsProtectedNames.Of(draft.StoredName, zone.Name, domainControllers);
        change = change with { IsProtected = protection != DnsNameProtection.None };
        Warn(draft, protection);
        await WarnOwnerAsync(draft, cancellationToken).ConfigureAwait(false);
        return Finish(draft, change);
    }

    /// <summary>The checks of the request that need no read of the node.</summary>
    private static void CheckRequest(Draft draft)
    {
        var request = draft.Request;
        if (request.Operation == DnsRecordOperation.Add && !DnsRecordRules.IsValidNodeName(request.NodeName, draft.Zone!.Name))
        {
            draft.Error(DnsIssueCodes.NameInvalid, "The name is not valid.", null, draft.FullName);
        }

        if (request.Operation == DnsRecordOperation.Delete)
        {
            return;
        }

        if (!DnsRecordRules.IsValid(request.Spec!))
        {
            draft.Error(DnsIssueCodes.DataInvalid, "The data of the record is not valid.", null, DnsRecordTypes.Name(request.Spec!.Type));
        }

        if (request.TtlSeconds is { } ttl && !DnsRecordRules.IsValidTtl(ttl))
        {
            draft.Error(DnsIssueCodes.TtlInvalid, "The TTL is not valid.");
        }
    }

    /// <summary>The values to remove and add, or null when there is nothing to write (an error or no change).</summary>
    private DnsRecordChange? Build(Draft draft, DnsSoaData? soa)
    {
        var request = draft.Request;
        var node = draft.Node;
        var values = node?.Values ?? [];
        var records = values.Select(value => DnsRecordParser.Parse(value.Span)).ToList();
        var tombstoned = node is not null
            && (node.Tombstoned == true || (records.Count > 0 && records.TrueForAll(r => r.Type == DnsRecordType.Tombstone)));

        var oldIndex = -1;
        DnsRecord? old = null;
        if (request.Operation != DnsRecordOperation.Add)
        {
            oldIndex = tombstoned ? -1 : values.FindIndex(value => value.Span.SequenceEqual(request.OldValue.Span));
            if (oldIndex < 0)
            {
                draft.Error(DnsIssueCodes.RecordGone, "The record is not there any more.");
                return null;
            }

            old = records[oldIndex];
            draft.Old = old;
            if (!DnsRecordRules.IsEditableType(old.Type))
            {
                draft.Error(DnsIssueCodes.TypeNotEditable, "Records of this type cannot be changed.", null, old.TypeName);
                return null;
            }
        }

        var payload = new DnsRecordChange
        {
            ZoneName = draft.Zone!.Name,
            NodeName = DnsText.Printable(draft.StoredName),
            CreatesNode = node is null,
            Expected = values,
            TombstonedBefore = node?.Tombstoned,
            TombstonedAfter = node is null ? false : node.Tombstoned,
        };
        if (request.Operation == DnsRecordOperation.Delete)
        {
            return Deletion(draft, payload, records, oldIndex);
        }

        var spec = request.Spec!;
        DnsRecordHeader header;
        if (old is null)
        {
            header = new DnsRecordHeader { Serial = soa!.Serial, TtlSeconds = request.TtlSeconds ?? soa.MinimumTtl };
        }
        else
        {
            if (DnsRecordSpec.TryDecode(old) is not { } oldSpec)
            {
                draft.Error(DnsIssueCodes.DataInvalid, "The record cannot be written back exactly; delete it instead.", null, old.TypeName);
                return null;
            }

            if (oldSpec.Type != spec.Type)
            {
                draft.Error(DnsIssueCodes.TypeNotEditable, "A change cannot turn a record into another type.", null, old.TypeName);
                return null;
            }

            header = new DnsRecordHeader
            {
                Rank = old.Rank,
                Flags = old.Flags,
                Serial = soa!.Serial,
                TtlSeconds = request.TtlSeconds ?? old.TtlSeconds,
            };
        }

        if (!DnsRecordRules.IsValidTtl(header.TtlSeconds))
        {
            draft.Error(DnsIssueCodes.TtlInvalid, "The TTL is not valid.");
            return null;
        }

        CheckConflicts(draft, spec, records, oldIndex);
        if (draft.HasErrors)
        {
            return null;
        }

        ReadOnlyMemory<byte> value = DnsRecordEncoder.Encode(spec, header);
        if (old is not null && SameExceptSerial(value.Span, old.Raw.Span))
        {
            draft.Info(IssueCodes.NoChange, "The record already has this data.");
            return null;
        }

        if (old is not null)
        {
            return payload with { Removed = [values[oldIndex]], Added = [value] };
        }

        if (!tombstoned)
        {
            return payload with { Added = [value] };
        }

        // A deleted name: its tombstone goes and the name lives again.
        return payload with
        {
            Removed = [.. values.Where((_, i) => records[i].Type == DnsRecordType.Tombstone)],
            Added = [value],
            TombstonedAfter = false,
        };
    }

    private DnsRecordChange Deletion(Draft draft, DnsRecordChange payload, List<DnsRecord> records, int oldIndex)
    {
        var values = draft.Node!.Values;
        var others = records.Where((record, i) => i != oldIndex && record.Type != DnsRecordType.Tombstone).Any();

        // The zone itself is never marked as deleted.
        if (others || draft.StoredName == "@")
        {
            return payload with { Removed = [values[oldIndex]] };
        }

        // The last record: what the DNS server does - a tombstone, and the object stays.
        return payload with
        {
            Removed = [values[oldIndex], .. values.Where((_, i) => records[i].Type == DnsRecordType.Tombstone)],
            Added = [DnsRecordEncoder.Tombstone(_timeProvider.GetUtcNow())],
            TombstonedAfter = true,
        };
    }

    /// <summary>CNAME next to other data, a CNAME at the apex, and the same data twice.</summary>
    private static void CheckConflicts(Draft draft, DnsRecordSpec spec, List<DnsRecord> records, int oldIndex)
    {
        var others = records
            .Where((record, i) => i != oldIndex && record.Type is not (DnsRecordType.Tombstone
                // DNSSEC records may stand next to a CNAME.
                or DnsRecordType.RRSIG or DnsRecordType.SIG or DnsRecordType.NSEC or DnsRecordType.NSEC3 or DnsRecordType.NXT))
            .ToList();
        if (spec.Type == DnsRecordType.CNAME && draft.StoredName == "@")
        {
            draft.Error(DnsIssueCodes.CnameAtApex, "The zone itself cannot be a CNAME.");
        }
        else if (spec.Type == DnsRecordType.CNAME ? others.Count > 0 : others.Exists(r => r.Type == DnsRecordType.CNAME))
        {
            draft.Error(DnsIssueCodes.CnameConflict, "A CNAME record cannot stand next to other records of the name.");
        }

        if (others.Exists(record => IsSame(record, spec)))
        {
            draft.Error(DnsIssueCodes.DuplicateRecord, "The name already has this record.");
        }
    }

    private static bool IsSame(DnsRecord record, DnsRecordSpec spec)
    {
        if (record.Type != spec.Type)
        {
            return false;
        }

        if (DnsRecordSpec.TryDecode(record) is { } other)
        {
            return other.SameData(spec);
        }

        var written = DnsRecordEncoder.Encode(spec, DnsRecordHeader.Of(record));
        return written.AsSpan(DnsRecord.HeaderLength).SequenceEqual(record.Raw.Span[DnsRecord.HeaderLength..]);
    }

    /// <summary>Two values that differ in the zone serial only say the same.</summary>
    private static bool SameExceptSerial(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second) =>
        first.Length == second.Length && first[..8].SequenceEqual(second[..8]) && first[12..].SequenceEqual(second[12..]);

    private static async Task CheckRightsAsync(Draft draft, DnsRecordChange change, CancellationToken cancellationToken)
    {
        if (change.CreatesNode)
        {
            var zone = await draft.Session.GetEffectivePermissionsAsync(draft.Zone!.Dn, cancellationToken).ConfigureAwait(false);
            if (!zone.CanCreate(DnsAttributes.DnsNodeClass))
            {
                draft.Error(IssueCodes.CannotCreateChild, "The window's account cannot create records in the zone.");
            }

            return;
        }

        var node = await draft.Session.GetEffectivePermissionsAsync(draft.NodeDn, cancellationToken).ConfigureAwait(false);
        if (!node.CanWrite(DnsAttributes.DnsRecord))
        {
            draft.Error(IssueCodes.NotWritable, "The window's account cannot change the records of this name.", DnsAttributes.DnsRecord);
        }
        else if (change.TombstonedAfter != change.TombstonedBefore && !node.CanWrite(DnsAttributes.DnsTombstoned))
        {
            draft.Error(IssueCodes.NotWritable, "The window's account cannot mark the name as deleted or live.", DnsAttributes.DnsTombstoned);
        }
    }

    private static void Warn(Draft draft, DnsNameProtection protection)
    {
        var request = draft.Request;
        var zone = draft.Zone!;
        var fullName = draft.FullName;
        switch (protection)
        {
            case DnsNameProtection.Apex:
                draft.Warning(DnsIssueCodes.ApexRecord, "This is a record of the zone itself.", fullName);
                break;
            case DnsNameProtection.Locator:
                draft.Warning(DnsIssueCodes.LocatorRecord, "Clients find domain controllers by this name.", fullName);
                break;
            case DnsNameProtection.DomainController:
                draft.Warning(DnsIssueCodes.DomainControllerName, "This is the name of a domain controller.", fullName);
                break;
        }

        if (DnsProtectedNames.IsWildcardOrWpad(draft.StoredName))
        {
            draft.Warning(DnsIssueCodes.WildcardOrWpad, "A * record answers every unknown name; wpad directs web proxies.");
        }

        if (request.Spec is { } spec && request.Operation != DnsRecordOperation.Delete)
        {
            if (spec.Type is DnsRecordType.A or DnsRecordType.AAAA ? zone.Kind == DnsZoneKind.Reverse
                : spec.Type == DnsRecordType.PTR && zone.Kind == DnsZoneKind.Forward)
            {
                draft.Warning(DnsIssueCodes.UnusualForZone, "This type of record is unusual in this kind of zone.");
            }

            var target = spec switch
            {
                DnsHostSpec host => host.Target,
                DnsMxSpec mx => mx.Exchange,
                DnsSrvSpec srv => srv.Target,
                _ => null,
            };
            if (target is not null && DnsRecordRules.IsSingleLabel(target))
            {
                draft.Warning(DnsIssueCodes.TargetSingleLabel, "The target is one label only.", target);
            }
        }

        if (request.Operation == DnsRecordOperation.Change && draft.Old is { IsStatic: false })
        {
            draft.Info(DnsIssueCodes.BecomesStatic, "The record becomes static: scavenging never removes it.");
        }

        if (draft.Node is null && zone.Properties.DynamicUpdate == DnsDynamicUpdate.SecureOnly)
        {
            draft.Info(DnsIssueCodes.NameOwnedByOperator, "The new name belongs to your account: a computer cannot update it.");
        }
    }

    /// <summary>
    /// A record with a time stamp, or a node owned by a computer or a service account: the client may register it again.
    /// </summary>
    private static async Task WarnOwnerAsync(Draft draft, CancellationToken cancellationToken)
    {
        if (draft.Node is null)
        {
            return;
        }

        var dynamic = draft.Old is { } old
            ? !old.IsStatic
            : draft.Node.Values.Any(value => !DnsRecordParser.Parse(value.Span).IsStatic);
        if (dynamic || await IsOwnedByClientAsync(draft.Session, draft.Node.OwnerSid, cancellationToken).ConfigureAwait(false))
        {
            draft.Warning(DnsIssueCodes.ClientRecord, "The client of this name may register the record again or overwrite it.");
        }
    }

    private static async Task<bool> IsOwnedByClientAsync(IDirectorySession session, string? ownerSid, CancellationToken cancellationToken)
    {
        // Only accounts of the domain (not SYSTEM or a built-in group).
        if (ownerSid is null || !ownerSid.StartsWith("S-1-5-21-", StringComparison.Ordinal))
        {
            return false;
        }

        var search = new DirectorySearch
        {
            BaseDn = session.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.EqualBinary(Attr.ObjectSid, AdConvert.SidToBytes(ownerSid)),
            Attributes = OwnerAttributes,
            PageSize = 2,
        };
        await foreach (var obj in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            var classes = obj.GetStrings(Attr.ObjectClass);
            return ServiceAccountClasses.Any(c => classes.Contains(c, StringComparer.OrdinalIgnoreCase));
        }

        return false;
    }

    /// <summary>The host names of the domain controllers of the window's domain (also read-only ones).</summary>
    private static async Task<List<string>> DomainControllerNamesAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = session.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.And(
                LdapFilter.Equal(Attr.ObjectCategory, "computer"),
                LdapFilter.Or(
                    LdapFilter.BitAnd(Attr.UserAccountControl, (long)UserAccountControl.ServerTrustAccount),
                    LdapFilter.BitAnd(Attr.UserAccountControl, (long)UserAccountControl.PartialSecretsAccount))),
            Attributes = HostNameAttributes,
            PageSize = 200,
        };
        var names = new List<string>();
        await foreach (var obj in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            if (obj.GetString(Attr.DnsHostName) is { Length: > 0 } name)
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <summary>The node as it is now; null when there is none.</summary>
    private static async Task<NodeState?> ReadNodeAsync(IDirectorySession session, string nodeDn, CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = nodeDn,
            Scope = SearchScope.Base,
            Filter = LdapFilter.Present(Attr.ObjectClass),
            Attributes = NodeAttributes,
            PageSize = 1,
            ReadSecurityDescriptor = true,
            SecurityDescriptorParts = SecurityDescriptorRights.Owner,
        };
        try
        {
            await foreach (var obj in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                return new NodeState(
                    obj.GetString(Attr.Name) ?? obj.Dn.Name,
                    obj.GetStrings(Attr.ObjectClass).Contains(DnsAttributes.DnsNodeClass, StringComparer.OrdinalIgnoreCase),
                    Values(obj, out var truncated),
                    truncated,
                    obj.GetBoolean(DnsAttributes.DnsTombstoned),
                    DnsOwner.Read(obj).Owner);
            }
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            return null;
        }

        return null;
    }

    private static async Task<DnsSoaData?> ReadSoaAsync(IDirectorySession session, string apexDn, CancellationToken cancellationToken)
    {
        DirectoryObject? apex;
        try
        {
            apex = await session.GetAsync(apexDn, ApexAttributes, cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.AccessDenied)
        {
            return null;
        }

        return apex is null
            ? null
            : Values(apex, out _).Select(value => DnsRecordParser.Parse(value.Span).Data).OfType<DnsSoaData>().FirstOrDefault();
    }

    /// <summary>The values of <c>dnsRecord</c>; <paramref name="truncated"/> when the server sent only a range of them.</summary>
    internal static List<ReadOnlyMemory<byte>> Values(DirectoryObject obj, out bool truncated)
    {
        truncated = false;
        var result = new List<ReadOnlyMemory<byte>>();
        if (obj.TryGet(DnsAttributes.DnsRecord, out var values))
        {
            truncated = values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase)
                && !values.Name.EndsWith("-*", StringComparison.Ordinal);
            foreach (var value in values)
            {
                result.Add(value as byte[] ?? Encoding.UTF8.GetBytes((string)value));
            }
        }

        return result;
    }

    private DnsRecordPlan Finish(Draft draft, DnsRecordChange? change)
    {
        var session = draft.Session;
        var obj = new ObjectPlan
        {
            DistinguishedName = draft.NodeDn,
            DisplayName = draft.FullName,
            Kind = ObjectKind.Unknown,
            ObjectClasses = ["top", DnsAttributes.DnsNodeClass],
            Changes = change is null ? [] : [new PlannedChange { Action = ChangeAction.WriteDnsRecords, Dns = change }],
            Issues = draft.Issues,
            PowerShell = change is null ? null : DnsPowerShell.Of(change, session.Info.Server),
        };
        var plan = new ChangePlan
        {
            Objects = [obj],
            Title = draft.Request.Title,
            CreatedAt = _timeProvider.GetUtcNow(),
            Server = session.Info.Server,
        };
        return new DnsRecordPlan(plan, change?.ConfirmationText);
    }

    /// <summary>The node as read.</summary>
    private sealed record NodeState(
        string Name,
        bool IsNode,
        List<ReadOnlyMemory<byte>> Values,
        bool IsTruncated,
        bool? Tombstoned,
        string? OwnerSid)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NodeState({Values.Count} values)");
    }

    /// <summary>What the planner has found so far.</summary>
    private sealed class Draft
    {
        public required IDirectorySession Session { get; init; }

        public required DnsRecordRequest Request { get; init; }

        public required string NodeDn { get; init; }

        public string ZoneName { get; set; } = string.Empty;

        public DnsZone? Zone { get; set; }

        public NodeState? Node { get; set; }

        /// <summary>The record to change or delete.</summary>
        public DnsRecord? Old { get; set; }

        /// <summary>The node name as the directory spells it (the request's for a new name).</summary>
        public string StoredName => Node?.Name ?? Request.NodeName;

        public string FullName => DnsRecordRules.FullName(DnsText.Printable(StoredName), ZoneName);

        public List<ValidationIssue> Issues { get; } = [];

        public bool HasErrors => Issues.Exists(i => i.Severity == IssueSeverity.Error);

        public void Error(string code, string message, string? attribute = null, string? argument = null) =>
            Add(IssueSeverity.Error, code, message, attribute, argument);

        public void Warning(string code, string message, string? argument = null) => Add(IssueSeverity.Warning, code, message, null, argument);

        public void Info(string code, string message) => Add(IssueSeverity.Info, code, message, null, null);

        private void Add(IssueSeverity severity, string code, string message, string? attribute, string? argument) =>
            Issues.Add(new ValidationIssue(severity, code, message, attribute) { Arguments = argument is null ? [] : [argument] });
    }
}
