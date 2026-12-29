namespace AdMng.Presentation.Wizards;

/// <summary>
/// How the inactive accounts wizard is opened (docs/dev/p3-inactive-wizard.md 9): for the domain, for one container of it
/// (the tree's context menu) or for accounts handed over from the account review (docs/dev/p3-daily-small.md 4). The DNs
/// live only here and in the window; they are never saved.
/// </summary>
public sealed record InactiveAccountsStart(string? ContainerDn = null)
{
    /// <summary>
    /// The accounts handed over from the account review; null = none. The wizard then lists only them - reading them again
    /// and judging them by its own rules - in the whole domain and among users.
    /// </summary>
    public IReadOnlyList<string>? AccountDns { get; init; }

    /// <summary>"Also already disabled accounts" starts on (the handed accounts come from the disabled list).</summary>
    public bool IncludeDisabled { get; init; }

    /// <summary>The domain, a container or the number of accounts; no DN.</summary>
    public override string ToString() => AccountDns is { } accounts
        ? $"InactiveAccountsStart({accounts.Count} accounts)"
        : $"InactiveAccountsStart({(ContainerDn is null ? "domain" : "container")})";
}
