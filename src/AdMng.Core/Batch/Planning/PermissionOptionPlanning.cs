using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;
using AdMng.Core.Security;

namespace AdMng.Core.Batch.Planning;

/// <summary>
/// Plans <see cref="SetPermissionOptionOperation"/> (docs/dev/p5-acl.md section 4): one DACL step per object, computed from
/// the DACL read now, and - for protecting from deletion - one per parent container, merged into the parent's own step when
/// the parent is a target too (two writes to one DACL at once would lose one). An option that cannot apply to an object is
/// an error when the request holds no other option that can, else a warning: the other options of the request are still
/// written (a computer in "protect + cannot change password" is protected).
/// </summary>
internal static class PermissionOptionPlanning
{
    /// <summary>Adds the DACL step of one target (or the errors that keep it from running).</summary>
    public static async Task PlanObjectAsync(PlanningContext context, ObjectPlanDraft draft, IReadOnlyDictionary<PermissionOption, bool> wanted)
    {
        var read = await DaclReads.GetAsync(context.Session, draft.DistinguishedName, PermissionOptionReader.ObjectAttributes, context.CancellationToken)
            .ConfigureAwait(false);
        if (read is null)
        {
            draft.Issues.Add(PlanValidation.Error(IssueCodes.NotFound, $"The object '{draft.DistinguishedName}' does not exist (any more)."));
            return;
        }

        var head = PermissionOptionRules.IsPartitionHead(context.Session.Info, draft.DistinguishedName, draft.Kind);
        var dacl = DaclReads.ExplicitAces(read);
        var requirements = new List<AceRequirement>();
        var expected = new List<(PermissionOption Option, bool Enabled, string? ManagerSid)>();
        var inapplicable = new List<ValidationIssue>();
        foreach (var (option, enabled) in wanted.OrderBy(w => w.Key))
        {
            var reason = PermissionOptionRules.Inapplicable(option, draft.Kind, head);
            if (reason != PermissionOptionReason.None)
            {
                inapplicable.Add(NotApplicable(option));
                continue;
            }

            if (option == PermissionOption.ManagerCanUpdateMembership)
            {
                await PlanManagerAsync(context, draft, enabled, dacl, requirements, expected, inapplicable).ConfigureAwait(false);
                continue;
            }

            if (option == PermissionOption.CannotChangePassword && enabled && MustChangeAtNextLogon(draft))
            {
                draft.Issues.Add(PlanValidation.Error(IssueCodes.CannotChangePasswordMustChange,
                    "'User cannot change password' cannot be combined with 'User must change password at next logon'."));
                continue;
            }

            // What already is as wanted is left alone (and no entry the other way round is touched).
            if (dacl is null || PermissionOptionRules.ObjectState(option, dacl) != Wanted(enabled))
            {
                requirements.AddRange(PermissionOptionRules.ForObject(option, enabled));
            }

            expected.Add((option, enabled, null));
        }

        // Nothing else to write for this object: the reason stops it. Otherwise the other options go ahead.
        draft.Issues.AddRange(expected.Count > 0 ? inapplicable.Select(i => i with { Severity = IssueSeverity.Warning }) : inapplicable);

        if (dacl is null)
        {
            if (expected.Count > 0)
            {
                draft.Issues.Add(PlanValidation.Error(IssueCodes.SecurityNotReadable, "The permissions of the object cannot be read."));
            }

            return;
        }

        var delta = PermissionOptionRules.Delta(dacl, requirements);
        var after = delta.IsEmpty ? dacl : ApplyForCheck(read.GetBytes(Attr.NtSecurityDescriptor)!, delta);
        if (expected.Any(e => PermissionOptionRules.ObjectState(e.Option, after, e.ManagerSid) != Wanted(e.Enabled)))
        {
            draft.Issues.Add(PlanValidation.Error(IssueCodes.PermissionOptionHeld,
                "An entry that also applies to child objects holds this option; it is not changed here."));
        }

        if (!delta.IsEmpty)
        {
            var step = new StepDraft(ChangeAction.ModifySecurity) { Acl = delta, AceRequirements = requirements };
            if (context.Options.CheckPermissions && !DaclReads.CanWriteDacl(read))
            {
                step.Issues.Add(PlanValidation.Error(IssueCodes.SecurityNotWritable,
                    "You do not have permission to change the permissions of this object."));
            }

            draft.SecurityStep = step;
        }

        draft.NeedsParentProtection = !head && wanted.TryGetValue(PermissionOption.ProtectFromDeletion, out var protect) && protect;
    }

