using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Batch.UpnSuffixes;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Pending;

/// <summary>
/// Plans the new objects of a pending plan (docs/dev/r2b-powershell-create.md 4). Users, groups and contacts go through the
/// planner of the bulk creation wizard with frozen values (nothing is rendered, numbered or cut): the objects of one kind,
/// container and account settings are one computation, one row each. An organizational unit, which that planner does not know,
/// has its own few checks here. It only reads.
/// </summary>
internal sealed class PendingCreationPlanner(BulkCreatePlanner planner)
{
    /// <summary>
    /// The plans of the entries at <paramref name="indexes"/> of <paramref name="changes"/>, each with a
    /// <see cref="NewObjectOperation"/>, keyed by index. <paramref name="progress"/> receives the number of them planned so far.
    /// </summary>
    /// <exception cref="DirectoryException">A read of the computation failed.</exception>
    public async Task<Dictionary<int, ObjectPlan>> PlanAsync(
        PlanningContext context,
        IReadOnlyList<PendingChange> changes,
        IReadOnlyList<int> indexes,
        Action<int> progress)
    {
        var plans = new Dictionary<int, ObjectPlan>(indexes.Count);
        var groups = new OrderedDictionary<GroupKey, List<Row>>();
        foreach (var index in indexes)
        {
            var target = changes[index].Target;
            var create = (NewObjectOperation)changes[index].Operations[0];
            if (create.Kind == ObjectKind.OrganizationalUnit)
            {
                plans[index] = await PlanOrganizationalUnitAsync(context, target, create).ConfigureAwait(false);
                progress(plans.Count);
                continue;
            }

            var row = new Row(index, target, create);
            var key = GroupKey.Of(row);
            if (!groups.TryGetValue(key, out var group))
            {
                groups[key] = group = [];
            }

            group.Add(row);
        }

        if (groups.Count == 0)
        {
            return plans;
        }

        // One cache of run reads for all computations: the forest, the domain's password policy, the permissions.
        var lookups = new BulkCreateLookups();
        var suffixes = await ReadUpnSuffixesAsync(context, groups.Values.SelectMany(g => g)).ConfigureAwait(false);
        foreach (var (key, rows) in groups)
        {
            await PlanGroupAsync(context, lookups, suffixes, key, rows, plans).ConfigureAwait(false);
            progress(plans.Count);
        }

        return plans;
    }

