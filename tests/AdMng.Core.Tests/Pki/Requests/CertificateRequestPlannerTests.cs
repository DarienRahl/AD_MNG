using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Requests;

/// <summary>
/// <see cref="CertificateRequestPlanner"/> (docs/dev/p2b-certificate-issuance.md 6) on the sample PKI: the plan's shape and
/// <c>certreq</c> equivalent, every check before a CA call, and the password that no export holds.
/// </summary>
public sealed class CertificateRequestPlannerTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "admng-requests");

    private readonly ManualTimeProvider _time = new(PkiSamples.Now);
    private readonly FakeDirectoryBuilder _builder;
    private readonly FakeKeyFileStore _files;
    private PkiSnapshot? _snapshot;

    public CertificateRequestPlannerTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        var company = _builder.AddSampleCompany();
        _builder.AddCertificateRequestSample(company);
        _files = new FakeKeyFileStore(_time);
        _files.AddFolder(Folder);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Pfx => Path.Combine(Folder, "www.pfx");

    private async Task<PkiSnapshot> SnapshotAsync() =>
        _snapshot ??= await PkiOverviewReader.ReadAsync(_builder.Session, new PkiReadOptions { Time = _time }, null, Ct);

    private async Task<(CaTarget Ca, CertificateRequestPlanContext Context)> ContextAsync(CaRoles roles = CaRoles.Enroll)
    {
        var snapshot = await SnapshotAsync();
        var controllers = await PkiOverviewReader.ReadDomainControllersAsync(_builder.Session, Ct);
        var ca = CaTarget.Of(snapshot.EnterpriseCas.Single(c => c.Name == PkiSamples.IssuingCaName))!;
        return (ca, new CertificateRequestPlanContext(roles, snapshot, ProtectedNames.Of(_builder.Session.Info, controllers), PkiSamples.Now));
    }

    private async Task<CertificateTemplate> TemplateAsync(string cn) => (await SnapshotAsync()).Templates.Single(t => t.Cn == cn);

    private async Task<CertificateRequestPlanRequest> FileRequestAsync(byte[] der, string template = CertificateRequestTemplates.Server)
    {
        var (ca, _) = await ContextAsync();
        return new CertificateRequestPlanRequest(CertificateRequestKind.FromFile, ca, await TemplateAsync(template))
        {
            Request = CertificateRequestReader.Read(der).Request,
            Title = "Certyfikat",
        };
    }

    private async Task<CertificateRequestPlanRequest> ServerRequestAsync(params string[] names)
    {
        var (ca, _) = await ContextAsync();
        return new CertificateRequestPlanRequest(CertificateRequestKind.ServerKey, ca, await TemplateAsync(CertificateRequestTemplates.Server))
        {
            Names = [.. names.Select(n => ServerNames.Check(ServerNames.KindOf(n), n).Name!)],
            Subject = new ServerSubject { Organization = "Kontoso", Country = "PL" },
            PfxPath = Pfx,
            PfxPassword = PkiSamples.SamplePassword,
            Title = "Certyfikat",
        };
    }

    private async Task<CertificateRequestPlan> PlanAsync(CertificateRequestPlanRequest request, CaRoles roles = CaRoles.Enroll,
        Func<CertificateRequestPlanContext, CertificateRequestPlanContext>? change = null)
    {
        var (_, context) = await ContextAsync(roles);
        return await CertificateRequestPlanner.PlanAsync(_builder.Session, request, change?.Invoke(context) ?? context, _files, Ct);
    }

    private static IEnumerable<string> Errors(CertificateRequestPlan plan) =>
        plan.Plan.Objects.Single().Changes.Single().Issues.Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code);

    private static IEnumerable<string> Warnings(CertificateRequestPlan plan) =>
        plan.Plan.Objects.Single().Changes.Single().Issues.Where(i => i.Severity == IssueSeverity.Warning).Select(i => i.Code);

    [Fact]
    public async Task AFileRequest_IsOneStepOnTheCasEnrollmentService()
    {
        var der = RequestSamples.Web("www.contoso.test");

        var plan = await PlanAsync(await FileRequestAsync(der));

        var obj = Assert.Single(plan.Plan.Objects);
        var (ca, context) = await ContextAsync();
        Assert.Equal(context.Snapshot.EnterpriseCas.Single(c => c.Name == PkiSamples.IssuingCaName).Dn, obj.DistinguishedName);
        Assert.Equal(("www.contoso.test", ObjectKind.Unknown), (obj.DisplayName, obj.Kind));
        var step = Assert.Single(obj.Changes);
        Assert.Equal(ChangeAction.SubmitCertificateRequest, step.Action);
        Assert.Null(step.Password);
        Assert.Equal(CertificateRequestTemplates.Server, step.CertificateAuthority!.TemplateCn);
        Assert.Equal(der, step.CertificateAuthority.Request!.Pkcs10);
        Assert.Equal(ca, step.CertificateAuthority.Request.Ca);
        Assert.Empty(Errors(plan));
        Assert.Equal([IssueCodes.NotReversible], Warnings(plan));
        Assert.True(plan.Plan.OneAtATime);
        Assert.Null(plan.TypedConfirmation);
        Assert.Equal(1, plan.Plan.ExecutableCount);
        Assert.Empty(_files.Operations);

        var script = new PowerShellExporter().Export(plan.Plan, null);
        Assert.Contains($"certreq -submit -config '{ca.ConfigString}' -attrib 'CertificateTemplate:{CertificateRequestTemplates.Server}' 'request.req' 'certificate.cer'", script, StringComparison.Ordinal);
        Assert.DoesNotContain("#Requires", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AServerRequest_ChecksTheFolder_AndItsPasswordIsNeverExported()
    {
        var plan = await PlanAsync(await ServerRequestAsync("www.contoso.test", "10.0.0.7"));

        Assert.Empty(Errors(plan));
        var step = plan.Plan.Objects.Single().Changes.Single();
        Assert.Equal(PkiSamples.SamplePassword, step.Password);
        Assert.False(plan.Plan.ContainsPasswords);
        var request = step.CertificateAuthority!.Request!;
        Assert.Equal((2048, "www.contoso.test", Pfx), (request.KeySize, request.FriendlyName, request.PfxPath));
        Assert.NotEmpty(request.IssuerCandidates);
        Assert.Equal(PkiSamples.Now, request.RunTime);
        // The folder check writes the temporary file and deletes it.
        Assert.Equal(["Write " + Pfx + ".admng-tmp", "Delete " + Pfx + ".admng-tmp"], _files.Operations);
        Assert.Empty(_files.Files);

        var script = new PowerShellExporter().Export(plan.Plan, null);
        Assert.Contains("Set-Content -LiteralPath 'server.inf'", script, StringComparison.Ordinal);
        Assert.Contains("'Subject=\"CN=www.contoso.test, O=Kontoso, C=PL\"'", script, StringComparison.Ordinal);
        Assert.Contains("'_continue_=\"dns=www.contoso.test&\"'", script, StringComparison.Ordinal);
        Assert.Contains("'_continue_=\"ipaddress=10.0.0.7&\"'", script, StringComparison.Ordinal);
        Assert.Contains("certreq -new 'server.inf' 'server.req'", script, StringComparison.Ordinal);
        Assert.Contains("writes no .pfx", script, StringComparison.Ordinal);
        Assert.DoesNotContain(PkiSamples.SamplePassword, script, StringComparison.Ordinal);
        Assert.DoesNotContain(Folder, script, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWildcard_IsTyped_AndAWildcardOverADomainControllerIsSaid()
    {
        var plan = await PlanAsync(await ServerRequestAsync("*.contoso.test"));

        Assert.Equal("*.contoso.test", plan.TypedConfirmation);
        Assert.Empty(Errors(plan));
        Assert.Contains(RequestIssueCodes.WildcardName, Warnings(plan));
        Assert.Contains(RequestIssueCodes.WildcardCoversDomainController, Warnings(plan));

        var onlyInTheCommonName = await PlanAsync(await ServerRequestAsync("www.contoso.test") with { Subject = new ServerSubject { CommonName = "*.contoso.test" } });
        Assert.Equal("*.contoso.test", onlyInTheCommonName.TypedConfirmation);
        Assert.Contains(RequestIssueCodes.WildcardName, Warnings(onlyInTheCommonName));
    }

    [Fact]
    public async Task TheDomainAndTheDomainControllers_AreRefused()
    {
        Assert.Equal([RequestIssueCodes.DomainName], Errors(await PlanAsync(await FileRequestAsync(RequestSamples.Web("dc01.contoso.test")))));
        Assert.Equal([RequestIssueCodes.DomainName], Errors(await PlanAsync(await ServerRequestAsync("contoso.test"))));
    }

    [Fact]
    public async Task WhatTheTemplateDoesNotTake_IsAnErrorOfTheStep()
    {
        var plan = await PlanAsync(await FileRequestAsync(RequestSamples.Web("www.contoso.test"), CertificateRequestTemplates.ClientAndServer));

        Assert.Equal([RequestIssueCodes.TemplateAllowsSignIn], Errors(plan));
        Assert.Equal(0, plan.Plan.ExecutableCount);

        var ca = new FakeCertificateAuthority(_time);
        var result = await new BatchExecutor(new AdMng.Core.Audit.InMemoryAuditLog(), _time, caClient: ca)
            .ExecuteAsync(_builder.Session, plan.Plan, null, null, Ct);
        Assert.Equal(ObjectResultStatus.Skipped, result.Objects.Single().Status);
        Assert.Empty(ca.Calls);
    }

    [Fact]
    public async Task ATemplateOfAnotherCa_TheRole_AndTheCa_AreChecked()
    {
        var request = await FileRequestAsync(RequestSamples.Web("www.contoso.test"));
        var snapshot = await SnapshotAsync();
        var root = CaTarget.Of(snapshot.EnterpriseCas.Single(c => c.Name == PkiSamples.RootCaName))!;

        var plan = await PlanAsync(request with { Ca = root }, roles: CaRoles.Officer, change: c => c with
        {
            Availability = new CaClientAvailability(CaClientState.NoWindowsLogon),
        });

        Assert.Equal([CaIssueCodes.Unavailable, CaIssueCodes.RoleMissing, RequestIssueCodes.TemplateNotPublished], Errors(plan));
    }

    [Fact]
    public async Task TheSmallKey_NamesTheMinimum()
    {
        var request = await FileRequestAsync(RequestSamples.Web("www.contoso.test"));

        var plan = await PlanAsync(request with { Template = request.Template with { MinimalKeySize = 4096 } });

        var issue = Assert.Single(plan.Plan.Objects.Single().Changes.Single().Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Equal((RequestIssueCodes.TemplateKeyTooSmall, "4096"), (issue.Code, Assert.Single(issue.Arguments)));
    }

    [Fact]
    public async Task ServerNames_Subject_Password_AndFile_AreChecked()
    {
        var request = await ServerRequestAsync("www.contoso.test");

        Assert.Equal([RequestIssueCodes.NoServerName, RequestIssueCodes.SubjectInvalid, KeyFileIssueCodes.TypedPasswordRefused, RequestIssueCodes.NoPfxFile],
            Errors(await PlanAsync(request with
            {
                Names = [],
                Subject = new ServerSubject { CommonName = "portal", Country = "Polska" },
                PfxPassword = "krótkie",
                PfxPath = null,
            })));
        Assert.Null((await PlanAsync(request with { PfxPassword = "krótkie" })).Plan.Objects.Single().Changes.Single().Password);
        Assert.Equal([RequestIssueCodes.NamesInvalid],
            Errors(await PlanAsync(request with { Names = [new ServerName(ServerNameKind.Dns, "www_contoso.test")] })));
        Assert.Equal([RequestIssueCodes.PfxPathNotFull], Errors(await PlanAsync(request with { PfxPath = "www.pfx" })));
        Assert.Equal(
            [RequestIssueCodes.PfxPathNotFull],
            Errors(await PlanAsync(request with { PfxPath = Folder + Path.DirectorySeparatorChar })));
        Assert.Equal([RequestIssueCodes.PfxPathInvalid], Errors(await PlanAsync(request with { PfxPath = Path.Combine(Folder, "CON.pfx") })));
        var missing = await PlanAsync(request with { PfxPath = Path.Combine(Folder, "brak", "www.pfx") });
        var issue = Assert.Single(missing.Plan.Objects.Single().Changes.Single().Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Equal((RequestIssueCodes.PfxFolderNotWritable, "NotFound"), (issue.Code, Assert.Single(issue.Arguments)));
    }

    [Fact]
    public async Task AnExistingPfx_And3Des_AreWarnings()
    {
        _files.AddFile(Pfx, [1, 2, 3]);

        var plan = await PlanAsync(await ServerRequestAsync("www.contoso.test") with { PfxEncryption = KeyFilePfxEncryption.TripleDesSha1 });

        Assert.Empty(Errors(plan));
        Assert.Contains(RequestIssueCodes.PfxRenamed, Warnings(plan));
        Assert.Contains(KeyFileIssueCodes.TripleDes, Warnings(plan));
        Assert.Equal([1, 2, 3], _files.Content(Pfx)!);
    }

    [Fact]
    public async Task TheRecords_PrintNoNameAndNoPassword()
    {
        var request = await ServerRequestAsync("www.contoso.test");
        var plan = await PlanAsync(request);
        var step = plan.Plan.Objects.Single().Changes.Single();

        foreach (var text in new[] { request.ToString(), plan.ToString(), step.ToString(), step.CertificateAuthority!.Request!.ToString() })
        {
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(PkiSamples.SamplePassword, text, StringComparison.Ordinal);
            Assert.DoesNotContain("admng-requests", text, StringComparison.Ordinal);
        }
    }
}
