using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Sheets;

/// <summary>One attribute column of the sheet.</summary>
public sealed partial class SheetColumnViewModel : ObservableObject
{
    internal SheetColumnViewModel(int index, string attribute, string header)
    {
        Index = index;
        Attribute = attribute;
        Header = header;
    }

    /// <summary>The column in the sheet, 0-based (the index of <see cref="SheetRowViewModel.Cells"/>).</summary>
    public int Index { get; }

    /// <summary>The LDAP name of the attribute.</summary>
    public string Attribute { get; }

    /// <summary>The friendly name of the attribute in the UI language.</summary>
    [ObservableProperty]
    public partial string Header { get; internal set; }

    public override string ToString() => $"SheetColumn({Index}, {Attribute})";
}
