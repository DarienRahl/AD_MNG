using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Security;

namespace AdMng.Core.Batch.Planning;

/// <summary>
/// The permission-based options of an object a plan creates (docs/dev/p5-protection.md 3): protection from accidental deletion
/// and <em>user cannot change password</em>, as <see cref="ChangeAction.ModifySecurity"/> steps that follow the Create step,
/// and the entry the protection needs on the parent container.
/// </summary>
public static class NewObjectPermissions
{
    /// <summary>
    /// The entries a new user has in its permissions from the class default: SELF and Everyone may change the password. The
    /// preview and the export show their removal.
    /// </summary>
    private static readonly IReadOnlyList<AceSpec> PasswordDefaults =
    [
        AceSpec.Allow(PermissionOptionRules.SelfSid, DirectoryAccessMask.ControlAccess, ExtendedRights.ChangePassword, "SELF"),
        AceSpec.Allow(PermissionOptionRules.EveryoneSid, DirectoryAccessMask.ControlAccess, ExtendedRights.ChangePassword, "Everyone"),
    ];

    /// <summary>The step that protects a new object: it denies Everyone to delete it and its subtree.</summary>
    public static PlannedChange ProtectStep() => Step(PermissionOption.ProtectFromDeletion, []);

    /// <summary>The step that stops a new user from changing the password (two deny entries instead of the two allow ones).</summary>
    public static PlannedChange CannotChangePasswordStep() => Step(PermissionOption.CannotChangePassword, PasswordDefaults);

    /// <summary>
    /// Adds the entry that the protection of the new objects of <paramref name="plan"/> (<see cref="ProtectStep"/>) needs on
    /// their parent containers: a plan object for each parent whose permissions lack it (merged with the plan's change of that
    /// existing container, never with a new object of the plan), containers first, and the errors of a parent that does not
    /// exist or whose permissions cannot be read or written on the objects below it. With an entry in it the plan runs one
    /// object at a time (<see cref="ChangePlan.OneAtATime"/>), so the entry is written before the objects are.
    /// </summary>
    /// <param name="reader">The session's reader (one DC).</param>
    /// <param name="plan">The plan of the new objects.</param>
    /// <param name="checkPermissions">Refuse a parent whose DACL the account may not write (<c>sDRightsEffective</c>).</param>
    /// <param name="cancellationToken">Cancels the reads of the parents.</param>
    public static async Task<ChangePlan> AddParentEntriesAsync(
        IDirectoryReader reader, ChangePlan plan, bool checkPermissions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(plan);
        var objects = plan.Objects.ToList();
        var groups = Enumerable.Range(0, objects.Count)
            .Where(i => IsProtectedNewObject(objects[i]))
            .Select(i => (Index: i, Parent: ParentOf(objects[i].DistinguishedName)))
            .Where(x => x.Parent is not null)
            .GroupBy(x => PlanningContext.Key(x.Parent!.ToString()), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.First().Parent!.Rdns.Count)
            .ToList();
        if (groups.Count == 0)
        {
            return plan;
        }

        var requirements = PermissionOptionRules.ForParent(PermissionOption.ProtectFromDeletion, enabled: true);
        var containers = new List<ObjectPlan>();
        var merged = new HashSet<int>();
        foreach (var group in groups)
        {
            var parentDn = group.First().Parent!.ToString();
            var children = group.Select(x => x.Index).ToList();

            // The plan's change of this container. A new object with its DN is another object (a refused row that names a
            // container which is there already): its errors are not the container's.
            var existingIndex = objects.FindIndex(o => !IsNewObject(o) && DistinguishedName.AreEqual(o.DistinguishedName, parentDn));
            var existing = existingIndex < 0 ? null : objects[existingIndex];

            // The plan already writes the entry (a protection of an existing object below the same parent).
            if (existing?.ParentProtection is { RemovesEntry: false } protection)
            {
                var all = protection.Children.Concat(children.Select(i => objects[i].DistinguishedName)).ToList();
                objects[existingIndex] = existing with { ParentProtection = protection with { Children = all } };
                Announce(objects, children, existing.DisplayName);
                continue;
            }

            var read = await DaclReads.GetAsync(reader, parentDn, PermissionOptionReader.ParentAttributes, cancellationToken).ConfigureAwait(false);
            if (read is null)
            {
                Block(objects, children, IssueCodes.TargetNotFound, "The target container does not exist.", null);
                continue;
            }

            var name = read.Name;
            if (DaclReads.ExplicitAces(read) is not { } dacl)
            {
                Block(objects, children, IssueCodes.ParentSecurityNotReadable, "The permissions of the parent container cannot be read.", name);
                continue;
            }

            if (requirements.All(r => PermissionOptionRules.IsSatisfied(dacl, r)))
            {
                continue;
            }

            if (existing is { HasErrors: true })
            {
                Block(objects, children, IssueCodes.ParentHasErrors, "The parent container has errors in this change.", name);
                continue;
            }

            if (checkPermissions && !DaclReads.CanWriteDacl(read))
            {
                Block(objects, children, IssueCodes.ParentSecurityNotWritable,
                    "You do not have permission to change the permissions of the parent container.", name);
                continue;
            }

            var entry = new PlannedChange
            {
                Action = ChangeAction.ModifySecurity,
                Acl = PermissionOptionRules.Delta(dacl, requirements),
                AceRequirements = requirements,
                IsParentEntry = true,
            };
            var container = existing is null
                ? new ObjectPlan
                {
                    DistinguishedName = read.DistinguishedName,
                    DisplayName = ObjectPlanDraft.DisplayNameOf(read),
                    Kind = read.Kind,
                    ObjectClasses = read.GetStrings(Attr.ObjectClass),
                    ForChildrenOnly = true,
                    Changes = [entry],
                }
                : existing with
                {
                    // Before the container's other steps: one of them that fails does not keep the objects below it half protected.
                    Changes = [entry, .. existing.Changes],
                    Issues = [.. existing.Issues.Where(i => i.Code != IssueCodes.NoChange)],
                };
            if (existing is not null)
            {
                merged.Add(existingIndex);
            }

            containers.Add(container with
            {
                ParentProtection = new ParentProtection { Children = [.. children.Select(i => objects[i].DistinguishedName)], EntryStep = entry },
            });
            Announce(objects, children, name);
        }

        if (containers.Count == 0)
        {
            return plan with { Objects = objects };
        }

        return plan with
        {
            // By index: a new object that only has the DN of a container stays in the plan.
            Objects = [.. containers, .. objects.Where((_, i) => !merged.Contains(i))],
            OneAtATime = true,
        };
    }

