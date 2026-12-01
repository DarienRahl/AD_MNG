using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;

namespace AdMng.Core.Batch;

/// <summary>
/// Default <see cref="IValueAssignmentPlanner"/> (design note docs/dev/phase3-card-assignment.md D13).
/// </summary>
/// <remarks>
/// <para>Objects are resolved by objectGUID with the batched lookup of the CSV planner (<c>ObjectKeyResolver</c>): an unknown
/// GUID is <see cref="IssueCodes.NotFound"/>, another kind than <see cref="ValueAssignmentRequest.Kinds"/> is
/// <see cref="IssueCodes.InvalidValue"/>, the same GUID again is <see cref="IssueCodes.DuplicateInBatch"/> on the later row.</para>
/// <para>Per object the current values V are read live. When V holds the value or one with a shared key
/// (<see cref="ValueAssignmentRequest.Uniqueness"/>, else an <see cref="ExactValueKeyer"/> of the attribute's matching rule),
/// a <see cref="ValueAssignmentKind.Rewrite"/> whose <see cref="ValueAssignment.RewriteOf"/> is in V swaps that value and
/// anything else is a no-op with <see cref="IssueCodes.AlreadyHolds"/> (its NoChange note is left out). Otherwise Replace
/// gives [value], Add gives V + [value] (<see cref="IssueCodes.SecondValue"/> when V is not empty), and a Rewrite whose
/// stored value is gone is <see cref="IssueCodes.Changed"/>. Every result is one <see cref="AttributeChangeKind.Replace"/>
/// of the whole set, which the executor sends as a compare-and-swap.</para>
/// <para>Values are written verbatim. <see cref="ValueRules"/> checks the assigned value, then the shared validation
/// (schema, single-valued, length, permissions) runs; an issue both report (same severity, code and attribute) is kept
/// once. <see cref="ValueAssignment.WarningCodes"/> become warnings without arguments.</para>
/// <para>Uniqueness (when a keyer is set and <see cref="PlanningOptions.CheckUniqueness"/> is on): one paged search of
/// <see cref="ValueAssignmentRequest.UniquenessScope"/> objects holding the attribute; a key shared with a stored value of
/// another object (by objectGUID) is <see cref="IssueCodes.InUse"/> – or <see cref="IssueCodes.InUseOtherFormat"/> when no
/// shared key has the same reading on both sides – with the holder's name and DN, the stored value (masked for a secret
/// attribute) and its reading; a key shared by two assignments is <see cref="IssueCodes.DuplicateInBatch"/>. Assignments
/// that write nothing are not counted.</para>
/// </remarks>
public sealed class ValueAssignmentPlanner : IValueAssignmentPlanner
{
    private readonly TimeProvider _timeProvider;

    public ValueAssignmentPlanner(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    /// <inheritdoc />
    public async Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        ValueAssignmentRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Assignments);
        if (!IsAttributeName(request.Attribute))
        {
            throw new ArgumentException($"'{request.Attribute}' is not a valid attribute name.", nameof(request));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var context = new PlanningContext(session, options ?? new PlanningOptions(), cancellationToken);
        var createdAt = _timeProvider.GetUtcNow();
        var definition = context.Schema.FindAttribute(request.Attribute);
        var target = new Target(
            definition?.LdapName ?? request.Attribute,
            definition,
            SecretAttributes.IsSecret(request.Attribute, context.Schema),
            request.Uniqueness ?? ExactValueKeyer.For(definition));
        var assignments = request.Assignments;
        var attributes = ChangePlanner.BaseAttributes
            .Append(target.Attribute)
            .Append(Attr.ObjectGuid)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var resolver = new ObjectKeyResolver(context, Attr.ObjectGuid, kind: null, searchBaseDn: null, attributes);
        await resolver.ResolveAsync(assignments.Select(a => a.ObjectGuid.ToString("D"))).ConfigureAwait(false);

        var drafts = new ObjectPlanDraft[assignments.Count];
        var resolved = new List<int>();
        var firstRows = new Dictionary<Guid, int>();
        for (var i = 0; i < assignments.Count; i++)
        {
            drafts[i] = CreateDraft(assignments[i], resolver, request.Kinds, firstRows, out var planned);
            if (planned)
            {
                resolved.Add(i);
            }
        }

        var completed = assignments.Count - resolved.Count;
        if (completed > 0)
        {
            progress?.Report(completed);
        }

        var writes = new bool[assignments.Count];
        var reportGate = new Lock();
        await Parallel.ForEachAsync(
            resolved,
            new ParallelOptions { MaxDegreeOfParallelism = context.MaxDegreeOfParallelism, CancellationToken = cancellationToken },
            async (index, _) =>
            {
                writes[index] = await PlanAssignmentAsync(context, target, drafts[index], assignments[index]).ConfigureAwait(false);

                // Counted and reported under one lock, so the reports of parallel workers arrive in order.
                lock (reportGate)
                {
                    progress?.Report(++completed);
                }
            }).ConfigureAwait(false);

        if (request.Uniqueness is { } keyer && context.Options.CheckUniqueness)
        {
            await CheckUniquenessAsync(context, request, target, keyer, drafts, writes).ConfigureAwait(false);
        }

        return new ChangePlan
        {
            Objects = drafts.Select(BuildObject).ToArray(),
            Title = request.Title,
            CreatedAt = createdAt,
            Server = session.Info.Server,
        };
    }

