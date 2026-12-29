using AdMng.Core.Extraction;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Extraction;

/// <summary>One chosen column of the extraction: what it reads, its name and how its values are spread.</summary>
public sealed partial class ExtractionColumnViewModel : ObservableObject
{
    private readonly Action<ExtractionColumnViewModel> _multivalueChanged;

    internal ExtractionColumnViewModel(ExtractionColumn column, string header, bool canBeEachValue, Action<ExtractionColumnViewModel> multivalueChanged)
    {
        _multivalueChanged = multivalueChanged;
        Kind = column.Kind;
        Attribute = column.Attribute;
        Header = header;
        CanBeEachValue = canBeEachValue;
        OneRowPerValue = canBeEachValue && column.Multivalue == MultivalueMode.EachValue;
    }

    public ExtractionColumnKind Kind { get; }

    /// <summary>The attribute, for <see cref="ExtractionColumnKind.Attribute"/>.</summary>
    public string? Attribute { get; }

    /// <summary>The column's name as the window shows it (localized).</summary>
    [ObservableProperty]
    public partial string Header { get; set; }

    /// <summary>The attribute is multi-valued: each value may get a row of its own.</summary>
    public bool CanBeEachValue { get; }

    /// <summary>One row per value; otherwise the values are joined in one cell. At most one column of a list can.</summary>
    [ObservableProperty]
    public partial bool OneRowPerValue { get; set; }

    /// <summary>The column as the request and the table builder take it.</summary>
    public ExtractionColumn ToColumn() => new(Kind, Attribute, OneRowPerValue ? MultivalueMode.EachValue : MultivalueMode.Joined);

    /// <summary>True when both columns read the same thing.</summary>
    internal bool IsSameAs(ExtractionColumn column) =>
        column.Kind == Kind && string.Equals(column.Attribute, Attribute, StringComparison.OrdinalIgnoreCase);

    partial void OnOneRowPerValueChanged(bool value) => _multivalueChanged?.Invoke(this);
}

/// <summary>One saved filter offered as a condition; a selected filter that is gone stays listed as missing.</summary>
public sealed partial class ExtractionSavedFilterViewModel : ObservableObject
{
    internal ExtractionSavedFilterViewModel(string id, string title, bool isMissing, bool isSelected)
    {
        Id = id;
        Title = title;
        IsMissing = isMissing;
        IsSelected = isSelected;
    }

    public string Id { get; }

    public string Title { get; }

    /// <summary>The filter no longer exists: a read is refused while it is selected.</summary>
    public bool IsMissing { get; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}
