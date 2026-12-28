using System.ComponentModel;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.MailAddresses;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.MailAddresses;

// Next, the preview, Back and closing (docs/dev/p3-mail-addresses.md 9). Every write goes through the change plan preview
// (rule 5).
public sealed partial class MailAddressesViewModel
{
    // The objects whose written values are not the original ones again (empty: nothing to lose by going back).
    private readonly HashSet<string> _changed = new(StringComparer.OrdinalIgnoreCase);
    private bool _changedDirectory;

    /// <summary>The change plan of the last <em>Next</em> (preview, execution, results, undo), or null on the Details step.</summary>
    [ObservableProperty]
    public partial ChangePlanPreviewViewModel? Preview { get; private set; }

    /// <summary>Something was written to the directory (the dialog's caller refreshes what it shows).</summary>
    public bool ChangedDirectory => _changedDirectory || Preview?.ChangedDirectory == true;

    /// <summary>
    /// Plans the action for the chosen recipients with the address checks on. What is missing or wrong in the fields is said
    /// in <see cref="Error"/> and nothing is planned.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanPlan))]
    private async Task NextAsync()
    {
        var session = Session;
        if (session is null || !CanPlan())
        {
            return;
        }

        var action = Action;
        var domain = MailAddressRules.NormalizeDomain(Domain);
        var template = LocalPartTemplate.Trim();
        var targets = Rows.Where(r => r.IsIncluded).Select(r => r.DistinguishedName).ToList();
        if (InputProblem(action, domain, template) is { } problem)
        {
            Error = problem;
            return;
        }

        Error = null;
        IsBusy = true;
        try
        {
            await PlanAsync(session, action, domain, template, targets).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            Status.Show(PageStatus.Error(
                PageStatusText.Failure(Localizer[L.MailAddresses.CheckFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.MailAddresses.CheckFailed).WithCode(code)));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanPlan() => CanEdit && IsComplete && !IsLoading && IncludedCount > 0 && Actions.Any(a => a.Value == Action);

    private string? InputProblem(MailAction action, string domain, string template)
    {
        if (action is MailAction.AddAlias or MailAction.SetPrimary or MailAction.RemoveDomain)
        {
            if (domain.Length == 0)
            {
                return Localizer[L.MailAddresses.DomainRequired];
            }

            if (!MailAddressRules.IsValidDomain(domain))
            {
                return Localizer.Format(L.MailAddresses.DomainInvalid, domain);
            }
        }

        if (AddsAddresses(action) && template.Length > 0 && !_engines.Templates.Parse(template).IsValid)
        {
            return Localizer[L.Batch.InvalidTemplate];
        }

        return null;
    }

    private BatchOperation CreateOperation(MailAction action, string domain, string template) => action switch
    {
        MailAction.AddAlias => new AddMailAliasOperation(new MailAddressPattern(template, domain)),
        MailAction.SetPrimary => new SetPrimaryMailOperation(new MailAddressPattern(template, domain), KeepOldAsAlias),
        MailAction.RemoveDomain => new RemoveMailDomainOperation(domain),
        MailAction.AlignMail => new AlignMailOperation(),
        MailAction.Hide => new SetValuesOperation(Attr.HideFromAddressLists, ["TRUE"]),
        MailAction.Show => new SetValuesOperation(Attr.HideFromAddressLists, []),
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
    };

    private string ChangeTitle(MailAction action, string domain) => Localizer.Format(
        action switch
        {
            MailAction.AddAlias => L.MailAddresses.TitleAddAlias,
            MailAction.SetPrimary => L.MailAddresses.TitleSetPrimary,
            MailAction.RemoveDomain => L.MailAddresses.TitleRemoveDomain,
            MailAction.AlignMail => L.MailAddresses.TitleAlignMail,
            MailAction.Hide => L.MailAddresses.TitleHide,
            MailAction.Show => L.MailAddresses.TitleShow,
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, null),
        },
        domain);

    private async Task PlanAsync(
        IDirectorySession session, MailAction action, string domain, string template, IReadOnlyList<string> targets)
    {
        using var checking = Status.Begin(Localizer[L.MailAddresses.Checking], new PageStatusLog(L.MailAddresses.Checking));
        var token = checking.Token;
        var title = ChangeTitle(action, domain);
        var operation = CreateOperation(action, domain, template);
        bool searchedForest;
        ChangePlan plan;
        try
        {
            await WaitForGlobalCatalogAsync(token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            var request = new BatchRequest(targets, [operation]) { Title = title };
            var options = new PlanningOptions
            {
                CheckMailAddresses = true,
                ForestReader = _globalCatalogReader,
                MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism,
            };
            searchedForest = options.ForestReader is not null;
            var total = targets.Count;
            var progress = Services.Dispatcher.CreateProgress<int>(done => checking.Report(
                Localizer.Format(L.MailAddresses.CheckingProgress, PageStatusText.Progress(Localizer, done, total)),
                PageProgress.Of(done, total),
                new PageStatusLog(L.MailAddresses.CheckingProgress, done, total)));
            plan = await Task.Run(() => _engines.Planner.PlanAsync(session, request, options, progress, token), token).ConfigureAwait(true);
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
                PageStatusText.Failure(Localizer[L.MailAddresses.CheckFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.MailAddresses.CheckFailed).WithCode(code));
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

        if (!HasSomethingToShow(plan))
        {
            checking.CompleteAttention(Localizer[L.MailAddresses.NothingToChange], new PageStatusLog(L.MailAddresses.NothingToChange));
            return;
        }

        checking.Dispose();
        ShowPreview(plan, title, action, AddsAddresses(action) ? SearchedScopeText(session, plan, searchedForest) : null);
    }

    // The preview's note says what was searched: the planner reads the forest itself and marks the recipients whose addresses
    // it looked for in this domain only.
    private string SearchedScopeText(IDirectorySession session, ChangePlan plan, bool hasForestReader) =>
        plan.Objects.Any(o => o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)).Any(i => i.Code == MailIssueCodes.CheckedInDomainOnly))
            ? Localizer[L.MailAddresses.ScopeDomain]
            : ScopeText(session, hasForestReader);

    private void CheckStopped(OperationScope checking) =>
        checking.CompleteAttention(Localizer[L.MailAddresses.CheckStopped], new PageStatusLog(L.MailAddresses.CheckStopped));

    /// <summary>
    /// A change, or a warning or error (a skipped recipient says why in the preview); "the value is already set" alone is
    /// nothing to show.
    /// </summary>
    private static bool HasSomethingToShow(ChangePlan plan) => plan.Objects.Any(o =>
        !o.IsNoOp || o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)).Any(i => i.Severity != IssueSeverity.Info));

