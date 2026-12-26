using System.Collections.Frozen;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Schema;

namespace AdMng.Core.Batch.Copying;

/// <summary>Why an attribute that the schema marks as copied is not copied (docs/dev/p3-copy-user.md 3).</summary>
public enum UserCopySkipReason
{
    /// <summary>The new person's own: typed or computed (names, identifiers).</summary>
    Identity,

    /// <summary>Unique mail addresses and mailbox attributes.</summary>
    Mail,

    /// <summary>Unique per person (personnel numbers, photos, static addresses).</summary>
    OnePerson,

    /// <summary>Would copy access (certificates, keys, identity mappings).</summary>
    Credential,

    /// <summary>Would copy rights (service principal names, delegation).</summary>
    Delegation,

    /// <summary>Kept by the domain controller, not the operator's.</summary>
    DirectoryKept,

    /// <summary>The class of the new object does not allow it.</summary>
    NotAllowed,

    /// <summary>System-only, constructed or a back link.</summary>
    ReadOnly,

    /// <summary>A secret or confidential attribute: never read.</summary>
    Secret,

    /// <summary>A binary value (only <c>logonHours</c> is copied).</summary>
    Binary,
}

/// <summary>
/// What "copy user" takes from a template and what it never takes (docs/dev/p3-copy-user.md 3). The copy set is the schema's
/// <see cref="AttributeDefinition.IsCopiedOnDuplicate"/> of the live directory; this policy takes things out of it, never
/// adds. Account options, expiry, group memberships and the manager have their own rules.
/// </summary>
public static class UserCopyPolicy
{
    /// <summary>
    /// The account options of a template that are never copied: they weaken the account or are legacy. The new account is
    /// written from scratch, so anything not listed here or in <see cref="UserCopyFlags"/> is dropped as well.
    /// </summary>
    public const UserAccountControl RefusedFlags = UserAccountControl.PasswordNotRequired
        | UserAccountControl.EncryptedTextPasswordAllowed
        | UserAccountControl.DontRequirePreauth
        | UserAccountControl.UseDesKeyOnly
        | UserAccountControl.TrustedForDelegation
        | UserAccountControl.TrustedToAuthForDelegation
        | UserAccountControl.MnsLogonAccount
        | UserAccountControl.Script
        | UserAccountControl.HomeDirRequired;

