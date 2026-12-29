using System.Globalization;
using AdMng.Core.DnsZones;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// One record of the records list, or a tombstoned name without records. The texts are built when asked. It holds directory
/// data; <see cref="ToString"/> shows the type only.
/// </summary>
public sealed class DnsRecordRowViewModel : ObservableObject
{
    private const int NumericLabelWidth = 20;

    private readonly ILocalizer _localizer;
    private readonly DnsAgingState _aging;
    private IReadOnlyDictionary<string, string> _owners;

    internal DnsRecordRowViewModel(
        DnsZone zone,
        DnsNode node,
        DnsRecord? record,
        ILocalizer localizer,
        IReadOnlyDictionary<string, string> owners,
        DateTimeOffset now)
    {
        Zone = zone;
        Node = node;
        Record = record;
        _localizer = localizer;
        _owners = owners;
        _aging = record is null ? default : DnsAging.Evaluate(record, zone.Properties, now);
        SortKey = SortKeyOf(node.Name);
    }

    /// <summary>The zone of the record.</summary>
    public DnsZone Zone { get; }

    /// <summary>The name the record belongs to.</summary>
    public DnsNode Node { get; }

    /// <summary>The record; null for a tombstoned name without values.</summary>
    public DnsRecord? Record { get; }

    /// <summary>Orders names as a zone file would: the zone itself first, then by labels from the zone down, numbers by value.</summary>
    internal string SortKey { get; }

    public string ZoneName => Zone.Name;

    public string Name => Node.Name;

    public string FullName => Node.FullName;

    public string NodeDn => Node.Dn;

    /// <summary>The record type; <see cref="DnsRecordType.Tombstone"/> for a deleted name without values.</summary>
    public DnsRecordType Type => Record?.Type ?? DnsRecordType.Tombstone;

    public bool IsDeleted => Node.IsTombstoned || Type == DnsRecordType.Tombstone;

    public bool IsStale => _aging.IsStale;

    public bool IsTruncated => Node.IsTruncated;

    public bool IsMalformed => Record?.IsMalformed == true;

    public string TypeText => Type == DnsRecordType.Tombstone ? _localizer[L.DnsZones.TypeDeleted] : DnsRecordTypes.Name(Type);

    /// <summary>The data in zone file notation; for a deleted record the time of the deletion.</summary>
    public string DataText => Record?.Data switch
    {
        null => string.Empty,
        DnsTombstoneData tombstone => tombstone.DeletedAt is { } at ? _localizer.Format(L.DnsZones.DeletedAt, DnsDisplay.Date(_localizer, at)) : string.Empty,
        var data => data.Text,
    };

    public string TtlText => Record is null || Record.Type == DnsRecordType.Tombstone ? string.Empty : Record.Ttl.ToString("c", CultureInfo.InvariantCulture);

    /// <summary>"static", or the time of the last refresh.</summary>
    public string TimestampText => Record is null || Record.Type == DnsRecordType.Tombstone
        ? string.Empty
        : Record.IsStatic ? _localizer[L.DnsZones.Static] : DnsDisplay.Date(_localizer, Record.Timestamp);

    /// <summary>From when on scavenging may remove the record; empty when it never does (static, aging off).</summary>
    public string ScavengeableFromText => IsDeleted || _aging.ScavengeableAt is not { } at ? string.Empty : DnsDisplay.Date(_localizer, at);

    /// <summary>"Deleted", "Stale", "Not all records read", "Not decoded"; empty for an ordinary record.</summary>
    public string StateText
    {
        get
        {
            var parts = new List<string>(2);
            if (IsDeleted)
            {
                parts.Add(_localizer[L.DnsZones.StateDeleted]);
            }

            if (IsStale)
            {
                parts.Add(_localizer[L.DnsZones.StateStale]);
            }

            if (IsTruncated)
            {
                parts.Add(_localizer[L.DnsZones.StateTruncated]);
            }

            if (IsMalformed)
            {
                parts.Add(_localizer[L.DnsZones.StateNotDecoded]);
            }

            return string.Join(", ", parts);
        }
    }

    public string? OwnerSid => Node.OwnerSid;

    /// <summary>The owner of the name: its name, its SID when unresolved, "–" when not read.</summary>
    public string OwnerText => DnsDisplay.Owner(_localizer, _owners, Node.OwnerSid);

    /// <summary>The owner names were resolved.</summary>
    internal void SetOwners(IReadOnlyDictionary<string, string> owners)
    {
        _owners = owners;
        OnPropertyChanged(nameof(OwnerText));
    }

    /// <summary>Every text changed (the language).</summary>
    internal void RefreshTexts() => OnPropertyChanged(string.Empty);

    /// <summary>The type only (no directory data).</summary>
    public override string ToString() => $"DnsRecordRow({DnsRecordTypes.Name(Type)})";

    /// <summary>The labels of the name from the last (next to the zone) to the first; numbers padded so they order by value.</summary>
    private static string SortKeyOf(string name)
    {
        if (name is "@")
        {
            return string.Empty;
        }

        var labels = name.Split('.');
        Array.Reverse(labels);
        return string.Join('\u0001', labels.Select(label => label.Length > 0 && label.All(char.IsAsciiDigit) ? label.PadLeft(NumericLabelWidth, '0') : label));
    }
}
