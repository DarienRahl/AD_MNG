using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.MailAddresses;
using AdMng.Core.Sheets;

namespace AdMng.Core.Batch;

/// <summary>One changed cell of the sheet.</summary>
/// <param name="Attribute">The column's attribute.</param>
/// <param name="Expected">The value the sheet read; null = it had none.</param>
/// <param name="Value">The edited value; null = clear the attribute.</param>
public sealed record SheetCellEdit(string Attribute, string? Expected, string? Value)
{
    /// <summary>Names nothing: the values are directory data (rule 1).</summary>
    public override string ToString() => "SheetCellEdit()";
}

/// <summary>The changed cells of one object.</summary>
/// <param name="ObjectGuid">The object; a rename or move since it was read does not matter.</param>
/// <param name="DistinguishedName">The DN when it was read (shown when the object is not found).</param>
/// <param name="Row">The object's row in the sheet, 1-based like <see cref="ObjectPlan.SourceRow"/>.</param>
/// <param name="Cells">The changed cells, one per attribute.</param>
public sealed record SheetObjectEdit(Guid ObjectGuid, string DistinguishedName, int Row, IReadOnlyList<SheetCellEdit> Cells)
{
    /// <summary>Counts only (rule 1).</summary>
    public override string ToString() => $"SheetObjectEdit({Cells.Count} cells)";
}

/// <summary>The changed cells of the spreadsheet editor into a change plan (docs/dev/p3-sheet-editor.md 7).</summary>
/// <param name="Objects">The objects with changes, in row order.</param>
public sealed record SheetPlanRequest(IReadOnlyList<SheetObjectEdit> Objects)
{
    /// <summary>The plan's title (the rollback plan is titled "Rollback: " + it).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Counts only (rule 1).</summary>
    public override string ToString() => $"SheetPlanRequest({Objects.Count} objects)";
}

/// <summary>Plans the changed cells of the spreadsheet editor.</summary>
public interface ISheetPlanner
{
    /// <summary>
    /// Resolves every object by objectGUID and reads the changed attributes again. Each object gets one Modify step with a
    /// <see cref="AttributeChangeKind.Replace"/> or <see cref="AttributeChangeKind.Clear"/> per cell (compare-and-swap at
    /// execution). A value that differs from the one the sheet read and is not already the new one is an
    /// <see cref="IssueCodes.Changed"/> error, and the object is skipped. The progress callback receives the number of
    /// objects planned so far.
    /// </summary>
    /// <exception cref="ArgumentException">An attribute that may not be a column, or an attribute twice for one object.</exception>
    Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        SheetPlanRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken);
}

/// <summary>Default <see cref="ISheetPlanner"/>, built like <see cref="ValueAssignmentPlanner"/>.</summary>
/// <remarks>
/// Objects are resolved by objectGUID in batches: an unknown GUID is <see cref="IssueCodes.NotFound"/>, an object that is no
/// row kind (<see cref="SheetAttributes.IsRowKind"/>) <see cref="IssueCodes.InvalidValue"/>, the same GUID again
/// <see cref="IssueCodes.DuplicateInBatch"/>. A cell already holding the new value writes nothing. <c>sAMAccountName</c> of a
/// computer is <see cref="IssueCodes.ReadOnlyAttribute"/>. Then the shared checks run (schema, permissions, mandatory
/// attributes) and, with <see cref="PlanningOptions.CheckUniqueness"/>, the uniqueness of <c>sAMAccountName</c>,
/// <c>userPrincipalName</c> and <c>mail</c> in the domain. With <see cref="PlanningOptions.CheckMailAddresses"/> the address
/// checks of the change planner run too (docs/dev/p3-exchange-attributes.md 4); they cover <c>mail</c> then.
/// </remarks>
public sealed class SheetPlanner : ISheetPlanner
{
    private readonly TimeProvider _timeProvider;

    public SheetPlanner(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        SheetPlanRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Objects);
        var attributes = CheckColumns(session, request);
        cancellationToken.ThrowIfCancellationRequested();

        var context = new PlanningContext(session, options ?? new PlanningOptions(), cancellationToken);
        var createdAt = _timeProvider.GetUtcNow();
        var edits = request.Objects;
        var checkMail = context.Options.CheckMailAddresses;
        var read = ChangePlanner.BaseAttributes.Concat(attributes).Append(Attr.ObjectGuid);
        if (checkMail)
        {
            read = read.Concat(MailAddressRules.RecipientAttributes);
        }

        var resolver = new ObjectKeyResolver(
            context,
            Attr.ObjectGuid,
            kind: null,
            searchBaseDn: null,
            [.. read.Distinct(StringComparer.OrdinalIgnoreCase)]);
        await resolver.ResolveAsync(edits.Select(e => e.ObjectGuid.ToString("D"))).ConfigureAwait(false);

        var drafts = new ObjectPlanDraft[edits.Count];
        var resolved = new List<int>();
        var firstRows = new Dictionary<Guid, int>();
        for (var i = 0; i < edits.Count; i++)
        {
            drafts[i] = CreateDraft(edits[i], resolver, firstRows, out var planned);
            if (planned)
            {
                resolved.Add(i);
            }
        }

        var completed = edits.Count - resolved.Count;
        if (completed > 0)
        {
            progress?.Report(completed);
        }

