using System.Globalization;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.SecurityView;

/// <summary>
/// The localized texts of one entry of the DACL (docs/dev/p5-security-view.md). The principal's name and the source of an
/// inherited entry arrive after the list is shown. It holds directory values: memory only, and <see cref="ToString"/> shows
/// the position only.
/// </summary>
public sealed partial class PermissionEntryRowViewModel : ObservableObject
{
    internal PermissionEntryRowViewModel(PermissionEntry entry, ILocalizer localizer, AclObjectTypes types, ISchemaCatalog schema)
    {
        Position = entry.Position;
        Sid = entry.Sid;
        Qualifier = entry.Qualifier;
        AccessText = SecurityViewText.Access(localizer, entry);
        Rights = SecurityViewText.Rights(localizer, entry, types, schema);
        MaskText = "0x" + entry.Mask.ToString("X8", CultureInfo.InvariantCulture);
        ObjectTypeText = entry.ObjectType?.ToString("D") ?? string.Empty;
        AppliesTo = SecurityViewText.AppliesTo(localizer, entry.Scope, types);
        IsInherited = entry.IsInherited;
        InheritedText = localizer[entry.IsInherited ? L.Common.Yes : L.Common.No];
        RiskLevel = entry.Risk.Level;
        RiskText = SecurityViewText.Risk(localizer, entry.Risk, schema);
        SettingText = string.Join(", ", entry.Settings.Select(s => SecurityViewText.Setting(localizer, s)));
        Principal = SecurityViewText.Principal(localizer, entry.Sid, names: null);
    }

    /// <summary>The position in the DACL, from 0.</summary>
    public int Position { get; }

    /// <summary>The trustee's SID.</summary>
    public string Sid { get; }

    /// <summary>Allow or deny; null for an entry of another type.</summary>
    public AceQualifier? Qualifier { get; }

    /// <summary>A deny entry.</summary>
    public bool IsDeny => Qualifier == AceQualifier.Deny;

    /// <summary>"Allow", "Deny", with "(conditional)" for an entry with a condition.</summary>
    public string AccessText { get; }

    /// <summary>The trustee's name, the SID until it is known.</summary>
    [ObservableProperty]
    public partial string Principal { get; private set; }

    /// <summary>The name of the trustee's object (a person's full name); null while unknown or without one.</summary>
    [ObservableProperty]
    public partial string? PrincipalName { get; private set; }

    /// <summary>The DN of the trustee's object; null while unknown or without one.</summary>
    [ObservableProperty]
    public partial string? PrincipalDn { get; private set; }

    /// <summary>The kind of the trustee's object (<see cref="ObjectKind.Unknown"/> without one).</summary>
    [ObservableProperty]
    public partial ObjectKind PrincipalKind { get; private set; }

    /// <summary>The rights in words.</summary>
    public string Rights { get; }

    /// <summary>The access mask as stored (<c>0x000F01FF</c>).</summary>
    public string MaskText { get; }

    /// <summary>The object type GUID, or empty.</summary>
    public string ObjectTypeText { get; }

    /// <summary>What the entry applies to.</summary>
    public string AppliesTo { get; }

    public bool IsInherited { get; }

    /// <summary>"Yes" or "No".</summary>
    public string InheritedText { get; }

    /// <summary>
    /// The name of the object an inherited entry comes from, "source not determined" when it cannot be told, empty for an
    /// explicit entry and until it was looked for.
    /// </summary>
    [ObservableProperty]
    public partial string InheritedFrom { get; private set; } = string.Empty;

    /// <summary>The DN of that object, or null.</summary>
    [ObservableProperty]
    public partial string? InheritedFromDn { get; private set; }

    public PermissionRiskLevel RiskLevel { get; }

    public bool IsRisky => RiskLevel != PermissionRiskLevel.None;

    /// <summary>"High: may change permissions", empty when not marked.</summary>
    public string RiskText { get; }

    /// <summary>The managed settings the entry belongs to, or empty.</summary>
    public string SettingText { get; }

    internal void ShowName(ILocalizer localizer, PrincipalNames names)
    {
        Principal = SecurityViewText.Principal(localizer, Sid, names);
        var found = names.Names.GetValueOrDefault(Sid);
        PrincipalName = found?.Name;
        PrincipalDn = found?.DistinguishedName;
        PrincipalKind = found?.Kind ?? ObjectKind.Unknown;
    }

    /// <summary>What the look for the source found (null: it cannot be told).</summary>
    internal void ShowSource(ILocalizer localizer, InheritanceSource? source)
    {
        InheritedFrom = source?.Name ?? localizer[L.SecurityView.SourceUnknown];
        InheritedFromDn = source?.DistinguishedName;
    }

    /// <summary>The position only.</summary>
    public override string ToString() => $"{nameof(PermissionEntryRowViewModel)} ({Position})";
}
