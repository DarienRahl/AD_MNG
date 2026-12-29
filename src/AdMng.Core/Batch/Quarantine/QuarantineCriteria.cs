using AdMng.Core.Directory;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>What the inactive accounts wizard searches (docs/dev/p3-inactive-wizard.md 3, 4).</summary>
public sealed record QuarantineCriteria
{
    /// <summary><c>lastLogonTimestamp</c> is replicated only when it is 9–14 days old, so a shorter period would be wrong.</summary>
    public const int MinInactiveDays = 30;

    public const int MaxInactiveDays = 3650;

    public const int DefaultInactiveDays = 90;

    /// <summary>The domain or a container of it.</summary>
    public required string BaseDn { get; init; }

    /// <summary><see cref="SearchScope.Subtree"/>, or <see cref="SearchScope.OneLevel"/> without the OUs below.</summary>
    public SearchScope Scope { get; init; } = SearchScope.Subtree;

    /// <summary>User accounts (inetOrgPerson included).</summary>
    public bool Users { get; init; } = true;

    /// <summary>Computer accounts (without managed service accounts).</summary>
    public bool Computers { get; init; }

    /// <summary>Inactive for (days): no logon for that long, or never and created that long ago.</summary>
    public int InactiveDays { get; init; } = DefaultInactiveDays;

    /// <summary>Also accounts that are disabled already.</summary>
    public bool IncludeDisabled { get; init; }

    /// <summary>The quarantine OU: objects in it (and below) are not listed. Null = not chosen yet.</summary>
    public string? QuarantineContainerDn { get; init; }

    /// <summary>
    /// Only the accounts with these distinguished names (handed over from the account review); null = the whole scope. The
    /// search itself does not change: type, inactivity, enabled state, base and scope still apply, so a name that does not
    /// match is not listed. An empty list lists nothing.
    /// </summary>
    public IReadOnlyList<string>? OnlyDistinguishedNames { get; init; }

    /// <summary>LDAP page size.</summary>
    public int PageSize { get; init; } = 500;

    /// <summary>The criteria with the days and the page size brought into range.</summary>
    public QuarantineCriteria Normalized() => this with
    {
        InactiveDays = Math.Clamp(InactiveDays, MinInactiveDays, MaxInactiveDays),
        PageSize = Math.Clamp(PageSize, 1, 1000),
    };

    /// <summary>The choices only, no DNs (of a restriction to names, their number).</summary>
    public override string ToString() =>
        $"{nameof(QuarantineCriteria)} {{ Scope = {Scope}, Users = {Users}, Computers = {Computers}, InactiveDays = {InactiveDays}, IncludeDisabled = {IncludeDisabled}"
        + $"{(OnlyDistinguishedNames is { } only ? $", OnlyDistinguishedNames = {only.Count}" : string.Empty)} }}";
}
