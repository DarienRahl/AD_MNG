using AdMng.Presentation.Changes;

namespace AdMng.Presentation.Tests.PowerShell;

/// <summary>
/// The preview window of the pending plan: records the view model, lets the test play the operator while it is "open", and
/// says it closed when that is done.
/// </summary>
internal sealed class FakePendingPlanDialogs : IPendingPlanDialogs
{
    private readonly TaskCompletionSource<ChangePlanPreviewViewModel> _opened = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The previews that were opened, in order.</summary>
    public List<ChangePlanPreviewViewModel> Shown { get; } = [];

    /// <summary>What the operator does while the preview is open (null: closes it at once).</summary>
    public Func<ChangePlanPreviewViewModel, Task>? Operator { get; set; }

    /// <summary>Completes with the first preview that is opened.</summary>
    public Task<ChangePlanPreviewViewModel> Opened => _opened.Task;

    public async Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview)
    {
        Shown.Add(preview);
        _opened.TrySetResult(preview);
        if (Operator is { } act)
        {
            await act(preview);
        }

        return preview.ChangedDirectory;
    }
}
