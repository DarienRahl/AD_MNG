using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// <i>Wystaw dla wielu osób…</i> (docs/dev/p-certificate-services.md 3.3, 3.4): signing certificates for many people on behalf of
/// them (EOBO) into <c>.pfx</c> files – and <c>.sig</c> files while <see cref="OffersSig"/> –, in six steps – <i>Osoby</i>,
/// <i>Urząd i szablon</i>, <i>Agent</i>, <i>Pliki i hasła</i>, <i>Podgląd</i> (the plan, rule 5) and <i>Wyniki</i> (the
/// connection's <see cref="IIssuanceSession"/>, so a window that was closed and opened again still shows them). Everything
/// lives in memory only (rule 1); passwords are masked and cleared with <see cref="ClearPasswordsCommand"/> (rule 2).
/// </summary>
/// <remarks>
/// <para><b>What the view binds</b> besides <see cref="CertificatesPageBase"/>: <c>PageToolbar</c> – the step indicator
/// (<see cref="Steps"/>), <see cref="ShowResultsCommand"/> (while <see cref="HasResults"/>); <c>PageContent</c> – one panel per
/// <see cref="Step"/> (<see cref="IsPeopleStep"/>…<see cref="IsResultsStep"/>) with <see cref="NextCommand"/> and
/// <see cref="BackCommand"/> below the first four.</para>
/// <list type="bullet">
/// <item><description><i>Osoby</i>: a tick per row (<see cref="IssuePersonViewModel.IsIncluded"/>),
/// <see cref="ShowHistoryCommand"/> (parameter: a row of this step, of the preview or of the results),
/// <see cref="AddObjectsCommand"/>, <see cref="AddressText"/> with
/// <see cref="AddAddressesCommand"/> and <see cref="ScopeText"/>, the grid of <see cref="People"/>
/// (<see cref="RemovePersonCommand"/>, <see cref="ClearPeopleCommand"/>), <see cref="AddressProblems"/>
/// (<see cref="ChooseMatchCommand"/>, <see cref="DismissProblemCommand"/>), <see cref="PeopleText"/> and
/// <see cref="PeopleNote"/>.</description></item>
/// <item><description><i>Urząd i szablon</i>: <see cref="Templates"/> / <see cref="SelectedTemplate"/> (a template that cannot be
/// chosen stays listed with its <see cref="IssueTemplateViewModel.BlockerText"/>), <see cref="Authorities"/> /
/// <see cref="SelectedAuthority"/>, <see cref="TemplateNotice"/>.</description></item>
/// <item><description><i>Agent</i>: <see cref="Agents"/> / <see cref="SelectedAgent"/> (usable ones can be picked),
/// <see cref="AgentNotice"/>.</description></item>
/// <item><description><i>Pliki i hasła</i>: <see cref="RootFolder"/> with <see cref="BrowseRootCommand"/> and
/// <see cref="RootProblem"/>, <see cref="LayoutPreview"/>, <see cref="WriteSig"/> and <see cref="ForcePasswordChange"/> (both
/// shown only while <see cref="OffersSig"/>), <see cref="EncryptionOptions"/> /
/// <see cref="SelectedEncryption"/> with <see cref="EncryptionWarning"/>,
/// <see cref="UseTypedPassword"/> (enabled by <see cref="CanTypePassword"/>) with the two password boxes
/// (<see cref="PasswordInput"/>, <see cref="RepeatPasswordInput"/>), <see cref="PasswordProblem"/> and
/// <see cref="GeneratedPasswordText"/>.</description></item>
/// <item><description><i>Podgląd</i>: <see cref="PlanPeople"/> (include, owner and revocation ticks), <see cref="PreviewSummary"/>,
/// <see cref="RestrictionsText"/>, <see cref="CaFieldsText"/>, <see cref="PowerShellScript"/> (<see cref="CopyScriptCommand"/>),
/// <see cref="RunCommand"/> (<see cref="RunText"/>) and <see cref="StopCommand"/> while <see cref="IsRunning"/>. While
/// <see cref="IsPlanStale"/> the run is not offered and <see cref="ReplanCommand"/> makes the preview again.</description></item>
/// <item><description><i>Wyniki</i>: <see cref="Results"/> (the row commands), <see cref="ResultsSummary"/>,
/// <see cref="SkippedText"/>, <see cref="ClearPasswordsCommand"/>, <see cref="SaveReportCommand"/>,
/// <see cref="NewIssuanceCommand"/> and the QR panel (<see cref="SmsRow"/>, <see cref="SmsNumber"/>,
/// <see cref="SmsNumberProblem"/>, <see cref="SmsPayload"/> – encoded into the QR picture by the view, in memory –,
/// <see cref="HideSmsCommand"/>).</description></item>
/// </list>
/// </remarks>
public sealed partial class CertificatesIssuePageViewModel : CertificatesPageBase
{
    private readonly SerialCancellation _work = new();
    private IReadOnlyList<string>? _requestedPeople;
    private bool _opened;

