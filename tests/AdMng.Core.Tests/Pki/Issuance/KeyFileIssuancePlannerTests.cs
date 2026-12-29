using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Issuance;

/// <summary>
/// The issuance plan (docs/dev/p-certificate-services.md 3.3, 3.5; rule 5): one object per person with the
/// <see cref="ChangeAction.IssueCertificate"/> step, the validation before any CA call (the template, the CA's availability and
/// the operator's roles, the agent, the restrictions, the account, the names, the folder's owner), the re-issue with its
/// <c>AfterIssuance</c> revocation and <see cref="KeyFileIssuance.Previous"/> set exactly with it, and the <c>certreq</c> /
/// <c>certutil</c> equivalent – against the key-file sample and <see cref="FakeKeyFileStore"/>.
/// </summary>
public sealed class KeyFileIssuancePlannerTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "admng-plan-kluczy");
    private static readonly DateTimeOffset LocalNow = new(2026, 10, 13, 14, 0, 0, TimeSpan.FromHours(2));

    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly KeyFileSample _sample;
    private readonly FakeKeyFileStore _files = new();
    private PkiSnapshot? _snapshot;

    public KeyFileIssuancePlannerTests()
    {
        _company = _builder.AddSampleCompany();
        _sample = _builder.AddKeyFileSample(_company);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CaTarget Issuing => KeyFileSamples.IssuingCa;

    private FakeDirectorySession Session => _builder.Session;

    [Fact]
    public async Task Plan_OneObjectPerPerson_WithTheIssuanceStepAndItsSpecification()
    {
        var request = await RequestAsync(dns: [_sample.Lucja, _sample.Jan]);

        var plan = await PlanAsync(request, await ContextAsync());

        Assert.True(plan.OneAtATime);
        Assert.False(plan.Sequential);
        Assert.Equal("Wystaw certyfikaty do podpisu", plan.Title);
        Assert.Equal(Session.Info.Server, plan.Server);
        Assert.Equal(PkiSamples.Now, plan.CreatedAt);
        Assert.Equal([_sample.Lucja, _sample.Jan], plan.Objects.Select(o => o.DistinguishedName));
        Assert.Equal(0, plan.ErrorCount);
        Assert.Equal(2, plan.ExecutableCount);
        Assert.False(plan.ContainsPasswords);

        var lucja = plan.Objects[0];
        Assert.Equal("Łucja Żółć-Nowak", lucja.DisplayName);
        Assert.Equal(ObjectKind.User, lucja.Kind);
        var step = Assert.Single(lucja.Changes);
        Assert.Equal(ChangeAction.IssueCertificate, step.Action);
        Assert.Null(step.Password);
        var change = step.CertificateAuthority!;
        Assert.Equal(Issuing, change.Ca);
        Assert.Equal(KeyFileTemplates.Signing, change.TemplateCn);
        Assert.Equal(@"CONTOSO\lucja.zolc", change.RequesterName);
        Assert.False(change.AfterIssuance);
        var issuance = change.Issuance!;
        Assert.Same(request.People[0], issuance.Person);
        Assert.Equal(Issuing, issuance.Ca);
        Assert.Equal(KeyFileTemplates.Signing, issuance.Template.Cn);
        Assert.Equal(request.Template.Oid, issuance.Template.Oid);
        Assert.Equal(request.Agent, issuance.Agent);
        Assert.Equal(Root, issuance.RootFolder);
        Assert.Equal(new KeyFileLayout("lucja.zolc", "lzolc-nowak"), issuance.Layout);
        Assert.Equal(2048, issuance.KeySize);
        Assert.Equal(KeyFilePfxEncryption.Aes256Sha256, issuance.PfxEncryption);
        Assert.True(issuance.WriteSig);
        Assert.Equal(KeyFilePassword.DefaultLength, issuance.PasswordLength);
        Assert.Equal("EOBO - Łucja Żółć-Nowak", issuance.FriendlyName);
        Assert.Equal(KeyFileSamples.SigningChain, issuance.Chain);
        Assert.False(issuance.OwnerConfirmed);
        Assert.Equal(LocalNow, issuance.RunTime);
        Assert.Null(issuance.Previous);

        // An issuance cannot be undone; a CA without restrictions adds the P1 ESC3 note.
        Assert.Equal(
            [(IssueSeverity.Info, KeyFileIssueCodes.NoAgentRestrictions), (IssueSeverity.Warning, IssueCodes.NotReversible)],
            step.Issues.Select(i => (i.Severity, i.Code)).Order());
        Assert.Empty(lucja.Issues);
        Assert.DoesNotContain("lucja", plan.Objects[0].Changes[0].ToString(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Plan_TheRunsOptions_ReachTheIssuance()
    {
        var request = await RequestAsync(dns: [_sample.Lucja]) with
        {
            PfxEncryption = KeyFilePfxEncryption.TripleDesSha1,
            WriteSig = false,
            SigForcePasswordChange = true,
            PasswordLength = 200,
            FriendlyNamePrefix = "Podpis - ",
        };

        var plan = await PlanAsync(request, await ContextAsync());

        var issuance = Issuance(plan.Objects[0]);
        Assert.Equal(KeyFilePfxEncryption.TripleDesSha1, issuance.PfxEncryption);
        Assert.False(issuance.WriteSig);
        Assert.True(issuance.SigForcePasswordChange);
        Assert.Equal(KeyFilePassword.MaximumLength, issuance.PasswordLength);
        Assert.Equal("Podpis - Łucja Żółć-Nowak", issuance.FriendlyName);
        var tripleDes = Assert.Single(plan.Objects[0].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.TripleDes);
        Assert.Equal(IssueSeverity.Warning, tripleDes.Severity);
    }

    [Fact]
    public async Task Plan_TheTypedPassword_GoesToTheStepOfARunWithOnePerson_AndNeverIntoTheScript()
    {
        const string typed = "Typowane!Haslo#2026";
        var request = await RequestAsync(dns: [_sample.Lucja]) with { TypedPassword = typed };

        var plan = await PlanAsync(request, await ContextAsync());

        Assert.Equal(typed, plan.Objects[0].Changes[0].Password);
        Assert.Equal(0, plan.ErrorCount);
        Assert.False(plan.ContainsPasswords);
        var script = new PowerShellExporter().Export(plan, null);
        Assert.DoesNotContain(typed, script, StringComparison.Ordinal);
        Assert.DoesNotContain("Read-Host", script, StringComparison.Ordinal);
        Assert.DoesNotContain(typed, plan.Objects[0].Changes[0].ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Typowane!Haslo#2026", 2, "SeveralPeople")]
    [InlineData("Krotkie!1", 1, nameof(KeyFilePasswordProblem.TooShort))]
    [InlineData("Hasło ze spacją i ogonkami", 1, nameof(KeyFilePasswordProblem.NotPrintableAscii))]
    public async Task Plan_ATypedPasswordThatCannotBeUsed_IsAnError(string typed, int people, string problem)
    {
        var request = await RequestAsync(dns: people == 1 ? [_sample.Lucja] : [_sample.Lucja, _sample.Jan]) with { TypedPassword = typed };

        var plan = await PlanAsync(request, await ContextAsync());

        Assert.All(plan.Objects, o =>
        {
            var issue = Assert.Single(o.Changes[0].Issues, i => i.Code == KeyFileIssueCodes.TypedPasswordRefused);
            Assert.Equal(IssueSeverity.Error, issue.Severity);
            Assert.Equal([problem], issue.Arguments);
            Assert.DoesNotContain(typed, issue.Message, StringComparison.Ordinal);
        });
        Assert.Equal(people, plan.ErrorCount);
        Assert.All(plan.Objects.Where(_ => people > 1), o => Assert.Null(o.Changes[0].Password));
    }

    [Theory]
    [InlineData(KeyFileTemplates.SigningWithoutAgent, new[] { nameof(SigningTemplateBlocker.AuthorizedSignatures), nameof(SigningTemplateBlocker.NoRequestAgentPolicy) })]
    [InlineData(KeyFileTemplates.SigningKeyNotExportable, new[] { nameof(SigningTemplateBlocker.KeyNotExportable) })]
    [InlineData(KeyFileTemplates.SigningEcc, new[] { nameof(SigningTemplateBlocker.NotRsa) })]
    [InlineData(PublicKeyTemplates.User, new[] { nameof(SigningTemplateBlocker.SchemaVersion), nameof(SigningTemplateBlocker.AuthorizedSignatures), nameof(SigningTemplateBlocker.NoRequestAgentPolicy) })]
    public async Task Plan_ATemplateThatDoesNotFit_IsAnErrorOnEveryIssuance(string templateCn, string[] blockers)
    {
        var plan = await PlanAsync(await RequestAsync(templateCn, [_sample.Lucja, _sample.Jan]), await ContextAsync());

        Assert.Equal(2, plan.ErrorCount);
        Assert.All(plan.Objects, o => Assert.Equal(
            blockers,
            o.Changes[0].Issues.Where(i => i.Code == KeyFileIssueCodes.TemplateNotUsable).Select(i => i.Arguments.Single())));
    }

    [Fact]
    public async Task Plan_ACaThatDoesNotPublishTheTemplate_IsAnError()
    {
        var request = await RequestAsync(dns: [_sample.Lucja]) with { Ca = new CaTarget(PkiSamples.RootCaHost, PkiSamples.RootCaName) };

        var plan = await PlanAsync(request, await ContextAsync());

        var issue = Assert.Single(plan.Objects[0].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.TemplateNotUsable);
        Assert.Equal([nameof(SigningTemplateBlocker.NotPublished)], issue.Arguments);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
    }

    [Fact]
    public async Task Plan_TheTemplatesWarnings_AndFindings_AreRepeatedOnEveryIssuance()
    {
        var snapshot = await SnapshotAsync();
        var template = snapshot.Templates.Single(t => t.Cn == KeyFileTemplates.SigningSubjectInRequest) with
        {
            EnrollmentFlag = 0x2,
            KeyUsage = [0xA0, 0x00],
            ApplicationPolicies = [PkiFlags.ClientAuthentication],
        };
        var findings = new PkiEscResult(
        [
            new PkiFinding(PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiFindingSeverity.High, PkiFindingArea.Template, template.ObjectGuid, []),
            new PkiFinding(PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiFindingSeverity.High, PkiFindingArea.Template, template.ObjectGuid, []),
            new PkiFinding(PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiFindingSeverity.High, PkiFindingArea.Template, Guid.NewGuid(), []),
        ]);
        var request = await RequestAsync(dns: [_sample.Lucja, _sample.Jan]) with { Template = template };

        var plan = await PlanAsync(request, await ContextAsync() with { Findings = findings });

        Assert.Equal(0, plan.ErrorCount);
        Assert.All(plan.Objects, o =>
        {
            var warnings = o.Changes[0].Issues.Where(i => i.Severity == IssueSeverity.Warning).ToList();
            Assert.Equal(
                [
                    KeyFileIssueCodes.SubjectSuppliedInRequest, KeyFileIssueCodes.ManagerApproval, KeyFileIssueCodes.KeyEncipherment,
                    KeyFileIssueCodes.NoSigningEku, KeyFileIssueCodes.TemplateFinding, IssueCodes.NotReversible,
                ],
                warnings.Select(i => i.Code));
            Assert.Equal([PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth], warnings.Single(i => i.Code == KeyFileIssueCodes.TemplateFinding).Arguments);
        });
    }

    [Fact]
    public async Task Plan_AnUnavailableCa_IsAnErrorOnEveryCaStep_AndNothingRuns()
    {
        SeedPreviousCertificate(KeyFileSamples.Lucja, 0x6A21);
        var context = await ContextAsync() with { Availability = new CaClientAvailability(CaClientState.NeedsWindowsAccount) };

        var plan = await PlanAsync(await RequestAsync(dns: [_sample.Lucja, _sample.Jan]), context);

        Assert.Equal(0, plan.ExecutableCount);
        var steps = plan.Objects.SelectMany(o => o.Changes).ToList();
        Assert.Equal(3, steps.Count);
        Assert.All(steps, s =>
        {
            var issue = Assert.Single(s.Issues, i => i.Code == CaIssueCodes.Unavailable);
            Assert.Equal(IssueSeverity.Error, issue.Severity);
            Assert.Equal([nameof(CaClientState.NeedsWindowsAccount)], issue.Arguments);
        });
    }

    [Fact]
    public async Task Plan_WithoutEnrollOnTheIssuingCa_TheIssuanceIsAnError_AndACaWithoutRolesIsNotChecked()
    {
        var request = await RequestAsync(dns: [_sample.Lucja]);

        var officer = await PlanAsync(request, await ContextAsync() with { Roles = Roles((Issuing, CaRoles.Officer | CaRoles.Administrator)) });
        var issue = Assert.Single(officer.Objects[0].Changes[0].Issues, i => i.Code == CaIssueCodes.RoleMissing);
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal([nameof(CaRoles.Enroll)], issue.Arguments);

        var enroll = await PlanAsync(request, await ContextAsync() with { Roles = Roles((Issuing, CaRoles.Enroll)) });
        Assert.Equal(0, enroll.ErrorCount);

        var otherCa = await PlanAsync(request, await ContextAsync() with { Roles = Roles((new CaTarget(PkiSamples.RootCaHost, PkiSamples.RootCaName), CaRoles.None)) });
        Assert.Equal(0, otherCa.ErrorCount);
    }

    [Fact]
    public async Task Plan_TheAgentCertificate_MustStillBeThere_UsableAndValid()
    {
        var request = await RequestAsync(dns: [_sample.Lucja]);
        var candidate = KeyFileSamples.AgentCandidate;

        Assert.Equal(0, (await PlanAsync(request, await ContextAsync() with { AgentCandidates = [candidate] })).ErrorCount);
        Assert.Equal(0, (await PlanAsync(request, await ContextAsync() with { AgentCandidates = null })).ErrorCount);

        Assert.Equal([KeyFileIssueCodes.AgentNotFound], await AgentCodes(request, []));
        Assert.Equal([KeyFileIssueCodes.AgentNotFound], await AgentCodes(request, [candidate with { Agent = candidate.Agent with { Location = EnrollmentAgentLocation.LocalMachine } }]));
        Assert.Equal(["Untrusted"], await AgentArguments(request, candidate with { Chain = EnrollmentAgentChain.Untrusted }));
        Assert.Equal(["Revoked"], await AgentArguments(request, candidate with { Revocation = new RevocationStatus(RevocationState.Revoked) }));
        Assert.Equal(["NeedsElevation"], await AgentArguments(request, candidate with { NeedsElevation = true }));
        Assert.Equal(["Expired"], await AgentArguments(request, candidate with { Certificate = candidate.Certificate with { NotAfter = PkiSamples.Now.AddDays(-1) } }));
        Assert.Equal(["NotYetValid"], await AgentArguments(request, candidate with { Certificate = candidate.Certificate with { NotBefore = PkiSamples.Now.AddDays(1) } }));

        // The store lists an expired agent certificate with its state: the reason is its validity, never "gone" – also before
        // another problem of the same certificate.
        Assert.Equal(["Expired"], await AgentArguments(request, candidate with { Validity = EnrollmentAgentValidity.Expired }));
        Assert.Equal(["NotYetValid"], await AgentArguments(request, candidate with { Validity = EnrollmentAgentValidity.NotYetValid }));
        Assert.Equal(["Expired"], await AgentArguments(request, candidate with { Validity = EnrollmentAgentValidity.Expired, Chain = EnrollmentAgentChain.Untrusted }));
    }

    [Fact]
    public async Task Plan_TheRestrictions_AreDecidedPerPerson_WithTheirNestedGroups()
    {
        var restrictions = new CaAgentRestrictions(CaAgentRestrictionState.Entries)
        {
            Entries = [new CaAgentRestriction(_builder.SidOf(_sample.AgentsGroup), true, KeyFileTemplates.Signing, [_builder.SidOf(_sample.StaffGroup)])],
        };
        var agentSids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { _builder.SidOf(_sample.Operator), _builder.SidOf(_sample.AgentsGroup) };
        var request = await RequestAsync(dns: [_sample.Lucja, _sample.Jan, _sample.Operator]);

        var plan = await PlanAsync(request, await ContextAsync() with { Restrictions = restrictions, AgentSids = agentSids });

        Assert.Equal([false, false, true], plan.Objects.Select(o => o.HasErrors));
        var excluded = Assert.Single(plan.Objects[2].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.AgentRestricted);
        Assert.Equal(IssueSeverity.Error, excluded.Severity);
        Assert.All(plan.Objects.Take(2), o => Assert.DoesNotContain(o.Changes[0].Issues, i => i.Code.StartsWith("KeyFile", StringComparison.Ordinal)));

        // Without the agent's SIDs, and when the operator may not read them, the restrictions are not checked.
        var unknownAgent = await PlanAsync(request, await ContextAsync() with { Restrictions = restrictions });
        var notReadable = await PlanAsync(request, await ContextAsync() with { Restrictions = CaAgentRestrictions.NotReadable });
        foreach (var result in new[] { unknownAgent, notReadable })
        {
            Assert.Equal(0, result.ErrorCount);
            Assert.All(result.Objects, o => Assert.Equal(IssueSeverity.Warning,
                Assert.Single(o.Changes[0].Issues, i => i.Code == KeyFileIssueCodes.AgentRestrictionsNotChecked).Severity));
        }
    }

    [Fact]
    public async Task Plan_TheAccountChecks_AreTheRowsWarnings()
    {
        var people = await IssuancePeopleReader.ReadAsync(Session, [_sample.Disabled, _sample.Lucja], Ct);
        var branch = new KeyFilePerson("CN=Mirosław Kęsicki,CN=Users,DC=oddzial,DC=contoso,DC=test", "miroslaw.kesicki")
        {
            NetBiosDomain = FakeDirectoryBuilder.KeyFileChildNetBios,
            DomainDnsName = FakeDirectoryBuilder.KeyFileChildDomain,
            DisplayName = "Mirosław Kęsicki",
            Mail = "miroslaw.kesicki@oddzial.contoso.test",
        };
        var request = await RequestAsync(dns: []) with
        {
            People = [people[0], people[1] with { IsTier0 = true }, branch, KeyFileSamples.Jan with { NetBiosDomain = null }],
        };

        var plan = await PlanAsync(request, await ContextAsync());

        Assert.Equal(
            [(IssueSeverity.Warning, KeyFileIssueCodes.AccountDisabled), (IssueSeverity.Warning, KeyFileIssueCodes.NoMailOrUpn)],
            plan.Objects[0].Issues.Select(i => (i.Severity, i.Code)));
        Assert.Equal([(IssueSeverity.Warning, KeyFileIssueCodes.Tier0Account)], plan.Objects[1].Issues.Select(i => (i.Severity, i.Code)));
        var other = Assert.Single(plan.Objects[2].Issues);
        Assert.Equal((IssueSeverity.Info, KeyFileIssueCodes.OtherDomain), (other.Severity, other.Code));
        Assert.Equal([FakeDirectoryBuilder.KeyFileChildDomain], other.Arguments);
        Assert.Equal(@"ODDZIAL\miroslaw.kesicki", plan.Objects[2].Changes[0].CertificateAuthority!.RequesterName);
        Assert.Equal([(IssueSeverity.Error, KeyFileIssueCodes.NoNetBiosName)], plan.Objects[3].Issues.Select(i => (i.Severity, i.Code)));
        Assert.Equal(1, plan.ErrorCount);
    }

    [Fact]
    public async Task Plan_ANameThatCannotBeUsed_IsAnError_AndTheFolderIsNotRead()
    {
        var reserved = KeyFileSamples.Jan with { DistinguishedName = "CN=Con,OU=Pracownicy,DC=contoso,DC=test", SamAccountName = "CON" };
        var request = await RequestAsync(dns: [_sample.Lucja]) with { People = [reserved] };
        _files.AddFile(Path.Combine(Root, "CON", "x.sig"), [0x01]);

        var plan = await PlanAsync(request, await ContextAsync());
        var issue = Assert.Single(plan.Objects[0].Issues);
        Assert.Equal((IssueSeverity.Error, KeyFileIssueCodes.InvalidName), (issue.Severity, issue.Code));
        Assert.Equal([nameof(KeyFilePathProblem.ReservedName)], issue.Arguments);

        var longRoot = Path.Combine(Root, new string('k', 230));
        var tooLong = await PlanAsync(await RequestAsync(dns: [_sample.Lucja]) with { RootFolder = longRoot }, await ContextAsync());
        Assert.Equal([nameof(KeyFilePathProblem.TooLong)], Assert.Single(tooLong.Objects[0].Issues, i => i.Code == KeyFileIssueCodes.InvalidName).Arguments);
    }

    [Fact]
    public async Task Plan_APersonTwice_OrTwoPeopleWithOneFolder_AreDuplicates()
    {
        var request = await RequestAsync(dns: [_sample.Lucja, _sample.Jan]);
        var namesake = KeyFileSamples.Lucja with { DistinguishedName = "CN=Łucja Żółć,CN=Users,DC=oddzial,DC=contoso,DC=test", NetBiosDomain = "ODDZIAL" };

        var plan = await PlanAsync(request with { People = [request.People[0], request.People[1], request.People[0], namesake] }, await ContextAsync());

        Assert.Equal([false, false, true, true], plan.Objects.Select(o => o.HasErrors));
        Assert.All(plan.Objects.Skip(2), o => Assert.Contains(o.Issues, i => i.Code == IssueCodes.DuplicateInBatch));
    }

    [Fact]
    public async Task Plan_AFolderOfAnotherPerson_IsAnError()
    {
        _files.AddFile(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), Sig(KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Jan, 0x6A31)));

        var plan = await PlanAsync(await RequestAsync(dns: [_sample.Lucja]), await ContextAsync());

        var issue = Assert.Single(plan.Objects[0].Issues);
        Assert.Equal((IssueSeverity.Error, KeyFileIssueCodes.OwnerMismatch), (issue.Severity, issue.Code));
        Assert.Single(plan.Objects[0].Changes);
    }

    [Fact]
    public async Task Plan_AFolderWithoutProof_IsAnErrorUntilTheOperatorTicksIt()
    {
        _files.AddFile(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.pfx"), [0x30, 0x03, 0x02, 0x01, 0x03]);
        var request = await RequestAsync(dns: [_sample.Lucja]);

        var unticked = await PlanAsync(request, await ContextAsync());
        var error = Assert.Single(unticked.Objects[0].Issues);
        Assert.Equal((IssueSeverity.Error, KeyFileIssueCodes.OwnerUnconfirmed), (error.Severity, error.Code));
        Assert.False(Issuance(unticked.Objects[0]).OwnerConfirmed);

        var ticked = await PlanAsync(request with { ConfirmedOwners = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { _sample.Lucja.ToUpperInvariant() } }, await ContextAsync());
        var warning = Assert.Single(ticked.Objects[0].Issues);
        Assert.Equal((IssueSeverity.Warning, KeyFileIssueCodes.OwnerUnconfirmed), (warning.Severity, warning.Code));
        Assert.True(Issuance(ticked.Objects[0]).OwnerConfirmed);
        Assert.Contains(ticked.Objects[0].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.ReplacesFiles && i.Severity == IssueSeverity.Info);
        Assert.Equal(0, ticked.ErrorCount);
    }

    [Fact]
    public async Task Plan_TheOldScriptsMarker_ProvesTheOwner_AndAnEmptyFolderNeedsNoProof()
    {
        _files.AddFile(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.pfx"), [0x30, 0x03, 0x02, 0x01, 0x03]);
        _files.AddFile(Path.Combine(Root, "lucja.zolc", KeyFileOwner.LegacyMarkerFileName), "SamAccountName=lucja.zolc\nMail=lucja.zolc-nowak@contoso.test\n"u8.ToArray());
        _files.AddFolder(Path.Combine(Root, "jan.delacruz"));

        var plan = await PlanAsync(await RequestAsync(dns: [_sample.Lucja, _sample.Jan]), await ContextAsync());

        Assert.Equal(0, plan.ErrorCount);
        Assert.All(plan.Objects, o => Assert.Empty(o.Issues));
        Assert.All(plan.Objects, o => Assert.Single(o.Changes));
    }

    [Fact]
    public async Task Plan_AFolderThatCannotBeRead_IsAnError()
    {
        var folder = Path.Combine(Root, "lucja.zolc");
        _files.AddFolder(folder);
        _files.UnreadableFolders.Add(folder);

        var plan = await PlanAsync(await RequestAsync(dns: [_sample.Lucja]), await ContextAsync());

        var issue = Assert.Single(plan.Objects[0].Issues);
        Assert.Equal((IssueSeverity.Error, KeyFileIssueCodes.FolderUnreadable), (issue.Severity, issue.Code));
        Assert.Equal([nameof(KeyFileErrorKind.AccessDenied)], issue.Arguments);
    }

    [Fact]
    public async Task Plan_AReissue_RevokesThePreviousCertificate_AfterTheIssuance_WithPreviousSetExactlyThen()
    {
        SeedPreviousCertificate(KeyFileSamples.Lucja, 0x6A21);

        var plan = await PlanAsync(await RequestAsync(dns: [_sample.Lucja, _sample.Jan]), await ContextAsync() with
        {
            Roles = Roles((Issuing, CaRoles.Enroll | CaRoles.Officer)),
        });

        Assert.Equal(0, plan.ErrorCount);
        var lucja = plan.Objects[0];
        Assert.Equal([ChangeAction.IssueCertificate, ChangeAction.RevokeCertificate], lucja.Changes.Select(c => c.Action));
        Assert.Contains(lucja.Changes[0].Issues, i => i.Code == KeyFileIssueCodes.ReplacesFiles);
        var revoke = lucja.Changes[1].CertificateAuthority!;
        Assert.Equal(Issuing, revoke.Ca);
        Assert.Equal("6A21", revoke.SerialNumber);
        Assert.Equal(CaRevocationReason.Superseded, revoke.Reason);
        Assert.True(revoke.AfterIssuance);
        Assert.Null(revoke.EffectiveAt);
        Assert.Equal(@"CONTOSO\lucja.zolc", revoke.RequesterName);
        Assert.Null(revoke.Issuance);
        Assert.Equal(
            [KeyFileIssueCodes.RevokesPrevious, IssueCodes.NotReversible],
            lucja.Changes[1].Issues.Select(i => i.Code));
        Assert.Equal(new SupersededCertificate(Issuing, "6A21"), Issuance(lucja).Previous);

        var jan = plan.Objects[1];
        Assert.Single(jan.Changes);
        Assert.Null(Issuance(jan).Previous);
    }

    [Fact]
    public async Task Plan_ThePreviousCertificate_StaysWhenUnticked_ExpiredOrTheOperatorIsNoOfficer()
    {
        SeedPreviousCertificate(KeyFileSamples.Lucja, 0x6A21);
        var request = await RequestAsync(dns: [_sample.Lucja]);
        var context = await ContextAsync();

        foreach (var unticked in new[]
        {
            request with { RevokePrevious = false },
            request with { KeepPreviousFor = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { _sample.Lucja } },
        })
        {
            var plan = await PlanAsync(unticked, context);
            Assert.Single(plan.Objects[0].Changes);
            Assert.Null(Issuance(plan.Objects[0]).Previous);
            Assert.Contains(plan.Objects[0].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.ReplacesFiles);
        }

        var expired = await PlanAsync(request, context with { Now = KeyFileSamples.SigningNotAfter.AddDays(1) });
        Assert.Single(expired.Objects[0].Changes);
        Assert.Null(Issuance(expired.Objects[0]).Previous);

        var noOfficer = await PlanAsync(request, context with { Roles = Roles((Issuing, CaRoles.Enroll)) });
        Assert.Single(noOfficer.Objects[0].Changes);
        Assert.Null(Issuance(noOfficer.Objects[0]).Previous);
        var warning = Assert.Single(noOfficer.Objects[0].Changes[0].Issues, i => i.Code == CaIssueCodes.RoleMissing);
        Assert.Equal(IssueSeverity.Warning, warning.Severity);
        Assert.Equal([nameof(CaRoles.Officer)], warning.Arguments);
        Assert.Equal(0, noOfficer.ErrorCount);
    }

    [Fact]
    public async Task Plan_APreviousCertificateOnHold_IsSuperseded_AndAFinallyRevokedOneIsNot()
    {
        var previous = SeedPreviousCertificate(KeyFileSamples.Lucja, 0x6A21);
        var request = await RequestAsync(dns: [_sample.Lucja]);
        var context = await ContextAsync() with { Roles = Roles((Issuing, CaRoles.Enroll | CaRoles.Officer)) };
        var heldSnapshot = await SnapshotRevokingAsync(0x6A21, CaRevocationReason.CertificateHold);
        var held = CrlRevocationIndex.Build(heldSnapshot, PkiSamples.Now);
        var finalSnapshot = await SnapshotRevokingAsync(0x6A21, CaRevocationReason.KeyCompromise);
        var final = CrlRevocationIndex.Build(finalSnapshot, PkiSamples.Now);
        Assert.Equal((RevocationState.Revoked, CaRevocationReason.CertificateHold), (held.Check(previous).State, held.Check(previous).Reason));
        Assert.Equal(RevocationState.Revoked, final.Check(previous).State);

        var onHold = await PlanAsync(request, context with { Snapshot = heldSnapshot, Revocation = held });
        var revoked = await PlanAsync(request, context with { Snapshot = finalSnapshot, Revocation = final });

        // A hold can be released, and the old key would be valid again next to the new one: the hold becomes final as superseded.
        Assert.Equal(0, onHold.ErrorCount);
        var lucja = onHold.Objects[0];
        Assert.Equal([ChangeAction.IssueCertificate, ChangeAction.RevokeCertificate], lucja.Changes.Select(c => c.Action));
        Assert.Equal(("6A21", CaRevocationReason.Superseded, true), (lucja.Changes[1].CertificateAuthority!.SerialNumber, lucja.Changes[1].CertificateAuthority!.Reason!.Value, lucja.Changes[1].CertificateAuthority!.AfterIssuance));
        Assert.Equal(new SupersededCertificate(Issuing, "6A21"), Issuance(lucja).Previous);

        Assert.Equal([ChangeAction.IssueCertificate], revoked.Objects[0].Changes.Select(c => c.Action));
        Assert.Null(Issuance(revoked.Objects[0]).Previous);
    }

    [Fact]
    public async Task Plan_ARunWithoutSig_KeepsTheFoldersSig_AndRevokesNothing()
    {
        SeedPreviousCertificate(KeyFileSamples.Lucja, 0x6A21);
        var request = await RequestAsync(dns: [_sample.Lucja, _sample.Jan]) with { WriteSig = false };

        var plan = await PlanAsync(request, await ContextAsync() with { Roles = Roles((Issuing, CaRoles.Enroll | CaRoles.Officer)) });

        Assert.Equal(0, plan.ErrorCount);
        var lucja = plan.Objects[0];
        Assert.Equal([ChangeAction.IssueCertificate], lucja.Changes.Select(c => c.Action));
        Assert.Null(Issuance(lucja).Previous);
        Assert.False(Issuance(lucja).WriteSig);
        var kept = Assert.Single(lucja.Changes[0].Issues, i => i.Code == KeyFileIssueCodes.SigKeepsPrevious);
        Assert.Equal(IssueSeverity.Warning, kept.Severity);
        Assert.Equal(["lzolc-nowak.sig"], kept.Arguments);
        // The .pfx is still renamed to its .bak copy; the PowerShell equivalent has no certutil -revoke.
        Assert.Contains(lucja.Changes[0].Issues, i => i.Code == KeyFileIssueCodes.ReplacesFiles);
        Assert.DoesNotContain(lucja.PowerShell!.Commands, c => c.Cmdlet == "certutil");

        // A person without an earlier .sig gets no such warning.
        Assert.DoesNotContain(plan.Objects[1].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.SigKeepsPrevious);
    }

    [Fact]
    public async Task Plan_OnlyACertificateThatNamesThePerson_IsRevokedAsThePreviousOne()
    {
        var folder = Path.Combine(Root, "lucja.zolc");
        _files.AddFile(Path.Combine(folder, "lzolc-nowak.sig"),
            Sig(KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A51, SampleCertificateIdentity.None)));
        _files.AddFile(Path.Combine(folder, "lzolc-nowak_20260915_101500.sig"), Sig(KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A52)));

        var plan = await PlanAsync(await RequestAsync(dns: [_sample.Lucja]), await ContextAsync());

        Assert.Equal(0, plan.ErrorCount);
        Assert.Equal(new SupersededCertificate(Issuing, "6A52"), Issuance(plan.Objects[0]).Previous);
        Assert.Equal("6A52", plan.Objects[0].Changes[1].CertificateAuthority!.SerialNumber);
    }

    [Fact]
    public async Task Plan_APreviousCertificateOfACaOutsideTheForest_CannotBeRevoked()
    {
        using var foreignCa = PkiSamples.Issue(new PkiCertificateOptions
        {
            CommonName = "Obcy urząd certyfikacji",
            SerialNumber = 0x0F21,
            NotBefore = PkiSamples.Now.AddYears(-2),
            NotAfter = PkiSamples.Now.AddYears(5),
            IsCa = true,
            Rsa = true,
        });
        var der = PkiSamples.IssueDer(new PkiCertificateOptions
        {
            CommonName = "Łucja Żółć-Nowak",
            SerialNumber = 0x6A41,
            NotBefore = KeyFileSamples.SigningNotBefore,
            NotAfter = KeyFileSamples.SigningNotAfter,
            Sid = KeyFileSamples.Lucja.ObjectSid,
            Rsa = true,
            Issuer = foreignCa,
        });
        using var key = KeyFileSamples.NewKey();
        _files.AddFile(Path.Combine(Root, "lucja.zolc", "lzolc-nowak.sig"), Sig((der, key)));

        var plan = await PlanAsync(await RequestAsync(dns: [_sample.Lucja]), await ContextAsync());

        Assert.Single(plan.Objects[0].Changes);
        Assert.Null(Issuance(plan.Objects[0]).Previous);
        var warning = Assert.Single(plan.Objects[0].Changes[0].Issues, i => i.Code == KeyFileIssueCodes.PreviousNotRevocable);
        Assert.Equal(IssueSeverity.Warning, warning.Severity);
        Assert.Equal(0, plan.ErrorCount);
    }

    [Fact]
    public async Task Plan_ThePowerShellEquivalent_IsTheCertreqInf_ThenCertreq_AndCertutilForTheRevocation()
    {
        SeedPreviousCertificate(KeyFileSamples.Lucja, 0x6A21);

        var plan = await PlanAsync(await RequestAsync(dns: [_sample.Lucja]), await ContextAsync());

        var commands = plan.Objects[0].PowerShell!.Commands;
        Assert.Equal(["Set-Content", "certreq", "certreq", "certutil"], commands.Select(c => c.Cmdlet));
        Assert.All(commands, c => Assert.Equal(string.Empty, c.Module));
        var script = new PowerShellExporter().Export(plan, null);
        Assert.DoesNotContain("#Requires", script, StringComparison.Ordinal);
        Assert.Contains("'[NewRequest]'", script, StringComparison.Ordinal);
        Assert.Contains("'RequesterName = \"CONTOSO\\lucja.zolc\"'", script, StringComparison.Ordinal);
        Assert.Contains("'RequestType = PKCS7'", script, StringComparison.Ordinal);
        Assert.Contains("'Exportable = TRUE'", script, StringComparison.Ordinal);
        Assert.Contains("'CertificateTemplate = " + KeyFileTemplates.Signing + "'", script, StringComparison.Ordinal);
        Assert.Contains("Subject = \"", script, StringComparison.Ordinal);
        Assert.Contains("Łucja Żółć-Nowak", script, StringComparison.Ordinal);
        Assert.Contains($"certreq -new -cert '{KeyFileSamples.AgentCandidate.Agent.Thumbprint}' 'lzolc-nowak.inf' 'lzolc-nowak.req'", script, StringComparison.Ordinal);
        Assert.Contains($"certreq -submit -config '{Issuing.ConfigString}' 'lzolc-nowak.req' 'lzolc-nowak.cer'", script, StringComparison.Ordinal);
        Assert.Contains($"certutil -config '{Issuing.ConfigString}' -revoke '6A21' '4'", script, StringComparison.Ordinal);
        Assert.Contains("writes no key file", script, StringComparison.Ordinal);
        Assert.All(commands, c => Assert.DoesNotContain("lucja", c.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Plan_ReportsProgress_OnlyReadsTheFolders_AndCanBeCancelled()
    {
        SeedPreviousCertificate(KeyFileSamples.Lucja, 0x6A21);
        var request = await RequestAsync(dns: [_sample.Lucja, _sample.Jan, _sample.Disabled]);
        var reported = new List<int>();
        Session.ClearOperations();

        await PlanAsync(request, await ContextAsync(), new SynchronousProgress<int>(reported.Add));

        Assert.Equal([1, 2, 3], reported);
        Assert.Empty(_files.Operations);
        Assert.Empty(Session.Writes);

        var context = await ContextAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            KeyFileIssuancePlanner.PlanAsync(Session, _files, request, context, null, cancelled.Token));
    }

    private async Task<PkiSnapshot> SnapshotAsync() =>
        _snapshot ??= await PkiOverviewReader.ReadAsync(Session, new PkiReadOptions(), null, Ct);

    private async Task<IssuancePlanContext> ContextAsync() =>
        new(await SnapshotAsync(), CaAgentRestrictions.None, PkiSamples.Now) { LocalNow = LocalNow };

    private async Task<IssuancePlanRequest> RequestAsync(string templateCn = KeyFileTemplates.Signing, IReadOnlyList<string>? dns = null)
    {
        var snapshot = await SnapshotAsync();
        var people = await IssuancePeopleReader.ReadAsync(Session, dns ?? [_sample.Lucja], Ct);
        return new IssuancePlanRequest(people, Issuing, snapshot.Templates.Single(t => t.Cn == templateCn), KeyFileSamples.AgentCandidate.Agent, Root)
        {
            Title = "Wystaw certyfikaty do podpisu",
        };
    }

    private Task<ChangePlan> PlanAsync(IssuancePlanRequest request, IssuancePlanContext context, IProgress<int>? progress = null) =>
        KeyFileIssuancePlanner.PlanAsync(Session, _files, request, context, progress, Ct);

    private async Task<IReadOnlyList<string>> AgentCodes(IssuancePlanRequest request, IReadOnlyList<EnrollmentAgentCandidate> candidates)
    {
        var plan = await PlanAsync(request, await ContextAsync() with { AgentCandidates = candidates });
        return [.. plan.Objects[0].Changes[0].Issues.Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code)];
    }

    private async Task<IReadOnlyList<string>> AgentArguments(IssuancePlanRequest request, EnrollmentAgentCandidate candidate)
    {
        var plan = await PlanAsync(request, await ContextAsync() with { AgentCandidates = [candidate] });
        var issue = Assert.Single(plan.Objects[0].Changes[0].Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Equal(KeyFileIssueCodes.AgentNotUsable, issue.Code);
        return issue.Arguments;
    }

    /// <summary>The person's current <c>.sig</c> with a valid signing certificate of the issuing CA (its DER).</summary>
    private byte[] SeedPreviousCertificate(KeyFilePerson person, long serial)
    {
        var layout = KeyFileNames.Layout(person);
        var folder = Path.Combine(Root, layout.FolderName);
        var issued = KeyFileSamples.IssueSigningCertificate(person, serial);
        _files.AddFile(Path.Combine(folder, layout.SigFileName), Sig(issued));
        _files.AddFile(Path.Combine(folder, layout.PfxFileName), [0x30, 0x03, 0x02, 0x01, 0x03]);
        return issued.CertificateDer;
    }

    /// <summary>The snapshot with the issuing CA's base CRL replaced by a current one that lists <paramref name="serial"/> for <paramref name="reason"/> (no delta).</summary>
    private async Task<PkiSnapshot> SnapshotRevokingAsync(long serial, CaRevocationReason reason)
    {
        var snapshot = await SnapshotAsync();
        var crl = CertificateInventorySamples.EncodeCrl(PkiSamples.IssuingCa, 77, PkiSamples.Now.AddDays(-1), PkiSamples.Now.AddDays(6),
            [(serial, PkiSamples.Now.AddDays(-2), reason)]);
        var issuer = PkiSamples.IssuingCa.Subject;
        return snapshot with
        {
            CrlLists = [.. snapshot.CrlLists.Select(l => l.Base?.Summary is { } summary && summary.Issuer == issuer
                ? l with { Base = new PkiCrl(crl, CrlSummary.Of(crl)), Delta = null }
                : l)],
        };
    }

    private static byte[] Sig((byte[] CertificateDer, HeldPrivateKey Key) issued)
    {
        using var key = issued.Key;
        using var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength);
        return SigContainer.Write(issued.CertificateDer, key.Pkcs8, password, forcePasswordChange: false);
    }

    private static KeyFileIssuance Issuance(ObjectPlan objectPlan) => objectPlan.Changes[0].CertificateAuthority!.Issuance!;

    private static Dictionary<CaTarget, CaRoles> Roles(params (CaTarget Ca, CaRoles Roles)[] roles) => roles.ToDictionary(r => r.Ca, r => r.Roles);

    /// <summary>A progress that reports on the caller's thread (<see cref="Progress{T}"/> posts to the thread pool).</summary>
    private sealed class SynchronousProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
