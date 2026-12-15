using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki;

/// <summary>
/// Which templates can sign issuance on behalf of others (docs/dev/p-certificate-services.md 3.3, <i>The CA and the
/// template</i>): schema ≥ 2, one authorized signature with <i>Certificate Request Agent</i>, an exportable RSA key, published by
/// an enterprise CA; the warnings repeated in the preview; the templates of the key-file sample read through the P1 reader.
/// </summary>
public sealed class SigningTemplateFitTests
{
    private static readonly Guid SigningGuid = new("4c1b2a3d-5e6f-4a70-8b91-a2b3c4d5e6f7");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CertificateTemplate Fitting() => new()
    {
        Dn = "CN=Podpis-Dokumentów,CN=Certificate Templates,CN=Public Key Services,CN=Services," + PkiSamples.ConfigurationDn,
        ObjectGuid = SigningGuid,
        Cn = "Podpis-Dokumentów",
        DisplayName = "Podpis dokumentów",
        SchemaVersion = 2,
        Revision = 100,
        MinorRevision = 3,
        Oid = PkiSamples.ForestOid + ".1.61",
        Ekus = [EoboRequestBuilder.DocumentSigningOid, EoboRequestBuilder.SecureEmailOid],
        ApplicationPolicies = [EoboRequestBuilder.DocumentSigningOid, EoboRequestBuilder.SecureEmailOid],
        KeyUsage = [0xC0, 0x00],
        NameFlag = 0xA6000000,
        PrivateKeyFlag = 0x01010010,
        RaSignatures = 1,
        RaApplicationPolicies = [PkiFlags.CertificateRequestAgent],
        MinimalKeySize = 2048,
    };