    private static bool IsAttributeName(string? attribute) =>
        attribute is { Length: > 0 } && char.IsAsciiLetter(attribute[0]) && attribute.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static ObjectPlanDraft CreateDraft(
        ValueAssignment assignment,
        ObjectKeyResolver resolver,
        IReadOnlyCollection<ObjectKind> kinds,
        Dictionary<Guid, int> firstRows,
        out bool planned)
    {
        planned = false;
        ObjectPlanDraft draft;
        var matches = resolver.GetMatches(assignment.ObjectGuid.ToString("D"));
        if (matches.Count == 0)
        {
            var name = DistinguishedName.TryParse(assignment.DistinguishedName, out var dn) && !dn.IsRoot ? dn.Name : assignment.DistinguishedName;
            draft = new ObjectPlanDraft(assignment.DistinguishedName, name, null, assignment.SourceRow);
            draft.Issues.Add(PlanValidation.Error(IssueCodes.NotFound, $"No object with objectGUID {assignment.ObjectGuid:D} was found."));
        }
        else
        {
            var current = matches[0];
            draft = new ObjectPlanDraft(current.DistinguishedName, ObjectPlanDraft.DisplayNameOf(current), current, assignment.SourceRow);
            if (!kinds.Contains(current.Kind))
            {
                draft.Issues.Add(PlanValidation.Error(IssueCodes.InvalidValue,
                    $"The object is of the kind {current.Kind}, not {string.Join(" or ", kinds)}."));
            }
            else if (firstRows.TryGetValue(assignment.ObjectGuid, out var firstRow))
            {
                draft.Issues.Add(PlanValidation.Error(IssueCodes.DuplicateInBatch, $"Row {firstRow} already refers to this object."));
            }
            else
            {
                firstRows[assignment.ObjectGuid] = assignment.SourceRow;
                planned = true;
            }
        }

        foreach (var code in assignment.WarningCodes)
        {
            draft.Issues.Add(PlanValidation.Warning(code, $"Marked by the source: {code}."));
        }

        return draft;
    }

