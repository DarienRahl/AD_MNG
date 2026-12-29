using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Issuance;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The step <i>Podgląd</i> and the run (docs/dev/p-certificate-services.md 3.3): the plan of rule 5, its ticks, Stop.</summary>
public sealed partial class CertificatesIssuePageViewModel
{
    private readonly HashSet<string> _confirmedOwners = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _keepPrevious = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _excluded = new(StringComparer.OrdinalIgnoreCase);
    private ChangePlan? _plan;
    private ActivityViewModel? _activity;
    private int _planning;

    /// <summary>The people of the plan with their rows.</summary>
    public BulkObservableCollection<IssuePlanPersonViewModel> PlanPeople { get; } = [];

    /// <summary>The plan is being made (also again after a tick).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(BackCommand), nameof(RunCommand), nameof(ReplanCommand), nameof(AddObjectsCommand), nameof(AddAddressesCommand), nameof(ClearPeopleCommand), nameof(ShowResultsCommand))]
    public partial bool IsPlanning { get; private set; }

    /// <summary>The run executes (<see cref="StopCommand"/>).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(BackCommand), nameof(RunCommand), nameof(ReplanCommand), nameof(StopCommand), nameof(AddObjectsCommand), nameof(AddAddressesCommand), nameof(ClearPeopleCommand), nameof(ShowResultsCommand))]
    public partial bool IsRunning { get; private set; }

    /// <summary>
    /// A tick changed and no plan matches the ticks yet: the plan is being made again, or that was stopped or failed. The run is
    /// not offered until a plan matches (<see cref="ReplanCommand"/>), so that the choices on screen are the ones that run.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(ReplanCommand))]
    public partial bool IsPlanStale { get; private set; }

    /// <summary>Which fields the CA takes from the request and which from Active Directory, for the chosen template.</summary>
    [ObservableProperty]
    public partial string CaFieldsText { get; private set; } = string.Empty;

    /// <summary>"Do wystawienia: 3; z błędami: 1; wykluczone: 0".</summary>
    [ObservableProperty]
    public partial string PreviewSummary { get; private set; } = string.Empty;

    /// <summary>What the enrollment-agent restrictions say about the people of the run.</summary>
    [ObservableProperty]
    public partial string RestrictionsText { get; private set; } = string.Empty;

    /// <summary>The <c>certreq</c> equivalent of the plan (never a password).</summary>
    [ObservableProperty]
    public partial string PowerShellScript { get; private set; } = string.Empty;

    /// <summary>"Wystaw (3)".</summary>
    [ObservableProperty]
    public partial string RunText { get; private set; } = string.Empty;

    private async Task PlanFromFilesAsync()
    {
        if (!TryReadTypedPassword(out var typed))
        {
            return;
        }

        ForgetTypedPassword();
        _typed = typed;
        _confirmedOwners.Clear();
        _keepPrevious.Clear();
        _excluded.Clear();
        if (await PlanAsync().ConfigureAwait(true))
        {
            ClearPasswordBoxes();
            Step = IssueStep.Preview;
            UpdateSummary();
            RunCommand.NotifyCanExecuteChanged();
        }
        else
        {
            ForgetTypedPassword();
        }
    }

    private async Task<bool> PlanAsync(PageStatusAction? retry = null)
    {
        if (Services.Sessions.Current is not { } session || SelectedTemplate is not { } template
            || SelectedAuthority is not { } authority || SelectedAgent is not { } agent)
        {
            return false;
        }

        var request = new IssuancePlanRequest([.. Ticked.Select(p => p.Person)], authority.Target, template.Template, agent.Agent, RootFolder.Trim())
        {
            PfxEncryption = SelectedEncryption?.Value ?? Core.Pki.KeyFiles.KeyFilePfxEncryption.Aes256Sha256,
            WriteSig = OffersSig && WriteSig,
            SigForcePasswordChange = OffersSig && ForcePasswordChange,
            PasswordLength = PasswordLength,
            TypedPassword = _typed?.Reveal(),
            ConfirmedOwners = new HashSet<string>(_confirmedOwners, StringComparer.OrdinalIgnoreCase),
            KeepPreviousFor = new HashSet<string>(_keepPrevious, StringComparer.OrdinalIgnoreCase),
        };
        _planning++;
        IsPlanning = true;
        try
        {
            return await OperateAsync(L.CertificatesIssue.Planning, async token =>
            {
                var plan = await Services.Issuance.PlanAsync(request, token).ConfigureAwait(true);
                token.ThrowIfCancellationRequested();
                IsPlanStale = false;
                ShowPlan(session, plan);
            }, retry: retry).ConfigureAwait(true);
        }
        finally
        {
            IsPlanning = --_planning > 0;
        }
    }