    [Fact]
    public void Evaluate_TheFittingTemplate_IsSelectable_WithoutWarnings()
    {
        var fit = SigningTemplateFit.Evaluate(Fitting());

        Assert.True(fit.IsSelectable);
        Assert.Empty(fit.Blockers);
        Assert.Equal(SigningTemplateWarnings.None, fit.Warnings);
        Assert.Equal("Podpis-Dokumentów", fit.TemplateCn);
        Assert.Empty(fit.Cas);
        Assert.DoesNotContain("Podpis", fit.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Evaluate_ASchemaOneTemplate_ListsEveryBlockerThatApplies()
    {
        var fit = SigningTemplateFit.Evaluate(Fitting() with { SchemaVersion = 1, RaSignatures = 0, RaApplicationPolicies = [], PrivateKeyFlag = 0 });

        Assert.False(fit.IsSelectable);
        Assert.Equal(
            [SigningTemplateBlocker.SchemaVersion, SigningTemplateBlocker.AuthorizedSignatures, SigningTemplateBlocker.NoRequestAgentPolicy, SigningTemplateBlocker.KeyNotExportable],
            fit.Blockers);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Evaluate_AnyOtherNumberOfAuthorizedSignatures_IsABlocker(int signatures)
    {
        var fit = SigningTemplateFit.Evaluate(Fitting() with { RaSignatures = signatures });

        Assert.Equal([SigningTemplateBlocker.AuthorizedSignatures], fit.Blockers);
    }

    [Fact]
    public void Evaluate_ASignatureWithAnotherPolicy_IsABlocker()
    {
        var fit = SigningTemplateFit.Evaluate(Fitting() with { RaApplicationPolicies = [PkiFlags.ClientAuthentication] });

        Assert.Equal([SigningTemplateBlocker.NoRequestAgentPolicy], fit.Blockers);
    }

    [Fact]
    public void Evaluate_AKeyThatCannotBeExported_IsABlocker()
    {
        var fit = SigningTemplateFit.Evaluate(Fitting() with { PrivateKeyFlag = 0x01010000 });

        Assert.Equal([SigningTemplateBlocker.KeyNotExportable], fit.Blockers);
    }

    [Theory]
    [InlineData("ECDSA_P256", false)]
    [InlineData("ECDH_P384", false)]
    [InlineData("RSA", true)]
    [InlineData("rsa", true)]
    [InlineData(null, true)]
    public void Evaluate_OnlyRsaKeys_AreSupported(string? algorithm, bool rsa)
    {
        var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (algorithm is not null)
        {
            settings[SigningTemplateFit.AsymmetricAlgorithmSetting] = algorithm;
        }

        var template = Fitting() with { SchemaVersion = 4, CryptoSettings = settings };

        Assert.Equal(rsa, SigningTemplateFit.IsRsa(template));
        Assert.Equal(rsa ? [] : [SigningTemplateBlocker.NotRsa], SigningTemplateFit.Evaluate(template).Blockers);
    }

    [Fact]
    public void Evaluate_TheWarnings_AreReported_AndTheTemplateStaysSelectable()
    {
        var fit = SigningTemplateFit.Evaluate(Fitting() with
        {
            NameFlag = 0x1,
            EnrollmentFlag = 0x2,
            KeyUsage = [0xA0, 0x00],
            Ekus = [PkiFlags.ClientAuthentication],
            ApplicationPolicies = [PkiFlags.ClientAuthentication],
        });

        Assert.True(fit.IsSelectable);
        Assert.Equal(
            SigningTemplateWarnings.SubjectSuppliedInRequest | SigningTemplateWarnings.ManagerApproval | SigningTemplateWarnings.KeyEncipherment
                | SigningTemplateWarnings.NoSigningEku,
            fit.Warnings);
    }

    [Fact]
    public void Evaluate_SecureEmailAlone_IsASigningPurpose_ButAnyPurposeOrNoEku_IsNot()
    {
        Assert.Equal(SigningTemplateWarnings.None,
            SigningTemplateFit.Evaluate(Fitting() with { Ekus = [], ApplicationPolicies = [EoboRequestBuilder.SecureEmailOid] }).Warnings);
        Assert.Equal(SigningTemplateWarnings.NoSigningEku,
            SigningTemplateFit.Evaluate(Fitting() with { Ekus = [PkiFlags.AnyPurpose], ApplicationPolicies = [] }).Warnings);
        Assert.Equal(SigningTemplateWarnings.NoSigningEku, SigningTemplateFit.Evaluate(Fitting() with { Ekus = [], ApplicationPolicies = [] }).Warnings);
    }

    [Fact]
    public void Evaluate_TheSnapshot_AddsThePublishingCas_NotPublished_AndTheFindings()
    {
        var published = Fitting();
        var unpublished = Fitting() with { Cn = "Podpis-Nieopublikowany", ObjectGuid = Guid.NewGuid(), Dn = "CN=Podpis-Nieopublikowany" };
        var withoutHost = Fitting() with { Cn = "Podpis-Bez-Hosta", ObjectGuid = Guid.NewGuid(), Dn = "CN=Podpis-Bez-Hosta" };
        var snapshot = PkiSnapshot.Empty(PkiSamples.ConfigurationDn, PkiSamples.Now) with
        {
            Templates = [published, unpublished, withoutHost],
            EnterpriseCas =
            [
                Service(PkiSamples.IssuingCaName, PkiSamples.IssuingCaHost, published.Cn),
                Service(PkiSamples.RootCaName, PkiSamples.RootCaHost, published.Cn),
                Service("Urząd bez hosta", null, withoutHost.Cn),
            ],
        };
        var findings = new PkiEscResult(
        [
            new PkiFinding(PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiFindingSeverity.High, PkiFindingArea.Template, SigningGuid, []),
            new PkiFinding(PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiFindingSeverity.High, PkiFindingArea.CertificationAuthority, unpublished.ObjectGuid, []),
        ]);

        var results = SigningTemplateFit.Evaluate(snapshot, findings);

        Assert.Equal([published.Cn, unpublished.Cn, withoutHost.Cn], results.Select(r => r.TemplateCn));
        Assert.True(results[0].IsSelectable);
        Assert.Equal(SigningTemplateWarnings.EscFindings, results[0].Warnings);
        Assert.Equal([new CaTarget(PkiSamples.IssuingCaHost, PkiSamples.IssuingCaName), new CaTarget(PkiSamples.RootCaHost, PkiSamples.RootCaName)], results[0].Cas);
        Assert.Equal([SigningTemplateBlocker.NotPublished], results[1].Blockers);
        Assert.Equal(SigningTemplateWarnings.None, results[1].Warnings);
        Assert.Equal([SigningTemplateBlocker.NotPublished], results[2].Blockers);
        Assert.Empty(results[2].Cas);
        Assert.All(SigningTemplateFit.Evaluate(snapshot, null), r => Assert.False(r.Warnings.HasFlag(SigningTemplateWarnings.EscFindings)));
    }

    [Fact]
    public async Task Evaluate_TheKeyFileSample_GivesEachTemplateItsBlockersAndWarnings()
    {
        var builder = new FakeDirectoryBuilder();
        var sample = builder.AddKeyFileSample(builder.AddSampleCompany());
        var snapshot = await PkiOverviewReader.ReadAsync(builder.Session, new PkiReadOptions(), null, Ct);

        var results = SigningTemplateFit.Evaluate(snapshot, null).ToDictionary(r => r.TemplateCn, StringComparer.Ordinal);

        var issuing = new CaTarget(PkiSamples.IssuingCaHost, PkiSamples.IssuingCaName);
        Assert.True(results[KeyFileTemplates.Signing].IsSelectable);
        Assert.Equal(SigningTemplateWarnings.None, results[KeyFileTemplates.Signing].Warnings);
        Assert.Equal([issuing], results[KeyFileTemplates.Signing].Cas);
        Assert.Equal(
            [SigningTemplateBlocker.AuthorizedSignatures, SigningTemplateBlocker.NoRequestAgentPolicy],
            results[KeyFileTemplates.SigningWithoutAgent].Blockers);
        Assert.Equal([SigningTemplateBlocker.KeyNotExportable], results[KeyFileTemplates.SigningKeyNotExportable].Blockers);
        Assert.Equal([SigningTemplateBlocker.NotRsa], results[KeyFileTemplates.SigningEcc].Blockers);
        Assert.True(results[KeyFileTemplates.SigningSubjectInRequest].IsSelectable);
        Assert.Equal(SigningTemplateWarnings.SubjectSuppliedInRequest, results[KeyFileTemplates.SigningSubjectInRequest].Warnings);
        Assert.Equal(
            [SigningTemplateBlocker.AuthorizedSignatures, SigningTemplateBlocker.NoRequestAgentPolicy, SigningTemplateBlocker.KeyNotExportable],
            results[KeyFileTemplates.AgentWithoutApproval].Blockers);
        Assert.True(results[KeyFileTemplates.AgentWithoutApproval].Warnings.HasFlag(SigningTemplateWarnings.NoSigningEku));

        // The P1 templates: schema 1 and the unpublished ESC1 template are not selectable.
        Assert.Contains(SigningTemplateBlocker.SchemaVersion, results[PublicKeyTemplates.User].Blockers);
        Assert.Contains(SigningTemplateBlocker.NotPublished, results[PublicKeyTemplates.Esc1NotPublished].Blockers);
        Assert.Equal(KeyFileTemplates.All.Count, sample.Templates.Count);
        Assert.Single(results.Values, r => r.IsSelectable && r.Warnings == SigningTemplateWarnings.None);
    }

    private static PkiEnrollmentService Service(string name, string? host, params string[] templates) =>
        new("CN=" + name + ",CN=Enrollment Services", Guid.NewGuid(), name, name, host, null, null, [], templates, [], false);
}
