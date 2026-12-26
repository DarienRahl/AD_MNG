namespace AdMng.Core.Helpdesk;

/// <summary>The settings of a password and lockout policy: the domain's or a fine-grained one (PSO).</summary>
public sealed record PasswordPolicy
{
    public required int MinimumLength { get; init; }

    public required int HistoryLength { get; init; }

    public required bool ComplexityRequired { get; init; }

    /// <summary>Passwords are stored with reversible encryption.</summary>
    public required bool ReversibleEncryption { get; init; }

    /// <summary>Zero: the password can be changed again at once.</summary>
    public required TimeSpan MinimumAge { get; init; }

    /// <summary>Null: passwords never expire.</summary>
    public required TimeSpan? MaximumAge { get; init; }

    /// <summary>Zero: accounts are never locked out.</summary>
    public required int LockoutThreshold { get; init; }

    /// <summary>Null: locked out until an administrator unlocks the account.</summary>
    public required TimeSpan? LockoutDuration { get; init; }

    public required TimeSpan LockoutObservationWindow { get; init; }
}

/// <summary>Where the resultant policy of a user comes from.</summary>
public enum PasswordPolicySource
{
    /// <summary>The domain policy.</summary>
    Domain,

    /// <summary>A fine-grained policy (PSO).</summary>
    FineGrained,

    /// <summary>A policy applies that cannot be read: never shown as the domain's.</summary>
    Unknown,
}

/// <summary>The policy that applies to one user (<c>msDS-ResultantPSO</c>, else the domain's).</summary>
public sealed record ResultantPasswordPolicy
{
    public required PasswordPolicySource Source { get; init; }

    /// <summary>Null with <see cref="PasswordPolicySource.Unknown"/>.</summary>
    public PasswordPolicy? Policy { get; init; }

    /// <summary>The PSO that applies, null for the domain policy.</summary>
    public string? PsoDn { get; init; }

    public string? PsoName { get; init; }

    public int? Precedence { get; init; }
}

/// <summary>One fine-grained password policy.</summary>
public sealed record FineGrainedPasswordPolicy
{
    public required string DistinguishedName { get; init; }

    public required string Name { get; init; }

    /// <summary>The lower number wins; null when not readable.</summary>
    public int? Precedence { get; init; }

    /// <summary>Null when the settings are not all readable.</summary>
    public PasswordPolicy? Policy { get; init; }

    /// <summary>The users and global groups it applies to (<c>msDS-PSOAppliesTo</c>, DNs).</summary>
    public IReadOnlyList<string> AppliesTo { get; init; } = [];
}
