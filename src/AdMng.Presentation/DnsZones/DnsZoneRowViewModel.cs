using AdMng.Core.DnsZones;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// One zone of the zone list. The texts are built when asked, so a language switch only has to say that they changed. It
/// holds directory data; <see cref="ToString"/> shows the kind only.
/// </summary>
public sealed class DnsZoneRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private IReadOnlyDictionary<string, string> _owners;

    internal DnsZoneRowViewModel(DnsZone zone, ILocalizer localizer, IReadOnlyDictionary<string, string> owners)
    {
        Zone = zone;
        _localizer = localizer;
        _owners = owners;
    }

    /// <summary>The zone as read.</summary>
    public DnsZone Zone { get; }

    public string Name => Zone.Name;

    public string Dn => Zone.Dn;

    public DnsZoneKind Kind => Zone.Kind;

    /// <summary>A conditional forwarder has no records to open.</summary>
    public bool CanOpen => Zone.Kind != DnsZoneKind.ConditionalForwarder;

    public string KindText => _localizer[L.DnsZones.ZoneKindKey(Zone.Kind)];

    public string PartitionText => DnsDisplay.Partition(_localizer, Zone.Partition);

    /// <summary>The dynamic update setting; "–" when the zone has none.</summary>
    public string UpdatesText => Zone.Properties.DynamicUpdate is { } update
        ? _localizer.Format(L.DnsZones.UpdateKey(update), (uint)update)
        : _localizer[L.DnsZones.NoValue];

    public bool IsAgingEnabled => Zone.Properties.AgingEnabled;

    /// <summary>"Off", or "On (no-refresh 7 d, refresh 7 d)".</summary>
    public string AgingText => Zone.Properties.AgingEnabled
        ? _localizer.Format(
            L.DnsZones.AgingOn,
            DnsDisplay.Interval(_localizer, Zone.Properties.NoRefreshInterval ?? DnsAging.DefaultInterval),
            DnsDisplay.Interval(_localizer, Zone.Properties.RefreshInterval ?? DnsAging.DefaultInterval))
        : _localizer[L.DnsZones.AgingOff];

    /// <summary>"Can be scavenged after …" of the zone, or "–".</summary>
    public string ScavengeableAfterText => Zone.Properties.AgingEnabled
        ? DnsDisplay.Date(_localizer, Zone.Properties.ScavengeableAfter)
        : _localizer[L.DnsZones.NoValue];

    public string ScavengingServersText => DnsDisplay.Addresses(Zone.Properties.ScavengingServers);

    /// <summary>Where queries go: a conditional forwarder or stub zone's master servers.</summary>
    public string ForwardersText => Zone.Kind is DnsZoneKind.ConditionalForwarder or DnsZoneKind.Stub
        ? DnsDisplay.Addresses(Zone.Properties.MasterServers)
        : string.Empty;

    /// <summary>The owner of the zone object: its name, its SID when unresolved, "–" when not read.</summary>
    public string OwnerText => DnsDisplay.Owner(_localizer, _owners, Zone.OwnerSid);

    /// <summary>The owner names were resolved.</summary>
    internal void SetOwners(IReadOnlyDictionary<string, string> owners)
    {
        _owners = owners;
        OnPropertyChanged(nameof(OwnerText));
    }

    /// <summary>Every text changed (the language).</summary>
    internal void RefreshTexts() => OnPropertyChanged(string.Empty);

    /// <summary>The kind only (no directory data).</summary>
    public override string ToString() => $"DnsZoneRow({Zone.Kind})";
}
