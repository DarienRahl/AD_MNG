using AdMng.Core.Model;

namespace AdMng.Core.Batch.Copying;

// The model of "copy memberships" (docs/dev/p3-wizards.md 5, 6). Everything here lives in memory only (rule 1) and every
// ToString prints kinds, counts and flags – never a value, a DN or a name.

/// <summary>The account whose memberships are copied, as <see cref="IMembershipCopyReader"/> read it.</summary>
public sealed record MembershipSource
{
    public required string DistinguishedName { get; init; }

    public ObjectKind Kind { get; init; } = ObjectKind.User;

    public string Name { get; init; } = string.Empty;

    public string? SamAccountName { get; init; }

    /// <summary>The direct memberships that can be copied (not the primary group and not Domain Users), by name.</summary>
    public IReadOnlyList<UserCopyGroup> Groups { get; init; } = [];

    /// <summary>Shown as not copied: the primary group (when it could be read) and Domain Users when the account is in it.</summary>
    public IReadOnlyList<UserCopyGroup> NotCopied { get; init; } = [];

    /// <summary>The findings of the reading (an error: nothing can be copied).</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];

    public bool CanCopy => Issues.All(i => i.Severity != IssueSeverity.Error);

    public override string ToString() => $"Membership source ({Kind}, groups={Groups.Count}, not copied={NotCopied.Count}, issues={Issues.Count})";
}

/// <summary>An account that may receive memberships, as <see cref="IMembershipCopyReader"/> read it.</summary>
public sealed record MembershipTarget
{
    public required string DistinguishedName { get; init; }

    public ObjectKind Kind { get; init; } = ObjectKind.User;

    public string Name { get; init; } = string.Empty;

    public string? SamAccountName { get; init; }

    /// <summary><c>objectSid</c> (tells the domain of the primary group).</summary>
    public string? Sid { get; init; }

    /// <summary><c>primaryGroupID</c>: the primary group is never in <c>memberOf</c>.</summary>
    public uint? PrimaryGroupId { get; init; }

    /// <summary>The direct memberships, complete.</summary>
    public IReadOnlyList<string> MemberOf { get; init; } = [];

    public IReadOnlyList<ValidationIssue> Issues { get; init; } = [];

    /// <summary>A user, inetOrgPerson or computer that exists: it can get memberships.</summary>
    public bool CanReceive => Issues.All(i => i.Severity != IssueSeverity.Error);

    /// <summary>The account is in <paramref name="group"/> already: by <c>memberOf</c> or as its primary group.</summary>
    public bool IsMemberOf(UserCopyGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        if (MemberOf.Any(m => Ldap.DistinguishedName.AreEqual(m, group.DistinguishedName)))
        {
            return true;
        }

        return PrimaryGroupId is { } rid && group.Rid == rid
            && GroupMembershipReader.DomainSidOf(group.Sid) is { } domain
            && string.Equals(domain, GroupMembershipReader.DomainSidOf(Sid), StringComparison.OrdinalIgnoreCase);
    }

    public override string ToString() => $"Membership target ({Kind}, memberships={MemberOf.Count}, issues={Issues.Count})";
}
