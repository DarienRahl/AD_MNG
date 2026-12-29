using AdMng.Presentation.Pki.Repair;

namespace AdMng.App.Services;

/// <summary>
/// The repair dialog of the AD CS security review (P3, docs/dev/p3-pki-remediation.md 5): modal, owned by the window the
/// operator works in - the <i>Certyfikaty</i> window, where <i>Napraw…</i> was pressed. The change plan preview it ends in is
/// the one of the Group Policy windows (<c>ShowPlanPreviewAsync</c>, the same signature), so it is not implemented again here.
/// </summary>
public sealed partial class DialogService : IPkiRepairDialogs
{
    public Task<bool> ShowRepairAsync(PkiRepairViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        return OnUiThreadAsync(() => ShowWindowModal(dialog) && dialog.Plan is not null);
    }
}
