namespace AdMng.Core.DnsZones.Changes;

/// <summary>
/// The issue codes of the DNS record planner, besides <see cref="Batch.IssueCodes.CannotCreateChild"/>,
/// <see cref="Batch.IssueCodes.NotWritable"/> (its attribute: <c>dnsRecord</c> or <c>dNSTombstoned</c>) and
/// <see cref="Batch.IssueCodes.NoChange"/> (docs/dev/n2-dns-writes.md 4.1). <c>{0}</c> below is the first of
/// <see cref="Batch.ValidationIssue.Arguments"/>; codes without it have no argument. All findings are on the object.
/// </summary>
public static class DnsIssueCodes
{
    // Errors.

    /// <summary>The zone is not a forward or reverse primary zone stored in AD, or it is gone.</summary>
    public const string ZoneNotEditable = "DnsZoneNotEditable";

    /// <summary>The record's type ({0}) cannot be changed or deleted here.</summary>
    public const string TypeNotEditable = "DnsTypeNotEditable";

    /// <summary>The name ({0}) is not a valid name of the zone, or an object of another class has it.</summary>
    public const string NameInvalid = "DnsNameInvalid";

    /// <summary>The data is not valid ({0}: the type), or the old record cannot be written back exactly (delete it).</summary>
    public const string DataInvalid = "DnsDataInvalid";

    public const string TtlInvalid = "DnsTtlInvalid";

    /// <summary>A CNAME cannot stand next to another record of the name.</summary>
    public const string CnameConflict = "DnsCnameConflict";

    public const string CnameAtApex = "DnsCnameAtApex";

    /// <summary>The name already has a record with the same type and data.</summary>
    public const string DuplicateRecord = "DnsDuplicateRecord";

    /// <summary>The record to change or delete is not there any more (changed, removed or the name was deleted).</summary>
    public const string RecordGone = "DnsRecordGone";

    /// <summary>The name has more than 1 500 records; only a part was read.</summary>
    public const string NodeTruncated = "DnsNodeTruncated";

    /// <summary>The zone's SOA record is not readable, so no record can be added or changed.</summary>
    public const string SoaNotReadable = "DnsSoaNotReadable";

    // Warnings.

    /// <summary>A record of the zone itself ({0}: the full name).</summary>
    public const string ApexRecord = "DnsApexRecord";

    /// <summary>A name by which clients find domain controllers ({0}: the full name).</summary>
    public const string LocatorRecord = "DnsLocatorRecord";

    /// <summary>The host name of a domain controller ({0}: the full name).</summary>
    public const string DomainControllerName = "DnsDomainControllerName";

    /// <summary>A time stamp, or an owner that is a computer or service account: the client may write it again.</summary>
    public const string ClientRecord = "DnsClientRecord";

    public const string WildcardOrWpad = "DnsWildcardOrWpad";

    /// <summary>An address record in a reverse zone or a PTR record in a forward zone.</summary>
    public const string UnusualForZone = "DnsUnusualForZone";

    /// <summary>A target of one label ({0}).</summary>
    public const string TargetSingleLabel = "DnsTargetSingleLabel";

    // Information.

    /// <summary>A record with a time stamp is changed: it becomes static.</summary>
    public const string BecomesStatic = "DnsBecomesStatic";

    /// <summary>A new name in a zone with secure updates belongs to the operator's account.</summary>
    public const string NameOwnedByOperator = "DnsNameOwnedByOperator";

    /// <summary>Every code of this class (the localization test asks for a text of each).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        ZoneNotEditable, TypeNotEditable, NameInvalid, DataInvalid, TtlInvalid, CnameConflict, CnameAtApex, DuplicateRecord,
        RecordGone, NodeTruncated, SoaNotReadable, ApexRecord, LocatorRecord, DomainControllerName, ClientRecord,
        WildcardOrWpad, UnusualForZone, TargetSingleLabel, BecomesStatic, NameOwnedByOperator,
    ];
}
