namespace AdMng.Presentation.Wizards;

/// <summary>
/// How the inactive accounts wizard is opened (docs/dev/p3-inactive-wizard.md 9): for the domain, or for one container of it
/// (the tree's context menu). The DN lives only here and in the window.
/// </summary>
public sealed record InactiveAccountsStart(string? ContainerDn = null)
{
    /// <summary>The domain or a container; no DN.</summary>
    public override string ToString() => $"InactiveAccountsStart({(ContainerDn is null ? "domain" : "container")})";
}
