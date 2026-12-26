using AdMng.Core.Batch;
using AdMng.Presentation.BatchEditing;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One person of the step <i>Podgląd</i> (docs/dev/p-certificate-services.md 3.3): the plan rows and findings, the include box,
/// the tick that accepts a folder without proof of its owner and the tick that revokes the previous certificate as <i>zastąpiony</i>.
/// Changing one of the ticks plans the run again.
/// </summary>
public sealed partial class IssuePlanPersonViewModel : ObservableObject
{
    private readonly Action<IssuePlanPersonViewModel, bool>? _ownerChanged;
    private readonly Action<IssuePlanPersonViewModel, bool>? _revokeChanged;
    private readonly Action? _includeChanged;

    internal IssuePlanPersonViewModel(
        PreviewObjectViewModel preview,
        string issueText,
        RowSeverity severity,
        bool needsOwnerConfirmation,
        bool ownerConfirmed,
        bool canRevokePrevious,
        bool revokePrevious,
        Action<IssuePlanPersonViewModel, bool>? ownerChanged,
        Action<IssuePlanPersonViewModel, bool>? revokeChanged,
        Action? includeChanged)
    {
        Preview = preview;
        IssueText = issueText;
        Severity = severity;
        NeedsOwnerConfirmation = needsOwnerConfirmation;
        CanRevokePrevious = canRevokePrevious;
        IsOwnerConfirmed = ownerConfirmed;
        RevokePrevious = revokePrevious;
        _ownerChanged = ownerChanged;
        _revokeChanged = revokeChanged;
        _includeChanged = includeChanged;
        preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PreviewObjectViewModel.IsIncluded))
            {
                OnPropertyChanged(nameof(IsIncluded));
                _includeChanged?.Invoke();
            }
        };
    }

    internal PreviewObjectViewModel Preview { get; }

    internal ObjectPlan Plan => Preview.Plan;

    public string Name => Preview.Name;

    public string DistinguishedName => Preview.Dn;

    /// <summary>The plan's rows of this person (action, attribute, before, after, findings).</summary>
    public IReadOnlyList<PreviewRowViewModel> Rows => Preview.Rows;

    /// <summary>Every finding of the person, one sentence each.</summary>
    public string IssueText { get; }

    public RowSeverity Severity { get; }

    public bool HasErrors => Preview.HasErrors;

    public bool HasWarnings => Preview.HasWarnings;

    /// <summary>The person can be excluded (a person with errors is skipped anyway).</summary>
    public bool CanToggle => Preview.CanToggle;

    /// <summary>Issue for this person.</summary>
    public bool IsIncluded
    {
        get => Preview.IsIncluded;
        set => Preview.IsIncluded = value;
    }

    /// <summary>The person's folder has files but no proof of its owner.</summary>
    public bool NeedsOwnerConfirmation { get; }

    /// <summary>"Potwierdzam, że folder należy do tej osoby".</summary>
    [ObservableProperty]
    public partial bool IsOwnerConfirmed { get; set; }

    /// <summary>The folder has a previous valid certificate that can be revoked as <i>zastąpiony</i>.</summary>
    public bool CanRevokePrevious { get; }

    /// <summary>"Odwołaj poprzedni certyfikat (zastąpiony)".</summary>
    [ObservableProperty]
    public partial bool RevokePrevious { get; set; }

    partial void OnIsOwnerConfirmedChanged(bool value) => _ownerChanged?.Invoke(this, value);

    partial void OnRevokePreviousChanged(bool value) => _revokeChanged?.Invoke(this, value);

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(IssuePlanPersonViewModel);
}
