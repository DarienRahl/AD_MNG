using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.Wizards;

// Next: the second read of the checked accounts and of their last logon, the delete plan, its notes, and what is checked
// again before Execute (design note 5).
public sealed partial class QuarantineDeleteViewModel
{
    private protected override string? InputProblem()
    {
        if (QuarantineDn is not { } quarantine)
        {
            return Localizer[L.Quarantine.ChooseQuarantine];
        }

        return Session is { } session && !QuarantineTarget.IsAllowedDn(quarantine, session.Info)
            ? Localizer[L.Quarantine.TargetInvalid]
            : null;
    }

    private protected override async Task<WizardPlan?> BuildPlanAsync(
        IDirectorySession session, OperationScope checking, CancellationToken cancellationToken)
    {
        if (_listed is not { } listed)
        {
            return null;
        }

        var rows = Rows.Where(r => r.IsIncluded).ToList();
        var generation = _generation;
        var approved = rows.Select(r => r.Candidate).ToList();
        var recheck = await RecheckAsync(session, listed.QuarantineDn, approved, cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, checking) || generation != _generation)
        {
            return null;
        }

        if (recheck.DomainControllers is not { } domainControllers)
        {
            checking.CompleteAttention(Localizer[L.Quarantine.TargetInvalid], new PageStatusLog(L.Quarantine.TargetInvalid));
            return null;
        }

        // An account that changed since it was listed is shown as it is now and unchecked; nothing is planned.
        var changed = Changed(approved, recheck);
        Show(rows, recheck, changed);
        if (changed.Count > 0)
        {
            checking.CompleteAttention(
                Localizer.Format(L.Quarantine.ChangedSinceListed, changed.Count),
                new PageStatusLog(L.Quarantine.ChangedSinceListed, changed.Count));
            return null;
        }

        var candidates = rows.Select(r => r.Candidate).ToList();
        var title = Localizer.Format(L.Quarantine.Delete.ChangeTitle, candidates.Count);
        var request = new QuarantineDeletePlanRequest(candidates, listed.QuarantineDn, Today(), listed.Days) { Title = title };
        var planning = new PlanningOptions { MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism };
        var total = candidates.Count;
        var progress = Services.Dispatcher.CreateProgress<int>(done => checking.Report(
            Localizer.Format(L.Wizards.CheckingProgress, PageStatusText.Progress(Localizer, done, total)),
            PageProgress.Of(done, total),
            new PageStatusLog(L.Wizards.CheckingProgress, done, total)));
        var planner = new QuarantineDeletePlanner(Engines.Planner);
        var plan = await Task.Run(
            () => planner.PlanAsync(session, request, planning, progress, cancellationToken), cancellationToken).ConfigureAwait(true);
        var notes = await PlanNotesAsync(session, plan, candidates, domainControllers, cancellationToken).ConfigureAwait(true);

