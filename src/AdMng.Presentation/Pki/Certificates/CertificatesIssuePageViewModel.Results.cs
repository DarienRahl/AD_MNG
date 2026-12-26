using System.Globalization;
using System.Text;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The step <i>Wyniki</i> (docs/dev/p-certificate-services.md 3.3, 3.7): the rows of the connection's issuance session, their
/// actions, the QR code with a ready SMS and the report without passwords.
/// </summary>
public sealed partial class CertificatesIssuePageViewModel
{
    private int _skippedCount;
    private bool _isActing;
    private bool _rowsPending;

    /// <summary>One row per person issued for in this connection window, oldest first.</summary>
    public BulkObservableCollection<IssueResultRowViewModel> Results { get; } = [];

    public bool HasResults => Results.Count > 0;

    /// <summary>"Wystawione: 3; oczekujące: 1; nieudane: 0"; empty without results.</summary>
    [ObservableProperty]
    public partial string ResultsSummary { get; private set; } = string.Empty;

    /// <summary>The people of the last run that were not run (errors, excluded); empty otherwise.</summary>
    [ObservableProperty]
    public partial string SkippedText { get; private set; } = string.Empty;

    /// <summary>The row the QR panel is open for.</summary>
    [ObservableProperty]
    public partial IssueResultRowViewModel? SmsRow { get; private set; }

    /// <summary>The phone number typed for the QR code; never stored, never read from AD.</summary>
    [ObservableProperty]
    public partial string SmsNumber { get; set; } = string.Empty;

    /// <summary>Why the number or the text cannot be used; empty otherwise.</summary>
    [ObservableProperty]
    public partial string SmsNumberProblem { get; private set; } = string.Empty;

    /// <summary><c>SMSTO:&lt;number&gt;:&lt;text&gt;</c> with the password; the view draws it as a QR code in memory only (rule 2).</summary>
    [ObservableProperty]
    public partial string? SmsPayload { get; private set; }

    partial void OnSmsNumberChanged(string value) => BuildSms();

    private void OnRowsChanged(object? sender, EventArgs e)
    {
        if (IsDisposed || _rowsPending)
        {
            return;
        }

        // A run hands its outcomes over one by one: the rows are read once after them, behind the input and the drawing (rule 6).
        _rowsPending = true;
        Services.Dispatcher.InvokeAsync(RefreshFromSession, UiDispatchPriority.Background).Forget();
    }

    private void RefreshFromSession()
    {
        _rowsPending = false;
        if (!IsDisposed)
        {
            RefreshResults();
            if (Step == IssueStep.Results)
            {
                UpdateSummary();
            }
        }
    }

    /// <summary>The rows follow the session: replaced outcomes keep their row, a password that changed is masked again.</summary>
    private void RefreshResults()
    {
        var session = Services.IssuanceSession;
        var outcomes = session.Outcomes;
        var rows = new List<IssueResultRowViewModel>(outcomes.Count);
        var current = new HashSet<IssuanceOutcome>(outcomes, ReferenceEqualityComparer.Instance);
        var shown = new Dictionary<IssuanceOutcome, IssueResultRowViewModel>(Results.Count, ReferenceEqualityComparer.Instance);
        foreach (var existing in Results)
        {
            shown[existing.Outcome] = existing;
        }

        for (var i = 0; i < outcomes.Count; i++)
        {
            var outcome = outcomes[i];
            var row = shown.GetValueOrDefault(outcome)
                ?? (i < Results.Count && !current.Contains(Results[i].Outcome) ? Results[i] : null)
                ?? new IssueResultRowViewModel(this, outcome);
            if (!ReferenceEquals(row.Outcome, outcome))
            {
                if (!ReferenceEquals(row.Outcome.Password, outcome.Password))
                {
                    row.IsPasswordVisible = false;
                }

                row.Outcome = outcome;
            }

            Describe(row);
            rows.Add(row);
        }

        if (rows.Count != Results.Count || !rows.SequenceEqual(Results))
        {
            Results.ReplaceAll(rows);
        }

        if (SmsRow is { } sms && (!Results.Contains(sms) || !sms.CanShowSms))
        {
            HideSms();
        }

        UpdateResultTexts();
    }

