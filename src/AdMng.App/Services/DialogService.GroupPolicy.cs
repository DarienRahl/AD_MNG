using AdMng.Presentation.Changes;
using AdMng.Presentation.GroupPolicy;
using AdMng.Presentation.GroupPolicy.AdministrativeTemplates;
using AdMng.Presentation.GroupPolicy.Copy;
using Microsoft.Win32;

namespace AdMng.App.Services;

/// <summary>
/// The Group Policy windows of the connection window (K2, design note docs/dev/k-computers-and-gpo.md 5.2): the change
/// plan preview, the name dialog, the GPO picker, backup / restore / import, the WMI filter editor (modal) and the
/// comparison (modeless). Every window is owned by the connection's windows and disposes its view model when it closes.
/// </summary>
public sealed partial class DialogService : IGroupPolicyDialogs
{
    public Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModal(preview);
            return preview.ChangedDirectory;
        });
    }

    public Task<bool> ShowNewGpoAsync(NewGpoViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        return OnUiThreadAsync(() => ShowWindowModal(dialog) && dialog.Result is not null);
    }

    public Task<bool> ShowGpoPickerAsync(GpoPickerViewModel picker)
    {
        ArgumentNullException.ThrowIfNull(picker);
        return OnUiThreadAsync(() => ShowWindowModal(picker) && picker.Result.Count > 0);
    }

    public Task<bool> ShowBackupAsync(GpoBackupViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        return OnUiThreadAsync(() => ShowWindowModal(dialog) | dialog.ChangedDirectory);
    }

    public Task ShowComparisonAsync(GpoComparisonViewModel comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        return OnUiThreadAsync(() =>
        {
            _tools.ShowGpoComparison(comparison);
            return true;
        });
    }

    public Task<bool> ShowWmiFilterEditorAsync(WmiFilterEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        return OnUiThreadAsync(() => ShowWindowModal(editor) && editor.Result is not null);
    }

    public Task<bool> ShowCentralStoreUpdateAsync(CentralStoreUpdateViewModel update)
    {
        ArgumentNullException.ThrowIfNull(update);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModal(update);
            return update.ChangedStore;
        });
    }

    /// <summary>How long a picker waits to hear that the folder it should open in exists.</summary>
    private static readonly TimeSpan StartFolderWait = TimeSpan.FromSeconds(2);

    public Task<bool> ShowCopySettingsAsync(GpoCopySettingsViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        return OnUiThreadAsync(() => ShowWindowModal(dialog) && dialog.Confirmed);
    }

    /// <summary>The system folder picker (the only place a backup may go: a folder the operator chooses, rule 1).</summary>
    public async Task<string?> PickFolderAsync(string title, string? initialFolder)
    {
        var start = await StartFolderAsync(initialFolder).ConfigureAwait(true);
        string? folder = null;
        await OnUiThreadAsync(() =>
        {
            var dialog = new OpenFolderDialog { Title = title, Multiselect = false };
            if (start is not null)
            {
                dialog.InitialDirectory = start;
            }

            var owner = _windows.GetOwner();
            if ((owner is null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true)
            {
                folder = dialog.FolderName;
            }

            return folder is not null;
        }).ConfigureAwait(true);
        return folder;
    }

    /// <summary>
    /// The folder a file or folder picker opens in: <paramref name="folder"/> when it exists and says so in time, else null (the
    /// system then chooses). Asked off the UI thread and only briefly: a share that does not answer would otherwise hold the
    /// program for as long as the network waits, here and again inside the picker.
    /// </summary>
    private static async Task<string?> StartFolderAsync(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return null;
        }

        try
        {
            var exists = Task.Run(() => System.IO.Directory.Exists(folder));
            return await exists.WaitAsync(StartFolderWait).ConfigureAwait(false) ? folder : null;
        }
        catch (TimeoutException)
        {
            return null;
        }
    }
}