        var reportGate = new Lock();
        await Parallel.ForEachAsync(
            resolved,
            new ParallelOptions { MaxDegreeOfParallelism = context.MaxDegreeOfParallelism, CancellationToken = cancellationToken },
            async (index, _) =>
            {
                await PlanObjectAsync(context, drafts[index], edits[index]).ConfigureAwait(false);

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

        return new ChangePlan
        {
            Objects = drafts.Select(d => d.Build()).ToArray(),
            Title = request.Title,
            CreatedAt = createdAt,
            Server = session.Info.Server,
        };
    }

    /// <summary>The attributes of the request (schema spelling), each one a column; refused before anything is read.</summary>
    private static List<string> CheckColumns(IDirectorySession session, SheetPlanRequest request)
    {
        var attributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var edit in request.Objects)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cell in edit.Cells)
            {
                if (!SheetAttributes.IsColumn(cell.Attribute, session.Schema))
                {
                    throw new ArgumentException($"The attribute '{cell.Attribute}' cannot be a column.", nameof(request));
                }

                if (!seen.Add(cell.Attribute))
                {
                    throw new ArgumentException($"The attribute '{cell.Attribute}' is edited twice for one object.", nameof(request));
                }

                attributes.Add(session.Schema.FindAttribute(cell.Attribute)!.LdapName);
            }
        }

        return [.. attributes];
    }

    private static ObjectPlanDraft CreateDraft(
        SheetObjectEdit edit,
        ObjectKeyResolver resolver,
        Dictionary<Guid, int> firstRows,
        out bool planned)
    {
        planned = false;
        var matches = resolver.GetMatches(edit.ObjectGuid.ToString("D"));
        ObjectPlanDraft draft;
        if (matches.Count == 0)
        {
            var name = DistinguishedName.TryParse(edit.DistinguishedName, out var dn) && !dn.IsRoot ? dn.Name : edit.DistinguishedName;
            draft = new ObjectPlanDraft(edit.DistinguishedName, name, null, edit.Row);
            draft.Issues.Add(PlanValidation.Error(IssueCodes.NotFound, $"No object with objectGUID {edit.ObjectGuid:D} was found."));
            return draft;
        }

        var current = matches[0];
        draft = new ObjectPlanDraft(current.DistinguishedName, ObjectPlanDraft.DisplayNameOf(current), current, edit.Row);
        if (!SheetAttributes.IsRowKind(current.Kind))
        {
            draft.Issues.Add(PlanValidation.Error(IssueCodes.InvalidValue, $"The object is of the kind {current.Kind}, which the sheet does not edit."));
        }
        else if (firstRows.TryGetValue(edit.ObjectGuid, out var firstRow))
        {
            draft.Issues.Add(PlanValidation.Error(IssueCodes.DuplicateInBatch, $"Row {firstRow} already refers to this object."));
        }
        else
        {
            firstRows[edit.ObjectGuid] = edit.Row;
            planned = true;
        }

        return draft;
    }

    private static async Task PlanObjectAsync(PlanningContext context, ObjectPlanDraft draft, SheetObjectEdit edit)
    {
        draft.Current = await context.CompleteRangedValuesAsync(draft.Current!).ConfigureAwait(false);
        if (draft.Current.IsProtectedByAdminSdHolder)
        {
            draft.Issues.Add(PlanValidation.Warning(IssueCodes.AdminSdHolder,
                "The object is protected by AdminSDHolder (adminCount=1); changes may require Domain Admin rights."));
        }

        foreach (var cell in edit.Cells)
        {
            PlanCell(context, draft, cell);
        }

        draft.FinalizeAttributes();
        var permissions = await context.GetPermissionsAsync(draft.DistinguishedName).ConfigureAwait(false);
        await PlanValidation.ValidateAttributeChangesAsync(context, draft, permissions).ConfigureAwait(false);
    }

    private static void PlanCell(PlanningContext context, ObjectPlanDraft draft, SheetCellEdit cell)
    {
        var attribute = context.Schema.FindAttribute(cell.Attribute)!.LdapName;
        if (string.Equals(attribute, Attr.SamAccountName, StringComparison.OrdinalIgnoreCase)
            && SheetAttributes.IsComputerAccount(draft.Kind))
        {
            draft.AttributeIssues.Add(PlanValidation.Error(IssueCodes.ReadOnlyAttribute,
                $"'{attribute}' of a computer account is not changed from the sheet.", attribute));
            return;
        }

        var change = draft.GetEdit(attribute, context.Schema);
        var value = cell.Value is null ? null : PlanValidation.NormalizeValue(context.Schema, attribute, cell.Value);
        if (Holds(change.Original, value))
        {
            return;
        }

        if (!Holds(change.Original, cell.Expected))
        {
            draft.AttributeIssues.Add(PlanValidation.Error(IssueCodes.Changed,
                $"'{attribute}' changed since it was read - reload the sheet.", attribute));
            return;
        }

        change.Replace(value is null ? [] : [value]);
    }

    /// <summary>The attribute holds exactly this value (null: no value), compared character by character.</summary>
    private static bool Holds(IReadOnlyList<string> values, string? value) =>
        value is null ? values.Count == 0 : values.Count == 1 && string.Equals(values[0], value, StringComparison.Ordinal);
}
