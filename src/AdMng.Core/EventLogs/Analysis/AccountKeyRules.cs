using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;

namespace AdMng.Core.EventLogs.Analysis;

/// <summary>
/// The encryption type flags of <c>msDS-SupportedEncryptionTypes</c> ([MS-KILE] 2.2.7). The other bits of the attribute
/// (FAST, claims, compound identity …) are no encryption types. <see cref="Aes256SessionKey"/> only asks for AES session
/// keys; it names no ticket type.
/// </summary>
[Flags]
public enum EncryptionTypes
{
    None = 0,
    DesCbcCrc = 0x1,
    DesCbcMd5 = 0x2,
    Rc4 = 0x4,
    Aes128 = 0x8,
    Aes256 = 0x10,
    Aes256SessionKey = 0x20,
}

/// <summary>Why an account may stop working when RC4 and DES are turned off; <see cref="None"/> = no reason seen.</summary>
[Flags]
public enum AccountKeyRisk
{
    None = 0,

    /// <summary><c>USE_DES_KEY_ONLY</c>.</summary>
    DesOnly = 1,

    /// <summary><c>msDS-SupportedEncryptionTypes</c> names ticket types, but neither AES one.</summary>
    NoAes = 2,

    /// <summary>The password was set before the domain could make AES keys, so it has probably none.</summary>
    OldPassword = 4,
}

/// <summary>What an account is, for the text of the accounts table.</summary>
public enum AccountKeyKind
{
    User,

    /// <summary>A (group) managed service account or a user with a service principal name.</summary>
    ServiceAccount,

    Computer,

    /// <summary>The domain's key distribution account (RID 502).</summary>
    Krbtgt,
}

/// <summary>
/// The pure rules on one account entry (design note e3-hardening-readiness.md 2.1). An unset attribute is never a reason:
/// what the DC then allows depends on its updates and settings, and nothing is guessed.
/// </summary>
public static class AccountKeyRules
{
    /// <summary>The bits that name a ticket type.</summary>
    public const EncryptionTypes TicketTypes =
        EncryptionTypes.DesCbcCrc | EncryptionTypes.DesCbcMd5 | EncryptionTypes.Rc4 | EncryptionTypes.Aes128 | EncryptionTypes.Aes256;

    /// <summary>The AES ticket types.</summary>
    public const EncryptionTypes AesTypes = EncryptionTypes.Aes128 | EncryptionTypes.Aes256;

    private const string GroupManagedServiceAccount = "msDS-GroupManagedServiceAccount";
    private const string ManagedServiceAccount = "msDS-ManagedServiceAccount";

    /// <summary>
    /// The encryption types set on the account (with the AES session key bit); null when the attribute is absent or names
    /// no ticket type, which counts as not set.
    /// </summary>
    public static EncryptionTypes? AllowedTypes(DirectoryObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.GetInt32(Attr.SupportedEncryptionTypes) is { } value && ((EncryptionTypes)value & TicketTypes) != 0
            ? (EncryptionTypes)value & (TicketTypes | EncryptionTypes.Aes256SessionKey)
            : null;
    }

    /// <summary>The reasons of the account.</summary>
    /// <param name="entry">The account with <c>userAccountControl</c>, <c>msDS-SupportedEncryptionTypes</c> and <c>pwdLastSet</c>.</param>
    /// <param name="aesSince">Since when the domain makes AES keys; null: the password age is not judged.</param>
    public static AccountKeyRisk Evaluate(DirectoryObject entry, DateTimeOffset? aesSince)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var risk = AccountKeyRisk.None;
        if (entry.GetInt32(Attr.UserAccountControl) is { } uac && ((UserAccountControl)uac).HasFlag(UserAccountControl.UseDesKeyOnly))
        {
            risk |= AccountKeyRisk.DesOnly;
        }

        if (AllowedTypes(entry) is { } types && (types & AesTypes) == 0)
        {
            risk |= AccountKeyRisk.NoAes;
        }

        // pwdLastSet 0 ("must change at next logon") reads as no time.
        if (aesSince is { } since && entry.GetFileTime(Attr.PwdLastSet) is { } set && set < since)
        {
            risk |= AccountKeyRisk.OldPassword;
        }

        return risk;
    }

    /// <summary>The kind of the account (<c>objectClass</c>, <c>servicePrincipalName</c>, <c>objectSid</c>).</summary>
    public static AccountKeyKind KindOf(DirectoryObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.ObjectSid is { } sid && sid.EndsWith("-502", StringComparison.Ordinal))
        {
            return AccountKeyKind.Krbtgt;
        }

        var classes = entry.GetStrings(Attr.ObjectClass);
        if (classes.Contains(GroupManagedServiceAccount, StringComparer.OrdinalIgnoreCase)
            || classes.Contains(ManagedServiceAccount, StringComparer.OrdinalIgnoreCase))
        {
            return AccountKeyKind.ServiceAccount;
        }

        if (classes.Contains(ObjectClasses.Computer, StringComparer.OrdinalIgnoreCase))
        {
            return AccountKeyKind.Computer;
        }

        return entry.GetStrings(Attr.ServicePrincipalName).Count > 0 ? AccountKeyKind.ServiceAccount : AccountKeyKind.User;
    }
}
