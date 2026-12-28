using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;

namespace AdMng.Core.Pki.Repair;

/// <summary>
/// The DACL side of the repairs (docs/dev/p3-pki-remediation.md 3.3, 3.4): the explicit allow entries of a template, who
/// holds a right a repair can take away and what that repair asks of the DACL. Only entries that apply to the template alone
/// (no inheritance flags) are edited, as <see cref="PermissionOptionRules.Delta(IReadOnlyList{AceSpec}, IReadOnlyList{AceRequirement})"/>
/// does; inherited, inheriting and deny entries and the owner stay.
/// </summary>
internal sealed class PkiRepairDacl
{
    /// <summary>Every right that changes or deletes the template; read rights and control access are not among them.</summary>
    public const int WriteRights = DirectoryAccessMask.WriteProperty | DirectoryAccessMask.Self | DirectoryAccessMask.CreateChild
        | DirectoryAccessMask.DeleteChild | DirectoryAccessMask.Delete | DirectoryAccessMask.DeleteTree
        | DirectoryAccessMask.WriteDacl | DirectoryAccessMask.WriteOwner;

    /// <summary>CREATOR GROUP and OWNER RIGHTS: placeholders that name no principal (CREATOR OWNER and SELF are Tier 0).</summary>
    private static readonly string[] Placeholders = ["S-1-3-1", "S-1-3-4"];

    private PkiRepairDacl(IReadOnlyList<AceSpec> explicitAces, TemplateAcl acl)
    {
        Explicit = explicitAces;
        Acl = acl;
    }

    /// <summary>The explicit allow and deny entries, in descriptor order.</summary>
    public IReadOnlyList<AceSpec> Explicit { get; }

    /// <summary>The evaluated ACL (inherited entries included).</summary>
    public TemplateAcl Acl { get; }

    /// <summary>Null when the descriptor was not returned or its DACL cannot be read.</summary>
    public static PkiRepairDacl? Read(byte[]? descriptor, AclObjectTypes types)
    {
        if (descriptor is not { Length: > 0 } || !DaclEditor.TryReadExplicit(descriptor, out var explicitAces))
        {
            return null;
        }

        var acl = TemplateRightsEvaluator.Evaluate(descriptor, types);
        return acl.IsEvaluated ? new PkiRepairDacl(explicitAces, acl) : null;
    }

    /// <summary>The principals outside Tier 0 with an entry the repair can edit, in descriptor order.</summary>
    public IReadOnlyList<string> Candidates(PkiRepairKind kind, PrincipalClassifier classifier) =>
    [
        .. Explicit
            .Where(a => Strips(a, kind) && IsOfferable(a.TrusteeSid, classifier))
            .Select(a => a.TrusteeSid)
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Why the DACL repair cannot take anything from anybody outside Tier 0.</summary>
    public PkiRepairBlocker Blocker(PkiRepairKind kind, PrincipalClassifier classifier)
    {
        if (Candidates(kind, classifier).Count > 0)
        {
            return PkiRepairBlocker.None;
        }

        var write = kind == PkiRepairKind.RemoveWriteRights;
        var holds = Acl.Aces.Any(a => !a.IsDeny
            && (write ? PkiRepairRules.IsWriteRight(a.Right) : PkiRepairRules.IsEnrollmentRight(a.Right))
            && IsOfferable(a.Sid, classifier));
        if (holds)
        {
            return PkiRepairBlocker.InheritedOnly;
        }

        return write && Acl.Owner is { } owner && !Acl.HasOwnerRights && classifier.Classify(owner) != PrincipalClass.Tier0
            ? PkiRepairBlocker.OwnerOnly
            : PkiRepairBlocker.NothingToRemove;
    }

    /// <summary>
    /// What the repair asks of the DACL for the principals: the rights that must not be in their allow entries. The
    /// enrollment repair names every object type that gives Enroll, so an entry added meanwhile is taken too; the write repair
    /// names the object types their entries have now.
    /// </summary>
    public IReadOnlyList<AceRequirement> Requirements(PkiRepairKind kind, IEnumerable<string> sids, Func<string, string?> nameOf)
    {
        var requirements = new List<AceRequirement>();
        foreach (var sid in sids.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var objectTypes = kind == PkiRepairKind.RemoveEnrollmentRights
                ? PkiRepairRules.EnrollmentObjectTypes
                : [null, .. Explicit
                    .Where(a => Strips(a, kind) && string.Equals(a.TrusteeSid, sid, StringComparison.OrdinalIgnoreCase))
                    .Select(a => a.ObjectType)
                    .Where(t => t is not null)
                    .Distinct()];
            var mask = kind == PkiRepairKind.RemoveEnrollmentRights ? DirectoryAccessMask.ControlAccess : WriteRights;
            var name = nameOf(sid);
            requirements.AddRange(objectTypes.Select(objectType =>
                new AceRequirement(AceQualifier.Allow, sid, objectType, mask, Present: false) { TrusteeName = name }));
        }

        return requirements;
    }

    private static bool IsOfferable(string sid, PrincipalClassifier classifier) =>
        !Placeholders.Contains(sid, StringComparer.OrdinalIgnoreCase) && classifier.Classify(sid) != PrincipalClass.Tier0;

    private static bool Strips(AceSpec ace, PkiRepairKind kind)
    {
        if (ace.Qualifier != AceQualifier.Allow || ace.Flags != 0)
        {
            return false;
        }

        var mask = DirectoryAccessMask.Normalize(ace.Mask);
        return kind == PkiRepairKind.RemoveEnrollmentRights
            ? (mask & DirectoryAccessMask.ControlAccess) != 0 && PkiRepairRules.EnrollmentObjectTypes.Contains(ace.ObjectType)
            : (mask & WriteRights) != 0;
    }
}
