using System.Reflection;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki;

/// <summary>
/// The P2a + P4a contract commit (docs/dev/p-certificate-services.md 3.12): the done parts of the contract – the secret holders
/// (rule 2), the CA roles, views and reasons, the CA target, the error mapping, the new change actions, the CA steps of the
/// executor against <see cref="FakeCertificateAuthority"/> (session per CA and run, audit with the CA's configuration string,
/// the after-issuance rule) and the issue-code lists. Every new record's value-free <c>ToString</c> is pinned by
/// <c>PkiContractTests</c> (namespace <c>AdMng.Core.Pki</c> and below).
/// </summary>
public sealed class CertificateContractTests
{
    private static readonly CaTarget Ca = KeyFileSamples.IssuingCa;

    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly InMemoryAuditLog _audit = new();
    private readonly FakeDirectoryBuilder _builder;

    public CertificateContractTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _builder.AddSampleCompany();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Hx7#Kp2@Wm9$", KeyFilePasswordProblem.None)]
    [InlineData("Hx7#Kp2@Wm9", KeyFilePasswordProblem.TooShort)]
    [InlineData("Hx7#Kp2@ Wm9$", KeyFilePasswordProblem.NotPrintableAscii)]
    [InlineData("Hx7#Kp2@Wm9$ą", KeyFilePasswordProblem.NotPrintableAscii)]
    public void TypedPasswords_Are12PrintableAsciiCharactersWithoutSpaces(string typed, KeyFilePasswordProblem expected) =>
        Assert.Equal(expected, KeyFilePassword.Check(typed));

    [Fact]
    public void KeyFilePassword_ClearsItsCharacters_AndPrintsItsKindOnly()
    {
        var password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);
        var copy = password.Clone();

        Assert.Equal(PkiSamples.SamplePassword, password.Reveal());
        using (var utf8 = password.ToUtf8())
        {
            Assert.Equal(PkiSamples.SamplePassword.Length, utf8.Length);
        }

        Assert.Equal("KeyFilePassword(typed)", password.ToString());
        password.Clear();

