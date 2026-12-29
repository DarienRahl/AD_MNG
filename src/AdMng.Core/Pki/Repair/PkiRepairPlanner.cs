using System.Buffers.Binary;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Security;

namespace AdMng.Core.Pki.Repair;

/// <summary>
/// Plans the repair of one certificate template (docs/dev/p3-pki-remediation.md 3): reads the template live, decides which of
/// the chosen repairs still apply, and builds at most two steps on the one object – the settings
/// (<see cref="ChangeAction.Modify"/>, exact old values, so a concurrent change is a conflict; the minor revision is raised)
/// and the permissions (<see cref="ChangeAction.ModifySecurity"/>, the delta computed again from the DACL at execution) –
/// with who can enroll before and after. Writes nothing; only template objects under the Certificate Templates container of
/// the configuration partition are planned, never a CA, its registry or its database.
/// </summary>
public static class PkiRepairPlanner
{
    /// <summary>Sets the record of the planned template apart in the one account pass (it is keyed by name).</summary>
    private const string AfterSuffix = "\u0001";

    private static readonly string[] ReadAttributes = [Attr.ObjectClass, .. PkiAttributes.TemplateAttributes];

    /// <summary>
    /// The plan of <paramref name="request"/>. Everything that keeps it from running is an error of the object plan (not a
    /// template, permissions not readable or not writable, a repair that does not apply); a repair that is already done is
    /// information. The account pass for the impact runs only when the plan has a step.
    /// </summary>
    /// <exception cref="ArgumentException">The request chooses no repair.</exception>
    /// <exception cref="DirectoryException">A read failed (other than "no such object").</exception>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public static async Task<PkiRepairPlan> PlanAsync(
        IDirectorySession session,
        PkiRepairRequest request,
        PkiRepairContext context,
        IProgress<PkiExpansionProgress>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (request.Kinds.Count == 0)
        {
            throw new ArgumentException("No repair is chosen.", nameof(request));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!IsTemplateDn(session.Info, request.TemplateDn))
        {
            return Refused(session, request, context, PkiRepairIssueCodes.NotATemplate, "Only a certificate template can be repaired.");
        }

        var read = await DaclReads.GetAsync(
                session, request.TemplateDn, ReadAttributes, SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl, cancellationToken)
            .ConfigureAwait(false);
        if (read is null)
        {
            return Refused(session, request, context, IssueCodes.NotFound, "The certificate template does not exist (any more).");
        }

        if (!read.GetStrings(Attr.ObjectClass).Contains(PkiClasses.CertificateTemplate, StringComparer.OrdinalIgnoreCase))
        {
            return Refused(session, request, context, PkiRepairIssueCodes.NotATemplate, "Only a certificate template can be repaired.");
        }

        var template = CertificateTemplate.Of(read);
        var dacl = PkiRepairDacl.Read(template.SecurityDescriptor, context.Types);
        if (dacl is null)
        {
            return Refused(session, request, context, IssueCodes.SecurityNotReadable,
                "The permissions of the certificate template cannot be read.", read, template);
        }

        var permissions = await PermissionsAsync(session, read.DistinguishedName, cancellationToken).ConfigureAwait(false);
        var choice = Choose(request, template, dacl, context.Classifier);
        var after = PkiRepairRules.ApplySettings(template, choice.Settings);
        var attributes = AttributeChanges(read, template, after);
        if (attributes.Count > 0)
        {
            after = after with { MinorRevision = template.MinorRevision + 1 };
        }

        var requirements = choice.Dacl
            .SelectMany(d => dacl.Requirements(d.Kind, d.Sids, context.Classifier.NameOf))
            .ToList();
        var delta = requirements.Count > 0 ? PermissionOptionRules.Delta(dacl.Explicit, requirements) : null;
        if (delta is { IsEmpty: true })
        {
            delta = null;
        }

        var steps = new List<PlannedChange>();
        if (attributes.Count > 0)
        {
            steps.Add(SettingsStep(attributes, permissions));
        }

        if (delta is not null)
        {
            steps.Add(SecurityStep(delta, requirements, permissions));
        }