    /// <summary>
    /// Adds an object that gets no change of its own, only the entry its parent container needs to protect it (a retry of a
    /// container whose write failed, <see cref="BatchRequest.ParentEntryDns"/>).
    /// </summary>
    public static async Task<ObjectPlanDraft> PlanParentEntryChildAsync(PlanningContext context, string distinguishedName)
    {
        if (!DistinguishedName.TryParse(distinguishedName, out var parsed) || parsed.IsRoot)
        {
            var invalid = new ObjectPlanDraft(distinguishedName, distinguishedName, null);
            invalid.Issues.Add(PlanValidation.Error(IssueCodes.InvalidValue, $"'{distinguishedName}' is not a valid distinguished name."));
            return invalid;
        }

        var read = await context.Session.GetAsync(distinguishedName, [Attr.ObjectClass, Attr.Name, Attr.DisplayName], context.CancellationToken)
            .ConfigureAwait(false);
        if (read is null)
        {
            var missing = new ObjectPlanDraft(distinguishedName, parsed.Name, null);
            missing.Issues.Add(PlanValidation.Error(IssueCodes.NotFound, $"The object '{distinguishedName}' does not exist (any more)."));
            return missing;
        }

        var draft = new ObjectPlanDraft(read.DistinguishedName, ObjectPlanDraft.DisplayNameOf(read), read);
        draft.NeedsParentProtection = !PermissionOptionRules.IsPartitionHead(context.Session.Info, read.DistinguishedName, draft.Kind);
        return draft;
    }

