using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;

namespace AdMng.Core.SecurityView;

/// <summary>How the read of an object's permissions went (docs/dev/p5-security-view.md section 3).</summary>
public enum SecurityViewStatus
{
    /// <summary>The owner and the DACL came back.</summary>
    Read,

    /// <summary>The object is gone.</summary>
    NotFound,

    /// <summary>No descriptor came back (the account may lack <em>read permissions</em>).</summary>
    NotReadable,

    /// <summary>The descriptor is not one the parser accepts.</summary>
    Malformed,

    /// <summary>
    /// The descriptor has no DACL: none is set (everyone has full access), or it was not returned. A DACL without entries is
    /// <see cref="Read"/> with no entries: it gives nobody a right.
    /// </summary>
    NoDacl,
}

/// <summary>
/// One entry of the DACL. It holds directory values (the trustee's SID): memory only, and <see cref="ToString"/> shows none.
/// </summary>
public sealed record PermissionEntry
{
    /// <summary>The position in the DACL, from 0 (canonical order: explicit entries, then inherited ones).</summary>
    public required int Position { get; init; }

    /// <summary>The entry as parsed.</summary>
    public required SecurityDescriptorAce Ace { get; init; }

    /// <summary>What it applies to.</summary>
    public required PermissionScope Scope { get; init; }

    /// <summary>The mark, <see cref="PermissionRisk.None"/> when there is none.</summary>
    public PermissionRisk Risk { get; init; }

    /// <summary>The managed settings the entry belongs to (usually none).</summary>
    public IReadOnlyList<ManagedSetting> Settings { get; init; } = [];

    /// <summary>The trustee.</summary>
    public string Sid => Ace.Sid;

    /// <summary>Allow or deny; null for an entry of another type.</summary>
    public AceQualifier? Qualifier => Ace.IsAllow ? AceQualifier.Allow : Ace.IsDeny ? AceQualifier.Deny : null;

    /// <summary>The access mask as stored.</summary>
    public int Mask => Ace.Mask;

    /// <summary>The access mask with the generic rights replaced by the specific ones (<see cref="DirectoryAccessMask"/>).</summary>
    public int Rights => DirectoryAccessMask.Normalize(Ace.Mask);

    /// <summary>The attribute, property set, extended right, validated write or child class (rightsGuid / schemaIDGUID).</summary>
    public Guid? ObjectType => Ace.ObjectType;

    /// <summary>The class the entry is inherited to.</summary>
    public Guid? InheritedObjectType => Ace.InheritedObjectType;

    /// <summary>The ACE flags.</summary>
    public byte Flags => Ace.Flags;

    /// <summary>Inherited from a parent (the source is told by <see cref="InheritanceSourceFinder"/>).</summary>
    public bool IsInherited => Ace.IsInherited;

    /// <summary>An entry with a condition (callback ACE types): the condition is not shown.</summary>
    public bool IsConditional => Ace.Type is 0x09 or 0x0A or 0x0B or 0x0C;

    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(PermissionEntry);
}

/// <summary>
/// What the directory says about the permissions of one object (<see cref="SecurityViewReader"/>). It holds directory
/// values (names, SIDs): memory only, in the page that shows it, and <see cref="ToString"/> shows none.
/// </summary>
public sealed record SecurityViewReading
{
    public required SecurityViewStatus Status { get; init; }

    /// <summary>The DN as the server returned it (as asked when the object was not found).</summary>
    public required string DistinguishedName { get; init; }

    /// <summary>The name of the object (its RDN value when it was not read).</summary>
    public required string Name { get; init; }

    public ObjectKind Kind { get; init; }

    /// <summary>The owner's SID; null when none came back.</summary>
    public string? OwnerSid { get; init; }

    /// <summary>The mark of the owner.</summary>
    public PermissionRisk OwnerRisk { get; init; }

    /// <summary>The DACL is protected: inheritance from the parent is disabled.</summary>
    public bool IsProtected { get; init; }

    /// <summary>Every entry of the DACL, in DACL order (empty unless <see cref="Status"/> is <see cref="SecurityViewStatus.Read"/>).</summary>
    public IReadOnlyList<PermissionEntry> Entries { get; init; } = [];

    /// <summary>What the object-type GUIDs of the entries mean; null unless the DACL was read.</summary>
    public AclObjectTypes? ObjectTypes { get; init; }

    /// <summary>The state of the managed settings (as the check boxes show it); null unless the DACL was read.</summary>
    public PermissionOptionReading? Options { get; init; }

    /// <summary>The SID of the window's domain (tells the principals of other domains); null when it was not read.</summary>
    public string? DomainSid { get; init; }

    /// <summary>The SIDs to name: the owner and the trustees, each once.</summary>
    public IReadOnlyList<string> PrincipalSids =>
        [.. new[] { OwnerSid }.Concat(Entries.Select(e => e.Sid)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>The status and the number of entries only.</summary>
    public override string ToString() => $"{nameof(SecurityViewReading)} ({Status}, {Entries.Count} entries)";
}