    private void UpdateResultTexts()
    {
        var session = Services.IssuanceSession;
        var issued = Results.Count(r => r.Status == IssuanceStatus.Issued);
        var pending = Results.Count(r => r.Status == IssuanceStatus.Pending && !session.IsDropped(r.Outcome));
        var noFiles = Results.Count(r => r.Status == IssuanceStatus.FilesNotWritten);
        var failed = Results.Count - issued - pending - noFiles;
        ResultsSummary = Results.Count == 0 ? string.Empty : Localizer.Format(
            L.CertificatesIssue.ResultsSummary,
            PkiDisplay.Count(Localizer, issued), PkiDisplay.Count(Localizer, pending), PkiDisplay.Count(Localizer, failed));
        if (noFiles > 0)
        {
            ResultsSummary += "; " + Localizer.Format(L.CertificatesIssue.ResultsWithoutFiles, PkiDisplay.Count(Localizer, noFiles));
        }

        SkippedText = _skippedCount > 0
            ? Localizer.Format(L.CertificatesIssue.ResultsSkipped, PkiDisplay.Count(Localizer, _skippedCount))
            : string.Empty;
        OnPropertyChanged(nameof(HasResults));
        ShowResultsCommand.NotifyCanExecuteChanged();
        ClearPasswordsCommand.NotifyCanExecuteChanged();
        SaveReportCommand.NotifyCanExecuteChanged();
    }

    private void Describe(IssueResultRowViewModel row)
    {
        var session = Services.IssuanceSession;
        var outcome = row.Outcome;
        var person = outcome.Issuance?.Person;
        row.Name = person is null ? string.Empty : string.IsNullOrWhiteSpace(person.DisplayName) ? person.SamAccountName : person.DisplayName;
        row.Account = person is null ? string.Empty : person.RequesterName ?? person.SamAccountName;
        row.Status = outcome.Status;

        var dropped = session.IsDropped(outcome);
        var pending = session.PendingOf(outcome);
        var heldKey = outcome.HeldKey is { IsDisposed: false };
        var released = outcome.Status == IssuanceStatus.FilesNotWritten && !heldKey;
        row.StatusText = dropped ? Localizer[L.CertificatesIssue.RowDropped]
            : Localizer[outcome.IssuedNotRetrieved ? L.CertificatesIssue.IssuedNotRetrieved : L.CertificatesIssue.StatusKey(outcome.Status)];
        var message = dropped ? Localizer[L.CertificatesIssue.RowDroppedHint]
            : released ? Localizer[L.CertificatesIssue.RowGivenUp]
            : Services.Errors.TranslateIssuance(outcome);
        if (string.Equals(message, row.StatusText, StringComparison.Ordinal))
        {
            message = string.Empty;
        }

        var owes = session.OwesPreviousRevocation(outcome);
        if (owes)
        {
            var note = Localizer[L.CertificatesIssue.RowPreviousOwed];
            message = message.Length == 0 ? note : message + " " + note;
        }

        row.Message = message;
        var requestId = outcome.Submit?.RequestId is > 0 and var submitted ? submitted : pending?.RequestId;
        row.RequestIdText = requestId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        row.SerialText = outcome.Certificate?.SerialNumber ?? string.Empty;
        row.ValidityText = outcome.Certificate is { } certificate
            ? Localizer.Format(L.CertificatesIssue.Period, PkiDisplay.Day(Localizer, certificate.NotBefore), PkiDisplay.Day(Localizer, certificate.NotAfter))
            : string.Empty;

        var written = outcome.Files is { Succeeded: true } files ? files.WrittenFiles : [];
        var backups = outcome.Files is { Succeeded: true } kept ? kept.BackupFiles.Count : 0;
        var names = string.Join(", ", written.Select(Path.GetFileName));
        row.FilesText = written.Count == 0 ? string.Empty
            : backups == 0 ? names
            : Localizer.Format(L.CertificatesIssue.RowFilesWithBackups, names, PkiDisplay.Count(Localizer, backups));
        row.FilePath = written.Count > 0 ? written[0] : null;
        row.CanShowFolder = row.FilePath is not null;

        // A typed password has no display copy (it is never shown back, IssuanceOutcome.Password); a generated one has one while the
        // row can hold a key or a certificate.
        var password = outcome.Password;
        var typed = password is null && outcome.Status is IssuanceStatus.Issued or IssuanceStatus.Pending or IssuanceStatus.FilesNotWritten;
        row.HasPassword = password is not null || typed;
        row.IsTypedPassword = typed;
        row.CanUsePassword = password is { IsGenerated: true, IsCleared: false };
        if (!row.CanUsePassword)
        {
            row.IsPasswordVisible = false;
        }

        row.PasswordText = password switch
        {
            null => typed ? Localizer[L.CertificatesIssue.PasswordTyped] : string.Empty,
            { IsCleared: true } => Localizer[L.CertificatesIssue.PasswordCleared],
            _ => row.IsPasswordVisible && row.CanUsePassword ? password.Reveal() : KeyFilePassword.Mask,
        };
        row.CanRetrieve = outcome.Status == IssuanceStatus.Pending && pending is not null;
        row.CanWriteAgain = outcome.Status == IssuanceStatus.FilesNotWritten && heldKey;
        row.CanRevokeNew = outcome.Status == IssuanceStatus.FilesNotWritten && outcome.Certificate is not null && outcome.Issuance is not null;
        row.CanCheckInCa = (outcome.MayHaveIssued || (outcome.Status == IssuanceStatus.Pending && outcome.Error is not null))
            && IssuanceService.CheckInCaDatabase(outcome) is not null;
        row.CanRevokePrevious = owes;
        row.CanShowSms = row.CanUsePassword && row.IsPasswordVisible;
        row.IsBusy = _isActing;
        row.RefreshCommands();
    }

