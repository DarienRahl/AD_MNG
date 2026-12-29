using AdMng.Core.DnsZones;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.DnsZones;

/// <summary>One entry of a record type list; <see cref="Type"/> null is "All types".</summary>
/// <param name="Type">The type, or null for every type.</param>
/// <param name="Name">The text of the entry.</param>
public sealed record DnsRecordTypeOption(DnsRecordType? Type, string Name)
{
    /// <summary>"All types" first, then <paramref name="types"/> by name (a tombstone is "Deleted record").</summary>
    internal static List<DnsRecordTypeOption> For(ILocalizer localizer, IEnumerable<DnsRecordType> types) =>
    [
        new(null, localizer[L.DnsZones.AllTypes]),
        .. types.Select(type => Of(localizer, type)).OrderBy(option => option.Name, StringComparer.OrdinalIgnoreCase),
    ];

    internal static DnsRecordTypeOption Of(ILocalizer localizer, DnsRecordType type) =>
        new(type, type == DnsRecordType.Tombstone ? localizer[L.DnsZones.TypeDeleted] : DnsRecordTypes.Name(type));

    /// <summary>The type name only.</summary>
    public override string ToString() => Type is { } type ? DnsRecordTypes.Name(type) : "*";
}

/// <summary>Why a partition shows no zones.</summary>
/// <param name="Status">Not held by the window's domain controller, or not readable.</param>
/// <param name="Text">The sentence, with the partition and the domain controllers that hold it.</param>
public sealed record DnsPartitionNote(DnsPartitionStatus Status, string Text)
{
    /// <summary>The state only (the text names directory objects).</summary>
    public override string ToString() => $"DnsPartitionNote({Status})";
}
