using AdMng.Core.PasteList;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.PasteList;

/// <summary>One object of the basket window. Holds values, so <see cref="ToString"/> names the kind only.</summary>
public sealed class BasketRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;

    internal BasketRowViewModel(BasketItem item, ILocalizer localizer)
    {
        Item = item;
        _localizer = localizer;
    }

    public BasketItem Item { get; }

    /// <summary>The picture of the object (the lock state is not read, and a group counts as a security group).</summary>
    public ObjectIcon Icon => ObjectIcons.For(Item.Kind, Item.IsDisabled, locked: false);

    public string Name => Item.Name;

    public string TypeText => _localizer.ObjectKindName(Item.Kind);

    public string LogonName => Item.LogonName ?? string.Empty;

    public string Upn => Item.Upn ?? string.Empty;

    public string Mail => Item.Mail ?? string.Empty;

    public string Department => Item.Department ?? string.Empty;

    public string EmployeeId => Item.EmployeeId ?? string.Empty;

    public bool IsDisabled => Item.IsDisabled;

    public string DistinguishedName => Item.DistinguishedName;

    /// <summary>Where the object lies (the canonical path of its container).</summary>
    public string Location => PasteListText.Location(Item.DistinguishedName);

    internal void RefreshTexts() => OnPropertyChanged(nameof(TypeText));

    public override string ToString() => $"BasketRow({Item.Kind})";
}