    internal void TogglePassword(IssueResultRowViewModel row)
    {
        if (!row.CanUsePassword)
        {
            return;
        }

        row.IsPasswordVisible = !row.IsPasswordVisible;
        if (row.IsPasswordVisible)
        {
            Services.IssuanceSession.MarkHandedOut(row.Outcome);
        }
        else if (ReferenceEquals(SmsRow, row))
        {
            HideSms();
        }

        Describe(row);
    }

    internal void CopyPassword(IssueResultRowViewModel row)
    {
        if (row.Outcome.Password is not { IsGenerated: true, IsCleared: false } password)
        {
            return;
        }

        if (ClipboardCopy.Secret(Services.Ui.Clipboard, Services.Ui.Notifications, password.Reveal(), Localizer[L.CertificatesIssue.PasswordCopied]))
        {
            Services.IssuanceSession.MarkHandedOut(row.Outcome);
        }
    }

    internal Task RetrieveAsync(IssueResultRowViewModel row)
    {
        if (Services.IssuanceSession.PendingOf(row.Outcome) is not { } pending)
        {
            return Task.CompletedTask;
        }

        return ActAsync(L.CertificatesIssue.Retrieving, async operation =>
        {
            var result = await Services.Issuance.RetrieveAsync(pending, CancellationToken.None).ConfigureAwait(true);
            if (result.Status == IssuanceStatus.Issued)
            {
                operation.CompleteDone(Localizer[L.CertificatesIssue.Retrieved], new PageStatusLog(L.CertificatesIssue.Retrieved));
            }
            else if (result.Status == IssuanceStatus.Pending && result.Error is null)
            {
                operation.CompleteAttention(Localizer[L.CertificatesIssue.StillPending], new PageStatusLog(L.CertificatesIssue.StillPending));
            }
            else
            {
                Fail(operation, L.CertificatesIssue.Retrieving, Services.Errors.TranslateIssuance(result));
            }

            return result;
        });
    }

    internal async Task WriteAgainAsync(IssueResultRowViewModel row)
    {
        var outcome = row.Outcome;
        if (outcome.Status != IssuanceStatus.FilesNotWritten)
        {
            return;
        }

        var folder = await Services.Dialogs
            .PickFolderAsync(Localizer[L.CertificatesIssue.PickRootTitle], outcome.Issuance?.RootFolder ?? RootFolder)
            .ConfigureAwait(true);
        if (folder is null || IsDisposed)
        {
            return;
        }

        await ActAsync(L.CertificatesIssue.Writing, async operation =>
        {
            var result = await Services.Issuance.WriteAgainAsync(outcome, folder, CancellationToken.None).ConfigureAwait(true);
            if (result.Status == IssuanceStatus.Issued)
            {
                operation.CompleteDone(Localizer[L.CertificatesIssue.Rewritten], new PageStatusLog(L.CertificatesIssue.Rewritten));
            }
            else
            {
                Fail(operation, L.CertificatesIssue.Writing, Services.Errors.TranslateIssuance(result));
            }

            return result;
        }).ConfigureAwait(true);
    }

