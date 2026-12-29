using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Schema;
using AdMng.Core.Security;

namespace AdMng.Core.Batch.Copying;

/// <summary>
/// The default <see cref="IUserCopyPlanner"/> (docs/dev/p3-copy-user.md 5). One table row per account goes through
/// <see cref="IBulkCreatePlanner"/> unchanged (names, counters, uniqueness, password policy, groups, manager, F3's steps);
/// then every object plan is completed with the copied attributes, the account options, the permissions and the primary
/// group. Stateless.
/// </summary>
/// <param name="bulk">The planner of the bulk creation wizard.</param>
public sealed class UserCopyPlanner(IBulkCreatePlanner bulk) : IUserCopyPlanner
{
    private readonly IBulkCreatePlanner _bulk = bulk ?? throw new ArgumentNullException(nameof(bulk));

    public async Task<UserCopyComputation> ComputeAsync(
        IDirectorySession session,
        UserCopyRequest request,
        BulkCreateLookups lookups,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(lookups);
        var template = request.Template;
        if (!template.CanCopy)
        {
            throw new ArgumentException("The template cannot be copied.", nameof(request));
        }

        if (request.People.Count == 0)
        {
            throw new ArgumentException("At least one account is needed.", nameof(request));
        }

        var excluded = new HashSet<string>(request.ExcludedAttributes, StringComparer.OrdinalIgnoreCase);
        var copied = template.Attributes.Where(a => !excluded.Contains(a.Attribute)).ToList();
        string? missingSuffix = null;
        var suffix = string.IsNullOrWhiteSpace(request.UpnSuffix)
            ? UserCopyPolicy.UpnSuffixFor(
                template.UserPrincipalName, KnownSuffixes(session.Info, request), request.Rules.UpnSuffix, session.Info.DomainDnsName,
                out missingSuffix)
            : request.UpnSuffix.Trim();
        var rules = request.Rules with { Kind = template.Kind, UpnSuffix = suffix };
        var manager = copied.FirstOrDefault(a => Is(a.Attribute, Attr.Manager))?.Values[0];
        var (table, mappings) = BuildTable(request.People, ReferencedByRules(rules, copied, session.Schema), manager);
        var options = new BulkAccountOptions
        {
            PasswordMode = !request.SetPassword ? InitialPasswordMode.None
                : request.People.Count == 1 ? InitialPasswordMode.SameForAll : InitialPasswordMode.Generate,
            GeneratedLength = request.GeneratedLength,
            MustChangeAtLogon = request.SetPassword && request.MustChangeAtLogon && !request.Flags.ExcludesMustChange,
            Enabled = request.SetPassword && !request.Flags.Disabled,
            ExpiresAt = request.ExpiresAt,

            // "The same person may exist": only by what was typed. The other values of the row are the template's.
            MatchAttributes = [Attr.Mail, Attr.GivenName],

            // Domain Users is the primary group of every new user: it cannot be added again.
            GroupDns = [.. request.GroupDns.Where(dn => !IsSameDn(dn, template.DomainUsersDn))],
        };
        var input = new BulkCreateInput
        {
            ContainerDn = request.ContainerDn,
            Table = table,
            Mappings = mappings,
            Rules = rules,
            Options = options,
            Edits = BuildEdits(request.People, suffix),
            UpnSuffixes = request.UpnSuffixes,
            PinnedNumbers = request.PinnedNumbers,
            MaxParallelLookups = request.MaxParallelLookups,
        };
        var computed = await _bulk.ComputeAsync(session, input, lookups, progress, cancellationToken).ConfigureAwait(false);
        if (options.PasswordMode == InitialPasswordMode.Generate && computed.PasswordPolicy?.MinimumLength is { } minimum
            && minimum > options.GeneratedLength)
        {
            // Generated passwords are never shorter than the domain's minimum.
            input = input with { Options = options with { GeneratedLength = minimum } };
            computed = await _bulk.ComputeAsync(session, input, lookups, progress, cancellationToken).ConfigureAwait(false);
        }

        var rows = computed.Rows.Select(row => CompleteRow(request, copied, row, session.Schema)).ToList();
        var issues = computed.Issues.ToList();
        if (missingSuffix is not null)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Warning, UserCopyIssueCodes.ProfileUpnSuffixMissing,
                "The naming profile's UPN suffix is not in this forest.", Attr.UserPrincipalName) { Arguments = [missingSuffix, suffix] });
        }

        issues.AddRange(await CheckPrimaryGroupAsync(session, request, computed, cancellationToken).ConfigureAwait(false));
        return new UserCopyComputation
        {
            Request = request,
            Bulk = computed with { Rows = [.. rows.Select(r => r.Row)] },
            Rows = rows,
            UpnSuffix = suffix,
            Issues = issues,
        };
    }

    public ChangePlan BuildPlan(UserCopyComputation computation, string? sharedPassword, string title)
    {
        ArgumentNullException.ThrowIfNull(computation);
        ArgumentNullException.ThrowIfNull(title);
        var plan = _bulk.BuildPlan(computation.Bulk, sharedPassword, title);
        var rows = computation.Rows.ToDictionary(r => r.Number);
        var notes = computation.Issues
            .Where(i => i.Code is UserCopyIssueCodes.PrimaryGroupNotSet or UserCopyIssueCodes.DomainUsersNotRemovable
                or UserCopyIssueCodes.ProfileUpnSuffixMissing)
            .ToList();
        return plan with { Objects = [.. plan.Objects.Select(o => Complete(computation.Request, rows[o.SourceRow!.Value], o, notes))] };
    }

    /// <summary>The UPN suffixes a template's own suffix may be: the forest's and the domains of the session.</summary>
    private static IEnumerable<string> KnownSuffixes(SessionInfo info, UserCopyRequest request)
    {
        var root = Ldap.DistinguishedName.TryParse(info.RootDomainNamingContext, out var dn) ? dn.DnsDomain : null;
        return request.UpnSuffixes.Append(info.DomainDnsName).Concat(root is { Length: > 0 } ? [root] : []);
    }

    /// <summary>
    /// The template values a naming rule refers to (<c>{department}</c>): copied attributes without a rule of their own,
    /// fed to the F3 planner as columns so that the rule sees them.
    /// </summary>
    private static List<UserCopyAttribute> ReferencedByRules(BulkCreateRules rules, IReadOnlyList<UserCopyAttribute> copied, ISchemaCatalog schema)
    {
        var byName = copied.ToDictionary(a => a.Attribute, StringComparer.OrdinalIgnoreCase);
        var patterns = CreationPatternSet.Compile(rules.Attributes, new PatternScope(rules.Kind, [], byName.Keys, schema));
        return
        [
            .. rules.Attributes
                .SelectMany(r => patterns.DirectReferences(r.Attribute.Trim()))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(name => byName.ContainsKey(name) && !patterns.HasRule(name) && !CreationValues.IsBlockedAttribute(name, rules.Kind, schema))
                .Select(name => byName[name]),
        ];
    }

    /// <summary>One row per account: the names, the referenced template values and the manager column.</summary>
    private static (InputTable Table, IReadOnlyList<ColumnMapping> Mappings) BuildTable(
        IReadOnlyList<UserCopyPerson> people, IReadOnlyList<UserCopyAttribute> referenced, string? manager)
    {
        List<string> names = [Attr.GivenName, Attr.Initials, Attr.Sn, .. referenced.Select(a => a.Attribute)];
        var columns = names.Select((name, i) => new TableColumn(i, TableTextReader.ColumnLetter(i), name)).ToList();
        var mappings = names.Select((name, i) => new ColumnMapping(i, ColumnTargetKind.Attribute, name)).ToList();
        if (manager is not null)
        {
            mappings.Add(new ColumnMapping(columns.Count, ColumnTargetKind.Manager));
            columns.Add(new TableColumn(columns.Count, TableTextReader.ColumnLetter(columns.Count), Attr.Manager));
        }

        var rows = people.Select((person, i) =>
        {
            List<string> cells =
            [
                CellText.Normalize(person.GivenName), CellText.Normalize(person.Initials), CellText.Normalize(person.Surname),
                .. referenced.Select(a => a.Values[0]),
            ];
            if (manager is not null)
            {
                cells.Add(manager);
            }

            return new TableRow(i + 1, cells);
        });
        return (new InputTable(columns, [.. rows], HasHeader: true, TableSource.Typed, []), mappings);
    }

    /// <summary>The typed names as edited cells: an edit wins over every rule and is never disambiguated.</summary>
    private static Dictionary<int, IReadOnlyDictionary<string, string>> BuildEdits(IReadOnlyList<UserCopyPerson> people, string suffix)
    {
        var edits = new Dictionary<int, IReadOnlyDictionary<string, string>>();
        for (var i = 0; i < people.Count; i++)
        {
            var person = people[i];
            var typed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var upn = person.UserPrincipalName?.Trim();
            foreach (var (attribute, value) in new (string, string?)[]
                     {
                         (Attr.Cn, person.Name),
                         (Attr.DisplayName, person.DisplayName),
                         (Attr.SamAccountName, person.SamAccountName),
                         (Attr.UserPrincipalName, string.IsNullOrEmpty(upn) || upn.Contains('@', StringComparison.Ordinal) ? upn : upn + "@" + suffix),
                         (Attr.Mail, person.Mail),
                     })
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    typed[attribute] = value;
                }
            }

            if (typed.Count > 0)
            {
                edits[i + 1] = typed;
            }
        }

        return edits;
    }

    /// <summary>The copied values of one account, its paths rewritten, and the findings of the copy.</summary>
    private static UserCopyRow CompleteRow(UserCopyRequest request, IReadOnlyList<UserCopyAttribute> copied, BulkCreateRow row, ISchemaCatalog schema)
    {
        var template = request.Template;
        var newName = row.Value(Attr.SamAccountName) ?? string.Empty;
        var attributes = new List<UserCopyAttribute>();
        var issues = new List<ValidationIssue>();
        foreach (var attribute in copied)
        {
            // The manager is F3's own step; a computed or typed value wins over the template's.
            if (Is(attribute.Attribute, Attr.Manager) || row.Values.Any(v => Is(v.Attribute, attribute.Attribute)
                    && v.Source is BulkValueSource.Pattern or BulkValueSource.Fixed or BulkValueSource.Edited or BulkValueSource.Frozen))
            {
                continue;
            }

            var values = attribute.Values;
            if (attribute.IsPath)
            {
                var paths = values.Select(v => UserCopyPaths.Substitute(v, template.SamAccountName, newName)).ToList();
                values = [.. paths.Select(p => p.Value)];
                if (paths.Any(p => p.TemplateNameRemains))
                {
                    issues.Add(new ValidationIssue(IssueSeverity.Warning, UserCopyIssueCodes.TemplateNameInPath,
                        "The path still holds the template's logon name.", attribute.Attribute));
                }

                // A longer logon name can push a path over the schema's limit.
                issues.AddRange(CreationValues.Validate(template.Kind, attribute.Attribute, values, schema)
                    .Where(i => i.Severity == IssueSeverity.Error)
                    .Select(i => i.Attribute is null ? i with { Attribute = attribute.Attribute } : i));
            }

            attributes.Add(new UserCopyAttribute(attribute.Attribute, values));
        }

        foreach (var group in PrivilegedGroups(template).Where(g => row.GroupDns.Any(dn => IsSameDn(dn, g.DistinguishedName))))
        {
            issues.Add(new ValidationIssue(IssueSeverity.Warning, UserCopyIssueCodes.PrivilegedGroupIncluded,
                "The account joins a privileged group.", Attr.MemberOf) { Arguments = [group.Name] });
        }

        if (request.Flags.SmartCardRequired)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Info, UserCopyIssueCodes.SmartCardReplacesPassword,
                "The domain controller replaces the password of an account that requires a smart card."));
        }

        // A copied attribute can be a mandatory one of a schema extension: the copy provides it.
        var rowIssues = row.Issues
            .Where(i => !(i.Code == IssueCodes.MandatoryAttribute && attributes.Any(a => Is(a.Attribute, i.Attribute ?? string.Empty))))
            .ToList();
        if (rowIssues.Count != row.Issues.Count)
        {
            row = row with { Issues = rowIssues, Status = StatusOf(rowIssues) };
        }

        return new UserCopyRow { Row = row, Attributes = attributes, Issues = issues };
    }

    private static IEnumerable<UserCopyGroup> PrivilegedGroups(UserCopyTemplate template) =>
        template.Groups.Concat(template.PrimaryGroup is { } primary ? [primary] : []).Where(g => g.IsPrivileged);

    private static BulkRowStatus StatusOf(IReadOnlyList<ValidationIssue> issues) =>
        issues.Any(i => i.Severity == IssueSeverity.Error) ? BulkRowStatus.Error
        : issues.Any(i => i.Severity == IssueSeverity.Warning) ? BulkRowStatus.Warning : BulkRowStatus.Ok;

    /// <summary>The template's primary group when it is not Domain Users and the operator kept it checked.</summary>
    private static UserCopyGroup? ChosenPrimary(UserCopyRequest request) =>
        request.Template.PrimaryGroup is { IsDomainUsers: false, Rid: not null } primary
        && request.GroupDns.Any(dn => IsSameDn(dn, primary.DistinguishedName))
            ? primary
            : null;

    /// <summary>The run findings of the chosen primary group: it must be among the memberships, and Domain Users removable.</summary>
    private static async Task<IReadOnlyList<ValidationIssue>> CheckPrimaryGroupAsync(
        IDirectorySession session, UserCopyRequest request, BulkCreateComputation computed, CancellationToken cancellationToken)
    {
        if (ChosenPrimary(request) is not { } primary)
        {
            return [];
        }

        if (!computed.Rows.Any(r => r.GroupDns.Any(dn => IsSameDn(dn, primary.DistinguishedName))))
        {
            return
            [
                new ValidationIssue(IssueSeverity.Warning, UserCopyIssueCodes.PrimaryGroupNotSet, "The primary group cannot be set.",
                    Attr.PrimaryGroupId) { Arguments = [primary.Name] },
            ];
        }

        if (request.Template.IsDomainUsersMember || request.Template.DomainUsersDn is not { } domainUsers)
        {
            return [];
        }

        EffectivePermissions permissions;
        try
        {
            permissions = await session.GetEffectivePermissionsAsync(domainUsers, cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException)
        {
            return [];
        }

        return permissions.CanWrite(Attr.Member)
            ? []
            :
            [
                new ValidationIssue(IssueSeverity.Warning, UserCopyIssueCodes.DomainUsersNotRemovable,
                    "The window's account cannot remove members of Domain Users.", Attr.Member),
            ];
    }

    /// <summary>
    /// Completes F3's object plan: the copied attributes into the Create step, the account options into the enable step (or
    /// their own), the permissions, then the primary group. The generic export writes every step (no F3 cmdlet lines).
    /// </summary>
    private static ObjectPlan Complete(UserCopyRequest request, UserCopyRow row, ObjectPlan plan, IReadOnlyList<ValidationIssue> notes)
    {
        var changes = plan.Changes.ToList();
        changes[0] = WithCopied(changes[0], row.Attributes);
        var completed = plan with { Issues = [.. plan.Issues, .. row.Issues, .. notes], PowerShell = null };

        // F3 gave an object with errors the Create step only: the preview shows it, nothing else follows.
        if (!plan.HasErrors)
        {
            AddAccountOptions(changes, request.Flags);
            if (request.Flags.CannotChangePassword)
            {
                InsertBeforeReferences(changes, AclPlanning.ForNewObject(PasswordChangeRights.Forbid()));
            }

            AddPrimaryGroup(changes, request);
        }

        return completed with { Changes = changes };
    }

    private static PlannedChange WithCopied(PlannedChange create, IReadOnlyList<UserCopyAttribute> copied)
    {
        var attributes = create.Attributes.ToList();
        foreach (var attribute in copied)
        {
            var change = new AttributeChange(attribute.Attribute, AttributeChangeKind.Replace, [], attribute.Values);
            var at = attributes.FindIndex(a => Is(a.Attribute, attribute.Attribute));
            if (at < 0)
            {
                attributes.Add(change);
            }
            else
            {
                attributes[at] = change;
            }
        }

        return create with { Attributes = attributes };
    }

    /// <summary>
    /// <c>DONT_EXPIRE_PASSWORD</c>, <c>SMARTCARD_REQUIRED</c> and <c>NOT_DELEGATED</c>: into the step that enables the account,
    /// or into a step of their own when it stays disabled or has no password.
    /// </summary>
    private static void AddAccountOptions(List<PlannedChange> changes, UserCopyFlags flags)
    {
        var added = (int)flags.AddedAccountControl;
        if (added == 0)
        {
            return;
        }

        var enable = changes.FindIndex(c => c.Action == ChangeAction.Modify && c.Attributes.Any(a => Is(a.Attribute, Attr.UserAccountControl)));
        if (enable >= 0)
        {
            changes[enable] = changes[enable] with
            {
                Attributes =
                [
                    .. changes[enable].Attributes.Select(a => Is(a.Attribute, Attr.UserAccountControl)
                        ? a with { NewValues = [Text(int.Parse(a.NewValues[0], CultureInfo.InvariantCulture) | added)] }
                        : a),
                ],
            };
            return;
        }

        // After the password and its pwdLastSet step.
        var after = changes.FindLastIndex(c => c.Action is ChangeAction.Create or ChangeAction.ResetPassword
            || (c.Action == ChangeAction.Modify && c.Attributes.Any(a => Is(a.Attribute, Attr.PwdLastSet))));
        changes.Insert(after + 1, new PlannedChange
        {
            Action = ChangeAction.Modify,
            Attributes =
            [
                new AttributeChange(Attr.UserAccountControl, AttributeChangeKind.Replace,
                    [Text(BulkCreatePlanner.CreatedUserAccountControl)], [Text(BulkCreatePlanner.CreatedUserAccountControl | added)]),
            ],
        });
    }

    /// <summary>Before the manager and the memberships: a failure of the permissions leaves neither.</summary>
    private static void InsertBeforeReferences(List<PlannedChange> changes, PlannedChange step)
    {
        var at = changes.FindIndex(c => c.Action == ChangeAction.AddMember
            || (c.Action == ChangeAction.Modify && c.Attributes.Any(a => Is(a.Attribute, Attr.Manager))));
        changes.Insert(at < 0 ? changes.Count : at, step);
    }

    /// <summary>
    /// The primary group (the account was added to it above): <c>primaryGroupID</c>, which makes AD list the account in
    /// Domain Users, then the removal from Domain Users when the template is no member of it.
    /// </summary>
    private static void AddPrimaryGroup(List<PlannedChange> changes, UserCopyRequest request)
    {
        if (ChosenPrimary(request) is not { Rid: { } rid } primary
            || !changes.Any(c => c.Action == ChangeAction.AddMember && IsSameDn(c.TargetDn, primary.DistinguishedName)))
        {
            return;
        }

        changes.Add(new PlannedChange
        {
            Action = ChangeAction.Modify,
            Attributes =
            [
                new AttributeChange(Attr.PrimaryGroupId, AttributeChangeKind.Replace,
                    [Text((int)WellKnownRids.DomainUsers)], [rid.ToString(CultureInfo.InvariantCulture)]),
            ],
        });
        var template = request.Template;
        if (!template.IsDomainUsersMember && template.DomainUsersDn is { } domainUsers)
        {
            changes.Add(new PlannedChange { Action = ChangeAction.RemoveMember, TargetDn = domainUsers });
        }
    }

    private static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static bool IsSameDn(string? a, string? b) => Ldap.DistinguishedName.AreEqual(a, b);

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);
}
