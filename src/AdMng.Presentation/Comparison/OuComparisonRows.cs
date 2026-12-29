using AdMng.Core.Comparison;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Comparison;

/// <summary>One attribute of the checklist of the comparison of two OUs.</summary>
public sealed partial class OuAttributeChoiceViewModel : ObservableObject
{
    internal OuAttributeChoiceViewModel(string name, string displayName, bool isChecked)
    {
        Name = name;
        DisplayName = displayName;
        IsChecked = isChecked;
    }

    /// <summary>Raised when the operator checks or clears the attribute.</summary>
    public event EventHandler? Changed;

    /// <summary>The LDAP name (also the tool tip).</summary>
    public string Name { get; }

    /// <summary>The localized display name.</summary>
    public string DisplayName { get; }

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    public override string ToString() => $"OuAttributeChoice({Name}, {IsChecked})";

    partial void OnIsCheckedChanged(bool value) => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>A group of the checklist ("Memberships") with its attributes.</summary>
public sealed record OuAttributeGroupViewModel(OuComparisonAttributeGroup Group, string Header, IReadOnlyList<OuAttributeChoiceViewModel> Items)
{
    /// <summary>The group only.</summary>
    public override string ToString() => $"OuAttributeGroup({Group})";
}

/// <summary>One row of the comparison of two OUs: an object of one side, or a matched pair.</summary>
public sealed class OuComparisonRowViewModel
{
    internal OuComparisonRowViewModel(OuComparisonRow row, ILocalizer localizer, ISchemaCatalog schema)
    {
        Row = row;
        StateText = localizer[row.State switch
        {
            OuComparisonState.OnlyA => L.Comparison.StateOnlyA,
            OuComparisonState.OnlyB => L.Comparison.StateOnlyB,
            OuComparisonState.Different => L.Comparison.StateDifferent,
            _ => L.Comparison.StateSame,
        }];
        Glyph = row.State switch
        {
            OuComparisonState.OnlyA => "◀",
            OuComparisonState.OnlyB => "▶",
            OuComparisonState.Different => "≠",
            _ => string.Empty,
        };
        TypeText = localizer.ObjectKindName(row.Kind);
        PathA = row.DistinguishedNameA is { } a ? ComparisonText.ParentPath(a) : string.Empty;
        PathB = row.DistinguishedNameB is { } b ? ComparisonText.ParentPath(b) : string.Empty;
        DifferencesText = string.Join(", ", row.Differences.Select(d => localizer.AttributeName(d.Name, schema)));
    }

    /// <summary>The row as read.</summary>
    public OuComparisonRow Row { get; }

    public OuComparisonState State => Row.State;

    public string StateText { get; }

    /// <summary>"≠", "◀", "▶" or empty: a state is never shown by colour alone.</summary>
    public string Glyph { get; }

    public ObjectKind Kind => Row.Kind;

    /// <summary>"User", "Group", …</summary>
    public string TypeText { get; }

    /// <summary>The name of the object (RDN value).</summary>
    public string Name => Row.Name;

    /// <summary>The sub-OUs below the base ("Waw/IT"), empty directly in it.</summary>
    public string SubPath => Row.SubPath;

    /// <summary>The container of side A's object ("contoso.test/Firma/IT"), empty without one.</summary>
    public string PathA { get; }

    public string PathB { get; }

    /// <summary>The names of the attributes that differ, comma separated.</summary>
    public string DifferencesText { get; }

    public bool IsDifference => State != OuComparisonState.Same;

    /// <summary>Both sides have the object and it can be compared as two objects (not an OU).</summary>
    public bool CanOpenPair => Row.DistinguishedNameA is not null && Row.DistinguishedNameB is not null && ObjectMatcher.CanCompare(Row.Kind);

    /// <summary>The state and kind only (never a name or a DN).</summary>
    public override string ToString() => $"OuComparisonRow({State}, {Kind})";
}
