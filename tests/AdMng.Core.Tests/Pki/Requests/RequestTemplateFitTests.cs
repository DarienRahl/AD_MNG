using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Requests;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Requests;

/// <summary>Every blocker and warning of <see cref="RequestTemplateFit"/> (docs/dev/p2b-certificate-issuance.md 4).</summary>
public sealed class RequestTemplateFitTests
{
    private static readonly RequestFacts File = new(CertificateRequestKind.FromFile) { KeySize = 2048 };
    private static readonly RequestFacts Server = new(CertificateRequestKind.ServerKey);

    /// <summary>A schema-2 server template that takes both kinds.</summary>
    private static CertificateTemplate Template() => new()
    {
        Dn = "CN=Serwer,CN=Certificate Templates",
        Cn = "Serwer",
        Oid = "1.3.6.1.4.1.311.21.8.1",
        SchemaVersion = 2,
        NameFlag = 0x1,
        PrivateKeyFlag = 0x01010010,
        Ekus = [PkiSamples.ServerAuthentication],
        ApplicationPolicies = [PkiSamples.ServerAuthentication],
        MinimalKeySize = 2048,
    };

    private static IReadOnlyList<RequestTemplateBlocker> Blockers(CertificateTemplate template, RequestFacts facts) =>
        RequestTemplateFit.Evaluate(template, facts).Blockers;

    [Fact]
    public void AServerTemplate_TakesBothKinds()
    {
        Assert.Empty(Blockers(Template(), File));
        Assert.Empty(Blockers(Template(), Server));
    }

    [Fact]
    public void EveryBlocker_IsListed()
    {
        Assert.Equal([RequestTemplateBlocker.NamesFromDirectory], Blockers(Template() with { NameFlag = 0x10000 }, File));
        Assert.Equal([RequestTemplateBlocker.CertificationAuthority], Blockers(Template() with { GeneralFlag = 0x80 }, File));
        Assert.Equal([RequestTemplateBlocker.CertificationAuthority], Blockers(Template() with { GeneralFlag = 0x800 }, File));
        Assert.Equal([RequestTemplateBlocker.AuthorizedSignatures], Blockers(Template() with { RaSignatures = 1 }, File));
        Assert.Equal([RequestTemplateBlocker.KeyAlgorithm], Blockers(Template(), File with { KeyAlgorithm = RequestKeyAlgorithm.Ecdsa, KeySize = 256 }));
        Assert.Equal([RequestTemplateBlocker.KeyTooSmall], Blockers(Template() with { MinimalKeySize = 4096 }, File));
        Assert.Equal([RequestTemplateBlocker.KeyTooSmall], Blockers(Template() with { MinimalKeySize = 32768 }, Server));
        Assert.Equal([RequestTemplateBlocker.OtherTemplateNamed], Blockers(Template(), File with { NamedTemplate = new([], ["Inny"]) }));
        Assert.Equal([RequestTemplateBlocker.OtherTemplateNamed], Blockers(Template(), File with { NamedTemplate = new(["1.2.3"], []) }));
        Assert.Empty(Blockers(Template(), File with { NamedTemplate = new(["1.3.6.1.4.1.311.21.8.1"], ["serwer"]) }));
        Assert.Equal([RequestTemplateBlocker.ApplicationPoliciesOnVersion1],
            Blockers(Template() with { SchemaVersion = 1, ApplicationPolicies = [] }, File with { CarriesApplicationPolicies = true }));
        Assert.Equal([RequestTemplateBlocker.NotServerTemplate],
            Blockers(Template() with { Ekus = [PkiSamples.SecureEmail], ApplicationPolicies = [] }, Server));
        Assert.Equal([RequestTemplateBlocker.ManagerApproval], Blockers(Template() with { EnrollmentFlag = 0x2 }, Server));
        Assert.Equal([RequestTemplateBlocker.KeyNotExportable], Blockers(Template() with { PrivateKeyFlag = 0x01010000 }, Server));
        Assert.Empty(Blockers(Template() with { PrivateKeyFlag = 0x01010000, EnrollmentFlag = 0x2 }, File));
    }

    public static TheoryData<string> SignInPurposes => new(
        PkiSamples.ClientAuthentication, PkiSamples.SmartCardLogon, "1.3.6.1.5.2.3.4", PkiSamples.KdcAuthentication,
        PkiSamples.CertificateRequestAgent, PkiSamples.AnyPurpose);

