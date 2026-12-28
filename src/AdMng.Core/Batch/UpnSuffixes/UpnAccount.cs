using AdMng.Core.ActiveDirectory;

namespace AdMng.Core.Batch.UpnSuffixes;

/// <summary>
/// One account of the UPN suffix change as <see cref="UpnAccountReader"/> read it (docs/dev/p3-wizards.md 4; memory only).
/// Its <see cref="ToString"/> names flags only.
/// </summary>
public sealed record UpnAccount
{
    public required string DistinguishedName { get; init; }

    /// <summary>The object's name (<c>cn</c>).</summary>
    public string Name { get; init; } = string.Empty;

    public string? DisplayName { get; init; }

    public string? SamAccountName { get; init; }

    public string? UserPrincipalName { get; init; }

    public UserAccountControl AccountControl { get; init; }

    /// <summary>Protected by AdminSDHolder (<c>adminCount = 1</c>).</summary>
    public bool IsAdminProtected { get; init; }

    /// <summary><c>objectSid</c>.</summary>
    public string? Sid { get; init; }

    /// <summary>The account has at least one service principal name.</summary>
    public bool HasServicePrincipalName { get; init; }

    public bool IsDisabled => AccountControl.HasFlag(UserAccountControl.AccountDisable);

    /// <summary><em>Smart card is required</em>: the certificate may carry the old UPN.</summary>
    public bool RequiresSmartCard => AccountControl.HasFlag(UserAccountControl.SmartcardRequired);

    /// <summary>The built-in Administrator (RID 500).</summary>
    public bool IsBuiltInAdministrator => AdConvert.GetRid(Sid) == WellKnownRids.Administrator;

    public override string ToString() =>
        $"UPN account (upn={(UserPrincipalName is not null)}, disabled={IsDisabled}, protected={IsAdminProtected}, smart card={RequiresSmartCard}, spn={HasServicePrincipalName})";
}
