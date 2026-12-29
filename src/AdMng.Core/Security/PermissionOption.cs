namespace AdMng.Core.Security;

/// <summary>
/// The options of ADUC that are not attributes but entries (ACEs) in the DACL (docs/dev/p5-acl.md section 2). The order is
/// the order in which they are planned.
/// </summary>
public enum PermissionOption
{
    /// <summary>"Protect object from accidental deletion" (any object except a domain or directory partition head).</summary>
    ProtectFromDeletion,

    /// <summary>"User cannot change password" (users and inetOrgPerson).</summary>
    CannotChangePassword,

    /// <summary>"Manager can update membership list" (groups with a manager that has a SID).</summary>
    ManagerCanUpdateMembership,
}

/// <summary>What the check box of a <see cref="PermissionOption"/> shows for one object.</summary>
public enum PermissionOptionState
{
    /// <summary>No entry of the option is there.</summary>
    Off,

    /// <summary>The entries of the option are all there.</summary>
    On,

    /// <summary>Some of the entries are there (ADUC shows an empty box); see <see cref="PermissionOptionReason"/>.</summary>
    Partial,

    /// <summary>The option does not apply to the object; see <see cref="PermissionOptionReason"/>.</summary>
    NotApplicable,

    /// <summary>A DACL that is needed to tell could not be read; see <see cref="PermissionOptionReason"/>.</summary>
    Unreadable,
}

/// <summary>Why a <see cref="PermissionOption"/> is not on or off.</summary>
public enum PermissionOptionReason
{
    None,

    /// <summary>Not applicable: the object is a domain or a directory partition head (protection).</summary>
    DomainHead,

    /// <summary>Not applicable: the object is not a user or inetOrgPerson (password change).</summary>
    NotAUser,

    /// <summary>Not applicable: the object is not a group (manager).</summary>
    NotAGroup,

    /// <summary>Not applicable: the group has no manager (<c>managedBy</c>).</summary>
    NoManager,

    /// <summary>Not applicable: the object <c>managedBy</c> names cannot be read (deleted, another domain, no right).</summary>
    ManagerNotFound,

    /// <summary>Not applicable: the manager has no SID (a contact), so no rights can be given to it.</summary>
    ManagerWithoutSid,

    /// <summary>Unreadable: the object does not exist (any more).</summary>
    ObjectNotFound,

    /// <summary>Unreadable: the DACL of the object did not come back.</summary>
    DaclNotReadable,

    /// <summary>Unreadable: the object is protected, but the DACL of its parent did not come back.</summary>
    ParentNotReadable,

    /// <summary>Partial: only one of the rights Delete and Delete subtree is denied to Everyone.</summary>
    RightMissing,

    /// <summary>Partial: the object's entry is there, the entry of its parent container is not.</summary>
    ParentEntryMissing,

    /// <summary>Partial: only SELF or only Everyone is denied the password change.</summary>
    OneOfTwoEntries,
}

/// <summary>The state of one option of one object and why.</summary>
public sealed record PermissionOptionValue(PermissionOptionState State, PermissionOptionReason Reason = PermissionOptionReason.None)
{
    public static PermissionOptionValue Off { get; } = new(PermissionOptionState.Off);

    public static PermissionOptionValue On { get; } = new(PermissionOptionState.On);

    public static PermissionOptionValue NotApplicable(PermissionOptionReason reason) => new(PermissionOptionState.NotApplicable, reason);

    public static PermissionOptionValue Partial(PermissionOptionReason reason) => new(PermissionOptionState.Partial, reason);

    public static PermissionOptionValue Unreadable(PermissionOptionReason reason) => new(PermissionOptionState.Unreadable, reason);
}