    [Theory]
    [MemberData(nameof(SignInPurposes))]
    public void APurposeThatSignsIn_InEitherList_IsRefused(string purpose)
    {
        Assert.Equal([RequestTemplateBlocker.AllowsSignIn],
            Blockers(Template() with { Ekus = [PkiSamples.ServerAuthentication, purpose] }, File));
        Assert.Equal([RequestTemplateBlocker.AllowsSignIn],
            Blockers(Template() with { ApplicationPolicies = [PkiSamples.ServerAuthentication, purpose] }, File));
    }

    [Fact]
    public void NoPurpose_IsRefused() =>
        Assert.Equal([RequestTemplateBlocker.AllowsSignIn], Blockers(Template() with { Ekus = [], ApplicationPolicies = [] }, File));

    [Fact]
    public void TheKeyAlgorithm_FollowsTheTemplate()
    {
        var ecc = Template() with
        {
            SchemaVersion = 4,
            MinimalKeySize = 256,
            CryptoSettings = new Dictionary<string, string> { ["msPKI-Asymmetric-Algorithm"] = "ECDSA_P256" },
        };

        Assert.Equal(RequestKeyAlgorithm.Ecdsa, RequestTemplateFit.RequiredAlgorithm(ecc));
        Assert.Empty(Blockers(ecc, File with { KeyAlgorithm = RequestKeyAlgorithm.Ecdsa, KeySize = 256 }));
        Assert.Equal([RequestTemplateBlocker.KeyAlgorithm], Blockers(ecc, File));
        Assert.Equal([RequestTemplateBlocker.KeyAlgorithm], Blockers(ecc, Server));
    }

    [Fact]
    public void TheWarnings_SayWhatTheOperatorShouldKnow()
    {
        var facts = RequestFacts.Of(CertificateRequestReader.Read(RequestSamples.Pkcs10("CN=*.contoso.test")).Request!);
        var approval = RequestTemplateFit.Evaluate(Template() with { EnrollmentFlag = 0x2 }, facts, hasEscFindings: true);

        Assert.True(approval.IsSelectable);
        Assert.Equal(
            RequestTemplateWarnings.ManagerApproval | RequestTemplateWarnings.Wildcard | RequestTemplateWarnings.NoAlternativeName
                | RequestTemplateWarnings.EscFindings,
            approval.Warnings);
        var mail = RequestFacts.Of(CertificateRequestReader.Read(RequestSamples.Pkcs10(configure: r =>
            r.CertificateExtensions.Add(RequestSamples.San(s => s.AddEmailAddress("web@contoso.test"))))).Request!);
        Assert.Equal(RequestTemplateWarnings.EmailOrUriNames, RequestTemplateFit.Evaluate(Template(), mail).Warnings);
        Assert.Equal(RequestTemplateWarnings.Wildcard,
            RequestTemplateFit.Evaluate(Template(), RequestFacts.Server([new ServerName(ServerNameKind.Dns, "*.contoso.test")])).Warnings);
    }

    [Fact]
    public async Task TheCasTemplates_OfTheSample_AreEvaluated()
    {
        var builder = new FakeDirectoryBuilder();
        var company = builder.AddSampleCompany();
        builder.AddCertificateRequestSample(company);
        var snapshot = await PkiOverviewReader.ReadAsync(
            builder.Session, new PkiReadOptions { Time = new ManualTimeProvider(PkiSamples.Now) }, null, TestContext.Current.CancellationToken);
        var ca = CaTarget.Of(snapshot.EnterpriseCas.Single(c => c.Name == PkiSamples.IssuingCaName))!;

        var results = RequestTemplateFit.ForCa(snapshot, ca, Server, findings: null);

        var byName = results.ToDictionary(r => r.Template.Cn, r => r);
        Assert.True(byName[CertificateRequestTemplates.Server].IsSelectable);
        Assert.Equal([RequestTemplateBlocker.KeyNotExportable], byName[CertificateRequestTemplates.ServerNotExportable].Blockers);
        Assert.Equal([RequestTemplateBlocker.ManagerApproval], byName[CertificateRequestTemplates.ServerWithApproval].Blockers);
        Assert.Equal([RequestTemplateBlocker.KeyAlgorithm], byName[CertificateRequestTemplates.ServerEcc].Blockers);
        Assert.Equal([RequestTemplateBlocker.AllowsSignIn], byName[CertificateRequestTemplates.ClientAndServer].Blockers);
        Assert.DoesNotContain(PublicKeyTemplates.SubCa, byName.Keys);
        Assert.DoesNotContain(CertificateRequestTemplates.Server, byName[CertificateRequestTemplates.Server].ToString(), StringComparison.Ordinal);
    }
}
