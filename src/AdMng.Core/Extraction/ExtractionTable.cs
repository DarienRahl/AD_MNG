using System.Globalization;
using AdMng.Core.Formatting;

namespace AdMng.Core.Extraction;

/// <summary>One row of an extraction: the object it comes from and the cells (key first). It holds directory values.</summary>
public sealed class ExtractionRow
{
    public ExtractionRow(string distinguishedName, IReadOnlyList<string> cells)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        ArgumentNullException.ThrowIfNull(cells);
        DistinguishedName = distinguishedName;
        Cells = cells;
    }

    public string DistinguishedName { get; }

    public IReadOnlyList<string> Cells { get; }

    public override string ToString() => $"ExtractionRow({Cells.Count} cells)";
}

/// <summary>The counters of an extraction.</summary>
/// <param name="Objects">The objects read.</param>
/// <param name="Rows">The rows of the table.</param>
/// <param name="WithoutValue">Objects skipped because all their value columns were empty.</param>
/// <param name="Repeated">Rows skipped because an earlier row had the same cells (ignoring case).</param>
public sealed record ExtractionCounts(int Objects, int Rows, int WithoutValue, int Repeated);

/// <summary>
/// The rows of an extraction, ready to be formatted (<see cref="ExtractionText"/>). It holds directory values, so
/// <see cref="ToString"/> prints counts only.
/// </summary>
public sealed class ExtractionTable
{
    internal ExtractionTable(
        ExtractionKeyColumn keyColumn,
        IReadOnlyList<ExtractionColumn> columns,
        IReadOnlyList<ExtractionRow> rows,
        ExtractionCounts counts)
    {
        KeyColumn = keyColumn;
        Columns = columns;
        Rows = rows;
        Counts = counts;
        LdapNames = keyColumn switch
        {
            ExtractionKeyColumn.DistinguishedName => [ActiveDirectory.Attr.DistinguishedName, .. columns.Select(c => c.LdapName)],
            ExtractionKeyColumn.SamAccountName => [ActiveDirectory.Attr.SamAccountName, .. columns.Select(c => c.LdapName)],
            _ => [.. columns.Select(c => c.LdapName)],
        };
    }

    public ExtractionKeyColumn KeyColumn { get; }

    /// <summary>The value columns (the key column is not among them).</summary>
    public IReadOnlyList<ExtractionColumn> Columns { get; }

    public IReadOnlyList<ExtractionRow> Rows { get; }

    public ExtractionCounts Counts { get; }

    /// <summary>The LDAP names of the cells (key first): the headers of a CSV file.</summary>
    public IReadOnlyList<string> LdapNames { get; }

    /// <summary>One value column and no key: the lists (semicolon, lines, comma, own separator) can be written.</summary>
    public bool IsSingleColumn => Columns.Count == 1 && KeyColumn == ExtractionKeyColumn.None;

    public override string ToString() => $"ExtractionTable({Counts.Objects} objects, {Counts.Rows} rows)";
}

/// <summary>Builds the table of an extraction from the objects read: changing the key column or a multi-value mode needs no new read.</summary>
public static class ExtractionTableBuilder
{
    /// <summary>Between the values of a <see cref="MultivalueMode.Joined"/> cell.</summary>
    public const string JoinSeparator = AttributeFormatter.ValueSeparator;

    /// <summary>
    /// One row per object, or one per value of the <see cref="MultivalueMode.EachValue"/> column. Rows whose value columns are
    /// all empty (the key does not count) and rows equal in all cells to an earlier one (ignoring case) are skipped and
    /// counted. The rows are sorted by the first value column with <paramref name="culture"/> unless the order of the
    /// objects is kept.
    /// </summary>
    /// <param name="objects">The objects read for these columns.</param>
    /// <param name="columns">The columns of the request (the multi-value modes may differ).</param>
    /// <param name="keyColumn">The key column, the first one of the output.</param>
    /// <param name="culture">Regional culture of the sort.</param>
    /// <param name="keepOrder">The order of the objects is that of the result (a selection).</param>
    /// <exception cref="ArgumentException">No column, more than one <see cref="MultivalueMode.EachValue"/> column, or an object with other columns.</exception>
    public static ExtractionTable Build(
        IReadOnlyList<ExtractedObject> objects,
        IReadOnlyList<ExtractionColumn> columns,
        ExtractionKeyColumn keyColumn,
        CultureInfo culture,
        bool keepOrder = false)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(culture);
        if (columns.Count == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(columns));
        }

        var each = columns.Select((c, i) => (c.Multivalue, Index: i)).Where(c => c.Multivalue == MultivalueMode.EachValue).ToList();
        if (each.Count > 1)
        {
            throw new ArgumentException("Only one column can have one row per value.", nameof(columns));
        }

        var expanded = each.Count == 1 ? each[0].Index : -1;
        var offset = keyColumn == ExtractionKeyColumn.None ? 0 : 1;
        var rows = new List<ExtractionRow>(objects.Count);
        var seen = new HashSet<IReadOnlyList<string>>(CellsComparer.Instance);
        var withoutValue = 0;
        var repeated = 0;
        foreach (var obj in objects)
        {
            if (obj.Values.Count != columns.Count)
            {
                throw new ArgumentException("The objects were read with other columns.", nameof(objects));
            }

            var values = expanded < 0 ? [] : Present(obj.Values[expanded]);
            var key = keyColumn switch
            {
                ExtractionKeyColumn.DistinguishedName => obj.DistinguishedName,
                ExtractionKeyColumn.SamAccountName => obj.SamAccountName?.Trim() ?? string.Empty,
                _ => string.Empty,
            };
            for (var i = 0; i < Math.Max(1, values.Count); i++)
            {
                var cells = new string[offset + columns.Count];
                if (offset == 1)
                {
                    cells[0] = key;
                }

                var hasValue = false;
                for (var c = 0; c < columns.Count; c++)
                {
                    var cell = c != expanded ? string.Join(JoinSeparator, Present(obj.Values[c]))
                        : values.Count > 0 ? values[i]
                        : string.Empty;
                    cells[offset + c] = cell;
                    hasValue |= cell.Length > 0;
                }

                if (!hasValue)
                {
                    withoutValue++;
                }
                else if (!seen.Add(cells))
                {
                    repeated++;
                }
                else
                {
                    rows.Add(new ExtractionRow(obj.DistinguishedName, cells));
                }
            }
        }

        if (!keepOrder)
        {
            // OrderBy is stable: rows with the same first value keep the order of the read.
            rows = [.. rows.OrderBy(r => r.Cells[offset], StringComparer.Create(culture, ignoreCase: true))];
        }

        return new ExtractionTable(keyColumn, [.. columns], rows, new ExtractionCounts(objects.Count, rows.Count, withoutValue, repeated));
    }

    private static List<string> Present(IReadOnlyList<string> values) => [.. values.Where(v => !string.IsNullOrWhiteSpace(v))];

    /// <summary>Rows are equal when all their cells are, ignoring case.</summary>
    private sealed class CellsComparer : IEqualityComparer<IReadOnlyList<string>>
    {
        public static CellsComparer Instance { get; } = new();

        public bool Equals(IReadOnlyList<string>? x, IReadOnlyList<string>? y) =>
            ReferenceEquals(x, y) || (x is not null && y is not null && x.SequenceEqual(y, StringComparer.OrdinalIgnoreCase));

        public int GetHashCode(IReadOnlyList<string> obj)
        {
            var hash = new HashCode();
            foreach (var cell in obj)
            {
                hash.Add(cell, StringComparer.OrdinalIgnoreCase);
            }

            return hash.ToHashCode();
        }
    }
}
