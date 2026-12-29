using AdMng.Core.Pki.Repair;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Repair;

/// <summary>
/// A principal a permission repair can take rights from, with its check box (docs/dev/p3-pki-remediation.md 3.4): its name,
/// class and enabled accounts. A broad principal starts checked, any other does not. Directory data in memory only (rule 1);
/// <see cref="ToString"/> carries none of it.
/// </summary>
public sealed partial class PkiRepairTrusteeViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly PkiRepairTrustee _trustee;
    private readonly Action? _changed;

    internal PkiRepairTrusteeViewModel(ILocalizer localizer, PkiRepairTrustee trustee, Action changed)
    {
        _localizer = localizer;
        _trustee = trustee;
        IsSelected = trustee.IsPreselected;
        _changed = changed;
    }

    public string Sid => _trustee.Sid;

    /// <summary>The name, a well-known principal's localized name, else the SID.</summary>
    public string Name => PkiRepairText.PrincipalName(_localizer, _trustee.Sid, _trustee.Name);

    public string ClassText => _localizer[PkiTextKeys.ClassKey(_trustee.Class)];

    /// <summary>"kont: 14", or that the number is not known.</summary>
    public string AccountsText => _trustee.AccountCount >= 0
        ? _localizer.Format(L.PkiSecurity.AccountCount, PkiDisplay.Count(_localizer, _trustee.AccountCount))
        : _localizer[L.PkiSecurity.AccountCountUnknown];

    /// <summary>"Domain Users · Szeroka grupa · kont: 8" (the text of the check box).</summary>
    public string Text => _localizer.Format(L.PkiSecurity.PrincipalLine, Name, ClassText, AccountsText);

    /// <summary>The repair takes the rights from this principal.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>The texts in the new language.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(ClassText));
        OnPropertyChanged(nameof(AccountsText));
        OnPropertyChanged(nameof(Text));
    }

    partial void OnIsSelectedChanged(bool value) => _changed?.Invoke();

    /// <summary>The class and whether it is checked (never the name or SID).</summary>
    public override string ToString() => $"{nameof(PkiRepairTrusteeViewModel)}({_trustee.Class}, {IsSelected})";
}