    /// <summary>
    /// Plans one resolved assignment; true when it has a change, counted for <see cref="IssueCodes.DuplicateInBatch"/> and
    /// <see cref="IssueCodes.InUse"/> even when the change fails validation; false for "already holds" and <see cref="IssueCodes.Changed"/>.
    /// </summary>
    private static async Task<bool> PlanAssignmentAsync(PlanningContext context, Target target, ObjectPlanDraft draft, ValueAssignment assignment)
    {
        draft.Current = await context.CompleteRangedValuesAsync(draft.Current!).ConfigureAwait(false);
        if (draft.Current.IsProtectedByAdminSdHolder)
        {
            draft.Issues.Add(PlanValidation.Warning(IssueCodes.AdminSdHolder,
                "The object is protected by AdminSDHolder (adminCount=1); changes may require Domain Admin rights."));
        }

        var attribute = target.Attribute;
        var edit = draft.GetEdit(attribute, context.Schema);
        var stored = edit.Original;
        var value = assignment.Value;
        var keys = target.SelfKeyer.KeysOf(value).Select(k => k.Key).ToHashSet(StringComparer.Ordinal);
        var shared = stored.FirstOrDefault(v => target.SelfKeyer.KeysOf(v).Any(k => keys.Contains(k.Key)));
        if (assignment is { Kind: ValueAssignmentKind.Rewrite, RewriteOf: { } old } && stored.Contains(old, StringComparer.Ordinal))
        {
            if (string.Equals(old, value, StringComparison.Ordinal))
            {
                draft.Issues.Add(AlreadyHolds(target, old));
                return false;
            }

            edit.Replace(stored.Select(v => string.Equals(v, old, StringComparison.Ordinal) ? value : v));
        }
        else if (shared is not null)
        {
            draft.Issues.Add(AlreadyHolds(target, shared));
            return false;
        }
        else if (assignment.Kind == ValueAssignmentKind.Rewrite)
        {
            draft.AttributeIssues.Add(PlanValidation.Error(IssueCodes.Changed,
                $"The stored value of '{attribute}' that this value replaces changed since it was read - read the values again.", attribute));
            return false;
        }
        else if (assignment.Kind == ValueAssignmentKind.Add)
        {
            edit.Replace(stored.Append(value));
            if (stored.Count > 0)
            {
                draft.AttributeIssues.Add(PlanValidation.Warning(IssueCodes.SecondValue,
                    $"The value is added next to the {stored.Count} value(s) '{attribute}' already holds.", attribute));
            }
        }
        else
        {
            edit.Replace([value]);
        }

        if (target.Definition is { } definition && ValueRules.Validate(definition, value) is { IsValid: false } rule)
        {
            draft.AttributeIssues.Add(RuleIssue(rule, attribute));
        }

        draft.FinalizeAttributes();
        var permissions = await context.GetPermissionsAsync(draft.DistinguishedName).ConfigureAwait(false);
        await PlanValidation.ValidateAttributeChangesAsync(context, draft, permissions).ConfigureAwait(false);
        KeepFirstOfEach(draft.AttributeIssues);
        return draft.AttributeChanges.Count > 0;
    }

    private static ValidationIssue AlreadyHolds(Target target, string stored)
    {
        var shown = target.IsSecret ? SecretAttributes.Mask : stored;
        return PlanValidation.Info(IssueCodes.AlreadyHolds, $"'{target.Attribute}' already holds this value, stored as '{shown}'.", target.Attribute)
            with { Arguments = [shown] };
    }

    private static ValidationIssue RuleIssue(ValueRuleResult rule, string attribute) => rule.Error switch
    {
        ValueRuleError.TooLong => PlanValidation.Error(IssueCodes.TooLong,
            $"The value of '{attribute}' is {rule.Length} characters long; the maximum is {rule.Limit}.", attribute),
        ValueRuleError.TooShort => PlanValidation.Error(IssueCodes.TooShort,
            $"The value of '{attribute}' is {rule.Length} characters long; the minimum is {rule.Limit}.", attribute),
        ValueRuleError.Empty => PlanValidation.Error(IssueCodes.InvalidValue, $"Empty values are not allowed for '{attribute}'.", attribute),
        _ => PlanValidation.Error(IssueCodes.InvalidValue,
            $"'{attribute}' does not allow the character at position {rule.CharacterIndex + 1} of the value.", attribute),
    };

    /// <summary>Drops an issue a second check reported again (same severity, code and attribute): the first one is kept.</summary>
    private static void KeepFirstOfEach(List<ValidationIssue> issues)
    {
        var seen = new HashSet<(IssueSeverity, string, string?)>();
        issues.RemoveAll(i => !seen.Add((i.Severity, i.Code, i.Attribute?.ToUpperInvariant())));
    }

