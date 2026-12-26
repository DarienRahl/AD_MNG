namespace AdMng.Core.Batch;

/// <summary>When a change plan is confirmed by typing (the batch editor's rule, also for the pending plan).</summary>
public static class ChangePlanRisk
{
    /// <summary>
    /// More executable objects than <paramref name="threshold"/>, or an executable object that is deleted, moved or gets a
    /// password reset.
    /// </summary>
    public static bool NeedsTypedConfirmation(ChangePlan plan, int threshold)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var executable = plan.ExecutableCount;
        if (executable > threshold)
        {
            return true;
        }

        return executable > 0 && plan.Objects.Where(o => !o.HasErrors && !o.IsNoOp)
            .SelectMany(o => o.Changes)
            .Any(c => c.Action is ChangeAction.Delete or ChangeAction.Move or ChangeAction.ResetPassword);
    }
}
