using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The actions of <i>W bazie urzędu</i> (3.5): every CA action is a change plan of <see cref="ICaDatabaseService.PlanAsync"/> (it
/// reads the rows and the roles again), shown in the preview and run by it (rule 5); afterwards the rows are read again by their
/// request ID. After the window's own approval the certificates of the window's pending requests are retrieved (3.3, <i>Odbierz</i>)
/// and the revocation of the certificate they replace is offered.
/// </summary>
public sealed partial class CertificatesCaDatabasePageViewModel
{
    /// <summary>The revocation panel, null while closed.</summary>
    [ObservableProperty]
    public partial CaRevocationViewModel? Revocation { get; private set; }

    /// <summary>The fields of the selected row's certificate (<see cref="ShowCertificateCommand"/>), empty until read.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CertificateDetailViewModel> CertificateDetails { get; private set; } = [];

    /// <summary>An action is planned, previewed or followed up.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    private CertificateSummary? _certificate;

    /// <summary>Why <see cref="ApproveCommand"/> is disabled, else null.</summary>
    public string? ApproveDisabledReason => Blocker(ChangeAction.ApproveCertificateRequest);

    public string? DenyDisabledReason => Blocker(ChangeAction.DenyCertificateRequest);

    public string? RevokeDisabledReason => Blocker(ChangeAction.RevokeCertificate);

    public string? UnrevokeDisabledReason => Blocker(ChangeAction.UnrevokeCertificate);

    public string? PublishCrlDisabledReason => Blocker(ChangeAction.PublishCrl);

    /// <summary>The selected rows of the actions: the multi-selection, else <see cref="SelectedRow"/>.</summary>
    private IReadOnlyList<CaRequestRowViewModel> ActionRows =>
        _selection.Count > 0 ? _selection : SelectedRow is { } row ? [row] : [];

    /// <summary><i>Zatwierdź</i> (pending requests).</summary>
    [RelayCommand(CanExecute = nameof(CanApprove))]
    private Task ApproveAsync() => ActAsync(ChangeAction.ApproveCertificateRequest, ActionRows);

    /// <summary><i>Odrzuć</i> (pending requests).</summary>
    [RelayCommand(CanExecute = nameof(CanDeny))]
    private Task DenyAsync() => ActAsync(ChangeAction.DenyCertificateRequest, ActionRows);

    /// <summary><i>Odwołaj…</i>: the revocation panel for the selection.</summary>
    [RelayCommand(CanExecute = nameof(CanRevoke))]
    private void Revoke() => OpenRevocation(ActionRows, CaRevocationReason.Unspecified);

    /// <summary><i>Cofnij wstrzymanie</i> (certificates on hold).</summary>
    [RelayCommand(CanExecute = nameof(CanUnrevoke))]
    private Task UnrevokeAsync() => ActAsync(ChangeAction.UnrevokeCertificate, ActionRows);

    /// <summary><i>Opublikuj listę CRL</i> (the base CRL).</summary>
    [RelayCommand(CanExecute = nameof(CanPublishCrl))]
    private Task PublishCrlAsync() => ActAsync(ChangeAction.PublishCrl, [], crl: CaCrlPublish.Base);

    /// <summary><i>Opublikuj różnicową listę CRL</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanPublishCrl))]
    private Task PublishDeltaCrlAsync() => ActAsync(ChangeAction.PublishCrl, [], crl: CaCrlPublish.Delta);

    /// <summary>The preview of the revocation with the panel's reason and time.</summary>
    [RelayCommand(CanExecute = nameof(CanConfirmRevocation))]
    private async Task ConfirmRevocationAsync()
    {
        if (Revocation is not { SelectedReason: { } reason } panel || !panel.TryGetEffective(out var effectiveAt))
        {
            return;
        }

        if (await ActAsync(ChangeAction.RevokeCertificate, panel.Rows, reason.Reason, effectiveAt).ConfigureAwait(true)
            && ReferenceEquals(Revocation, panel))
        {
            Revocation = null;
        }
    }

    [RelayCommand]
    private void CancelRevocation() => Revocation = null;

    /// <summary><i>Otwórz konto</i> (Enter, double-click): the requester's account.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedAccount))]
    private Task OpenAccountAsync() =>
        SelectedRow?.AccountDn is { } dn ? Services.Ui.Dialogs.ShowPropertiesAsync(dn) : Task.CompletedTask;

    /// <summary><i>Pokaż w drzewie</i>: the requester's account in the connection window's tree and list.</summary>
    [RelayCommand(CanExecute = nameof(CanShowInTree))]
    private void ShowInTree()
    {
        if (SelectedRow?.AccountDn is { } dn)
        {
            Services.Locator?.Request(dn);
        }
    }

    /// <summary><i>Historia w bazie urzędu</i>: every request of the row's requester.</summary>
    [RelayCommand(CanExecute = nameof(HasSelectedRequester))]
    private Task ShowHistoryAsync()
    {
        if (SelectedRow is not { RequesterName.Length: > 0 } row)
        {
            return Task.CompletedTask;
        }

        var requester = row.RequesterName;
        _applying = true;
        ResetFilters();
        RequesterFilter = requester;
        SelectedView = Views.First(v => v.View is null);
        _applying = false;
        return LoadAsync();
    }

    /// <summary><i>Pokaż certyfikat</i>: reads the selected row's certificate and lists its fields.</summary>
    [RelayCommand(CanExecute = nameof(CanShowCertificate))]
    private async Task ShowCertificateAsync()
    {
        if (SelectedRow is not { } row)
        {
            return;
        }

        try
        {
            var der = await ReadCertificateAsync(row).ConfigureAwait(true);
            if (IsDisposed || !ReferenceEquals(row, SelectedRow))
            {
                return;
            }

            if (der is null || CertificateSummary.Of(der) is not { } summary)
            {
                Status.Show(PageStatus.Attention(Localizer[L.CertificatesCa.PageNoCertificate], new PageStatusLog(L.CertificatesCa.PageNoCertificate)));
                return;
            }

            _certificate = summary;
            RebuildDetails();
        }
        catch (OperationCanceledException)
        {
            // The window closes.
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            ShowFailure(ex);
        }
    }

    /// <summary>
    /// <i>Zapisz certyfikat…</i> (P2b): the selected issued certificate, read again, into a file the operator chooses, with its
    /// chain from AD. Not a plan action: it writes only that file.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanSaveCertificate))]
    private async Task SaveCertificateAsync()
    {
        if (SelectedRow is not { } row)
        {
            return;
        }

        var session = Services.Sessions.Current;
        try
        {
            var der = await ReadCertificateAsync(row).ConfigureAwait(true);
            if (IsDisposed || !ReferenceEquals(Services.Sessions.Current, session))
            {
                // Another session: the chain of this CA would be read from another AD.
                return;
            }

            if (der is null)
            {
                Status.Show(PageStatus.Attention(Localizer[L.CertificatesCa.PageNoCertificate], new PageStatusLog(L.CertificatesCa.PageNoCertificate)));
                return;
            }

            await CertificateFileSaver.SaveAsync(this, Services, der, row.CommonName).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            // The window closes.
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            ShowFailure(ex);
        }
    }

    /// <summary>The DER of the certificate of <paramref name="row"/>, read again; null when the CA returns none.</summary>
    private async Task<byte[]?> ReadCertificateAsync(CaRequestRowViewModel row)
    {
        byte[]? der = null;
        await foreach (var batch in Services.Ca.ReadAsync(row.Ca, new CaViewQuery(null) { RequestId = row.RequestId, IncludeCertificate = true }, Services.Lifetime)
            .ConfigureAwait(true))
        {
            der ??= batch.FirstOrDefault(r => r.RequestId == row.RequestId)?.CertificateDer;
        }

        return der;
    }

    private static bool Applies(ChangeAction action, CaRequestRowViewModel row) => action switch
    {
        ChangeAction.ApproveCertificateRequest or ChangeAction.DenyCertificateRequest => row.Disposition == CaRowDisposition.Pending,
        ChangeAction.RevokeCertificate => row.SerialNumber.Length > 0 && (row.Disposition == CaRowDisposition.Issued || row.IsOnHold),
        ChangeAction.UnrevokeCertificate => row.SerialNumber.Length > 0 && row.IsOnHold,
        _ => false,
    };

    private static string SelectionHintKey(ChangeAction action) => action switch
    {
        ChangeAction.RevokeCertificate => L.CertificatesCa.PageSelectIssued,
        ChangeAction.UnrevokeCertificate => L.CertificatesCa.PageSelectOnHold,
        _ => L.CertificatesCa.PageSelectPending,
    };

    /// <summary>Why an action cannot run now (the availability, the role, the selection), null when it can.</summary>
    private string? Blocker(ChangeAction action)
    {
        if (!HasSession)
        {
            return Localizer[L.Errors.NotConnected];
        }

        if (SelectedAuthority is null)
        {
            return Localizer[L.CertificatesCa.PageSelectAuthority];
        }

        if (_availability is { State: not CaClientState.Available } availability)
        {
            return AvailabilityText(availability);
        }

        if (_roles is not { } roles)
        {
            return Localizer[L.CertificatesCa.PageRolesNotRead];
        }

        if (!CaPermissions.Allows(roles, action))
        {
            return Localizer.Format(L.CertificatesCa.PageNeedsRole, Localizer[L.CertificatesCa.RoleKey(CaPermissions.Required(action))]);
        }

        return action == ChangeAction.PublishCrl || ActionRows.Any(r => Applies(action, r))
            ? null
            : Localizer[SelectionHintKey(action)];
    }

    private bool CanAct(ChangeAction action) => !IsBusy && !IsLoading && Blocker(action) is null;

    private bool CanApprove() => CanAct(ChangeAction.ApproveCertificateRequest);

    private bool CanDeny() => CanAct(ChangeAction.DenyCertificateRequest);

    private bool CanRevoke() => CanAct(ChangeAction.RevokeCertificate);

    private bool CanUnrevoke() => CanAct(ChangeAction.UnrevokeCertificate);

    private bool CanPublishCrl() => CanAct(ChangeAction.PublishCrl);

    private bool CanConfirmRevocation() => Revocation is not null && !IsBusy && !IsLoading && HasSession;

    private bool HasSelectedAccount() => HasSession && SelectedRow is { HasAccount: true };

    private bool CanShowInTree() => Services.Locator is not null && HasSelectedAccount();

    private bool HasSelectedRequester() => HasSession && SelectedRow is { RequesterName.Length: > 0 };

    private bool CanShowCertificate() =>
        HasSession && !IsLoading && SelectedRow is { Disposition: CaRowDisposition.Issued or CaRowDisposition.Revoked };

    private bool CanSaveCertificate() => HasSession && !IsLoading && SelectedRow is { Disposition: CaRowDisposition.Issued };

    private void OpenRevocation(IReadOnlyList<CaRequestRowViewModel> rows, CaRevocationReason reason)
    {
        if (Blocker(ChangeAction.RevokeCertificate) is { } why)
        {
            Status.Show(PageStatus.Attention(why, new PageStatusLog(L.CertificatesCa.PageSelectIssued)));
            return;
        }

        Revocation = new CaRevocationViewModel(Localizer, Services.Time, rows, reason);
    }

    /// <summary>
    /// Plans <paramref name="action"/>, shows the preview (which runs the plan), reads the rows again and follows an approval up;
    /// true when the preview ran the plan.
    /// </summary>
    private async Task<bool> ActAsync(
        ChangeAction action,
        IReadOnlyList<CaRequestRowViewModel> targets,
        CaRevocationReason reason = CaRevocationReason.Unspecified,
        DateTimeOffset? effectiveAt = null,
        CaCrlPublish crl = CaCrlPublish.Base)
    {
        if (SelectedAuthority is not { } authority || IsBusy)
        {
            return false;
        }

        var ca = authority.Ca;
        var rows = targets.Select(r => r.Row).ToList();
        var title = Localizer[L.CertificatesCa.ActionTitleKey(action)];
        IsBusy = true;
        try
        {
            var request = new CaActionRequest(ca, action, rows) { Reason = reason, EffectiveAt = effectiveAt, Crl = crl, Title = title };
            var plan = await Services.Ca.PlanAsync(request, Services.Lifetime).ConfigureAwait(true);
            if (IsDisposed || !(await PreviewAsync(plan, title).ConfigureAwait(true)).Ran)
            {
                return false;
            }

            var read = await ReadAgainAsync(ca, rows.Select(r => r.RequestId)).ConfigureAwait(true);
            if (action == ChangeAction.ApproveCertificateRequest)
            {
                await RetrieveApprovedAsync(ca, read).ConfigureAwait(true);
            }
            else if (action == ChangeAction.DenyCertificateRequest)
            {
                DropDenied(ca, read);
            }

            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            ShowFailure(ex);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// The preview of the plan (<see cref="CaPlanPreview"/>: an irreversible or large one asks for its number). <c>Ran</c> is true
    /// when something was sent to the CA; <c>Result</c> is what the run said.
    /// </summary>
    private async Task<(bool Ran, BatchResult? Result)> PreviewAsync(ChangePlan plan, string title)
    {
        var preview = new ChangePlanPreviewViewModel(Services.Ui, Services.Engines, CaPlanPreview.Request(Services, plan, title));
        try
        {
            var changed = await Services.Dialogs.ShowPlanPreviewAsync(preview).ConfigureAwait(true);
            return (changed || preview.ChangedDirectory || preview.Result is not null, preview.Result);
        }
        finally
        {
            preview.Dispose();
        }
    }

    /// <summary>The requests read again by their ID, shown in place.</summary>
    private async Task<IReadOnlyList<CaRow>> ReadAgainAsync(CaTarget ca, IEnumerable<int> requestIds)
    {
        var read = new List<CaRow>();
        foreach (var id in requestIds.Distinct())
        {
            if (await Services.Ca.ReadRowAsync(ca, id, Services.Lifetime).ConfigureAwait(true) is { } row)
            {
                read.Add(row);
                Show(ca, row);
            }
        }

        UpdateCounts();
        RefreshActionStates();
        return read;
    }

    /// <summary>A denied request of this connection gives up its held key (3.12: <i>Drop</i> after a denial); its row says so.</summary>
    private void DropDenied(CaTarget ca, IReadOnlyList<CaRow> rows)
    {
        foreach (var row in rows.Where(r => r.Disposition == CaRowDisposition.Denied))
        {
            if (Services.IssuanceSession.FindPending(ca, row.RequestId) is { } pending)
            {
                Services.IssuanceSession.Drop(pending);
            }
        }
    }

    private void Show(CaTarget ca, CaRow row)
    {
        if (_all.FirstOrDefault(r => r.Ca == ca && r.RequestId == row.RequestId) is { } shown)
        {
            shown.Update(row);
            if (ReferenceEquals(shown, SelectedRow))
            {
                ClearDetails();
            }
        }
    }

    /// <summary>
    /// <i>Odbierz</i> after the window's own approval (3.3): the certificates of the approved requests whose keys this connection
    /// holds are retrieved and their files written; then the revocation of the certificate a re-issue replaces is offered.
    /// </summary>
    private async Task RetrieveApprovedAsync(CaTarget ca, IReadOnlyList<CaRow> rows)
    {
        var retrieved = 0;
        string? failure = null;
        foreach (var row in rows.Where(r => r.Disposition == CaRowDisposition.Issued))
        {
            if (Services.IssuanceSession.FindPending(ca, row.RequestId) is not { } pending)
            {
                continue;
            }

            IssuanceOutcome outcome;
            try
            {
                outcome = await Services.Issuance.RetrieveAsync(pending, Services.Lifetime).ConfigureAwait(true);
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                failure ??= RetrieveFailure(row, Services.Errors.Translate(ex));
                continue;
            }

            if (outcome.Status != IssuanceStatus.Issued)
            {
                failure ??= RetrieveFailure(row, Services.Errors.TranslateIssuance(outcome));
                continue;
            }

            retrieved++;
            await OfferPreviousRevocationAsync(outcome, outcome.Issuance ?? pending.Issuance).ConfigureAwait(true);
        }

        if (failure is not null)
        {
            Status.Show(PageStatus.Error(failure, new PageStatusLog(L.CertificatesCa.PageRetrieveFailed)));
        }
        else if (retrieved > 0)
        {
            Status.Show(PageStatus.Done(
                Localizer.Format(L.CertificatesCa.PageRetrieved, PkiDisplay.Count(Localizer, retrieved)),
                new PageStatusLog(L.CertificatesCa.PageRetrieved, retrieved)));
        }
    }

    private string RetrieveFailure(CaRow row, string why) =>
        Localizer.Format(L.CertificatesCa.PageRetrieveFailed, row.RequestId.ToString(CultureInfo.InvariantCulture), why);

    /// <summary>
    /// Decision 7: the <i>zastąpiony</i> revocation of the certificate the retrieved one replaces, with its preview. The session's
    /// row stops owing it when it was done or there is nothing left to revoke.
    /// </summary>
    private async Task OfferPreviousRevocationAsync(IssuanceOutcome outcome, KeyFileIssuance issuance)
    {
        if (issuance.Previous is not { } previous)
        {
            return;
        }

        var plan = await Services.Issuance.PlanPreviousRevocationAsync(issuance, Services.Lifetime).ConfigureAwait(true);
        if (plan is null)
        {
            Services.IssuanceSession.SettlePreviousRevocation(outcome);
            return;
        }

        if (IsDisposed)
        {
            return;
        }

        var (ran, result) = await PreviewAsync(plan, Localizer[L.CertificatesIssue.PreviousRevocationTitle]).ConfigureAwait(true);
        if (CaPlanPreview.Revoked(result))
        {
            Services.IssuanceSession.SettlePreviousRevocation(outcome);
        }

        if (ran)
        {
            var query = new CaViewQuery(null) { SerialNumber = previous.SerialNumber };
            await foreach (var batch in Services.Ca.ReadAsync(previous.Ca, query, Services.Lifetime).ConfigureAwait(true))
            {
                foreach (var row in batch)
                {
                    Show(previous.Ca, row);
                }
            }

            UpdateCounts();
            RefreshActionStates();
        }
    }

    private void ShowFailure(Exception exception)
    {
        var code = ResultCode.Of(exception);
        Status.Show(PageStatus.Error(Services.Errors.Translate(exception), new PageStatusLog(L.CertificatesCa.PageActionFailed).WithCode(code)));
    }

    private void RefreshActionStates()
    {
        ApproveCommand.NotifyCanExecuteChanged();
        DenyCommand.NotifyCanExecuteChanged();
        RevokeCommand.NotifyCanExecuteChanged();
        UnrevokeCommand.NotifyCanExecuteChanged();
        PublishCrlCommand.NotifyCanExecuteChanged();
        PublishDeltaCrlCommand.NotifyCanExecuteChanged();
        ConfirmRevocationCommand.NotifyCanExecuteChanged();
        OpenAccountCommand.NotifyCanExecuteChanged();
        ShowInTreeCommand.NotifyCanExecuteChanged();
        ShowHistoryCommand.NotifyCanExecuteChanged();
        ShowCertificateCommand.NotifyCanExecuteChanged();
        SaveCertificateCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ApproveDisabledReason));
        OnPropertyChanged(nameof(DenyDisabledReason));
        OnPropertyChanged(nameof(RevokeDisabledReason));
        OnPropertyChanged(nameof(UnrevokeDisabledReason));
        OnPropertyChanged(nameof(PublishCrlDisabledReason));
    }

    /// <summary>
    /// The revocation panel names no certificate, only their number: it closes when the selection is no longer the one it was opened
    /// for, so that nobody revokes what is no longer selected.
    /// </summary>
    private void CloseStaleRevocation()
    {
        if (Revocation is { } panel)
        {
            var rows = ActionRows;
            if (rows.Count != panel.Rows.Count || rows.Any(r => !panel.Rows.Contains(r)))
            {
                Revocation = null;
            }
        }
    }

    private void ClearDetails()
    {
        _certificate = null;
        CertificateDetails = [];
    }

    private void RebuildDetails()
    {
        if (_certificate is not { } summary)
        {
            CertificateDetails = [];
            return;
        }

        var details = new List<CertificateDetailViewModel>();
        void Add(string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                details.Add(new CertificateDetailViewModel(Localizer[key], value));
            }
        }

        Add(L.Certificates.DetailSubject, summary.Subject);
        Add(L.Certificates.DetailIssuer, summary.Issuer);
        Add(L.Certificates.DetailSerialNumber, summary.SerialNumber);
        Add(L.Certificates.DetailValidFrom, PkiDisplay.Date(Localizer, summary.NotBefore));
        Add(L.Certificates.DetailValidTo, PkiDisplay.Date(Localizer, summary.NotAfter));
        Add(L.Certificates.ColumnPurposes, CertificateTexts.Purpose(Localizer, summary));
        Add(L.Certificates.DetailUpn, string.Join(Environment.NewLine, summary.SanUpn));
        Add(L.Certificates.DetailEmail, string.Join(Environment.NewLine, summary.SanEmail));
        Add(L.Certificates.DetailDns, string.Join(Environment.NewLine, summary.SanDns));
        Add(L.Certificates.DetailPublicKey, summary.KeySize is { } size
            ? Localizer.Format(L.Certificates.KeyWithSize, summary.KeyAlgorithm, size.ToString(Localizer.Culture))
            : summary.KeyAlgorithm);
        Add(L.Certificates.DetailSignatureAlgorithm, summary.SignatureAlgorithm);
        Add(L.Certificates.ColumnThumbprint, summary.Thumbprint);
        Add(L.Certificates.DetailSha256, summary.Sha256);
        CertificateDetails = details;
    }

    partial void OnIsBusyChanged(bool value) => RefreshActionStates();

    partial void OnRevocationChanged(CaRevocationViewModel? value) => ConfirmRevocationCommand.NotifyCanExecuteChanged();
}
