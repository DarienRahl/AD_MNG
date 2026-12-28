using AdMng.Presentation.Changes;
using AdMng.Presentation.Pki.Repair;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki;

/// <summary>
/// <i>Napraw…</i> of a finding about a certificate template (P3, docs/dev/p3-pki-remediation.md 4 and 5): the repair dialog,
/// then the change plan preview of what it prepared (rule 5: the template name typed, undo); after a write the window's PKI
/// cache is dropped and the check runs again, with the selection on the finding or near its place.
/// </summary>
public sealed partial class PkiSecurityReviewDocumentViewModel
{
    /// <summary>Why the selected finding cannot be repaired here (design note, section 2), null when it can or nothing is selected.</summary>
    public string? RepairHint => SelectedRow?.RepairHint;

    public bool HasRepairHint => RepairHint is not null;

    /// <summary>
    /// A finding about a template that can be repaired, in the result of the current session, with no check running, in a
    /// window that has the repair dialogs.
    /// </summary>
    private bool CanRepair() => Pki.CanRepairTemplates && !IsLoading && SelectedRow is { CanRepair: true }
        && _review is { } review && ReferenceEquals(review.Session, Pki.Sessions.Current);

    /// <summary>"Napraw…": the repairs of the selected finding.</summary>
    [RelayCommand(CanExecute = nameof(CanRepair))]
    private async Task RepairAsync()
    {
        if (!CanRepair() || SelectedRow is not { } row || _review is not { } review
            || Pki.Ui.Dialogs is not IPkiRepairDialogs dialogs || Pki.BatchEngines is not { } engines)
        {
            return;
        }

        var changed = false;
        using (var dialog = new PkiRepairViewModel(Pki, review.Snapshot, review.Expansion, row.Finding))
        {
            // Only in the session the check ran in: the plan is made and executed on its domain controller (rule 4).
            if (!await dialogs.ShowRepairAsync(dialog).ConfigureAwait(true) || dialog.Plan is null
                || IsDisposed || !ReferenceEquals(Pki.Sessions.Current, review.Session))
            {
                return;
            }

            using var preview = new ChangePlanPreviewViewModel(Pki.Ui, engines, dialog.PreviewRequest());
            changed = await dialogs.ShowPlanPreviewAsync(preview).ConfigureAwait(true) | preview.ChangedDirectory;
        }

        if (changed && !IsDisposed)
        {
            Pki.Snapshot.Invalidate();
            await LoadAsync().ConfigureAwait(true);
        }
    }
}
