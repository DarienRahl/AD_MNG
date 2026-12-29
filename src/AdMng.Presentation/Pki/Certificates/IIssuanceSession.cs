using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// A generated password of <i>Utwórz .sig z pliku .pfx…</i> (3.3) that the <see cref="IIssuanceSession"/> keeps until the
/// operator has shown or copied it, in memory only (rule 2). <see cref="ToString"/> prints flags only.
/// </summary>
public sealed class HeldKeyFilePassword
{
    internal HeldKeyFilePassword(KeyFilePassword password, string sigPath)
    {
        Password = password;
        SigPath = sigPath;
    }

    /// <summary>The password (the session owns it and clears it).</summary>
    public KeyFilePassword Password { get; }

    /// <summary>The <c>.sig</c> it opens.</summary>
    public string SigPath { get; }

    /// <summary>It was shown or copied.</summary>
    public bool IsHandedOut { get; internal set; }

    /// <summary>Flags only (never the password or the path).</summary>
    public override string ToString() => $"{nameof(HeldKeyFilePassword)}(handed out {IsHandedOut}, cleared {Password.IsCleared})";
}

/// <summary>
/// The issuance state of one connection window (docs/dev/p-certificate-services.md 3.3, 3.4, 3.7; scoped, implementation
/// <c>IssuanceSession</c>, disposed with the scope): the outcomes of the connection's runs with their generated passwords, and the
/// held keys – of pending requests and of issued certificates whose files were not written – in memory only (rule 2).
/// <para><b>Ownership.</b> It takes ownership of what an outcome holds (the rules of <see cref="IssuanceOutcome"/>): the display
/// <see cref="IssuanceOutcome.Password"/> stays with its row; the <see cref="IssuanceOutcome.HeldKey"/> and
/// <see cref="IssuanceOutcome.SealingPassword"/> of a pending outcome move into its <see cref="PendingIssuance"/>, those of a
/// <see cref="IssuanceStatus.FilesNotWritten"/> outcome stay with the row. <see cref="ClearPasswords"/> clears display copies
/// only; <see cref="Drop"/>, <see cref="Release"/>, <see cref="Clear"/> and the scope's end zero keys and sealing copies too.
/// Outcomes and pending requests are identified <b>by reference</b> (<see cref="ReferenceEqualityComparer.Instance"/>), never
/// by the records' value equality – two outcomes with equal values (a retrieve that answered pending again) are different
/// rows.</para>
/// <para><b>Who calls what.</b> Only the scoped <see cref="IIssuanceService"/> hands outcomes over – <see cref="Add"/> after a
/// run (<see cref="IIssuanceService.ExecuteAsync"/>), <see cref="Complete"/> after <i>Odbierz</i>, <see cref="Replace"/> after
/// <i>Zapisz ponownie…</i> – whatever happened to the window meanwhile, so a window that closed (also with <i>Zamknij i
/// kontynuuj w tle</i>) never loses a password or a key. The window calls <see cref="MarkHandedOut(IssuanceOutcome)"/>,
/// <see cref="Drop"/>, <see cref="Release"/> and <see cref="ClearPasswords"/>.</para>
/// <para><b>Close guard and session change.</b> The connection window and the shell's <i>Rozłącz</i> ask while
/// <see cref="NeedsCloseConfirmation"/> (the <c>ToolWindows.HasUnsavedGeneratedPasswords</c> pattern; one question of C's,
/// offering <i>Odrzuć te żądania</i> for held pending requests), then call <see cref="Clear"/>. The <i>Certyfikaty</i> window
/// only reminds (its question says that nothing is lost): closing it keeps the rows, passwords and keys, and the window opened
/// again shows them. The session also clears itself on <c>ISessionManager.SessionChanged</c> when the window is disconnected or its new session has
/// another bound identity (it subscribes in its constructor and unsubscribes in <c>Dispose</c>); a change of domain controller
/// with the same identity keeps everything. An outcome added after that (a run that ended after the disconnect) or after
/// <c>Dispose</c> is not kept: its key and passwords are zeroed at once.</para>
/// <para>After a successful <i>Odbierz</i> (<see cref="Complete"/>) or <i>Zapisz ponownie…</i> (<see cref="Replace"/>) of an
/// issuance with <see cref="KeyFileIssuance.Previous"/>, the window offers the <i>zastąpiony</i> revocation the plan could not
/// run (<see cref="IIssuanceService.PlanPreviousRevocationAsync"/>, executed through <c>IChangeCoordinator</c>, rule 5).
/// Members may be called from any thread; <see cref="Changed"/> is raised on the UI dispatcher.</para>
/// </summary>
public interface IIssuanceSession
{
    /// <summary>The outcomes of the connection's runs, oldest first (the results grid of <i>Wyniki</i>).</summary>
    IReadOnlyList<IssuanceOutcome> Outcomes { get; }

