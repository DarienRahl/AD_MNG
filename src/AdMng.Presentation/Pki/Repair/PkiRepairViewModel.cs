using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Repair;
using AdMng.Core.PrivilegedAccess;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Repair;

/// <summary>
/// The repair dialog of one finding about a certificate template (docs/dev/p3-pki-remediation.md 1, 4 and 5): the repairs of
/// the finding with their reasons when they are not available, the principals a permission repair takes rights from (broad
/// ones checked, no repair checked) and <i>Przygotuj plan</i>, which reads the template live and counts the accounts that can
/// enroll before and after (progress and Stop). A plan with steps closes the dialog (<see cref="Plan"/>,
/// <see cref="PreviewRequest"/>); one without says why and stays. Writes nothing: the change plan preview does, after the
/// operator typed the template name. Directory data lives only here, in memory (rule 1).
/// </summary>
public sealed partial class PkiRepairViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly PkiServices _pki;
    private readonly PkiSnapshot _snapshot;
    private readonly PkiEnrollmentExpansion _expansion;
    private readonly PkiFinding _finding;
    private readonly CertificateTemplate _template;
    private PkiFindingRowViewModel _row;
    private AclObjectTypes? _types;
    private PkiRepairRequest? _request;

    // Why the last plan had nothing to do (translated again after a language change).
    private IReadOnlyList<ValidationIssue> _issues = [];

    /// <param name="pki">The window's PKI services.</param>
    /// <param name="snapshot">The snapshot of the review (the template and the CAs).</param>
    /// <param name="expansion">The enrollment expansion of the review (the groups, the principal classes and the account counts).</param>
    /// <param name="finding">A finding about a template of the snapshot that can be repaired.</param>
    /// <exception cref="ArgumentException">The finding cannot be repaired or its template is not in the snapshot.</exception>
    public PkiRepairViewModel(PkiServices pki, PkiSnapshot snapshot, PkiEnrollmentExpansion expansion, PkiFinding finding)
        : base((pki ?? throw new ArgumentNullException(nameof(pki))).Ui)
    {
        _pki = pki;
        _snapshot = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
        _expansion = expansion ?? throw new ArgumentNullException(nameof(expansion));
        _finding = finding ?? throw new ArgumentNullException(nameof(finding));
        _template = (PkiRepairCatalog.IsRepairable(finding) ? snapshot.Templates.FirstOrDefault(t => t.ObjectGuid == finding.ObjectId) : null)
            ?? throw new ArgumentException("The finding is not a repairable finding about a template of the snapshot.", nameof(finding));
        Status = new PageStatusHolder(Localizer, Services.Dispatcher, Services.Lists.StatusLog);
        _row = Row();
    }

    public override string WindowTitle => Localizer.Format(L.PkiRepair.WindowTitle, TemplateName);

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    /// <summary>The template's display name, else its cn.</summary>
    public string TemplateName => string.IsNullOrWhiteSpace(_template.DisplayName) ? _template.Cn : _template.DisplayName;

    /// <summary>The name the operator types to execute the plan.</summary>
    public string TemplateCn => _template.Cn;

    /// <summary>What the dialog does: nothing is written before the preview and the typed name.</summary>
    public string Intro => Localizer.Format(L.PkiRepair.Intro, TemplateName);

    /// <summary>"ESC1 · Krytyczna · Wnioskujący podaje podmiot certyfikatu uwierzytelniania klienta".</summary>
    public string FindingHeader => $"{_row.Esc} · {_row.SeverityText} · {_row.Title}";

    /// <summary>The condition of the finding with its values.</summary>
    public string FindingMessage => _row.Message;

    /// <summary>The repairs of the finding (empty until the permissions were read).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoRepairText), nameof(PrepareHint))]
    [NotifyCanExecuteChangedFor(nameof(PrepareCommand))]
    public partial IReadOnlyList<PkiRepairChoiceViewModel> Choices { get; private set; } = [];

    /// <summary>None of the repairs is available (each says why), null otherwise.</summary>
    public string? NoRepairText => Choices.Count > 0 && !Choices.Any(c => c.IsAvailable) ? Localizer[L.PkiRepair.NothingAvailable] : null;

    /// <summary>What is missing before a plan can be prepared ("Choose at least one change."), null when nothing is.</summary>
    public string? PrepareHint
    {
        get
        {
            if (!Choices.Any(c => c.IsAvailable))
            {
                return null;
            }

            if (!Choices.Any(c => c.IsSelected))
            {
                return Localizer[L.PkiRepair.ChooseChange];
            }

            return Choices.FirstOrDefault(c => c is { IsSelected: true, HasTrustees: true } && c.SelectedSids().Count == 0) is { } choice
                ? Localizer.Format(L.PkiRepair.ChoosePrincipal, choice.Text)
                : null;
        }
    }

    /// <summary>Why the last plan had nothing to do (empty otherwise).</summary>
    public IReadOnlyList<string> Problems =>
        [.. _issues.Select(i => Errors.TranslateIssue(i, OpenedSessionSchema)).Distinct(StringComparer.Ordinal)];

    public bool HasProblems => _issues.Count > 0;

    /// <summary>The permissions of the directory's object types are read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(PrepareCommand), nameof(StopCommand), nameof(RetryCommand))]
    public partial bool IsReading { get; private set; }

    /// <summary>A plan is prepared.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(PrepareCommand), nameof(StopCommand))]
    public partial bool IsPreparing { get; private set; }

    public bool IsBusy => IsReading || IsPreparing;

    /// <summary>The choices can be changed (not while a plan is made from them, not after the session ended).</summary>
    public bool CanEdit => !IsPreparing && !IsSessionEnded;

    /// <summary>The plan that was prepared (set just before the dialog closes), null before.</summary>
    public PkiRepairPlan? Plan { get; private set; }

    /// <summary>
    /// The plan preview of <see cref="Plan"/>: the warnings as notes, what changes in words, and the template name to type
    /// (Enter does not execute).
    /// </summary>
    /// <exception cref="InvalidOperationException">No plan was prepared.</exception>
    public ChangePlanPreviewRequest PreviewRequest()
    {
        if (Plan is not { } plan || _request is not { } request)
        {
            throw new InvalidOperationException("No plan was prepared.");
        }

        var cn = plan.Before?.Cn ?? _template.Cn;
        return new ChangePlanPreviewRequest(plan.Plan, request.Title)
        {
            Notes = [.. plan.Warnings.Select(w => PkiRepairText.Warning(Localizer, w))],
            SettingChanges = PkiRepairText.SettingChanges(Localizer, plan, request, TrusteeName),
            ConfirmationText = cn,
            ConfirmationMessage = Localizer.Format(L.PkiRepair.ConfirmMessage, TemplateName, ConfirmationDomain, cn),
            ExecuteByEnter = false,
        };
    }

    /// <summary>Reads what the repairs are offered with (once; <see cref="RetryCommand"/> again after a failure).</summary>
    public override Task InitializeAsync() => _types is null && !IsReading ? ReadAsync() : Task.CompletedTask;

    private bool CanRetry() => !IsDisposed && !IsReading && _types is null && Session is not null;

    [RelayCommand(CanExecute = nameof(CanRetry))]
    private Task RetryAsync() => InitializeAsync();

    private bool CanPrepare() => !IsDisposed && !IsBusy && Session is not null && _types is not null
        && Choices.Any(c => c.IsSelected) && PrepareHint is null;

    /// <summary>
    /// <i>Przygotuj plan</i>: the planner reads the template again and counts the accounts. A plan with a step closes the
    /// dialog; a repair that does not apply any more keeps it open with the reasons.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPrepare))]
    private async Task PrepareAsync()
    {
        if (!CanPrepare() || Session is not { } session || _types is not { } types)
        {
            return;
        }

        var request = Request();
        var context = new PkiRepairContext(types, _expansion.Classifier!, _expansion.Groups, _snapshot.EnterpriseCas) { Time = _pki.Time };
        ShowIssues([]);
        using var preparing = Status.Begin(Localizer[L.PkiRepair.Preparing], new PageStatusLog(L.PkiRepair.Preparing));

        // After Begin: the commands (Stop) are asked again when the flag changes and need the operation then.
        IsPreparing = true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(preparing.Token, _pki.Lifetime);
        var token = linked.Token;
        try
        {
            var progress = Services.Dispatcher.CreateProgress<PkiExpansionProgress>(p => preparing.Report(
                Localizer.Format(L.PkiRepair.PreparingAccounts, PkiDisplay.Count(Localizer, p.Accounts)),
                log: new PageStatusLog(L.PkiRepair.PreparingAccounts, p.Accounts)));
            var plan = await Task.Run(() => PkiRepairPlanner.PlanAsync(session, request, context, progress, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (IsDisposed || IsSessionEnded)
            {
                return;
            }

            if (plan.Plan.Objects.All(o => o.Changes.Count == 0))
            {
                ShowIssues([.. plan.Plan.Objects.SelectMany(o => o.Issues)]);
                preparing.CompleteAttention(Localizer[L.PkiRepair.NothingPlanned], new PageStatusLog(L.PkiRepair.NothingPlanned));
                return;
            }

            Plan = plan;
            _request = request;
            preparing.Complete(null);
            RequestClose(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (!IsDisposed && !IsSessionEnded && preparing.IsCancelling)
            {
                preparing.CompleteAttention(Localizer[L.PkiRepair.PrepareStopped], new PageStatusLog(L.PkiRepair.PrepareStopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            preparing.CompleteError(
                PageStatusText.Failure(Localizer[L.PkiRepair.PrepareFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.PkiRepair.PrepareFailed).WithCode(code));
        }
        finally
        {
            IsPreparing = false;
        }
    }

    private bool CanStop() => IsBusy && Status.Operation is { IsCancelling: false };

    /// <summary>Stops the read or the preparation of the plan (the Stop of the status line). Nothing was written.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        Status.Operation?.Cancel();
        StopCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        Status.SetLasting(SessionEndedStatus);
        _row = Row();
        OnPropertyChanged(nameof(TemplateName));
        OnPropertyChanged(nameof(Intro));
        OnPropertyChanged(nameof(FindingHeader));
        OnPropertyChanged(nameof(FindingMessage));
        OnPropertyChanged(nameof(NoRepairText));
        OnPropertyChanged(nameof(PrepareHint));
        OnPropertyChanged(nameof(Problems));
        foreach (var choice in Choices)
        {
            choice.Refresh();
        }
    }

    protected override void OnSessionEnded()
    {
        Status.Operation?.Dispose();
        Status.SetLasting(SessionEndedStatus);
        OnPropertyChanged(nameof(CanEdit));
        PrepareCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        RetryCommand.NotifyCanExecuteChanged();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Counts only: no template name.</summary>
    public override string ToString() => $"{nameof(PkiRepairViewModel)}({Choices.Count} repairs)";

    private async Task ReadAsync()
    {
        if (IsDisposed)
        {
            return;
        }

        if (Session is not { } session)
        {
            Status.SetLasting(SessionEndedStatus ?? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false));
            return;
        }

        using var reading = Status.Begin(Localizer[L.PkiRepair.Reading], new PageStatusLog(L.PkiRepair.Reading));
        IsReading = true;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(reading.Token, _pki.Lifetime);
        var token = linked.Token;
        try
        {
            var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
            var types = await Task.Run(() => AclObjectTypes.ReadAsync(session, pageSize, token), token).ConfigureAwait(true);
            if (IsDisposed || IsSessionEnded)
            {
                return;
            }

            _types = types;
            var offers = PkiRepairCatalog.Offers(_finding, _template, types, _expansion.Classifier!);
            Choices = [.. offers.Select(o => new PkiRepairChoiceViewModel(Localizer, WithAccounts(o), OnSelectionChanged))];
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (!IsDisposed && !IsSessionEnded && reading.IsCancelling)
            {
                reading.CompleteAttention(
                    Localizer[L.PkiRepair.ReadStopped], new PageStatusLog(L.PkiRepair.ReadStopped),
                    new PageStatusAction(Localizer[L.Common.Retry], RetryCommand));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.PkiRepair.ReadFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.PkiRepair.ReadFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], RetryCommand));
        }
        finally
        {
            IsReading = false;
        }
    }

    /// <summary>
    /// The catalogue knows the account counts of the principals the finding names only; the expansion of the review knows them
    /// for every trustee of the template.
    /// </summary>
    private PkiRepairOffer WithAccounts(PkiRepairOffer offer)
    {
        if (offer.Trustees.Count == 0 || !_expansion.Templates.TryGetValue(_template.Cn, out var rights))
        {
            return offer;
        }

        return offer with
        {
            Trustees =
            [
                .. offer.Trustees.Select(trustee =>
                    rights.Trustees.FirstOrDefault(t => string.Equals(t.Sid, trustee.Sid, StringComparison.OrdinalIgnoreCase)) is not { } row
                        ? trustee
                        : trustee with
                        {
                            Name = string.IsNullOrWhiteSpace(trustee.Name) && !string.IsNullOrWhiteSpace(row.Name) ? row.Name : trustee.Name,
                            AccountCount = trustee.AccountCount >= 0 || !row.IsResolved ? trustee.AccountCount : row.AccountCount,
                        }),
            ],
        };
    }

    private PkiRepairRequest Request()
    {
        var chosen = Choices.Where(c => c.IsSelected).ToList();
        IReadOnlyList<string> Trustees(PkiRepairKind kind) => chosen.FirstOrDefault(c => c.Kind == kind)?.SelectedSids() ?? [];
        return new PkiRepairRequest(_template.Dn, [.. chosen.Select(c => c.Kind)])
        {
            EnrollmentTrustees = Trustees(PkiRepairKind.RemoveEnrollmentRights),
            WriteTrustees = Trustees(PkiRepairKind.RemoveWriteRights),
            FindingCodes = [_finding.Code],
            Title = Localizer.Format(L.PkiRepair.PlanTitle, TemplateName),
        };
    }

    private string TrusteeName(string sid) =>
        Choices.SelectMany(c => c.Trustees).FirstOrDefault(t => string.Equals(t.Sid, sid, StringComparison.OrdinalIgnoreCase))?.Name
        ?? PkiRepairText.PrincipalName(Localizer, sid, null);

    private void OnSelectionChanged()
    {
        ShowIssues([]);
        OnPropertyChanged(nameof(PrepareHint));
        PrepareCommand.NotifyCanExecuteChanged();
    }

    private void ShowIssues(IReadOnlyList<ValidationIssue> issues)
    {
        _issues = issues;
        OnPropertyChanged(nameof(Problems));
        OnPropertyChanged(nameof(HasProblems));
    }

    private PkiFindingRowViewModel Row() => new PkiFindingRows(Localizer, _snapshot).Row(_finding);
}
