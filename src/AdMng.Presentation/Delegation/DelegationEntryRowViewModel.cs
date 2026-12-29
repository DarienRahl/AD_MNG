using System.Globalization;
using AdMng.Core.Delegation;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Schema;
using AdMng.Core.SecurityView;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.SecurityView;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Delegation;

/// <summary>
/// One row of the delegation review: an entry of the DACL of an object, or its owner (docs/dev/p6-delegation.md 4.3 and 7).
/// The principal's name arrives with the batches of the review. It holds directory values: memory only, and
/// <see cref="ToString"/> shows none.
/// </summary>
public sealed partial class DelegationEntryRowViewModel : ObservableObject
{
    private readonly AclObjectTypes _types;
    private readonly ISchemaCatalog _schema;
    private readonly Action _selectionChanged;
    private PrincipalNames _names = new() { Names = new Dictionary<string, ResolvedPrincipal>() };
    private Rdn[]? _treeKey;

    internal DelegationEntryRowViewModel(
        DelegationEntry entry, AclObjectTypes types, ISchemaCatalog schema, ILocalizer localizer, Action selectionChanged)
    {
        Entry = entry;
        _types = types;
        _schema = schema;
        _selectionChanged = selectionChanged;
        ObjectPath = AddressResolver.ToDisplayPath(entry.ObjectDn);
        Icon = ObjectIcons.For(entry.ObjectKind, disabled: false, locked: false);
        RefreshTexts(localizer);
    }

    /// <summary>The entry as read.</summary>
    internal DelegationEntry Entry { get; }

    /// <summary>The DN from the root down, for the order of the tree.</summary>
    internal IReadOnlyList<Rdn> TreeKey => _treeKey ??= DistinguishedName.TryParse(Entry.ObjectDn, out var dn)
        ? [.. dn.Rdns.Reverse()]
        : [new Rdn("CN", Entry.ObjectDn)];

    public string ObjectDn => Entry.ObjectDn;

    public string ObjectName => Entry.ObjectName;

    /// <summary>The canonical path ("contoso.test/Firma").</summary>
    public string ObjectPath { get; }

    public ObjectKind ObjectKind => Entry.ObjectKind;

    public ObjectIcon Icon { get; }

    [ObservableProperty]
    public partial string ObjectKindText { get; private set; } = string.Empty;

    /// <summary>The trustee's SID.</summary>
    public string Sid => Entry.TrusteeSid;

    /// <summary>The trustee's name, the SID until it is known.</summary>
    [ObservableProperty]
    public partial string Principal { get; private set; } = string.Empty;

    /// <summary>The name of the trustee's object (a person's full name); empty while unknown or without one.</summary>
    [ObservableProperty]
    public partial string PrincipalName { get; private set; } = string.Empty;

    /// <summary>The trustee's name of its object, SID and DN, one per line (the tool tip of the principal).</summary>
    [ObservableProperty]
    public partial string PrincipalDetails { get; private set; } = string.Empty;

    /// <summary>"Allow", "Deny" (with "(conditional)") or "Owner".</summary>
    [ObservableProperty]
    public partial string AccessText { get; private set; } = string.Empty;

    public bool IsDeny => Entry.Qualifier == Core.Security.AceQualifier.Deny;

    public bool IsOwner => Entry.IsOwner;

    /// <summary>The rights in words.</summary>
    [ObservableProperty]
    public partial string Rights { get; private set; } = string.Empty;

