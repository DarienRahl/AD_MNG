using AdMng.Core.Ldap;
using AdMng.Core.Templates;

namespace AdMng.Core.Batch.Pending;

/// <summary>
/// The object <paramref name="Dependent"/> needs an object that the plan deletes, moves or renames
/// (<paramref name="Blocker"/>): their objectGUIDs.
/// </summary>
public readonly record struct PendingConflict(Guid Dependent, Guid Blocker);

/// <summary>
/// The conflicts between the objects of a pending plan (docs/dev/r2-powershell-writes.md 5.2). Pure: nothing is read, only the
/// distinguished names of the targets and the operations are compared. An object that the plan deletes, moves or renames must
/// not be needed by another object of the plan: not as an ancestor, not as a group of a membership change, not as a move target
/// or an ancestor of it, and not as a value that names it (a DN written to an attribute such as <c>manager</c>).
/// </summary>
public static class PendingConflicts
{
    /// <summary>Every (dependent, blocker) pair, each once.</summary>
    public static IReadOnlyList<PendingConflict> Find(IReadOnlyList<PendingChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var blockers = new Dictionary<DistinguishedName, Guid>();
        foreach (var change in changes)
        {
            if (change.Operations.Any(IsDisruptive) && DistinguishedName.TryParse(change.Target.DistinguishedName, out var dn))
            {
                blockers[dn] = change.Target.ObjectGuid;
            }
        }

        var conflicts = new List<PendingConflict>();
        if (blockers.Count == 0)
        {
            return conflicts;
        }

        var reported = new HashSet<PendingConflict>();
        foreach (var change in changes)
        {
            var self = change.Target.ObjectGuid;
            foreach (var needed in Needed(change))
            {
                if (blockers.TryGetValue(needed, out var blocker) && blocker != self && reported.Add(new PendingConflict(self, blocker)))
                {
                    conflicts.Add(new PendingConflict(self, blocker));
                }
            }
        }

        return conflicts;
    }

    private static bool IsDisruptive(BatchOperation operation) => operation is DeleteOperation or MoveOperation or RenameOperation;

    /// <summary>
    /// The DNs the change needs: the ancestors of its object, and every DN that an operation names (a group, a move target,
    /// a value) with that DN's ancestors.
    /// </summary>
    private static IEnumerable<DistinguishedName> Needed(PendingChange change)
    {
        if (DistinguishedName.TryParse(change.Target.DistinguishedName, out var own))
        {
            foreach (var ancestor in SelfAndAncestors(own.Parent))
            {
                yield return ancestor;
            }
        }

        foreach (var operation in change.Operations)
        {
            var named = operation switch
            {
                AddToGroupsOperation add => add.GroupDns,
                RemoveFromGroupsOperation remove => remove.GroupDns,
                MoveOperation move => [move.TargetContainerDn],
                SetValuesOperation set => set.Values,
                // Stored as templates (braces doubled), compared as the values they render.
                AddValuesOperation add => add.ValueTemplates.Select(TemplateLiteral.Unescape).ToList(),
                RemoveValuesOperation remove => remove.Values,
                _ => (IReadOnlyList<string>)[],
            };
            foreach (var value in named)
            {
                // Only texts that are DNs: a value without '=' is not looked at.
                if (value.Contains('=', StringComparison.Ordinal) && DistinguishedName.TryParse(value, out var dn) && !dn.IsRoot)
                {
                    foreach (var item in SelfAndAncestors(dn))
                    {
                        yield return item;
                    }
                }
            }
        }
    }

    private static IEnumerable<DistinguishedName> SelfAndAncestors(DistinguishedName? dn)
    {
        for (var current = dn; current is { IsRoot: false }; current = current.Parent)
        {
            yield return current;
        }
    }
}
