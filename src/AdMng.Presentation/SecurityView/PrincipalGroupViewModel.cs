using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.SecurityView;

/// <summary>
/// The entries of one principal (grouping by principal), with the highest risk among them. It holds directory values: memory
/// only, and <see cref="ToString"/> shows counts.
/// </summary>
public sealed class PrincipalGroupViewModel
{
    private PrincipalGroupViewModel(string sid, string name, IReadOnlyList<PermissionEntryRowViewModel> rows, ILocalizer localizer)
    {
        Sid = sid;
        Name = name;
        Rows = rows;
        RiskLevel = rows.Max(r => r.RiskLevel);
        RiskText = SecurityViewText.RiskLevel(localizer, RiskLevel);
        AllowCount = rows.Count(r => r.Qualifier == AceQualifier.Allow);
        DenyCount = rows.Count(r => r.Qualifier == AceQualifier.Deny);
        Summary = localizer.Format(L.SecurityView.GroupSummary, AllowCount, DenyCount);
        AccessibleName = string.Join(", ", new[] { Name, Summary, RiskText }.Where(p => p.Length > 0));
    }

    public string Sid { get; }

    public string Name { get; }

    /// <summary>The entries of the principal, in DACL order.</summary>
    public IReadOnlyList<PermissionEntryRowViewModel> Rows { get; }

    public PermissionRiskLevel RiskLevel { get; }

    /// <summary>The level of the highest mark, empty without one.</summary>
    public string RiskText { get; }

    public int AllowCount { get; }

    public int DenyCount { get; }

    /// <summary>"Allow: 3, deny: 1".</summary>
    public string Summary { get; }

    /// <summary>One of the entries is marked.</summary>
    public bool IsRisky => RiskLevel != PermissionRiskLevel.None;

    /// <summary>The kind of the pill of the highest mark.</summary>
    public StatusPillKind RiskKind => PermissionEntryRowViewModel.KindOf(RiskLevel);

    /// <summary>The name, the counts and the highest mark, for a screen reader (the name of the group's header).</summary>
    public string AccessibleName { get; }

    /// <summary>One group per SID, ordered by name.</summary>
    internal static IReadOnlyList<PrincipalGroupViewModel> Build(IEnumerable<PermissionEntryRowViewModel> rows, ILocalizer localizer)
    {
        var byName = StringComparer.Create(localizer.Culture, ignoreCase: true);
        return
        [
            .. rows.GroupBy(r => r.Sid, StringComparer.OrdinalIgnoreCase)
                .Select(g => new PrincipalGroupViewModel(g.Key, g.First().Principal, [.. g], localizer))
                .OrderBy(g => g.Name, byName)
                .ThenBy(g => g.Sid, StringComparer.Ordinal),
        ];
    }

    /// <summary>The number of entries only.</summary>
    public override string ToString() => $"{nameof(PrincipalGroupViewModel)} ({Rows.Count} entries)";
}
