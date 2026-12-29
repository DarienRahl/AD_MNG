using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>
/// The rules of the inactive accounts wizard (docs/dev/p3-inactive-wizard.md 4): which accounts are never offered, why a
/// listed one is not checked by default, what counts as inactive and what changed between two reads. Pure.
/// </summary>
public static class QuarantineRules
{
    private const string ClusterServiceClass = "MSClusterVirtualServer/";
    private const string SingleSignOnAccountName = "AZUREADSSOACC$";
    private const string SingleSignOnSpnHost = "/autologon.microsoftazuread-sso.com";

    private const QuarantineReasons AlwaysUnchecked = QuarantineReasons.Privileged | QuarantineReasons.Protected
        | QuarantineReasons.ProtectionUnreadable | QuarantineReasons.RecentLogon | QuarantineReasons.AlreadyNoted;

    /// <summary>
    /// The inactivity rule of the account review (U2): the newest known logon is at least <paramref name="days"/> days old,
    /// or there never was one and the account was created at least that long ago.
    /// </summary>
    public static bool IsInactive(QuarantineAccount account, int days)
    {
        ArgumentNullException.ThrowIfNull(account);
        return account.LastLogon is { } logon
            ? account.Status.Now - logon >= TimeSpan.FromDays(days)
            : account.Status.DaysSinceCreated >= days;
    }

    /// <summary>Why the account is not listed at all; <see cref="QuarantineExclusion.None"/> when it can be.</summary>
    public static QuarantineExclusion ExclusionOf(QuarantineAccount account, SessionInfo info)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(info);
        if (IsSignedIn(account, info))
        {
            return QuarantineExclusion.OwnAccount;
        }

        var rid = AdConvert.GetRid(account.ObjectSid);
        if (rid is WellKnownRids.Administrator or WellKnownRids.Guest or WellKnownRids.Krbtgt || IsKrbtgt(account.SamAccountName))
        {
            return QuarantineExclusion.BuiltinAccount;
        }

        if (account.IsCriticalSystemObject)
        {
            return QuarantineExclusion.CriticalSystemObject;
        }

        if (IsSingleSignOnAccount(account))
        {
            return QuarantineExclusion.SingleSignOnAccount;
        }

        var control = account.Control;
        if ((control & (UserAccountControl.ServerTrustAccount | UserAccountControl.PartialSecretsAccount)) != 0
            || (account.Kind == ObjectKind.Computer
                && account.PrimaryGroupId is WellKnownRids.DomainControllers or WellKnownRids.ReadOnlyDomainControllers))
        {
            return QuarantineExclusion.DomainController;
        }

        if ((control & UserAccountControl.InterdomainTrustAccount) != 0)
        {
            return QuarantineExclusion.TrustAccount;
        }

