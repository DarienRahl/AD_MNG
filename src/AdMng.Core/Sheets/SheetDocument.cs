using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Model;
using AdMng.Core.Schema;

namespace AdMng.Core.Sheets;

/// <summary>
/// The sheet of the spreadsheet editor (docs/dev/p3-sheet-editor.md 5, 6, 8): the rows and attribute columns, per cell the
/// values read and the operator's edit, and every operation of the grid. Nothing here reads or writes the directory: the
/// only way out is <see cref="ToPlanRequest"/> (and <see cref="CopyText"/> for the clipboard). Cells are addressed by
/// <see cref="SheetCellRef"/>; every editing operation returns the cells it changed and is one undo step.
/// </summary>
/// <remarks>Not thread safe (it belongs to one window). It holds directory data, so <see cref="ToString"/> counts only.</remarks>
public sealed partial class SheetDocument
{
    /// <summary>The most undo steps kept.</summary>
    public const int MaxUndoSteps = 100;

    private readonly ISchemaCatalog _schema;
    private readonly List<string> _columns;
    private readonly List<Row> _rows;
    private readonly Dictionary<string, IReadOnlySet<string>> _allowed = new(StringComparer.OrdinalIgnoreCase);
    private readonly LinkedList<List<CellChange>> _undo = new();
    private readonly Stack<List<CellChange>> _redo = new();

    /// <param name="objects">The rows, in their order (what <see cref="SheetReader"/> gave); at most <see cref="SheetAttributes.MaxRows"/>.</param>
    /// <param name="columns">The attributes of the columns, each asked for in every object; at most <see cref="SheetAttributes.MaxColumns"/>.</param>
    /// <param name="schema">The session's schema.</param>
    /// <exception cref="ArgumentException">Too many rows or columns, an attribute that may not be a column or was not read, or an object twice.</exception>
    public SheetDocument(IEnumerable<SheetObject> objects, IEnumerable<string> columns, ISchemaCatalog schema)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(schema);
        _schema = schema;
        _columns = [];
        foreach (var column in columns)
        {
            var name = ColumnName(column);
            if (_columns.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"The column '{name}' is named twice.", nameof(columns));
            }

