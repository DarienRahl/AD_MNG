using AdMng.Core.Dhcp;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Dhcp;

/// <summary>
/// One IPv4 scope with its address counts and finding. The texts are built when asked, so a language switch only has to say
/// that they changed. Every text is non-null (empty when the server said nothing). <see cref="ToString"/> shows no value.
/// </summary>
public sealed class DhcpScopeRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    internal DhcpScopeRowViewModel(DhcpScope scope, DhcpScopeStatistics? statistics, ILocalizer localizer)
    {
        Scope = scope;
        Statistics = statistics;
        Finding = DhcpFindings.ForScope(scope, statistics);
        _localizer = localizer;
    }

    public DhcpScope Scope { get; }

    public DhcpScopeStatistics? Statistics { get; }

    /// <summary>The finding of the scope (full, nearly full, disabled), or null.</summary>
    public DhcpFinding? Finding { get; }

    public string ScopeId => Scope.ScopeId;

    public string Name => Scope.Name ?? string.Empty;

    public string Description => Scope.Description ?? string.Empty;

    public string SubnetMask => Scope.SubnetMask ?? string.Empty;

    /// <summary>"192.0.2.10 – 192.0.2.199", or empty.</summary>
    public string RangeText => Scope.StartRange is null && Scope.EndRange is null
        ? string.Empty
        : $"{Scope.StartRange} – {Scope.EndRange}";

    public string SuperscopeText => Scope.SuperscopeName ?? string.Empty;

    /// <summary>Active or disabled; a state the program does not know as the server wrote it.</summary>
    public string StateText => Scope.State == DhcpScopeState.Unknown && Scope.StateText is { Length: > 0 } text
        ? text
        : _localizer[L.Dhcp.ScopeStateKey(Scope.State)];

    public bool IsDisabled => Scope.State == DhcpScopeState.Inactive;

    public string LeaseDurationText => DhcpDisplay.Duration(_localizer, Scope.LeaseDuration);

    /// <summary>How full, 0 to 100 (0 when unknown, see <see cref="HasUtilisation"/>).</summary>
    public double UtilisationValue => Math.Clamp(Statistics?.Utilisation ?? 0, 0, 100);

    public bool HasUtilisation => Statistics?.Utilisation is not null;

    public string UtilisationText => DhcpDisplay.Percent(_localizer, Statistics?.Utilisation);

    public string InUseText => DhcpDisplay.Number(_localizer, Statistics?.AddressesInUse);

    public string FreeText => DhcpDisplay.Number(_localizer, Statistics?.AddressesFree);

    public string ReservedText => DhcpDisplay.Number(_localizer, Statistics?.ReservedAddresses);

    public string PendingText => DhcpDisplay.Number(_localizer, Statistics?.PendingOffers);

    public bool HasFinding => Finding is not null;

    /// <summary>"Full", "Nearly full" or "Disabled"; empty without a finding.</summary>
    public string FindingText => Finding is null ? string.Empty : _localizer[L.Dhcp.ShortFindingKey(Finding.Kind)];

    public override string ToString() => $"DhcpScopeRow({Scope.State})";

    /// <summary>The filter of the list: address, name, description and superscope.</summary>
    internal bool Matches(string text) => Has(ScopeId, text) || Has(Name, text) || Has(Description, text) || Has(SuperscopeText, text);

    /// <summary>Every text changed (the language).</summary>
    internal void RefreshTexts() => OnPropertyChanged(string.Empty);

    private static bool Has(string value, string text) => value.Contains(text, StringComparison.OrdinalIgnoreCase);
}