    private static PlannedChange Step(PermissionOption option, IReadOnlyList<AceSpec> start)
    {
        var requirements = PermissionOptionRules.ForObject(option, enabled: true);

        // Nothing is read: the object has no permissions yet. The executor computes the delta again from those it finds.
        var delta = PermissionOptionRules.Delta(start, requirements) with { PlannedFrom = [] };
        return AclPlanning.ForNewObject(delta) with { AceRequirements = requirements };
    }

    /// <summary>An object the plan creates, refused or not.</summary>
    private static bool IsNewObject(ObjectPlan obj) => obj.Changes.Any(c => c.Action == ChangeAction.Create);

    /// <summary>An object the plan creates and protects, and that can run.</summary>
    private static bool IsProtectedNewObject(ObjectPlan obj) =>
        !obj.HasErrors && IsNewObject(obj) && obj.Changes.Any(DeletionProtection.Protects);

    private static DistinguishedName? ParentOf(string distinguishedName) =>
        DistinguishedName.TryParse(distinguishedName, out var dn) && !dn.IsRoot && dn.Parent is { IsRoot: false } parent ? parent : null;

    /// <summary>Says on each of the objects that the parent is changed for it.</summary>
    private static void Announce(List<ObjectPlan> objects, IEnumerable<int> children, string parentName) =>
        Add(objects, children, new ValidationIssue(IssueSeverity.Info, IssueCodes.ParentProtectionAdded,
            "The parent container gets an entry that denies deleting its child objects.") { Arguments = [parentName] });

    private static void Block(List<ObjectPlan> objects, IEnumerable<int> children, string code, string message, string? parentName) =>
        Add(objects, children, new ValidationIssue(IssueSeverity.Error, code, message) { Arguments = parentName is null ? [] : [parentName] });

    private static void Add(List<ObjectPlan> objects, IEnumerable<int> children, ValidationIssue issue)
    {
        foreach (var i in children)
        {
            objects[i] = objects[i] with { Issues = [.. objects[i].Issues, issue] };
        }
    }
}
