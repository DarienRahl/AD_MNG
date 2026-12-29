using AdMng.Core.Dhcp;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// One address of a scope: its lease, its reservation or both. The texts are built when asked, so a language switch only has
/// to say that they changed. Every text is non-null. It holds data about people's devices; <see cref="ToString"/> shows no
/// value.
/// </summary>
public sealed class DhcpLeaseRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    internal DhcpLeaseRowViewModel(DhcpClientEntry entry, string? scopeName, ILocalizer localizer)
    {
        Entry = entry;
        ScopeName = scopeName ?? string.Empty;
        _localizer = localizer;
    }

    public DhcpClientEntry Entry { get; }

    public string ScopeId => Entry.ScopeId;

    public string ScopeName { get; }

    /// <summary>"192.0.2.0 (Biuro Kraków)", or the address alone.</summary>
    public string ScopeText => ScopeName.Length > 0 ? _localizer.Format(L.Dhcp.ScopeLabel, ScopeId, ScopeName) : ScopeId;

    public string IPAddress => Entry.IPAddress;

    /// <summary>The MAC address, or another client identifier, as the server writes it.</summary>
    public string ClientId => Entry.ClientId ?? string.Empty;

    /// <summary>The name the client gave itself.</summary>
    public string HostName => Entry.HostName ?? string.Empty;

    public string ReservationName => Entry.ReservationName ?? string.Empty;

    public string Description => Entry.Description ?? string.Empty;

    /// <summary>The state of the lease, or "reservation without a lease".</summary>
    public string StateText => Entry.Lease is null
        ? _localizer[L.Dhcp.LeaseStateNoLease]
        : L.Dhcp.LeaseStateKey(Entry.AddressState) is { } key ? _localizer[key] : Entry.AddressState ?? _localizer[L.Dhcp.NoValue];

    public string ExpiryText => DhcpDisplay.Date(_localizer, Entry.LeaseExpiry);

    public bool IsReserved => Entry.IsReserved;

    /// <summary>"Yes" for a reserved address, else empty.</summary>
    public string ReservedText => Entry.IsReserved ? _localizer[L.Common.Yes] : string.Empty;

    public override string ToString() => nameof(DhcpLeaseRowViewModel);

    /// <summary>Every text changed (the language).</summary>
    internal void RefreshTexts() => OnPropertyChanged(string.Empty);
}
