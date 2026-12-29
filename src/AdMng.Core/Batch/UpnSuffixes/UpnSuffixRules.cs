namespace AdMng.Core.Batch.UpnSuffixes;

/// <summary>What the suffix change does with one account (docs/dev/p3-wizards.md 4).</summary>
public enum UpnAccountState
{
    /// <summary>The suffix changes.</summary>
    WillChange,

    /// <summary>The built-in Administrator or an AdminSDHolder account: can change, not checked at the start.</summary>
    Protected,

    /// <summary>Two accounts of the list would get the same UPN: a conflict.</summary>
    Duplicate,

    /// <summary>No UPN, or one without a suffix: left unchanged.</summary>
    NoUpn,

    /// <summary>The current suffix is not one of the suffixes to change from: left unchanged.</summary>
    OtherSuffix,

    /// <summary>The account has the new suffix already.</summary>
    SameSuffix,

    /// <summary>The UPN is a service principal (<c>/</c> in the part before <c>@</c>): left unchanged.</summary>
    ServicePrincipal,

    /// <summary><c>krbtgt</c>: left unchanged.</summary>
    Krbtgt,
}

/// <summary>The result of the rule for one account. It holds a UPN, so <see cref="ToString"/> names the state only.</summary>
/// <param name="NewUpn">The UPN after the change; null when nothing is changed.</param>
/// <param name="State">What happens with the account.</param>
public sealed record UpnSuffixChange(string? NewUpn, UpnAccountState State)
{
    /// <summary>The account can be changed (it has a box; only <see cref="UpnAccountState.WillChange"/> starts checked).</summary>
    public bool CanChange => NewUpn is not null;

    public bool SelectedByDefault => State == UpnAccountState.WillChange;

    public override string ToString() => $"UPN suffix change: {State}";
}

/// <summary>
/// The rule of the UPN suffix change (docs/dev/p3-wizards.md 4): only the part after the last <c>@</c> changes. Pure; the
/// list and the change planner use the same rule.
/// </summary>
public static class UpnSuffixRules
{
    /// <summary>The suffix as typed, without surrounding spaces and a leading <c>@</c>.</summary>
    public static string Normalize(string? suffix) => (suffix ?? string.Empty).Trim().TrimStart('@').Trim();

    /// <summary>
    /// Whether <paramref name="suffix"/> (normalized) can be a UPN suffix: a DNS-like name of letters, digits, hyphens,
    /// underscores and single dots, not starting or ending with a dot.
    /// </summary>
    public static bool IsValidSuffix(string suffix)
    {
        ArgumentNullException.ThrowIfNull(suffix);
        return suffix.Length is > 0 and <= 253
            && suffix[0] != '.' && suffix[^1] != '.'
            && !suffix.Contains("..", StringComparison.Ordinal)
            && suffix.All(c => char.IsLetterOrDigit(c) || c is '-' or '.' or '_');
    }

    /// <summary>The part after the last <c>@</c>; null without one, or when the part before or after it is empty.</summary>
    public static string? SuffixOf(string? upn)
    {
        var at = upn?.LastIndexOf('@') ?? -1;
        return at > 0 && at < upn!.Length - 1 ? upn[(at + 1)..] : null;
    }

    /// <summary>
    /// The change of one UPN. <paramref name="samAccountName"/> tells <c>krbtgt</c> (and <c>krbtgt_&lt;n&gt;</c> of a read-only
    /// domain controller); the suffixes are compared without case. An empty <paramref name="fromSuffixes"/> is any suffix.
    /// </summary>
    public static UpnSuffixChange Change(string? upn, string? samAccountName, string newSuffix, IReadOnlyCollection<string> fromSuffixes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newSuffix);
        ArgumentNullException.ThrowIfNull(fromSuffixes);
        if (samAccountName is not null && (samAccountName.Equals("krbtgt", StringComparison.OrdinalIgnoreCase)
                || samAccountName.StartsWith("krbtgt_", StringComparison.OrdinalIgnoreCase)))
        {
            return new(null, UpnAccountState.Krbtgt);
        }

        if (SuffixOf(upn) is not { } suffix)
        {
            return new(null, UpnAccountState.NoUpn);
        }

        var at = upn!.LastIndexOf('@');
        var prefix = upn[..at];
        if (prefix.Contains('/', StringComparison.Ordinal))
        {
            return new(null, UpnAccountState.ServicePrincipal);
        }

        if (string.Equals(suffix, newSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return new(null, UpnAccountState.SameSuffix);
        }

        return fromSuffixes.Count > 0 && !fromSuffixes.Contains(suffix, StringComparer.OrdinalIgnoreCase)
            ? new(null, UpnAccountState.OtherSuffix)
            : new(prefix + "@" + newSuffix, UpnAccountState.WillChange);
    }

    /// <summary>The change of one account of the list: <see cref="Change"/> and the protected accounts.</summary>
    public static UpnSuffixChange Evaluate(UpnAccount account, string newSuffix, IReadOnlyCollection<string> fromSuffixes)
    {
        ArgumentNullException.ThrowIfNull(account);
        var change = Change(account.UserPrincipalName, account.SamAccountName, newSuffix, fromSuffixes);
        return change.State == UpnAccountState.WillChange && (account.IsBuiltInAdministrator || account.IsAdminProtected)
            ? change with { State = UpnAccountState.Protected }
            : change;
    }

    /// <summary>
    /// The changes of a list, in its order, with the duplicates: an account whose new UPN another account of the list would get
    /// as well, or already has, is <see cref="UpnAccountState.Duplicate"/>. Conflicts with the directory show in the plan.
    /// </summary>
    public static IReadOnlyList<UpnSuffixChange> EvaluateList(
        IReadOnlyList<UpnAccount> accounts, string newSuffix, IReadOnlyCollection<string> fromSuffixes)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        var changes = accounts.Select(a => Evaluate(a, newSuffix, fromSuffixes)).ToArray();
        var owners = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < changes.Length; i++)
        {
            // An account that keeps its UPN can block a new one only when it has the new suffix already.
            var after = changes[i].NewUpn ?? (changes[i].State == UpnAccountState.SameSuffix ? accounts[i].UserPrincipalName : null);
            if (after is not null)
            {
                owners[after] = owners.GetValueOrDefault(after) + 1;
            }
        }

        for (var i = 0; i < changes.Length; i++)
        {
            if (changes[i].NewUpn is { } upn && owners.GetValueOrDefault(upn) > 1)
            {
                changes[i] = changes[i] with { State = UpnAccountState.Duplicate };
            }
        }

        return changes;
    }
}