    /// <param name="services">The window's services.</param>
    /// <param name="navigate">Shows another page of the window.</param>
    public CertificatesIssuePageViewModel(CertificatesServices services, Action<PkiPageRequest>? navigate = null)
        : base(services, PkiPageKind.Issue, navigate)
    {
        Steps = [.. Enum.GetValues<IssueStep>().Select(s => new IssueStepViewModel(s))];
        RootFolder = services.Settings.Current.Pki.KeyFileRoot ?? string.Empty;
        WriteSig = services.Features.SigFiles;
        ForcePasswordChange = services.Features.SigFiles && services.Settings.Current.Pki.SigForceChangeAtFirstUse;
        BuildOptions();
        ShowStep();
        BuildStepTitles();
        services.IssuanceSession.Changed += OnRowsChanged;
    }

    /// <summary>The six steps (the current and the done ones are marked).</summary>
    public IReadOnlyList<IssueStepViewModel> Steps { get; }

    /// <summary>The step shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPeopleStep), nameof(IsTemplateStep), nameof(IsAgentStep), nameof(IsFilesStep), nameof(IsPreviewStep), nameof(IsResultsStep))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(BackCommand), nameof(RunCommand), nameof(ShowResultsCommand))]
    public partial IssueStep Step { get; private set; }

    public bool IsPeopleStep => Step == IssueStep.People;

    public bool IsTemplateStep => Step == IssueStep.Template;

    public bool IsAgentStep => Step == IssueStep.Agent;

    public bool IsFilesStep => Step == IssueStep.Files;

    public bool IsPreviewStep => Step == IssueStep.Preview;

    public bool IsResultsStep => Step == IssueStep.Results;

    protected override PageStatus? PageLastingState
    {
        get
        {
            if (!Services.Issuance.CanIssue)
            {
                return PageStatus.Attention(
                    Localizer[L.CertificatesIssue.NotAvailable], new PageStatusLog(L.CertificatesIssue.NotAvailable), canClose: false);
            }

            var availability = Services.Ca.Availability;
            if (availability.State != CaClientState.Available)
            {
                return PageStatus.Attention(AvailabilityText(availability), new PageStatusLog(L.CertificatesCa.ClientStateKey(availability.State)), canClose: false);
            }

            return Step == IssueStep.Preview && IsPlanStale
                ? PageStatus.Attention(Localizer[L.CertificatesIssue.PlanOutOfDate], new PageStatusLog(L.CertificatesIssue.PlanOutOfDate), ReplanAction(), canClose: false)
                : null;
        }
    }

    /// <summary><i>Dalej</i>: the next step; on <i>Pliki i hasła</i> it plans the run.</summary>
    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextAsync()
    {
        switch (Step)
        {
            case IssueStep.People:
                Step = IssueStep.Template;
                break;
            case IssueStep.Template:
                Step = IssueStep.Agent;
                break;
            case IssueStep.Agent:
                Step = IssueStep.Files;
                RefreshLayout();
                break;
            case IssueStep.Files:
                await PlanFromFilesAsync().ConfigureAwait(true);
                break;
        }

        UpdateSummary();
    }

    /// <summary><i>Wstecz</i>: the previous step (the plan is dropped on the way back from <i>Podgląd</i>).</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        if (Step == IssueStep.Preview)
        {
            DiscardPlan();
        }

