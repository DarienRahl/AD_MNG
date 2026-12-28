using AdMng.Core.Batch.Renaming;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// One value of the surname change window: what the account has, what is proposed or typed, and whether it is written. It
/// holds directory values, so <see cref="ToString"/> names the field and flags only.
/// </summary>
/// <remarks>
/// A typed value is kept when the proposals are renewed; an emptied one follows them again at the next renewal. The box of a
/// value that would not change anything is off and cannot be checked; of the others it starts on, except for
/// <c>sAMAccountName</c>, which is written only when the operator asks.
/// </remarks>
public sealed partial class NameFieldViewModel : ObservableObject
{
    private readonly Action _changed;
    private bool? _choice;
    private bool _proposing;
    private string _value = string.Empty;

    internal NameFieldViewModel(NameChangeField field, Action changed)
    {
        Field = field;
        _changed = changed;
    }

    public NameChangeField Field { get; }

    /// <summary>The localized name of the value (the attribute's display name).</summary>
    [ObservableProperty]
    public partial string Label { get; internal set; } = string.Empty;

    /// <summary>The account's value; empty without one.</summary>
    [ObservableProperty]
    public partial string Current { get; private set; } = string.Empty;

    /// <summary>The new value: the proposal, or what the operator typed.</summary>
    public string Value
    {
        get => _value;
        set
        {
            var text = value ?? string.Empty;
            if (!SetProperty(ref _value, text))
            {
                return;
            }

            if (!_proposing)
            {
                IsTyped = text.Trim().Length > 0;
            }

            OnPropertyChanged(nameof(CanApply));
            OnPropertyChanged(nameof(IsApplied));
            if (!_proposing)
            {
                _changed();
            }
        }
    }

    /// <summary>The operator typed the value; it is not overwritten when the proposals are renewed.</summary>
    [ObservableProperty]
    public partial bool IsTyped { get; private set; }

    /// <summary>Where the proposal came from.</summary>
    [ObservableProperty]
    public partial NameChangeOrigin Origin { get; private set; } = NameChangeOrigin.None;

    /// <summary>The value differs from the account's and is not empty, so it can be written.</summary>
    public bool CanApply => Value.Trim() is { Length: > 0 } trimmed && !string.Equals(trimmed, Current, StringComparison.Ordinal);

    /// <summary>The value is written by the next plan.</summary>
    public bool IsApplied
    {
        get => CanApply && (_choice ?? Field != NameChangeField.SamAccountName);
        set
        {
            if (!CanApply || IsApplied == value)
            {
                return;
            }

            _choice = value;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>What to know about the value, or null.</summary>
    [ObservableProperty]
    public partial string? Note { get; internal set; }

    /// <summary>The value to write; null leaves the account's.</summary>
    internal string? Chosen => IsApplied ? Value.Trim() : null;

    /// <summary>Takes the account's value and the proposal of <paramref name="proposal"/>; a typed value stays.</summary>
    internal void Propose(NameChangeValue proposal)
    {
        _proposing = true;
        try
        {
            Current = proposal.Current ?? string.Empty;
            Origin = proposal.Origin;
            if (!IsTyped)
            {
                Value = proposal.Proposed ?? string.Empty;
            }
        }
        finally
        {
            _proposing = false;
        }

        OnPropertyChanged(nameof(CanApply));
        OnPropertyChanged(nameof(IsApplied));
    }

    /// <summary>The field and flags; no value.</summary>
    public override string ToString() => $"Name field {Field} ({Origin}, typed={IsTyped}, applied={IsApplied})";
}
