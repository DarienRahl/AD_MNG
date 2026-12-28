using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>What is known about "Protect object from accidental deletion" of an account.</summary>
public enum QuarantineProtection
{
    /// <summary>No entry of the protection on the object.</summary>
    NotProtected,

    /// <summary>The object's DACL holds the protection (completely or partly).</summary>
    Protected,

    /// <summary>The DACL could not be read: whether the object is protected is not known.</summary>
    Unreadable,
}

/// <summary>
/// One candidate of the inactive accounts wizard, read from the window's DC (docs/dev/p3-inactive-wizard.md 3). Memory only;
/// <see cref="ToString"/> prints no names and no DNs.
/// </summary>
public sealed record QuarantineAccount
{
    public required string DistinguishedName { get; init; }

    /// <summary>The RDN value.</summary>
    public required string Name { get; init; }

    public string? DisplayName { get; init; }

    public string? SamAccountName { get; init; }

    public string? UserPrincipalName { get; init; }

    /// <summary>User, inetOrgPerson or computer.</summary>
    public required ObjectKind Kind { get; init; }

    public string? ObjectSid { get; init; }

    /// <summary>The stored <c>userAccountControl</c>.</summary>
    public UserAccountControl Control { get; init; }

    /// <summary>Last logon (<c>lastLogonTimestamp</c>), creation, password age and flags at the time of the read.</summary>
    public required AccountStatus Status { get; init; }

    /// <summary>The values of <c>description</c> (one in Active Directory, the schema allows more).</summary>
    public IReadOnlyList<string> Descriptions { get; init; } = [];

    /// <summary><c>operatingSystem</c> of a computer.</summary>
    public string? OperatingSystem { get; init; }

    public IReadOnlyList<string> ServicePrincipalNames { get; init; } = [];

    public uint? PrimaryGroupId { get; init; }

    /// <summary><c>isCriticalSystemObject</c>.</summary>
    public bool IsCriticalSystemObject { get; init; }

    /// <summary><c>adminCount = 1</c>, or a (nested) member of a protected group, its primary group included.</summary>
    public bool IsPrivileged { get; init; }

    public QuarantineProtection Protection { get; init; }

    /// <summary><see cref="ExactLastLogon"/> was read from the domain controllers (also when no DC had a logon).</summary>
    public bool HasExactLastLogon { get; init; }

    /// <summary>The newest <c>lastLogon</c> of the domain controllers, read on demand.</summary>
    public DateTimeOffset? ExactLastLogon { get; init; }

    /// <summary>The newest known logon: <c>lastLogonTimestamp</c> or the exact one; null = never.</summary>
    public DateTimeOffset? LastLogon => ExactLastLogon is { } exact && (Status.LastLogon is null || exact > Status.LastLogon)
        ? exact
        : Status.LastLogon;

    /// <summary>The account with the exact last logon of the domain controllers (null: none of them had one).</summary>
    public QuarantineAccount WithExactLastLogon(DateTimeOffset? exactLastLogon) =>
        this with { HasExactLastLogon = true, ExactLastLogon = exactLastLogon };

    /// <summary>The kind and the flags only.</summary>
    public override string ToString() =>
        $"{nameof(QuarantineAccount)} {{ Kind = {Kind}, Privileged = {IsPrivileged}, Protection = {Protection} }}";
}