    internal async Task GiveUpAsync(IssueResultRowViewModel row)
    {
        var outcome = row.Outcome;
        var confirmed = await Services.Ui.Dialogs
            .ConfirmAsync(Localizer[L.CertificatesIssue.GiveUpTitle], Localizer[L.CertificatesIssue.GiveUpMessage], destructive: true)
            .ConfigureAwait(true);
        if (confirmed && !IsDisposed)
        {
            Services.IssuanceSession.Release(outcome);
            RefreshResults();
        }
    }

    internal void RevokeNew(IssueResultRowViewModel row)
    {
        if (row.Outcome is { Issuance: { } issuance, Certificate: { } certificate })
        {
            NavigateTo(new PkiPageRequest(PkiPageKind.CaDatabase)
            {
                CaDn = issuance.Ca.EnrollmentServiceDn,
                SerialNumber = certificate.SerialNumber,
                Revoke = CaRevocationReason.Unspecified,
            });
        }
    }

    internal void CheckInCa(IssueResultRowViewModel row)
    {
        if (IssuanceService.CheckInCaDatabase(row.Outcome) is { } request)
        {
            NavigateTo(request);
        }
    }

    internal Task RevokePreviousAsync(IssueResultRowViewModel row) => ActAsync(L.CertificatesIssue.PreparingRevocation, async operation =>
    {
        await RevokePreviousCoreAsync(row.Outcome, operation).ConfigureAwait(true);
        return row.Outcome;
    });

    internal void ShowSms(IssueResultRowViewModel row)
    {
        if (row.CanShowSms)
        {
            SmsRow = row;
            SmsNumber = string.Empty;
            BuildSms();
        }
    }

    internal void ShowFolder(IssueResultRowViewModel row) => CertificatePageActions.ShowInFolder(this, Services, row.FilePath);

    /// <summary>Closes the QR panel and forgets the number and the payload.</summary>
    [RelayCommand]
    private void HideSms()
    {
        SmsRow = null;
        SmsNumber = string.Empty;
        SmsNumberProblem = string.Empty;
        SmsPayload = null;
    }

    private void BuildSms()
    {
        SmsPayload = null;
        SmsNumberProblem = string.Empty;
        if (SmsRow is not { CanShowSms: true } row || row.Outcome.Password is not { IsGenerated: true, IsCleared: false } password
            || string.IsNullOrWhiteSpace(SmsNumber))
        {
            return;
        }

        if (SmsQrPayload.NormalizeNumber(SmsNumber) is not { } number)
        {
            SmsNumberProblem = Localizer[L.CertificatesIssue.SmsNumberInvalid];
            return;
        }

        var text = Localizer.Format(L.CertificatesIssue.SmsText, password.Reveal());
        if (SmsQrPayload.Gsm7Length(text) is not { } length || length > SmsQrPayload.MaxSingleSegmentLength)
        {
            SmsNumberProblem = Localizer[L.CertificatesIssue.SmsTooLong];
            return;
        }

        SmsPayload = SmsQrPayload.Build(number, text);
    }

    /// <summary><i>Wyczyść hasła</i>: every display password of the rows goes.</summary>
    [RelayCommand(CanExecute = nameof(HasResults))]
    private void ClearPasswords()
    {
        HideSms();
        Services.IssuanceSession.ClearPasswords();
        RefreshResults();
    }

    /// <summary><i>Wystaw kolejne</i>: the options stay, the people and the plan go.</summary>
    [RelayCommand]
    private void NewIssuance()
    {
        _skippedCount = 0;
        ResetWizard();
        UpdateResultTexts();
        UpdateSummary();
    }

