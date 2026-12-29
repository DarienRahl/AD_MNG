using AdMng.Core.Batch;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Changes;

/// <summary>
/// The passwords the plan generated (<see cref="ChangePlanPreviewRequest.GeneratedPasswordObjects"/>,
/// docs/dev/r2b-powershell-create.md 5): listed after the execution of the given plan, shown masked, copied through the
/// protected clipboard, exported after a warning. They live only as long as the window (CLAUDE.md rule 2), and closing
/// before one of them was taken asks first. An undo does not replace the list. A typed password is never listed.
/// </summary>
public sealed partial class ChangePlanPreviewViewModel
{
    private BatchResult? _passwordResult;
    private bool _passwordsExported;

    /// <summary>One row for each succeeded password step of an object whose password the plan generated.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGeneratedPasswords))]
    [NotifyCanExecuteChangedFor(nameof(ExportPasswordsCommand))]
    public partial IReadOnlyList<PasswordResultViewModel> GeneratedPasswords { get; private set; } = [];

    /// <summary>There are passwords to hand out: the window shows their tab.</summary>
    public bool HasGeneratedPasswords => GeneratedPasswords.Count > 0;

    /// <summary>A generated password was neither shown, copied nor exported (closing asks first).</summary>
    public bool HasUnsavedGeneratedPasswords => !_passwordsExported && GeneratedPasswords.Any(r => !r.WasHandedOut);

    /// <summary>
    /// Generated passwords exist only in this window: closing without taking them leaves unknown passwords. A close during the
    /// execution asks this after the execution ended, when the list is there.
    /// </summary>
    protected override async Task<bool> CanCloseCoreAsync() =>
        !HasUnsavedGeneratedPasswords
        || await Services.Dialogs.ConfirmAsync(WindowTitle, Localizer[L.Batch.DiscardPasswords], destructive: true).ConfigureAwait(true);

    [RelayCommand]
    private void CopyPassword(PasswordResultViewModel? row)
    {
        // Kept out of clipboard history and cloud clipboard, cleared after a while. When the clipboard was busy the
        // password was not handed out (the clipboard service warns the operator).
        if (row?.Password is { } password && Services.Clipboard.SetSecret(password))
        {
            row.WasHandedOut = true;
            Services.Notifications.Show(NotificationSeverity.Info, Localizer[L.ResetPassword.PasswordCopied]);
        }
    }

    /// <summary>
    /// The result report of the execution, with the generated passwords after an explicit warning (without them when the
    /// operator declines). A password the operator typed is never written.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasGeneratedPasswords))]
    private async Task ExportPasswordsAsync()
    {
        if (_passwordResult is not { } result)
        {
            return;
        }

        var include = await Services.Dialogs.ConfirmAsync(
            Localizer[L.Batch.ExportPasswordsTitle], Localizer[L.Batch.ExportPasswordsWarning], destructive: true).ConfigureAwait(true);
        var title = Localizer[L.Batch.ExportResults];
        var path = await Services.Files.SaveFileAsync(
            title, $"new-passwords-{Services.Time.GetLocalNow():yyyyMMdd-HHmm}.csv", [new FileFilter(Localizer[L.Files.CsvFilter], "*.csv")])
            .ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        try
        {
            var format = Services.CsvExport;
            var schema = OpenedSessionSchema;
            await CsvFiles.WriteAsync(path, format.Encoding, writer =>
            {
                if (include)
                {
                    _engines.Reports.WriteWithPasswordsOf(writer, result, _request.GeneratedPasswordObjects, format.Delimiter, schema);
                }
                else
                {
                    _engines.Reports.Write(writer, result, includePasswords: false, format.Delimiter, schema);
                }
            }).ConfigureAwait(true);
            _passwordsExported |= include;
            Services.Notifications.Show(NotificationSeverity.Success, Localizer.Format(L.Batch.Exported, Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await Services.Dialogs.ShowErrorAsync(title, Errors.Translate(ex)).ConfigureAwait(true);
        }
    }

    /// <summary>The passwords of the execution of the given plan.</summary>
    private void HandOutPasswords(BatchResult result)
    {
        if (_request.GeneratedPasswordObjects.Count == 0)
        {
            return;
        }

        _passwordResult = result;
        GeneratedPasswords = PasswordRows(result);
    }

    /// <summary>The rows again, in the new language, with what was shown and taken.</summary>
    private void RefreshPasswords()
    {
        if (_passwordResult is not { } result)
        {
            return;
        }

        var before = GeneratedPasswords;
        var rows = PasswordRows(result);
        for (var i = 0; i < rows.Length && i < before.Count; i++)
        {
            rows[i].IsRevealed = before[i].IsRevealed;
            rows[i].WasHandedOut |= before[i].WasHandedOut;
        }

        GeneratedPasswords = rows;
    }

    private void ForgetPasswords()
    {
        _passwordResult = null;
        GeneratedPasswords = [];
    }

    private PasswordResultViewModel[] PasswordRows(BatchResult result)
    {
        var rows = new List<PasswordResultViewModel>();
        foreach (var obj in result.Objects)
        {
            if (obj.Plan.ObjectGuid is not { } guid || !_request.GeneratedPasswordObjects.Contains(guid)
                || obj.Changes.FirstOrDefault(c => c.Succeeded && c.Change.Action == ChangeAction.ResetPassword)?.Change.Password is not { } password)
            {
                continue;
            }

            // A later step may have failed (the account is then not enabled): the row says why, the password is set all the same.
            var failed = obj.Changes.FirstOrDefault(c => !c.Succeeded);
            var message = failed is null ? string.Empty : TranslateFailure(Localizer, Errors, failed.ErrorKind, failed.ErrorMessage);
            rows.Add(new PasswordResultViewModel(obj.Plan.DisplayName, obj.FinalDn, obj.Status == ObjectResultStatus.Succeeded, message, password));
        }

        return [.. rows];
    }
}
