using System.ComponentModel;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.CopyUser;

// Next, the preview and closing (docs/dev/p3-copy-user.md 5, 7). Every write goes through the change plan preview (rule 5).
public sealed partial class CopyUserViewModel
{
    // A user exists because of this window (cleared when the undo deleted it).
    private bool _accountExists;
    private bool _planUsesGeneratedPassword;
    private bool _createdWithGeneratedPassword;
    private string _createdName = string.Empty;

    /// <summary>The change plan of the last <em>Next</em> (preview, execution, results, undo), or null on the Details step.</summary>
    [ObservableProperty]
    public partial ChangePlanPreviewViewModel? Preview { get; private set; }

    /// <summary>The DN of the created account, or null (the dialog's caller may show it).</summary>
    public string? CreatedDn { get; private set; }

    /// <summary>
    /// Checks the account once more (every name read again) and builds the change plan. The typed password is read here and
    /// nowhere else; the plan copies it. What is missing or wrong is said in the status line and nothing is planned.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task NextAsync()
    {
        var session = Session;
        if (session is null || _template is null)
        {
            return;
        }

        if (!HasPersonName)
        {
            NotCreated(L.CopyUser.NameRequired, Localizer[L.CopyUser.NameRequired]);
            return;
        }

        if (HasExpiry && ExpiryDate is null)
        {
            NotCreated(L.BulkCreate.ExpiryDateRequired, Localizer[L.BulkCreate.ExpiryDateRequired]);
            return;
        }

        if (ChosenExpiry() is { } expires && expires <= Services.Time.GetUtcNow())
        {
            NotCreated(L.BulkCreate.ExpiryInPast, Localizer[L.BulkCreate.ExpiryInPast]);
            return;
        }

        var generated = HasGeneratedPassword;
        string? typed = null;
        if (!generated)
        {
            typed = PasswordInput?.GetPassword() ?? string.Empty;
            if (!string.Equals(typed, ConfirmPasswordInput?.GetPassword() ?? string.Empty, StringComparison.Ordinal))
            {
                NotCreated(L.Batch.PasswordMismatch, Localizer[L.Batch.PasswordMismatch]);
                return;
            }

            if (typed.Length == 0 && !AccountDisabled)
            {
                NotCreated(L.CopyUser.PasswordRequired, Localizer[L.CopyUser.PasswordRequired]);
                return;
            }
        }

        _computeDebouncer.Cancel();
        IsComputing = false;
        IsBusy = true;
        try
        {
            await PlanAsync(session, generated, typed).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.CopyUser.NotCreated], Errors.Translate(ex), null, code),
                new PageStatusLog(L.CopyUser.NotCreated).WithCode(code)));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task PlanAsync(IDirectorySession session, bool generated, string? typed)
    {
        using var checking = Status.Begin(Localizer[L.CopyUser.Checking], new PageStatusLog(L.CopyUser.Checking));
        var token = checking.Token;
        UserCopyComputation computation;
        try
        {
            // Always before the plan is built: nothing is taken from what was read while the operator typed.
            _lookups.Refresh();
            var request = BuildRequest(setPassword: generated || typed is { Length: > 0 });
            computation = await Task.Run(() => _planner.ComputeAsync(session, request, _lookups, null, token), token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (checking.IsCancelling)
            {
                CheckStopped(checking);
            }

            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            checking.CompleteError(
                PageStatusText.Failure(Localizer[L.CopyUser.CheckFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.CopyUser.CheckFailed).WithCode(code));
            return;
        }

        // Only the session the check was made in gets the plan (rule 4), never one that took its place meanwhile.
        if (checking.IsEnded || IsDisposed || !ReferenceEquals(Session, session))
        {
            return;
        }

        if (checking.IsCancelling)
        {
            // Stop came while the check finished all the same: nothing is planned.
            CheckStopped(checking);
            return;
        }

        Apply(computation);
        if (computation.HasRunErrors || computation.Rows[0].Status == BulkRowStatus.Error)
        {
            var reasons = string.Join(" ", Messages.Where(m => m.Severity == IssueSeverity.Error).Select(m => m.Text));
            checking.CompleteAttention(
                PageStatusText.Failure(Localizer[L.CopyUser.NotCreated], reasons), new PageStatusLog(L.CopyUser.NotCreated));
            return;
        }

        var password = generated ? (_generated is { } held ? Text(held) : null) : typed is { Length: > 0 } ? typed : null;
        if (generated && password is null)
        {
            return;
        }

        var title = Localizer.Format(L.CopyUser.ChangeTitle, computation.Rows[0].Row.Value(Attr.Cn) ?? string.Empty, TemplateName);
        var plan = _planner.BuildPlan(computation, password, title);
        if (plan.ExecutableCount == 0)
        {
            var reasons = plan.Objects
                .SelectMany(o => o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)))
                .Where(i => i.Severity == IssueSeverity.Error)
                .Select(i => Errors.TranslateIssue(i, session.Schema))
                .Distinct(StringComparer.Ordinal);
            checking.CompleteAttention(
                PageStatusText.Failure(Localizer[L.CopyUser.NotCreated], string.Join(" ", reasons)), new PageStatusLog(L.CopyUser.NotCreated));
            return;
        }

        checking.Dispose();
        ShowPreview(plan, title, generated);
    }

    private void CheckStopped(OperationScope checking) =>
        checking.CompleteAttention(Localizer[L.CopyUser.CheckStopped], new PageStatusLog(L.CopyUser.CheckStopped));

    private void NotCreated(string reasonKey, string reason) => Status.Show(PageStatus.Attention(
        PageStatusText.Failure(Localizer[L.CopyUser.NotCreated], reason), new PageStatusLog(reasonKey)));

    /// <summary>Back to the fields (not while the plan runs, not once the account exists).</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        ClosePreview();
        Status.Front = null;
        Step = CopyUserStep.Details;
        UpdateLasting();
        _lookups.Refresh();
        ScheduleComputation();
    }

    private bool CanGoBack() => Preview is { IsExecutingStep: false } && !_accountExists && !IsSessionEnded;

    /// <summary>Cancel (also Esc): the same close as the title bar's.</summary>
    [RelayCommand]
    private Task CancelAsync() => CloseAfterAskingAsync();

    // The dialog result says whether the account exists. It is read after the close question: that waits for a run that is
    // still writing, which may create the account.
    private async Task CloseAfterAskingAsync()
    {
        if (!IsDisposed && await CanCloseAsync().ConfigureAwait(true) && !IsDisposed)
        {
            RequestClose(_accountExists);
        }
    }

    /// <summary>An account created with a generated password that was never shown or copied: closing loses the password.</summary>
    protected override async Task<bool> CanCloseCoreAsync() =>
        !(_createdWithGeneratedPassword && !_handedOut)
        || await Services.Dialogs.ConfirmAsync(
            WindowTitle, Localizer.Format(L.CopyUser.DiscardPassword, _createdName), destructive: true).ConfigureAwait(true);

    private void ShowPreview(ChangePlan plan, string title, bool generated)
    {
        ClosePreview();
        var preview = new ChangePlanPreviewViewModel(Services, _engines, new ChangePlanPreviewRequest(plan, title)
        {
            Notes = generated ? [Localizer[L.CopyUser.GeneratedNote]] : [],
        });
        _planUsesGeneratedPassword = generated;
        preview.PropertyChanged += OnPreviewPropertyChanged;
        preview.CloseRequested += OnPreviewCloseRequested;
        Preview = preview;
        Step = CopyUserStep.Preview;
        UpdateLasting();

        // The line is the preview's: its execution is what the close question looks at.
        Status.Front = preview.Status;
    }

    private void ClosePreview()
    {
        if (Preview is not { } preview)
        {
            return;
        }

        preview.PropertyChanged -= OnPreviewPropertyChanged;
        preview.CloseRequested -= OnPreviewCloseRequested;
        Preview = null;
        preview.Dispose();
    }

    private void OnPreviewPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is not ChangePlanPreviewViewModel preview || !ReferenceEquals(preview, Preview))
        {
            return;
        }

        if (e.PropertyName == nameof(ChangePlanPreviewViewModel.Result) && preview.Result is { } result)
        {
            RecordOutcome(preview, result);
        }

        if (e.PropertyName is nameof(ChangePlanPreviewViewModel.Result) or nameof(ChangePlanPreviewViewModel.Step))
        {
            BackCommand.NotifyCanExecuteChanged();
        }
    }

    // The preview's own Close: the window closes, after its own question about the password.
    private void OnPreviewCloseRequested(object? sender, bool? e) => _ = CloseAfterAskingAsync();

    private void RecordOutcome(ChangePlanPreviewViewModel preview, BatchResult result)
    {
        if (preview.IsRollbackPreview)
        {
            if (result.Objects.SelectMany(o => o.Changes).Any(c => c.Succeeded && c.Change.Action == ChangeAction.Delete))
            {
                _accountExists = false;
                _createdWithGeneratedPassword = false;
                CreatedDn = null;
            }

            return;
        }

        var created = result.Objects.FirstOrDefault(o => o.Changes.Any(c => c.Succeeded && c.Change.Action == ChangeAction.Create));
        if (created is null)
        {
            return;
        }

        _accountExists = true;
        CreatedDn = created.FinalDn;
        _createdName = created.Plan.DisplayName;
        _createdWithGeneratedPassword = _planUsesGeneratedPassword
            && created.Changes.Any(c => c.Succeeded && c.Change.Action == ChangeAction.ResetPassword);
        ClearPasswordBoxes();
    }
}
