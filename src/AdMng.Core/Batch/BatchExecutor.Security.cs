using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Security;

namespace AdMng.Core.Batch;

/// <summary><see cref="ChangeAction.ModifySecurity"/>: a delta on the DACL (K1 design note 3.1).</summary>
public sealed partial class BatchExecutor
{
    /// <summary>The SD flags of a DACL write: owner, group and SACL are left as they are.</summary>
    private static readonly ModifyOptions DaclWrite = new() { SecurityDescriptorFlags = SecurityDescriptorRights.Dacl };

    /// <summary>The message of a DACL step whose entries changed after the preview (starts with <see cref="ConflictMessagePrefix"/>).</summary>
    private const string PermissionsConflictMessage = ConflictMessagePrefix + ". The permissions of the object changed after the preview.";

    private sealed partial class Run
    {
        /// <summary>
        /// Reads nTSecurityDescriptor (SD flags owner, group, DACL – no SACL), applies the step's ACE delta to the DACL as it
        /// is NOW and writes the DACL-only result with the SD flags control DACL_SECURITY_INFORMATION. There is no
        /// compare-and-swap for descriptors: the delta is re-applied to the fresh DACL (also on a retry), so ACL changes
        /// made by others meanwhile are kept. A delta that changes nothing writes nothing. A
        /// <see cref="AclChange.ReplacesExplicit"/> delta also removes the explicit ACEs read that it does not add. What
        /// actually changed the DACL is the result's <see cref="ChangeResult.AppliedAcl"/>. A step of a permission option
        /// (<see cref="PlannedChange.AceRequirements"/>) reads the DACL only and computes the delta again from it, so the
        /// wanted state is reached whatever the DACL holds by then. An <see cref="AclChange.ExpectsPlanned"/> delta that
        /// would change the DACL fails as a conflict when the explicit entries are not those of the preview.
        /// </summary>
        private async Task<StepOutcome> ModifySecurityAsync(PlannedChange change, string dn)
        {
            var requirements = change.AceRequirements;
            if (change.Acl is not { IsEmpty: false } && requirements.Count == 0)
            {
                return Invalid(change, "The security step has no ACE to add or remove.");
            }

            AclChange? applied = null;
            AclChange? tried = null;
            var attempted = await InvokeAsync(change.Action, async () =>
            {
                var current = (requirements.Count > 0
                        ? await DaclReads.GetAsync(_session, dn, [Attr.NtSecurityDescriptor], CancellationToken.None).ConfigureAwait(false)
                        : await _session.GetAsync(dn, [Attr.NtSecurityDescriptor], CancellationToken.None).ConfigureAwait(false))
                    ?? throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The object does not exist.");
                var descriptor = current.GetBytes(Attr.NtSecurityDescriptor)
                    ?? throw new DirectoryException(DirectoryErrorKind.AccessDenied, "The permissions of the object cannot be read.");
                DaclEditResult edited;
                try
                {
                    var delta = requirements.Count > 0 ? PermissionOptionRules.Delta(descriptor, requirements)
                        : change.Acl!.ReplacesExplicit ? ExactDelta(descriptor, change.Acl)
                        : change.Acl;
                    edited = DaclEditor.Apply(descriptor, delta);
                }
                catch (FormatException ex)
                {
                    throw new DirectoryException(DirectoryErrorKind.InvalidSyntax, "The security descriptor of the object cannot be edited.", ex);
                }

                tried = edited.Applied;
                if (edited.Changed)
                {
                    if (requirements.Count == 0 && change.Acl is { ExpectsPlanned: true } planned && !IsAsPlanned(descriptor, planned))
                    {
                        throw new DirectoryException(DirectoryErrorKind.NoSuchAttribute, PermissionsConflictMessage);
                    }

                    // Kept before the write: a write that timed out may have reached the DC, and its retry finds nothing to do.
                    applied = Union(applied, edited.Applied);
                    await _session.ModifyAsync(
                        dn,
                        [AttributeModification.Replace(Attr.NtSecurityDescriptor, edited.Descriptor)],
                        DaclWrite,
                        CancellationToken.None).ConfigureAwait(false);
                }

                return true;
            }).ConfigureAwait(false);
            var outcome = ToOutcome(change, attempted);
            if (outcome.Result.Succeeded)
            {
                return outcome with { Result = outcome.Result with { AppliedAcl = applied ?? new AclChange([], []) } };
            }

            // A failed exact or recomputed delta is audited with what it tried, which the planned delta does not list.
            return (change.Acl?.ReplacesExplicit == true || requirements.Count > 0) && tried is not null
                ? outcome with { TriedAcl = tried }
                : outcome;
        }

        /// <summary>The explicit allow and deny entries of the DACL read now are those of the preview (a multiset).</summary>
        private static bool IsAsPlanned(byte[] descriptor, AclChange planned) =>
            DaclEditor.TryReadExplicit(descriptor, out var present)
            && present.Select(a => a.ToAce().ToSummaryValue()).Order(StringComparer.Ordinal)
                .SequenceEqual(planned.PlannedFrom.Order(StringComparer.Ordinal), StringComparer.Ordinal);

        /// <summary>The ACEs applied by two attempts of the same step (each ACE once).</summary>
        private static AclChange Union(AclChange? first, AclChange second) => first is null
            ? second
            : first with
            {
                Added = [.. first.Added, .. second.Added.Where(a => !first.Added.Any(a.SameAce))],
                Removed = [.. first.Removed, .. second.Removed.Where(r => !first.Removed.Any(r.SameAce))],
            };

        /// <summary>The wanted ACEs plus the removal of every explicit ACE read that is not one of them.</summary>
        /// <exception cref="FormatException">The descriptor has no readable DACL.</exception>
        private static AclChange ExactDelta(byte[] descriptor, AclChange wanted) =>
            DaclEditor.TryReadExplicit(descriptor, out var present)
                ? new AclChange(wanted.Added, [.. present.Where(p => !wanted.Added.Any(w => w.SameAce(p)))])
                : throw new FormatException("The DACL cannot be read.");
    }
}
