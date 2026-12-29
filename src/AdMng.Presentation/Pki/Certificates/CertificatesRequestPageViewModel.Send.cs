using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The preview, the send and the result (docs/dev/p2b-certificate-issuance.md 6).</summary>
public sealed partial class CertificatesRequestPageViewModel
{
    private bool _isWriting;

    /// <summary>What the last request ended with, null before one was sent.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnwrittenPfx))]
    public partial RequestResultViewModel? Result { get; private set; }

    /// <summary>The preview is being made, is open or runs.</summary>
    [ObservableProperty]
    public partial bool IsSending { get; private set; }

    /// <summary>A <c>.pfx</c> was not written: only its sealed bytes are held, in memory (closing the window asks first).</summary>
    public bool HasUnwrittenPfx => Result?.Server is { Status: ServerCertificateStatus.FileNotWritten, SealedPfx: not null };

    /// <summary>Why <see cref="PreviewCommand"/> is disabled, else null.</summary>
    public string? PreviewDisabledReason
    {
        get
        {
            if (!HasSession)
            {
                return Localizer[L.Errors.NotConnected];
            }

            if (HasUnwrittenPfx)
            {
                return Localizer[L.CertificatesRequest.DisabledUnwritten];
            }

            if (IsServerKey ? !CanMakeServerKeys : !CanReadRequestFiles)
            {
                return Localizer[L.CertificatesRequest.NotAvailable];
            }

            if (IsFromFile)
            {
                if (_info is null)
                {
                    return Localizer[L.CertificatesRequest.DisabledRequest];
                }

                if (RequestRefusals.Of(_info, _protected).Count > 0)
                {
                    return Localizer[L.CertificatesRequest.DisabledRefused];
                }
            }
            else
            {
                if (Names.Count == 0 || Names.Count > ServerNames.MaximumCount || Names.Any(r => r.Name is null))
                {
                    return Localizer[L.CertificatesRequest.DisabledNames];
                }

                if (Subject().Check(ValidNames()).Count > 0)
                {
                    return Localizer[L.CertificatesRequest.DisabledSubject];
                }
            }

            if (SelectedAuthority is null || SelectedTemplate is not { IsSelectable: true })
            {
                return Localizer[L.CertificatesRequest.DisabledTemplate];
            }

            return IsServerKey && string.IsNullOrWhiteSpace(PfxPath) ? Localizer[L.CertificatesRequest.DisabledPfx] : null;
        }
    }

    /// <summary>Plans the request, shows the preview (which sends it) and then what the CA answered.</summary>
    [RelayCommand(CanExecute = nameof(CanPreview))]
    private async Task PreviewAsync()
    {
        if (Services.Sessions.Current is not { } session || SelectedAuthority is not { } authority || SelectedTemplate is not { } template)
        {
            return;
        }

        var server = IsServerKey;
        string? password = null;
        if (server)
        {
            if (!TryReadPassword(out var typed))
            {
                return;
            }

            password = typed;
        }

        var kind = RequestKind;
        var title = Localizer[server ? L.CertificatesRequest.PlanTitleServer : L.CertificatesRequest.PlanTitleFile];
        var names = server ? ValidNames() : [];
        var subject = server ? Subject() : ServerSubject.Empty;
        var request = new CertificateRequestPlanRequest(kind, authority.Ca, template.Template)
        {
            Request = server ? null : _info,
            Subject = subject,
            Names = names,
            PfxPath = server ? PfxPath.Trim() : null,
            PfxPassword = password,
            PfxEncryption = SelectedEncryption?.Value ?? KeyFilePfxEncryption.Aes256Sha256,
            Title = title,
        };
        var suggested = server ? subject.EffectiveCommonName(names) : _info?.CommonNames.FirstOrDefault() ?? _info?.Names.FirstOrDefault()?.Value;
        IsSending = true;
        try
        {
            CertificateRequestPlan? planned = null;
            var made = await OperateAsync(L.CertificatesRequest.Planning, async token =>
                planned = await Services.Ca.PlanRequestAsync(request, _findings, token).ConfigureAwait(true)).ConfigureAwait(true);
            if (made && planned is not null && !IsDisposed && ReferenceEquals(Services.Sessions.Current, session))
            {
                await SendAsync(session, planned, request, title, suggested).ConfigureAwait(true);
            }
        }
        finally
        {
            IsSending = false;
        }
    }

