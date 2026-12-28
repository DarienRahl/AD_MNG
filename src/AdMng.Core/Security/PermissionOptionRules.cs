using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Security;

/// <summary>
/// The ACEs of ADUC's three permission-based options (docs/dev/p5-acl.md section 2), pure: what an option wants of the DACL
/// of an object (and of its parent), the state a DACL shows, and the delta that reaches a set of requirements.
/// </summary>
/// <remarks>
/// A DACL is the list of its explicit allow and deny ACEs (<see cref="DaclEditor.TryReadExplicit"/>): inherited ACEs never
/// count. An ACE counts for a requirement when qualifier, trustee and object type are the same and it applies to the object
/// itself (not inherit-only); generic rights are mapped (<see cref="DirectoryAccessMask.Normalize"/>). Only ACEs that apply to
/// this object alone (no inheritance flags) are edited: an inheriting ACE also gives the children what it gives the object,
/// so it is never touched.
/// </remarks>
public static class PermissionOptionRules
{
    /// <summary>Everyone.</summary>
    public const string EveryoneSid = "S-1-1-0";

    /// <summary>NT AUTHORITY\SELF: the object itself.</summary>
    public const string SelfSid = "S-1-5-10";

    /// <summary>The rights the protection denies on the object: Delete and Delete subtree.</summary>
    public const int ProtectionRights = DirectoryAccessMask.Delete | DirectoryAccessMask.DeleteTree;

    /// <summary>schemaIDGUID of the <c>member</c> attribute.</summary>
    public static readonly Guid MemberAttribute = new("bf9679c0-0de6-11d0-a285-00aa003049e2");

    /// <summary>
    /// The requirements on the object's DACL for <paramref name="option"/> being <paramref name="enabled"/>. For the manager
    /// option <paramref name="managerSid"/> names the manager (<paramref name="managerName"/> is for the preview only).
    /// </summary>
    /// <exception cref="ArgumentException">The manager option without a manager SID.</exception>
    public static IReadOnlyList<AceRequirement> ForObject(PermissionOption option, bool enabled, string? managerSid = null, string? managerName = null)
    {
        switch (option)
        {
            case PermissionOption.ProtectFromDeletion:
                return [new AceRequirement(AceQualifier.Deny, EveryoneSid, null, ProtectionRights, enabled)];
            case PermissionOption.CannotChangePassword:
                // On: the two deny entries, and the allow entries of the class default go. Off: the other way round, as
                // ADUC turns the type of the entries back to allow.
                return
                [
                    PasswordEntry(AceQualifier.Deny, SelfSid, enabled),
                    PasswordEntry(AceQualifier.Deny, EveryoneSid, enabled),
                    PasswordEntry(AceQualifier.Allow, SelfSid, !enabled),
                    PasswordEntry(AceQualifier.Allow, EveryoneSid, !enabled),
                ];
            case PermissionOption.ManagerCanUpdateMembership:
                ArgumentException.ThrowIfNullOrWhiteSpace(managerSid);
                return
                [
                    new AceRequirement(AceQualifier.Allow, managerSid, MemberAttribute, DirectoryAccessMask.WriteProperty, enabled)
                    {
                        TrusteeName = managerName,
                    },
                ];
            default:
                throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown permission option.");
        }

        static AceRequirement PasswordEntry(AceQualifier qualifier, string sid, bool present) =>
            new(qualifier, sid, ExtendedRights.ChangePassword, DirectoryAccessMask.ControlAccess, present);
    }

    /// <summary>
    /// The requirements on the parent's DACL: only for protecting (the deny of Delete all child objects). Turning the
    /// protection off leaves the parent as it is, as ADUC does - it may protect other children.
    /// </summary>
    public static IReadOnlyList<AceRequirement> ForParent(PermissionOption option, bool enabled) =>
        option == PermissionOption.ProtectFromDeletion && enabled
            ? [new AceRequirement(AceQualifier.Deny, EveryoneSid, null, DirectoryAccessMask.DeleteChild, Present: true)]
            : [];