        Step--;
        UpdateSummary();
    }

    /// <summary><i>Pokaż wyniki</i>: the outcomes of this connection window's runs.</summary>
    [RelayCommand(CanExecute = nameof(CanShowResults))]
    private void ShowResults()
    {
        DiscardPlan();
        RefreshResults();
        Step = IssueStep.Results;
        UpdateSummary();
    }

    private bool CanGoNext() => !IsLoading && !IsAdding && !IsPlanning && !IsRunning && Step switch
    {
        IssueStep.People => People.Any(p => p.IsIncluded),
        IssueStep.Template => SelectedTemplate is { IsSelectable: true } && SelectedAuthority is not null,
        IssueStep.Agent => SelectedAgent is { IsUsable: true },
        IssueStep.Files => IsRootValid && Services.Issuance.CanIssue,
        _ => false,
    };

    private bool CanGoBack() => !IsPlanning && !IsRunning && Step is not (IssueStep.People or IssueStep.Results);

    private bool CanShowResults() => HasResults && !IsPlanning && !IsRunning && Step != IssueStep.Results;

    protected override bool Apply(PkiPageRequest request)
    {
        if (request.People.Count == 0 || IsRunning)
        {
            return false;
        }

        ResetWizard();
        _requestedPeople = request.People;
        _opened = true;
        return true;
    }

    protected override async Task LoadCoreAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        if (!_opened)
        {
            _opened = true;
            if (_requestedPeople is null && Services.IssuanceSession.Outcomes.Count > 0)
            {
                Step = IssueStep.Results;
            }
        }

        RefreshResults();
        if (Services.Issuance.CanIssue)
        {
            ReportStage(L.CertificatesIssue.StageTemplates);
            var fits = await Services.Issuance.GetTemplatesAsync(IsRefresh, cancellationToken).ConfigureAwait(true);
            var snapshot = await Services.Pki.Snapshot.GetAsync(false, null, cancellationToken).ConfigureAwait(true);
            ReportStage(L.CertificatesIssue.StageAgents);
            var agents = await Services.Issuance.ListAgentsAsync(cancellationToken).ConfigureAwait(true);
            cancellationToken.ThrowIfCancellationRequested();
            ShowTemplates(snapshot, fits);
            ShowAgents(agents);
        }

        if (_requestedPeople is { } requested)
        {
            await AddDnsAsync(requested, count => ReportStage(L.CertificatesIssue.StagePeople, count), cancellationToken).ConfigureAwait(true);
            _requestedPeople = null;
        }

        // A plan made before this read describes an older state: it goes back to the choices.
        if (Step == IssueStep.Preview && !IsRunning)
        {
            DiscardPlan();
            Step = IssueStep.Files;
        }

        UpdateSummary();
    }

    protected override void RefreshCommands()
    {
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        ShowResultsCommand.NotifyCanExecuteChanged();
        AddObjectsCommand.NotifyCanExecuteChanged();
        AddAddressesCommand.NotifyCanExecuteChanged();
        ClearPeopleCommand.NotifyCanExecuteChanged();
        RunCommand.NotifyCanExecuteChanged();
        ReplanCommand.NotifyCanExecuteChanged();
    }

    protected override void OnClear()
    {
        ResetWizard();
        _opened = false;
    }

    protected override void OnSettingsChanged()
    {
        // The folder chosen in the settings meanwhile is offered while the step has none; a typed one stays.
        if (string.IsNullOrWhiteSpace(RootFolder) && Services.Settings.Current.Pki.KeyFileRoot is { Length: > 0 } root)
        {
            RootFolder = root;
        }

        RefreshLayout();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        BuildStepTitles();
        RebuildTexts();
        UpdateSummary();
    }

    protected override void Dispose(bool disposing)
    {
        Services.IssuanceSession.Changed -= OnRowsChanged;
        _work.Cancel();
        DiscardPlan();
        HideSms();
        base.Dispose(disposing);
    }

    /// <summary>
    /// The wizard is as new: the options stay (folder, encryption, the .sig when offered), the people, the plan and the QR go.
    /// </summary>
    private void ResetWizard()
    {
        _work.Cancel();
        DiscardPlan();
        ClearPeopleCore();
        AddressText = string.Empty;
        HideSms();
        SkippedText = string.Empty;
        // A password typed for one person, in one session, is never offered for the next.
        ClearPasswordBoxes();
        UseTypedPassword = false;
        ShowPasswordProblem(null);
        Step = IssueStep.People;
    }

    private void RebuildTexts()
    {
        RefreshPeopleTexts();
        RebuildOptionTexts();
        RebuildPlanTexts();
        RefreshResults();
        BuildOptions();
        OnPropertyChanged(nameof(ScopeText));
    }

    private void BuildStepTitles()
    {
        foreach (var step in Steps)
        {
            step.Title = Localizer[L.CertificatesIssue.StepKey(step.Step)];
        }
    }

    private void ShowStep()
    {
        if (Steps is null)
        {
            return;
        }

        foreach (var step in Steps)
        {
            step.IsCurrent = step.Step == Step;
            step.IsDone = step.Step < Step;
        }
    }

    partial void OnStepChanged(IssueStep value)
    {
        ShowStep();
        ReplanCommand.NotifyCanExecuteChanged();
    }

    private void UpdateSummary()
    {
        SetSummary(Step switch
        {
            IssueStep.Results => ResultsSummary,
            IssueStep.Preview => PreviewSummary,
            _ => People.Count > 0 ? PeopleText : string.Empty,
        });
    }

    private string AvailabilityText(CaClientAvailability availability) =>
        availability is { State: CaClientState.NeedsWindowsAccount, AccountName: { } account }
            ? Localizer.Format(L.CertificatesCa.NeedsWindowsAccountNamed, account)
            : Localizer.Format(L.CertificatesWindow.StartReach, Localizer[L.CertificatesCa.ClientStateKey(availability.State)]);

    /// <summary>
    /// Runs one operation of the page with Stop on the status line; a failure becomes the line's error. True when it ran to
    /// its end.
    /// </summary>
    private async Task<bool> OperateAsync(
        string titleKey,
        Func<CancellationToken, Task> work,
        OperationWrites writes = OperationWrites.None,
        bool canCancel = true,
        PageStatusAction? retry = null)
    {
        var title = Localizer[titleKey];
        var token = _work.Next();
        using var operation = Status.Begin(title, new PageStatusLog(titleKey), canCancel: canCancel, writes: writes);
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
                PageStatusText.Failure(title, Services.Errors.Translate(ex), null, code), new PageStatusLog(titleKey).WithCode(code), retry);
            return false;
        }
    }
}