    private static readonly FrozenSet<string> PathNames =
        new[] { Attr.HomeDirectory, Attr.HomeDrive, Attr.ProfilePath, Attr.ScriptPath }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // Own rules (3): the account options, the expiry and the memberships. They are no attributes of the copy.
    private static readonly FrozenSet<string> Handled = new[]
    {
        Attr.UserAccountControl, Attr.AccountExpires, Attr.MemberOf, Attr.Member, Attr.PrimaryGroupId,
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly FrozenDictionary<string, UserCopySkipReason> Excluded = Table(
        (UserCopySkipReason.Identity,
        [
            Attr.ObjectSid, Attr.SidHistory, Attr.ObjectGuid, Attr.ObjectClass, Attr.ObjectCategory, Attr.Cn, Attr.Name,
            Attr.DistinguishedName, Attr.SamAccountName, Attr.SamAccountType, Attr.UserPrincipalName, Attr.GivenName, Attr.Sn,
            Attr.Initials, "middleName", Attr.DisplayName,
        ]),
        (UserCopySkipReason.Mail,
        [
            Attr.Mail, Attr.ProxyAddresses, Attr.MailNickname, Attr.TargetAddress, Attr.LegacyExchangeDn, Attr.ShowInAddressBook,
        ]),
        (UserCopySkipReason.OnePerson,
        [
            Attr.EmployeeId, Attr.EmployeeNumber, "uid", "uidNumber", Attr.ThumbnailPhoto, "jpegPhoto",
        ]),
        (UserCopySkipReason.Credential,
        [
            "userCertificate", "userSMIMECertificate", "userPKCS12", "altSecurityIdentities", "msDS-KeyCredentialLink",
        ]),
        (UserCopySkipReason.Delegation,
        [
            Attr.ServicePrincipalName, Attr.AllowedToDelegateTo, Attr.AllowedToActOnBehalfOfOtherIdentity,
        ]),
        (UserCopySkipReason.DirectoryKept,
        [
            Attr.AdminCount, Attr.IsCriticalSystemObject, "instanceType", Attr.SystemFlags, Attr.NtSecurityDescriptor,
            Attr.LockoutTime, Attr.PwdLastSet, Attr.LastLogon, "lastLogoff", Attr.LastLogonTimestamp, Attr.LogonCount,
            Attr.BadPwdCount, Attr.BadPasswordTime,
        ]));

    private static readonly (string Prefix, UserCopySkipReason Reason)[] ExcludedPrefixes =
    [
        ("msExch", UserCopySkipReason.Mail),
        ("msRTCSIP-", UserCopySkipReason.Mail),
        ("msRADIUSFramed", UserCopySkipReason.OnePerson),
        ("msRASSavedFramed", UserCopySkipReason.OnePerson),
        ("msPKI", UserCopySkipReason.Credential),
    ];

    /// <summary>The path attributes: <c>%username%</c> and the template's logon name are replaced (<see cref="UserCopyPaths"/>).</summary>
    public static bool IsPath(string attribute) => PathNames.Contains(attribute ?? throw new ArgumentNullException(nameof(attribute)));

    /// <summary>The attribute has its own rule (account options, expiry, memberships): it is no copied attribute and not listed as skipped.</summary>
    public static bool IsHandled(string attribute) => Handled.Contains(attribute ?? throw new ArgumentNullException(nameof(attribute)));

    /// <summary>Why a marked attribute is never copied, by its name (3); null when the name does not exclude it.</summary>
    public static UserCopySkipReason? ExcludedByName(string attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        if (Excluded.TryGetValue(attribute, out var reason))
        {
            return reason;
        }

        foreach (var (prefix, prefixReason) in ExcludedPrefixes)
        {
            if (attribute.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return prefixReason;
            }
        }

        return null;
    }

    /// <summary>
    /// Why a marked attribute is not copied to an account whose classes allow <paramref name="allowed"/>; null = it is copied.
    /// </summary>
    /// <param name="definition">The attribute (the caller has checked <see cref="AttributeDefinition.IsCopiedOnDuplicate"/>).</param>
    /// <param name="allowed">The attributes the classes of the new object allow (case-insensitive).</param>
    /// <param name="schema">The session's schema.</param>
    public static UserCopySkipReason? Judge(AttributeDefinition definition, IReadOnlySet<string> allowed, ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(allowed);
        ArgumentNullException.ThrowIfNull(schema);
        var name = definition.LdapName;
        if (ExcludedByName(name) is { } excluded)
        {
            return excluded;
        }

        if (SecretAttributes.IsSecret(name, schema))
        {
            return UserCopySkipReason.Secret;
        }

        if (definition.IsReadOnly)
        {
            return UserCopySkipReason.ReadOnly;
        }

        if (!allowed.Contains(name))
        {
            return UserCopySkipReason.NotAllowed;
        }

        return IsUnreadableBinary(definition, schema) ? UserCopySkipReason.Binary : null;
    }

    /// <summary>
    /// The attributes the schema marks that may be asked for from the template: not handled by an own rule, not secret or
    /// confidential (never requested), not a back link, not binary except <c>logonHours</c>. The ones <see cref="Judge"/>
    /// refuses are read as well, so that "not copied" can list those the template holds.
    /// </summary>
    public static IReadOnlyList<string> AttributesToRead(ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        return
        [
            .. schema.Attributes
                .Where(a => a.IsCopiedOnDuplicate && !IsHandled(a.LdapName) && !a.IsBackLink && !SecretAttributes.IsSecret(a.LdapName, schema)
                    && !IsUnreadableBinary(a, schema))
                .Select(a => a.LdapName)
                .Order(StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>
    /// Whether a group of the template is checked at the start. A privileged group (the catalogue of
    /// <see cref="PrivilegedAccess.PrivilegedGroupCatalog"/> or <c>adminCount = 1</c>) is not (docs/dev/p3-copy-user.md 10,
    /// question 1). This is the one place of that default.
    /// </summary>
    public static bool IsGroupSelectedByDefault(bool isPrivileged) => !isPrivileged;

    /// <summary>
    /// The UPN suffix of the copy: the template's when it is one of <paramref name="forestSuffixes"/>, else the naming
    /// profile's <paramref name="profileSuffix"/> when it is one of them, else the domain's DNS name (as the bulk creation
    /// wizard reads a profile of another forest).
    /// </summary>
    /// <param name="templateUpn">The template's <c>userPrincipalName</c>.</param>
    /// <param name="forestSuffixes">The forest's UPN suffixes and domain names.</param>
    /// <param name="profileSuffix">The naming profile's suffix.</param>
    /// <param name="domainDnsName">The window's domain.</param>
    /// <param name="missingProfileSuffix">The profile's suffix when it would have been taken but the forest does not have it.</param>
    public static string UpnSuffixFor(
        string? templateUpn, IEnumerable<string> forestSuffixes, string? profileSuffix, string domainDnsName,
        out string? missingProfileSuffix)
    {
        ArgumentNullException.ThrowIfNull(forestSuffixes);
        ArgumentNullException.ThrowIfNull(domainDnsName);
        missingProfileSuffix = null;
        var suffixes = forestSuffixes.ToList();
        string? Known(string suffix) => suffixes.FirstOrDefault(s => string.Equals(s, suffix, StringComparison.OrdinalIgnoreCase));
        if (templateUpn is not null && templateUpn.LastIndexOf('@') is var at and >= 0 && at < templateUpn.Length - 1
            && Known(templateUpn[(at + 1)..]) is { } own)
        {
            return own;
        }

        if (!string.IsNullOrWhiteSpace(profileSuffix))
        {
            if (Known(profileSuffix.Trim()) is { } wanted)
            {
                return wanted;
            }

            missingProfileSuffix = profileSuffix.Trim();
        }

        return domainDnsName;
    }

    private static bool IsUnreadableBinary(AttributeDefinition definition, ISchemaCatalog schema) =>
        !string.Equals(definition.LdapName, Attr.LogonHours, StringComparison.OrdinalIgnoreCase)
        && (definition.IsBinary || schema.IsBinary(definition.LdapName));

    private static FrozenDictionary<string, UserCopySkipReason> Table(params (UserCopySkipReason Reason, string[] Names)[] groups) =>
        groups.SelectMany(g => g.Names, (g, name) => KeyValuePair.Create(name, g.Reason)).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
}
