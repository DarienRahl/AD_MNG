using System.Globalization;
using AdMng.Core.Security;

namespace AdMng.Core.Batch.Planning;

/// <summary>
/// The warnings of the delete and move steps about protection from accidental deletion (docs/dev/p5-protection.md 4). All are
/// warnings; a step that already has errors is not read. The names of objects go into the arguments of a finding (they are
/// shown), never into its message.
/// </summary>
internal static class DeletionProtectionPlanning
{
    /// <summary>The object a delete step deletes, and with the subtree every object below it.</summary>
    public static async Task WarnAboutDeleteAsync(PlanningContext context, ObjectPlanDraft draft, StepDraft step)
    {
        if (!context.Options.CheckDeletionProtection || draft.HasErrors)
        {
            return;
        }

        var reader = new DeletionProtectionReader(context.Session);
        switch (await reader.ReadAsync(draft.DistinguishedName, context.CancellationToken).ConfigureAwait(false))
        {
            case DeletionProtectionState.Protected:
                step.Issues.Add(PlanValidation.Warning(IssueCodes.ProtectedFromDeletion,
                    "The object is protected from accidental deletion: the domain controller normally refuses to delete it until the protection is removed."));
                break;
            case DeletionProtectionState.Unreadable:
                step.Issues.Add(Unknown());
                break;
        }

        if (!step.DeleteSubtree)
        {
            return;
        }

        var scan = await reader.ScanBelowAsync(draft.DistinguishedName, progress: null, context.CancellationToken).ConfigureAwait(false);
        if (scan.Protected > 0)
        {
            step.Issues.Add(new ValidationIssue(IssueSeverity.Warning, IssueCodes.ProtectedContent,
                "Objects inside are protected from accidental deletion; deleting the object with its content deletes them too.")
            {
                Arguments = [Count(scan.Protected), scan.NamesText],
            });
        }

        if (scan.Unreadable > 0)
        {
            step.Issues.Add(new ValidationIssue(IssueSeverity.Warning, IssueCodes.ContentProtectionUnknown,
                "The permissions of some objects inside cannot be read, so they may be protected from accidental deletion.")
            {
                Arguments = [Count(scan.Unreadable)],
            });
        }
    }

    /// <summary>The object a move step moves.</summary>
    public static async Task WarnAboutMoveAsync(PlanningContext context, ObjectPlanDraft draft, StepDraft step)
    {
        if (!context.Options.CheckDeletionProtection || draft.HasErrors)
        {
            return;
        }

        var reader = new DeletionProtectionReader(context.Session);
        switch (await reader.ReadAsync(draft.DistinguishedName, context.CancellationToken).ConfigureAwait(false))
        {
            case DeletionProtectionState.Protected:
                step.Issues.Add(PlanValidation.Warning(IssueCodes.ProtectedFromMove,
                    "The object is protected from accidental deletion: the domain controller may refuse to move it."));
                break;
            case DeletionProtectionState.Unreadable:
                step.Issues.Add(Unknown());
                break;
        }
    }

    private static ValidationIssue Unknown() => PlanValidation.Warning(IssueCodes.ProtectionUnknown,
        "The permissions of the object cannot be read, so it may be protected from accidental deletion.");

    private static string Count(int count) => count.ToString(CultureInfo.InvariantCulture);
}