        var issues = choice.Issues;
        var impact = PkiRepairImpact.NotEvaluated;
        IReadOnlyList<PkiRepairWarning> warnings = [];
        if (steps.Count > 0)
        {
            if (delta is not null)
            {
                var edited = DaclEditor.Apply(template.SecurityDescriptor!, delta).Descriptor;
                after = after with { SecurityDescriptor = WithOwner(edited, dacl.Acl.Owner) };
            }

            var expansion = await TemplateRightsEvaluator.ExpandAsync(
                    session,
                    [template, after with { Cn = after.Cn + AfterSuffix }],
                    new PkiExpansionContext(context.Groups, context.Types, context.Classifier, context.Classifier.Options),
                    progress,
                    cancellationToken)
                .ConfigureAwait(false);
            var classifier = expansion.Classifier ?? context.Classifier;

            // The account pass knows which accounts named in the DACL reach Tier 0 (the group graph holds groups only).
            if (choice.Dacl.Any(d => d.Sids.Any(s => classifier.Classify(s) == PrincipalClass.Tier0))
                && !issues.Any(i => i.Code == PkiRepairIssueCodes.Tier0Trustee))
            {
                issues.Add(Tier0Issue());
            }

            impact = Impact(expansion.Templates[template.Cn], expansion.Templates[after.Cn + AfterSuffix]);
            warnings = Warnings(request, choice, impact, expansion.Templates[after.Cn + AfterSuffix], after, context);
        }