    /// <summary>The pending requests whose keys are held.</summary>
    IReadOnlyList<PendingIssuance> Pending { get; }

    /// <summary>A generated password has been neither shown nor copied (and not cleared).</summary>
    bool HasUnhandedPasswords { get; }

    /// <summary>
    /// The generated passwords of <i>Utwórz .sig z pliku .pfx…</i>, oldest first (the outcomes of issuance keep their own): they
    /// count for the close guard like the passwords of <see cref="Outcomes"/> and are cleared with them.
    /// </summary>
    IReadOnlyList<HeldKeyFilePassword> HeldPasswords { get; }

    /// <summary>
    /// Keys are held: of pending requests (<see cref="Pending"/>) or of issued certificates whose files were not written (a
    /// <see cref="IssuanceStatus.FilesNotWritten"/> row with its <see cref="IssuanceOutcome.HeldKey"/>) – closing drops a key whose
    /// certificate is, or may become, issued.
    /// </summary>
    bool HoldsKeys { get; }

    /// <summary>Closing the window, the connection window or disconnecting must ask first (<see cref="HasUnhandedPasswords"/> or <see cref="HoldsKeys"/>).</summary>
    bool NeedsCloseConfirmation { get; }

    /// <summary>An outcome was added, handed out, retrieved, rewritten, released, dropped or cleared.</summary>
    event EventHandler? Changed;

    /// <summary>
    /// Adds a run's outcome (it owns the outcome's secrets from then on; called by <see cref="IIssuanceService.ExecuteAsync"/> for
    /// every outcome of the run, in plan order). A <see cref="IssuanceStatus.Pending"/> one also becomes a
    /// <see cref="PendingIssuance"/> holding the outcome's <see cref="IssuanceOutcome.HeldKey"/> and
    /// <see cref="IssuanceOutcome.SealingPassword"/> (the same instances). After a clear by a session change, or after
    /// <c>Dispose</c>, the outcome is not kept and its secrets are zeroed.
    /// </summary>
    void Add(IssuanceOutcome outcome);

    /// <summary><i>Pokaż</i> or <i>Kopiuj</i> handed the outcome's password out (it no longer holds the close guard).</summary>
    void MarkHandedOut(IssuanceOutcome outcome);

    /// <summary><i>Pokaż</i> or <i>Kopiuj</i> handed a held password out (<see cref="HeldPasswords"/>).</summary>
    void MarkHandedOut(HeldKeyFilePassword held);

    /// <summary>
    /// Takes ownership of <paramref name="password"/>, the generated password of the <c>.sig</c> written at
    /// <paramref name="sigPath"/>. Null – the password is cleared – when the window is disconnected or the session disposed.
    /// </summary>
    HeldKeyFilePassword? Hold(KeyFilePassword password, string sigPath);

    /// <summary>The pending request the row holds, null when it holds none (any more).</summary>
    PendingIssuance? PendingOf(IssuanceOutcome outcome);

    /// <summary>The row's pending request was given up (<see cref="Drop"/> or a denial): the row stays and says so.</summary>
    bool IsDropped(IssuanceOutcome outcome);

    /// <summary>
    /// The row is issued but the certificate it replaces (<see cref="KeyFileIssuance.Previous"/>) has not been revoked: after
    /// <i>Odbierz</i> or <i>Zapisz ponownie…</i> (the plan's <c>AfterIssuance</c> step did not run), or after a run whose
    /// revocation step failed.
    /// </summary>
    bool OwesPreviousRevocation(IssuanceOutcome outcome);