        return account.Kind is ObjectKind.ManagedServiceAccount or ObjectKind.GroupManagedServiceAccount
            ? QuarantineExclusion.ManagedServiceAccount
            : QuarantineExclusion.None;
    }

    /// <summary>Every reason of the account, whatever the switches say.</summary>
    public static QuarantineReasons ReasonsOf(QuarantineAccount account, QuarantineRuleOptions options)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(options);
        var reasons = QuarantineReasons.None;
        if (account.IsPrivileged)
        {
            reasons |= QuarantineReasons.Privileged;
        }

        reasons |= account.Protection switch
        {
            QuarantineProtection.Protected => QuarantineReasons.Protected,
            QuarantineProtection.Unreadable => QuarantineReasons.ProtectionUnreadable,
            _ => QuarantineReasons.None,
        };

        if (account.LastLogon is { } logon && account.Status.Now - logon < TimeSpan.FromDays(options.InactiveDays))
        {
            reasons |= QuarantineReasons.RecentLogon;
        }

        if (QuarantineNote.NewestDate(account.Descriptions) is not null)
        {
            reasons |= QuarantineReasons.AlreadyNoted;
        }

        if (IsServiceAccount(account))
        {
            reasons |= QuarantineReasons.ServiceAccount;
        }

        if (account.Status.DaysSinceCreated < options.RecentlyCreatedDays)
        {
            reasons |= QuarantineReasons.RecentlyCreated;
        }

        if (account.Status.PasswordAgeDays < options.InactiveDays)
        {
            reasons |= QuarantineReasons.RecentPasswordChange;
        }

        return reasons;
    }

    /// <summary>
    /// A user (inetOrgPerson included) with a service principal name or "password never expires", or a computer object of a
    /// failover cluster (<c>MSClusterVirtualServer</c>), which signs in without a logon being recorded.
    /// </summary>
    public static bool IsServiceAccount(QuarantineAccount account)
    {
        ArgumentNullException.ThrowIfNull(account);
        return account.Kind == ObjectKind.Computer
            ? account.ServicePrincipalNames.Any(s => s.StartsWith(ClusterServiceClass, StringComparison.OrdinalIgnoreCase))
            : account.ServicePrincipalNames.Count > 0 || account.Status.HasPasswordNeverExpiresFlag;
    }

    /// <summary>
    /// Checked by default ("Select suggested"): no reason that counts. A privileged or protected account never is; the
    /// switchable reasons count while their switch is on.
    /// </summary>
    public static bool IsSuggested(QuarantineReasons reasons, QuarantineRuleOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var counting = AlwaysUnchecked;
        if (options.ExcludeServiceAccounts)
        {
            counting |= QuarantineReasons.ServiceAccount;
        }

        if (options.ExcludeRecentlyCreated)
        {
            counting |= QuarantineReasons.RecentlyCreated;
        }

        if (options.ExcludeRecentPasswordChange)
        {
            counting |= QuarantineReasons.RecentPasswordChange;
        }

        return (reasons & counting) == QuarantineReasons.None;
    }

    /// <summary>
    /// What changed since <paramref name="listed"/> was read: <paramref name="fresh"/> is the same object read again (null =
    /// not found). The exact logon of the listed row counts for the fresh one too (it is not read again).
    /// </summary>
    public static QuarantineChange Compare(QuarantineAccount listed, QuarantineAccount? fresh, QuarantineRuleOptions options)
    {
        ArgumentNullException.ThrowIfNull(listed);
        ArgumentNullException.ThrowIfNull(options);
        if (fresh is null || !string.Equals(fresh.ObjectSid, listed.ObjectSid, StringComparison.OrdinalIgnoreCase))
        {
            return QuarantineChange.Gone;
        }

        if (fresh.Status.LastLogon is { } now && (listed.Status.LastLogon is not { } before || now > before))
        {
            return QuarantineChange.NewerLogon;
        }

        if (listed.HasExactLastLogon && !fresh.HasExactLastLogon)
        {
            fresh = fresh.WithExactLastLogon(listed.ExactLastLogon);
        }

        return (ReasonsOf(fresh, options) & ~ReasonsOf(listed, options)) != QuarantineReasons.None
            ? QuarantineChange.NewReason
            : QuarantineChange.None;
    }

    /// <summary>The account the session is bound as: by its DN, else by the bound identity.</summary>
    private static bool IsSignedIn(QuarantineAccount account, SessionInfo info)
    {
        if (!string.IsNullOrEmpty(info.BoundUserDn))
        {
            return DistinguishedName.AreEqual(info.BoundUserDn, account.DistinguishedName);
        }

        // "DOMAIN\logon" or a user principal name, when the DN of the account was not resolved.
        var identity = info.BoundIdentity;
        var slash = identity.IndexOf('\\', StringComparison.Ordinal);
        return slash >= 0
            ? identity.AsSpan(0, slash).Equals(info.DomainNetBiosName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(account.SamAccountName, identity[(slash + 1)..], StringComparison.OrdinalIgnoreCase)
            : string.Equals(account.UserPrincipalName, identity, StringComparison.OrdinalIgnoreCase)
                || string.Equals(account.SamAccountName, identity, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The computer account that Microsoft Entra Connect creates for Seamless single sign-on. No computer signs in with it,
    /// so it looks inactive, but disabling or moving it breaks single sign-on.
    /// </summary>
    private static bool IsSingleSignOnAccount(QuarantineAccount account) =>
        string.Equals(account.SamAccountName, SingleSignOnAccountName, StringComparison.OrdinalIgnoreCase)
        || account.ServicePrincipalNames.Any(s => s.EndsWith(SingleSignOnSpnHost, StringComparison.OrdinalIgnoreCase));

    /// <summary><c>krbtgt</c> and the <c>krbtgt_*</c> accounts of read-only domain controllers.</summary>
    private static bool IsKrbtgt(string? samAccountName) =>
        samAccountName is not null
        && (samAccountName.Equals("krbtgt", StringComparison.OrdinalIgnoreCase)
            || samAccountName.StartsWith("krbtgt_", StringComparison.OrdinalIgnoreCase));
}
