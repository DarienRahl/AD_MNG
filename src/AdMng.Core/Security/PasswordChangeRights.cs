using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Security;

/// <summary>
/// <em>User cannot change password</em> (ADUC). It is not a <c>userAccountControl</c> flag: it is two deny entries in the
/// permissions of the account – the extended right <em>Change Password</em> (control access) denied to <c>SELF</c> and to
/// <c>Everyone</c> (Microsoft, <em>Modifying User Cannot Change Password (LDAP Provider)</em>). One definition for what
/// writes the entries and what recognizes them (docs/dev/p3-copy-user.md 3; later permission options reuse it).
/// </summary>
public static class PasswordChangeRights
{
    /// <summary>ADS_RIGHT_DS_CONTROL_ACCESS.</summary>
    public const int ControlAccess = 0x100;

    /// <summary>The well-known SID of <c>SELF</c> (the account itself).</summary>
    public const string SelfSid = "S-1-5-10";

    /// <summary>The well-known SID of <c>Everyone</c>.</summary>
    public const string EveryoneSid = "S-1-1-0";

    /// <summary>The two deny entries, in the order ADUC lists their trustees.</summary>
    public static IReadOnlyList<AceSpec> DenyEntries { get; } =
    [
        Deny(SelfSid, "SELF"),
        Deny(EveryoneSid, "Everyone"),
    ];

    /// <summary>The permission change that stops the user from changing the password: <see cref="DenyEntries"/> added.</summary>
    public static AclChange Forbid() => new(DenyEntries, []);

    /// <summary>
    /// Whether the explicit entries of a permission list stop the user from changing the password: <em>Change Password</em>
    /// denied to <c>SELF</c> or to <c>Everyone</c> (a deny entry wins over an allow entry, so one of the two is enough).
    /// Entries that only apply to child objects do not count.
    /// </summary>
    public static bool IsForbidden(IEnumerable<AceSpec> explicitEntries)
    {
        ArgumentNullException.ThrowIfNull(explicitEntries);
        return explicitEntries.Any(e => e.Qualifier == AceQualifier.Deny
            && e.ObjectType == ExtendedRights.ChangePassword
            && (e.Mask & ControlAccess) != 0
            && (e.Flags & SecurityDescriptorAce.InheritOnlyFlag) == 0
            && (string.Equals(e.TrusteeSid, SelfSid, StringComparison.OrdinalIgnoreCase)
                || string.Equals(e.TrusteeSid, EveryoneSid, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// <see cref="IsForbidden(IEnumerable{AceSpec})"/> of a binary <c>nTSecurityDescriptor</c>; null when it is absent or
    /// cannot be read (no right to read the permissions, malformed, no DACL).
    /// </summary>
    public static bool? IsForbidden(byte[]? securityDescriptor) =>
        securityDescriptor is not null && DaclEditor.TryReadExplicit(securityDescriptor, out var entries) ? IsForbidden(entries) : null;

    private static AceSpec Deny(string trusteeSid, string trusteeName) => new()
    {
        Qualifier = AceQualifier.Deny,
        Mask = ControlAccess,
        TrusteeSid = trusteeSid,
        ObjectType = ExtendedRights.ChangePassword,
        TrusteeName = trusteeName,
    };
}
