using AdMng.Presentation.Changes;
using AdMng.Presentation.Delegation;

namespace AdMng.Presentation.Tests.TestDoubles;

/// <summary>
/// The delegation windows (<see cref="IDelegationDialogs"/>, which the WPF dialog service implements): the requests are
/// recorded, the plan preview is played by <see cref="PlayDelegationPreview"/> (without it the preview is closed without
/// executing).
/// </summary>
internal sealed partial class ScriptedDialogService : IDelegationDialogs
{
    public Func<ChangePlanPreviewViewModel, Task>? PlayDelegationPreview { get; set; }

    /// <summary>The containers the wizard was opened for, in order.</summary>
    public List<string> DelegateControlRequests { get; } = [];

    /// <summary>The roots the review was opened with, in order.</summary>
    public List<string?> DelegationReviewRequests { get; } = [];

    /// <summary>The plan previews of removals shown, in order.</summary>
    public List<ChangePlanPreviewViewModel> DelegationPreviews { get; } = [];

    public Task<bool> ShowDelegateControlAsync(string containerDn)
    {
        DelegateControlRequests.Add(containerDn);
        return Task.FromResult(false);
    }

    public Task ShowDelegationReviewAsync(string? containerDn)
    {
        DelegationReviewRequests.Add(containerDn);
        return Task.CompletedTask;
    }

    async Task<bool> IDelegationDialogs.ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview)
    {
        DelegationPreviews.Add(preview);
        if (PlayDelegationPreview is { } play)
        {
            await play(preview);
        }

        return preview.ChangedDirectory;
    }
}
