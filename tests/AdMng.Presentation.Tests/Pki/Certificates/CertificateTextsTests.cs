using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// What the operator reads of the CA and the issuance (docs/dev/p-certificate-services.md 3.5, 3.14.1): the preview rows of the six
/// CA steps (the CA, the request or serial, the person, the template, the dispositions, the reason and its time – never a typed
/// password), the result messages of CA steps (the CA error, the files not written, the program's own failure), the issue texts
/// with their arguments in the UI language, the CA and key-file errors, the outcome texts, the close question's texts, and the
/// language switch.
/// </summary>
public sealed class CertificateTextsTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePreview_NamesTheCaTheRequestThePersonAndTheTemplate_OfEveryCaStep()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var ca = KeyFileSamples.IssuingCa;
        var csr = new byte[] { 0x30, 0x03, 0x02, 0x01, 0x01 };
        var oid = (await h.Snapshot.GetAsync(false, null, Ct)).Templates.Single(t => t.Cn == KeyFileTemplates.Signing).Oid!;
        var pending = h.IssuingCa.AddPending(csr, @"CONTOSO\lucja.zolc", oid, PkiSamples.Now.AddMinutes(-5));
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Jan, 0x6A07);
        key.Dispose();
        var issued = h.IssuingCa.AddIssued(certificate, @"CONTOSO\jan.delacruz", oid, PkiSamples.Now.AddDays(-10));
        var serial = FakeCertificateAuthorityExtensions.SerialOf(certificate);
        var builder = Builder(h);

        var issue = Single(builder, await h.Issuance.PlanAsync(await h.RequestAsync(h.Sample.Lucja), Ct));
        Assert.Equal("Wystaw certyfikat w imieniu osoby", issue.Action);
        Assert.Equal($"Szablon Podpis-Dokumentów na {ca.ConfigString} · CONTOSO\\lucja.zolc", issue.Attribute);
        Assert.Equal("Nowy certyfikat · lucja.zolc/lzolc-nowak.pfx; lucja.zolc/lzolc-nowak.sig · hasło wygenerowane", issue.After);
        Assert.Contains("Tej zmiany nie można cofnąć.", issue.IssueText, StringComparison.Ordinal);

        var approve = Single(builder, await PlanAsync(h, ChangeAction.ApproveCertificateRequest, new CaRow(pending.RequestId, CaRowDisposition.Pending)));
        Assert.Equal($"Żądanie {pending.RequestId} · CONTOSO\\lucja.zolc · Podpis-Dokumentów · {ca.ConfigString}", approve.Attribute);
        Assert.Equal("Oczekuje", approve.Before);
        Assert.Equal("Wystawiony", approve.After);

        var deny = Single(builder, await PlanAsync(h, ChangeAction.DenyCertificateRequest, new CaRow(pending.RequestId, CaRowDisposition.Pending)));
        Assert.Equal("Odrzucony", deny.After);

        var row = new CaRow(issued.RequestId, CaRowDisposition.Issued) { SerialNumber = serial, RequesterName = @"CONTOSO\jan.delacruz" };
        var revoke = Single(builder, await PlanAsync(h, ChangeAction.RevokeCertificate, row, CaRevocationReason.KeyCompromise, new DateTimeOffset(2026, 10, 14, 6, 0, 0, TimeSpan.Zero)));
        Assert.StartsWith($"Certyfikat {serial} · CONTOSO\\jan.delacruz", revoke.Attribute, StringComparison.Ordinal);
        Assert.Equal("Wystawiony", revoke.Before);
        Assert.StartsWith("Odwołany (Naruszenie klucza) od ", revoke.After, StringComparison.Ordinal);
        Assert.Contains("14.10.2026", revoke.After, StringComparison.Ordinal);

        var hold = Single(builder, await PlanAsync(h, ChangeAction.RevokeCertificate, row, CaRevocationReason.CertificateHold));
        Assert.Equal("Odwołany (Wstrzymanie)", hold.After);
        var unrevoke = Single(builder, await PlanAsync(h, ChangeAction.UnrevokeCertificate, row with { Disposition = CaRowDisposition.Revoked, RevokedReason = CaRevocationReason.CertificateHold }));
        Assert.Equal("Wystawiony", unrevoke.After);

        var crl = Single(builder, await h.CaDatabase.PlanAsync(new CaActionRequest(ca, ChangeAction.PublishCrl, []) { Crl = CaCrlPublish.Base | CaCrlPublish.Delta }, Ct));
        Assert.Equal($"Lista CRL · {ca.ConfigString}", crl.Attribute);
        Assert.Equal("Opublikowane bazowa i różnicowa lista CRL", crl.After);
    }

    [Fact]
    public async Task ATypedPassword_IsNeverShown_InThePreview()
    {
        using var h = await CertificatesHarness.CreateAsync();
        const string typed = "Haslo!Zolc#2026";
        var request = await h.RequestAsync(h.Sample.Lucja) with { TypedPassword = typed };

        var plan = await h.Issuance.PlanAsync(request, Ct);
        var row = Single(Builder(h), plan);

        Assert.EndsWith("hasło wpisane", row.After, StringComparison.Ordinal);
        Assert.DoesNotContain(typed, row.After + row.Before + row.Attribute + row.IssueText, StringComparison.Ordinal);
        Assert.False(plan.ContainsPasswords);
    }

    [Fact]
    public async Task TheResults_OfCaSteps_SayWhatTheCaOrTheIssuanceDid()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var builder = Builder(h);

        // The CA refuses the officer action: the NotOfficer text of 3.14.1.
        var csr = new byte[] { 0x30, 0x03, 0x02, 0x01, 0x01 };
        var pending = h.IssuingCa.AddPending(csr, @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddMinutes(-5));
        var deny = await PlanAsync(h, ChangeAction.DenyCertificateRequest, new CaRow(pending.RequestId, CaRowDisposition.Pending));
        h.IssuingCa.FailNext = CaErrorKind.NotOfficer;
        var denied = await h.Coordinator.ExecutePlanAsync(deny, deny.Title, h.B2.Sessions.Current!, null, Ct);
        Assert.Equal(
            "Nie jesteś menedżerem certyfikatów tego urzędu albo jego ograniczenia menedżerów certyfikatów wykluczają tego żądającego.",
            builder.BuildResult(denied.Objects[0]).Message);

        // The CA issued, the files were not written: why.
        h.Files.FailChange = operation => operation.StartsWith("Move ", StringComparison.Ordinal) ? KeyFileErrorKind.Locked : null;
        var (_, issued) = await h.IssueAsync(h.Sample.Lucja);
        Assert.Equal("Certyfikat wystawiono, ale plików kluczy nie zapisano: plik jest otwarty w innym programie.", builder.BuildResult(issued.Objects[0]).Message);
        Assert.False(builder.BuildResult(issued.Objects[0]).HasPassword);

        // The program's own failure and a submit without an answer, never the CA's English text.
        var change = issued.Objects[0].Changes[0];
        var failure = change with
        {
            ErrorMessage = BatchExecutor.IssuanceFailureMessage(IssuanceFailure.AgentKeyUnusable),
            CertificateAuthority = new CaStepOutcome { Issuance = new IssuanceOutcome(IssuanceStatus.Failed) { Failure = IssuanceFailure.AgentKeyUnusable } },
        };
        Assert.StartsWith("Żądania nie wysłano: kluczem certyfikatu agenta rejestracji", h.B2.Errors.TranslateCaFailure(failure), StringComparison.Ordinal);
        var noAnswer = change with { ErrorKind = DirectoryErrorKind.Timeout, ErrorMessage = BatchExecutor.CertificateMayHaveBeenIssuedMessage, CertificateAuthority = new CaStepOutcome { Error = CaErrorKind.Timeout } };
        Assert.Equal("Brak odpowiedzi na żądanie: urząd mógł wystawić certyfikat. Sprawdź w bazie urzędu.", h.B2.Errors.TranslateCaFailure(noAnswer));
        var notAfter = change with { ErrorMessage = BatchExecutor.NotAfterIssuanceMessage, CertificateAuthority = null };
        Assert.Equal("Nie wykonano: nowy certyfikat nie został wystawiony.", h.B2.Errors.TranslateCaFailure(notAfter));
    }

    [Theory]
    [InlineData(KeyFileIssueCodes.TemplateNotUsable, "NotRsa", "Szablonu nie można użyć do wystawiania w imieniu innych osób: jego algorytm klucza to nie RSA – nieobsługiwany w tej wersji.")]
    [InlineData(KeyFileIssueCodes.InvalidName, "ReservedName", "Nie można użyć nazwy folderu lub pliku utworzonej z konta: to zastrzeżona nazwa urządzenia.")]
    [InlineData(KeyFileIssueCodes.AgentNotUsable, "Expired", "Certyfikat agenta rejestracji nie może podpisać żądań: wygasł.")]
    [InlineData(KeyFileIssueCodes.TypedPasswordRefused, "SeveralPeople", "Nie można użyć wpisanego hasła: wpisane hasło jest tylko dla wystawiania dla jednej osoby.")]
    [InlineData(KeyFileIssueCodes.TypedPasswordRefused, "TooShort", "Nie można użyć wpisanego hasła: ma mniej niż 12 znaków.")]
    [InlineData(KeyFileIssueCodes.FolderUnreadable, "AccessDenied", "Nie udało się odczytać folderu osoby, więc jego właściciel jest nieznany: odmowa dostępu.")]
    [InlineData(KeyFileIssueCodes.OtherDomain, "oddzial.contoso.test", "Konto z innej domeny lasu (oddzial.contoso.test).")]
    [InlineData(CaIssueCodes.RoleMissing, "Administrator", "Nie masz na urzędzie certyfikacji roli, której to wymaga: Zarządzanie urzędem certyfikacji.")]
    [InlineData(CaIssueCodes.Unavailable, "NotSupported", "Z tego okna nie można połączyć się z urzędem certyfikacji (niemożliwe na tym komputerze); nic nie zostanie wysłane.")]
    public async Task TheIssueTexts_ShowTheirArgumentsInTheUiLanguage(string code, string argument, string expected)
    {
        using var h = await CertificatesHarness.CreateAsync();

        var text = h.B2.Errors.TranslateIssue(new ValidationIssue(IssueSeverity.Error, code, "English planner text.") { Arguments = [argument] });

        Assert.Equal(expected, text);
    }

    [Fact]
    public async Task TheFixedMessagesOfTheCaSteps_AreTranslated_WhicheverWindowSaysThem()
    {
        using var h = await CertificatesHarness.CreateAsync();
        string[] messages =
        [
            BatchExecutor.KeyFilesNotWrittenMessage,
            BatchExecutor.CertificateMayHaveBeenIssuedMessage,
            BatchExecutor.NotAfterIssuanceMessage,
            .. Enum.GetValues<IssuanceFailure>().Select(BatchExecutor.IssuanceFailureMessage),
            .. Enum.GetValues<CaErrorKind>().Select(CertificateAuthorityException.DefaultMessage),
        ];

        // The failure summaries of every window (the change coordinator's report of a run that left its window among them) go
        // through TranslateFailure with the step's message alone.
        foreach (var message in messages)
        {
            var text = h.B2.Errors.TranslateFailure(DirectoryErrorKind.Unknown, message);
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.DoesNotContain(message, text, StringComparison.Ordinal);
        }

        Assert.Equal(
            "Certyfikat wystawiono, ale plików kluczy nie zapisano.",
            h.B2.Errors.TranslateFailure(DirectoryErrorKind.Unknown, BatchExecutor.KeyFilesNotWrittenMessage));
    }

    [Fact]
    public async Task TheCaAndKeyFileErrors_AndTheOutcomes_HaveTheirOwnTexts()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var errors = h.B2.Errors;

        Assert.Equal("Urząd certyfikacji zgłosił błąd. (kod 0x80094012)", errors.Translate(new CertificateAuthorityException(CaErrorKind.CaError, CaStatusCodes.TemplateDenied)));
        Assert.Equal("Ograniczenia agentów rejestracji na urzędzie nie pozwalają temu agentowi wystawić tego szablonu dla tej osoby.",
            errors.Translate(new CertificateAuthorityException(CaErrorKind.RestrictedOfficer, CaStatusCodes.RestrictedOfficer)));
        Assert.Equal("plik jest otwarty w innym programie", errors.Translate(new KeyFileException(KeyFileErrorKind.Locked)));
        Assert.Equal("Wystawiony – nie odebrano", errors.TranslateIssuance(Zeroed(IssuanceSamples.Pending(KeyFileSamples.Lucja, 3, issuedNotRetrieved: true))));
        Assert.Equal("Oczekuje", errors.TranslateIssuance(Zeroed(IssuanceSamples.Pending(KeyFileSamples.Lucja, 3))));
        Assert.Equal("Urząd certyfikacji nie odpowiada.", errors.TranslateIssuance(new IssuanceOutcome(IssuanceStatus.Pending) { Error = CaErrorKind.Unreachable }));
        Assert.Equal(string.Empty, errors.TranslateIssuance(new IssuanceOutcome(IssuanceStatus.Issued)));
        Assert.Equal("Urząd certyfikacji odrzucił żądanie.", errors.TranslateIssuance(new IssuanceOutcome(IssuanceStatus.Denied) { Error = CaErrorKind.DeniedByPolicy }));
        Assert.Equal("Żądania nie wysłano: nie udało się utworzyć klucza lub żądania.",
            errors.TranslateIssuance(new IssuanceOutcome(IssuanceStatus.Failed) { Failure = IssuanceFailure.RequestNotBuilt }));
        Assert.Equal("Brak odpowiedzi na żądanie: urząd mógł wystawić certyfikat. Sprawdź w bazie urzędu.",
            errors.TranslateIssuance(new IssuanceOutcome(IssuanceStatus.Failed) { Error = CaErrorKind.Timeout, MayHaveIssued = true }));
        Assert.Equal("Certyfikat wystawiono, ale plików kluczy nie zapisano: folder należy teraz do innej osoby.",
            errors.TranslateIssuance(new IssuanceOutcome(IssuanceStatus.FilesNotWritten)
            {
                Files = new KeyFileWriteOutcome(false) { OwnerMismatch = new KeyFileOwnerResult(KeyFileOwnerVerdict.Mismatch, KeyFileOwnerEvidence.CertificateSid) },
            }));
        Assert.Equal("Anulowany", errors.TranslateIssuance(new IssuanceOutcome(IssuanceStatus.Cancelled)));
    }

    [Fact]
    public async Task TheTexts_FollowTheLanguageSwitch()
    {
        using var h = await CertificatesHarness.CreateAsync();
        h.Session.Add(IssuanceSamples.Issued(KeyFileSamples.Lucja));
        Assert.Equal("Rozłącz", IssuanceCloseQuestion.Compose(h.B2.Localizer, h.Session, IssuanceCloseReason.Disconnect).Title);

        h.B2.Localizer.SetCulture(English);

        var (title, message) = IssuanceCloseQuestion.Compose(h.B2.Localizer, h.Session, IssuanceCloseReason.CloseConnectionWindow);
        Assert.Equal("Close the window", title);
        Assert.Equal(
            "Passwords of key files neither shown nor copied: 1. They are lost when you go on." + Environment.NewLine + Environment.NewLine
            + "Close the window anyway? The passwords and keys are removed from memory.",
            message);
        Assert.Equal("The certification authority does not answer.", h.B2.Errors.TranslateCa(CaErrorKind.Unreachable));
        Assert.Equal("Not known whether revoked", h.B2.Localizer[L.CertificatesInventory.RevocationKey(RevocationState.Unknown)]);
        Assert.Equal("Issue certificates…", h.B2.Localizer[L.CertificatesWindow.IssueForObjectsCommand]);
        Assert.Equal(
            "The certification authority can be used only with the Windows account CONTOSO\\jan.kowalski, the account the program runs as; this window is connected with another account.",
            h.B2.Localizer.Format(L.CertificatesCa.NeedsWindowsAccountNamed, h.Ca.Availability.AccountName));
    }

    [Fact]
    public void TheNewServices_PrintNoValue()
    {
        Assert.Equal("UnavailablePkiNavigator", new UnavailablePkiNavigator().ToString());
        Assert.Equal("UnavailableCertificateDialogs", new UnavailableCertificateDialogs().ToString());
        Assert.Equal("CaSessionCache(0 sessions)", new CaSessionCache(null).ToString());
        Assert.Equal("OperatorAccount(mail False, upn False, 0 SIDs)", OperatorAccount.Unknown.ToString());
        var account = new OperatorAccount("operator.it@contoso.test", "operator.it@contoso.test", new HashSet<string> { "S-1-5-21-1-2-3-1105" });
        Assert.DoesNotContain("operator", account.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("S-1-5", account.ToString(), StringComparison.Ordinal);
        var navigator = new UnavailablePkiNavigator();
        Assert.False(navigator.CanOpen);
        Assert.Throws<InvalidOperationException>(() => navigator.Open(new PkiPageRequest(PkiPageKind.Start)));
    }

    [Fact]
    public async Task TheFallbackDialogs_AnswerCancelled()
    {
        var dialogs = new UnavailableCertificateDialogs();

        Assert.Null(await dialogs.PickFolderAsync("Folder", null));
        Assert.Null(await dialogs.PickPfxAsync("Plik", @"C:\Podpisy"));
        Assert.False(dialogs.ShowInFolder(@"C:\Podpisy\lucja.zolc\lzolc-nowak.pfx"));
    }

    private static PreviewBuilder Builder(CertificatesHarness h) =>
        new(h.B2.Localizer, h.B2.Errors, h.B2.Sessions.Formatter, h.B2.Session.Schema, h.B2.Time);

    private static PreviewRowViewModel Single(PreviewBuilder builder, ChangePlan plan) =>
        builder.Build(plan).SelectMany(o => o.Rows).First(r => r.IsChange);

    private static Task<ChangePlan> PlanAsync(
        CertificatesHarness h, ChangeAction action, CaRow row, CaRevocationReason reason = CaRevocationReason.Unspecified, DateTimeOffset? effectiveAt = null) =>
        h.CaDatabase.PlanAsync(new CaActionRequest(KeyFileSamples.IssuingCa, action, [row]) { Reason = reason, EffectiveAt = effectiveAt, Title = action.ToString() }, Ct);

    /// <summary>The outcome without its secrets (a text test needs none).</summary>
    private static IssuanceOutcome Zeroed(IssuanceOutcome outcome)
    {
        outcome.Password?.Clear();
        outcome.SealingPassword?.Clear();
        outcome.HeldKey?.Dispose();
        return outcome;
    }
}
