using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Services;
using AdMng.Testing;
using AdMng.Testing.Pki;
using static AdMng.Presentation.Tests.Pki.Certificates.IssuanceSamples;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The issuance state of a connection (docs/dev/p-certificate-services.md 3.4, 3.12): the ownership of the secrets – a pending
/// outcome's key and sealing password move into its <see cref="PendingIssuance"/> (the same instances), <i>Odbierz</i> and
/// <i>Zapisz ponownie…</i> complete and replace rows, <i>Wyczyść hasła</i> never clears a sealing copy –, rows by reference, the close
/// guard, the clears (a new identity and a disconnect clear, a change of DC keeps; an outcome of an earlier generation is zeroed),
/// the leases, the close question with <i>Odrzuć te żądania</i>, and the value-free <c>ToString</c>s.
/// </summary>
public sealed class IssuanceSessionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task APendingOutcome_BecomesAPendingRequest_HoldingTheSameKeyAndSealingPassword()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var outcome = Pending(KeyFileSamples.Lucja, 17, issuedNotRetrieved: true);

        h.Session.Add(outcome);

        var pending = Assert.Single(h.Session.Pending);
        Assert.Same(outcome.HeldKey, pending.Key);
        Assert.Same(outcome.SealingPassword, pending.Password);
        Assert.Equal(17, pending.RequestId);
        Assert.True(pending.IssuedNotRetrieved);
        Assert.Equal(outcome.SubmittedAt, pending.SubmittedAt);
        Assert.Same(pending, h.Session.FindPending(KeyFileSamples.IssuingCa, 17));
        Assert.Null(h.Session.FindPending(KeyFileSamples.IssuingCa, 18));
        Assert.Same(pending, h.Session.PendingOf(outcome));
        Assert.True(h.Session.HoldsKeys);
        Assert.True(h.Session.HasUnhandedPasswords);
        Assert.True(h.Session.NeedsCloseConfirmation);
    }

    [Fact]
    public async Task TwoEqualOutcomes_AreTwoRows_IdentifiedByReference()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var first = Issued(KeyFileSamples.Lucja, generated: false);
        var second = first with { };
        Assert.Equal(first, second);

        h.Session.Add(first);
        h.Session.Add(second);
        h.Session.Add(first);
        h.Session.MarkHandedOut(first);

        Assert.Equal(2, h.Session.Outcomes.Count);
        Assert.True(h.Session.IsHandedOut(first));
        Assert.False(h.Session.IsHandedOut(second));

        // Two pending requests of equal values stay two requests.
        var a = Pending(KeyFileSamples.Jan, 21);
        var b = Pending(KeyFileSamples.Jan, 21);
        h.Session.Add(a);
        h.Session.Add(b);
        Assert.Equal(2, h.Session.Pending.Count);
        Assert.NotSame(h.Session.PendingOf(a), h.Session.PendingOf(b));
    }

    [Fact]
    public async Task ClearPasswords_ClearsTheDisplayCopiesOnly_NeverASealingCopy()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var pending = Pending(KeyFileSamples.Lucja, 17);
        var notWritten = FilesNotWritten(KeyFileSamples.Jan);
        var issued = Issued(KeyFileSamples.Disabled);
        h.Session.Add(pending);
        h.Session.Add(notWritten);
        h.Session.Add(issued);

        h.Session.ClearPasswords();

        Assert.All(h.Session.Outcomes, o => Assert.True(o.Password!.IsCleared));
        Assert.False(pending.SealingPassword!.IsCleared);
        Assert.False(notWritten.SealingPassword!.IsCleared);
        Assert.False(pending.HeldKey!.IsDisposed);
        Assert.False(h.Session.HasUnhandedPasswords);

        // The held keys still need the question.
        Assert.True(h.Session.HoldsKeys);
        Assert.True(h.Session.NeedsCloseConfirmation);
    }

    [Fact]
    public async Task TheCloseGuard_FollowsThePasswordsNotHandedOut_AndTheHeldKeys()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var issued = Issued(KeyFileSamples.Lucja);
        var typed = Issued(KeyFileSamples.Jan, generated: false);
        h.Session.Add(typed);
        Assert.False(h.Session.NeedsCloseConfirmation);

        h.Session.Add(issued);
        Assert.True(h.Session.HasUnhandedPasswords);
        Assert.False(h.Session.HoldsKeys);
        Assert.True(h.Session.NeedsCloseConfirmation);

        h.Session.MarkHandedOut(issued);
        Assert.False(h.Session.NeedsCloseConfirmation);

        var notWritten = FilesNotWritten(KeyFileSamples.Disabled);
        h.Session.Add(notWritten);
        h.Session.MarkHandedOut(notWritten);
        Assert.True(h.Session.HoldsKeys);
        Assert.True(h.Session.NeedsCloseConfirmation);

        h.Session.Release(notWritten);
        Assert.True(notWritten.HeldKey!.IsDisposed);
        Assert.True(notWritten.SealingPassword!.IsCleared);
        Assert.False(h.Session.HoldsKeys);
        Assert.False(h.Session.NeedsCloseConfirmation);
        Assert.Contains(notWritten, h.Session.Outcomes);
    }

    [Fact]
    public async Task Odbierz_Issued_DisposesThePending_AndTheNewRowKeepsThePasswordAndItsHandedOutState()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var outcome = Pending(KeyFileSamples.Lucja, 17);
        h.Session.Add(outcome);
        h.Session.MarkHandedOut(outcome);
        var pending = h.Session.Pending[0];

        var row = h.Session.CompleteRow(pending, Retrieved(IssuanceStatus.Issued, pending));

        Assert.NotNull(row);
        Assert.Equal(IssuanceStatus.Issued, row.Status);
        Assert.Same(outcome.Password, row.Password);
        Assert.Null(row.HeldKey);
        Assert.Null(row.SealingPassword);
        Assert.True(pending.Key.IsDisposed);
        Assert.True(pending.Password.IsCleared);
        Assert.False(outcome.Password!.IsCleared);
        Assert.Empty(h.Session.Pending);
        Assert.Equal([row], h.Session.Outcomes);
        Assert.True(h.Session.IsHandedOut(row));
        Assert.False(h.Session.NeedsCloseConfirmation);
    }

    [Fact]
    public async Task Odbierz_FilesNotWritten_MovesTheKeyAndSealingPasswordToTheRow()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var outcome = Pending(KeyFileSamples.Lucja, 17);
        h.Session.Add(outcome);
        var pending = h.Session.Pending[0];

        h.Session.Complete(pending, Retrieved(IssuanceStatus.FilesNotWritten, pending));

        var row = Assert.Single(h.Session.Outcomes);
        Assert.Equal(IssuanceStatus.FilesNotWritten, row.Status);
        Assert.Same(pending.Key, row.HeldKey);
        Assert.Same(pending.Password, row.SealingPassword);
        Assert.False(pending.Key.IsDisposed);
        Assert.Empty(h.Session.Pending);
        Assert.True(h.Session.HoldsKeys);
    }

    [Fact]
    public async Task Odbierz_PendingAgain_ChangesNothing_AndDeniedDropsThePending()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var outcome = Pending(KeyFileSamples.Lucja, 17);
        h.Session.Add(outcome);
        var pending = h.Session.Pending[0];

        // No answer (or still pending): the held key stays – a transport error never drops it.
        Assert.Same(outcome, h.Session.CompleteRow(pending, Retrieved(IssuanceStatus.Pending, pending, CaErrorKind.Unreachable)));
        Assert.Same(pending, Assert.Single(h.Session.Pending));
        Assert.False(pending.Key.IsDisposed);

        var denied = h.Session.CompleteRow(pending, Retrieved(IssuanceStatus.Denied, pending, CaErrorKind.DeniedByPolicy));
        Assert.Equal(IssuanceStatus.Denied, denied!.Status);
        Assert.Null(denied.Password);
        Assert.True(outcome.Password!.IsCleared);
        Assert.True(pending.Key.IsDisposed);
        Assert.Empty(h.Session.Pending);
        Assert.False(h.Session.NeedsCloseConfirmation);
    }

    [Fact]
    public async Task ZapiszPonownie_Issued_ZeroesTheKey_ElseTheRowKeepsIt()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var first = FilesNotWritten(KeyFileSamples.Lucja);
        var second = FilesNotWritten(KeyFileSamples.Jan);
        h.Session.Add(first);
        h.Session.Add(second);

        var again = h.Session.ReplaceRow(second, new IssuanceOutcome(IssuanceStatus.FilesNotWritten) { Issuance = second.Issuance });
        Assert.Same(second.HeldKey, again!.HeldKey);
        Assert.Same(second.SealingPassword, again.SealingPassword);
        Assert.Same(second.Password, again.Password);
        Assert.False(second.HeldKey!.IsDisposed);

        var written = h.Session.ReplaceRow(first, new IssuanceOutcome(IssuanceStatus.Issued) { Issuance = first.Issuance });
        Assert.Null(written!.HeldKey);
        Assert.Same(first.Password, written.Password);
        Assert.True(first.HeldKey!.IsDisposed);
        Assert.True(first.SealingPassword!.IsCleared);
        Assert.Equal([written, again], h.Session.Outcomes);
    }

    [Fact]
    public async Task Drop_ZeroesThePendingAndItsDisplayCopy_AndKeepsTheRow()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var outcome = Pending(KeyFileSamples.Lucja, 17);
        h.Session.Add(outcome);
        var pending = h.Session.Pending[0];

        h.Session.Drop(pending);

        Assert.True(pending.Key.IsDisposed);
        Assert.True(pending.Password.IsCleared);
        Assert.True(outcome.Password!.IsCleared);
        Assert.True(h.Session.IsDropped(outcome));
        Assert.Equal([outcome], h.Session.Outcomes);
        Assert.Empty(h.Session.Pending);
        Assert.False(h.Session.NeedsCloseConfirmation);
    }

    [Fact]
    public async Task Clear_ZeroesEverything_AndAnOutcomeOfAnEarlierGeneration_IsZeroedAtOnce()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var pending = Pending(KeyFileSamples.Lucja, 17);
        var notWritten = FilesNotWritten(KeyFileSamples.Jan);
        h.Session.Add(pending);
        h.Session.Add(notWritten);
        var generation = h.Session.Generation;

        h.Session.Clear();

        Assert.Empty(h.Session.Outcomes);
        Assert.Empty(h.Session.Pending);
        Assert.True(pending.HeldKey!.IsDisposed);
        Assert.True(pending.SealingPassword!.IsCleared);
        Assert.True(pending.Password!.IsCleared);
        Assert.True(notWritten.HeldKey!.IsDisposed);
        Assert.True(notWritten.Password!.IsCleared);
        Assert.Equal(generation + 1, h.Session.Generation);

        // A run that started before the clear hands its outcome over afterwards: it never reaches the rows.
        var late = Pending(KeyFileSamples.Disabled, 19);
        h.Session.Add(late, generation);
        Assert.Empty(h.Session.Outcomes);
        Assert.True(late.HeldKey!.IsDisposed);
        Assert.True(late.SealingPassword!.IsCleared);
        Assert.True(late.Password!.IsCleared);

        var current = Issued(KeyFileSamples.Lucja);
        h.Session.Add(current, h.Session.Generation);
        Assert.Equal([current], h.Session.Outcomes);
    }

    [Fact]
    public async Task ADisconnect_AndAnotherIdentity_Clear_ButAChangeOfDc_KeepsEverything()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var original = h.B2.Sessions.Current!;
        var lucja = Pending(KeyFileSamples.Lucja, 17);
        h.Session.Add(lucja);

        // Another domain controller with the same identity: nothing is lost.
        h.B2.ConnectToServer = (_, server, _) => Task.FromResult<Core.Directory.IDirectorySession>(new FakeDomainControllerSession(h.B2.Session, server));
        await h.B2.Sessions.SwitchDomainControllerAsync("dc02.contoso.test", null, Ct);
        Assert.Single(h.Session.Pending);
        Assert.False(lucja.HeldKey!.IsDisposed);

        // Another identity: everything goes.
        await h.B2.ReconnectAsync(new FakeDomainControllerSession(h.B2.Session, "dc01.contoso.test", i => i with { BoundIdentity = @"CONTOSO\operator.it" }));
        Assert.Empty(h.Session.Outcomes);
        Assert.True(lucja.HeldKey.IsDisposed);

        // A disconnect too; an outcome added while disconnected is zeroed (no session to keep it for).
        var jan = Issued(KeyFileSamples.Jan);
        h.Session.Add(jan);
        await h.B2.Sessions.DisconnectAsync();
        Assert.Empty(h.Session.Outcomes);
        Assert.True(jan.Password!.IsCleared);
        var late = FilesNotWritten(KeyFileSamples.Disabled);
        h.Session.Add(late);
        Assert.Empty(h.Session.Outcomes);
        Assert.True(late.HeldKey!.IsDisposed);
        Assert.NotNull(original);
    }

    [Fact]
    public async Task AfterDispose_NothingIsKept_AndTheSessionNoLongerFollowsTheConnection()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var held = Pending(KeyFileSamples.Lucja, 17);
        h.Session.Add(held);

        h.Session.Dispose();

        Assert.True(held.HeldKey!.IsDisposed);
        var late = Pending(KeyFileSamples.Jan, 18);
        h.Session.Add(late);
        Assert.Empty(h.Session.Outcomes);
        Assert.True(late.HeldKey!.IsDisposed);
        Assert.True(late.Password!.IsCleared);
    }

    [Fact]
    public async Task ALentKey_IsZeroedOnlyWhenTheLeaseEnds()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var outcome = Pending(KeyFileSamples.Lucja, 17);
        var notWritten = FilesNotWritten(KeyFileSamples.Jan);
        h.Session.Add(outcome);
        h.Session.Add(notWritten);
        var pending = h.Session.Pending[0];

        Assert.True(h.Session.TryLease(pending));
        Assert.False(h.Session.TryLease(pending));
        Assert.True(h.Session.TryLease(notWritten));
        h.Session.Clear();

        // The issuer is still sealing with them: forgotten, not zeroed yet.
        Assert.Empty(h.Session.Outcomes);
        Assert.False(pending.Key.IsDisposed);
        Assert.False(notWritten.HeldKey!.IsDisposed);

        Assert.Null(h.Session.CompleteRow(pending, Retrieved(IssuanceStatus.Issued, pending)));
        Assert.True(pending.Key.IsDisposed);
        h.Session.EndLease(notWritten);
        Assert.True(notWritten.HeldKey.IsDisposed);
        Assert.True(notWritten.SealingPassword!.IsCleared);
    }

    [Fact]
    public async Task TheCloseQuestion_AsksOnlyWhenSomethingWouldBeLost_AndNamesWhat()
    {
        using var h = await CertificatesHarness.CreateAsync();
        Assert.True(await h.Session.ConfirmCloseAsync(IssuanceCloseReason.Disconnect));
        Assert.Empty(h.B2.Dialogs.Shown);

        h.Session.Add(Issued(KeyFileSamples.Lucja));
        h.Session.Add(Pending(KeyFileSamples.Jan, 17, issuedNotRetrieved: true));
        h.Session.Add(FilesNotWritten(KeyFileSamples.Disabled));
        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);

        Assert.False(await h.Session.ConfirmCloseAsync(IssuanceCloseReason.Disconnect));

        // An issued request cannot be denied: no "Odrzuć te żądania" – a plain question, destructive.
        Assert.Empty(h.B2.Dialogs.AlternativeQuestions);
        var message = Assert.Single(h.B2.Dialogs.Shown);
        Assert.Contains("Hasła plików kluczy, których nie pokazano ani nie skopiowano: 3.", message, StringComparison.Ordinal);
        Assert.Contains("Żądania, które urząd już wystawił, ale ich certyfikatów nie odebrano: 1.", message, StringComparison.Ordinal);
        Assert.Contains("Wystawione certyfikaty, których plików kluczy nie zapisano: 1.", message, StringComparison.Ordinal);
        Assert.Contains("Rozłączyć mimo to?", message, StringComparison.Ordinal);
        Assert.DoesNotContain("czekające na zatwierdzenie", message, StringComparison.Ordinal);
        Assert.True(Assert.Single(h.B2.Dialogs.ConfirmDestructive));
        Assert.Equal(3, h.Session.Outcomes.Count);

        // The Certyfikaty window only reminds: nothing is lost by closing it.
        h.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await h.Session.ConfirmCloseAsync(IssuanceCloseReason.CloseCertificatesWindow));
        Assert.StartsWith("confirm:Zamknięcie okna niczego nie usuwa", h.B2.Dialogs.Shown[^1], StringComparison.Ordinal);
        Assert.False(h.B2.Dialogs.ConfirmDestructive[^1]);
        Assert.Equal(3, h.Session.Outcomes.Count);
    }

    [Fact]
    public async Task OdrzucTeZadania_DeniesThePendingRequestsOnTheCa_ThroughThePlan_AndDropsThem()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var csr = new byte[] { 0x30, 0x03, 0x02, 0x01, 0x01 };
        var lucja = h.IssuingCa.AddPending(csr, @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddMinutes(-5));
        var jan = h.IssuingCa.AddPending(csr, @"CONTOSO\jan.delacruz", IssuanceSamples.Template.Oid, PkiSamples.Now.AddMinutes(-4));
        var waiting = Pending(KeyFileSamples.Lucja, lucja.RequestId);
        var issued = Pending(KeyFileSamples.Jan, jan.RequestId, issuedNotRetrieved: true);
        h.Session.Add(waiting);
        h.Session.Add(issued);
        h.B2.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.Alternative);

        Assert.True(await h.Session.ConfirmCloseAsync(IssuanceCloseReason.Disconnect));

        var question = Assert.Single(h.B2.Dialogs.AlternativeQuestions);
        Assert.Equal("Odrzuć te żądania", question.Alternative);
        Assert.True(question.Destructive);
        Assert.Contains("Żądania czekające na zatwierdzenie, których klucze są tylko w pamięci programu: 1.", question.Message, StringComparison.Ordinal);

        // The waiting request is denied (audited like every CA step); the issued one is never planned for a denial.
        Assert.Equal(Core.Pki.Ca.CaRowDisposition.Denied, lucja.Disposition);
        Assert.Equal(Core.Pki.Ca.CaRowDisposition.Pending, jan.Disposition);
        Assert.Equal(["DenyCertificateRequest"], h.B2.AuditLog.Entries.Select(e => e.Action));
        Assert.Equal(KeyFileSamples.IssuingCa.ConfigString, h.B2.AuditLog.Entries[0].Server);
        Assert.True(waiting.HeldKey!.IsDisposed);
        Assert.Same(issued.HeldKey, Assert.Single(h.Session.Pending).Key);
        Assert.Empty(h.B2.Dialogs.Errors);
    }

    [Fact]
    public async Task ADenialThatFails_KeepsTheKeys_AndAnswersNo()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var csr = new byte[] { 0x30, 0x03, 0x02, 0x01, 0x01 };
        var record = h.IssuingCa.AddPending(csr, @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddMinutes(-5));
        var waiting = Pending(KeyFileSamples.Lucja, record.RequestId);
        h.Session.Add(waiting);
        h.IssuingCa.Roles = CaRoles.Read | CaRoles.Enroll;
        h.B2.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.Alternative);

        Assert.False(await h.Session.ConfirmCloseAsync(IssuanceCloseReason.CloseConnectionWindow));

        Assert.Equal(Core.Pki.Ca.CaRowDisposition.Pending, record.Disposition);
        Assert.False(waiting.HeldKey!.IsDisposed);
        var error = Assert.Single(h.B2.Dialogs.Errors);
        Assert.Equal("Nie udało się odrzucić 1 z 1 żądań. Ich klucze zostają w pamięci: spróbuj ponownie albo odrzuć je w bazie urzędu.", error.Message);
        Assert.Contains("Zamknąć okno mimo to?", h.B2.Dialogs.AlternativeQuestions[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSession_RaisesChanged_AndPrintsCountsOnly()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var changes = 0;
        h.Session.Changed += (_, _) => changes++;
        var outcome = Pending(KeyFileSamples.Lucja, 17);

        h.Session.Add(outcome);
        h.Session.MarkHandedOut(outcome);
        h.Session.ClearPasswords();

        Assert.Equal(3, changes);
        Assert.Equal("IssuanceSession(1 outcomes, 1 pending)", h.Session.ToString());
        Assert.Equal("PendingIssuance(key held True)", h.Session.Pending[0].ToString());
        Assert.DoesNotContain(KeyFileSamples.Lucja.SamAccountName, h.Session.ToString(), StringComparison.Ordinal);
    }
}