    /// <summary>The head of a domain or of another directory partition: it has no parent container to protect it in.</summary>
    public static bool IsPartitionHead(SessionInfo info, string distinguishedName, ObjectKind kind)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(distinguishedName);
        return kind == ObjectKind.Domain
            || DistinguishedName.AreEqual(distinguishedName, info.DefaultNamingContext)
            || DistinguishedName.AreEqual(distinguishedName, info.ConfigurationNamingContext)
            || DistinguishedName.AreEqual(distinguishedName, info.SchemaNamingContext)
            || (info.RootDomainNamingContext is { } root && DistinguishedName.AreEqual(distinguishedName, root))
            || !DistinguishedName.TryParse(distinguishedName, out var dn) || dn.IsRoot || dn.Parent is null or { IsRoot: true };
    }

    /// <summary>
    /// Why <paramref name="option"/> does not apply to an object of <paramref name="kind"/> (<see cref="PermissionOptionReason.None"/>
    /// when it does). Whether a group has a usable manager is checked separately.
    /// </summary>
    public static PermissionOptionReason Inapplicable(PermissionOption option, ObjectKind kind, bool isPartitionHead) => option switch
    {
        PermissionOption.ProtectFromDeletion => isPartitionHead ? PermissionOptionReason.DomainHead : PermissionOptionReason.None,
        PermissionOption.CannotChangePassword => kind is ObjectKind.User or ObjectKind.InetOrgPerson
            ? PermissionOptionReason.None
            : PermissionOptionReason.NotAUser,
        PermissionOption.ManagerCanUpdateMembership => kind == ObjectKind.Group ? PermissionOptionReason.None : PermissionOptionReason.NotAGroup,
        _ => throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown permission option."),
    };

    /// <summary>
    /// The state of an applicable option in the DACL of an object. The protection needs the DACL of the parent too
    /// (<paramref name="parent"/> null = it could not be read), the manager option the manager's SID.
    /// </summary>
    public static PermissionOptionValue Evaluate(PermissionOption option, IReadOnlyList<AceSpec> dacl, IReadOnlyList<AceSpec>? parent = null, string? managerSid = null)
    {
        ArgumentNullException.ThrowIfNull(dacl);
        if (option != PermissionOption.ProtectFromDeletion)
        {
            var state = ObjectState(option, dacl, managerSid);
            return state switch
            {
                PermissionOptionState.On => PermissionOptionValue.On,
                PermissionOptionState.Partial => PermissionOptionValue.Partial(PermissionOptionReason.OneOfTwoEntries),
                _ => PermissionOptionValue.Off,
            };
        }

        switch (ObjectState(option, dacl))
        {
            case PermissionOptionState.Off:
                return PermissionOptionValue.Off; // the parent's entry alone says nothing
            case PermissionOptionState.Partial:
                return PermissionOptionValue.Partial(PermissionOptionReason.RightMissing);
            default:
                if (parent is null)
                {
                    return PermissionOptionValue.Unreadable(PermissionOptionReason.ParentNotReadable);
                }

                return ForParent(option, enabled: true).All(r => IsSatisfied(parent, r))
                    ? PermissionOptionValue.On
                    : PermissionOptionValue.Partial(PermissionOptionReason.ParentEntryMissing);
        }
    }

    /// <summary>
    /// The state of the entries on the object itself (for the protection without looking at the parent): what a plan must
    /// reach on the object.
    /// </summary>
    public static PermissionOptionState ObjectState(PermissionOption option, IReadOnlyList<AceSpec> dacl, string? managerSid = null)
    {
        ArgumentNullException.ThrowIfNull(dacl);
        switch (option)
        {
            case PermissionOption.ProtectFromDeletion:
                var held = Held(dacl, ForObject(option, enabled: true)[0]) & ProtectionRights;
                return held == 0 ? PermissionOptionState.Off
                    : held == ProtectionRights ? PermissionOptionState.On
                    : PermissionOptionState.Partial;
            case PermissionOption.CannotChangePassword:
                var denies = ForObject(option, enabled: true).Count(r => r.Qualifier == AceQualifier.Deny && IsSatisfied(dacl, r));
                return denies == 2 ? PermissionOptionState.On : denies == 1 ? PermissionOptionState.Partial : PermissionOptionState.Off;
            case PermissionOption.ManagerCanUpdateMembership:
                return IsSatisfied(dacl, ForObject(option, enabled: true, managerSid)[0]) ? PermissionOptionState.On : PermissionOptionState.Off;
            default:
                throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown permission option.");
        }
    }

    /// <summary>The DACL meets a requirement: all rights are there, or (absent) none of them is.</summary>
    public static bool IsSatisfied(IReadOnlyList<AceSpec> dacl, AceRequirement requirement)
    {
        ArgumentNullException.ThrowIfNull(dacl);
        ArgumentNullException.ThrowIfNull(requirement);
        var held = Held(dacl, requirement) & requirement.Mask;
        return requirement.Present ? held == requirement.Mask : held == 0;
    }

    /// <summary>The delta that reaches <paramref name="requirements"/> on the DACL of <paramref name="descriptor"/>.</summary>
    /// <exception cref="FormatException">The descriptor has no readable DACL.</exception>
    public static AclChange Delta(ReadOnlySpan<byte> descriptor, IReadOnlyList<AceRequirement> requirements) =>
        DaclEditor.TryReadExplicit(descriptor, out var dacl)
            ? Delta(dacl, requirements)
            : throw new FormatException("The DACL cannot be read.");

    /// <summary>
    /// The delta that reaches <paramref name="requirements"/> on a DACL: absent rights are taken out of the ACEs that apply to
    /// this object alone (an ACE that keeps other rights is replaced by one with only those), then a new ACE is added for
    /// each requirement the DACL does not meet. The delta keeps the order of the DACL (<see cref="AclChange.KeepsOrder"/>) and
    /// is empty when nothing is to do. It does not say that every requirement is met afterwards: an inheriting ACE that
    /// holds an absent right is left alone (<see cref="IsSatisfied"/> on the result tells).
    /// </summary>
    public static AclChange Delta(IReadOnlyList<AceSpec> dacl, IReadOnlyList<AceRequirement> requirements)
    {
        ArgumentNullException.ThrowIfNull(dacl);
        ArgumentNullException.ThrowIfNull(requirements);
        var added = new List<AceSpec>();
        var removed = new List<AceSpec>();
        var after = new List<AceSpec>(dacl.Count);
        foreach (var ace in dacl)
        {
            var strip = 0;
            string? name = null;
            if (ace.Flags == 0)
            {
                foreach (var requirement in requirements.Where(r => !r.Present && Matches(ace, r)))
                {
                    strip |= requirement.Mask;
                    name ??= requirement.TrusteeName;
                }
            }

            var mask = DirectoryAccessMask.Normalize(ace.Mask);
            if ((mask & strip) == 0)
            {
                after.Add(ace);
                continue;
            }

            AddDistinct(removed, ace with { TrusteeName = name });
            if ((mask & ~strip) != 0)
            {
                var rest = ace with { Mask = mask & ~strip, TrusteeName = name };
                AddDistinct(added, rest);
                after.Add(rest);
            }
        }

        foreach (var requirement in requirements.Where(r => r.Present))
        {
            if (IsSatisfied(after, requirement))
            {
                continue;
            }

            var ace = new AceSpec
            {
                Qualifier = requirement.Qualifier,
                TrusteeSid = requirement.TrusteeSid,
                ObjectType = requirement.ObjectType,
                Mask = requirement.Mask,
                TrusteeName = requirement.TrusteeName,
            };
            AddDistinct(added, ace);
            after.Add(ace);
        }

        return new AclChange(added, removed)
        {
            KeepsOrder = true,
            PlannedFrom = [.. dacl.Select(a => a.ToAce().ToSummaryValue())],
        };
    }

    /// <summary>
    /// The ACE is one of the requirement's entries and applies to the object itself: same qualifier, trustee and object type,
    /// and at least one of the required rights (generic ones mapped). The Security view marks such entries.
    /// </summary>
    internal static bool Touches(AceSpec ace, AceRequirement requirement) =>
        (ace.Flags & SecurityDescriptorAce.InheritOnlyFlag) == 0 && Matches(ace, requirement)
        && (DirectoryAccessMask.Normalize(ace.Mask) & requirement.Mask) != 0;

    /// <summary>The rights of the ACEs that count for a requirement (generic ones mapped).</summary>
    private static int Held(IReadOnlyList<AceSpec> dacl, AceRequirement requirement) => dacl
        .Where(a => (a.Flags & SecurityDescriptorAce.InheritOnlyFlag) == 0 && Matches(a, requirement))
        .Aggregate(0, (mask, a) => mask | DirectoryAccessMask.Normalize(a.Mask));

    private static bool Matches(AceSpec ace, AceRequirement requirement) =>
        ace.Qualifier == requirement.Qualifier
        && string.Equals(ace.TrusteeSid, requirement.TrusteeSid, StringComparison.OrdinalIgnoreCase)
        && ace.ObjectType == requirement.ObjectType;

    private static void AddDistinct(List<AceSpec> aces, AceSpec ace)
    {
        if (!aces.Any(a => a.SameAce(ace)))
        {
            aces.Add(ace);
        }
    }
}