    /// <summary>The access mask as stored (<c>0x000F01FF</c>); empty for the owner.</summary>
    public string MaskText => Entry.Ace is { } ace ? "0x" + ace.Mask.ToString("X8", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>The object type GUID, or empty.</summary>
    public string ObjectTypeText => Entry.Ace?.ObjectType?.ToString("D") ?? string.Empty;

    /// <summary>What the entry applies to.</summary>
    [ObservableProperty]
    public partial string AppliesTo { get; private set; } = string.Empty;

    /// <summary>"Delegation", "Schema default" and so on.</summary>
    [ObservableProperty]
    public partial string ClassText { get; private set; } = string.Empty;

    public DelegationEntryClass Class => Entry.Class;

    /// <summary>The object an inherited entry comes from, "source not determined", or empty for an explicit entry.</summary>
    [ObservableProperty]
    public partial string InheritedFrom { get; private set; } = string.Empty;

    /// <summary>The object is Tier 0.</summary>
    public bool IsTier0 => Entry.IsTier0;

    /// <summary>"Tier 0", or empty.</summary>
    [ObservableProperty]
    public partial string Tier0Text { get; private set; } = string.Empty;

    /// <summary>The managed settings of the entry, or that Windows setup or another product may have set it; else empty.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <summary>The planner can remove the entry: the check box of the row.</summary>
    public bool CanSelect => Entry.Removable;

    /// <summary>Why it cannot be removed, or empty.</summary>
    [ObservableProperty]
    public partial string BlockedReason { get; private set; } = string.Empty;

    /// <summary>Chosen for removal (only a removable row can be chosen).</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>The whole row in one sentence, for a screen reader.</summary>
    [ObservableProperty]
    public partial string AccessibleName { get; private set; } = string.Empty;

    /// <summary>The trustee's name arrived (or did not): <paramref name="names"/> holds what is known.</summary>
    internal void ShowNames(ILocalizer localizer, PrincipalNames names)
    {
        _names = names;
        Principal = SecurityViewText.Principal(localizer, Sid, names);
        var found = names.Names.GetValueOrDefault(Sid);
        PrincipalName = found?.Name ?? string.Empty;
        PrincipalDetails = string.Join(Environment.NewLine, new[] { found?.Name, Sid, found?.DistinguishedName }.OfType<string>());
        Describe();
    }

    internal void RefreshTexts(ILocalizer localizer)
    {
        ObjectKindText = localizer.ObjectKindName(ObjectKind);
        if (Entry.Ace is { } ace)
        {
            var permission = new PermissionEntry { Position = 0, Ace = ace, Scope = Entry.Scope };
            AccessText = SecurityViewText.Access(localizer, permission);
            Rights = SecurityViewText.Rights(localizer, permission, _types, _schema);
        }
        else
        {
            AccessText = localizer[L.Delegation.AccessOwner];
            Rights = localizer[L.Delegation.RightsOwner];
        }

        AppliesTo = SecurityViewText.AppliesTo(localizer, Entry.Scope, _types);
        ClassText = DelegationText.Class(localizer, Entry.Class);
        InheritedFrom = Entry.Class == DelegationEntryClass.InheritedFromAbove
            ? Entry.Source?.Name ?? localizer[L.SecurityView.SourceUnknown]
            : string.Empty;
        Tier0Text = IsTier0 ? localizer[L.Delegation.Tier0] : string.Empty;
        var notes = Entry.Settings.Select(s => SecurityViewText.Setting(localizer, s)).ToList();
        if (Entry.Class == DelegationEntryClass.Delegation && !Entry.IsDomainTrustee)
        {
            notes.Add(localizer[L.Delegation.NotDomainTrustee]);
        }

        Note = string.Join(", ", notes);
        BlockedReason = DelegationText.Blocked(localizer, Entry);
        ShowNames(localizer, _names);
    }

    private void Describe() => AccessibleName = string.Join(
        ", ",
        new[] { ObjectName, Principal, AccessText, Rights, AppliesTo, ClassText, InheritedFrom, Tier0Text, Note }
            .Where(p => !string.IsNullOrEmpty(p)));

    partial void OnIsSelectedChanged(bool value)
    {
        if (value && !CanSelect)
        {
            IsSelected = false;
            return;
        }

        _selectionChanged();
    }

    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(DelegationEntryRowViewModel);
}
