using AdMng.Presentation.Changes;
using AdMng.Presentation.Pki.Repair;

namespace AdMng.Presentation.Tests.TestDoubles;

/// <summary>
/// The repair windows of the AD CS review (<see cref="IPkiRepairDialogs"/>, which the WPF dialog service implements): the
/// dialog is initialized and played by <see cref="PlayRepair"/> (without it the operator closes it), the plan preview by
/// <see cref="PlayRepairPreview"/> (without it the preview is closed without executing).
/// </summary>
internal sealed partial class ScriptedDialogService : IPkiRepairDialogs
{
    public Func<PkiRepairViewModel, Task>? PlayRepair { get; set; }

    public Func<ChangePlanPreviewViewModel, Task>? PlayRepairPreview { get; set; }

    /// <summary>The repair dialogs shown, in order.</summary>
    public List<PkiRepairViewModel> RepairDialogs { get; } = [];

    /// <summary>The plan previews of the repairs shown, in order.</summary>
    public List<ChangePlanPreviewViewModel> RepairPreviews { get; } = [];

    public async Task<bool> ShowRepairAsync(PkiRepairViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        RepairDialogs.Add(dialog);
        bool? closedWith = null;
        dialog.CloseRequested += (_, result) => closedWith = result;
        await dialog.InitializeAsync();
        if (PlayRepair is { } play)
        {
            await play(dialog);
        }

        return closedWith == true;
    }

    public async Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        RepairPreviews.Add(preview);
        if (PlayRepairPreview is { } play)
        {
            await play(preview);
        }

        return preview.ChangedDirectory;
    }
}