    private void ShowPreview(ChangePlan plan, string title, MailAction action, string? scope)
    {
        ClosePreview();
        var notes = new List<string>();
        if (scope is not null)
        {
            notes.Add(scope);
        }

        if (plan.ErrorCount > 0)
        {
            notes.Add(Localizer.Format(L.MailAddresses.ErrorsNote, plan.ErrorCount));
        }

        if (ChangesAddresses(action) && ExchangeNote is { } exchange)
        {
            notes.Add(exchange);
        }

        // Execute is pressed with the mouse or after Tab: Enter was just used to check a change to many objects.
        var preview = new ChangePlanPreviewViewModel(Services, _engines, new ChangePlanPreviewRequest(plan, title)
        {
            Notes = notes,
            ExecuteByEnter = false,
        });
        preview.PropertyChanged += OnPreviewPropertyChanged;
        preview.CloseRequested += OnPreviewCloseRequested;
        Preview = preview;
        Step = MailAddressesStep.Preview;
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

        _changedDirectory |= preview.ChangedDirectory;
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

    // What is still different from before this window: an execution adds the objects it wrote, an undo takes those it put back.
    private void RecordOutcome(ChangePlanPreviewViewModel preview, BatchResult result)
    {
        foreach (var obj in result.Objects.Where(o => o.Changes.Any(c => c.Succeeded)))
        {
            _changedDirectory = true;
            var dn = obj.Plan.DistinguishedName;
            if (!preview.IsRollbackPreview || obj.Status != ObjectResultStatus.Succeeded)
            {
                _changed.Add(dn);
            }
            else if (!_changed.Remove(dn))
            {
                // The undo of an undo writes the values again.
                _changed.Add(dn);
            }
        }
    }

    // The preview's own Close.
    private void OnPreviewCloseRequested(object? sender, bool? e) => _ = CloseAfterAskingAsync();

    /// <summary>Back to the fields: not while the plan runs, nor while something it wrote is not undone.</summary>
    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        ClosePreview();
        Status.Front = null;
        Step = MailAddressesStep.Details;
        UpdateLasting();
    }

    private bool CanGoBack() => Preview is { IsExecutingStep: false } && _changed.Count == 0 && !IsSessionEnded;

    /// <summary>Cancel (also Esc): the same close as the title bar's.</summary>
    [RelayCommand]
    private Task CancelAsync() => CloseAfterAskingAsync();

    // The dialog result says whether something was written. It is read after the close question: that waits for a run that
    // is still writing.
    private async Task CloseAfterAskingAsync()
    {
        if (!IsDisposed && await CanCloseAsync().ConfigureAwait(true) && !IsDisposed)
        {
            RequestClose(ChangedDirectory);
        }
    }
}
