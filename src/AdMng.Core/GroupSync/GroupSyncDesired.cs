using AdMng.Core.PasteList;

namespace AdMng.Core.GroupSync;

/// <summary>
/// One row of the list, as the window shows it after the lookup. It holds directory values, so <see cref="ToString"/> names the
/// status and counts only.
/// </summary>
/// <param name="Status">What became of the entry; null when it was not checked (no result).</param>
/// <param name="Checked">The objects the row stands for: the one of a found row, the candidates the operator checked of an ambiguous one.</param>
/// <param name="Candidates">All candidates shown for the row (at most <see cref="ListLookup.MaxCandidates"/>).</param>
public sealed record GroupSyncListRow(ListLookupStatus? Status, IReadOnlyList<BasketItem> Checked, IReadOnlyList<BasketItem> Candidates)
{
    public override string ToString() =>
        $"GroupSyncListRow({Status?.ToString() ?? "not checked"}, {Checked.Count} of {Candidates.Count} checked)";
}

/// <summary>
/// What the source of the wanted members did not give: counts of the entries that were not resolved and of the parts of the
/// input that were left out (docs/dev/p3-group-sync.md 3). Removing members needs an acknowledgement when there is any.
/// </summary>
public sealed record GroupSyncGaps
{
    /// <summary>Nothing is missing.</summary>
    public static GroupSyncGaps None { get; } = new();

    /// <summary>Ambiguous entries with nothing checked.</summary>
    public int Ambiguous { get; init; }

    public int NotFound { get; init; }

    public int NotValid { get; init; }

    public int OtherDomain { get; init; }

    public int NotChecked { get; init; }

    /// <summary><see cref="ListEntries.DroppedEntries"/>.</summary>
    public int DroppedEntries { get; init; }

    /// <summary><see cref="ListEntries.DroppedRows"/>.</summary>
    public int DroppedRows { get; init; }

    /// <summary><see cref="ListEntries.DroppedColumns"/>.</summary>
    public int DroppedColumns { get; init; }

    /// <summary><see cref="ListEntries.CutCells"/>.</summary>
    public int CutCells { get; init; }

    /// <summary><see cref="ListEntries.ErrorCells"/>.</summary>
    public int ErrorCells { get; init; }

    /// <summary><see cref="ListEntries.HiddenRows"/>.</summary>
    public int HiddenRows { get; init; }

    /// <summary><see cref="ListEntries.OtherSheets"/>.</summary>
    public int OtherSheets { get; init; }

    /// <summary>Entries without an object.</summary>
    public int Unresolved => Ambiguous + NotFound + NotValid + OtherDomain + NotChecked;

    /// <summary>Parts of the input that were not read.</summary>
    public int LeftOut => DroppedEntries + DroppedRows + DroppedColumns + CutCells + ErrorCells + HiddenRows + OtherSheets;

    public bool Any => Unresolved > 0 || LeftOut > 0;
}

/// <summary>
/// The wanted members of a group, from a list or from a query. It holds directory values, so <see cref="ToString"/> counts only.
/// </summary>
public sealed class GroupSyncDesired
{
    private GroupSyncDesired(IReadOnlyList<BasketItem> wanted, IReadOnlyList<BasketItem> undecided, GroupSyncGaps gaps, bool isComplete)
    {
        Wanted = wanted;
        Undecided = undecided;
        Gaps = gaps;
        IsComplete = isComplete;
    }

    /// <summary>The objects that should be members, each once.</summary>
    public IReadOnlyList<BasketItem> Wanted { get; }

    /// <summary>Candidates of ambiguous entries with nothing checked: they are never removed.</summary>
    public IReadOnlyList<BasketItem> Undecided { get; }

    public GroupSyncGaps Gaps { get; }

    /// <summary>The source was read to the end. An incomplete source never removes anything.</summary>
    public bool IsComplete { get; }

    /// <summary>The wanted members of a list that was looked up (docs/dev/p3-group-sync.md 3).</summary>
    /// <param name="rows">One row per entry of <paramref name="entries"/>.</param>
    /// <param name="entries">The list as it was read, with what was left out of it.</param>
    /// <param name="lookupCompleted">The lookup ran and ran to the end (not stopped, not failed).</param>
    public static GroupSyncDesired FromList(IReadOnlyList<GroupSyncListRow> rows, ListEntries entries, bool lookupCompleted)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(entries);
        var wanted = new List<BasketItem>();
        var undecided = new List<BasketItem>();
        int ambiguous = 0, notFound = 0, notValid = 0, otherDomain = 0, notChecked = 0;
        foreach (var row in rows)
        {
            ArgumentNullException.ThrowIfNull(row, nameof(rows));
            switch (row.Status)
            {
                case ListLookupStatus.Found when row.Checked.Count + row.Candidates.Count > 0:
                    wanted.AddRange(row.Checked.Count > 0 ? row.Checked : row.Candidates);
                    break;
                case ListLookupStatus.Ambiguous when row.Checked.Count > 0:
                    wanted.AddRange(row.Checked);
                    break;
                case ListLookupStatus.Ambiguous:
                    ambiguous++;
                    undecided.AddRange(row.Candidates);
                    break;
                case ListLookupStatus.NotFound:
                    notFound++;
                    break;
                case ListLookupStatus.NotValid:
                    notValid++;
                    break;
                case ListLookupStatus.OtherDomain:
                    otherDomain++;
                    break;
                default:
                    notChecked++;
                    break;
            }
        }

        var gaps = new GroupSyncGaps
        {
            Ambiguous = ambiguous,
            NotFound = notFound,
            NotValid = notValid,
            OtherDomain = otherDomain,
            NotChecked = notChecked,
            DroppedEntries = entries.DroppedEntries,
            DroppedRows = entries.DroppedRows,
            DroppedColumns = entries.DroppedColumns,
            CutCells = entries.CutCells,
            ErrorCells = entries.ErrorCells,
            HiddenRows = entries.HiddenRows,
            OtherSheets = entries.OtherSheets,
        };
        var distinct = Distinct(wanted);
        var chosen = distinct.Select(w => w.Id).ToHashSet();

        // A row without its entry (or the reverse) means the rows are not the lookup of this list.
        return new GroupSyncDesired(
            distinct,
            [.. Distinct(undecided).Where(u => !chosen.Contains(u.Id))],
            gaps,
            lookupCompleted && rows.Count == entries.Entries.Count);
    }

    /// <summary>
    /// The wanted members of a query that was read to the end (a stopped or failed read gives no result,
    /// <see cref="GroupSyncReader.ReadQueryAsync"/>).
    /// </summary>
    public static GroupSyncDesired FromQuery(IReadOnlyList<BasketItem> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        return new GroupSyncDesired(Distinct(objects), [], GroupSyncGaps.None, isComplete: true);
    }

    public override string ToString() => $"GroupSyncDesired({Wanted.Count} wanted, {Undecided.Count} undecided, complete={IsComplete})";

    private static List<BasketItem> Distinct(IEnumerable<BasketItem> items) => [.. items.DistinctBy(i => i.Id)];
}