    /// <summary>The UPN suffixes of the forest, only when a logon name or an address is checked against them.</summary>
    private static async Task<IReadOnlyList<string>> ReadUpnSuffixesAsync(PlanningContext context, IEnumerable<Row> rows)
    {
        if (!rows.Any(r => r.Create.Attributes.Any(a => Is(a.Attribute, Attr.UserPrincipalName) || Is(a.Attribute, Attr.Mail))))
        {
            return [];
        }

        try
        {
            return await UpnSuffixList.ReadAsync(context.Session, context.CancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException)
        {
            return [];
        }
    }

    /// <summary>One computation of the bulk planner: the rows of one kind, container and account settings.</summary>
    private async Task PlanGroupAsync(
        PlanningContext context,
        BulkCreateLookups lookups,
        IReadOnlyList<string> suffixes,
        GroupKey key,
        List<Row> rows,
        Dictionary<int, ObjectPlan> plans)
    {
        var frozen = new Dictionary<int, IReadOnlyList<BulkValue>>(rows.Count);
        var table = new List<TableRow>(rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            var number = i + 1;
            var values = new List<BulkValue> { new(Attr.Cn, [rows[i].Target.Name], BulkValueSource.Frozen) };
            values.AddRange(rows[i].Create.Attributes
                .Where(a => !IsDnOfManager(a.Attribute) && !Is(a.Attribute, Attr.GroupType))
                .Select(a => new BulkValue(a.Attribute, a.Values, BulkValueSource.Frozen)));
            frozen[number] = values;
            table.Add(new TableRow(number, []));
        }

        var options = new BulkAccountOptions
        {
            PasswordMode = key.Password,
            Enabled = key.Enabled,
            MustChangeAtLogon = key.ChangeAtLogon,
        };
        if (key.Password == InitialPasswordMode.Generate)
        {
            options = options with { GeneratedLength = key.Length };
        }

        if (key.Kind == ObjectKind.Group && key.GroupType is { } groupType)
        {
            options = options with { GroupScope = GroupTypes.GetScope(groupType), SecurityGroup = GroupTypes.IsSecurity(groupType) };
        }

        var input = new BulkCreateInput
        {
            ContainerDn = rows[0].ContainerDn,
            Table = new InputTable([], table, false, TableSource.Typed, []),
            Mappings = [],
            Rules = new BulkCreateRules
            {
                Kind = key.Kind,
                Collisions = CollisionStrategy.MarkError,
                SanitizeIdentifiers = false,
                TruncateNames = false,
            },
            Options = options,
            FrozenValues = frozen,
            UpnSuffixes = suffixes,
            MaxParallelLookups = context.MaxDegreeOfParallelism,
        };
        var computation = await planner.ComputeAsync(context.Session, input, lookups, progress: null, context.CancellationToken).ConfigureAwait(false);
        var plan = planner.BuildPlanWithRowPasswords(computation, row => rows[row.Number - 1].Password?.Reveal(), string.Empty);
        var runWarnings = computation.Issues.Where(i => i.Severity != IssueSeverity.Error).ToList();
        foreach (var obj in plan.Objects)
        {
            var row = rows[obj.SourceRow!.Value - 1];
            plans[row.Index] = await CompleteAsync(context, row, obj, runWarnings).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The object of the pending plan: the id, DN and name of its entry (the bulk planner gives a row without a valid DN one
    /// of its own), the warnings of the computation (it copies only the errors) and the step that writes <c>manager</c> or
    /// <c>managedBy</c> with the DN as the command found it.
    /// </summary>
    private static async Task<ObjectPlan> CompleteAsync(PlanningContext context, Row row, ObjectPlan obj, IReadOnlyList<ValidationIssue> runWarnings)
    {
        var issues = obj.Issues.Select(Translate).Concat(runWarnings).ToList();
        var changes = obj.Changes;
        if (row.Create.Attributes.FirstOrDefault(a => IsDnOfManager(a.Attribute)) is { Values: [var manager] } attribute)
        {
            if (await context.GetReferenceAsync(manager).ConfigureAwait(false) is null)
            {
                issues.Add(PlanValidation.Error(IssueCodes.NotFound, "The object named as manager does not exist.", attribute.Attribute));
            }
            else if (!obj.HasErrors)
            {
                changes = [.. changes, new PlannedChange
                {
                    Action = ChangeAction.Modify,
                    Attributes = [new AttributeChange(attribute.Attribute, AttributeChangeKind.Replace, [], [manager])],
                }];
            }
        }

        var completed = obj with
        {
            DistinguishedName = row.Target.DistinguishedName,
            DisplayName = row.Target.Name,
            ObjectGuid = row.Target.ObjectGuid,
            SourceRow = null,
            Changes = changes,
            Issues = issues,
        };
        return completed with { PowerShell = BulkCreatePowerShell.For(completed) };
    }

    /// <summary>
    /// Two rows of one computation with the same value, or the same person, are two objects of the plan: the wizard's row
    /// numbers mean nothing here.
    /// </summary>
    private static ValidationIssue Translate(ValidationIssue issue)
    {
        if (issue.Code == BulkCreateIssueCodes.DuplicateSourceRow)
        {
            return PlanValidation.Warning(IssueCodes.PendingPlanSamePerson, "Another new object of the plan looks like the same person.", issue.Attribute);
        }

        if (issue.Code != BulkCreateIssueCodes.DuplicateRow)
        {
            return issue;
        }

        var attribute = issue.Attribute is null || Is(issue.Attribute, Attr.Cn) ? PendingConflicts.NameAttribute : issue.Attribute;
        return PlanValidation.Error(IssueCodes.PendingPlanDuplicate, $"Another object of the plan gets the same {attribute}.", attribute);
    }

    /// <summary>
    /// A new organizational unit: the parent exists, the account may create one there, nothing holds its name there, its
    /// values are valid.
    /// </summary>
    private static async Task<ObjectPlan> PlanOrganizationalUnitAsync(PlanningContext context, PendingTarget target, NewObjectOperation create)
    {
        const ObjectKind kind = ObjectKind.OrganizationalUnit;
        var schema = context.Schema;
        var issues = new List<ValidationIssue>();
        issues.AddRange(CreationValues.Validate(kind, Attr.Cn, [target.Name], schema).Select(i => i with { Attribute = PendingConflicts.NameAttribute }));
        foreach (var value in create.Attributes)
        {
            issues.AddRange(CreationValues.Validate(kind, value.Attribute, value.Values, schema));
            if (IsDnOfManager(value.Attribute) && value.Values is [var manager]
                && await context.GetReferenceAsync(manager).ConfigureAwait(false) is null)
            {
                issues.Add(PlanValidation.Error(IssueCodes.NotFound, "The object named as manager does not exist.", value.Attribute));
            }
        }

        if (!DistinguishedName.TryParse(target.DistinguishedName, out var dn) || dn.IsRoot || dn.Parent is not { IsRoot: false } parent)
        {
            issues.Add(PlanValidation.Error(IssueCodes.InvalidValue, "The name cannot be an RDN.", PendingConflicts.NameAttribute));
        }
        else if (await context.GetReferenceAsync(parent.ToString()).ConfigureAwait(false) is null)
        {
            issues.Add(PlanValidation.Error(IssueCodes.TargetNotFound, "The target container does not exist."));
        }
        else
        {
            var permissions = await context.GetPermissionsAsync(parent.ToString()).ConfigureAwait(false);
            if (!permissions.CanCreate(CreationNames.StructuralClassOf(kind)))
            {
                issues.Add(PlanValidation.Error(IssueCodes.CannotCreateChild, "The window's account cannot create objects of this kind in the container."));
            }

            if (await NameIsTakenAsync(context, parent.ToString(), target.Name).ConfigureAwait(false))
            {
                issues.Add(PlanValidation.Error(IssueCodes.AlreadyExists, "An object with the same name already exists in the target container.", PendingConflicts.NameAttribute));
            }
        }

        var attributes = new List<AttributeChange>
        {
            new(Attr.ObjectClass, AttributeChangeKind.Replace, [], [CreationNames.StructuralClassOf(kind)]),
        };
        attributes.AddRange(create.Attributes.Select(a => new AttributeChange(a.Attribute, AttributeChangeKind.Replace, [], a.Values)));
        return new ObjectPlan
        {
            DistinguishedName = target.DistinguishedName,
            DisplayName = target.Name,
            Kind = kind,
            ObjectClasses = CreationNames.ClassChainOf(kind),
            ObjectGuid = target.ObjectGuid,
            // The entry on the parent container is the composer's (NewObjectPermissions.AddParentEntriesAsync).
            Changes = create.ProtectFromDeletion
                ? [new PlannedChange { Action = ChangeAction.Create, Attributes = attributes }, NewObjectPermissions.ProtectStep()]
                : [new PlannedChange { Action = ChangeAction.Create, Attributes = attributes }],
            Issues = issues,
        };
    }

    /// <summary>A child of <paramref name="parent"/> has this name, whatever its class (AD keeps names unique among siblings).</summary>
    private static async Task<bool> NameIsTakenAsync(PlanningContext context, string parent, string name)
    {
        var search = new DirectorySearch
        {
            BaseDn = parent,
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.Equal(Attr.Name, name),
            Attributes = [Attr.DistinguishedName],
            SizeLimit = 1,
            PageSize = 1,
        };
        await foreach (var _ in context.Session.SearchAsync(search, context.CancellationToken).ConfigureAwait(false))
        {
            return true;
        }

        return false;
    }

    private static bool IsDnOfManager(string attribute) => Is(attribute, Attr.Manager) || Is(attribute, Attr.ManagedBy);

    private static bool Is(string attribute, string name) => string.Equals(attribute, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>One new user, group or contact of the plan (a class: it is never printed with its values).</summary>
    private sealed class Row
    {
        public Row(int index, PendingTarget target, NewObjectOperation create)
        {
            Index = index;
            Target = target;
            Create = create;
            ContainerDn = DistinguishedName.TryParse(target.DistinguishedName, out var dn) && dn.Parent is { } parent
                ? parent.ToString()
                : string.Empty;
        }

        public int Index { get; }

        public PendingTarget Target { get; }

        public NewObjectOperation Create { get; }

        public string ContainerDn { get; }

        public PendingPassword? Password => Create.Account?.Password;
    }

    /// <summary>What the rows of one computation share.</summary>
    private readonly record struct GroupKey(
        ObjectKind Kind,
        string Container,
        InitialPasswordMode Password,
        int Length,
        bool Enabled,
        bool ChangeAtLogon,
        int? GroupType)
    {
        /// <summary>The kind only: the container is a DN (CLAUDE.md rule 1).</summary>
        public override string ToString() => $"{nameof(GroupKey)} {{ Kind = {Kind} }}";

        public static GroupKey Of(Row row)
        {
            var account = row.Create.Account;
            var password = row.Password switch
            {
                null => InitialPasswordMode.None,
                { IsGenerated: true } => InitialPasswordMode.Generate,
                _ => InitialPasswordMode.SameForAll,
            };
            var groupType = row.Create.Attributes.FirstOrDefault(a => Is(a.Attribute, Attr.GroupType))?.Values is [var text]
                && int.TryParse(text, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var value)
                    ? value
                    : (int?)null;
            return new GroupKey(
                row.Create.Kind,
                row.ContainerDn.ToUpperInvariant(),
                password,
                row.Password?.Length ?? 0,
                account?.Enabled ?? false,
                password != InitialPasswordMode.None && (account?.ChangeAtLogon ?? false),
                groupType);
        }
    }
}
