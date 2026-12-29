namespace AdMng.Core.Batch.Quarantine;

/// <summary>Why a listed account is not checked by default (docs/dev/p3-inactive-wizard.md 4).</summary>
[Flags]
public enum QuarantineReasons
{
    None = 0,

    /// <summary><c>adminCount = 1</c> or a member of a protected group.</summary>
    Privileged = 1,

    /// <summary>Protected from accidental deletion.</summary>
    Protected = 2,

    /// <summary>The protection from deletion could not be read.</summary>
    ProtectionUnreadable = 4,

    /// <summary>
    /// The newest known logon is within the period: the exact one of the domain controllers, or a newer
    /// <c>lastLogonTimestamp</c> that the second read found.
    /// </summary>
    RecentLogon = 8,

    /// <summary>The description holds a quarantine note already.</summary>
    AlreadyNoted = 16,

    /// <summary>A user with a service principal name or "password never expires", or a cluster computer object.</summary>
    ServiceAccount = 32,

    /// <summary>Created within the last M days.</summary>
    RecentlyCreated = 64,

    /// <summary>The password was changed within the period: the account is probably used.</summary>
    RecentPasswordChange = 128,
}

/// <summary>Why the wizard never offers an account: it is not listed (docs/dev/p3-inactive-wizard.md 4).</summary>
public enum QuarantineExclusion
{
    /// <summary>The account can be listed.</summary>
    None,

    /// <summary>The account the session is bound as.</summary>
    OwnAccount,

    /// <summary>A critical system object (<c>isCriticalSystemObject</c>).</summary>
    CriticalSystemObject,

    /// <summary>The built-in Administrator or Guest, <c>krbtgt</c> or a <c>krbtgt_*</c> of a read-only DC.</summary>
    BuiltinAccount,

    /// <summary>A domain controller account (writable or read-only).</summary>
    DomainController,

    /// <summary>A managed service account.</summary>
    ManagedServiceAccount,

    /// <summary>A trust account.</summary>
    TrustAccount,

    /// <summary>The computer account of Microsoft Entra Seamless single sign-on (<c>AZUREADSSOACC</c>).</summary>
    SingleSignOnAccount,
}

/// <summary>What the second read before the plan found for a listed account.</summary>
public enum QuarantineChange
{
    /// <summary>Nothing that matters changed.</summary>
    None,

    /// <summary>The object is not at its DN any more (deleted or moved), or another object is there now.</summary>
    Gone,

    /// <summary>A newer logon than the list showed.</summary>
    NewerLogon,

    /// <summary>A reason the list did not show.</summary>
    NewReason,
}

/// <summary>The parameters of the reasons and the exclusions the operator can switch off. Not saved.</summary>
public sealed record QuarantineRuleOptions
{
    public const int DefaultRecentlyCreatedDays = 180;

    /// <summary>Inactive for (days), also "password changed in the last N days".</summary>
    public int InactiveDays { get; init; } = QuarantineCriteria.DefaultInactiveDays;

    /// <summary>"Created in the last M days".</summary>
    public int RecentlyCreatedDays { get; init; } = DefaultRecentlyCreatedDays;

    public bool ExcludeServiceAccounts { get; init; } = true;

    public bool ExcludeRecentlyCreated { get; init; } = true;

    public bool ExcludeRecentPasswordChange { get; init; } = true;
}
