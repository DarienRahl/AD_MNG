using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;
using AdMng.Core.Templates;

namespace AdMng.Core.Batch.Pending;

/// <summary>
/// Two objects of a pending plan that cannot both be as they are (their objectGUIDs, or the random ids of new objects):
/// <paramref name="Dependent"/> needs an object that the plan deletes, moves or renames (<paramref name="Blocker"/>), or -
/// with <see cref="DuplicateAttribute"/> - gets a value that <paramref name="Blocker"/>, earlier in the plan, gets too.
/// </summary>
public readonly record struct PendingConflict(Guid Dependent, Guid Blocker)
{
    /// <summary>
    /// The attribute of a duplicate (<c>name</c> within one container, <c>sAMAccountName</c>, <c>userPrincipalName</c> or
    /// <c>mail</c> - an e-mail address, also one of <c>proxyAddresses</c>); null for a conflict of need.
    /// </summary>
    public string? DuplicateAttribute { get; init; }
}

/// <summary>
/// The conflicts between the objects of a pending plan (docs/dev/r2-powershell-writes.md 5.2, r2b-powershell-create.md 4).
/// Pure: nothing is read, only the distinguished names of the targets and the operations are compared.
/// <list type="bullet">
/// <item>An object that the plan deletes, moves or renames must not be needed by another object of the plan: not as an
/// ancestor, not as a group of a membership change, not as a move target or an ancestor of it, and not as a value that names
/// it (a DN written to an attribute such as <c>manager</c>).</item>
/// <item>A new object and another object of the plan must not get the same name in one container, the same
/// <c>sAMAccountName</c>, the same <c>userPrincipalName</c> or the same e-mail address (<c>mail</c> or an SMTP address of
/// <c>proxyAddresses</c>; another new object, or a rename, move or change of an existing one). Two existing objects are left
/// to the planner's own checks.</item>
/// </list>
/// </summary>
public static class PendingConflicts
{
    /// <summary>The attribute of a duplicate name in one container.</summary>
    internal const string NameAttribute = "name";

    private const string SmtpPrefix = "smtp:";

    /// <summary>Every (dependent, blocker) pair, each once.</summary>
    public static IReadOnlyList<PendingConflict> Find(IReadOnlyList<PendingChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        var conflicts = new List<PendingConflict>();
        var reported = new HashSet<(Guid, Guid)>();
        AddNeeds(changes, conflicts, reported);
        AddDuplicates(changes, conflicts, reported);
        return conflicts;
    }

    private static void AddNeeds(IReadOnlyList<PendingChange> changes, List<PendingConflict> conflicts, HashSet<(Guid, Guid)> reported)
    {
        var blockers = new Dictionary<DistinguishedName, Guid>();
        foreach (var change in changes)
        {
            if (change.Operations.Any(IsDisruptive) && DistinguishedName.TryParse(change.Target.DistinguishedName, out var dn))
            {
                blockers[dn] = change.Target.ObjectGuid;
            }
        }

        if (blockers.Count == 0)
        {
            return;
        }

        foreach (var change in changes)
        {
            var self = change.Target.ObjectGuid;
            foreach (var needed in Needed(change))
            {
                if (blockers.TryGetValue(needed, out var blocker) && blocker != self && reported.Add((self, blocker)))
                {
                    conflicts.Add(new PendingConflict(self, blocker));
                }
            }
        }
    }

    private static void AddDuplicates(IReadOnlyList<PendingChange> changes, List<PendingConflict> conflicts, HashSet<(Guid, Guid)> reported)
    {
        if (!changes.Any(IsNew))
        {
            return;
        }

        var owners = new Dictionary<(string Attribute, string Value), (Guid Id, bool New)>(ClaimComparer.Instance);
        foreach (var change in changes)
        {
            var self = change.Target.ObjectGuid;
            var isNew = IsNew(change);
            foreach (var claim in Claims(change))
            {
                if (!owners.TryGetValue(claim, out var owner))
                {
                    owners[claim] = (self, isNew);
                }
                else if (owner.Id != self && (owner.New || isNew) && reported.Add((self, owner.Id)))
                {
                    conflicts.Add(new PendingConflict(self, owner.Id) { DuplicateAttribute = claim.Attribute });
                }
            }
        }
    }

    private static bool IsNew(PendingChange change) => change.Operations.Any(o => o is NewObjectOperation);

    /// <summary>
    /// What the change takes for its object: the name in its container (a new object, or one that is renamed or moved), the
    /// logon names and the e-mail addresses it writes.
    /// </summary>
    private static IEnumerable<(string Attribute, string Value)> Claims(PendingChange change)
    {
        var create = change.Operations.OfType<NewObjectOperation>().FirstOrDefault();
        var move = change.Operations.OfType<MoveOperation>().LastOrDefault();
        var rename = change.Operations.OfType<RenameOperation>().LastOrDefault();
        if ((create is not null || move is not null || rename is not null)
            && DistinguishedName.TryParse(change.Target.DistinguishedName, out var dn) && dn.Parent is { } parent)
        {
            if (move is not null && DistinguishedName.TryParse(move.TargetContainerDn, out var target))
            {
                parent = target;
            }

            var name = rename is null ? dn.Name : TemplateLiteral.Unescape(rename.NameTemplate);
            yield return (NameAttribute, parent + "\n" + name);
        }

        var written = create is not null
            ? create.Attributes.Select(a => (a.Attribute, a.Values))
            : change.Operations.SelectMany(Written);
        foreach (var (attribute, values) in written)
        {
            if (Is(attribute, Attr.SamAccountName) || Is(attribute, Attr.UserPrincipalName))
            {
                var logonName = Is(attribute, Attr.SamAccountName) ? Attr.SamAccountName : Attr.UserPrincipalName;
                foreach (var value in values)
                {
                    yield return (logonName, value);
                }
            }
            else if (Is(attribute, Attr.Mail))
            {
                foreach (var value in values)
                {
                    yield return (Attr.Mail, value);
                }
            }
            else if (Is(attribute, Attr.ProxyAddresses))
            {
                foreach (var value in values)
                {
                    if (value.StartsWith(SmtpPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        yield return (Attr.Mail, value[SmtpPrefix.Length..]);
                    }
                }
            }
        }
    }

    /// <summary>The values an operation gives its attribute (those of an add are stored as templates, braces doubled).</summary>
    private static IEnumerable<(string Attribute, IReadOnlyList<string> Values)> Written(BatchOperation operation) => operation switch
    {
        SetValuesOperation set => [(set.Attribute, set.Values)],
        AddValuesOperation add => [(add.Attribute, add.ValueTemplates.Select(TemplateLiteral.Unescape).ToList())],
        _ => [],
    };

    private static bool Is(string attribute, string name) => string.Equals(attribute, name, StringComparison.OrdinalIgnoreCase);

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
                NewObjectOperation create => create.Attributes.SelectMany(a => a.Values).ToList(),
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

    /// <summary>Claims are compared as the directory compares these attributes: without case.</summary>
    private sealed class ClaimComparer : IEqualityComparer<(string Attribute, string Value)>
    {
        public static ClaimComparer Instance { get; } = new();

        public bool Equals((string Attribute, string Value) x, (string Attribute, string Value) y) =>
            string.Equals(x.Attribute, y.Attribute, StringComparison.Ordinal) && string.Equals(x.Value, y.Value, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Attribute, string Value) obj) =>
            HashCode.Combine(obj.Attribute, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Value));
    }
}
