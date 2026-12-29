using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;

namespace AdMng.Core.Delegation;

/// <summary>What an entry of the review is (docs/dev/p6-delegation.md 4.3): the first of these rules that matches.</summary>
public enum DelegationEntryClass
{
    /// <summary>Inherited from above the root; listed on the root only.</summary>
    InheritedFromAbove,

    /// <summary>A part of a setting the program manages (<see cref="ManagedSettingRules"/>).</summary>
    ManagedSetting,

    /// <summary>An entry of the class's <c>defaultSecurityDescriptor</c>.</summary>
    SchemaDefault,

    /// <summary>A trustee AD sets up on this container at provisioning.</summary>
    Provisioning,

    /// <summary>An allow entry of a default trustee or of the object itself.</summary>
    BuiltInTrustee,

    /// <summary>Everything else, and an owner that is not a default trustee.</summary>
    Delegation,
}

/// <summary>
/// One row of the delegation review: an entry of the DACL of an object, or its owner. It holds directory values: memory
/// only, and <see cref="ToString"/> shows none.
/// </summary>
public sealed record DelegationEntry
{
    /// <summary>The object's DN as the server returned it.</summary>
    public required string ObjectDn { get; init; }

    /// <summary>The object's <c>name</c>.</summary>
    public required string ObjectName { get; init; }

    public ObjectKind ObjectKind { get; init; }

    /// <summary>The trustee; for an owner row the owner.</summary>
    public required string TrusteeSid { get; init; }

    /// <summary>The entry as parsed; null for an owner row.</summary>
    public SecurityDescriptorAce? Ace { get; init; }

    public required DelegationEntryClass Class { get; init; }

    /// <summary>The managed settings of a <see cref="DelegationEntryClass.ManagedSetting"/> entry.</summary>
    public IReadOnlyList<ManagedSetting> Settings { get; init; } = [];

    /// <summary>The planner may remove the entry: an explicit delegation the pipeline can express.</summary>
    public bool Removable { get; init; }

    /// <summary>The object is Tier 0 (<see cref="DelegationTier0.IsTier0Object"/>).</summary>
    public bool IsTier0 { get; init; }

    /// <summary>The ancestor an inherited entry comes from, when it can be told.</summary>
    public InheritanceSource? Source { get; init; }

    /// <summary>The row is the owner of the object.</summary>
    public bool IsOwner => Ace is null;

    /// <summary>Allow or deny; null for the owner and for entries of other types.</summary>
    public AceQualifier? Qualifier => Ace is null ? null : Ace.IsAllow ? AceQualifier.Allow : Ace.IsDeny ? AceQualifier.Deny : null;

    /// <summary>What the entry applies to; the owner is of the object alone.</summary>
    public PermissionScope Scope => Ace is null ? new PermissionScope(true, PermissionDescendants.None, null) : PermissionScope.Of(Ace);

    /// <summary>The trustee is a domain principal (<c>S-1-5-21-…</c>); else Windows setup or another product may have set it.</summary>
    public bool IsDomainTrustee => TrusteeSid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase);

    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(DelegationEntry);
}
