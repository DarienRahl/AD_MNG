using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;

namespace AdMng.Core.Delegation;

/// <summary>A delegation change plan and whether it must be confirmed by typing (docs/dev/p6-delegation.md 5.4).</summary>
/// <param name="Plan">The plan: one step of the DACL per object.</param>
/// <param name="NeedsTypedConfirmation">
/// A finding of the plan asks for it (Tier 0, a broad principal, checks that could not run, a trustee that is not a domain
/// SID). The confirmation threshold of the settings is the caller's to add (<see cref="ChangePlanRisk"/>).
/// </param>
public sealed record DelegationPlan(ChangePlan Plan, bool NeedsTypedConfirmation)
{
    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture, $"{nameof(DelegationPlan)} ({Plan.Objects.Count} objects, typed: {NeedsTypedConfirmation})");
}

/// <summary>
/// Plans the delegation changes (docs/dev/p6-delegation.md 5): <see cref="ChangeAction.ModifySecurity"/> steps only, DACL
/// only, each with <see cref="AclChange.ExpectsPlanned"/>. Reads on the session's DC, writes nothing.
/// </summary>
public sealed class DelegationPlanner
{
    private const SecurityDescriptorRights Parts = SecurityDescriptorRights.Dacl;

    private static readonly string[] TargetAttributes = [Attr.ObjectClass, Attr.Name, Attr.SdRightsEffective, Attr.NtSecurityDescriptor];

    private static readonly string[] ObjectAttributes =
    [
        Attr.ObjectClass, Attr.Name, Attr.ObjectSid, Attr.SamAccountName, Attr.AdminCount, Attr.UserAccountControl,
        Attr.SdRightsEffective, Attr.NtSecurityDescriptor,
    ];

    private readonly IDirectoryReader _reader;
    private readonly TimeProvider _timeProvider;

    public DelegationPlanner(IDirectoryReader reader, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _reader = reader;
        _timeProvider = timeProvider;
    }

