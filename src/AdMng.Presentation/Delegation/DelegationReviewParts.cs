using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Delegation;

/// <summary>The allow or deny filter of the review. An owner row is neither.</summary>
public enum DelegationAccessFilter
{
    All,
    Allow,
    Deny,
}

/// <summary>A choice of the allow or deny filter.</summary>
public sealed record DelegationAccessChoice(DelegationAccessFilter Value, string Text);

/// <summary>
/// A choice of the principal filter (null SID: all of them). It holds a directory name: memory only, and
/// <see cref="ToString"/> shows none.
/// </summary>
public sealed record DelegationPrincipalChoice(string? Sid, string Name)
{
    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(DelegationPrincipalChoice);
}

/// <summary>Something the review says about what it shows. Memory only, and <see cref="ToString"/> shows the kind.</summary>
public sealed record DelegationNote(string Text, bool IsWarning)
{
    /// <summary>The kind only.</summary>
    public override string ToString() => $"{nameof(DelegationNote)} ({(IsWarning ? "warning" : "note")})";
}

/// <summary>
/// The rows of one principal (grouping by principal). It holds directory values: memory only, and <see cref="ToString"/>
/// shows a count.
/// </summary>
public sealed class DelegationPrincipalGroup
{
    private DelegationPrincipalGroup(string sid, string name, IReadOnlyList<DelegationEntryRowViewModel> rows, ILocalizer localizer)
    {
        Sid = sid;
        Name = name;
        Rows = rows;
        Summary = localizer.Format(L.Delegation.GroupSummary, rows.Count);
        AccessibleName = string.Join(", ", name, Summary);
    }

    public string Sid { get; }

    public string Name { get; }

    /// <summary>The rows of the principal, in the order of the list.</summary>
    public IReadOnlyList<DelegationEntryRowViewModel> Rows { get; }

    /// <summary>"Entries: 3".</summary>
    public string Summary { get; }

    /// <summary>The name and the count, for a screen reader (the name of the group's header).</summary>
    public string AccessibleName { get; }

    /// <summary>The group is open. The header of the list sets it; the groups built next keep it.</summary>
    public bool IsExpanded { get; set; } = true;

    /// <summary>One group per SID, ordered by name; a group closed in <paramref name="previous"/> stays closed.</summary>
    internal static IReadOnlyList<DelegationPrincipalGroup> Build(
        IEnumerable<DelegationEntryRowViewModel> rows, ILocalizer localizer, IEnumerable<DelegationPrincipalGroup> previous)
    {
        var byName = StringComparer.Create(localizer.Culture, ignoreCase: true);
        var closed = previous.Where(g => !g.IsExpanded).Select(g => g.Sid).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return
        [
            .. rows.GroupBy(r => r.Sid, StringComparer.OrdinalIgnoreCase)
                .Select(g => new DelegationPrincipalGroup(g.Key, g.First().Principal, [.. g], localizer) { IsExpanded = !closed.Contains(g.Key) })
                .OrderBy(g => g.Name, byName)
                .ThenBy(g => g.Sid, StringComparer.Ordinal),
        ];
    }

    /// <summary>The number of rows only.</summary>
    public override string ToString() => $"{nameof(DelegationPrincipalGroup)} ({Rows.Count} rows)";
}
