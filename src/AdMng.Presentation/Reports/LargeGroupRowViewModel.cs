using AdMng.Core.Reports;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Reports;

/// <summary>One group of the <em>large groups</em> report. It holds directory values: <see cref="ToString"/> counts only.</summary>
public sealed class LargeGroupRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    public LargeGroupRowViewModel(GroupSize size, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(size);
        ArgumentNullException.ThrowIfNull(localizer);
        Size = size;
        _localizer = localizer;
    }

    /// <summary>The group as read.</summary>
    public GroupSize Size { get; }

    public string DistinguishedName => Size.DistinguishedName;

    public string Name => Size.Name;

    public string LogonName => Size.SamAccountName ?? string.Empty;

    /// <summary>The canonical path of the group.</summary>
    public string Path => AddressResolver.ToDisplayPath(Size.DistinguishedName);

    /// <summary>"Security Group - Global", as ADUC says it.</summary>
    public string TypeText => _localizer.GroupTypeName(Size.GroupType);

    public bool IsSecurity => Size.IsSecurity;

    /// <summary>Direct members: <see cref="MemberValues"/> and <see cref="PrimaryMembers"/>.</summary>
    public int Total => Size.Total;

    public int MemberValues => Size.MemberValues;

    public int PrimaryMembers => Size.PrimaryMembers;

    /// <summary>The members through nesting; null until they were counted.</summary>
    public NestedMemberCounts? Nested { get; private set; }

    public bool HasNested => Nested is not null;

    public override string ToString() => $"LargeGroupRow({Total} members)";

    internal void SetNested(NestedMemberCounts counts)
    {
        Nested = counts;
        OnPropertyChanged(nameof(Nested));
        OnPropertyChanged(nameof(HasNested));
    }

    /// <summary>The language changed.</summary>
    internal void RefreshTexts() => OnPropertyChanged(nameof(TypeText));
}