    /// <summary>
    /// The parent containers of the protected objects: the entry their protection needs, unless the parent has it. A parent
    /// that cannot be read or written blocks its children. Returns the plan objects that get the entry - of parents that are
    /// targets and of those that are not -, a container before the ones below it: they run first, so that a stopped run does
    /// not leave a child protected without its parent.
    /// </summary>
    public static async Task<IReadOnlyList<ObjectPlanDraft>> PlanParentsAsync(PlanningContext context, IReadOnlyList<ObjectPlanDraft> drafts)
    {
        var targets = drafts.Where(d => d.Current is not null)
            .DistinctBy(d => PlanningContext.Key(d.DistinguishedName), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(d => PlanningContext.Key(d.DistinguishedName), StringComparer.OrdinalIgnoreCase);
        var containers = new List<ObjectPlanDraft>();

        // Shallowest first: a parent that is a target itself may get errors from its own parent, which blocks its children.
        var groups = drafts.Where(d => d.NeedsParentProtection)
            .GroupBy(d => PlanningContext.Key(d.Current!.Dn.Parent!.ToString()), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.First().Current!.Dn.Parent!.Rdns.Count);
        foreach (var group in groups)
        {
            var children = group.Where(d => !d.HasErrors).ToList();
            if (children.Count == 0)
            {
                continue;
            }

            var parentDn = children[0].Current!.Dn.Parent!;
            var read = await DaclReads.GetAsync(context.Session, parentDn.ToString(), PermissionOptionReader.ParentAttributes, context.CancellationToken)
                .ConfigureAwait(false);
            var name = read?.Name ?? parentDn.Name;
            if (DaclReads.ExplicitAces(read) is not { } dacl)
            {
                Block(children, IssueCodes.ParentSecurityNotReadable, "The permissions of the parent container cannot be read.", name);
                continue;
            }

            var requirements = PermissionOptionRules.ForParent(PermissionOption.ProtectFromDeletion, enabled: true);
            if (requirements.All(r => PermissionOptionRules.IsSatisfied(dacl, r)))
            {
                continue;
            }

            // A parent that is not protected itself because the option cannot apply to it (a domain head) still takes the
            // entry for its children; every other error of it stops them.
            targets.TryGetValue(group.Key, out var parent);
            if (parent is not null && parent.HasErrorsExcept(IsInapplicable))
            {
                Block(children, IssueCodes.ParentHasErrors, "The parent container has errors in this change.", name);
                continue;
            }

            if (context.Options.CheckPermissions && !DaclReads.CanWriteDacl(read!))
            {
                Block(children, IssueCodes.ParentSecurityNotWritable, "You do not have permission to change the permissions of the parent container.", name);
                continue;
            }

            if (parent is null)
            {
                parent = new ObjectPlanDraft(read!.DistinguishedName, ObjectPlanDraft.DisplayNameOf(read), read) { ForChildrenOnly = true };
            }
            else
            {
                Downgrade(parent.Issues);
            }

            parent.OwnStep = parent.SecurityStep;
            parent.EntryStep = new StepDraft(ChangeAction.ModifySecurity)
            {
                Acl = PermissionOptionRules.Delta(dacl, requirements),
                AceRequirements = requirements,
            };
            IReadOnlyList<AceRequirement> all = [.. parent.OwnStep?.AceRequirements ?? [], .. requirements];
            parent.SecurityStep = new StepDraft(ChangeAction.ModifySecurity) { Acl = PermissionOptionRules.Delta(dacl, all), AceRequirements = all };
            parent.ProtectedChildren = [.. children.Select(c => c.DistinguishedName)];
            containers.Add(parent);
            foreach (var child in children)
            {
                child.ChangesParent = true;
                child.Issues.Add(new ValidationIssue(IssueSeverity.Info, IssueCodes.ParentProtectionAdded,
                    "The parent container gets an entry that denies deleting its child objects.") { Arguments = [name] });
            }
        }

        return containers;
    }

    /// <summary>
    /// "Manager can update membership list": the manager the request leaves in <c>managedBy</c> gets (or loses) the entry, a
    /// manager the request replaces loses it.
    /// </summary>
    private static async Task PlanManagerAsync(
        PlanningContext context,
        ObjectPlanDraft draft,
        bool enabled,
        IReadOnlyList<AceSpec>? dacl,
        List<AceRequirement> requirements,
        List<(PermissionOption Option, bool Enabled, string? ManagerSid)> expected,
        List<ValidationIssue> inapplicable)
    {
        var managedBy = draft.CurrentValues(Attr.ManagedBy) is [var value, ..] ? value : null;
        var original = draft.Current!.GetString(Attr.ManagedBy);
        var manager = managedBy is null ? null : await context.GetManagerAsync(managedBy).ConfigureAwait(false);
        var replacing = original is not null && (managedBy is null || !DistinguishedName.AreEqual(original, managedBy));
        var previous = replacing ? await context.GetManagerAsync(original!).ConfigureAwait(false) : null;

        // Somebody who cannot be read may hold the entry: the one replaced, or the one whose permission is turned off.
        if (replacing && previous is null)
        {
            draft.Issues.Add(MayRemain(original!));
        }

        if (!enabled && managedBy is not null && manager is null)
        {
            draft.Issues.Add(MayRemain(managedBy));
        }

        if (enabled)
        {
            if (managedBy is null)
            {
                inapplicable.Add(PlanValidation.Error(IssueCodes.GroupWithoutManager, "The group has no manager."));
                return;
            }

            var managerName = manager?.Name ?? NameOf(managedBy);
            if (manager is null)
            {
                inapplicable.Add(ManagerError(IssueCodes.GroupManagerNotReadable, "The manager cannot be read.", managerName));
                return;
            }

            if (manager.ObjectSid is null)
            {
                inapplicable.Add(ManagerError(IssueCodes.GroupManagerWithoutSid, "The manager has no security identifier.", managerName));
                return;
            }
        }

        var replaced = previous?.ObjectSid is { } old && !string.Equals(old, manager?.ObjectSid, StringComparison.OrdinalIgnoreCase) ? old : null;
        foreach (var (sid, name, on) in new[] { (manager?.ObjectSid, manager?.Name, enabled), (replaced, previous?.Name, false) })
        {
            if (sid is null)
            {
                continue;
            }

            if (dacl is null || PermissionOptionRules.ObjectState(PermissionOption.ManagerCanUpdateMembership, dacl, sid) != Wanted(on))
            {
                requirements.AddRange(PermissionOptionRules.ForObject(PermissionOption.ManagerCanUpdateMembership, on, sid, name));
            }

            expected.Add((PermissionOption.ManagerCanUpdateMembership, on, sid));
        }
    }

    /// <summary>
    /// The final state of <c>pwdLastSet</c> of the request is "change at next logon". A password reset that does not force the
    /// change sets <c>pwdLastSet</c> to now.
    /// </summary>
    private static bool MustChangeAtNextLogon(ObjectPlanDraft draft) =>
        draft.FindEdit(Attr.PwdLastSet) is { } edit
            ? edit.Current is ["0"]
            : draft.PasswordReset is null && draft.CurrentValues(Attr.PwdLastSet) is ["0"];

    private static string NameOf(string distinguishedName) =>
        DistinguishedName.TryParse(distinguishedName, out var dn) && !dn.IsRoot ? dn.Name : distinguishedName;

    private static ValidationIssue MayRemain(string managerDn) =>
        new(IssueSeverity.Warning, IssueCodes.GroupManagerEntryMayRemain,
            "The manager cannot be read, so an entry that lets them update the membership list may remain.")
        { Arguments = [NameOf(managerDn)] };

    private static PermissionOptionState Wanted(bool enabled) => enabled ? PermissionOptionState.On : PermissionOptionState.Off;

    private static IReadOnlyList<AceSpec> ApplyForCheck(byte[] descriptor, AclChange delta) =>
        DaclEditor.TryReadExplicit(DaclEditor.Apply(descriptor, delta).Descriptor, out var aces) ? aces : [];

    /// <summary>The findings of an option that cannot apply to an object (not those of writing its DACL).</summary>
    private static bool IsInapplicable(ValidationIssue issue) => issue.Code is IssueCodes.ProtectNotApplicable
        or IssueCodes.CannotChangePasswordNotApplicable or IssueCodes.ManagerUpdateNotApplicable or IssueCodes.GroupWithoutManager
        or IssueCodes.GroupManagerNotReadable or IssueCodes.GroupManagerWithoutSid;

    private static void Downgrade(List<ValidationIssue> issues)
    {
        for (var i = 0; i < issues.Count; i++)
        {
            if (issues[i].Severity == IssueSeverity.Error && IsInapplicable(issues[i]))
            {
                issues[i] = issues[i] with { Severity = IssueSeverity.Warning };
            }
        }
    }

    private static ValidationIssue NotApplicable(PermissionOption option) => option switch
    {
        PermissionOption.ProtectFromDeletion => PlanValidation.Error(IssueCodes.ProtectNotApplicable,
            "Protection from accidental deletion does not apply to a domain or directory partition."),
        PermissionOption.CannotChangePassword => PlanValidation.Error(IssueCodes.CannotChangePasswordNotApplicable,
            "'User cannot change password' applies to user accounts only."),
        _ => PlanValidation.Error(IssueCodes.ManagerUpdateNotApplicable, "'Manager can update membership list' applies to groups only."),
    };

    private static ValidationIssue ManagerError(string code, string message, string managerName) =>
        new(IssueSeverity.Error, code, message) { Arguments = [managerName] };

    private static void Block(IEnumerable<ObjectPlanDraft> children, string code, string message, string parentName)
    {
        foreach (var child in children)
        {
            child.Issues.Add(new ValidationIssue(IssueSeverity.Error, code, message) { Arguments = [parentName] });
        }
    }
}
