using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Services;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The wizard <i>Wystaw dla wielu osób…</i> (docs/dev/p-certificate-services.md 3.3, 3.4) over the fake directory, CA, key-file
/// store and agent store with the real issuer: its steps, the people from the selection, groups and addresses, the preview and the
/// run, the results with their row actions (pending, denied, files not written, the previous certificate), the QR code, the report
/// without passwords, Stop, the close guard and the language switch.
/// </summary>
public sealed class CertificatesIssuePageTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(CertificatesHarness Harness, CertificatesIssuePageViewModel Page, List<PkiPageRequest> Navigated)> CreateAsync(
        CultureInfo? culture = null)
    {
        var h = await CertificatesHarness.CreateAsync(culture);
        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root, Ct);
        var navigated = new List<PkiPageRequest>();
        return (h, new CertificatesIssuePageViewModel(h.WindowServices(), navigated.Add), navigated);
    }

    private static PkiPageRequest For(params string[] people) => new(PkiPageKind.Issue) { People = people };

    /// <summary>From <i>Osoby</i> to <i>Podgląd</i> with the sample signing template.</summary>
    private static async Task ToPreviewAsync(CertificatesIssuePageViewModel page)
    {
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Template, page.Step);
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        Assert.NotNull(page.SelectedAuthority);
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Agent, page.Step);
        page.SelectedAgent ??= page.Agents.First(a => a.IsUsable);
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Files, page.Step);
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Preview, page.Step);
    }

    private static async Task RunAsync(CertificatesIssuePageViewModel page, params string[] people)
    {
        await page.ActivateAsync(For(people));
        await ToPreviewAsync(page);
        await page.RunCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Results, page.Step);
    }

    /// <summary>Every move into the sample root fails, as when another program holds the files there.</summary>
    private static void LockTheSampleRoot(CertificatesHarness h) => h.Files.FailChange = operation =>
        operation.StartsWith("Move ", StringComparison.Ordinal) && operation.Contains(" -> " + KeyFileSamples.Root + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? KeyFileErrorKind.Locked
            : null;

    private static async Task ApproveAsync(CertificatesHarness h, int requestId)
    {
        var plan = await h.CaDatabase.PlanAsync(
            new CaActionRequest(KeyFileSamples.IssuingCa, ChangeAction.ApproveCertificateRequest, [new CaRow(requestId, CaRowDisposition.Pending)])
            {
                Title = "Zatwierdzenie",
            },
            Ct);
        await h.Coordinator.ExecutePlanAsync(plan, plan.Title, h.B2.Sessions.Current!, null, Ct);
    }

    /// <summary>An earlier certificate of <paramref name="person"/>: its .sig and .pfx in the folder and its record on the CA.</summary>
    private static async Task<FakeCaRecord> EarlierCertificateAsync(CertificatesHarness h, KeyFilePerson person)
    {
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(person, 0x6A01);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            h.Files.AddFile(CertificatesHarness.KeyFile(person, ".sig"), SigContainer.Write(certificate, key.Pkcs8, password, forcePasswordChange: false));
        }

        h.Files.AddFile(CertificatesHarness.KeyFile(person, ".pfx"), [1, 2, 3]);
        var snapshot = await h.Snapshot.GetAsync(false, null, Ct);
        var template = snapshot.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        return h.IssuingCa.AddIssued(certificate, person.RequesterName, template.Oid, PkiSamples.Now.AddDays(-40));
    }

    [Fact]
    public async Task TheSelection_GoesThroughEveryStep_AndTheResultsShowMaskedPasswords()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;

        await page.ActivateAsync(For(h.Sample.Lucja, h.Sample.Jan));
        Assert.True(page.HasLoaded);
        Assert.Equal(IssueStep.People, page.Step);
        Assert.Equal([h.Sample.Lucja, h.Sample.Jan], page.People.Select(p => p.DistinguishedName));
        Assert.Equal("Osoby: 2", page.PeopleText);
        Assert.False(page.CanTypePassword);

        await ToPreviewAsync(page);
        Assert.Equal(2, page.PlanPeople.Count);
        Assert.All(page.PlanPeople, p => Assert.False(p.HasErrors));
        Assert.Equal("Wystaw (2)", page.RunText);
        Assert.Contains("certreq", page.PowerShellScript, StringComparison.OrdinalIgnoreCase);
        page.CopyScriptCommand.Execute(null);
        Assert.False(h.B2.Clipboard.IsSecret);

        await page.RunCommand.ExecuteAsync(null);

        Assert.Equal(IssueStep.Results, page.Step);
        Assert.Equal(2, page.Results.Count);
        Assert.All(page.Results, r =>
        {
            Assert.Equal(IssuanceStatus.Issued, r.Status);
            Assert.Equal(KeyFilePassword.Mask, r.PasswordText);
            Assert.True(r.CanUsePassword);
            Assert.NotEmpty(r.SerialText);
            Assert.NotEmpty(r.RequestIdText);
            Assert.Contains(".pfx", r.FilesText, StringComparison.Ordinal);
            Assert.Contains(".sig", r.FilesText, StringComparison.Ordinal);
        });
        Assert.Equal("Wystawione: 2; oczekujące: 0; niewystawione: 0", page.ResultsSummary);
        Assert.True(h.Session.HasUnhandedPasswords);

        var lucja = page.Results[0];
        var password = h.Session.Outcomes[0].Password!.Reveal();
        lucja.ShowPasswordCommand.Execute(null);
        Assert.True(lucja.IsPasswordVisible);
        Assert.Equal(password, lucja.PasswordText);
        lucja.ShowPasswordCommand.Execute(null);
        Assert.Equal(KeyFilePassword.Mask, lucja.PasswordText);

        page.Results[1].CopyPasswordCommand.Execute(null);
        Assert.True(h.B2.Clipboard.IsSecret);
        Assert.Equal(h.Session.Outcomes[1].Password!.Reveal(), h.B2.Clipboard.Text);
        Assert.False(h.Session.HasUnhandedPasswords);

        // Nothing of a password is in a row's text form, and the audit names no password either.
        Assert.DoesNotContain(password, lucja.ToString(), StringComparison.Ordinal);
        Assert.All(h.B2.AuditLog.Entries, e => Assert.DoesNotContain(password, e.ToString(), StringComparison.Ordinal));

        lucja.ShowFolderCommand.Execute(null);
        Assert.Equal([lucja.FilePath!], h.CertificateDialogs.ShownInFolder);

        page.ClearPasswordsCommand.Execute(null);
        Assert.All(page.Results, r => Assert.False(r.CanUsePassword));
        Assert.All(page.Results, r => Assert.Equal("wyczyszczone", r.PasswordText));
    }

    [Fact]
    public async Task ThePeople_ComeFromGroupsAndAddresses_OnceEach_AndAnAmbiguousAddressIsChosen()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.B2.Session.SetValues(h.Sample.Lucja, "proxyAddresses", "SMTP:wspolny@contoso.test");
        h.B2.Session.SetValues(h.Sample.Jan, "proxyAddresses", "SMTP:wspolny@contoso.test");
        await page.ActivateAsync(null);
        Assert.Equal(IssueStep.People, page.Step);
        Assert.Empty(page.People);
        Assert.False(page.NextCommand.CanExecute(null));

        h.B2.Dialogs.PickedObjects.Enqueue([h.Sample.StaffGroup, h.Sample.Lucja]);
        await page.AddObjectsCommand.ExecuteAsync(null);
        Assert.Equal(3, page.People.Count);
        Assert.Contains("konto wyłączone", page.People.Single(p => p.DistinguishedName == h.Sample.Disabled).Notes, StringComparison.Ordinal);

        page.ClearPeopleCommand.Execute(null);
        Assert.Empty(page.People);

        page.AddressText = "Jan de la Cruz <jan.delacruz@contoso.test>; nikt@contoso.test\nwspolny@contoso.test, nie-adres@";
        await page.AddAddressesCommand.ExecuteAsync(null);

        Assert.Equal(h.Sample.Jan, Assert.Single(page.People).DistinguishedName);
        Assert.Empty(page.AddressText);
        Assert.Equal(["nikt@contoso.test", "wspolny@contoso.test", "nie-adres@"], page.AddressProblems.Select(p => p.Address));
        var ambiguous = page.AddressProblems.Single(p => p.Address == "wspolny@contoso.test");
        Assert.True(ambiguous.HasMatches);
        Assert.Equal(2, ambiguous.Matches.Count);

        page.ChooseMatchCommand.Execute(ambiguous.Matches.Single(m => m.Person.DistinguishedName == h.Sample.Lucja));
        page.ChooseMatchCommand.Execute(null);
        Assert.Equal([h.Sample.Jan, h.Sample.Lucja], page.People.Select(p => p.DistinguishedName));
        Assert.Equal(2, page.AddressProblems.Count);
        page.DismissProblemCommand.Execute(page.AddressProblems[0]);
        page.RemovePersonCommand.Execute(page.People[1]);
        Assert.Single(page.People);
        Assert.Single(page.AddressProblems);
    }

    [Fact]
    public void Addresses_AreSplitFromLinesListsAndMailNames()
    {
        Assert.Equal(
            ["a@contoso.test", "b@contoso.test", "c@contoso.test", "d@contoso.test"],
            CertificatesIssuePageViewModel.SplitAddresses("Łukasz Żółć <a@contoso.test>;b@contoso.test, c@contoso.test\r\n  d@contoso.test  "));
        Assert.Empty(CertificatesIssuePageViewModel.SplitAddresses("  \r\n ; "));
    }

    [Fact]
    public async Task ATypedPassword_IsForOnePerson_CheckedAndNeverShown()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja));
        await page.NextCommand.ExecuteAsync(null);
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        await page.NextCommand.ExecuteAsync(null);
        page.SelectedAgent ??= page.Agents.First(a => a.IsUsable);
        await page.NextCommand.ExecuteAsync(null);
        Assert.True(page.CanTypePassword);
        page.UseTypedPassword = true;

        var first = new TestPasswordInput("zbyt-krotkie");
        var second = new TestPasswordInput("inne-haslo-1234");
        page.PasswordInput = first;
        page.RepeatPasswordInput = second;
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Files, page.Step);
        Assert.Equal("Hasła różnią się od siebie.", page.PasswordProblem);

        first.Password = second.Password = "krotkie";
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal("Hasło jest krótsze niż 12 znaków.", page.PasswordProblem);

        const string Typed = "Haslo-Wpisane-2026";
        first.Password = second.Password = Typed;
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Preview, page.Step);
        Assert.True(first.Cleared);
        Assert.True(second.Cleared);
        Assert.DoesNotContain(Typed, page.PowerShellScript, StringComparison.Ordinal);

        await page.RunCommand.ExecuteAsync(null);

        var row = Assert.Single(page.Results);
        Assert.Equal(IssuanceStatus.Issued, row.Status);
        Assert.True(row.IsTypedPassword);
        Assert.False(row.CanUsePassword);
        Assert.Equal("wpisane hasło", row.PasswordText);
        Assert.False(h.Session.HasUnhandedPasswords);
        using var pfx = await h.Writer.ReadPfxAsync(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx"), KeyFilePassword.FromTyped(Typed), Ct);
        Assert.Equal(PfxReadStatus.Ok, pfx.Status);
    }

    [Fact]
    public async Task APendingRequest_IsRetrievedFromItsRow_OnceApproved()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.IssuingCa.TemplateDispositions[KeyFileTemplates.Signing] = CaSubmitDisposition.UnderSubmission;

        await RunAsync(page, h.Sample.Lucja);

        var row = Assert.Single(page.Results);
        Assert.Equal(IssuanceStatus.Pending, row.Status);
        Assert.True(row.CanRetrieve);
        Assert.False(row.CanRevokeNew);
        Assert.Equal("Wystawione: 0; oczekujące: 1; niewystawione: 0", page.ResultsSummary);

        await row.RetrieveCommand.ExecuteAsync(null);
        Assert.Equal(IssuanceStatus.Pending, row.Status);
        Assert.Contains("nadal czeka", page.Status.Current.Message, StringComparison.Ordinal);

        var requestId = Assert.Single(h.Session.Pending).RequestId;
        Assert.Equal(requestId.ToString(CultureInfo.InvariantCulture), row.RequestIdText);
        await ApproveAsync(h, requestId);
        await row.RetrieveCommand.ExecuteAsync(null);

        Assert.Equal(IssuanceStatus.Issued, row.Status);
        Assert.False(row.CanRetrieve);
        Assert.True(row.CanUsePassword);
        Assert.Contains(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx"), h.Files.Files);
        Assert.Equal("Wystawione: 1; oczekujące: 0; niewystawione: 0", page.ResultsSummary);
    }

    [Fact]
    public async Task AnIssuedCertificateThatDidNotComeBack_SaysSoAsItsState()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);

        h.Session.Add(IssuanceSamples.Pending(KeyFileSamples.Lucja, 17, issuedNotRetrieved: true));

        var row = Assert.Single(page.Results);
        Assert.Equal(IssuanceStatus.Pending, row.Status);
        Assert.Equal("Wystawiony – nie odebrano", row.StatusText);
        Assert.Empty(row.Message);
        Assert.True(row.CanRetrieve);
        Assert.False(row.CanCheckInCa);
    }

    [Fact]
    public async Task ASubmitWithoutAnAnswer_IsCheckedInTheCaDatabaseByRequesterAndTime()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);

        h.Session.Add(new IssuanceOutcome(IssuanceStatus.Failed)
        {
            Issuance = IssuanceSamples.Issuance(KeyFileSamples.Lucja),
            Error = CaErrorKind.Timeout,
            MayHaveIssued = true,
            SubmittedAt = PkiSamples.Now.AddMinutes(-1),
        });

        var row = Assert.Single(page.Results);
        Assert.True(row.CanCheckInCa);
        Assert.False(row.CanRetrieve);
        row.CheckInCaCommand.Execute(null);
        var request = Assert.Single(navigated);
        Assert.Equal(PkiPageKind.CaDatabase, request.Kind);
        Assert.Null(request.RequestId);
        Assert.Equal(KeyFileSamples.Lucja.RequesterName, request.RequesterName);
        Assert.Equal(PkiSamples.Now.AddMinutes(-1), request.SubmittedFrom);
    }

    [Fact]
    public async Task ARunWhoseSubmitGotNoAnswer_DoesNotSayThatNothingWasChanged()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja));
        await ToPreviewAsync(page);
        h.IssuingCa.FailNext = CaErrorKind.Timeout;

        await page.RunCommand.ExecuteAsync(null);

        Assert.True(Assert.Single(h.Session.Outcomes).MayHaveIssued);
        Assert.Equal(PageStatusKind.Attention, page.Status.Current.Kind);
        Assert.Contains("urząd certyfikacji wystawił certyfikat albo mógł go wystawić", page.Status.Current.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("niczego nie zmieniono", page.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeniedRequest_SaysSo_AndOffersNothingToRetrieve()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.IssuingCa.TemplateDispositions[KeyFileTemplates.Signing] = CaSubmitDisposition.Denied;

        await RunAsync(page, h.Sample.Lucja);

        var row = Assert.Single(page.Results);
        Assert.Equal(IssuanceStatus.Denied, row.Status);
        Assert.NotEmpty(row.Message);
        Assert.False(row.HasPassword);
        Assert.False(row.CanRetrieve);
        Assert.False(row.CanRevokeNew);
        Assert.DoesNotContain(h.Files.Files, f => f.EndsWith(".pfx", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FilesNotWritten_AreWrittenBelowAnotherFolder()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        LockTheSampleRoot(h);

        await RunAsync(page, h.Sample.Lucja);

        var row = Assert.Single(page.Results);
        Assert.Equal(IssuanceStatus.FilesNotWritten, row.Status);
        Assert.True(row.CanWriteAgain);
        Assert.True(row.CanRevokeNew);
        Assert.Equal("Wystawione: 0; oczekujące: 0; niewystawione: 0; wystawione bez plików kluczy: 1", page.ResultsSummary);

        // The CA issued: the line does not say that nothing was changed.
        Assert.Equal(PageStatusKind.Attention, page.Status.Current.Kind);
        Assert.Contains("urząd certyfikacji wystawił certyfikat albo mógł go wystawić", page.Status.Current.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("niczego nie zmieniono", page.Status.Current.Message, StringComparison.Ordinal);
        row.RevokeNewCommand.Execute(null);
        var revoke = Assert.Single(navigated);
        Assert.Equal(PkiPageKind.CaDatabase, revoke.Kind);
        Assert.Equal(row.SerialText, revoke.SerialNumber);
        Assert.NotNull(revoke.Revoke);

        // The picker is cancelled once: nothing happens.
        await row.WriteAgainCommand.ExecuteAsync(null);
        Assert.Equal(IssuanceStatus.FilesNotWritten, row.Status);

        var other = Path.Combine(Path.GetTempPath(), "admng-keyfiles-inne");
        h.CertificateDialogs.Folders.Enqueue(other);
        await row.WriteAgainCommand.ExecuteAsync(null);

        Assert.Equal(IssuanceStatus.Issued, row.Status);
        Assert.False(row.CanWriteAgain);
        Assert.False(h.Session.HoldsKeys);
        Assert.Contains(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx", other), h.Files.Files);
    }

    [Fact]
    public async Task FilesNotWritten_CanBeGivenUpAfterAQuestion()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        LockTheSampleRoot(h);
        await RunAsync(page, h.Sample.Lucja);
        var row = Assert.Single(page.Results);
        Assert.True(h.Session.NeedsCloseConfirmation);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);
        await row.GiveUpCommand.ExecuteAsync(null);
        Assert.True(h.Session.HoldsKeys);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        await row.GiveUpCommand.ExecuteAsync(null);

        Assert.False(h.Session.HoldsKeys);
        Assert.False(row.CanWriteAgain);
        Assert.Equal("Klucz usunięto z pamięci, więc certyfikatu nie da się użyć. Odwołaj go i wystaw ponownie.", row.Message);
    }

    [Fact]
    public async Task AReissue_KeepsTheEarlierFiles_AsksForTheNumber_AndRevokesThePreviousCertificate()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var previous = await EarlierCertificateAsync(h, KeyFileSamples.Lucja);

        await page.ActivateAsync(For(h.Sample.Lucja));
        await ToPreviewAsync(page);
        var person = Assert.Single(page.PlanPeople);
        Assert.True(person.CanRevokePrevious);
        Assert.True(person.RevokePrevious);
        Assert.False(person.HasErrors);

        // The revocation needs the number typed: no answer, nothing happens.
        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(false);
        await page.RunCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Preview, page.Step);
        Assert.Empty(h.Session.Outcomes);

        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await page.RunCommand.ExecuteAsync(null);

        var row = Assert.Single(page.Results);
        Assert.Equal(IssuanceStatus.Issued, row.Status);
        Assert.Contains("zachowane wcześniejsze pliki: 2", row.FilesText, StringComparison.Ordinal);
        Assert.Equal(CaRevocationReason.Superseded, previous.RevokedReason);
        Assert.False(row.CanRevokePrevious);
    }

    [Fact]
    public async Task AnUntickedRevocation_KeepsThePreviousCertificate()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var previous = await EarlierCertificateAsync(h, KeyFileSamples.Lucja);
        await page.ActivateAsync(For(h.Sample.Lucja));
        await ToPreviewAsync(page);

        Assert.Single(page.PlanPeople).RevokePrevious = false;
        await B2Harness.WaitUntilAsync(() => !page.IsPlanning && page.PlanPeople.Count == 1 && !page.PlanPeople[0].RevokePrevious);
        Assert.True(page.PlanPeople[0].CanRevokePrevious);
        await page.RunCommand.ExecuteAsync(null);

        Assert.Equal(CaRowDisposition.Issued, previous.Disposition);
        Assert.False(Assert.Single(page.Results).CanRevokePrevious);
    }

    [Fact]
    public async Task AfterOdbierz_TheRevocationOfThePreviousCertificateIsOfferedInItsPreview()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var previous = await EarlierCertificateAsync(h, KeyFileSamples.Lucja);
        h.IssuingCa.TemplateDispositions[KeyFileTemplates.Signing] = CaSubmitDisposition.UnderSubmission;
        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await RunAsync(page, h.Sample.Lucja);
        var row = Assert.Single(page.Results);
        Assert.Equal(IssuanceStatus.Pending, row.Status);
        await ApproveAsync(h, Assert.Single(h.Session.Pending).RequestId);

        // The preview is closed without running: the revocation stays owed and the row says so.
        await row.RetrieveCommand.ExecuteAsync(null);
        Assert.Equal(IssuanceStatus.Issued, row.Status);
        Assert.Equal(["Odwołanie poprzedniego certyfikatu"], h.CertificateDialogs.Previews);
        Assert.True(row.CanRevokePrevious);
        Assert.Equal("Poprzedni certyfikat tej osoby czeka jeszcze na odwołanie.", row.Message);
        Assert.Equal(CaRowDisposition.Issued, previous.Disposition);

        // The revocation cannot be undone: the number is typed before it is sent.
        h.CertificateDialogs.Preview = preview => preview.ExecuteCommand.ExecuteAsync(null);
        await row.RevokePreviousCommand.ExecuteAsync(null);
        Assert.Equal(CaRowDisposition.Issued, previous.Disposition);
        Assert.True(row.CanRevokePrevious);

        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await row.RevokePreviousCommand.ExecuteAsync(null);

        Assert.Equal(CaRevocationReason.Superseded, previous.RevokedReason);
        Assert.False(row.CanRevokePrevious);
        Assert.Empty(row.Message);
    }

    [Fact]
    public async Task Stop_FinishesThePersonInProgress_AndStartsNoOther()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja, h.Sample.Jan));
        await ToPreviewAsync(page);
        h.IssuingCa.HoldNextSubmit = true;

        var run = page.RunCommand.ExecuteAsync(null);
        await h.IssuingCa.Held.Task.WaitAsync(Ct);
        Assert.True(page.IsRunning);
        Assert.False(page.BackCommand.CanExecute(null));
        Assert.True(page.StopCommand.CanExecute(null));
        page.StopCommand.Execute(null);
        h.IssuingCa.ReleaseHeldSubmit();
        await run;

        Assert.False(page.IsRunning);
        Assert.Equal(IssueStep.Results, page.Step);
        Assert.Single(page.Results);
        Assert.Single(h.Ca.Calls, c => c.Operation == "Submit");
        Assert.Equal("Osoby z podglądu, dla których nie wystawiono: 1.", page.SkippedText);
    }

    [Fact]
    public async Task ManyPeople_AskForTheNumber_AndAnExcludedPersonIsNotRun()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await h.B2.Settings.UpdateAsync(s => s.ConfirmationThreshold = 1, Ct);
        await page.ActivateAsync(For(h.Sample.Lucja, h.Sample.Jan));
        await ToPreviewAsync(page);

        page.PlanPeople[1].IsIncluded = false;
        Assert.Equal("Wystaw (1)", page.RunText);
        page.PlanPeople[1].IsIncluded = true;
        Assert.Equal("Wystaw (2)", page.RunText);

        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await page.RunCommand.ExecuteAsync(null);
        Assert.Equal(2, page.Results.Count);
    }

    [Fact]
    public async Task TheQrCode_IsBuiltForAShownPasswordAndATypedNumber_AndForgotten()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await RunAsync(page, h.Sample.Lucja);
        var row = Assert.Single(page.Results);
        Assert.False(row.CanShowSms);
        row.ShowSmsCommand.Execute(null);
        Assert.Null(page.SmsRow);

        row.ShowPasswordCommand.Execute(null);
        Assert.True(row.CanShowSms);
        row.ShowSmsCommand.Execute(null);
        Assert.Same(row, page.SmsRow);
        Assert.Null(page.SmsPayload);

        page.SmsNumber = "abc";
        Assert.Equal("Podaj numer telefonu: cyfry, ewentualnie ze znakiem + na początku.", page.SmsNumberProblem);
        Assert.Null(page.SmsPayload);

        page.SmsNumber = "+48 600 100 200";
        Assert.Empty(page.SmsNumberProblem);
        var password = h.Session.Outcomes[0].Password!.Reveal();
        Assert.Equal("SMSTO:+48600100200:Haslo do pliku z Twoim certyfikatem podpisu: " + password, page.SmsPayload);

        // Hiding the password closes the panel and forgets the number.
        row.ShowPasswordCommand.Execute(null);
        Assert.Null(page.SmsRow);
        Assert.Null(page.SmsPayload);
        Assert.Empty(page.SmsNumber);
    }

    [Fact]
    public async Task TheSmsText_OfTheLongestPassword_FitsOneMessage_InBothLanguages()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var longest = new string('%', KeyFilePassword.MaximumLength);
        foreach (var culture in new[] { CultureInfo.GetCultureInfo("pl-PL"), English })
        {
            h.B2.Localizer.SetCulture(culture);
            var text = h.B2.Localizer.Format(L.CertificatesIssue.SmsText, longest);
            Assert.True(SmsQrPayload.Gsm7Length(text) is { } length && length <= SmsQrPayload.MaxSingleSegmentLength, text);
        }
    }

    [Fact]
    public async Task TheReport_NamesEveryRow_AndHasNoPasswords()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        Assert.False(page.SaveReportCommand.CanExecute(null));
        await RunAsync(page, h.Sample.Lucja, h.Sample.Jan);
        var path = Path.Combine(Path.GetTempPath(), $"admng-raport-{Guid.NewGuid():N}.csv");
        try
        {
            h.B2.Files.NextSavePath = path;
            await page.SaveReportCommand.ExecuteAsync(null);

            var report = await File.ReadAllTextAsync(path, Ct);
            Assert.StartsWith("AdMng-certificates-", h.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
            Assert.EndsWith(".csv", h.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
            Assert.Contains("Łucja Żółć-Nowak", report, StringComparison.Ordinal);
            Assert.Contains(page.Results[1].SerialText, report, StringComparison.Ordinal);
            Assert.All(h.Session.Outcomes, o => Assert.DoesNotContain(o.Password!.Reveal(), report, StringComparison.Ordinal));
            Assert.DoesNotContain(KeyFilePassword.Mask, report, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task IssueMore_KeepsTheOptions_AndTheResultsStayInTheConnection()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await RunAsync(page, h.Sample.Lucja);

        page.NewIssuanceCommand.Execute(null);

        Assert.Equal(IssueStep.People, page.Step);
        Assert.Empty(page.People);
        Assert.Empty(page.PlanPeople);
        Assert.Equal(KeyFileSamples.Root, page.RootFolder);
        Assert.True(page.HasResults);
        Assert.True(page.ShowResultsCommand.CanExecute(null));
        page.ShowResultsCommand.Execute(null);
        Assert.Equal(IssueStep.Results, page.Step);

        // A window opened again shows what the connection issued.
        using var again = new CertificatesIssuePageViewModel(h.WindowServices());
        await again.ActivateAsync(null);
        Assert.Equal(IssueStep.Results, again.Step);
        Assert.Single(again.Results);
        Assert.Equal(KeyFilePassword.Mask, again.Results[0].PasswordText);
    }

    [Fact]
    public async Task ADisabledAccount_StartsUnticked_AndOnlyTickedPeopleArePlanned()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja, h.Sample.Disabled));

        var disabled = page.People.Single(p => p.DistinguishedName == h.Sample.Disabled);
        Assert.False(disabled.IsIncluded);
        Assert.True(page.People.Single(p => p.DistinguishedName == h.Sample.Lucja).IsIncluded);
        Assert.Equal("Osoby: 2; zaznaczone: 1", page.PeopleText);
        Assert.True(page.CanTypePassword);

        await ToPreviewAsync(page);
        Assert.Equal(h.Sample.Lucja, Assert.Single(page.PlanPeople).DistinguishedName);

        // Ticked, the account goes into the plan with its warning.
        page.BackCommand.Execute(null);
        page.BackCommand.Execute(null);
        page.BackCommand.Execute(null);
        page.BackCommand.Execute(null);
        Assert.Equal(IssueStep.People, page.Step);
        disabled.IsIncluded = true;
        Assert.Equal("Osoby: 2", page.PeopleText);
        Assert.False(page.CanTypePassword);
        await ToPreviewAsync(page);
        Assert.Equal(2, page.PlanPeople.Count);
        Assert.True(page.PlanPeople.Single(p => p.DistinguishedName == h.Sample.Disabled).HasWarnings);

        // Nobody ticked: there is nothing to go on with.
        page.BackCommand.Execute(null);
        page.BackCommand.Execute(null);
        page.BackCommand.Execute(null);
        page.BackCommand.Execute(null);
        foreach (var person in page.People)
        {
            person.IsIncluded = false;
        }

        Assert.False(page.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheTemplateStep_ShowsWhatTheTemplateAsksFor_AndTheAuthoritysHealth()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja));
        await page.NextCommand.ExecuteAsync(null);

        page.SelectedTemplate = page.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);

        Assert.StartsWith("Ważność: ", page.SelectedTemplate.DetailText, StringComparison.Ordinal);
        Assert.Contains("; klucz: ", page.SelectedTemplate.DetailText, StringComparison.Ordinal);
        var authority = Assert.Single(page.Authorities);
        Assert.Same(authority, page.SelectedAuthority);
        Assert.NotEmpty(authority.HealthText);
        Assert.NotEmpty(authority.Name);

        h.B2.Localizer.SetCulture(English);
        Assert.StartsWith("Validity: ", page.SelectedTemplate!.DetailText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheHistoryOfAPerson_OpensTheirRequestsOnTheCaDatabasePage()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja));

        page.ShowHistoryCommand.Execute(page.People[0]);
        var history = navigated[^1];
        Assert.Equal(PkiPageKind.CaDatabase, history.Kind);
        Assert.Equal(KeyFileSamples.Lucja.RequesterName, history.RequesterName);

        await ToPreviewAsync(page);
        page.ShowHistoryCommand.Execute(page.PlanPeople[0]);
        Assert.Equal(h.Pki.Sample.IssuingCa, navigated[^1].CaDn);

        await page.RunCommand.ExecuteAsync(null);
        page.ShowHistoryCommand.Execute(page.Results[0]);
        Assert.Equal(KeyFileSamples.Lucja.RequesterName, navigated[^1].RequesterName);
        Assert.Equal(3, navigated.Count);

        // Without a row nothing happens.
        page.ShowHistoryCommand.Execute(null);
        Assert.Equal(3, navigated.Count);
    }

    [Fact]
    public async Task AHistoryThatNamesNoCa_ReadsTheCaOfSigningCertificates()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await RunAsync(page, h.Sample.Lucja);
        using var database = new CertificatesCaDatabasePageViewModel(h.WindowServices());

        await database.ActivateAsync(new PkiPageRequest(PkiPageKind.CaDatabase) { RequesterName = KeyFileSamples.Lucja.RequesterName });

        // Not the root CA that the picker lists first: the one that publishes signing templates.
        Assert.Equal(KeyFileSamples.IssuingCa, database.SelectedAuthority!.Ca);
        Assert.Single(database.Rows);
    }

    [Fact]
    public async Task ADenialOnTheCaDatabasePage_GivesUpTheHeldKey_AndTheRowSaysSo()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.IssuingCa.TemplateDispositions[KeyFileTemplates.Signing] = CaSubmitDisposition.UnderSubmission;
        await RunAsync(page, h.Sample.Lucja);
        var pending = Assert.Single(h.Session.Pending);
        using var database = new CertificatesCaDatabasePageViewModel(h.WindowServices());
        await database.ActivateAsync(new PkiPageRequest(PkiPageKind.CaDatabase) { CaDn = h.Pki.Sample.IssuingCa, RequestId = pending.RequestId });
        Assert.NotNull(database.SelectedRow);
        h.CertificateDialogs.Preview = preview => preview.ExecuteCommand.ExecuteAsync(null);

        await database.DenyCommand.ExecuteAsync(null);

        Assert.Empty(h.Session.Pending);
        Assert.False(h.Session.HoldsKeys);
        Assert.True(pending.Key.IsDisposed);
        var row = Assert.Single(page.Results);
        Assert.False(row.CanRetrieve);
        Assert.Equal("Odrzucone lub porzucone", row.StatusText);
    }

    [Fact]
    public async Task TheCloseReminder_AsksWhilePasswordsWereNotShownOrCopied()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await RunAsync(page, h.Sample.Lucja);
        Assert.True(h.Session.NeedsCloseConfirmation);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await h.Session.ConfirmCloseAsync(IssuanceCloseReason.CloseCertificatesWindow));
        Assert.Single(page.Results);

        Assert.Single(page.Results).CopyPasswordCommand.Execute(null);
        Assert.False(h.Session.NeedsCloseConfirmation);
        Assert.True(await h.Session.ConfirmCloseAsync(IssuanceCloseReason.CloseCertificatesWindow));
    }

    [Fact]
    public async Task ADisconnect_ClearsTheRows_ThePasswordsAndTheQrCode()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await RunAsync(page, h.Sample.Lucja);
        var row = Assert.Single(page.Results);
        var password = h.Session.Outcomes[0].Password!;
        row.ShowPasswordCommand.Execute(null);
        row.ShowSmsCommand.Execute(null);
        page.SmsNumber = "600100200";
        Assert.NotNull(page.SmsPayload);

        await h.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => page.Step == IssueStep.People);

        Assert.True(password.IsCleared);
        Assert.Empty(page.Results);
        Assert.Empty(page.People);
        Assert.Null(page.SmsRow);
        Assert.Null(page.SmsPayload);
        Assert.Empty(page.SmsNumber);
    }

    [Fact]
    public async Task ASwitchOfTheLanguage_RebuildsTheTexts()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja));
        await ToPreviewAsync(page);

        h.B2.Localizer.SetCulture(English);

        Assert.Equal("Issue (1)", page.RunText);
        Assert.Equal("People: 1", page.PeopleText);
        Assert.Equal("Preview", page.Steps.Single(s => s.Step == IssueStep.Preview).Title);
        Assert.NotEmpty(page.PlanPeople);
        await page.RunCommand.ExecuteAsync(null);

        Assert.Equal("Issued: 1; pending: 0; not issued: 0", page.ResultsSummary);
        h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal("Wystawione: 1; oczekujące: 0; niewystawione: 0", page.ResultsSummary);
        Assert.Equal("Wystawiony", Assert.Single(page.Results).StatusText);
    }

    /// <summary>
    /// Enrollment-agent restrictions that allow the operator everyone: every plan then reads the person's account, where a test
    /// holds or fails a replan.
    /// </summary>
    private static async Task RestrictToTheOperatorAsync(CertificatesHarness h)
    {
        var account = await h.Lookups.GetOperatorAsync(h.B2.Sessions.Current!, Ct);
        h.IssuingCa.Restrictions = new CaAgentRestrictions(CaAgentRestrictionState.Entries)
        {
            Entries = [new CaAgentRestriction(account.Sids.First(), Allow: true, Template: null, TargetSids: [])],
        };
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AStoppedOrFailedReplan_OffersNoRun_UntilThePreviewMatchesTheBoxes(bool ownerTick, bool stop)
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await RestrictToTheOperatorAsync(h);

        // The owner box: a folder with only a .pfx. The revocation box: an earlier certificate.
        var dn = ownerTick ? h.Sample.Jan : h.Sample.Lucja;
        FakeCaRecord? previous = null;
        if (ownerTick)
        {
            h.Files.AddFile(CertificatesHarness.KeyFile(KeyFileSamples.Jan, ".pfx"), [1]);
        }
        else
        {
            previous = await EarlierCertificateAsync(h, KeyFileSamples.Lucja);
        }

        await page.ActivateAsync(For(dn));
        await ToPreviewAsync(page);
        if (ownerTick)
        {
            Assert.Single(page.PlanPeople).IsOwnerConfirmed = true;
            await B2Harness.WaitUntilAsync(() => !page.IsPlanning);
        }

        var shown = Assert.Single(page.PlanPeople);
        Assert.False(shown.HasErrors);
        Assert.False(page.IsPlanStale);
        Assert.True(page.RunCommand.CanExecute(null));

        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.B2.Session.BeforeOperationAsync = async operation =>
        {
            if (operation.Kind == FakeOperationKind.Get && string.Equals(operation.DistinguishedName, dn, StringComparison.OrdinalIgnoreCase))
            {
                held.TrySetResult();
                await release.Task;
                if (!stop)
                {
                    throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "81: Server Down");
                }
            }
        };
        if (ownerTick)
        {
            shown.IsOwnerConfirmed = false;
        }
        else
        {
            shown.RevokePrevious = false;
        }

        await held.Task.WaitAsync(Ct);
        Assert.True(page.IsPlanStale);
        Assert.False(page.RunCommand.CanExecute(null));
        if (stop)
        {
            page.Status.Operation!.Cancel();
        }

        release.SetResult();
        await B2Harness.WaitUntilAsync(() => !page.IsPlanning);

        // The box stays as the operator left it, and nothing of the old plan is offered.
        var row = Assert.Single(page.PlanPeople);
        Assert.False(ownerTick ? row.IsOwnerConfirmed : row.RevokePrevious);
        Assert.True(page.IsPlanStale);
        Assert.False(page.RunCommand.CanExecute(null));
        Assert.Empty(page.PowerShellScript);
        Assert.Equal("Podgląd nie odpowiada zaznaczeniom: nic nie zostanie wykonane, dopóki nie przygotujesz go ponownie.", page.PreviewSummary);
        Assert.Equal(stop ? PageStatusKind.Attention : PageStatusKind.Error, page.Status.Current.Kind);
        Assert.Equal("Przygotuj podgląd ponownie", page.Status.Current.Action!.Label);
        await page.RunCommand.ExecuteAsync(null);
        Assert.DoesNotContain(h.Ca.Calls, c => c.Operation == "Submit");

        h.B2.Localizer.SetCulture(English);
        Assert.False(ownerTick ? Assert.Single(page.PlanPeople).IsOwnerConfirmed : Assert.Single(page.PlanPeople).RevokePrevious);
        Assert.True(ownerTick || Assert.Single(page.PlanPeople).CanRevokePrevious);
        h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        // Made again, the plan matches the boxes.
        h.B2.Session.BeforeOperationAsync = null;
        Assert.True(page.ReplanCommand.CanExecute(null));
        await page.ReplanCommand.ExecuteAsync(null);
        Assert.False(page.IsPlanStale);
        Assert.False(page.ReplanCommand.CanExecute(null));
        if (ownerTick)
        {
            Assert.True(Assert.Single(page.PlanPeople).HasErrors);
            Assert.False(page.RunCommand.CanExecute(null));
        }
        else
        {
            Assert.True(page.RunCommand.CanExecute(null));
            await page.RunCommand.ExecuteAsync(null);
            Assert.Equal(CaRowDisposition.Issued, previous!.Disposition);
            Assert.Contains(h.Ca.Calls, c => c.Operation == "Submit");
            Assert.DoesNotContain(h.Ca.Calls, c => c.Operation == "Revoke");
        }
    }

    [Theory]
    [InlineData(CloseAnswer.StopAndClose, 1)]
    [InlineData(CloseAnswer.CloseAndContinue, 2)]
    public async Task ClosingTheWindowDuringARun_DoesNotWaitForIt_AndStopIssuesNoFurtherPerson(CloseAnswer answer, int issued)
    {
        using var h = await CertificatesHarness.CreateAsync();
        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root, Ct);
        using var window = h.WindowServices().CreateWindow(new PkiPageRequest(PkiPageKind.Issue) { People = [h.Sample.Lucja, h.Sample.Jan] });
        await window.InitializeAsync();
        var page = Assert.IsType<CertificatesIssuePageViewModel>(window.CurrentPage);
        await ToPreviewAsync(page);
        h.IssuingCa.HoldNextSubmit = true;
        var run = page.RunCommand.ExecuteAsync(null);
        await h.IssuingCa.Held.Task.WaitAsync(Ct);

        h.B2.Dialogs.CloseAnswers.Enqueue(answer);
        var closing = window.CanCloseAsync();
        if (answer == CloseAnswer.CloseAndContinue)
        {
            // The submit is still held: a close that waited for the run would not be over before the session's own limit.
            Assert.True(await closing.WaitAsync(IssuanceSession.RunHandOverWait - TimeSpan.FromSeconds(2), Ct));
        }
        else
        {
            // Stop is asked for before anything waits for the run.
            await B2Harness.WaitUntilAsync(() => h.B2.Activities.Activities[0].IsCancelling);
            Assert.False(closing.IsCompleted);
        }

        h.IssuingCa.ReleaseHeldSubmit();
        await run;
        Assert.True(await closing.WaitAsync(TimeSpan.FromSeconds(30), Ct));

        Assert.Equal(issued, h.Ca.Calls.Count(c => c.Operation == "Submit"));
        Assert.Equal(issued, h.Session.Outcomes.Count);
    }

    [Theory]
    [InlineData(CloseAnswer.StopAndClose, 1)]
    [InlineData(CloseAnswer.CloseAndContinue, 2)]
    public async Task ClosingTheWindowDuringARun_WithAnEarlierUnshownPassword_AsksNoReminderBeforeItActs(CloseAnswer answer, int submitted)
    {
        using var h = await CertificatesHarness.CreateAsync();
        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root, Ct);
        using var window = h.WindowServices().CreateWindow(new PkiPageRequest(PkiPageKind.Issue) { People = [h.Sample.Lucja] });
        await window.InitializeAsync();
        var page = Assert.IsType<CertificatesIssuePageViewModel>(window.CurrentPage);
        await ToPreviewAsync(page);
        await page.RunCommand.ExecuteAsync(null);
        Assert.True(h.Session.HasUnhandedPasswords);

        page.NewIssuanceCommand.Execute(null);
        await page.ActivateAsync(For(h.Sample.Jan, h.Sample.Lucja));
        await ToPreviewAsync(page);
        var before = h.Ca.Calls.Count(c => c.Operation == "Submit");
        h.IssuingCa.HoldNextSubmit = true;
        // Łucja's first certificate is revoked by this run: that is confirmed by typing.
        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        var run = page.RunCommand.ExecuteAsync(null);
        await h.IssuingCa.Held.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        // A reminder, were one asked now, would stay open: the run would not be stopped and the window would not close.
        var reminder = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        h.B2.Dialogs.BeforeConfirmAnswer = () => reminder.Task;
        var shown = h.B2.Dialogs.Shown.Count(s => s.StartsWith("confirm:", StringComparison.Ordinal));
        h.B2.Dialogs.CloseAnswers.Enqueue(answer);
        var closing = window.CanCloseAsync();
        if (answer == CloseAnswer.StopAndClose)
        {
            await B2Harness.WaitUntilAsync(() => h.B2.Activities.Activities.Any(a => a.IsCancelling));
        }
        else
        {
            Assert.True(await closing.WaitAsync(TimeSpan.FromSeconds(30), Ct));
        }

        h.IssuingCa.ReleaseHeldSubmit();
        await run;
        Assert.True(await closing.WaitAsync(TimeSpan.FromSeconds(30), Ct));

        Assert.Equal(submitted, h.Ca.Calls.Count(c => c.Operation == "Submit") - before);
        Assert.Equal(shown, h.B2.Dialogs.Shown.Count(s => s.StartsWith("confirm:", StringComparison.Ordinal)));
        Assert.True(h.Session.HasUnhandedPasswords);
    }

    [Fact]
    public async Task ARunThatLeftItsWindow_ReportsTheFilesNotWritten_InTheUiLanguage()
    {
        using var h = await CertificatesHarness.CreateAsync();
        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root, Ct);
        using var window = h.WindowServices().CreateWindow(new PkiPageRequest(PkiPageKind.Issue) { People = [h.Sample.Lucja] });
        await window.InitializeAsync();
        var page = Assert.IsType<CertificatesIssuePageViewModel>(window.CurrentPage);
        await ToPreviewAsync(page);
        LockTheSampleRoot(h);
        h.IssuingCa.HoldNextSubmit = true;
        var run = page.RunCommand.ExecuteAsync(null);
        await h.IssuingCa.Held.Task.WaitAsync(Ct);
        h.B2.Dialogs.CloseAnswers.Enqueue(CloseAnswer.CloseAndContinue);
        Assert.True(await window.CanCloseAsync().WaitAsync(TimeSpan.FromSeconds(30), Ct));
        window.Dispose();

        h.IssuingCa.ReleaseHeldSubmit();
        await run;
        await B2Harness.WaitUntilAsync(() => h.B2.Dialogs.Errors.Count > 0);

        var message = Assert.Single(h.B2.Dialogs.Errors).Message;
        Assert.Contains("urząd certyfikacji wystawił certyfikat albo mógł go wystawić", message, StringComparison.Ordinal);
        Assert.Contains("Certyfikat wystawiono, ale plików kluczy nie zapisano.", message, StringComparison.Ordinal);
        Assert.DoesNotContain("niczego nie zmieniono", message, StringComparison.Ordinal);
        Assert.DoesNotContain("The certificate was issued", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheTypedPassword_LeavesTheBoxes_WithTheSessionAndWithANewIssuance()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja));
        var first = new TestPasswordInput("Haslo-Wpisane-2026");
        var second = new TestPasswordInput("Inne-Haslo-2026");
        page.PasswordInput = first;
        page.RepeatPasswordInput = second;
        await page.NextCommand.ExecuteAsync(null);
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        await page.NextCommand.ExecuteAsync(null);
        page.SelectedAgent ??= page.Agents.First(a => a.IsUsable);
        await page.NextCommand.ExecuteAsync(null);
        page.UseTypedPassword = true;
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal("Hasła różnią się od siebie.", page.PasswordProblem);
        Assert.False(first.Cleared);

        await h.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => page.Step == IssueStep.People);

        Assert.True(first.Cleared);
        Assert.True(second.Cleared);
        Assert.False(page.UseTypedPassword);
        Assert.Empty(page.PasswordProblem);

        // "Wystaw kolejne" clears them too.
        var third = new TestPasswordInput("Haslo-Wpisane-2026");
        page.PasswordInput = third;
        page.NewIssuanceCommand.Execute(null);
        Assert.True(third.Cleared);
    }

    [Theory]
    [InlineData(KeyFileTemplates.Signing, "Urząd sam buduje nazwę podmiotu i alternatywne nazwy z danych osoby w Active Directory")]
    [InlineData(KeyFileTemplates.SigningSubjectInRequest, "Urząd bierze nazwę podmiotu i alternatywne nazwy z żądania.")]
    public async Task ThePreview_SaysWhichFieldsTheCaReplaces(string template, string expected)
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(For(h.Sample.Lucja));
        await page.NextCommand.ExecuteAsync(null);
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == template);
        await page.NextCommand.ExecuteAsync(null);
        page.SelectedAgent ??= page.Agents.First(a => a.IsUsable);
        await page.NextCommand.ExecuteAsync(null);
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Preview, page.Step);

        Assert.StartsWith(expected, page.CaFieldsText, StringComparison.Ordinal);
        Assert.Equal(template == KeyFileTemplates.Signing, page.CaFieldsText.Contains("(SID)", StringComparison.Ordinal));
        page.BackCommand.Execute(null);
        Assert.Empty(page.CaFieldsText);
    }

    [Fact]
    public async Task WithoutTheAppsServices_ThePageSaysSo()
    {
        using var h = await CertificatesHarness.CreateAsync(withFiles: false, withAgents: false, withIssuer: false);
        using var page = new CertificatesIssuePageViewModel(h.WindowServices());

        await page.ActivateAsync(For(h.Sample.Lucja));

        Assert.Equal("Z tego komputera nie można wystawiać certyfikatów.", page.Status.Current.Message);
        Assert.Equal(IssueStep.People, page.Step);
        Assert.Single(page.People);
        await page.NextCommand.ExecuteAsync(null);
        Assert.False(page.NextCommand.CanExecute(null));
    }
}