    private bool CanPreview() => !IsSending && !IsLoading && PreviewDisabledReason is null;

    /// <summary>
    /// The preview runs the plan (rule 5); it is never run by Enter, and a wildcard name is typed first. Its undo (a revocation
    /// or a denial) is noted on the result.
    /// </summary>
    private async Task SendAsync(
        IDirectorySession session, CertificateRequestPlan planned, CertificateRequestPlanRequest request, string title, string? suggested)
    {
        var confirmation = planned.TypedConfirmation;
        var preview = new ChangePlanPreviewViewModel(
            Services.Ui,
            Services.Engines,
            new ChangePlanPreviewRequest(planned.Plan, title)
            {
                ExecuteByEnter = false,
                ConfirmationText = confirmation,
                ConfirmationMessage = confirmation is null
                    ? null
                    : Localizer.Format(L.CertificatesRequest.ConfirmWildcard, confirmation, ConfirmationText.Domain(session)),
            });
        var sentAt = Services.Time.GetUtcNow();
        BatchResult? sent = null;
        BatchResult? undone = null;
        preview.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChangePlanPreviewViewModel.Result) && preview.Result is { } result)
            {
                if (preview.IsRollbackPreview)
                {
                    undone = result;
                }
                else
                {
                    sent = result;
                }
            }
        };
        try
        {
            await Services.Dialogs.ShowPlanPreviewAsync(preview).ConfigureAwait(true);
        }
        finally
        {
            preview.Dispose();
        }

        var change = sent?.Objects.SelectMany(o => o.Changes).FirstOrDefault(c => c.Change.Action == ChangeAction.SubmitCertificateRequest);
        if (change is null || IsDisposed)
        {
            return;
        }

        var result = new RequestResultViewModel(change, request.Ca, request.Kind, sentAt, suggested, request.PfxPath);
        if (undone is not null)
        {
            var steps = undone.Objects.SelectMany(o => o.Changes).Where(c => c.Succeeded).Select(c => c.Change.Action).ToList();
            result.Revoked = steps.Contains(ChangeAction.RevokeCertificate);
            result.RequestDenied = steps.Contains(ChangeAction.DenyCertificateRequest);
        }

        // The password of the request that was sent is not offered again.
        ClearPasswordBoxes();
        Result = result;
        DescribeResult();
        UpdateLasting();
        RefreshActions();
    }

    /// <summary>The result's texts, also after a language switch and after the file was written again.</summary>
    private void DescribeResult()
    {
        if (Result is not { } result)
        {
            return;
        }

        var change = result.Change;
        var outcome = change.CertificateAuthority;
        var server = result.Server;
        var written = server?.Status == ServerCertificateStatus.Issued;
        var serial = server?.Certificate?.SerialNumber ?? outcome?.SerialNumber;
        var requestId = result.RequestId;
        var mayHaveIssued = server?.MayHaveIssued == true
            || string.Equals(change.ErrorMessage, BatchExecutor.CertificateMayHaveBeenIssuedMessage, StringComparison.Ordinal);

        var message = string.Empty;
        string status;
        if (result.Revoked)
        {
            status = L.CertificatesRequest.StatusRevoked;
        }
        else if (result.RequestDenied)
        {
            status = L.CertificatesRequest.StatusRequestDenied;
        }
        else if (written)
        {
            status = L.CertificatesRequest.StatusIssuedPfx;
        }
        else if (server?.Status == ServerCertificateStatus.FileNotWritten)
        {
            status = L.CertificatesRequest.StatusPfxNotWritten;
            message = Services.Errors.TranslatePfxNotWritten(server.File);
        }
        else if (change.Succeeded)
        {
            if (outcome?.Disposition == CaSubmitDisposition.UnderSubmission)
            {
                status = L.CertificatesRequest.StatusPending;
                message = Localizer[L.CertificatesRequest.HintPending];
            }
            else if (result.CertificateDer is null)
            {
                status = L.CertificatesRequest.StatusNotReturned;
                message = Localizer[L.CertificatesRequest.HintNotReturned];
            }
            else
            {
                status = L.CertificatesRequest.StatusIssued;
            }
        }
        else
        {
            message = Services.Errors.TranslateCaFailure(change);
            status = server?.Failure is ServerCertificateFailure.CertificateNotRetrieved or ServerCertificateFailure.CertificateUnusable
                ? L.CertificatesRequest.StatusIssuedNoPfx
                : server?.Status == ServerCertificateStatus.Pending ? L.CertificatesRequest.StatusPending
                : outcome?.Disposition == CaSubmitDisposition.Denied ? L.CertificatesRequest.StatusDenied
                : mayHaveIssued ? L.CertificatesRequest.StatusMayHaveIssued
                : L.CertificatesRequest.StatusFailed;
        }

        result.StatusText = Localizer[status];
        result.Message = message;
        result.CaMessage = string.IsNullOrWhiteSpace(outcome?.DispositionMessage)
            ? string.Empty
            : Localizer.Format(L.CertificatesRequest.ResultCaAnswer, outcome.DispositionMessage.Trim());
        result.RequestIdText = requestId is > 0 and var id
            ? Localizer.Format(L.CertificatesRequest.ResultRequestId, id.ToString(CultureInfo.InvariantCulture))
            : string.Empty;
        result.SerialText = string.IsNullOrEmpty(serial) ? string.Empty : Localizer.Format(L.CertificatesRequest.ResultSerial, serial);
        var files = server?.File is { Succeeded: true } done ? done : null;
        var name = files is { WrittenFiles.Count: > 0 } ? Path.GetFileName(files.WrittenFiles[0]) : null;
        result.FileText = name is null ? string.Empty
            : files!.BackupFiles.Count == 0 ? Localizer.Format(L.CertificatesRequest.ResultFile, name)
            : Localizer.Format(L.CertificatesRequest.ResultFileRenamed, name, files.BackupFiles.Count.ToString(Localizer.Culture));
        result.IsFailure = result.Revoked || result.RequestDenied || (!change.Succeeded && !written);
        // A certificate that is not of the generated key is of no use to anybody: it is revoked, not saved.
        result.CanSaveCertificate = result.CertificateDer is not null && !result.Revoked
            && server?.Failure != ServerCertificateFailure.CertificateUnusable;
        result.CanSavePfxAgain = HasUnwrittenPfx;
        result.CanOpenInCa = !result.FromAnotherSession && (requestId is > 0 || mayHaveIssued);
        result.CanShowFolder = name is not null;
    }

    /// <summary>
    /// The window's session ended or changed: the result of another session goes, except one with an unwritten <c>.pfx</c>,
    /// whose bytes are the only copy of the key.
    /// </summary>
    private void ForgetResult()
    {
        if (HasUnwrittenPfx)
        {
            Result!.FromAnotherSession = true;
            DescribeResult();
        }
        else
        {
            Result = null;
        }
    }

    /// <summary><i>Zapisz certyfikat…</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanSaveCertificate))]
    private Task SaveCertificateAsync() => Result is { CertificateDer: { } der } result
        ? CertificateFileSaver.SaveAsync(this, Services, der, result.SuggestedName)
        : Task.CompletedTask;

    private bool CanSaveCertificate() => Result is { CanSaveCertificate: true };

    /// <summary><i>Zapisz plik .pfx ponownie…</i>: the sealed bytes into another file.</summary>
    [RelayCommand(CanExecute = nameof(CanSavePfxAgain))]
    private async Task SavePfxAgainAsync()
    {
        if (Result is not { Server: { Status: ServerCertificateStatus.FileNotWritten } outcome } result || Services.ServerIssuer is not { } issuer)
        {
            return;
        }

        var path = await Services.Ui.Files
            .SaveFileAsync(
                Localizer[L.CertificatesRequest.PfxTitle],
                Path.GetFileName(result.PfxPath) is { Length: > 0 } name
                    ? name
                    : CertificateFileSaver.DefaultFileName(result.SuggestedName, KeyFileNames.PfxExtension),
                [new FileFilter(Localizer[L.CertificatesRequest.PfxFilter], "*" + KeyFileNames.PfxExtension)])
            .ConfigureAwait(true);
        if (path is null || IsDisposed || !ReferenceEquals(result, Result) || _isWriting)
        {
            return;
        }

        _isWriting = true;
        RefreshActions();
        var title = Localizer[L.CertificatesRequest.Writing];
        try
        {
            using var operation = Status.Begin(title, new PageStatusLog(L.CertificatesRequest.Writing), canCancel: false, writes: OperationWrites.Other);
            try
            {
                // No token: the sealed bytes are the only copy of the key.
                var written = await issuer.WriteAgainAsync(outcome, path, CancellationToken.None).ConfigureAwait(true);
                result.Server = written;
                OnPropertyChanged(nameof(HasUnwrittenPfx));
                DescribeResult();
                UpdateLasting();
                if (written.Status == ServerCertificateStatus.Issued)
                {
                    operation.CompleteDone(Localizer[L.CertificatesRequest.Rewritten], new PageStatusLog(L.CertificatesRequest.Rewritten));
                }
                else
                {
                    operation.CompleteError(
                        PageStatusText.Failure(title, Services.Errors.TranslatePfxNotWritten(written.File), null),
                        new PageStatusLog(L.CertificatesRequest.Writing));
                }
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                var code = ResultCode.Of(ex);
                operation.CompleteError(
                    PageStatusText.Failure(title, Services.Errors.Translate(ex), null, code), new PageStatusLog(L.CertificatesRequest.Writing).WithCode(code));
            }
        }
        finally
        {
            _isWriting = false;
            RefreshActions();
        }
    }

    private bool CanSavePfxAgain() => !_isWriting && HasUnwrittenPfx && Services.ServerIssuer is not null;

    /// <summary><i>Otwórz w bazie urzędu</i>: the request by its ID, else the requests since it was sent.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenInCa))]
    private void OpenInCa()
    {
        if (Result is not { CanOpenInCa: true } result)
        {
            return;
        }

        NavigateTo(result.RequestId is > 0 and var id
            ? new PkiPageRequest(PkiPageKind.CaDatabase) { CaDn = result.Ca.EnrollmentServiceDn, RequestId = id }
            : new PkiPageRequest(PkiPageKind.CaDatabase) { CaDn = result.Ca.EnrollmentServiceDn, SubmittedFrom = result.SentAt });
    }

    private bool CanOpenInCa() => Result is { CanOpenInCa: true };

    /// <summary><i>Otwórz folder</i> of the written <c>.pfx</c>.</summary>
    [RelayCommand(CanExecute = nameof(CanShowFolder))]
    private void ShowFolder()
    {
        if (Result?.Server?.File is { Succeeded: true, WrittenFiles.Count: > 0 } files)
        {
            CertificatePageActions.ShowInFolder(this, Services, files.WrittenFiles[0]);
        }
    }

    private bool CanShowFolder() => Result is { CanShowFolder: true };

    /// <summary><i>Nowe żądanie</i>: the form is empty again (the CA, template and organization stay).</summary>
    [RelayCommand(CanExecute = nameof(CanStartOver))]
    private async Task NewRequestAsync()
    {
        if (HasUnwrittenPfx && !await ConfirmDiscardAsync().ConfigureAwait(true))
        {
            return;
        }

        if (IsDisposed)
        {
            return;
        }

        Result = null;
        RequestFilePath = string.Empty;
        ForgetRequest();
        Names.ReplaceAll([]);
        NameInput = string.Empty;
        CommonName = string.Empty;
        PfxPath = string.Empty;
        ClearPasswordBoxes();
        ShowRequest();
        UpdateServerTexts();
        BuildTemplates();
        UpdateSummary();
        UpdateLasting();
        RefreshActions();
    }

    private bool CanStartOver() => !IsSending && !_isWriting;

    /// <summary>Whether to give up an unwritten <c>.pfx</c>: its certificate then has to be revoked and issued again.</summary>
    internal Task<bool> ConfirmDiscardAsync() => Services.Ui.Dialogs.ConfirmAsync(
        Localizer[L.CertificatesRequest.DiscardTitle], Localizer[L.CertificatesRequest.DiscardMessage], destructive: true);

    /// <summary>Runs one operation of the page with Stop on the status line; a failure becomes the line's error.</summary>
    private async Task<bool> OperateAsync(string titleKey, Func<CancellationToken, Task> work)
    {
        var title = Localizer[titleKey];
        var token = _work.Next();
        using var operation = Status.Begin(title, new PageStatusLog(titleKey));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, operation.Token, Services.Lifetime);
        try
        {
            await work(linked.Token).ConfigureAwait(true);
            operation.Complete(null);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            var code = ResultCode.Of(ex);
            operation.CompleteError(
                PageStatusText.Failure(title, Services.Errors.Translate(ex), null, code), new PageStatusLog(titleKey).WithCode(code));
            return false;
        }
    }

    partial void OnIsSendingChanged(bool value) => RefreshActions();
}