    /// <summary><i>Zapisz raport…</i>: a CSV the operator chooses – person, request, serial, validity, files, outcome; never a password.</summary>
    [RelayCommand(CanExecute = nameof(HasResults))]
    private async Task SaveReportAsync()
    {
        var name = string.Format(CultureInfo.InvariantCulture, "AdMng-certificates-{0:yyyyMMdd-HHmm}.csv", Services.Time.GetLocalNow());
        var path = await Services.Ui.Files
            .SaveFileAsync(Localizer[L.CertificatesIssue.ReportTitle], name, [new FileFilter(Localizer[L.Files.CsvFilter], "*.csv")])
            .ConfigureAwait(true);
        if (path is null || IsDisposed)
        {
            return;
        }

        string[] headers =
        [
            Localizer[L.CertificatesIssue.ColumnName], Localizer[L.CertificatesIssue.ColumnAccount], Localizer[L.CertificatesIssue.ColumnStatus],
            Localizer[L.CertificatesIssue.ColumnRequestId], Localizer[L.CertificatesIssue.ColumnSerial], Localizer[L.CertificatesIssue.ColumnValidity],
            Localizer[L.CertificatesIssue.ColumnFiles], Localizer[L.CertificatesIssue.ColumnMessage],
        ];
        var rows = Results
            .Select(r => (IReadOnlyList<string>)[r.Name, r.Account, r.StatusText, r.RequestIdText, r.SerialText, r.ValidityText, r.FilesText, r.Message])
            .ToList();
        try
        {
            var format = Services.Ui.CsvExport;
            var delimiter = format.Delimiter;
            await CsvFiles.WriteAsync(path, format.Encoding, writer => Services.Pki.Csv.Write(writer, headers, rows, delimiter)).ConfigureAwait(true);
            Services.Ui.Notifications.Show(NotificationSeverity.Success, Localizer.Format(L.Files.Exported, rows.Count, Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EncoderFallbackException)
        {
            var code = ResultCode.Of(ex);
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.CertificatesIssue.ReportTitle], Services.Errors.Translate(ex), null, code),
                new PageStatusLog(L.CertificatesIssue.ReportTitle).WithCode(code)));
        }
    }

    /// <summary>One action of a row at a time: it writes, so the window asks before it closes, and it cannot be stopped half-way.</summary>
    private async Task ActAsync(string titleKey, Func<OperationScope, Task<IssuanceOutcome>> work)
    {
        if (_isActing)
        {
            return;
        }

        _isActing = true;
        RefreshResults();
        var title = Localizer[titleKey];
        var offer = (IssuanceOutcome?)null;
        try
        {
            using var operation = Status.Begin(title, new PageStatusLog(titleKey), canCancel: false, writes: OperationWrites.Other);
            try
            {
                var result = await work(operation).ConfigureAwait(true);
                offer = result.Status == IssuanceStatus.Issued && titleKey != L.CertificatesIssue.PreparingRevocation
                    && Services.IssuanceSession.OwesPreviousRevocation(result) ? result : null;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                Fail(operation, titleKey, Services.Errors.Translate(ex), ResultCode.Of(ex));
            }
        }
        finally
        {
            _isActing = false;
            if (!IsDisposed)
            {
                RefreshResults();
            }
        }

        // The revocation the plan could not send is offered once the files are written (decision 7); it has its own preview.
        if (offer is not null && !IsDisposed)
        {
            await ActAsync(L.CertificatesIssue.PreparingRevocation, async operation =>
            {
                await RevokePreviousCoreAsync(offer, operation).ConfigureAwait(true);
                return offer;
            }).ConfigureAwait(true);
        }
    }

    private async Task RevokePreviousCoreAsync(IssuanceOutcome outcome, OperationScope operation)
    {
        if (outcome.Issuance is not { } issuance)
        {
            return;
        }

        var plan = await Services.Issuance.PlanPreviousRevocationAsync(issuance, CancellationToken.None).ConfigureAwait(true);
        if (plan is null)
        {
            Services.IssuanceSession.SettlePreviousRevocation(outcome);
            operation.CompleteAttention(Localizer[L.CertificatesIssue.RevokeNothing], new PageStatusLog(L.CertificatesIssue.RevokeNothing));
            return;
        }

        var preview = new ChangePlanPreviewViewModel(Services.Ui, Services.Engines, CaPlanPreview.Request(Services, plan, plan.Title));
        try
        {
            await Services.Dialogs.ShowPlanPreviewAsync(preview).ConfigureAwait(true);
            if (CaPlanPreview.Revoked(preview.Result))
            {
                Services.IssuanceSession.SettlePreviousRevocation(outcome);
            }

            operation.Complete(null);
        }
        finally
        {
            preview.Dispose();
        }
    }

    private void Fail(OperationScope operation, string titleKey, string reason, ResultCode code = default) =>
        operation.CompleteError(PageStatusText.Failure(Localizer[titleKey], reason, null, code), new PageStatusLog(titleKey).WithCode(code));
}
