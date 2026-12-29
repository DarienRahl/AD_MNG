using AdMng.Core.Batch;
using AdMng.Core.Batch.UpnSuffixes;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Wizards;

/// <summary>A suffix to choose and the number of accounts of the list that have it.</summary>
/// <param name="Suffix">The suffix; empty for "any suffix" of the filter.</param>
/// <param name="Accounts">The accounts with it.</param>
/// <param name="Label">The text of the combo box.</param>
public sealed record UpnSuffixChoice(string Suffix, int Accounts, string Label)
{
    public override string ToString() => $"UPN suffix choice ({Accounts} accounts)";
}

/// <summary>
/// One account of the UPN suffix change: the current logon name, the new one and what the change does with it. It holds
/// directory values, so <see cref="ToString"/> names the state and flags only; it lives only as long as the window.
/// </summary>
public sealed partial class UpnAccountRow : ObservableObject
{
    private readonly Action<UpnAccountRow> _includedChanged;
    private UpnSuffixChange? _change;
    private bool? _choice;

    internal UpnAccountRow(UpnAccount account, ILocalizer localizer, Action<UpnAccountRow> includedChanged)
    {
        Account = account;
        _includedChanged = includedChanged;
        Path = Core.Ldap.DistinguishedName.TryParse(account.DistinguishedName, out var dn) && dn.Parent is { } parent
            ? AddressResolver.ToDisplayPath(parent.ToString())
            : string.Empty;
        RefreshTexts(localizer);
    }

    /// <summary>The account as read.</summary>
    internal UpnAccount Account { get; }

    public string DistinguishedName => Account.DistinguishedName;

    public string Name => Account.Name;

    public string? DisplayName => Account.DisplayName;

    public string? SamAccountName => Account.SamAccountName;

    /// <summary>The current logon name; empty without one.</summary>
    public string CurrentUpn => Account.UserPrincipalName ?? string.Empty;

    /// <summary>The container ("contoso.test/Firma/IT").</summary>
    public string Path { get; }

    public bool IsDisabled => Account.IsDisabled;

    /// <summary>What the change does; null until a new suffix is chosen.</summary>
    public UpnAccountState? State => _change?.State;

    /// <summary>The logon name after the change; empty when nothing is changed.</summary>
    [ObservableProperty]
    public partial string NewUpn { get; private set; } = string.Empty;

    /// <summary>The state in words; empty until a new suffix is chosen.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    /// <summary>What to know about the account (disabled, smart card, service principal names), or null.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    /// <summary>The account can be changed: it has a box.</summary>
    public bool CanInclude => _change?.CanChange == true;

    /// <summary>The next plan takes the account.</summary>
    public bool IsIncluded
    {
        get => CanInclude && (_choice ?? _change!.SelectedByDefault);
        set
        {
            if (!CanInclude || IsIncluded == value)
            {
                return;
            }

            _choice = value;
            OnPropertyChanged();
            _includedChanged(this);
        }
    }

    /// <summary>
    /// What the change does with the account now (null: no suffix chosen). A box the operator set stays while the state
    /// stays.
    /// </summary>
    internal void SetChange(UpnSuffixChange? change, ILocalizer localizer)
    {
        if (change?.State != _change?.State)
        {
            _choice = null;
        }

        _change = change;
        NewUpn = change?.NewUpn ?? string.Empty;
        RefreshTexts(localizer);
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(CanInclude));
        OnPropertyChanged(nameof(IsIncluded));
    }

    internal void RefreshTexts(ILocalizer localizer)
    {
        StateText = State is { } state ? localizer[L.Wizards.UpnStateKey(state)] : string.Empty;
        var notes = new List<string>(3);
        if (IsDisabled)
        {
            notes.Add(localizer[L.Wizards.UpnDisabled]);
        }

        if (Account.RequiresSmartCard)
        {
            notes.Add(localizer[DisplayNames.IssueKey(WizardIssueCodes.UpnSmartCard)]);
        }

        if (Account.HasServicePrincipalName)
        {
            notes.Add(localizer[DisplayNames.IssueKey(WizardIssueCodes.UpnServicePrincipalNames)]);
        }

        Note = notes.Count == 0 ? null : string.Join(" ", notes);
    }

    /// <summary>The state and flags; no name, DN or logon name.</summary>
    public override string ToString() => $"UPN account row (state={State}, included={IsIncluded}, disabled={IsDisabled})";
}
