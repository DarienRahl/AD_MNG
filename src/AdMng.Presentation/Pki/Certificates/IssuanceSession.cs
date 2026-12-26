using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The issuance state of one connection window (docs/dev/p-certificate-services.md 3.3, 3.4, 3.7, 3.12; scoped, disposed with the
/// scope): the implementation of <see cref="IIssuanceSession"/> – read its summary for the ownership of the secrets, who calls what
/// and the clears. In memory only (rule 2); <see cref="ToString"/> prints counts.
/// </summary>
/// <remarks>
/// <para><b>Rows by reference.</b> The outcomes are kept in a list compared by reference, so two equal outcomes stay two rows; a row
/// that <see cref="Complete"/> or <see cref="Replace"/> replaces gives its place, its display password and its handed-out state to
/// the new row.</para>
/// <para><b>Leases.</b> <i>Odbierz</i> and <i>Zapisz ponownie…</i> lend a held key and its sealing password to the issuer while it
/// seals; the <see cref="IssuanceService"/> takes a lease first (<see cref="TryLease(PendingIssuance)"/>,
/// <see cref="TryLease(IssuanceOutcome)"/>), so a second click finds the key busy, and a <see cref="Clear"/>, <see cref="Drop"/>,
/// <see cref="Release"/> or <see cref="Dispose"/> meanwhile only forgets the leased secrets – they are zeroed when the lease ends
/// (<see cref="Complete"/>, <see cref="Replace"/> or <see cref="EndLease"/>), never under the issuer's feet.</para>
/// <para><b>Generations.</b> Every clear starts a new <see cref="Generation"/>. A run takes the generation when it starts and hands
/// its outcomes over with it (<see cref="Add(IssuanceOutcome, long)"/>): an outcome of a run that ended after a clear – a
/// disconnect, another identity, the operator's confirmed close – is zeroed at once and never shown in the next session. A run
/// counts as in flight between <see cref="BeginRun"/> and the end of its hand-over, and the close question of a disconnect or of
/// the connection window waits for it (<see cref="ConfirmCloseAsync"/>).</para>
/// </remarks>
public sealed class IssuanceSession : IIssuanceSession, IDisposable
{
    /// <summary>How long the close question waits for the hand-over of a run that was stopped (its activity already ended).</summary>
    public static readonly TimeSpan RunHandOverWait = TimeSpan.FromSeconds(10);

    private readonly DialogServices _ui;
    private readonly ICaDatabaseService? _ca;
    private readonly Lock _gate = new();
    private readonly List<IssuanceOutcome> _outcomes = [];
    private readonly List<PendingIssuance> _pending = [];
    private readonly Dictionary<PendingIssuance, IssuanceOutcome> _rowOfPending = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IssuanceOutcome> _handedOut = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IssuanceOutcome> _dropped = new(ReferenceEqualityComparer.Instance);

    // The rows added as pending requests: their key and sealing password belong to the PendingIssuance (the same instances),
    // which zeroes them – never the row, also after the request was dropped (it may still be lent to "Odbierz").
    private readonly HashSet<IssuanceOutcome> _pendingRows = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> _leased = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<object> _zeroOnReturn = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<IssuanceOutcome> _owesRevocation = new(ReferenceEqualityComparer.Instance);
    private readonly List<HeldKeyFilePassword> _held = [];
    private TaskCompletionSource _runsEnded = NewCompletedSource();
    private int _runs;
    private long _generation;
    private string? _identity;
    private bool _disposed;

    /// <param name="ui">The window's services (the session manager it follows, the dispatcher of <see cref="Changed"/>, the dialogs and
    /// the change coordinator of the close question).</param>
    /// <param name="ca">The CA work of the window (the deny plan of <i>Odrzuć te żądania</i>); null: the question offers no denial.</param>
    public IssuanceSession(DialogServices ui, ICaDatabaseService? ca = null)
    {
        _ui = ui ?? throw new ArgumentNullException(nameof(ui));
        _ca = ca;
        _identity = IdentityOf(ui.Sessions.Current);
        _ui.Sessions.SessionChanged += OnSessionChanged;
    }

    public event EventHandler? Changed;

    /// <summary>The generation of the rows: every clear starts a new one (see the type's remarks).</summary>
    public long Generation
    {
        get
        {
            lock (_gate)
            {
                return _generation;
            }
        }
    }

    /// <summary>A run has started and not yet handed its outcomes over (<see cref="BeginRun"/>).</summary>
    public bool HasRunsInFlight
    {
        get
        {
            lock (_gate)
            {
                return _runs > 0;
            }
        }
    }

    public IReadOnlyList<IssuanceOutcome> Outcomes
    {
        get
        {
            lock (_gate)
            {
                return [.. _outcomes];
            }
        }
    }

    public IReadOnlyList<PendingIssuance> Pending
    {
        get
        {
            lock (_gate)
            {
                return [.. _pending];
            }
        }
    }

    public bool HasUnhandedPasswords
    {
        get
        {
            lock (_gate)
            {
                return UnhandedPasswordsLocked() > 0;
            }
        }
    }

    public IReadOnlyList<HeldKeyFilePassword> HeldPasswords
    {
        get
        {
            lock (_gate)
            {
                return [.. _held];
            }
        }
    }

    public bool HoldsKeys
    {
        get
        {
            lock (_gate)
            {
                return HoldsKeysLocked();
            }
        }
    }

    public bool NeedsCloseConfirmation
    {
        get
        {
            lock (_gate)
            {
                return HoldsKeysLocked() || UnhandedPasswordsLocked() > 0;
            }
        }
    }

    /// <summary>The generated passwords neither shown nor copied (the close question's count).</summary>
    public int UnhandedPasswordCount
    {
        get
        {
            lock (_gate)
            {
                return UnhandedPasswordsLocked();
            }
        }
    }

    /// <summary>
    /// Adds a run's outcome with the generation the run started in (<see cref="Generation"/> taken by <see cref="IssuanceService"/>
    /// before it ran the plan): an outcome of an earlier generation – the session was cleared meanwhile – is zeroed and not kept.
    /// </summary>
    public void Add(IssuanceOutcome outcome, long generation) => AddCore(outcome, generation);

    public void Add(IssuanceOutcome outcome) => AddCore(outcome, null);

    public void MarkHandedOut(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        bool changed;
        lock (_gate)
        {
            changed = IndexOf(outcome) >= 0 && _handedOut.Add(outcome);
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public void MarkHandedOut(HeldKeyFilePassword held)
    {
        ArgumentNullException.ThrowIfNull(held);
        bool changed;
        lock (_gate)
        {
            changed = _held.Contains(held) && !held.IsHandedOut;
            held.IsHandedOut |= changed;
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public HeldKeyFilePassword? Hold(KeyFilePassword password, string sigPath) => HoldCore(password, sigPath, null);

    /// <summary>
    /// <see cref="Hold(KeyFilePassword, string)"/> with the generation the write started in (<see cref="Generation"/>): a password of
    /// an earlier generation – the session was cleared meanwhile – is cleared and not kept.
    /// </summary>
    public HeldKeyFilePassword? Hold(KeyFilePassword password, string sigPath, long generation) => HoldCore(password, sigPath, generation);

    public bool OwesPreviousRevocation(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_gate)
        {
            return _owesRevocation.Contains(outcome);
        }
    }

    public void MarkPreviousRevocationOwed(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        bool changed;
        lock (_gate)
        {
            changed = IndexOf(outcome) >= 0 && _owesRevocation.Add(outcome);
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public void SettlePreviousRevocation(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        bool changed;
        lock (_gate)
        {
            changed = _owesRevocation.Remove(outcome);
        }

        if (changed)
        {
            RaiseChanged();
        }
    }

    public bool IsHandedOut(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_gate)
        {
            return _handedOut.Contains(outcome);
        }
    }

    /// <summary>The pending request was given up with <see cref="Drop"/> (or a denial): the row stays and says so.</summary>
    public bool IsDropped(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_gate)
        {
            return _dropped.Contains(outcome);
        }
    }

    /// <summary>The pending request a row holds, null when the row holds none (any more).</summary>
    public PendingIssuance? PendingOf(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_gate)
        {
            return _rowOfPending.FirstOrDefault(p => ReferenceEquals(p.Value, outcome)).Key;
        }
    }

    public PendingIssuance? FindPending(CaTarget ca, int requestId)
    {
        ArgumentNullException.ThrowIfNull(ca);
        lock (_gate)
        {
            return _pending.FirstOrDefault(p => p.RequestId == requestId && p.Issuance.Ca == ca);
        }
    }

    public void Complete(PendingIssuance pending, IssuanceOutcome retrieved) => CompleteRow(pending, retrieved);

    /// <summary>
    /// <see cref="Complete"/>, returning the row that now stands for the request (the retrieved outcome with the row's display password),
    /// or null when the session no longer holds the request (it was cleared or dropped meanwhile). Ends the lease of
    /// <paramref name="pending"/>.
    /// </summary>
    public IssuanceOutcome? CompleteRow(PendingIssuance pending, IssuanceOutcome retrieved)
    {
        ArgumentNullException.ThrowIfNull(pending);
        ArgumentNullException.ThrowIfNull(retrieved);
        IssuanceOutcome? row;
        lock (_gate)
        {
            _leased.Remove(pending);
            if (!_pending.Contains(pending) || !_rowOfPending.TryGetValue(pending, out var previous))
            {
                ZeroIfForgottenLocked(pending);
                return null;
            }

            var index = IndexOf(previous);
            var retrievedRow = retrieved with { Issuance = retrieved.Issuance ?? pending.Issuance };
            switch (retrieved.Status)
            {
                case IssuanceStatus.Issued:
                    Forget(pending);
                    pending.Dispose();
                    row = retrievedRow with { Password = previous.Password, HeldKey = null, SealingPassword = null };
                    break;
                case IssuanceStatus.FilesNotWritten:
                    // The pending's key and sealing password move to the row (the same instances) for "Zapisz ponownie…".
                    Forget(pending);
                    row = retrievedRow with { Password = previous.Password, HeldKey = pending.Key, SealingPassword = pending.Password };
                    break;
                case IssuanceStatus.Denied or IssuanceStatus.Failed:
                    Forget(pending);
                    pending.Dispose();
                    previous.Password?.Clear();
                    row = retrievedRow with { Password = null, HeldKey = null, SealingPassword = null };
                    break;
                default:
                    // Pending again (also with an error: no answer – a transport error never drops a held key): nothing changes.
                    return previous;
            }

            ReplaceAt(index, previous, row);
            OweRevocationLocked(row);
        }

        RaiseChanged();
        return row;
    }

    public void Replace(IssuanceOutcome previous, IssuanceOutcome next) => ReplaceRow(previous, next);

    /// <summary>
    /// <see cref="Replace"/>, returning the row that now stands for the issuance, or null when the session no longer holds
    /// <paramref name="previous"/> (cleared meanwhile: its secrets are zeroed now). Ends the lease of <paramref name="previous"/>.
    /// </summary>
    public IssuanceOutcome? ReplaceRow(IssuanceOutcome previous, IssuanceOutcome next)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(next);
        IssuanceOutcome row;
        lock (_gate)
        {
            _leased.Remove(previous);
            var index = IndexOf(previous);
            if (index < 0)
            {
                ZeroIfForgottenLocked(previous);
                return null;
            }

            if (next.Status == IssuanceStatus.Issued)
            {
                previous.HeldKey?.Dispose();
                previous.SealingPassword?.Clear();
                row = next with { Password = previous.Password, HeldKey = null, SealingPassword = null };
            }
            else
            {
                row = next with { Password = previous.Password, HeldKey = previous.HeldKey, SealingPassword = previous.SealingPassword };
            }

            ReplaceAt(index, previous, row);
            OweRevocationLocked(row);
        }

        RaiseChanged();
        return row;
    }

    public void Drop(PendingIssuance pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        lock (_gate)
        {
            if (!_pending.Contains(pending))
            {
                return;
            }

            if (_rowOfPending.TryGetValue(pending, out var row))
            {
                // The display copy cannot seal anything any more: it goes with the key.
                row.Password?.Clear();
                _dropped.Add(row);
            }

            Forget(pending);
            ZeroLocked(pending);
        }

        RaiseChanged();
    }

    public void Release(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_gate)
        {
            if (IndexOf(outcome) < 0 || outcome.Status != IssuanceStatus.FilesNotWritten)
            {
                return;
            }

            outcome.Password?.Clear();
            ZeroLocked(outcome);
        }

        RaiseChanged();
    }

    public void ClearPasswords()
    {
        lock (_gate)
        {
            foreach (var outcome in _outcomes)
            {
                // Display copies only: a sealing copy is the issuer's, for "Odbierz" and "Zapisz ponownie…".
                outcome.Password?.Clear();
            }

            foreach (var held in _held)
            {
                held.Password.Clear();
            }
        }

        RaiseChanged();
    }

    public void Clear()
    {
        ClearCore();
        RaiseChanged();
    }

    /// <summary>
    /// The close question of 3.4 (C's; <see cref="IIssuanceSession.ConfirmCloseAsync"/>): for the disconnect and the connection
    /// window waits for the hand-over of a run that was stopped (at most <see cref="RunHandOverWait"/>), then – while
    /// <see cref="NeedsCloseConfirmation"/> – asks; true when closing may go on. For <see cref="IssuanceCloseReason.Disconnect"/> and <see cref="IssuanceCloseReason.CloseConnectionWindow"/> it
    /// offers <i>Odrzuć te żądania</i> when pending requests that the CA can still deny are held: their deny plan
    /// (<see cref="ICaDatabaseService.PlanAsync"/>, executed through the change coordinator in the window's session) runs before
    /// the answer; the denied ones are dropped, and a denial that failed keeps everything and answers false (the operator decides
    /// again). A request the CA already issued (<see cref="PendingIssuance.IssuedNotRetrieved"/>) is never planned for a denial.
    /// The caller clears the session after a true answer (<see cref="Clear"/>); the <i>Certyfikaty</i> window's reminder
    /// (<see cref="IssuanceCloseReason.CloseCertificatesWindow"/>) clears nothing.
    /// </summary>
    public async Task<bool> ConfirmCloseAsync(IssuanceCloseReason reason)
    {
        // The window's reminder clears nothing, so it does not wait: it is asked before the close question stops a run
        // (RunningWork), and waiting here would let the run go on with the next person meanwhile.
        if (reason != IssuanceCloseReason.CloseCertificatesWindow)
        {
            await WaitForRunsAsync().ConfigureAwait(true);
        }

        if (!NeedsCloseConfirmation)
        {
            return true;
        }

        var question = IssuanceCloseQuestion.Compose(_ui.Localizer, this, reason);
        var deniable = reason == IssuanceCloseReason.CloseCertificatesWindow ? [] : DeniablePending();
        if (deniable.Count == 0 || _ca is null || _ca.Availability.State != CaClientState.Available)
        {
            return await _ui.Dialogs.ConfirmAsync(question.Title, question.Message, destructive: reason != IssuanceCloseReason.CloseCertificatesWindow)
                .ConfigureAwait(true);
        }

        var answer = await _ui.Dialogs.ConfirmWithAlternativeAsync(question.Title, question.Message, _ui.Localizer[L.CertificatesIssue.DenyAlternative], destructive: true)
            .ConfigureAwait(true);
        return answer switch
        {
            ConfirmAnswer.Yes => true,
            ConfirmAnswer.Alternative => await DenyAsync(deniable, _ca).ConfigureAwait(true),
            _ => false,
        };
    }

    /// <summary>
    /// A run starts (<see cref="IssuanceService.ExecuteAsync"/>): it counts as in flight until the returned scope is disposed – after
    /// its outcomes were handed over.
    /// </summary>
    public IDisposable BeginRun()
    {
        lock (_gate)
        {
            if (_runs++ == 0)
            {
                _runsEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }

        return new RunScope(this);
    }

    /// <summary>Lends a pending request's key and sealing password to <i>Odbierz</i>; false when it is not held or already lent.</summary>
    public bool TryLease(PendingIssuance pending)
    {
        ArgumentNullException.ThrowIfNull(pending);
        lock (_gate)
        {
            return !_disposed && _pending.Contains(pending) && _leased.Add(pending);
        }
    }

    /// <summary>Lends the key and sealing password of a row to <i>Zapisz ponownie…</i>; false when the row is gone, holds none or is lent.</summary>
    public bool TryLease(IssuanceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_gate)
        {
            return !_disposed && IndexOf(outcome) >= 0 && outcome.HeldKey is { IsDisposed: false } && outcome.SealingPassword is { IsCleared: false }
                && _leased.Add(outcome);
        }
    }

    /// <summary>Ends a lease without a result (the call failed): secrets forgotten meanwhile are zeroed now.</summary>
    public void EndLease(object leased)
    {
        ArgumentNullException.ThrowIfNull(leased);
        lock (_gate)
        {
            _leased.Remove(leased);
            ZeroIfForgottenLocked(leased);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }

        _ui.Sessions.SessionChanged -= OnSessionChanged;
        ClearCore();
    }

    /// <summary>Counts only.</summary>
    public override string ToString()
    {
        lock (_gate)
        {
            return $"{nameof(IssuanceSession)}({_outcomes.Count} outcomes, {_pending.Count} pending)";
        }
    }

    private static TaskCompletionSource NewCompletedSource()
    {
        var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        source.SetResult();
        return source;
    }

    /// <summary>The window's identity: the bound account and the domain (a change of DC keeps it).</summary>
    private static string? IdentityOf(IDirectorySession? session) =>
        session is null ? null : session.Info.BoundIdentity + "|" + session.Info.DefaultNamingContext;

    private void AddCore(IssuanceOutcome outcome, long? generation)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_gate)
        {
            var current = generation is { } g ? g == _generation : _ui.Sessions.Current is not null;
            if (_disposed || !current)
            {
                // A run that ended after the clear (or the scope's end): nothing of it reaches the next session.
                outcome.Password?.Clear();
                outcome.SealingPassword?.Clear();
                outcome.HeldKey?.Dispose();
                return;
            }

            if (IndexOf(outcome) >= 0)
            {
                return;
            }

            _outcomes.Add(outcome);
            if (outcome.Status == IssuanceStatus.Pending)
            {
                if (outcome is { HeldKey: { IsDisposed: false } key, SealingPassword: { IsCleared: false } sealing, Issuance: { } issuance, Submit.RequestId: > 0 and var id })
                {
                    var pending = new PendingIssuance(issuance, id, key, sealing, outcome.SubmittedAt ?? _ui.Time.GetUtcNow())
                    {
                        IssuedNotRetrieved = outcome.IssuedNotRetrieved,
                    };
                    _pending.Add(pending);
                    _rowOfPending[pending] = outcome;
                    _pendingRows.Add(outcome);
                }
                else
                {
                    // A pending outcome without what "Odbierz" needs cannot be retrieved: its key is useless.
                    outcome.SealingPassword?.Clear();
                    outcome.HeldKey?.Dispose();
                }
            }
            else if (outcome.Status != IssuanceStatus.FilesNotWritten)
            {
                // Only a pending request and files not written hold a key (IssuanceOutcome); anything else is zeroed.
                outcome.SealingPassword?.Clear();
                outcome.HeldKey?.Dispose();
            }
        }

        RaiseChanged();
    }

    private bool HoldsKeysLocked() =>
        _pending.Count > 0 || _outcomes.Any(o => o.HeldKey is { IsDisposed: false } && !_pendingRows.Contains(o));

    private List<PendingIssuance> DeniablePending()
    {
        lock (_gate)
        {
            return [.. _pending.Where(p => !p.IssuedNotRetrieved && !_leased.Contains(p))];
        }
    }

    /// <summary><i>Odrzuć te żądania</i>: one deny plan per CA, run in the window's session; the denied requests are dropped.</summary>
    private async Task<bool> DenyAsync(IReadOnlyList<PendingIssuance> pending, ICaDatabaseService ca)
    {
        var failed = 0;
        var title = _ui.Localizer[L.CertificatesIssue.DenyPlanTitle];
        foreach (var group in pending.GroupBy(p => p.Issuance.Ca))
        {
            var rows = group.Select(p => new CaRow(p.RequestId, CaRowDisposition.Pending)
            {
                RequesterName = p.Issuance.Person.RequesterName,
                Template = p.Issuance.Template.Oid,
            }).ToList();
            try
            {
                var session = _ui.Sessions.RequireSession();
                var plan = await ca.PlanAsync(new CaActionRequest(group.Key, ChangeAction.DenyCertificateRequest, rows) { Title = title }, CancellationToken.None)
                    .ConfigureAwait(true);
                var result = await _ui.Coordinator.ExecutePlanAsync(plan, title, session).ConfigureAwait(true);
                foreach (var request in group)
                {
                    var denied = result.Objects.SelectMany(o => o.Changes)
                        .Any(c => c.Succeeded && c.Change.Action == ChangeAction.DenyCertificateRequest && c.Change.CertificateAuthority?.RequestId == request.RequestId);
                    if (denied)
                    {
                        Drop(request);
                    }
                    else
                    {
                        failed++;
                    }
                }
            }
            catch (Exception ex) when (ex is CertificateAuthorityException or DirectoryException or InvalidOperationException or SessionEndedException)
            {
                failed += group.Count();
            }
        }

        if (failed == 0)
        {
            return true;
        }

        await _ui.Dialogs.ShowErrorAsync(title, _ui.Localizer.Format(L.CertificatesIssue.DenyFailed, failed, pending.Count)).ConfigureAwait(true);
        return false;
    }

    private async Task WaitForRunsAsync()
    {
        Task ended;
        lock (_gate)
        {
            ended = _runsEnded.Task;
        }

        if (!ended.IsCompleted)
        {
            await Task.WhenAny(ended, Task.Delay(RunHandOverWait, _ui.Time)).ConfigureAwait(true);
        }
    }

    private void EndRun()
    {
        TaskCompletionSource? ended = null;
        lock (_gate)
        {
            if (--_runs == 0)
            {
                ended = _runsEnded;
            }
        }

        ended?.TrySetResult();
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        var identity = IdentityOf(_ui.Sessions.Current);
        bool clear;
        lock (_gate)
        {
            // Disconnected, or connected as another identity: nothing of the old session reaches the next one. Another DC of the
            // same identity (a change of DC) keeps everything.
            clear = identity is null || (_identity is not null && !string.Equals(_identity, identity, StringComparison.OrdinalIgnoreCase));
            _identity = identity;
        }

        if (clear)
        {
            Clear();
        }
    }

    private void ClearCore()
    {
        lock (_gate)
        {
            foreach (var pending in _pending)
            {
                ZeroLocked(pending);
            }

            foreach (var outcome in _outcomes)
            {
                outcome.Password?.Clear();
                if (!_pendingRows.Contains(outcome))
                {
                    ZeroLocked(outcome);
                }
            }

            foreach (var held in _held)
            {
                held.Password.Clear();
            }

            _held.Clear();
            _owesRevocation.Clear();
            _outcomes.Clear();
            _pending.Clear();
            _rowOfPending.Clear();
            _pendingRows.Clear();
            _handedOut.Clear();
            _dropped.Clear();
            _generation++;
        }
    }

    /// <summary>Zeroes the key and sealing password of a pending request or a row, or – while it is lent – when the lease ends.</summary>
    private void ZeroLocked(object owner)
    {
        if (_leased.Contains(owner))
        {
            _zeroOnReturn.Add(owner);
            return;
        }

        Zero(owner);
    }

    private void ZeroIfForgottenLocked(object owner)
    {
        if (_zeroOnReturn.Remove(owner) || _disposed)
        {
            Zero(owner);
        }
    }

    private static void Zero(object owner)
    {
        switch (owner)
        {
            case PendingIssuance pending:
                pending.Dispose();
                break;
            case IssuanceOutcome outcome:
                outcome.HeldKey?.Dispose();
                outcome.SealingPassword?.Clear();
                break;
        }
    }

    private void Forget(PendingIssuance pending)
    {
        _pending.Remove(pending);
        _rowOfPending.Remove(pending);
    }

    private int IndexOf(IssuanceOutcome outcome)
    {
        for (var i = 0; i < _outcomes.Count; i++)
        {
            if (ReferenceEquals(_outcomes[i], outcome))
            {
                return i;
            }
        }

        return -1;
    }

    private void ReplaceAt(int index, IssuanceOutcome previous, IssuanceOutcome row)
    {
        _outcomes[index] = row;
        if (_handedOut.Remove(previous))
        {
            _handedOut.Add(row);
        }

        if (_dropped.Remove(previous))
        {
            _dropped.Add(row);
        }

        foreach (var pending in _rowOfPending.Where(p => ReferenceEquals(p.Value, previous)).Select(p => p.Key).ToList())
        {
            _rowOfPending[pending] = row;
        }

        if (_owesRevocation.Remove(previous))
        {
            _owesRevocation.Add(row);
        }
    }

    /// <summary>A row retrieved or rewritten to issued still owes the revocation the plan could not send.</summary>
    private void OweRevocationLocked(IssuanceOutcome row)
    {
        if (row is { Status: IssuanceStatus.Issued, Issuance.Previous: not null })
        {
            _owesRevocation.Add(row);
        }
    }

    private int UnhandedPasswordsLocked() =>
        _outcomes.Count(o => o.Password is { IsCleared: false } && !_handedOut.Contains(o))
        + _held.Count(h => !h.Password.IsCleared && !h.IsHandedOut);

    private HeldKeyFilePassword? HoldCore(KeyFilePassword password, string sigPath, long? generation)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentException.ThrowIfNullOrWhiteSpace(sigPath);
        HeldKeyFilePassword held;
        lock (_gate)
        {
            var current = generation is { } g ? g == _generation : _ui.Sessions.Current is not null;
            if (_disposed || !current)
            {
                password.Clear();
                return null;
            }

            held = new HeldKeyFilePassword(password, sigPath);
            _held.Add(held);
        }

        RaiseChanged();
        return held;
    }

    private void RaiseChanged()
    {
        if (Changed is { } handler)
        {
            _ = _ui.Dispatcher.RunAsync(() => handler(this, EventArgs.Empty));
        }
    }

    private sealed class RunScope(IssuanceSession owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.EndRun();
            }
        }
    }
}
