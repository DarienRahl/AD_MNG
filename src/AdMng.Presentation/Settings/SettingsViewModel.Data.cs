using System.Text;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Shell;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Settings;

/// <summary>
/// <em>Saved data</em> and the links of the settings window (design note docs/dev/v5-settings.md D12, D13, D15): export of the
/// saved settings, import into the draft, the settings folder, and the link cards that close the window - through the
/// unsaved-changes question - and hand their palette command to the connection window, which runs it.
/// </summary>
public sealed partial class SettingsViewModel
{
    private readonly IAppPaths? _paths;
    private readonly IFolderLauncher? _folders;

    /// <summary>
    /// The export's box <em>E-mail: sender and server</em> (D15): the operator's own addresses and the SMTP server, ticked by
    /// default.
    /// </summary>
    [ObservableProperty]
    public partial bool ExportMailSender { get; set; } = true;

    /// <summary>The export's box <em>Connections (domain, server, account name – never a password)</em>, unticked by default.</summary>
    [ObservableProperty]
    public partial bool ExportConnections { get; set; }

    /// <summary>Why <em>Export…</em> is disabled: it writes the saved settings, so unsaved changes come first (D15); else null.</summary>
    public string? ExportBlockedText => UnsavedCount > 0 ? Localizer[L.Settings.Transfer.SaveFirst] : null;

    /// <summary>The folder of <c>settings.json</c> on this computer (<em>Settings folder</em>, D13), or null in a host without one.</summary>
    public string? SettingsFolder => _paths?.SettingsDirectory;

    /// <summary>
    /// The palette command a link card asked for (<c>tools.savedFilters</c>), set when the window closed for it; the connection
    /// window runs it when it can (D12). Null after any other close.
    /// </summary>
    public string? LinkCommandId { get; private set; }

    /// <summary>
    /// <em>Export…</em> (D15): the saved settings of <em>Preferences and configuration</em>, and of the groups whose boxes are
    /// ticked, into a JSON file the operator chooses. Never a library, remembered state, a trust decision, the Watchdog address
    /// or a password.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (!CanExport())
        {
            return;
        }

        var title = Localizer[SettingsCatalog.Card(ExportCardId).TitleKey];
        var date = DateOnly.FromDateTime(Services.Time.GetLocalNow().DateTime);
        var path = await Services.Files.SaveFileAsync(title, SettingsTransfer.DefaultFileName(date), [JsonFilter()]).ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        var groups = SettingsTransfer.Groups(ExportMailSender, ExportConnections);
        var json = SettingsTransfer.Export(Services.Settings.Current, groups, AppVersion.Version, _features);
        try
        {
            await File.WriteAllTextAsync(path, json, new UTF8Encoding(false)).ConfigureAwait(true);
            Status.Show(PageStatus.Done(
                Localizer.Format(L.Settings.Transfer.Exported, Path.GetFileName(path)),
                new PageStatusLog(L.Settings.Transfer.Exported, SettingsTransfer.Exported(groups, _features).Count)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            var code = ResultCode.Of(ex);
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.Settings.Transfer.ExportFailed], Services.Errors.Translate(ex), null, code),
                new PageStatusLog(L.Settings.Transfer.ExportFailed).WithCode(code)));
        }
    }

    private bool CanExport() => UnsavedCount == 0;

    /// <summary>
    /// <em>Import…</em> (D15): a settings file of the program puts the values of its groups into the draft - not saved yet;
    /// Save writes them, Cancel drops them. A file over 5 MB or of another format is refused. Waits, like a reset, while a
    /// section shows a value that is not valid.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanReset))]
    private async Task ImportAsync()
    {
        if (!CanReset())
        {
            return;
        }

        var title = Localizer[SettingsCatalog.Card(ImportCardId).TitleKey];
        var path = await Services.Files.OpenFileAsync(title, [JsonFilter()]).ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        SettingsImportResult result;
        try
        {
            var file = await SettingsTransfer.ReadAsync(path).ConfigureAwait(true);
            if (IsDisposed || !CanReset())
            {
                return;
            }

            var draft = Collect();
            result = SettingsTransfer.Apply(file, draft, _features);
            if (result.Changed.Count > 0)
            {
                Load(draft);
            }
        }
        catch (SettingsFileException ex)
        {
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.Settings.Transfer.ImportFailed], Localizer.Format(L.Settings.Transfer.NotASettingsFile, Localizer[L.App.ShortTitle])),
                new PageStatusLog(L.Settings.Transfer.NotASettingsFile, (long)ex.Problem)));
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            var code = ResultCode.Of(ex);
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.Settings.Transfer.ImportFailed], Services.Errors.Translate(ex), null, code),
                new PageStatusLog(L.Settings.Transfer.ImportFailed).WithCode(code)));
            return;
        }

        var text = result.Changed.Count > 0
            ? Localizer.Format(L.Settings.Transfer.Imported, result.Changed.Count, result.CategoryCount)
            : Localizer[L.Settings.Transfer.ImportedNothing];
        var key = result.Changed.Count > 0 ? L.Settings.Transfer.Imported : L.Settings.Transfer.ImportedNothing;
        var log = new PageStatusLog(key, result.Changed.Count, result.CategoryCount);
        Status.Show(result.TrustFallback
            ? PageStatus.Attention($"{text} {Localizer[L.Settings.Transfer.TrustNote]}", log)
            : PageStatus.Done(text, log));
    }

    /// <summary><em>Open folder</em> of <em>Settings folder</em> (D13): the folder of <c>settings.json</c> in the file manager.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenSettingsFolder))]
    private void OpenSettingsFolder()
    {
        if (CanOpenSettingsFolder() && !_folders!.Open(SettingsFolder!))
        {
            Status.Show(PageStatus.Error(Localizer[L.Settings.Transfer.FolderNotOpened], new PageStatusLog(L.Settings.Transfer.FolderNotOpened)));
        }
    }

    private bool CanOpenSettingsFolder() => _folders is not null && !string.IsNullOrEmpty(SettingsFolder);

    /// <summary>
    /// A link card (D12): the window closes - asking first about unsaved changes, as Cancel does - and the connection window
    /// runs <paramref name="commandId"/> (a palette command, <c>tools.accountReview</c>) when it can. Declined: the window stays.
    /// </summary>
    [RelayCommand]
    private async Task OpenLinkAsync(string? commandId)
    {
        if (string.IsNullOrWhiteSpace(commandId) || IsDisposed)
        {
            return;
        }

        // The close of Cancel: the question about unsaved changes first. Declined, the window stays and a later close runs nothing.
        LinkCommandId = commandId;
        if (await CanCloseAsync().ConfigureAwait(true) && !IsDisposed)
        {
            RequestClose(false);
        }
        else
        {
            LinkCommandId = null;
        }
    }

    /// <summary>The card of <em>Export settings</em>.</summary>
    private const string ExportCardId = "data.export";

    /// <summary>The card of <em>Import settings</em>.</summary>
    private const string ImportCardId = "data.import";

    private FileFilter JsonFilter() => new(Localizer[L.Files.JsonFilter], "*.json");

    partial void OnUnsavedCountChanged(int value)
    {
        OnPropertyChanged(nameof(ExportBlockedText));
        ExportCommand.NotifyCanExecuteChanged();
    }
}