        var executable = plan.ExecutableCount;
        var expected = executable.ToString(CultureInfo.InvariantCulture);
        var pending = new ApprovedDelete(title, listed.QuarantineDn, executable, rows, candidates, LogonCoverage.Of(domainControllers));
        return new WizardPlan(plan, title, notes)
        {
            // Always: a delete is typed whatever the size of the plan.
            ConfirmationText = expected,
            ConfirmationMessage = Localizer.Format(L.Batch.ConfirmExecute, executable, title, expected, ConfirmationText.Domain(session)),
            OfferUndo = false,
            BeforeExecute = () => BeforeExecuteAsync(session, pending),
        };
    }

    private async Task<List<string>> PlanNotesAsync(
        IDirectorySession session,
        ChangePlan plan,
        IReadOnlyList<QuarantineDeleteCandidate> candidates,
        DomainControllerReads domainControllers,
        CancellationToken cancellationToken)
    {
        var notes = new List<string>();

        // Without the Recycle Bin the preview puts its warning first instead.
        if (!RecycleBinWarning.Applies(session.Info))
        {
            var lifetime = await Task.Run(() => RecycleBin.ReadLifetimeAsync(session, cancellationToken), cancellationToken)
                .ConfigureAwait(true);
            notes.Add(lifetime?.RestorableDays(recycleBinEnabled: true) is { } days
                ? Localizer.Format(L.Quarantine.Delete.NoteNoUndoDays, days)
                : Localizer[L.Quarantine.Delete.NoteNoUndo]);
        }

        var deleted = plan.Objects.Where(o => !o.HasErrors && !o.IsNoOp)
            .Select(o => DistinguishedName.KeyOf(o.DistinguishedName))
            .ToHashSet(StringComparer.Ordinal);
        var recoveryKeys = candidates.Where(c => deleted.Contains(DistinguishedName.KeyOf(c.DistinguishedName)))
            .Sum(c => c.Children.Count(child => child.Kind == ObjectKind.BitLockerRecovery));
        if (recoveryKeys > 0)
        {
            notes.Add(Localizer.Format(L.Quarantine.Delete.NoteBitLocker, recoveryKeys));
        }

        var answered = domainControllers.Reads.Count(r => r.Succeeded);
        if (!domainControllers.ListRead)
        {
            notes.Add(Localizer[L.Quarantine.Delete.NoteDomainControllersNotListed]);
        }
        else if (answered < domainControllers.Reads.Count)
        {
            notes.Add(Localizer.Format(L.Quarantine.Delete.NoteDomainControllers, answered, domainControllers.Reads.Count));
        }

        return notes;
    }

    // ---- The second read -------------------------------------------------------------------------------------

    /// <summary>
    /// The quarantine OU, the accounts and their last logon on every domain controller read again. A domain controller that
    /// does not answer does not stop it: a logon seen before stays seen.
    /// </summary>
    private async Task<Recheck> RecheckAsync(
        IDirectorySession session,
        string quarantine,
        IReadOnlyList<QuarantineDeleteCandidate> listed,
        CancellationToken cancellationToken)
    {
        if (!await QuarantineTarget.IsAllowedAsync(session, quarantine, cancellationToken).ConfigureAwait(true))
        {
            return new Recheck([], null);
        }

        var names = listed.Select(c => c.DistinguishedName).ToList();
        var criteria = Criteria(quarantine);
        var (fresh, logons) = await Task.Run(
            async () =>
            {
                var accounts = await _reader.ReadQuarantinedByDnAsync(session, names, criteria, cancellationToken).ConfigureAwait(false);
                var reads = await _domainControllers.ReadWithListAsync(session, names, [Attr.LastLogon], cancellationToken)
                    .ConfigureAwait(false);
                return (accounts, reads);
            },
            cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();

        var answered = logons.Reads.Where(r => r.Succeeded).ToList();
        var result = fresh.ToArray();
        for (var i = 0; answered.Count > 0 && i < result.Length; i++)
        {
            var exact = answered.Select(r => r.Find(names[i])?.GetFileTime(Attr.LastLogon))
                .Append(listed[i].Account.ExactLastLogon)
                .Max();
            result[i] = result[i]?.WithExactLastLogon(exact);
        }

        return new Recheck(result, logons);
    }

    private static List<int> Changed(IReadOnlyList<QuarantineDeleteCandidate> listed, Recheck recheck) =>
        [.. Enumerable.Range(0, listed.Count).Where(i => QuarantineDeleteRules.HasChanged(listed[i], recheck.Fresh[i]))];

    // The rows show what the second read found; the changed ones lose their box.
    private void Show(IReadOnlyList<QuarantineDeleteRow> rows, Recheck recheck, IReadOnlyList<int> changed)
    {
        var differs = changed.ToHashSet();
        var controllers = recheck.DomainControllers;
        var logonsRead = controllers is not null && controllers.Reads.Any(r => r.Succeeded);
        for (var i = 0; i < rows.Count; i++)
        {
            if (logonsRead)
            {
                rows[i].ExactLastLogonOnlyServer = controllers!.OnlyServer;
            }

            if (differs.Contains(i))
            {
                rows[i].Update(recheck.Fresh[i], Localizer);
            }
            else if (recheck.Fresh[i] is { } fresh)
            {
                rows[i].Refresh(fresh, Localizer);
            }
        }

        Recount();
        NotifyCommands();
    }

    // ---- Before Execute --------------------------------------------------------------------------------------

    /// <summary>
    /// After the typed count: without the Recycle Bin a second Yes/No question, then the accounts once more. Anything that
    /// changed stops the run and the plan (the operator goes back to the list, which shows it), and so does a last logon
    /// that can be read on fewer domain controllers than for the plan (the next preview says so).
    /// </summary>
    private async Task<bool> BeforeExecuteAsync(IDirectorySession session, ApprovedDelete approved)
    {
        if (Preview is not { } preview || !IsCurrent(session, preview))
        {
            return false;
        }

        if (RecycleBinWarning.Applies(session.Info))
        {
            var question = Localizer.Format(
                L.Quarantine.Delete.ConfirmWithoutRecycleBin, approved.Executable, ConfirmationText.Domain(session));
            if (!await Services.Dialogs.ConfirmAsync(approved.Title, question, destructive: true).ConfigureAwait(true)
                || !IsCurrent(session, preview))
            {
                return false;
            }
        }

        using var reading = preview.Status.Begin(
            Localizer[L.Quarantine.Delete.ReadingAgain], new PageStatusLog(L.Quarantine.Delete.ReadingAgain));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(reading.Token, Lifetime);
        var token = linked.Token;
        try
        {
            var recheck = await RecheckAsync(session, approved.QuarantineDn, approved.Candidates, token).ConfigureAwait(true);
            if (!IsCurrent(session, preview) || reading.IsEnded)
            {
                return false;
            }

            if (reading.IsCancelling)
            {
                ReadAgainStopped(reading);
                return false;
            }

            if (recheck.DomainControllers is null)
            {
                preview.Invalidate();
                reading.CompleteAttention(Localizer[L.Quarantine.TargetInvalid], new PageStatusLog(L.Quarantine.TargetInvalid));
                return false;
            }

            var changed = Changed(approved.Candidates, recheck);
            if (changed.Count > 0)
            {
                Show(approved.Rows, recheck, changed);
                preview.Invalidate();
                reading.CompleteAttention(
                    Localizer.Format(L.Quarantine.Delete.ChangedSincePlanned, changed.Count),
                    new PageStatusLog(L.Quarantine.Delete.ChangedSincePlanned, changed.Count));
                return false;
            }

            if (!LogonCoverage.Of(recheck.DomainControllers).Covers(approved.Coverage))
            {
                preview.Invalidate();
                reading.CompleteAttention(
                    Localizer[L.Quarantine.Delete.FewerDomainControllers],
                    new PageStatusLog(L.Quarantine.Delete.FewerDomainControllers));
                return false;
            }

            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (reading.IsCancelling && IsCurrent(session, preview))
            {
                ReadAgainStopped(reading);
            }

            return false;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (IsCurrent(session, preview))
            {
                var code = ResultCode.Of(ex);
                reading.CompleteError(
                    PageStatusText.Failure(Localizer[L.Quarantine.Delete.ReadAgainFailed], Errors.Translate(ex), null, code),
                    new PageStatusLog(L.Quarantine.Delete.ReadAgainFailed).WithCode(code));
            }

            return false;
        }
    }

    private void ReadAgainStopped(OperationScope reading) =>
        reading.CompleteAttention(
            Localizer[L.Quarantine.Delete.ReadAgainStopped], new PageStatusLog(L.Quarantine.Delete.ReadAgainStopped));

    // The window still shows the preview the check belongs to, in the session it was made in.
    private bool IsCurrent(IDirectorySession session, ChangePlanPreviewViewModel preview) =>
        !IsDisposed && ReferenceEquals(Session, session) && ReferenceEquals(Preview, preview);

    // What the second read found: the accounts aligned with those asked for, and which domain controllers answered (null:
    // the quarantine OU cannot be used any more).
    private sealed record Recheck(IReadOnlyList<QuarantineDeleteCandidate?> Fresh, DomainControllerReads? DomainControllers)
    {
        public override string ToString() => $"Recheck({Fresh.Count} accounts)";
    }

    // The plan the operator looks at: what was planned, to compare with before it runs.
    private sealed record ApprovedDelete(
        string Title,
        string QuarantineDn,
        int Executable,
        IReadOnlyList<QuarantineDeleteRow> Rows,
        IReadOnlyList<QuarantineDeleteCandidate> Candidates,
        LogonCoverage Coverage)
    {
        public override string ToString() => $"ApprovedDelete({Candidates.Count} accounts)";
    }

    // Which domain controllers answered about the last logon, and whether the domain's list of them was read.
    private sealed record LogonCoverage(bool ListRead, IReadOnlySet<string> Answered)
    {
        public static LogonCoverage Of(DomainControllerReads reads) => new(
            reads.ListRead,
            reads.Reads.Where(r => r.Succeeded).Select(r => r.Server).ToHashSet(StringComparer.OrdinalIgnoreCase));

        // Nothing that the plan's read covered is missing now.
        public bool Covers(LogonCoverage earlier) => (ListRead || !earlier.ListRead) && earlier.Answered.All(Answered.Contains);

        public override string ToString() => $"LogonCoverage(listRead={ListRead}, answered={Answered.Count})";
    }
}