    private static async Task CheckUniquenessAsync(
        PlanningContext context,
        ValueAssignmentRequest request,
        Target target,
        IValueKeyer keyer,
        ObjectPlanDraft[] drafts,
        bool[] writes)
    {
        var attribute = target.Attribute;
        var claims = new Dictionary<string, List<Claim>>(StringComparer.Ordinal);
        for (var index = 0; index < drafts.Length; index++)
        {
            if (!writes[index])
            {
                continue;
            }

            var order = 0;
            foreach (var key in keyer.KeysOf(request.Assignments[index].Value))
            {
                if (!claims.TryGetValue(key.Key, out var claimants))
                {
                    claims[key.Key] = claimants = [];
                }

                claimants.Add(new Claim(index, key.Reading, order++));
            }
        }

        var duplicated = new HashSet<int>();
        foreach (var claimants in claims.Values)
        {
            var indexes = claimants.Select(c => c.Index).Distinct().ToList();
            if (indexes.Count < 2)
            {
                continue;
            }

            foreach (var index in indexes.Where(duplicated.Add))
            {
                drafts[index].AttributeIssues.Add(PlanValidation.Error(IssueCodes.DuplicateInBatch,
                    $"The value of '{attribute}' is assigned to {indexes.Count} objects in this batch.", attribute));
            }
        }

        if (claims.Count == 0)
        {
            return;
        }

        var holders = new Dictionary<(int Index, Guid Holder), Holding>();
        var search = new DirectorySearch
        {
            BaseDn = context.Session.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.And(request.UniquenessScope, LdapFilter.Present(attribute)),
            Attributes = [Attr.ObjectGuid, Attr.DisplayName, Attr.Cn, attribute],
        };
        await foreach (var found in context.Session.SearchAsync(search, context.CancellationToken).ConfigureAwait(false))
        {
            if (found.ObjectGuid is not { } guid)
            {
                continue;
            }

            foreach (var stored in found.GetStrings(attribute))
            {
                var storedOrder = 0;
                foreach (var key in keyer.KeysOf(stored))
                {
                    if (claims.TryGetValue(key.Key, out var claimants))
                    {
                        foreach (var claim in claimants.Where(c => request.Assignments[c.Index].ObjectGuid != guid))
                        {
                            var holding = new Holding(found, stored, key.Reading, string.Equals(claim.Reading, key.Reading, StringComparison.Ordinal),
                                claim.Order, storedOrder);
                            if (!holders.TryGetValue((claim.Index, guid), out var best) || holding.IsBetterThan(best))
                            {
                                holders[(claim.Index, guid)] = holding;
                            }
                        }
                    }

                    storedOrder++;
                }
            }
        }

        foreach (var ((index, _), holding) in holders)
        {
            var holder = holding.Holder;
            var name = holder.GetString(Attr.DisplayName) is { Length: > 0 } displayName ? displayName
                : holder.GetString(Attr.Cn) is { Length: > 0 } cn ? cn
                : holder.Name;
            var shown = target.IsSecret ? SecretAttributes.Mask : holding.Stored;
            var issue = holding.SameReading
                ? PlanValidation.Error(IssueCodes.InUse,
                    $"The value is already used by '{holder.DistinguishedName}' ('{attribute}', stored as '{shown}').", attribute)
                : PlanValidation.Error(IssueCodes.InUseOtherFormat,
                    $"The value matches '{holder.DistinguishedName}' in another format ('{attribute}', stored as '{shown}', read as {holding.Reading}).", attribute);
            drafts[index].AttributeIssues.Add(issue with { Arguments = [name, holder.DistinguishedName, shown, holding.Reading] });
        }
    }

    private static ObjectPlan BuildObject(ObjectPlanDraft draft)
    {
        var plan = draft.Build();
        return plan.Issues.Any(i => i.Code == IssueCodes.AlreadyHolds)
            ? plan with { Issues = [.. plan.Issues.Where(i => i.Code != IssueCodes.NoChange)] }
            : plan;
    }

    /// <summary>The attribute of the request and how its values are compared.</summary>
    private sealed record Target(string Attribute, AttributeDefinition? Definition, bool IsSecret, IValueKeyer SelfKeyer);

    /// <summary>One key of an assignment's value: the assignment, the key's reading and its place in the keyer's order.</summary>
    private sealed record Claim(int Index, string Reading, int Order);

    /// <summary>A stored value of another object that shares a key with an assignment.</summary>
    private sealed record Holding(DirectoryObject Holder, string Stored, string Reading, bool SameReading, int ClaimOrder, int StoredOrder)
    {
        /// <summary>The same reading on both sides first, then the most natural reading of the assigned value, then of the stored one.</summary>
        public bool IsBetterThan(Holding other) =>
            (SameReading, -ClaimOrder, -StoredOrder).CompareTo((other.SameReading, -other.ClaimOrder, -other.StoredOrder)) > 0;

        /// <summary>Names the reading only: the holder and the stored value are directory data (rule 1).</summary>
        public override string ToString() => $"Holding {{ Reading = {Reading} }}";
    }
}
