using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;

namespace AdMng.Core.Batch;

/// <summary>
/// Default <see cref="ICsvImportPlanner"/>. Keys are resolved with batched OR-filter searches (at most
/// <see cref="LookupBatchSize"/> keys per request; objectGUID keys as binary filters, distinguishedName keys by
/// direct reads), then the attribute changes of every resolved row go through the same validation as
/// <see cref="ChangePlanner"/> (schema, permissions, uniqueness, and the userAccountControl guard: a row cannot disable
/// the built-in Administrator, krbtgt or a domain controller account, nor change the account type bits).
/// </summary>
/// <remarks>
/// Cell values are trimmed, and the apostrophe that CSV formula protection puts in front of values such as
/// <c>+48 22 123</c> is removed (<see cref="CsvCodec.RemoveFormulaProtection"/>). Cells of multi-valued attributes are split on <see cref="CsvImportMapping.MultiValueSeparator"/>
/// and replace all values. Two rows resolving to the same object are reported as <see cref="IssueCodes.DuplicateInBatch"/>
/// on the later row. With <see cref="PlanningOptions.CheckMailAddresses"/> the address checks of the change planner run too
/// (docs/dev/p3-exchange-attributes.md 4); they cover <c>mail</c> then. The progress callback of <see cref="PlanAsync"/>
/// receives the number of rows planned so far.
/// </remarks>
public sealed class CsvImportPlanner : ICsvImportPlanner
{
    /// <summary>Maximum number of keys per lookup request.</summary>
    public const int LookupBatchSize = PlanValidation.LookupBatchSize;

    private readonly TimeProvider _timeProvider;

    public CsvImportPlanner(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        CsvTable table,
        CsvImportMapping mapping,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(mapping);
        var columns = ResolveColumns(table, mapping, out var keyIndex);
        var context = new PlanningContext(session, options ?? new PlanningOptions(), cancellationToken);
        var createdAt = _timeProvider.GetUtcNow();
        var checkMail = context.Options.CheckMailAddresses;
        var attributes = ChangePlanner.BaseAttributes
            .Concat(columns.Select(c => c.Attribute))
            .Append(mapping.KeyAttribute)
            .Append(Attr.ObjectGuid)
            .Concat(checkMail ? MailAddressRules.RecipientAttributes : [])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var keys = new string[table.Rows.Count];
        for (var row = 0; row < keys.Length; row++)
        {
            keys[row] = CellValue(table, row, keyIndex);
        }

        var resolver = new ObjectKeyResolver(context, mapping.KeyAttribute, mapping.Kind, mapping.SearchBaseDn, attributes);
        await resolver.ResolveAsync(keys.Where(k => k.Length > 0)).ConfigureAwait(false);

        var drafts = new ObjectPlanDraft[keys.Length];
        var resolved = new List<(int Row, DirectoryObject Object)>();
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var row = 0; row < keys.Length; row++)
        {
            var draft = CreateDraft(row, keys[row], mapping, resolver, seen, out var current);
            drafts[row] = draft;
            if (current is not null && !draft.HasErrors)
            {
                resolved.Add((row, current));
            }
        }

        var completed = keys.Length - resolved.Count;
        if (completed > 0)
        {
            progress?.Report(completed);
        }

        var reportGate = new Lock();
        await Parallel.ForEachAsync(
            resolved,
            new ParallelOptions { MaxDegreeOfParallelism = context.MaxDegreeOfParallelism, CancellationToken = cancellationToken },
            async (item, _) =>
            {
                await PlanRowAsync(context, table, mapping, columns, drafts[item.Row], item.Row).ConfigureAwait(false);

                // Counted and reported under one lock, so the reports of parallel workers arrive in order.
                lock (reportGate)
                {
                    progress?.Report(++completed);
                }
            }).ConfigureAwait(false);

        if (context.Options.CheckUniqueness)
        {
            await PlanValidation.ValidateUniquenessAsync(context, drafts, includeMail: !checkMail).ConfigureAwait(false);
        }

        if (checkMail)
        {
            await ChangePlanner.CheckMailAsync(context, drafts).ConfigureAwait(false);
        }

        await RareTabValidation.ValidateAsync(context, drafts).ConfigureAwait(false);