    /// <summary>Notes that the previous certificate of the row still has to be revoked (<see cref="OwesPreviousRevocation"/>).</summary>
    void MarkPreviousRevocationOwed(IssuanceOutcome outcome);

    /// <summary>The previous certificate was revoked, or there is nothing left to revoke.</summary>
    void SettlePreviousRevocation(IssuanceOutcome outcome);

    /// <summary>Whether the outcome's password was handed out.</summary>
    bool IsHandedOut(IssuanceOutcome outcome);

    /// <summary>The pending request of <paramref name="ca"/> with <paramref name="requestId"/>, null when none is held.</summary>
    PendingIssuance? FindPending(CaTarget ca, int requestId);

    /// <summary>
    /// <i>Odbierz</i> finished (<see cref="ICertificateIssuer.RetrieveAsync"/>; called by <see cref="IIssuanceService.RetrieveAsync"/>):
    /// the retrieved outcome replaces the pending one in
    /// <see cref="Outcomes"/>, keeping the row's display password and its handed-out state. <see cref="IssuanceStatus.Issued"/>:
    /// the pending is disposed (its key and sealing password zeroed); <see cref="IssuanceStatus.FilesNotWritten"/>: the pending's
    /// key and sealing password move to the row (not copied); <see cref="IssuanceStatus.Pending"/>: nothing changes;
    /// <see cref="IssuanceStatus.Denied"/> or <see cref="IssuanceStatus.Failed"/>: as <see cref="Drop"/>.
    /// </summary>
    void Complete(PendingIssuance pending, IssuanceOutcome retrieved);

    /// <summary>
    /// <i>Zapisz ponownie…</i> finished (<see cref="ICertificateIssuer.WriteAgainAsync"/>; called by
    /// <see cref="IIssuanceService.WriteAgainAsync"/>): <paramref name="next"/> replaces
    /// <paramref name="previous"/> in <see cref="Outcomes"/>, keeping the display password and its handed-out state;
    /// <see cref="IssuanceStatus.Issued"/> zeroes the previous row's key and sealing password, anything else keeps them with the row.
    /// </summary>
    void Replace(IssuanceOutcome previous, IssuanceOutcome next);

    /// <summary>Zeroes a pending request's key and sealing password and forgets it (after <i>Odrzuć te żądania</i> or a denial).</summary>
    void Drop(PendingIssuance pending);

    /// <summary>
    /// Zeroes the key and sealing password a <see cref="IssuanceStatus.FilesNotWritten"/> row holds (the operator gives up on its
    /// files; the row keeps offering the revocation of the new certificate).
    /// </summary>
    void Release(IssuanceOutcome outcome);

    /// <summary><i>Wyczyść hasła</i>: clears every display password of the outcomes – never a sealing copy.</summary>
    void ClearPasswords();

    /// <summary>
    /// Drops everything – passwords, keys, sealing copies (the operator confirmed closing or disconnecting; also called by the
    /// session itself on a session change, see the type's summary).
    /// </summary>
    void Clear();

    /// <summary>
    /// C's close question (item C, added in wave 2): while <see cref="NeedsCloseConfirmation"/> asks
    /// (<see cref="IssuanceCloseQuestion"/>) and answers whether closing may go on; true at once when nothing would be lost. Only
    /// <see cref="IssuanceCloseReason.Disconnect"/> and <see cref="IssuanceCloseReason.CloseConnectionWindow"/> wait first for the
    /// hand-over of a run that was stopped; the <i>Certyfikaty</i> window's reminder never waits. For <see cref="IssuanceCloseReason.Disconnect"/> and
    /// <see cref="IssuanceCloseReason.CloseConnectionWindow"/> it offers <i>Odrzuć te żądania</i> for the held pending requests the CA
    /// can still deny (never one it already issued – <see cref="PendingIssuance.IssuedNotRetrieved"/>): their deny plan runs through
    /// the change coordinator before the answer. The caller calls <see cref="Clear"/> after a true answer to those two; the
    /// <i>Certyfikaty</i> window's reminder clears nothing. Must be called on the UI thread.
    /// </summary>
    Task<bool> ConfirmCloseAsync(IssuanceCloseReason reason);
}