            _columns.Add(name);
        }

        if (_columns.Count > SheetAttributes.MaxColumns)
        {
            throw new ArgumentException($"A sheet has at most {SheetAttributes.MaxColumns} columns.", nameof(columns));
        }

        _rows = [];
        var ids = new HashSet<Guid>();
        foreach (var obj in objects)
        {
            ArgumentNullException.ThrowIfNull(obj, nameof(objects));
            if (!ids.Add(obj.ObjectGuid))
            {
                throw new ArgumentException("An object is in the sheet twice.", nameof(objects));
            }

            var row = new Row(obj, AllowedFor(obj));
            foreach (var column in _columns)
            {
                row.Cells.Add(new Cell(ReadValues(obj, column)));
            }

            _rows.Add(row);
        }

        if (_rows.Count > SheetAttributes.MaxRows)
        {
            throw new ArgumentException($"A sheet has at most {SheetAttributes.MaxRows} rows.", nameof(objects));
        }
    }

    public int RowCount => _rows.Count;

    public int ColumnCount => _columns.Count;

    /// <summary>The attributes of the columns (schema spelling), left to right.</summary>
    public IReadOnlyList<string> Columns => _columns;

    /// <summary>The identities of the rows, for <see cref="SheetReader.ReadAgainAsync"/>.</summary>
    public IReadOnlyList<Guid> ObjectGuids => [.. _rows.Select(r => r.Object.ObjectGuid)];

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    /// <summary>The object of a row as last read (identity and classes; values of the columns are asked per cell).</summary>
    public SheetObject Object(int row) => RowAt(row).Object;

    /// <summary>What a cell shows: the edit or the value read (several values joined); the name in the name column.</summary>
    public string Text(SheetCellRef at)
    {
        if (at.Column == SheetCellRef.NameColumn)
        {
            return RowAt(at.Row).Object.Name;
        }

        var cell = CellAt(at);
        return cell.Edited ? cell.Edit ?? string.Empty : Join(cell.Read);
    }

    /// <summary>The value as read, as text (several values joined; empty when there is none).</summary>
    public string ReadText(SheetCellRef at) =>
        at.Column == SheetCellRef.NameColumn ? RowAt(at.Row).Object.Name : Join(CellAt(at).Read);

    /// <summary>The value now; null when there is none (or the object holds several).</summary>
    public string? Value(SheetCellRef at) => at.Column == SheetCellRef.NameColumn ? RowAt(at.Row).Object.Name : CellAt(at).Value;

    /// <summary>The value read; null when there is none (or the object holds several).</summary>
    public string? ReadValue(SheetCellRef at) => at.Column == SheetCellRef.NameColumn ? RowAt(at.Row).Object.Name : CellAt(at).ReadValue;

    /// <summary>The marks of a cell.</summary>
    public SheetCellState State(SheetCellRef at)
    {
        var state = ReadOnlyReason(at) == SheetReadOnlyReason.None ? SheetCellState.None : SheetCellState.ReadOnly;
        if (at.Column == SheetCellRef.NameColumn)
        {
            return state;
        }

        var cell = CellAt(at);
        if (!cell.Edited)
        {
            return state;
        }

        state |= SheetCellState.Changed;
        if (cell.Conflict)
        {
            state |= SheetCellState.Conflict;
        }

        if (ProblemOf(at.Row, at.Column) is not null)
        {
            state |= SheetCellState.Invalid;
        }

        if (cell.Edit is { } value && Batch.Creation.CellText.IsScientificNotation(value))
        {
            state |= SheetCellState.Check;
        }

        return state;
    }

    /// <summary>Why the cell cannot be edited (<see cref="SheetReadOnlyReason.None"/> when it can).</summary>
    public SheetReadOnlyReason ReadOnlyReason(SheetCellRef at)
    {
        if (at.Column == SheetCellRef.NameColumn)
        {
            _ = RowAt(at.Row);
            return SheetReadOnlyReason.Name;
        }

        var row = RowAt(at.Row);
        var cell = CellAt(at);
        return cell.NotRead
            ? SheetReadOnlyReason.NotRead
            : SheetAttributes.ReadOnlyReason(row.Object.Kind, row.Allowed, _columns[at.Column], cell.Read);
    }

    /// <summary>The finding of an invalid changed cell (length, syntax, Boolean), for its tool tip; null when there is none.</summary>
    public ValidationIssue? Issue(SheetCellRef at)
    {
        if (at.Column == SheetCellRef.NameColumn)
        {
            return null;
        }

        _ = CellAt(at);
        return ProblemOf(at.Row, at.Column);
    }

    /// <summary>The marks of the whole sheet.</summary>
    public SheetCounts Counts()
    {
        int changed = 0, objects = 0, invalid = 0, conflicts = 0, check = 0;
        for (var row = 0; row < _rows.Count; row++)
        {
            var any = false;
            for (var column = 0; column < _columns.Count; column++)
            {
                var cell = _rows[row].Cells[column];
                if (!cell.Edited)
                {
                    continue;
                }

                any = true;
                changed++;
                if (cell.Conflict)
                {
                    conflicts++;
                }

                if (ProblemOf(row, column) is not null)
                {
                    invalid++;
                }

                if (cell.Edit is { } value && Batch.Creation.CellText.IsScientificNotation(value))
                {
                    check++;
                }
            }

            if (any)
            {
                objects++;
            }
        }

        return new SheetCounts(changed, objects, invalid, conflicts, check);
    }

    /// <summary>
    /// Adds a column on the right. <paramref name="objects"/> are the rows read again with the attribute
    /// (<see cref="SheetReader.ReadAgainAsync"/>); a row that is missing there gets read-only cells
    /// (<see cref="SheetReadOnlyReason.NotRead"/>). Edits and the undo history stay.
    /// </summary>
    /// <exception cref="ArgumentException">An attribute that may not be a column, or not asked for in the read.</exception>
    /// <exception cref="InvalidOperationException">The column is there already, or the sheet has the most columns.</exception>
    public void AddColumn(string attribute, IEnumerable<SheetObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var name = ColumnName(attribute);
        if (_columns.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The column '{name}' is in the sheet already.");
        }

        if (_columns.Count >= SheetAttributes.MaxColumns)
        {
            throw new InvalidOperationException($"A sheet has at most {SheetAttributes.MaxColumns} columns.");
        }

        var fresh = ById(objects);
        var cells = _rows.Select(row => fresh.TryGetValue(row.Object.ObjectGuid, out var obj)
            ? new Cell(ReadValues(obj, name))
            : new Cell([]) { NotRead = true }).ToArray();
        _columns.Add(name);
        for (var i = 0; i < _rows.Count; i++)
        {
            _rows[i].Cells.Add(cells[i]);
        }
    }

    /// <summary>Removes a column with its edits and clears the undo history (cell positions shift).</summary>
    public void RemoveColumn(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, _columns.Count);
        _columns.RemoveAt(column);
        foreach (var row in _rows)
        {
            row.Cells.RemoveAt(column);
        }

        ClearHistory();
    }

    /// <summary>
    /// Takes fresh values as the values read (the reload, design note 6): edits stay. A row whose object is missing leaves the
    /// sheet. A cell that is edited and whose value in the directory changed, and is not the edited value, is in conflict;
    /// one that now holds the edited value is clean. The undo history is cleared.
    /// </summary>
    /// <param name="objects">The rows read again with every column (<see cref="SheetReader.ReadAgainAsync"/>).</param>
    /// <returns>The number of rows that left the sheet.</returns>
    /// <exception cref="ArgumentException">An object was read without one of the columns.</exception>
    public int Rebase(IEnumerable<SheetObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var fresh = ById(objects);
        foreach (var row in _rows)
        {
            if (fresh.TryGetValue(row.Object.ObjectGuid, out var obj) && _columns.FirstOrDefault(c => !obj.WasRead(c)) is { } missing)
            {
                throw new ArgumentException($"The column '{missing}' was not read.", nameof(objects));
            }
        }

        var gone = 0;
        for (var index = _rows.Count - 1; index >= 0; index--)
        {
            var row = _rows[index];
            if (!fresh.TryGetValue(row.Object.ObjectGuid, out var obj))
            {
                _rows.RemoveAt(index);
                gone++;
                continue;
            }

            row.Object = obj;
            row.Allowed = AllowedFor(obj);
            for (var column = 0; column < _columns.Count; column++)
            {
                Rebase(row, row.Cells[column], _columns[column], obj.GetValues(_columns[column]));
            }
        }

        ClearHistory();
        return gone;
    }

    /// <summary>The changed cells as a plan request (design note 7); unchanged cells and objects are not in it.</summary>
    /// <param name="title">The title of the plan.</param>
    /// <exception cref="InvalidOperationException">A cell is in conflict: the operator has not decided yet.</exception>
    public SheetPlanRequest ToPlanRequest(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        var edits = new List<SheetObjectEdit>();
        for (var index = 0; index < _rows.Count; index++)
        {
            var row = _rows[index];
            var cells = new List<SheetCellEdit>();
            for (var column = 0; column < _columns.Count; column++)
            {
                var cell = row.Cells[column];
                if (!cell.Edited)
                {
                    continue;
                }

                if (cell.Conflict)
                {
                    throw new InvalidOperationException("A value changed in the directory waits for Keep my value or Revert.");
                }

                cells.Add(new SheetCellEdit(_columns[column], cell.ReadValue, cell.Edit));
            }

            if (cells.Count > 0)
            {
                edits.Add(new SheetObjectEdit(row.Object.ObjectGuid, row.Object.DistinguishedName, index + 1, cells));
            }
        }

        return new SheetPlanRequest(edits) { Title = title };
    }

    public override string ToString() => $"SheetDocument({RowCount} rows, {ColumnCount} columns)";

    private static string Join(IReadOnlyList<string> values) => values.Count == 1 ? values[0] : string.Join("; ", values);

    private static Dictionary<Guid, SheetObject> ById(IEnumerable<SheetObject> objects)
    {
        var result = new Dictionary<Guid, SheetObject>();
        foreach (var obj in objects)
        {
            result[obj.ObjectGuid] = obj;
        }

        return result;
    }

    private static IReadOnlyList<string> ReadValues(SheetObject obj, string column) =>
        obj.WasRead(column) ? obj.GetValues(column) : throw new ArgumentException($"The column '{column}' was not read.", nameof(obj));

    private string ColumnName(string? attribute) => SheetAttributes.IsColumn(attribute, _schema)
        ? _schema.FindAttribute(attribute!)!.LdapName
        : throw new ArgumentException($"The attribute '{attribute}' cannot be a column.", nameof(attribute));

    private IReadOnlySet<string> AllowedFor(SheetObject obj)
    {
        var key = string.Join('|', obj.ObjectClasses);
        if (!_allowed.TryGetValue(key, out var allowed))
        {
            _allowed[key] = allowed = SheetAttributes.AllowedBySchema(obj.ObjectClasses, _schema);
        }

        return allowed;
    }

    private void Rebase(Row row, Cell cell, string column, IReadOnlyList<string> read)
    {
        var changed = !cell.Read.SequenceEqual(read, StringComparer.Ordinal);
        cell.Read = read;
        cell.NotRead = false;
        if (!cell.Edited)
        {
            return;
        }

        if (read.Count == 0 ? cell.Edit is null : read.Count == 1 && string.Equals(read[0], cell.Edit, StringComparison.Ordinal))
        {
            cell.Set(CellValue.Clean);
        }
        else if (changed || SheetAttributes.ReadOnlyReason(row.Object.Kind, row.Allowed, column, read) != SheetReadOnlyReason.None)
        {
            cell.Conflict = true;
        }
    }

    private ValidationIssue? ProblemOf(int row, int column)
    {
        var cell = _rows[row].Cells[column];
        if (!cell.Edited || cell.Edit is not { } value || _schema.FindAttribute(_columns[column]) is not { } definition)
        {
            return null;
        }

        var limit = LengthLimit(row, column);
        if (string.Equals(definition.LdapName, Attr.SamAccountName, StringComparison.OrdinalIgnoreCase) && value.Length > limit)
        {
            return PlanValidation.Error(IssueCodes.TooLong,
                $"The value of '{definition.LdapName}' is {value.Length} characters long; the maximum is {limit}.", definition.LdapName);
        }

        return PlanValidation.ValidateValue(definition, value);
    }

    /// <summary>The attribute's length limit for the row (the schema's, or the SAM limit for <c>sAMAccountName</c>).</summary>
    private long LengthLimit(int row, int column)
    {
        var definition = _schema.FindAttribute(_columns[column]);
        var limit = definition?.RangeUpper ?? long.MaxValue;
        return string.Equals(_columns[column], Attr.SamAccountName, StringComparison.OrdinalIgnoreCase)
            ? Math.Min(limit, _rows[row].Object.Kind.MaxSamAccountNameLength())
            : limit;
    }

    private Row RowAt(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _rows.Count);
        return _rows[row];
    }

    private Cell CellAt(SheetCellRef at)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(at.Column, nameof(at));
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(at.Column, _columns.Count, nameof(at));
        return RowAt(at.Row).Cells[at.Column];
    }

    private void ClearHistory()
    {
        _undo.Clear();
        _redo.Clear();
    }

    /// <summary>The edit state of a cell: what undo and redo put back.</summary>
    private readonly record struct CellValue(bool Edited, string? Edit, bool Conflict)
    {
        public static CellValue Clean => default;

        /// <summary>Names no value (rule 1).</summary>
        public override string ToString() => $"CellValue(edited {Edited}, conflict {Conflict})";
    }

    private readonly record struct CellChange(SheetCellRef At, CellValue Before, CellValue After);

    private sealed class Row(SheetObject obj, IReadOnlySet<string> allowed)
    {
        public SheetObject Object { get; set; } = obj;

        public IReadOnlySet<string> Allowed { get; set; } = allowed;

        public List<Cell> Cells { get; } = [];
    }

    private sealed class Cell(IReadOnlyList<string> read)
    {
        public IReadOnlyList<string> Read { get; set; } = read;

        /// <summary>The operator changed the cell: <see cref="Edit"/> differs from the value read.</summary>
        public bool Edited { get; private set; }

        /// <summary>The edited value; null = clear the attribute.</summary>
        public string? Edit { get; private set; }

        public bool Conflict { get; set; }

        public bool NotRead { get; set; }

        public string? ReadValue => Read.Count == 1 ? Read[0] : null;

        public string? Value => Edited ? Edit : ReadValue;

        public CellValue State => new(Edited, Edit, Conflict);

        public void Set(CellValue value)
        {
            Edited = value.Edited;
            Edit = value.Edit;
            Conflict = value.Conflict;
        }
    }
}