    /// <summary>
    /// The entries of <paramref name="tasks"/> for every principal on an OU or the domain, reduced to what the DACL does not
    /// hold yet. Nothing missing: an object without changes.
    /// </summary>
    /// <exception cref="ArgumentException">No principal or no task.</exception>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public async Task<DelegationPlan> PlanGrantAsync(
        string targetDn, IReadOnlyList<string> principalDns, IReadOnlyCollection<DelegationTask> tasks, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetDn);
        ArgumentNullException.ThrowIfNull(principalDns);
        ArgumentNullException.ThrowIfNull(tasks);
        if (principalDns.Count == 0 || tasks.Count == 0)
        {
            throw new ArgumentException("A delegation needs a principal and a task.", principalDns.Count == 0 ? nameof(principalDns) : nameof(tasks));
        }

        var domain = await DelegationDomain.ReadAsync(_reader, cancellationToken).ConfigureAwait(false);
        var target = await DaclReads.GetAsync(_reader, targetDn, TargetAttributes, Parts, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return Result([Missing(targetDn)], typed: false);
        }

        var principals = await new DelegationPrincipalReader(_reader).ReadAsync(principalDns, domain, cancellationToken).ConfigureAwait(false);
        var issues = new List<ValidationIssue>();
        var typed = false;
        var notChecked = false;
        var trustees = new List<(string Sid, string? Name)>();
        foreach (var principal in principals)
        {
            if (!principal.Found)
            {
                issues.Add(Error(IssueCodes.DelegationPrincipalNotFound, "A principal does not exist any more.", principal.Name));
            }
            else if (principal.Sid is not { } sid)
            {
                issues.Add(Error(IssueCodes.DelegationPrincipalWithoutSid, "A principal has no SID.", principal.Name));
            }
            else if (principal.IsDistributionGroup)
            {
                issues.Add(Error(IssueCodes.DelegationDistributionGroup, "A distribution group cannot hold rights.", principal.Name));
            }
            else
            {
                if (!trustees.Any(t => string.Equals(t.Sid, sid, StringComparison.OrdinalIgnoreCase)))
                {
                    trustees.Add((sid, principal.TrusteeName));
                }

                if (principal.IsAccount)
                {
                    issues.Add(Warning(IssueCodes.DelegationAccountPrincipal, "A principal is an account, not a group.", principal.Name));
                }

                if (principal.IsTier0)
                {
                    issues.Add(Warning(IssueCodes.DelegationTier0Principal, "A principal is Tier 0.", principal.Name));
                    typed = true;
                }

                if (principal.IsBroad)
                {
                    issues.Add(Warning(IssueCodes.DelegationBroadPrincipal, "A principal that nearly everybody is.", principal.Name));
                    typed = true;
                }

                notChecked |= !principal.Tier0Checked;
            }
        }

        if (target.Kind is not (ObjectKind.OrganizationalUnit or ObjectKind.Domain))
        {
            issues.Add(Error(IssueCodes.NotApplicable, "Control is delegated on an OU or the domain."));
        }

        if (!DaclReads.CanWriteDacl(target))
        {
            issues.Add(Error(IssueCodes.SecurityNotWritable, "The permissions of the object may not be changed."));
        }

        var tier0 = DelegationTier0.IsTier0Location(target.DistinguishedName, domain);
        if (!tier0)
        {
            try
            {
                tier0 = await DelegationTier0.HoldsTier0Async(_reader, target.DistinguishedName, domain, cancellationToken).ConfigureAwait(false);
                notChecked |= domain.DomainSid is null;
            }
            catch (DirectoryException)
            {
                cancellationToken.ThrowIfCancellationRequested(); // a failure after Stop is the stop
                notChecked = true;
            }
        }

        if (tier0)
        {
            issues.Add(Warning(IssueCodes.DelegationTier0Target, "The object is Tier 0 or holds Tier 0 objects.", target.Name));
            typed = true;
        }

        if (notChecked)
        {
            issues.Add(Warning(IssueCodes.DelegationTier0NotChecked, "The Tier 0 checks could not run."));
            typed = true;
        }

        var changes = new List<PlannedChange>();
        var wanted = DelegationTaskCatalog.Entries(tasks, trustees);
        if (wanted.Count > 0
            && await AclPlanning.PlanAsync(_reader, target.DistinguishedName, new AclChange(wanted, []) { KeepsOrder = true }, cancellationToken)
                .ConfigureAwait(false) is { } step)
        {
            changes.Add(ExpectingPlanned(step));
        }

        return Result([Object(target, changes, issues)], typed);
    }

    /// <summary>
    /// Removes the chosen entries, one step per object: the DACL is read again and an entry that is gone is not planned. A
    /// removed entry takes every identical explicit entry with it. Rows that are not removable are left out. A Group Policy
    /// object is refused with an error: its SYSVOL folder follows its permissions only through its own permission tabs.
    /// </summary>
    /// <param name="entries">Rows of a review.</param>
    /// <param name="names">The principal names of the review by SID, for the preview.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public async Task<DelegationPlan> PlanRemoveAsync(
        IReadOnlyList<DelegationEntry> entries, IReadOnlyDictionary<string, ResolvedPrincipal>? names, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var groups = entries.Where(e => e.Removable && e.Ace is not null)
            .GroupBy(e => DistinguishedName.KeyOf(e.ObjectDn))
            .ToList();
        if (groups.Count == 0)
        {
            return Result([], typed: false);
        }

        var domain = await DelegationDomain.ReadAsync(_reader, cancellationToken).ConfigureAwait(false);
        var objects = new List<ObjectPlan>();
        var typed = false;
        foreach (var group in groups)
        {
            var dn = group.First().ObjectDn;
            var current = await DaclReads.GetAsync(_reader, dn, ObjectAttributes, Parts, cancellationToken).ConfigureAwait(false);
            if (current is null)
            {
                objects.Add(Missing(dn));
                continue;
            }

            // A review offers no removal there; this refuses the rows of any other caller.
            if (DelegationReviewReader.IsGroupPolicy(current))
            {
                var refused = Error(IssueCodes.DelegationGroupPolicy, "The permissions of a Group Policy object are changed in its own tabs.", current.Name);
                objects.Add(Object(current, [], [refused]) with { Kind = ObjectKind.GroupPolicyContainer });
                continue;
            }

            var removed = new List<AceSpec>();
            foreach (var entry in group)
            {
                if (AceSpec.FromAce(entry.Ace!) is { } spec && !removed.Any(r => r.SameAce(spec)))
                {
                    removed.Add(spec with { TrusteeName = NameOf(names, spec.TrusteeSid) });
                }
            }

            var issues = new List<ValidationIssue>();
            if (!DaclReads.CanWriteDacl(current))
            {
                issues.Add(Error(IssueCodes.SecurityNotWritable, "The permissions of the object may not be changed."));
            }

            var changes = new List<PlannedChange>();
            if (await AclPlanning.PlanAsync(_reader, current.DistinguishedName, new AclChange([], removed) { KeepsOrder = true }, cancellationToken)
                .ConfigureAwait(false) is { } step)
            {
                changes.Add(ExpectingPlanned(step));
            }

            if (current.GetInt32(Attr.AdminCount) == 1)
            {
                issues.Add(Warning(IssueCodes.AdminSdHolder, "Protected by AdminSDHolder."));
            }

            if (group.Any(e => e.IsTier0) || DelegationTier0.IsTier0Object(current, domain))
            {
                issues.Add(Warning(IssueCodes.DelegationTier0Object, "The object is Tier 0.", current.Name));
                typed = true;
            }

            foreach (var sid in removed.Select(r => r.TrusteeSid).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(sid => !sid.StartsWith("S-1-5-21-", StringComparison.OrdinalIgnoreCase)))
            {
                issues.Add(Warning(IssueCodes.DelegationNonDomainTrustee, "A trustee is not a domain principal.", NameOf(names, sid) ?? sid));
                typed = true;
            }

            objects.Add(Object(current, changes, issues));
        }

        return Result(objects, typed);
    }

    private static PlannedChange ExpectingPlanned(PlannedChange step) => step with { Acl = step.Acl! with { ExpectsPlanned = true } };

    private static ObjectPlan Object(DirectoryObject obj, IReadOnlyList<PlannedChange> changes, IReadOnlyList<ValidationIssue> issues) => new()
    {
        DistinguishedName = obj.DistinguishedName,
        DisplayName = obj.Name,
        Kind = obj.Kind,
        ObjectClasses = obj.GetStrings(Attr.ObjectClass),
        Changes = changes,
        Issues = issues,
    };

    private static ObjectPlan Missing(string dn) => new()
    {
        DistinguishedName = dn,
        DisplayName = DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? parsed.Name : dn,
        Issues = [Error(IssueCodes.NotFound, "The object does not exist.")],
    };

    private static string? NameOf(IReadOnlyDictionary<string, ResolvedPrincipal>? names, string sid)
    {
        if (names is null || !names.TryGetValue(sid, out var principal))
        {
            return null;
        }

        // Without a domain (a well-known principal named by the caller) the name stands alone.
        var account = principal.AccountName ?? principal.Name;
        return principal.Domain.Length == 0 ? account : principal.Domain + "\\" + account;
    }

    private static ValidationIssue Error(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Error, code, message) { Arguments = arguments };

    private static ValidationIssue Warning(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Warning, code, message) { Arguments = arguments };

    private DelegationPlan Result(IReadOnlyList<ObjectPlan> objects, bool typed) => new(
        new ChangePlan { Objects = objects, CreatedAt = _timeProvider.GetUtcNow(), Server = _reader.Info.Server },
        typed);
}
