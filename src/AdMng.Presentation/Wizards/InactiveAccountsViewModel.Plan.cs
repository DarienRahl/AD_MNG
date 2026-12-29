using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.Wizards;

// Next: the second read of the checked accounts, the change plan, its notes and confirmation (design note 6).
public sealed partial class InactiveAccountsViewModel
{
    private protected override string? InputProblem()
    {
        if (QuarantineDn is not { } target)
        {
            return Localizer[L.Quarantine.ChooseQuarantine];
        }

        if (Session is { } session && !QuarantineTarget.IsAllowedDn(target, session.Info))
        {
            return Localizer[L.Quarantine.TargetInvalid];
        }

        return QuarantineNote.IsValidText(NoteText)
            ? null
            : Localizer.Format(L.Quarantine.NoteInvalid, QuarantineNote.MaxTextLength);
    }

    private protected override async Task<WizardPlan?> BuildPlanAsync(
        IDirectorySession session, OperationScope checking, CancellationToken cancellationToken)
    {
        if (_listed is not { } listed || QuarantineDn is not { } target)
        {
            return null;
        }

        var rows = Rows.Where(r => r.IsIncluded).ToList();
        var generation = _generation;
        var options = RuleOptions(listed.InactiveDays);
        var criteria = listed with { QuarantineContainerDn = target };
        var names = rows.Select(r => r.DistinguishedName).ToList();

        // The OU again: the remembered one can be gone, or be an object of another kind.
        var targetAllowed = await QuarantineTarget.IsAllowedAsync(session, target, cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, checking) || generation != _generation)
        {
            return null;
        }

        if (!targetAllowed)
        {
            checking.CompleteAttention(Localizer[L.Quarantine.TargetInvalid], new PageStatusLog(L.Quarantine.TargetInvalid));
            return null;
        }

        var fresh = await Task.Run(() => _reader.ReadByDnAsync(session, names, criteria, cancellationToken), cancellationToken)
            .ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, checking) || generation != _generation)
        {
            return null;
        }

        // An account that changed since it was listed is shown as it is now and unchecked; nothing is planned.
        var changed = 0;
        for (var i = 0; i < rows.Count; i++)
        {
            var change = QuarantineRules.Compare(rows[i].Account, fresh[i], options);
            if (change != QuarantineChange.None)
            {
                rows[i].Update(change == QuarantineChange.Gone ? null : fresh[i], Localizer);
                changed++;
            }
        }

        if (changed > 0)
        {
            Recount();
            NotifyCommands();
            checking.CompleteAttention(
                Localizer.Format(L.Quarantine.ChangedSinceListed, changed),
                new PageStatusLog(L.Quarantine.ChangedSinceListed, changed));
            return null;
        }

        var accounts = fresh.Select(a => a!).ToList();
        var title = Localizer.Format(L.Quarantine.ChangeTitle, accounts.Count);
        var date = DateOnly.FromDateTime(Services.Time.GetLocalNow().DateTime);
        var request = new QuarantinePlanRequest(accounts, target, NoteText.Trim(), date)
        {
            RecordOrigin = RecordOrigin,
            Title = title,
        };
        var planning = new PlanningOptions { MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism };
        var total = accounts.Count;
        var progress = Services.Dispatcher.CreateProgress<int>(done => checking.Report(
            Localizer.Format(L.Wizards.CheckingProgress, PageStatusText.Progress(Localizer, done, total)),
            PageProgress.Of(done, total),
            new PageStatusLog(L.Wizards.CheckingProgress, done, total)));
        var planner = new QuarantinePlanner(Engines.Planner);
        var plan = await Task.Run(
            () => planner.PlanAsync(session, request, planning, progress, cancellationToken), cancellationToken).ConfigureAwait(true);
        await SaveSettingsAsync().ConfigureAwait(true);

        var built = new WizardPlan(plan, title, PreviewNotes(accounts));
        if (!ChangePlanRisk.NeedsTypedConfirmation(plan, Services.Settings.Current.ConfirmationThreshold))
        {
            return built;
        }

        var executable = plan.ExecutableCount;
        var expected = executable.ToString(CultureInfo.InvariantCulture);
        return built with
        {
            ConfirmationText = expected,
            ConfirmationMessage = Localizer.Format(L.Batch.ConfirmExecute, executable, title, expected, ConfirmationText.Domain(session)),
        };
    }

    private List<string> PreviewNotes(IReadOnlyList<QuarantineAccount> accounts)
    {
        var notes = new List<string>();
        if (accounts.Any(a => a.Protection != QuarantineProtection.Protected))
        {
            notes.Add(Localizer[L.Quarantine.NoteGroupPolicy]);
        }

        if (!_checkedAllDomainControllers)
        {
            notes.Add(Localizer[L.Quarantine.NoteLogonNotChecked]);
        }

        var privileged = accounts.Count(a => a.IsPrivileged);
        if (privileged > 0)
        {
            notes.Add(Localizer.Format(L.Quarantine.NotePrivileged, privileged));
        }

        var kept = accounts.Count(a => a.Protection == QuarantineProtection.Protected);
        if (kept > 0)
        {
            notes.Add(Localizer.Format(L.Quarantine.NoteProtected, kept));
        }

        return notes;
    }
}