        var objectPlan = new ObjectPlan
        {
            DistinguishedName = read.DistinguishedName,
            DisplayName = template.DisplayName ?? template.Cn,
            Kind = ObjectKinds.FromObjectClasses(read.GetStrings(Attr.ObjectClass)),
            ObjectClasses = read.GetStrings(Attr.ObjectClass),
            ObjectGuid = read.ObjectGuid,
            Changes = steps,
            Issues = issues,
        };
        return new PkiRepairPlan(Plan(session, request, context, objectPlan), impact)
        {
            Warnings = warnings,
            Before = template,
            After = steps.Count > 0 ? after : null,
        };
    }

    /// <summary>A direct child of <c>CN=Certificate Templates,CN=Public Key Services,CN=Services</c> of the configuration.</summary>
    private static bool IsTemplateDn(SessionInfo info, string distinguishedName)
    {
        if (!DistinguishedName.TryParse(distinguishedName, out var dn) || dn.IsRoot || dn.Parent is not { } parent
            || !DistinguishedName.TryParse(info.ConfigurationNamingContext, out var configuration))
        {
            return false;
        }

        var templates = configuration.Child("CN", "Services").Child("CN", "Public Key Services").Child("CN", "Certificate Templates");
        return DistinguishedName.AreEqual(parent.ToString(), templates.ToString());
    }

    /// <summary>The effective rights on the template; unknown (the DC then decides at the write) when they cannot be read.</summary>
    private static async Task<EffectivePermissions> PermissionsAsync(IDirectorySession session, string dn, CancellationToken cancellationToken)
    {
        try
        {
            return await session.GetEffectivePermissionsAsync(dn, cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException) when (!cancellationToken.IsCancellationRequested)
        {
            return EffectivePermissions.Unknown;
        }
    }

    /// <summary>The repairs that still apply to the template as it is now, and what keeps the others from it.</summary>
    private static Choice Choose(PkiRepairRequest request, CertificateTemplate template, PkiRepairDacl dacl, PrincipalClassifier classifier)
    {
        var choice = new Choice();
        foreach (var kind in request.Kinds.Distinct())
        {
            if (!PkiRepairRules.IsDaclRepair(kind))
            {
                var blocker = PkiRepairRules.SettingsBlocker(kind, template);
                if (blocker == PkiRepairBlocker.None)
                {
                    choice.Settings.Add(kind);
                }
                else
                {
                    choice.Issues.Add(BlockerIssue(blocker));
                }

                continue;
            }

            var chosen = (kind == PkiRepairKind.RemoveEnrollmentRights ? request.EnrollmentTrustees : request.WriteTrustees)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (chosen.Count == 0)
            {
                choice.Issues.Add(Error(PkiRepairIssueCodes.NoTrustee, "No principal is chosen for the permission repair."));
                continue;
            }

            var tier0 = chosen.Any(s => classifier.Classify(s) == PrincipalClass.Tier0);
            if (tier0 && !choice.Issues.Any(i => i.Code == PkiRepairIssueCodes.Tier0Trustee))
            {
                choice.Issues.Add(Tier0Issue());
            }

            var problem = dacl.Blocker(kind, classifier);
            if (problem != PkiRepairBlocker.None)
            {
                choice.Issues.Add(BlockerIssue(problem));
                continue;
            }

            // A Tier 0 principal is never a candidate; the others may have lost their entries since the dialog.
            var candidates = dacl.Candidates(kind, classifier);
            var editable = chosen.Where(s => candidates.Contains(s, StringComparer.OrdinalIgnoreCase)).ToList();
            if (editable.Count > 0)
            {
                choice.Dacl.Add((kind, editable));
            }
            else if (!tier0)
            {
                choice.Issues.Add(BlockerIssue(PkiRepairBlocker.NothingToRemove));
            }
        }

        return choice;
    }

    private static ValidationIssue BlockerIssue(PkiRepairBlocker blocker) => blocker switch
    {
        PkiRepairBlocker.AlreadySet => new ValidationIssue(IssueSeverity.Info, PkiRepairIssueCodes.AlreadySet,
            "The template is already as the repair would leave it."),
        PkiRepairBlocker.TemplateVersion => Error(PkiRepairIssueCodes.TemplateVersion,
            "The schema version of the template does not allow this change."),
        PkiRepairBlocker.ExistingSignaturePolicy => Error(PkiRepairIssueCodes.ExistingSignaturePolicy,
            "The template already names a policy for authorized signatures; it is not rewritten."),
        PkiRepairBlocker.InheritedOnly => Error(PkiRepairIssueCodes.InheritedOnly,
            "The rights come from inherited or inheriting entries, which are not edited."),
        PkiRepairBlocker.OwnerOnly => Error(PkiRepairIssueCodes.OwnerOnly,
            "The right to change the template comes from its ownership only; the owner is not changed."),
        _ => Error(PkiRepairIssueCodes.NothingToRemove, "There is nothing to remove from the permissions of the template."),
    };

    private static ValidationIssue Error(string code, string message) => new(IssueSeverity.Error, code, message);

    private static ValidationIssue Tier0Issue() => Error(PkiRepairIssueCodes.Tier0Trustee, "Rights are never taken from a Tier 0 principal.");

    /// <summary>The attributes that differ, each with its old values exactly as read, plus the minor revision.</summary>
    private static List<AttributeChange> AttributeChanges(DirectoryObject read, CertificateTemplate before, CertificateTemplate after)
    {
        var changes = new List<AttributeChange>();
        void Set(string attribute, params string[] values) =>
            changes.Add(new AttributeChange(attribute, AttributeChangeKind.Replace, read.GetStrings(attribute), values));

        if (after.NameFlag != before.NameFlag)
        {
            Set(PkiAttributes.CertificateNameFlag, PkiRepairRules.Signed(after.NameFlag));
        }

        if (after.EnrollmentFlag != before.EnrollmentFlag)
        {
            Set(PkiAttributes.EnrollmentFlag, PkiRepairRules.Signed(after.EnrollmentFlag));
        }

        if (after.RaSignatures != before.RaSignatures)
        {
            Set(PkiAttributes.RaSignature, after.RaSignatures.ToString(CultureInfo.InvariantCulture));
        }

        if (!after.RaApplicationPolicies.SequenceEqual(before.RaApplicationPolicies, StringComparer.Ordinal))
        {
            Set(PkiAttributes.RaApplicationPolicies, [.. after.RaApplicationPolicies]);
        }

        if (changes.Count > 0)
        {
            Set(PkiAttributes.TemplateMinorRevision, (before.MinorRevision + 1).ToString(CultureInfo.InvariantCulture));
        }

        return changes;
    }

    private static PlannedChange SettingsStep(IReadOnlyList<AttributeChange> attributes, EffectivePermissions permissions) => new()
    {
        Action = ChangeAction.Modify,
        Attributes = attributes,
        Issues =
        [
            .. attributes
                .Where(a => !permissions.CanWrite(a.Attribute))
                .Select(a => new ValidationIssue(IssueSeverity.Error, IssueCodes.NotWritable,
                    "You do not have permission to change this attribute of the certificate template.", a.Attribute)),
        ],
    };

    private static PlannedChange SecurityStep(AclChange delta, IReadOnlyList<AceRequirement> requirements, EffectivePermissions permissions) => new()
    {
        Action = ChangeAction.ModifySecurity,
        Acl = delta,
        AceRequirements = requirements,
        Issues = permissions.IsKnown && !permissions.SecurityDescriptorRights.HasFlag(SecurityDescriptorRights.Dacl)
            ? [Error(IssueCodes.SecurityNotWritable, "You do not have permission to change the permissions of the certificate template.")]
            : [],
    };

    /// <summary>The edited DACL (<see cref="DaclEditor"/> returns it alone) with the owner of the read, for the rights.</summary>
    private static byte[] WithOwner(byte[] daclOnly, string? owner)
    {
        if (owner is null)
        {
            return daclOnly;
        }

        var sid = AdConvert.SidToBytes(owner);
        var acl = daclOnly.AsSpan(BinaryPrimitives.ReadInt32LittleEndian(daclOnly.AsSpan(16)));
        var size = BinaryPrimitives.ReadUInt16LittleEndian(acl[2..]);
        var result = new byte[20 + sid.Length + size];
        daclOnly.AsSpan(0, 4).CopyTo(result);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), 20);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(16), 20 + sid.Length);
        sid.CopyTo(result, 20);
        acl[..size].CopyTo(result.AsSpan(20 + sid.Length));
        return result;
    }

    private static PkiRepairImpact Impact(TemplateRights before, TemplateRights after)
    {
        var enrolled = Holders(before, r => r == TemplateRight.Enroll);
        var enrolling = Holders(after, r => r == TemplateRight.Enroll);
        return new PkiRepairImpact(
            Accounts(before),
            Accounts(after),
            [.. enrolled.Where(p => !enrolling.Any(e => string.Equals(e.Sid, p.Sid, StringComparison.OrdinalIgnoreCase)))],
            enrolling,
            Holders(after, PkiRepairRules.IsWriteRight));
    }

    private static int Accounts(TemplateRights rights) =>
        rights.Totals.FirstOrDefault(t => t.Right == TemplateRight.Enroll)?.AccountCount ?? 0;

    /// <summary>The principals outside Tier 0 that hold one of the rights (one per SID).</summary>
    private static List<PkiPrincipal> Holders(TemplateRights rights, Func<TemplateRight, bool> right) =>
    [
        .. rights.Trustees
            .Where(t => t.Class != PrincipalClass.Tier0 && right(t.Right))
            .DistinctBy(t => t.Sid, StringComparer.OrdinalIgnoreCase)
            .Select(t => new PkiPrincipal(
                t.Sid, string.IsNullOrWhiteSpace(t.Name) ? null : t.Name, t.Class, t.AccountCount, t.IsResolved, t.Right.ToString())),
    ];

    /// <param name="request">What was asked.</param>
    /// <param name="choice">The repairs that apply.</param>
    /// <param name="impact">Who enrolls and writes before and after.</param>
    /// <param name="rights">The rights on the template as the plan leaves it.</param>
    /// <param name="planned">The template as the plan leaves it (its settings).</param>
    /// <param name="context">The enterprise CAs.</param>
    private static List<PkiRepairWarning> Warnings(
        PkiRepairRequest request,
        Choice choice,
        PkiRepairImpact impact,
        TemplateRights rights,
        CertificateTemplate planned,
        PkiRepairContext context)
    {
        var warnings = new List<PkiRepairWarning>();
        void Add(PkiRepairWarningCode code, IReadOnlyList<PkiPrincipal>? principals = null) =>
            warnings.Add(new PkiRepairWarning(code) { Principals = principals ?? [] });

        var enrollment = choice.Dacl.Where(d => d.Kind == PkiRepairKind.RemoveEnrollmentRights).SelectMany(d => d.Sids).ToList();
        if (enrollment.Count > 0)
        {
            warnings.Add(new PkiRepairWarning(PkiRepairWarningCode.LosesEnrollment)
            {
                Principals = impact.LosingEnrollment,
                AccountsBefore = impact.AccountsBefore,
                AccountsAfter = impact.AccountsAfter,
            });
            var unknown = rights.Trustees.Any(t => t.Right == TemplateRight.Enroll && !t.IsResolved);
            if (impact.AccountsAfter == 0 && !unknown)
            {
                Add(PkiRepairWarningCode.NobodyCanEnroll);
            }
            else if (impact.StillEnrolling.Count == 0)
            {
                Add(PkiRepairWarningCode.OnlyTier0CanEnroll);
            }

            if (impact.StillEnrolling.Count > 0)
            {
                // "The finding stays" is said only when no setting chosen beside it takes the finding away.
                var removedBySettings = request.FindingCodes.Count > 0
                    && request.FindingCodes.All(code => PkiRepairRules.SettingsRemoveFinding(code, planned));
                Add(removedBySettings ? PkiRepairWarningCode.StillCanEnrollFindingRemoved : PkiRepairWarningCode.StillCanEnroll,
                    impact.StillEnrolling);
            }
        }

        // The write repair takes no enrollment. Without an enrollment repair (its warning names everybody left) it says
        // which of the chosen principals still enroll.
        var writers = choice.Dacl.Where(d => d.Kind == PkiRepairKind.RemoveWriteRights).SelectMany(d => d.Sids).ToList();
        var writeRepair = writers.Count > 0;
        if (writeRepair && enrollment.Count == 0)
        {
            List<PkiPrincipal> keeping = [.. impact.StillEnrolling.Where(p => writers.Contains(p.Sid, StringComparer.OrdinalIgnoreCase))];
            if (keeping.Count > 0)
            {
                Add(PkiRepairWarningCode.KeepsEnrollment, keeping);
            }
        }

        // The write repair names everybody left; an enrollment repair only those who could give themselves Enroll back.
        var stillWriting = writeRepair
            ? impact.StillWriting
            : [.. impact.StillWriting.Where(p => enrollment.Contains(p.Sid, StringComparer.OrdinalIgnoreCase))];
        if (stillWriting.Count > 0)
        {
            Add(PkiRepairWarningCode.StillCanWrite, stillWriting);
        }

        if (choice.Settings.Contains(PkiRepairKind.RequireManagerApproval))
        {
            Add(PkiRepairWarningCode.ManagerApproval);
            // Not when another chosen repair takes the finding away: by its setting, or because nobody outside Tier 0 enrolls.
            if (impact.StillEnrolling.Count > 0 && request.FindingCodes.Any(code =>
                    PkiRepairCatalog.ApprovalOnlyLowers(code) && !PkiRepairRules.SettingsRemoveFinding(code, planned)))
            {
                Add(PkiRepairWarningCode.ApprovalLowersOnly);
            }
        }

        if (choice.Settings.Contains(PkiRepairKind.RequireAuthorizedSignature))
        {
            Add(PkiRepairWarningCode.AuthorizedSignature);
        }

        if (choice.Settings.Contains(PkiRepairKind.ClearSubjectFromRequest))
        {
            Add(PkiRepairWarningCode.SubjectFromDirectory);
        }

        if (!context.EnterpriseCas.Any(ca => ca.PublishedTemplates.Contains(planned.Cn, StringComparer.OrdinalIgnoreCase)))
        {
            Add(PkiRepairWarningCode.NotPublished);
        }

        Add(PkiRepairWarningCode.CaReload);
        return warnings;
    }

    private static ChangePlan Plan(IDirectorySession session, PkiRepairRequest request, PkiRepairContext context, ObjectPlan objectPlan) => new()
    {
        Objects = [objectPlan],
        Title = request.Title,
        CreatedAt = context.Time.GetUtcNow(),
        Server = session.Info.Server,
    };

    /// <summary>A plan with the one error and no step.</summary>
    private static PkiRepairPlan Refused(
        IDirectorySession session,
        PkiRepairRequest request,
        PkiRepairContext context,
        string code,
        string message,
        DirectoryObject? read = null,
        CertificateTemplate? template = null)
    {
        var name = template?.DisplayName ?? template?.Cn
            ?? (DistinguishedName.TryParse(request.TemplateDn, out var dn) && !dn.IsRoot ? dn.Name : request.TemplateDn);
        var objectPlan = new ObjectPlan
        {
            DistinguishedName = read?.DistinguishedName ?? request.TemplateDn,
            DisplayName = name,
            ObjectClasses = read?.GetStrings(Attr.ObjectClass) ?? [],
            ObjectGuid = read?.ObjectGuid,
            Issues = [Error(code, message)],
        };
        return new PkiRepairPlan(Plan(session, request, context, objectPlan), PkiRepairImpact.NotEvaluated) { Before = template };
    }

    /// <summary>What applies of the request, and what keeps the rest from it.</summary>
    private sealed class Choice
    {
        public List<PkiRepairKind> Settings { get; } = [];

        public List<(PkiRepairKind Kind, List<string> Sids)> Dacl { get; } = [];

        public List<ValidationIssue> Issues { get; } = [];
    }
}
