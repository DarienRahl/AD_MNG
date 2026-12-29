using AdMng.Presentation.Delegation;

namespace AdMng.App.Services;

/// <summary>
/// The delegation windows of the connection window (phase 6, docs/dev/p6-delegation.md 8): the Delegate Control wizard
/// (modal) and the delegation review (modeless, one per connection window). The change plan preview of a removal is the one
/// of the Group Policy windows (<c>ShowPlanPreviewAsync</c>, the same signature), so it is not implemented again here.
/// </summary>
public sealed partial class DialogService : IDelegationDialogs
{
    public async Task<bool> ShowDelegateControlAsync(string containerDn)
    {
        ArgumentNullException.ThrowIfNull(containerDn);
        var changed = false;
        await OnUiThreadAsync(() =>
        {
            var wizard = Factory.CreateDelegateControl(containerDn);
            ShowWindowModal(wizard);

            // Not the window's result: a close by the title bar has none, and entries may be written all the same.
            changed = wizard.ChangedDirectory;
            return changed;
        }).ConfigureAwait(true);
        return changed;
    }

    public Task ShowDelegationReviewAsync(string? containerDn) => OnUiThreadAsync(() =>
    {
        _tools.ShowDelegationReview(containerDn);
        return true;
    });
}
