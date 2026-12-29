using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The issuance services of a connection (docs/dev/p-certificate-services.md 3.3, 3.12, 3.14.1) against the fake CA, key-file store
/// and agent store with the real issuer: the plan gets the window's context (the restrictions of the chosen CA once, the roles of
/// every enterprise CA, the availability, the agent certificates right before planning) and validates before any CA call; the run
/// hands every outcome to the issuance state – also after Stop and without its window –; <i>Odbierz</i> and <i>Zapisz ponownie…</i>
/// complete the rows themselves and then plan the deferred <i>zastąpiony</i> revocation; <i>Sprawdź w bazie urzędu</i> names the
/// request or the requester and time; the people, templates and agent certificates; <i>Utwórz .sig z pliku .pfx…</i>.
/// </summary>
public sealed class IssuanceServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ThePlan_IsMadeWithTheWindowsContext_AndAsksTheCaNothingButItsRolesAndRestrictions()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var snapshot = await h.Snapshot.GetAsync(false, null, Ct);

        var plan = await h.Issuance.PlanAsync(await h.RequestAsync(h.Sample.Lucja, h.Sample.Jan), Ct);

        Assert.Equal(0, plan.ErrorCount);
        Assert.True(plan.OneAtATime);
        Assert.Equal("Wystawienie certyfikatów do podpisu", plan.Title);
        var issuances = plan.Objects.Select(o => o.Changes[0].CertificateAuthority!.Issuance!).ToList();
        Assert.Equal(["EOBO - Łucja Żółć-Nowak", "EOBO - Jan de la Cruz"], issuances.Select(i => i.FriendlyName));
        Assert.All(issuances, i => Assert.Equal(KeyFilePassword.DefaultLength, i.PasswordLength));

        // The restrictions of the chosen CA once, the roles of every enterprise CA of the snapshot – and nothing submitted.
        var calls = h.Ca.Calls;
        Assert.Single(calls, c => c.Operation == "Restrictions");
        foreach (var ca in snapshot.EnterpriseCas.Select(CaTarget.Of).OfType<CaTarget>())
        {
            Assert.Contains(calls, c => c.Operation == "Roles" && c.Ca == ca);
        }

        Assert.DoesNotContain(calls, c => c.Operation is "Submit" or "Revoke");
    }

    [Fact]
    public async Task WithoutEnrollOnTheIssuingCa_EveryIssuanceStepIsAnError_ThePreviewSaysWhichRole()
    {
        using var h = await CertificatesHarness.CreateAsync();
        h.IssuingCa.Roles = CaRoles.Read | CaRoles.Officer;

        var plan = await h.Issuance.PlanAsync(await h.RequestAsync(h.Sample.Lucja, h.Sample.Jan), Ct);

        Assert.All(plan.Objects, o => Assert.Contains(o.Changes[0].Issues, i => i.Code == CaIssueCodes.RoleMissing && i.Severity == IssueSeverity.Error));
        var issue = plan.Objects[0].Changes[0].Issues.First(i => i.Code == CaIssueCodes.RoleMissing);
        Assert.Equal("Nie masz na urzędzie certyfikacji roli, której to wymaga: Żądanie certyfikatów.", h.B2.Errors.TranslateIssue(issue));
    }

    [Fact]
    public async Task ACaThatCannotBeReached_IsAnErrorOnEveryIssuanceStep_AndIsNotAsked()
    {
        using var h = await CertificatesHarness.CreateAsync();
        h.Ca.Availability = new CaClientAvailability(CaClientState.NeedsWindowsAccount) { AccountName = @"CONTOSO\jan.kowalski" };

        var plan = await h.Issuance.PlanAsync(await h.RequestAsync(h.Sample.Lucja), Ct);

        var issue = Assert.Single(plan.Objects[0].Changes[0].Issues, i => i.Code == CaIssueCodes.Unavailable);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal(
            "Z tego okna nie można połączyć się z urzędem certyfikacji (tylko przez konto Windows, na którym działa program); nic nie zostanie wysłane.",
            h.B2.Errors.TranslateIssue(issue));
        Assert.Empty(h.Ca.Calls);
        Assert.Equal(CaClientState.NeedsWindowsAccount, h.CaDatabase.Availability.State);
    }

    [Fact]
    public async Task AnAgentCertificateNoLongerInTheStore_StopsTheRunBeforeAnyCaCall()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var request = await h.RequestAsync(h.Sample.Lucja) with { Agent = new EnrollmentAgentRef(new string('A', 40), EnrollmentAgentLocation.CurrentUser) };

        var plan = await h.Issuance.PlanAsync(request, Ct);
        var result = await h.Issuance.ExecuteAsync(plan, plan.Title, h.B2.Sessions.Current!, null, Ct);

        Assert.Contains(plan.Objects[0].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.AgentNotFound);
        Assert.NotEqual(ObjectResultStatus.Succeeded, Assert.Single(result.Objects).Status);
        Assert.DoesNotContain(h.Ca.Calls, c => c.Operation == "Submit");
        Assert.Empty(h.Session.Outcomes);
    }

    [Fact]
    public async Task TheRun_HandsEveryOutcomeToTheSession_AndTheSettingsRememberTheRun()
    {
        using var h = await CertificatesHarness.CreateAsync();

        var (_, result) = await h.IssueAsync(h.Sample.Lucja, h.Sample.Jan);

        Assert.All(result.Objects, o => Assert.Equal(ObjectResultStatus.Succeeded, o.Status));
        var outcomes = result.Objects.Select(o => o.Changes[0].CertificateAuthority!.Issuance!).ToList();
        Assert.Equal(outcomes, h.Session.Outcomes);
        Assert.All(h.Session.Outcomes, o =>
        {
            Assert.Equal(IssuanceStatus.Issued, o.Status);
            Assert.False(o.Password!.IsCleared);
        });
        Assert.True(h.Session.HasUnhandedPasswords);
        Assert.False(h.Session.HoldsKeys);

        // The files are sealed with the row's password.
        using (var pfx = await h.Writer.ReadPfxAsync(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx"), h.Session.Outcomes[0].Password!, Ct))
        {
            Assert.Equal(PfxReadStatus.Ok, pfx.Status);
        }

        var pki = h.B2.Settings.Current.Pki;
        Assert.Equal(KeyFileTemplates.Signing, pki.SigningTemplate);
        Assert.Equal(KeyFileSamples.AgentCertificate.Thumbprint, pki.EnrollmentAgentThumbprint);
        Assert.Equal(KeyFileSamples.Root, pki.KeyFileRoot);

        // The audit names the CA, the template and the people – never a password.
        Assert.Equal(["IssueCertificate", "IssueCertificate"], h.B2.AuditLog.Entries.Select(e => e.Action));
        var passwords = h.Session.Outcomes.Select(o => o.Password!.Reveal()).ToList();
        Assert.All(h.B2.AuditLog.Entries, e => Assert.All(passwords, p => Assert.DoesNotContain(p, e.ToString(), StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ARunWhoseWindowIsGone_StillHandsItsOutcomesOver_AndStopFinishesThePersonInProgress()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var plan = await h.Issuance.PlanAsync(await h.RequestAsync(h.Sample.Lucja, h.Sample.Jan), Ct);
        h.IssuingCa.HoldNextSubmit = true;
        using var stop = new CancellationTokenSource();
        ActivityViewModel? activity = null;

        // The window starts the run and goes away ("Zamknij i kontynuuj w tle"): nobody awaits the run on its behalf.
        var run = h.Issuance.ExecuteAsync(plan, plan.Title, h.B2.Sessions.Current!, a => activity = a, stop.Token);
        await h.IssuingCa.Held.Task.WaitAsync(Ct);
        Assert.True(h.Session.HasRunsInFlight);
        await stop.CancelAsync();
        h.IssuingCa.ReleaseHeldSubmit();

        await B2Harness.WaitUntilAsync(() => h.Session.Outcomes.Count == 1);
        var lucja = Assert.Single(h.Session.Outcomes);
        Assert.Equal(IssuanceStatus.Issued, lucja.Status);
        Assert.Single(h.Ca.Calls, c => c.Operation == "Submit");
        await run;
        Assert.False(h.Session.HasRunsInFlight);
        Assert.NotNull(activity);
    }

    [Fact]
    public async Task Odbierz_RetrievesTheApprovedRequest_SealsItWithTheRowsPassword_AndCompletesTheRowWithoutTheWindow()
    {
        using var h = await CertificatesHarness.CreateAsync();
        h.IssuingCa.TemplateDispositions[KeyFileTemplates.Signing] = CaSubmitDisposition.UnderSubmission;
        await h.IssueAsync(h.Sample.Lucja);
        var row = Assert.Single(h.Session.Outcomes);
        var pending = Assert.Single(h.Session.Pending);
        Assert.Equal(IssuanceStatus.Pending, row.Status);
        Assert.DoesNotContain(h.Files.Files, f => f.EndsWith(".pfx", StringComparison.Ordinal));

        // Not approved yet: still pending, nothing changes.
        var waiting = await h.Issuance.RetrieveAsync(pending, Ct);
        Assert.Equal(IssuanceStatus.Pending, waiting.Status);
        Assert.Same(pending, Assert.Single(h.Session.Pending));

        await ApproveAsync(h, pending.RequestId);
        var retrieved = await h.Issuance.RetrieveAsync(pending, Ct);

        Assert.Equal(IssuanceStatus.Issued, retrieved.Status);
        Assert.Same(retrieved, Assert.Single(h.Session.Outcomes));
        Assert.Same(row.Password, retrieved.Password);
        Assert.Empty(h.Session.Pending);
        Assert.True(pending.Key.IsDisposed);
        using var pfx = await h.Writer.ReadPfxAsync(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx"), retrieved.Password!, Ct);
        Assert.Equal(PfxReadStatus.Ok, pfx.Status);
    }

    [Fact]
    public async Task AfterOdbierz_ThePreviousCertificateIsRevokedAsSuperseded_ThroughThePlan()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var previous = await EarlierCertificateAsync(h, KeyFileSamples.Lucja);
        h.IssuingCa.TemplateDispositions[KeyFileTemplates.Signing] = CaSubmitDisposition.UnderSubmission;
        var (plan, result) = await h.IssueAsync(h.Sample.Lucja);
        Assert.Equal(ChangeAction.RevokeCertificate, plan.Objects[0].Changes[1].Action);
        Assert.True(result.Objects[0].Changes[1].CertificateAuthority!.Deferred);
        Assert.Equal(CaRowDisposition.Issued, previous.Disposition);

        var pending = Assert.Single(h.Session.Pending);
        await ApproveAsync(h, pending.RequestId);
        var retrieved = await h.Issuance.RetrieveAsync(pending, Ct);
        var revocation = await h.Issuance.PlanPreviousRevocationAsync(retrieved.Issuance!, Ct);

        Assert.NotNull(revocation);
        var step = Assert.Single(Assert.Single(revocation.Objects).Changes);
        Assert.Equal(ChangeAction.RevokeCertificate, step.Action);
        Assert.Equal(CaRevocationReason.Superseded, step.CertificateAuthority!.Reason);
        Assert.Equal("Odwołanie poprzedniego certyfikatu", revocation.Title);
        Assert.Equal(0, revocation.ErrorCount);
        await h.Coordinator.ExecutePlanAsync(revocation, revocation.Title, h.B2.Sessions.Current!, null, Ct);
        Assert.Equal(CaRowDisposition.Revoked, previous.Disposition);
        Assert.Equal(CaRevocationReason.Superseded, previous.RevokedReason);

        // Revoked now: nothing more to plan.
        Assert.Null(await h.Issuance.PlanPreviousRevocationAsync(retrieved.Issuance!, Ct));
        Assert.Null(await h.Issuance.PlanPreviousRevocationAsync(IssuanceSamples.Issuance(KeyFileSamples.Jan), Ct));
    }

    [Fact]
    public async Task ZapiszPonownie_WritesTheFilesBelowAnotherRoot_ReplacesTheRow_AndThenPlansThePreviousRevocation()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var previous = await EarlierCertificateAsync(h, KeyFileSamples.Lucja);
        h.Files.LockedFiles.Add(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx"));
        await h.IssueAsync(h.Sample.Lucja);
        var row = Assert.Single(h.Session.Outcomes);
        Assert.Equal(IssuanceStatus.FilesNotWritten, row.Status);
        Assert.True(h.Session.HoldsKeys);
        Assert.Equal(CaRowDisposition.Issued, previous.Disposition);

        var other = Path.Combine(Path.GetTempPath(), "admng-keyfiles-inne");
        var written = await h.Issuance.WriteAgainAsync(row, other, Ct);

        Assert.Equal(IssuanceStatus.Issued, written.Status);
        Assert.Same(written, Assert.Single(h.Session.Outcomes));
        Assert.Same(row.Password, written.Password);
        Assert.True(row.HeldKey!.IsDisposed);
        Assert.False(h.Session.HoldsKeys);
        Assert.Contains(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx", other), h.Files.Files);
        var again = await Assert.ThrowsAsync<InvalidOperationException>(() => h.Issuance.WriteAgainAsync(row, other, Ct));
        Assert.Equal("Programu nie ma już tego klucza w pamięci albo jego pliki są właśnie zapisywane.", h.B2.Errors.Translate(again));

        var revocation = await h.Issuance.PlanPreviousRevocationAsync(written.Issuance!, Ct);
        Assert.NotNull(revocation);
        await h.Coordinator.ExecutePlanAsync(revocation, revocation.Title, h.B2.Sessions.Current!, null, Ct);
        Assert.Equal(CaRevocationReason.Superseded, previous.RevokedReason);
    }

    [Fact]
    public async Task CheckInCaDatabase_NamesTheRequest_OrTheRequesterAndTheTimeOfTheSubmit()
    {
        var issuance = IssuanceSamples.Issuance(KeyFileSamples.Lucja) with { Ca = KeyFileSamples.IssuingCa with { EnrollmentServiceDn = "CN=Kontoso Wystawiający CA,CN=Enrollment Services" } };
        var withId = new IssuanceOutcome(IssuanceStatus.Failed) { Issuance = issuance, Submit = new CaSubmitResult(CaSubmitDisposition.Error, 57), Error = CaErrorKind.Timeout };
        var submittedAt = PkiSamples.Now.AddMinutes(-2);
        var withoutAnswer = new IssuanceOutcome(IssuanceStatus.Failed) { Issuance = issuance, Error = CaErrorKind.Timeout, MayHaveIssued = true, SubmittedAt = submittedAt };

        var byId = IssuanceService.CheckInCaDatabase(withId)!;
        var byRequester = IssuanceService.CheckInCaDatabase(withoutAnswer)!;

        Assert.Equal(PkiPageKind.CaDatabase, byId.Kind);
        Assert.Equal(57, byId.RequestId);
        Assert.Null(byId.SubmittedFrom);
        Assert.Equal("CN=Kontoso Wystawiający CA,CN=Enrollment Services", byId.CaDn);
        Assert.Null(byRequester.RequestId);
        Assert.Equal(@"CONTOSO\lucja.zolc", byRequester.RequesterName);
        Assert.Equal(submittedAt, byRequester.SubmittedFrom);
        Assert.Equal(issuance.RunTime, IssuanceService.CheckInCaDatabase(withoutAnswer with { SubmittedAt = null })!.SubmittedFrom);
        Assert.Null(IssuanceService.CheckInCaDatabase(new IssuanceOutcome(IssuanceStatus.Failed)));
        Assert.Equal("PkiPageRequest(CaDatabase)", byRequester.ToString());
        await Task.CompletedTask;
    }

    [Fact]
    public async Task ThePeople_ComeFromTheSelection_GroupsAndOus_AndTheAddresses_FromTheWindowsDomainWithoutAGlobalCatalog()
    {
        using var h = await CertificatesHarness.CreateAsync();

        var members = await h.Issuance.ExpandAsync(h.Sample.StaffGroup, Ct);
        Assert.Equal(
            new[] { h.Sample.Lucja, h.Sample.Jan, h.Sample.Disabled }.Order(StringComparer.OrdinalIgnoreCase),
            members.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        var people = await h.Issuance.ReadPeopleAsync([h.Sample.Lucja, h.Sample.Disabled], Ct);
        Assert.Equal([@"CONTOSO\lucja.zolc", @"CONTOSO\g.brzeczyszczykiewicz"], people.Select(p => p.RequesterName));
        Assert.True(people[1].IsDisabled);

        // The window's domain only while its DC is no ready global catalog.
        Assert.False(h.Issuance.IsForestWideLookup);
        Assert.Equal(PersonLookupStatus.Found, (await h.Issuance.FindByAddressAsync("lucja.zolc-nowak@contoso.test", Ct)).Status);
        Assert.Equal(0, h.B2.Connector.GlobalCatalogConnectCount);
        Assert.Equal(PersonLookupStatus.Invalid, (await h.Issuance.FindByAddressAsync("nie adres", Ct)).Status);

    }

    [Fact]
    public async Task TheAddresses_AreLookedUpOnTheGlobalCatalogOfTheSameDc_WhenItIsOne()
    {
        using var h = await CertificatesHarness.CreateAsync();
        h.B2.Session.Info = h.B2.Session.Info with { IsGlobalCatalogReady = true };
        h.B2.Connector.GlobalCatalogSession = new FakeDomainControllerSession(h.B2.Session, "dc01.contoso.test", i => i with { IsGlobalCatalog = true, Port = 3268 });

        Assert.True(h.Issuance.IsForestWideLookup);
        Assert.Equal(PersonLookupStatus.Found, (await h.Issuance.FindByAddressAsync("jan.delacruz@contoso.test", Ct)).Status);
        Assert.Equal(PersonLookupStatus.NotFound, (await h.Issuance.FindByAddressAsync("nikt@contoso.test", Ct)).Status);

        // One global-catalog session for the window's lookups, closed when the session changes.
        Assert.Equal(1, h.B2.Connector.GlobalCatalogConnectCount);
        await h.B2.Sessions.DisconnectAsync();
        Assert.True(((FakeDomainControllerSession)h.B2.Connector.GlobalCatalogSession).IsDisposed);
    }

    [Fact]
    public async Task TheTemplates_SayWhyTheyCannotBeUsed_AndTheAgentCertificateOfTheOperatorsMailComesFirst()
    {
        using var h = await CertificatesHarness.CreateAsync();

        var templates = await h.Issuance.GetTemplatesAsync(false, Ct);
        Assert.True(templates.Single(t => t.TemplateCn == KeyFileTemplates.Signing).IsSelectable);
        Assert.Contains(SigningTemplateBlocker.NotRsa, templates.Single(t => t.TemplateCn == KeyFileTemplates.SigningEcc).Blockers);
        Assert.Contains(SigningTemplateBlocker.KeyNotExportable, templates.Single(t => t.TemplateCn == KeyFileTemplates.SigningKeyNotExportable).Blockers);

        // Another agent certificate first in the store: the operator's mail picks the sample one.
        var other = PkiSamples.Issue(new PkiCertificateOptions
        {
            CommonName = "Inny agent",
            SerialNumber = 0x7A02,
            NotBefore = new(2026, 1, 5, 8, 0, 0, TimeSpan.Zero),
            NotAfter = new(2027, 1, 5, 8, 0, 0, TimeSpan.Zero),
            Ekus = [PkiFlags.CertificateRequestAgent],
            Email = "inny.agent@contoso.test",
            Rsa = true,
            Issuer = PkiSamples.IssuingCa,
        });
        var agents = new FakeEnrollmentAgentStore(withSampleAgent: false);
        agents.Add(new EnrollmentAgentCandidate(new EnrollmentAgentRef(other.Thumbprint, EnrollmentAgentLocation.CurrentUser), CertificateSummary.Of(other.RawData)!)
        {
            SubjectEmail = "inny.agent@contoso.test",
            Chain = EnrollmentAgentChain.Trusted,
        }, other);
        agents.Add(KeyFileSamples.AgentCandidate, KeyFileSamples.AgentCertificate);
        using var service = new Holder(h, agents);
        h.B2.Session.Info = h.B2.Session.Info with { BoundUserDn = h.Sample.Operator };

        var listed = await service.Issuance.GetAgentsAsync(Ct);

        Assert.Equal([KeyFileSamples.AgentCertificate.Thumbprint, other.Thumbprint], listed.Select(c => c.Agent.Thumbprint));

        // The remembered one wins.
        await h.B2.Settings.UpdateAsync(s => s.Pki.EnrollmentAgentThumbprint = other.Thumbprint, Ct);
        Assert.Equal(other.Thumbprint, (await service.Issuance.GetAgentsAsync(Ct))[0].Agent.Thumbprint);
    }

    [Fact]
    public async Task WithoutTheAppsServices_NothingIsIssued_AndTheServiceSaysSo()
    {
        using var h = await CertificatesHarness.CreateAsync(withFiles: false, withAgents: false, withIssuer: false);
        var pending = new PendingIssuance(IssuanceSamples.Issuance(KeyFileSamples.Lucja), 17, KeyFileSamples.NewKey(), KeyFilePassword.Generate(12), PkiSamples.Now);

        Assert.False(h.Issuance.CanIssue);
        Assert.False(h.Issuance.CanWriteKeyFiles);
        Assert.Empty(await h.Issuance.GetAgentsAsync(Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(() => h.Issuance.RetrieveAsync(pending, Ct));
        Assert.Equal(
            "Programu nie ma już tego żądania w pamięci albo jego certyfikat jest właśnie odbierany.",
            h.B2.Errors.Translate(new InvalidOperationException(IssuanceService.RequestNotHeldMessage)));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await h.Issuance.PlanAsync(await h.RequestAsync(h.Sample.Lucja), Ct));
        Assert.Equal("IssuanceService(issue False, key files False)", h.Issuance.ToString());
        pending.Dispose();
    }

    [Fact]
    public async Task SigFromPfx_WritesTheSigNextToThePfx_WithANewPassword()
    {
        using var h = await CertificatesHarness.CreateAsync();
        await h.IssueAsync(h.Sample.Lucja);
        var pfxPath = CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx");
        var sigPath = CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".sig");
        var oldSig = h.Files.Content(sigPath);

        using var pfx = await h.Issuance.ReadPfxAsync(pfxPath, h.Session.Outcomes[0].Password!, Ct);
        using var password = KeyFilePassword.Generate(16);
        var outcome = await h.Issuance.WriteSigFromPfxAsync(pfx, new SigFromPfxRequest(pfxPath, password) { SigForcePasswordChange = true }, Ct);

        Assert.True(outcome.Succeeded);
        var sig = h.Files.Content(sigPath)!;
        Assert.NotEqual(oldSig, sig);
        Assert.True(SigContainer.Read(sig).ForcesPasswordChange);
        using (var key = SigContainer.Decrypt(sig, password))
        {
            Assert.NotNull(key);
        }

        Assert.Single(outcome.BackupFiles);
        await Assert.ThrowsAsync<ArgumentException>(() => h.Issuance.WriteSigFromPfxAsync(new PfxContent(PfxReadStatus.WrongPassword, null, [], null), new SigFromPfxRequest(pfxPath, password), Ct));
    }

    /// <summary>The CA approves a pending request through the CA planner and the change coordinator (rule 5).</summary>
    private static async Task ApproveAsync(CertificatesHarness h, int requestId)
    {
        var row = new CaRow(requestId, CaRowDisposition.Pending);
        var plan = await h.CaDatabase.PlanAsync(new CaActionRequest(KeyFileSamples.IssuingCa, ChangeAction.ApproveCertificateRequest, [row]) { Title = "Zatwierdzenie" }, Ct);
        Assert.Equal(0, plan.ErrorCount);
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

    /// <summary>The issuance service of the harness with another agent store.</summary>
    private sealed class Holder(CertificatesHarness h, FakeEnrollmentAgentStore agents) : IDisposable
    {
        public IssuanceService Issuance { get; } = new(h.Services, h.Snapshot, h.Session, h.CaDatabase, h.Inventory, h.Lookups, h.Issuer, agents, h.Files, h.Writer);

        public void Dispose()
        {
        }
    }
}