        return new ChangePlan
        {
            Objects = drafts.Select(d => d.Build()).ToArray(),
            Title = "CSV import",
            CreatedAt = createdAt,
            Server = session.Info.Server,
        };
    }

    private static List<ColumnMapping> ResolveColumns(CsvTable table, CsvImportMapping mapping, out int keyIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mapping.KeyColumn);
        ArgumentException.ThrowIfNullOrWhiteSpace(mapping.KeyAttribute);
        ArgumentNullException.ThrowIfNull(mapping.Columns);
        keyIndex = table.IndexOf(mapping.KeyColumn);
        if (keyIndex < 0)
        {
            throw new ArgumentException($"The key column '{mapping.KeyColumn}' is not present in the CSV file.", nameof(mapping));
        }

        if (!IsAttributeName(mapping.KeyAttribute))
        {
            throw new ArgumentException($"'{mapping.KeyAttribute}' is not a valid attribute name.", nameof(mapping));
        }

        var columns = new List<ColumnMapping>();
        foreach (var (column, attribute) in mapping.Columns)
        {
            var index = table.IndexOf(column);
            if (index < 0)
            {
                throw new ArgumentException($"The column '{column}' is not present in the CSV file.", nameof(mapping));
            }

            if (!IsAttributeName(attribute))
            {
                throw new ArgumentException($"'{attribute}' (column '{column}') is not a valid attribute name.", nameof(mapping));
            }

            if (columns.Any(c => string.Equals(c.Attribute, attribute, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException($"The attribute '{attribute}' is mapped from more than one column.", nameof(mapping));
            }

            columns.Add(new ColumnMapping(index, column, attribute));
        }

        return columns;
    }

    private static bool IsAttributeName(string attribute) =>
        attribute.Length > 0 && char.IsAsciiLetter(attribute[0]) && attribute.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static ObjectPlanDraft CreateDraft(
        int row,
        string key,
        CsvImportMapping mapping,
        ObjectKeyResolver resolver,
        Dictionary<string, int> seen,
        out DirectoryObject? current)
    {
        current = null;
        var sourceRow = row + 1;
        if (key.Length == 0)
        {
            var empty = new ObjectPlanDraft(string.Empty, $"#{sourceRow}", null, sourceRow);
            empty.Issues.Add(PlanValidation.Error(IssueCodes.InvalidValue, $"The key column '{mapping.KeyColumn}' is empty."));
            return empty;
        }

        if (resolver.GetError(key) is { } keyError)
        {
            var invalid = new ObjectPlanDraft(string.Empty, key, null, sourceRow);
            invalid.Issues.Add(keyError);
            return invalid;
        }

        var matches = resolver.GetMatches(key);
        if (matches.Count == 0)
        {
            var missing = new ObjectPlanDraft(string.Empty, key, null, sourceRow);
            missing.Issues.Add(PlanValidation.Error(IssueCodes.NotFound, $"No object with {mapping.KeyAttribute} '{key}' was found."));
            return missing;
        }

        if (matches.Count > 1)
        {
            var ambiguous = new ObjectPlanDraft(string.Empty, key, null, sourceRow);
            var sample = string.Join("; ", matches.Take(5).Select(m => m.DistinguishedName));
            ambiguous.Issues.Add(PlanValidation.Error(IssueCodes.Ambiguous,
                $"{matches.Count} objects have {mapping.KeyAttribute} '{key}': {sample}{(matches.Count > 5 ? "; ..." : string.Empty)}"));
            return ambiguous;
        }

        current = matches[0];
        var draft = new ObjectPlanDraft(current.DistinguishedName, ObjectPlanDraft.DisplayNameOf(current), current, sourceRow);
        var dnKey = PlanningContext.Key(current.DistinguishedName);
        if (seen.TryGetValue(dnKey, out var firstRow))
        {
            draft.Issues.Add(PlanValidation.Error(IssueCodes.DuplicateInBatch, $"Row {firstRow} already refers to this object."));
        }
        else
        {
            seen[dnKey] = sourceRow;
        }

        return draft;
    }

    private static async Task PlanRowAsync(
        PlanningContext context,
        CsvTable table,
        CsvImportMapping mapping,
        IReadOnlyList<ColumnMapping> columns,
        ObjectPlanDraft draft,
        int row)
    {
        draft.Current = await context.CompleteRangedValuesAsync(draft.Current!).ConfigureAwait(false);
        if (draft.Current.IsProtectedByAdminSdHolder)
        {
            draft.Issues.Add(PlanValidation.Warning(IssueCodes.AdminSdHolder,
                "The object is protected by AdminSDHolder (adminCount=1); changes may require Domain Admin rights."));
        }

        foreach (var column in columns)
        {
            var cell = CellValue(table, row, column.Index);
            var edit = draft.GetEdit(column.Attribute, context.Schema);
            if (cell.Length == 0)
            {
                if (mapping.EmptyCells == EmptyCellBehavior.Clear)
                {
                    edit.Replace([]);
                }

                continue;
            }

            var definition = context.Schema.FindAttribute(column.Attribute);
            IEnumerable<string> values = definition is { IsSingleValued: false } && mapping.MultiValueSeparator.Length > 0
                ? cell.Split(mapping.MultiValueSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                : [cell];
            edit.Replace(values.Select(v => PlanValidation.NormalizeValue(context.Schema, column.Attribute, v)));
        }

        draft.FinalizeAttributes();
        var permissions = await context.GetPermissionsAsync(draft.DistinguishedName).ConfigureAwait(false);
        await PlanValidation.ValidateAttributeChangesAsync(context, draft, permissions).ConfigureAwait(false);
    }

    private static string CellValue(CsvTable table, int row, int column) =>
        CsvCodec.RemoveFormulaProtection(table.Cell(row, column).Trim());

    private sealed record ColumnMapping(int Index, string Column, string Attribute);
}
