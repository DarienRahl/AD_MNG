using AdMng.Core.Model;

namespace AdMng.Core.Security;

/// <summary>
/// What the directory says about the three permission options of one object (<see cref="PermissionOptionReader"/>). It holds
/// directory values (names): memory only, and <see cref="ToString"/> shows none.
/// </summary>
public sealed record PermissionOptionReading
{
    /// <summary>The DN as the server returned it (as asked when the object was not found).</summary>
    public required string DistinguishedName { get; init; }

    /// <summary>The name of the object (its RDN value when it was not read).</summary>
    public required string Name { get; init; }

    public ObjectKind Kind { get; init; }

    public required PermissionOptionValue ProtectFromDeletion { get; init; }

    public required PermissionOptionValue CannotChangePassword { get; init; }

    public required PermissionOptionValue ManagerCanUpdateMembership { get; init; }

    /// <summary>The DN <c>managedBy</c> names (groups only; null without a manager).</summary>
    public string? ManagerDn { get; init; }

    /// <summary>The name of the manager when it could be read (groups only).</summary>
    public string? ManagerName { get; init; }

    /// <summary>The <c>objectSid</c> of the manager (groups only; null when it cannot be read or has none, e.g. a contact).</summary>
    public string? ManagerSid { get; init; }

    /// <summary>The account may write the DACL of the object (<c>sDRightsEffective</c>; true when the DC did not say).</summary>
    public bool CanWriteDacl { get; init; }

    /// <summary>
    /// Turning the protection on does not fail for the parent: its DACL holds the entry already, or it could be read and
    /// written. True for a domain or partition head, which has no parent.
    /// </summary>
    public bool CanWriteParentDacl { get; init; }

    /// <summary><c>pwdLastSet</c> is 0: the user must change the password at next logon (ADUC refuses to add the option then).</summary>
    public bool MustChangePassword { get; init; }

    public PermissionOptionValue this[PermissionOption option] => option switch
    {
        PermissionOption.ProtectFromDeletion => ProtectFromDeletion,
        PermissionOption.CannotChangePassword => CannotChangePassword,
        PermissionOption.ManagerCanUpdateMembership => ManagerCanUpdateMembership,
        _ => throw new ArgumentOutOfRangeException(nameof(option), option, "Unknown permission option."),
    };

    /// <summary>The type name only: no names, DNs or states.</summary>
    public override string ToString() => nameof(PermissionOptionReading);
}