        Assert.True(password.IsCleared);
        Assert.Throws<ObjectDisposedException>(() => password.Reveal());
        Assert.Equal("KeyFilePassword(typed, cleared)", password.ToString());
        Assert.Equal(PkiSamples.SamplePassword, copy.Reveal());
        Assert.Throws<ArgumentException>(() => KeyFilePassword.FromTyped("krótkie"));
    }

    [Fact]
    public void SensitiveBuffers_AndHeldKeys_AreZeroedOnDispose()
    {
        var bytes = new byte[] { 1, 2, 3, 4 };
        var buffer = new SensitiveBuffer(bytes);
        var key = new HeldPrivateKey(SensitiveBuffer.Copy([5, 6, 7]), "RSA", 2048);

        buffer.Dispose();
        key.Dispose();

        Assert.Equal(new byte[4], bytes);
        Assert.Throws<ObjectDisposedException>(() => buffer.Span.Length);
        Assert.True(key.IsDisposed);
        Assert.Equal("HeldPrivateKey(RSA 2048, zeroed)", key.ToString());
    }

    [Fact]
    public void Roles_AllowTheActionsOfTheDesign()
    {
        Assert.True(CaPermissions.CanReadDatabase(CaRoles.Enroll));
        Assert.False(CaPermissions.CanReadDatabase(CaRoles.Auditor));
        Assert.True(CaPermissions.Allows(CaRoles.Officer, ChangeAction.RevokeCertificate));
        Assert.False(CaPermissions.Allows(CaRoles.Enroll | CaRoles.Read, ChangeAction.ApproveCertificateRequest));
        Assert.False(CaPermissions.Allows(CaRoles.Officer, ChangeAction.PublishCrl));
        Assert.True(CaPermissions.Allows(CaRoles.Administrator, ChangeAction.PublishCrl));
        Assert.True(CaPermissions.Allows(CaRoles.Enroll, ChangeAction.IssueCertificate));
        Assert.False(CaPermissions.Allows(CaRoles.Officer | CaRoles.Administrator | CaRoles.Read, ChangeAction.IssueCertificate));
        Assert.False(CaPermissions.Allows(CaRoles.Administrator, ChangeAction.Modify));
    }

    [Fact]
    public void Views_AndReasons_AreThoseOfCertutil()
    {
        Assert.Equal([CaRowDisposition.Error, CaRowDisposition.Denied], CaViews.Dispositions(CaView.Failed));
        Assert.Equal(20, (int)Assert.Single(CaViews.Dispositions(CaView.Issued)));
        Assert.Equal([0, 1, 3, 4, 5, 6], CaViews.OfferedReasons.Select(r => (int)r));
        Assert.Equal(DirectoryErrorKind.AccessDenied, CaStatusCodes.ToDirectoryErrorKind(CaErrorKind.RestrictedOfficer));
        Assert.Equal(unchecked((int)0x80094009), CaStatusCodes.RestrictedOfficer);
    }

    [Fact]
    public void CaTargets_AreEqualByTheirConfigurationString_AndPrintNoName()
    {
        var a = new CaTarget("SRV-CA02.contoso.test", "Kontoso Wystawiający CA");
        var b = new CaTarget("srv-ca02.contoso.test", "KONTOSO WYSTAWIAJĄCY CA") { ObjectGuid = Guid.NewGuid() };

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.Equal(@"SRV-CA02.contoso.test\Kontoso Wystawiający CA", a.ConfigString);
        Assert.DoesNotContain("Kontoso", b.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheCaActions_AreChangeActions_AndTheirStepsPrintNoValue()
    {
        // In one block: the P2a + P4a actions, then P2b's request (appended).
        var names = Enum.GetNames<ChangeAction>();
        Assert.Equal(
            ["IssueCertificate", "ApproveCertificateRequest", "DenyCertificateRequest", "RevokeCertificate", "UnrevokeCertificate", "PublishCrl",
                "SubmitCertificateRequest"],
            names.Skip(Array.IndexOf(names, "IssueCertificate")).Take(7));
        var step = new PlannedChange
        {
            Action = ChangeAction.RevokeCertificate,
            CertificateAuthority = new CertificateAuthorityChange
            {
                Ca = Ca,
                SerialNumber = "5A01",
                Reason = CaRevocationReason.Superseded,
                TemplateCn = "Podpis-Dokumentów",
                RequesterName = @"CONTOSO\lucja.zolc",
            },
        };

        var text = step.ToString();

        Assert.Contains("Superseded", text, StringComparison.Ordinal);
        Assert.DoesNotContain("5A01", text, StringComparison.Ordinal);
        Assert.DoesNotContain("lucja", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Podpis", text, StringComparison.Ordinal);
        Assert.DoesNotContain(PkiSamples.IssuingCaHost, text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheIssueCodeLists_HoldEveryConstantOnce()
    {
        foreach (var type in new[] { typeof(KeyFileIssueCodes), typeof(CaIssueCodes), typeof(AdMng.Core.Pki.Requests.RequestIssueCodes) })
        {
            var constants = type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToList();
            var all = (IReadOnlyList<string>)type.GetProperty("All")!.GetValue(null)!;

            Assert.Equal(constants.Order(StringComparer.Ordinal), all.Order(StringComparer.Ordinal));
            Assert.Equal(all.Count, all.Distinct(StringComparer.Ordinal).Count());
            Assert.DoesNotContain(all, code => typeof(IssueCodes).GetField(code) is not null);
        }
    }

    [Fact]
    public async Task CaActions_RunThroughOneSessionPerCa_AndAreAuditedWithTheCaConfiguration()
    {
        var ca = new FakeCertificateAuthority(_time);
        var issued = ca[Ca].AddIssued(UserCertificate(0x5A01), @"CONTOSO\lucja.zolc", "1.3.6.1.4.1.311.21.8.1.2", PkiSamples.Now.AddDays(-30));
        var pending = ca[Ca].AddPending(Pkcs10(), @"CONTOSO\jan.delacruz", "1.3.6.1.4.1.311.21.8.1.2", PkiSamples.Now.AddDays(-1));
        var serial = issued.Certificate!.SerialNumber;
        var plan = new ChangePlan
        {
            OneAtATime = true,
            Server = _builder.Session.Info.Server,
            Objects =
            [
                Object("CN=Łucja Żółć-Nowak,OU=Pracownicy,DC=contoso,DC=test", ChangeAction.RevokeCertificate,
                    new CertificateAuthorityChange { Ca = Ca, SerialNumber = serial, Reason = CaRevocationReason.CertificateHold, TemplateCn = "Podpis" }),
                Object("CN=Jan de la Cruz,OU=Pracownicy,DC=contoso,DC=test", ChangeAction.ApproveCertificateRequest,
                    new CertificateAuthorityChange { Ca = Ca, RequestId = pending.RequestId, PlannedDisposition = CaRowDisposition.Pending }),
                Object("CN=Enrollment Services", ChangeAction.PublishCrl, new CertificateAuthorityChange { Ca = Ca, Crl = CaCrlPublish.Base | CaCrlPublish.Delta }),
            ],
        };

        var result = await new BatchExecutor(_audit, _time, caClient: ca).ExecuteAsync(_builder.Session, plan, null, null, Ct);

        Assert.Equal(3, result.SucceededCount);
        Assert.Equal(CaRowDisposition.Revoked, issued.Disposition);
        Assert.Equal(CaRevocationReason.CertificateHold, issued.RevokedReason);
        Assert.Equal(CaRowDisposition.Issued, pending.Disposition);
        Assert.Equal([CaCrlPublish.Base | CaCrlPublish.Delta], ca[Ca].PublishedCrls);
        Assert.Single(ca.Calls, c => c.Operation == "Connect");
        Assert.Equal(0, ca.OpenSessions);
        Assert.All(_audit.Entries, e => Assert.Equal(Ca.ConfigString, e.Server));
        Assert.Equal(
            ["RevokeCertificate", "ApproveCertificateRequest", "PublishCrl"],
            _audit.Entries.Select(e => e.Action));
        Assert.Equal("Serial=" + serial, _audit.Entries[0].OldValue);
        Assert.Equal("Reason=CertificateHold", _audit.Entries[0].NewValue);
        Assert.Equal("Podpis", _audit.Entries[0].Attribute);
        Assert.Equal(CaSubmitDisposition.Issued, result.Objects[1].Changes.Single().CertificateAuthority!.Disposition);
    }

    [Fact]
    public async Task AnAfterIssuanceStepWithoutIssuance_SendsNothing_AndCaStepsFailWithoutAClient()
    {
        var ca = new FakeCertificateAuthority(_time);
        var plan = new ChangePlan
        {
            OneAtATime = true,
            Objects =
            [
                Object("CN=Łucja Żółć-Nowak,OU=Pracownicy,DC=contoso,DC=test", ChangeAction.RevokeCertificate,
                    new CertificateAuthorityChange { Ca = Ca, SerialNumber = "5A01", Reason = CaRevocationReason.Superseded, AfterIssuance = true }),
            ],
        };

        var withoutClient = await new BatchExecutor(_audit, _time).ExecuteAsync(_builder.Session, plan, null, null, Ct);
        var afterNothing = await new BatchExecutor(_audit, _time, caClient: ca).ExecuteAsync(_builder.Session, plan, null, null, Ct);

        var failed = withoutClient.Objects.Single().Changes.Single();
        Assert.False(failed.Succeeded);
        Assert.Equal(BatchExecutor.NotAfterIssuanceMessage, failed.ErrorMessage);
        Assert.Equal(BatchExecutor.NotAfterIssuanceMessage, afterNothing.Objects.Single().Changes.Single().ErrorMessage);
        Assert.Empty(ca.Calls);

        var revoke = plan.Objects[0] with
        {
            Changes = [plan.Objects[0].Changes[0] with { CertificateAuthority = plan.Objects[0].Changes[0].CertificateAuthority! with { AfterIssuance = false } }],
        };
        var noClient = await new BatchExecutor(_audit, _time).ExecuteAsync(_builder.Session, plan with { Objects = [revoke] }, null, null, Ct);
        var change = noClient.Objects.Single().Changes.Single();
        Assert.Equal(CaErrorKind.NotSupported, change.CertificateAuthority!.Error);
        Assert.Equal(CertificateAuthorityException.DefaultMessage(CaErrorKind.NotSupported), change.ErrorMessage);
    }

    [Fact]
    public async Task StopDuringASubmit_FinishesThatPerson_AndStartsNoOther()
    {
        // 3.3: Zatrzymaj ends the run after the current person – a CA call is never cancelled by Stop (its key would be lost).
        var ca = new FakeCertificateAuthority(_time);
        var issuer = new SubmittingIssuer();
        ca[Ca].HoldNextSubmit = true;
        using var stop = new CancellationTokenSource();
        var plan = IssuancePlan(Issuance(KeyFileSamples.Lucja), Issuance(KeyFileSamples.Jan));

        var run = new BatchExecutor(_audit, _time, caClient: ca, issuer: issuer).ExecuteAsync(_builder.Session, plan, null, null, stop.Token);
        await ca[Ca].Held.Task.WaitAsync(Ct);
        await stop.CancelAsync();
        ca[Ca].ReleaseHeldSubmit();
        var result = await run.WaitAsync(Ct);

        Assert.Equal(ObjectResultStatus.Succeeded, result.Objects[0].Status);
        Assert.Equal(IssuanceStatus.Issued, result.Objects[0].Changes.Single().CertificateAuthority!.Issuance!.Status);
        Assert.Equal(ObjectResultStatus.Cancelled, result.Objects[1].Status);
        Assert.Equal(1, result.FinishedAfterStopCount);
        Assert.Single(ca.Calls, c => c.Operation == "Submit");
        Assert.All(issuer.Tokens, token => Assert.False(token.CanBeCanceled));
        Assert.Equal(0, ca.OpenSessions);
    }

    [Fact]
    public async Task AnIssuerThatThrows_FailsItsStepOnly_AndTheRunReturnsTheEarlierOutcomes()
    {
        var ca = new FakeCertificateAuthority(_time);
        var issuer = new SubmittingIssuer { ThrowFor = KeyFileSamples.Jan.DistinguishedName };
        var twoCas = Issuance(KeyFileSamples.Disabled) with { Ca = new CaTarget("srv-ca09.contoso.test", "Inny urząd") };
        var plan = IssuancePlan(Issuance(KeyFileSamples.Lucja), Issuance(KeyFileSamples.Jan));
        plan = plan with
        {
            Objects = [.. plan.Objects, Object(twoCas.Person.DistinguishedName, ChangeAction.IssueCertificate, new CertificateAuthorityChange { Ca = Ca, Issuance = twoCas })],
        };

        var result = await new BatchExecutor(_audit, _time, caClient: ca, issuer: issuer).ExecuteAsync(_builder.Session, plan, null, null, Ct);

        var issued = result.Objects[0].Changes.Single().CertificateAuthority!.Issuance!;
        Assert.Equal(IssuanceStatus.Issued, issued.Status);
        Assert.NotNull(issued.Password);
        var thrown = result.Objects[1].Changes.Single();
        Assert.False(thrown.Succeeded);
        Assert.Equal(CaErrorKind.CaError, thrown.CertificateAuthority!.Error);
        Assert.Equal(CertificateAuthorityException.DefaultMessage(CaErrorKind.CaError), thrown.ErrorMessage);
        Assert.Equal("The issuance step names two certification authorities.", result.Objects[2].Changes.Single().ErrorMessage);
        Assert.Equal(0, ca.OpenSessions);
        Assert.Equal("Podpis", _audit.Entries[0].Attribute);
        Assert.DoesNotContain(_audit.Entries, e => e.NewValue?.Contains(PkiSamples.SamplePassword, StringComparison.Ordinal) == true);
    }

    [Fact]
    public void CertificateStates_FollowTheValidity_AndTheEmptyIndexKnowsNoCrl()
    {
        var summary = AdMng.Core.Pki.CertificateSummary.Of(UserCertificate(0x5A02))!;
        var revoked = new AdMng.Core.Pki.RevocationStatus(AdMng.Core.Pki.RevocationState.Revoked);
        var now = PkiSamples.Now;

        Assert.Equal(AdMng.Core.Pki.Inventory.CertificateState.Unknown, AdMng.Core.Pki.Inventory.CertificateStates.Evaluate(null, revoked, now, 30));
        Assert.Equal(AdMng.Core.Pki.Inventory.CertificateState.Revoked, AdMng.Core.Pki.Inventory.CertificateStates.Evaluate(summary, revoked, now.AddDays(400), 30));
        Assert.Equal(AdMng.Core.Pki.Inventory.CertificateState.NotYetValid, AdMng.Core.Pki.Inventory.CertificateStates.Evaluate(summary, null, now.AddDays(-31), 30));
        Assert.Equal(AdMng.Core.Pki.Inventory.CertificateState.Valid, AdMng.Core.Pki.Inventory.CertificateStates.Evaluate(summary, AdMng.Core.Pki.RevocationStatus.UnknownNoCrl, now, 30));
        Assert.Equal(AdMng.Core.Pki.Inventory.CertificateState.Expiring, AdMng.Core.Pki.Inventory.CertificateStates.Evaluate(summary, null, now.AddDays(306), 30));
        Assert.Equal(AdMng.Core.Pki.Inventory.CertificateState.Expired, AdMng.Core.Pki.Inventory.CertificateStates.Evaluate(summary, null, now.AddDays(336), 30));
        Assert.Same(AdMng.Core.Pki.RevocationStatus.UnknownNoCrl, AdMng.Core.Pki.CrlRevocationIndex.Empty(now).Check(UserCertificate(0x5A02)));
    }

    [Fact]
    public void NativeToolPlans_RequireNoModule_AndWritePositionalArguments_AndTheirUndoRunsOneAtATime()
    {
        var plan = new ChangePlan
        {
            OneAtATime = true,
            Objects =
            [
                Object("CN=Łucja Żółć-Nowak,OU=Pracownicy,DC=contoso,DC=test", ChangeAction.RevokeCertificate,
                    new CertificateAuthorityChange { Ca = Ca, SerialNumber = "5A01", Reason = CaRevocationReason.Superseded }) with
                {
                    PowerShell = PowerShellEquivalent.Of(new PowerShellCommand("certutil",
                    [
                        PowerShellParameter.Literal("config", Ca.ConfigString),
                        PowerShellParameter.Switch("revoke"),
                        PowerShellParameter.Positional("serial", "5A01"),
                        PowerShellParameter.Positional("reason", "4"),
                    ]) { Module = string.Empty }),
                },
            ],
        };

        var script = new PowerShellExporter().Export(plan, "dc01.contoso.test");
        var rollback = new RollbackPlanner().CreateRollbackPlan(new BatchResult(plan, [], "dc01.contoso.test", "operator", PkiSamples.Now, PkiSamples.Now, false));

        Assert.DoesNotContain("#Requires", script, StringComparison.Ordinal);
        Assert.Contains("certutil -config '" + Ca.ConfigString + "' -revoke '5A01' '4'", script, StringComparison.Ordinal);
        Assert.Equal("-serial (Positional)", PowerShellParameter.Positional("serial", "5A01").ToString());
        Assert.True(rollback.OneAtATime);
    }

    [Fact]
    public void ATypedKeyFilePassword_RaisesNoExportQuestion_AndNoPromptLine()
    {
        var person = KeyFileSamples.Lucja;
        var issuance = IssuanceObject(Issuance(person));
        var plan = new ChangePlan
        {
            OneAtATime = true,
            Objects =
            [
                issuance with
                {
                    Changes = [issuance.Changes[0] with { Password = PkiSamples.SamplePassword }],
                    PowerShell = PowerShellEquivalent.Of(new PowerShellCommand("certreq",
                        [PowerShellParameter.Switch("submit"), PowerShellParameter.Positional("request", "request.req")]) { Module = string.Empty }),
                },
            ],
        };
        var reset = new ChangePlan
        {
            Objects =
            [
                new ObjectPlan
                {
                    DistinguishedName = person.DistinguishedName,
                    DisplayName = person.DistinguishedName,
                    Changes = [new PlannedChange { Action = ChangeAction.ResetPassword, Password = PkiSamples.SamplePassword }],
                },
            ],
        };

        var script = new PowerShellExporter().Export(plan, "dc01.contoso.test");

        Assert.False(plan.ContainsPasswords);
        Assert.False(BatchReportExporter.ContainsSecrets(plan));
        Assert.DoesNotContain("prompts for each new password", script, StringComparison.Ordinal);
        Assert.DoesNotContain(PkiSamples.SamplePassword, script, StringComparison.Ordinal);
        Assert.True(reset.ContainsPasswords);
    }

    [Fact]
    public void ACallIsTakenAsSent_AndTheCaAsReachable_UnlessTheContractSaysOtherwise()
    {
        Assert.False(new CertificateAuthorityException(CaErrorKind.Timeout).NotSent);
        Assert.True(new CertificateAuthorityException(CaErrorKind.Timeout) { NotSent = true }.NotSent);
        Assert.Equal(CaClientState.Available, new CaPlanContext(CaRoles.Read, AdMng.Core.Pki.PkiSnapshot.Empty(PkiSamples.ConfigurationDn, PkiSamples.Now), PkiSamples.Now).Availability.State);
        Assert.Equal(CaClientState.Available, new IssuancePlanContext(AdMng.Core.Pki.PkiSnapshot.Empty(PkiSamples.ConfigurationDn, PkiSamples.Now), CaAgentRestrictions.None, PkiSamples.Now).Availability.State);
        Assert.Contains(CaIssueCodes.Unavailable, CaIssueCodes.All);
    }

    [Fact]
    public async Task TheFakeCa_ReportsANeverSentTimeout_AndRecordsNoRequest()
    {
        var fake = new FakeCertificateAuthority(_time);
        var state = fake.Add(Ca, PkiSamples.IssuingCa);
        state.FailNext = CaErrorKind.Timeout;
        state.FailNextNotSent = true;
        await using var session = await fake.ConnectAsync(Ca, _builder.Session, Ct);

        var error = await Assert.ThrowsAsync<CertificateAuthorityException>(() => session.SubmitAsync(new CaSubmitRequest(Pkcs10(), CaRequestFormat.Pkcs10), Ct));

        Assert.Equal(CaErrorKind.Timeout, error.Kind);
        Assert.True(error.NotSent);
        Assert.Empty(state.Records);
        Assert.False(state.FailNextNotSent);
    }

    /// <summary>A plan of issuance steps, one person per object, run one at a time.</summary>
    private ChangePlan IssuancePlan(params KeyFileIssuance[] issuances) => new()
    {
        OneAtATime = true,
        Server = _builder.Session.Info.Server,
        Objects = [.. issuances.Select(IssuanceObject)],
    };

    private static ObjectPlan IssuanceObject(KeyFileIssuance issuance) => Object(
        issuance.Person.DistinguishedName,
        ChangeAction.IssueCertificate,
        new CertificateAuthorityChange { Ca = issuance.Ca, Issuance = issuance });

    private static KeyFileIssuance Issuance(KeyFilePerson person) => new(
        person,
        Ca,
        new EoboTemplateRef("Podpis", "1.3.6.1.4.1.311.21.8.1.2", 100, 3),
        new EnrollmentAgentRef("7A01", EnrollmentAgentLocation.CurrentUser),
        KeyFileSamples.Root,
        new KeyFileLayout(person.SamAccountName, person.SamAccountName));

    /// <summary>
    /// A contract-test issuer: submits a plain PKCS#10 through the session with the token it was given (recorded) and returns
    /// an issued outcome with a generated-looking display password; throws an untranslated exception for <see cref="ThrowFor"/>.
    /// </summary>
    private sealed class SubmittingIssuer : ICertificateIssuer
    {
        private readonly List<CancellationToken> _tokens = [];

        public string? ThrowFor { get; init; }

        public IReadOnlyList<CancellationToken> Tokens => _tokens;

        public async Task<IssuanceOutcome> IssueAsync(ICertificateAuthoritySession ca, KeyFileIssuance issuance, KeyFilePassword? typedPassword, IProgress<IssuanceStage>? progress, CancellationToken cancellationToken)
        {
            _tokens.Add(cancellationToken);
            if (issuance.Person.DistinguishedName == ThrowFor)
            {
                throw new InvalidCastException("Late binding returned another type.");
            }

            var submit = await ca.SubmitAsync(new CaSubmitRequest(Pkcs10(), CaRequestFormat.Pkcs10), cancellationToken);
            return new IssuanceOutcome(IssuanceStatus.Issued)
            {
                Submit = submit,
                CertificateDer = submit.CertificateDer,
                Password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword),
                Issuance = issuance,
            };
        }

        public Task<IssuanceOutcome> RetrieveAsync(ICertificateAuthoritySession ca, PendingIssuance pending, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IssuanceOutcome> WriteAgainAsync(IssuanceOutcome outcome, string rootFolder, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static ObjectPlan Object(string dn, ChangeAction action, CertificateAuthorityChange ca) => new()
    {
        DistinguishedName = dn,
        DisplayName = dn,
        Changes = [new PlannedChange { Action = action, CertificateAuthority = ca }],
    };

    private static byte[] UserCertificate(long serial) => PkiSamples.IssueDer(new PkiCertificateOptions
    {
        CommonName = "Łucja Żółć-Nowak",
        SerialNumber = serial,
        NotBefore = PkiSamples.Now.AddDays(-30),
        NotAfter = PkiSamples.Now.AddDays(335),
        Email = "lucja.zolc-nowak@contoso.test",
        Rsa = true,
        Issuer = PkiSamples.IssuingCa,
    });

    private static byte[] Pkcs10()
    {
        using var key = System.Security.Cryptography.RSA.Create(2048);
        return new System.Security.Cryptography.X509Certificates.CertificateRequest(
            "CN=Jan de la Cruz", key, System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.RSASignaturePadding.Pkcs1)
            .CreateSigningRequest();
    }
}
