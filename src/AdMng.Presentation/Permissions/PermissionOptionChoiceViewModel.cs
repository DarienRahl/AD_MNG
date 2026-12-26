using AdMng.Core.Security;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Permissions;

/// <summary>
/// One option in <see cref="PermissionOptionsViewModel"/>: how many of the objects have it on, off, in part, not at all,
/// and what Apply does to it. It holds numbers and localized words only, no directory values.
/// </summary>
public sealed partial class PermissionOptionChoiceViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly Dictionary<PermissionOptionState, int> _states = [];
    private readonly Dictionary<PermissionOptionReason, int> _reasons = [];

    internal PermissionOptionChoiceViewModel(ILocalizer localizer, PermissionOption option)
    {
        _localizer = localizer;
        Option = option;
        Choices = CreateChoices();
    }

    public PermissionOption Option { get; }

    /// <summary>"Protect object from accidental deletion".</summary>
    public string Name => PermissionText.Option(_localizer, Option);

    /// <summary>Leave unchanged, turn on, turn off.</summary>
    public IReadOnlyList<Option<PermissionChoice>> Choices { get; private set; }

    /// <summary>What Apply does (two-way).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedChoice))]
    public partial PermissionChoice Choice { get; set; }

    /// <summary>
    /// <see cref="Choice"/> as an entry of <see cref="Choices"/> (two-way, for a drop-down list). A list that is replaced
    /// (the language changed) selects nothing for a moment: null is ignored, the choice stays.
    /// </summary>
    public Option<PermissionChoice>? SelectedChoice
    {
        get => Choices.FirstOrDefault(c => c.Value == Choice);
        set
        {
            if (value is not null)
            {
                Choice = value.Value;
            }
        }
    }

    /// <summary>False when no object of the selection can take the option (the choice is then "Leave unchanged").</summary>
    [ObservableProperty]
    public partial bool CanChoose { get; private set; } = true;

    public int OnCount => Count(PermissionOptionState.On);

    public int OffCount => Count(PermissionOptionState.Off);

    public int PartialCount => Count(PermissionOptionState.Partial);

    public int NotApplicableCount => Count(PermissionOptionState.NotApplicable);

    public int UnreadableCount => Count(PermissionOptionState.Unreadable);

    /// <summary>"On: 3 · Off: 5 · Not applicable: 2" (states without objects are left out; empty before the read).</summary>
    public string CountsText => string.Join(" · ", Enum.GetValues<PermissionOptionState>()
        .Where(s => Count(s) > 0)
        .OrderBy(s => s == PermissionOptionState.On ? 0 : s == PermissionOptionState.Off ? 1 : 2)
        .Select(s => _localizer.Format(L.PermissionOptions.Count, PermissionText.State(_localizer, s), Count(s))));

    /// <summary>Why objects are partly set, unreadable or not applicable, one reason with its number per line; or null.</summary>
    public string? ReasonsText => _reasons.Count == 0 ? null : string.Join(Environment.NewLine, _reasons
        .OrderBy(r => r.Key)
        .Select(r => _localizer.Format(L.PermissionOptions.ReasonCount, PermissionText.Reason(_localizer, r.Key), r.Value)));

    /// <summary>The number of objects in <paramref name="state"/> among those read.</summary>
    public int Count(PermissionOptionState state) => _states.GetValueOrDefault(state);

    internal void Add(PermissionOptionValue value)
    {
        _states[value.State] = Count(value.State) + 1;
        if (value.Reason != PermissionOptionReason.None)
        {
            _reasons[value.Reason] = _reasons.GetValueOrDefault(value.Reason) + 1;
        }
    }

    internal void Reset()
    {
        _states.Clear();
        _reasons.Clear();
        CanChoose = true;
        Refresh();
    }

    /// <summary>After the read: an option that no object can take cannot be chosen.</summary>
    internal void Complete(bool allRead)
    {
        CanChoose = !allRead || _states.Keys.Any(s => s != PermissionOptionState.NotApplicable);
        if (!CanChoose)
        {
            Choice = PermissionChoice.Leave;
        }
    }

    /// <summary>The counts changed.</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(OnCount));
        OnPropertyChanged(nameof(OffCount));
        OnPropertyChanged(nameof(PartialCount));
        OnPropertyChanged(nameof(NotApplicableCount));
        OnPropertyChanged(nameof(UnreadableCount));
        OnPropertyChanged(nameof(CountsText));
        OnPropertyChanged(nameof(ReasonsText));
    }

    /// <summary>The language changed.</summary>
    internal void Relocalize()
    {
        Choices = CreateChoices();
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Choices));
        OnPropertyChanged(nameof(SelectedChoice));
        Refresh();
    }

    private IReadOnlyList<Option<PermissionChoice>> CreateChoices() =>
        [.. Enum.GetValues<PermissionChoice>().Select(c => new Option<PermissionChoice>(c, PermissionText.Choice(_localizer, c)))];
}
