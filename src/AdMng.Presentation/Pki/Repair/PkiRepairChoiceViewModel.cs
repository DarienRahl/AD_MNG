using AdMng.Core.Pki.Repair;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Repair;

/// <summary>
/// One repair of the dialog with its check box (docs/dev/p3-pki-remediation.md 1): what it does, why it is not available
/// (then it cannot be checked), whether it only lowers the finding, and for a permission repair the principals to take the
/// rights from. No repair starts checked.
/// </summary>
public sealed partial class PkiRepairChoiceViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly PkiRepairOffer _offer;
    private readonly Action _changed;

    internal PkiRepairChoiceViewModel(ILocalizer localizer, PkiRepairOffer offer, Action changed)
    {
        _localizer = localizer;
        _offer = offer;
        _changed = changed;
        Trustees = [.. offer.Trustees.Select(t => new PkiRepairTrusteeViewModel(localizer, t, changed))];
    }

    public PkiRepairKind Kind => _offer.Kind;

    public bool IsAvailable => _offer.IsAvailable;

    /// <summary>"Wymagaj akceptacji menedżera certyfikatów".</summary>
    public string Text => _localizer[PkiRepairText.KindKey(Kind)];

    /// <summary>What the repair writes, in words.</summary>
    public string Description => _localizer[PkiRepairText.DescriptionKey(Kind)];

    /// <summary>Why the repair cannot be chosen, null when it can.</summary>
    public string? BlockerText => _offer.IsAvailable ? null : _localizer[PkiRepairText.BlockerKey(_offer.Blocker)];

    public bool HasBlocker => !_offer.IsAvailable;

    /// <summary>For this finding the repair only lowers the severity.</summary>
    public bool LowersOnly => _offer.LowersOnly;

    /// <summary>The sentence of <see cref="LowersOnly"/>, null otherwise.</summary>
    public string? LowersOnlyText => _offer.LowersOnly ? _localizer[L.PkiRepair.LowersOnly] : null;

    /// <summary>The principals of a permission repair that is available (empty for a settings repair).</summary>
    public IReadOnlyList<PkiRepairTrusteeViewModel> Trustees { get; }

    public bool HasTrustees => Trustees.Count > 0;

    /// <summary>The operator chose this repair (only an available one can be).</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>The checked principals (the permission repairs).</summary>
    internal IReadOnlyList<string> SelectedSids() => [.. Trustees.Where(t => t.IsSelected).Select(t => t.Sid)];

    /// <summary>The texts in the new language.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(BlockerText));
        OnPropertyChanged(nameof(LowersOnlyText));
        foreach (var trustee in Trustees)
        {
            trustee.Refresh();
        }
    }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value && !IsAvailable)
        {
            IsSelected = false;
            return;
        }

        _changed();
    }

    /// <summary>The kind, the blocker and the state (never a value).</summary>
    public override string ToString() => $"{nameof(PkiRepairChoiceViewModel)}({Kind}, {_offer.Blocker}, {IsSelected})";
}
