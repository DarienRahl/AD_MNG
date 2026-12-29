using AdMng.Core.Batch;

namespace AdMng.Core.Security;

/// <summary>
/// <em>Protected from accidental deletion</em>, as a state of a permission list and as a step of a plan (docs/dev/p5-protection.md
/// 4 and 7). Pure. An object is protected when an explicit entry denies Everyone to delete it or its subtree; inherited entries
/// do not count, as for the check box, and one of the two rights is enough (the warning comes rather than not).
/// </summary>
public static class DeletionProtection
{
    /// <summary>The explicit entries (<see cref="DaclEditor.TryReadExplicit"/>) deny Everyone to delete the object.</summary>
    public static bool IsProtected(IReadOnlyList<AceSpec> dacl) =>
        PermissionOptionRules.ObjectState(PermissionOption.ProtectFromDeletion, dacl) != PermissionOptionState.Off;

    /// <summary>The step protects its object: it carries the deny requirement of the protection (not a parent's entry).</summary>
    public static bool Protects(PlannedChange change) => Requested(change) == true;

    /// <summary>
    /// What a step wants of the protection of its own object: true = protect it, false = remove the protection, null = the step
    /// is not about it (also the step of a parent's entry, <see cref="PlannedChange.IsParentEntry"/>).
    /// </summary>
    public static bool? Requested(PlannedChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (change.Action != ChangeAction.ModifySecurity || change.IsParentEntry)
        {
            return null;
        }

        return change.AceRequirements.FirstOrDefault(r => r.Qualifier == AceQualifier.Deny && r.ObjectType is null
            && string.Equals(r.TrusteeSid, PermissionOptionRules.EveryoneSid, StringComparison.OrdinalIgnoreCase)
            && (r.Mask & PermissionOptionRules.ProtectionRights) != 0)?.Present;
    }

    /// <summary>
    /// An entry of a step's delta that belongs to the protection (also the remainder of a merged entry after its rights were
    /// taken out): a plain deny for Everyone that applies to this object only.
    /// </summary>
    internal static bool IsProtectionEntry(AceSpec ace) =>
        ace.Qualifier == AceQualifier.Deny && ace.Flags == 0 && !ace.IsObjectAce
        && string.Equals(ace.TrusteeSid, PermissionOptionRules.EveryoneSid, StringComparison.OrdinalIgnoreCase);
}