    private void ShowPlan(IDirectorySession session, ChangePlan plan)
    {
        _plan = plan;
        var builder = new PreviewBuilder(Localizer, Services.Errors, Services.Sessions.Formatter, session.Schema, Services.Time);
        PlanPeople.ReplaceAll([.. builder.Build(plan).Select(o => DescribePlanPerson(session, o))]);
        // A script of a plan that does not match the ticks could revoke what the operator unticked.
        PowerShellScript = IsPlanStale ? string.Empty : Services.Engines.PowerShell.Export(plan, plan.Server ?? session.Info.Server, session.Schema);
        UpdatePlanTexts();
    }

    private IssuePlanPersonViewModel DescribePlanPerson(IDirectorySession session, PreviewObjectViewModel preview)
    {
        var plan = preview.Plan;
        var dn = plan.DistinguishedName;
        var issues = plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues)).ToList();
        var severity = issues.Count == 0 ? RowSeverity.None : issues.Max(i => i.Severity) switch
        {
            IssueSeverity.Error => RowSeverity.Error,
            IssueSeverity.Warning => RowSeverity.Warning,
            _ => RowSeverity.Info,
        };
        preview.IsIncluded = preview.CanToggle && !_excluded.Contains(dn);
        var revokes = plan.Changes.Any(c => c.Action == ChangeAction.RevokeCertificate);
        var keeps = _keepPrevious.Contains(dn);
        // A rebuild of a stale plan (a language switch) keeps the box it showed, whatever that plan says about a revocation.
        var canRevoke = revokes || keeps
            || (IsPlanStale && PlanPeople.Any(p => p.CanRevokePrevious && string.Equals(p.DistinguishedName, dn, StringComparison.OrdinalIgnoreCase)));
        return new IssuePlanPersonViewModel(
            preview,
            string.Join(" ", issues.Select(i => Services.Errors.TranslateIssue(i, session.Schema)).Distinct(StringComparer.Ordinal)),
            severity,
            needsOwnerConfirmation: issues.Any(i => i.Code == KeyFileIssueCodes.OwnerUnconfirmed),
            ownerConfirmed: _confirmedOwners.Contains(dn),
            canRevokePrevious: canRevoke,
            revokePrevious: canRevoke && !keeps,
            ownerChanged: OnOwnerTick,
            revokeChanged: OnRevokeTick,
            includeChanged: OnIncludeChanged);
    }

    private void OnOwnerTick(IssuePlanPersonViewModel person, bool confirmed)
    {
        if (confirmed)
        {
            _confirmedOwners.Add(person.DistinguishedName);
        }
        else
        {
            _confirmedOwners.Remove(person.DistinguishedName);
        }

        OnTickChanged();
    }

    private void OnRevokeTick(IssuePlanPersonViewModel person, bool revoke)
    {
        if (revoke)
        {
            _keepPrevious.Remove(person.DistinguishedName);
        }
        else
        {
            _keepPrevious.Add(person.DistinguishedName);
        }

        OnTickChanged();
    }

    private void OnTickChanged()
    {
        if (Step != IssueStep.Preview)
        {
            return;
        }

        // Until a plan matches the ticks nothing runs: a replan that is stopped or fails leaves it so (also a tick made while
        // the run executes, which cannot plan again).
        IsPlanStale = true;
        if (!IsRunning)
        {
            ReplanAsync().Forget();
        }
    }

    /// <summary><i>Przygotuj podgląd ponownie</i>: the plan with the ticks as they are, after a replan was stopped or failed.</summary>
    [RelayCommand(CanExecute = nameof(CanReplan))]
    private Task ReplanAsync() => PlanAsync(ReplanAction());

    private bool CanReplan() => Step == IssueStep.Preview && IsPlanStale && !IsPlanning && !IsRunning && !IsLoading;

    private PageStatusAction ReplanAction() => new(Localizer[L.CertificatesIssue.ReplanAction], ReplanCommand);

    partial void OnIsPlanStaleChanged(bool value)
    {
        if (value)
        {
            PowerShellScript = string.Empty;
        }

        UpdatePlanTexts();
        UpdateLasting();
    }

    private void OnIncludeChanged()
    {
        foreach (var person in PlanPeople)
        {
            if (person.CanToggle && !person.IsIncluded)
            {
                _excluded.Add(person.DistinguishedName);
            }
            else
            {
                _excluded.Remove(person.DistinguishedName);
            }
        }

        UpdatePlanTexts();
    }

    private void UpdatePlanTexts()
    {
        var runnable = PlanPeople.Count(p => p.CanToggle && p.IsIncluded);
        var failed = PlanPeople.Count(p => p.HasErrors);
        var excluded = PlanPeople.Count(p => p.CanToggle && !p.IsIncluded);
        PreviewSummary = _plan is null ? string.Empty
            : IsPlanStale ? Localizer[L.CertificatesIssue.PlanOutOfDate]
            : Localizer.Format(
                L.CertificatesIssue.PreviewSummary, PkiDisplay.Count(Localizer, runnable), PkiDisplay.Count(Localizer, failed), PkiDisplay.Count(Localizer, excluded));
        RunText = Localizer.Format(L.CertificatesIssue.RunButton, PkiDisplay.Count(Localizer, runnable));
        RestrictionsText = _plan is null || IsPlanStale ? string.Empty : Restrictions(_plan);
        CaFieldsText = _plan is null ? string.Empty : CaFields();
        RunCommand.NotifyCanExecuteChanged();
        if (Step == IssueStep.Preview)
        {
            UpdateSummary();
        }
    }

    /// <summary>
    /// What the CA replaces in the request (3.3): a subject built from Active Directory (with the account's SID unless the
    /// template leaves it out), else the request's own subject and alternative names.
    /// </summary>
    private string CaFields()
    {
        if (SelectedTemplate?.Template is not { } template)
        {
            return string.Empty;
        }

        if (template.EnrolleeSuppliesSubject)
        {
            return Localizer[L.CertificatesIssue.CaFieldsFromRequest];
        }

        var text = Localizer[L.CertificatesIssue.CaFieldsFromAd];
        return template.NoSecurityExtension ? text : text + " " + Localizer[L.CertificatesIssue.CaFieldsSid];
    }

    private string Restrictions(ChangePlan plan)
    {
        var codes = plan.Objects
            .Select(o => o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)).Select(i => i.Code).ToHashSet(StringComparer.Ordinal))
            .ToList();
        var excluded = codes.Count(c => c.Contains(KeyFileIssueCodes.AgentRestricted));
        if (excluded > 0)
        {
            return Localizer.Format(L.CertificatesIssue.RestrictionsExclude, PkiDisplay.Count(Localizer, excluded));
        }

        if (codes.Any(c => c.Contains(KeyFileIssueCodes.AgentRestrictionsNotChecked)))
        {
            return Localizer[L.CertificatesIssue.RestrictionsNotChecked];
        }

        return codes.Any(c => c.Contains(KeyFileIssueCodes.NoAgentRestrictions))
            ? Localizer[L.CertificatesIssue.RestrictionsNone]
            : Localizer[L.CertificatesIssue.RestrictionsAllow];
    }

    private void RebuildPlanTexts()
    {
        if (_plan is { } plan && Services.Sessions.Current is { } session)
        {
            ShowPlan(session, plan);
        }
        else
        {
            UpdatePlanTexts();
        }
    }

    private void DiscardPlan()
    {
        _plan = null;
        IsPlanStale = false;
        PlanPeople.ReplaceAll([]);
        PreviewSummary = string.Empty;
        RestrictionsText = string.Empty;
        CaFieldsText = string.Empty;
        PowerShellScript = string.Empty;
        RunText = string.Empty;
        ForgetTypedPassword();
        UpdateLasting();
    }

    /// <summary><i>Kopiuj skrypt</i>: the <c>certreq</c> equivalent (no secret in it).</summary>
    [RelayCommand]
    private void CopyScript()
    {
        if (PowerShellScript.Length > 0 && Services.Ui.Clipboard.SetText(PowerShellScript))
        {
            Services.Ui.Notifications.Show(NotificationSeverity.Success, Localizer[L.CertificatesIssue.ScriptCopied]);
        }
    }

    /// <summary>
    /// <i>Wystaw (n)</i>: the included people of the plan, one after another; many people or a revocation ask to type the number
    /// first. The outcomes go to the connection's <see cref="IIssuanceSession"/> whatever happens to the window, which may be
    /// closed with <i>Zamknij i kontynuuj w tle</i>.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        if (Services.Sessions.Current is not { } session || _plan is not { } plan || IsPlanStale)
        {
            return;
        }

        var excluded = Excluded().ToHashSet(ReferenceEqualityComparer.Instance);
        var run = plan with { Objects = [.. plan.Objects.Where(o => !excluded.Contains(o))] };
        var executable = run.ExecutableCount;
        if (executable == 0)
        {
            return;
        }

        var title = string.IsNullOrWhiteSpace(run.Title) ? Localizer[L.CertificatesIssue.PlanTitle] : run.Title;
        var revokes = run.Objects.Any(o => !o.HasErrors && o.Changes.Any(c => c.Action == ChangeAction.RevokeCertificate));
        if (revokes || executable > Services.Settings.Current.ConfirmationThreshold)
        {
            var expected = executable.ToString(CultureInfo.InvariantCulture);
            var message = Localizer.Format(L.Batch.ConfirmExecute, executable, title, expected, ConfirmationText.Domain(session));
            if (!await Services.Ui.Dialogs.ConfirmTypedAsync(title, message, expected).ConfigureAwait(true))
            {
                return;
            }

            // The window stays usable under the question: a plan that is not the one asked about does not run – also not one whose
            // ticks changed meanwhile.
            if (IsDisposed || !ReferenceEquals(Services.Sessions.Current, session) || !ReferenceEquals(_plan, plan) || IsPlanStale
                || !excluded.SetEquals(Excluded()))
            {
                return;
            }
        }

        using var execution = ExecutionStatus.Begin(Status, Localizer, title, ConfirmationText.Domain(session), run.Objects.Count);
        IsRunning = true;
        BatchResult result;
        try
        {
            result = await Services.Issuance.ExecuteAsync(run, title, session, activity =>
            {
                _activity = activity;
                execution.Follow(activity);
                StopCommand.NotifyCanExecuteChanged();
            }, CancellationToken.None).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!execution.LeftWindow)
            {
                execution.Fail(Services.Errors.Translate(ex), ResultCode.Of(ex));
            }

            return;
        }
        finally
        {
            _activity = null;
            IsRunning = false;
        }

        if (execution.LeftWindow || IsDisposed)
        {
            return;
        }

        var issued = result.Objects.Count(o => o.Changes.Any(c => c.CertificateAuthority?.Issuance is not null));
        _skippedCount = plan.Objects.Count - issued;
        DiscardPlan();
        RefreshResults();
        Step = IssueStep.Results;
        UpdateSummary();
        execution.Complete(result, result.FailedCount > 0 ? Localizer[L.ChangeStatus.ReasonsNext] : null);
    }

    private bool CanRun() => Step == IssueStep.Preview && !IsLoading && !IsPlanning && !IsRunning && !IsPlanStale && _plan is not null
        && PlanPeople.Any(p => p.CanToggle && p.IsIncluded);

    /// <summary>The plan's objects of the people the operator unticked.</summary>
    private IEnumerable<ObjectPlan> Excluded() => PlanPeople.Where(p => p.CanToggle && !p.IsIncluded).Select(p => p.Plan);

    /// <summary><i>Zatrzymaj</i>: the person in progress is finished, no other is started.</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop()
    {
        if (_activity?.CancelCommand is { } cancel && cancel.CanExecute(null))
        {
            cancel.Execute(null);
        }
    }

    private bool CanStop() => IsRunning && _activity is not null;
}
