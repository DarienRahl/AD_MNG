using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Issuance;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Issuance;

/// <summary>
/// The operator's enrollment-agent certificates (docs/dev/p-certificate-services.md 3.3, <i>The agent certificate</i>): which
/// certificate is a candidate (EKU or application policy, a key; its validity, the chain to AD built like P1 and the revocation
/// state as states) and the automatic choice (the remembered thumbprint, then the operator's mail, else the UPN – one
/// certificate in both stores counting once; several or none: the picker).
/// </summary>
public sealed class EnrollmentAgentsTests
{
    private const string OperatorMail = "operator.it@contoso.test";
    private const string OperatorUpn = "operator.it@contoso.test.upn";

    private static readonly PkiTrustMaterial Trust = new([PkiSamples.RootCaDer], [PkiSamples.IssuingCaDer], []);

    [Fact]
    public void Evaluate_AnAgentCertificateWithItsKey_IsATrustedCandidate()
    {
        using var certificate = Agent(subjectEmail: OperatorMail);

        var candidate = EnrollmentAgentCandidates.Evaluate(certificate, EnrollmentAgentLocation.CurrentUser, Trust, CrlRevocationIndex.Empty(PkiSamples.Now), PkiSamples.Now);

        Assert.NotNull(candidate);
        Assert.Equal(certificate.Thumbprint, candidate.Agent.Thumbprint);
        Assert.Equal(EnrollmentAgentLocation.CurrentUser, candidate.Agent.Location);
        Assert.Equal(EnrollmentAgentChain.Trusted, candidate.Chain);
        Assert.Equal(OperatorMail, candidate.SubjectEmail);
        Assert.Same(RevocationStatus.UnknownNoCrl, candidate.Revocation);
        Assert.False(candidate.IsHardwareKey);
        Assert.False(candidate.NeedsElevation);
        Assert.DoesNotContain(OperatorMail, candidate.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Evaluate_TheApplicationPolicyAlone_IsEnough()
    {
        using var certificate = Agent(eku: false, applicationPolicy: true);

        Assert.NotNull(EnrollmentAgentCandidates.Evaluate(certificate, EnrollmentAgentLocation.LocalMachine, Trust, null, PkiSamples.Now));
    }

    [Fact]
    public void Evaluate_WithoutRoots_DoesNotCheckTheChain_AndAnotherRootIsUntrusted()
    {
        using var certificate = Agent();
        using var otherRoot = PkiSamples.Issue(new PkiCertificateOptions
        {
            CommonName = "Obcy urząd główny",
            SerialNumber = 0x0F01,
            NotBefore = PkiSamples.Now.AddYears(-1),
            NotAfter = PkiSamples.Now.AddYears(5),
            IsCa = true,
            Rsa = true,
        });

        var notChecked = EnrollmentAgentCandidates.Evaluate(certificate, EnrollmentAgentLocation.CurrentUser, PkiTrustMaterial.Empty, null, PkiSamples.Now);
        var untrusted = EnrollmentAgentCandidates.Evaluate(
            certificate, EnrollmentAgentLocation.CurrentUser, new PkiTrustMaterial([otherRoot.RawData], [PkiSamples.IssuingCaDer], []), null, PkiSamples.Now);

        Assert.Equal(EnrollmentAgentChain.NotChecked, notChecked?.Chain);
        Assert.Null(notChecked?.Revocation);
        Assert.Equal(EnrollmentAgentChain.Untrusted, untrusted?.Chain);
    }

    [Fact]
    public void Evaluate_NoAgentEku_OrNoKey_IsNoCandidate()
    {
        using var noEku = Agent(eku: false);
        using var withKey = Agent();
        using var noKey = X509CertificateLoader.LoadCertificate(withKey.RawData);

        Assert.Null(EnrollmentAgentCandidates.Evaluate(noEku, EnrollmentAgentLocation.CurrentUser, Trust, null, PkiSamples.Now));
        Assert.Null(EnrollmentAgentCandidates.Evaluate(noKey, EnrollmentAgentLocation.CurrentUser, Trust, null, PkiSamples.Now));
    }

    [Fact]
    public void Evaluate_OutsideItsValidity_IsACandidateWithItsState_ThatIsNeverUsable()
    {
        using var agent = Agent(subjectEmail: OperatorMail);

        var valid = EnrollmentAgentCandidates.Evaluate(agent, EnrollmentAgentLocation.CurrentUser, Trust, null, PkiSamples.Now);
        var notYetValid = EnrollmentAgentCandidates.Evaluate(agent, EnrollmentAgentLocation.CurrentUser, Trust, null, agent.NotBefore.ToUniversalTime().AddSeconds(-1));
        var expired = EnrollmentAgentCandidates.Evaluate(agent, EnrollmentAgentLocation.CurrentUser, Trust, null, agent.NotAfter.ToUniversalTime().AddSeconds(1));

        Assert.Equal(EnrollmentAgentValidity.Valid, valid?.Validity);
        Assert.Equal(EnrollmentAgentValidity.NotYetValid, notYetValid?.Validity);
        Assert.Equal(EnrollmentAgentValidity.Expired, expired?.Validity);
        // The leaf's own validity does not break its chain (P1's rule): the state says why it cannot sign.
        Assert.Equal(EnrollmentAgentChain.Trusted, expired?.Chain);
        Assert.True(EnrollmentAgentSelection.IsUsable(valid!));
        Assert.False(EnrollmentAgentSelection.IsUsable(notYetValid!));
        Assert.False(EnrollmentAgentSelection.IsUsable(expired!));
        Assert.Null(EnrollmentAgentSelection.Choose([expired!], expired!.Agent.Thumbprint, OperatorMail, null));
        Assert.Contains("Expired", expired.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Choose_TheOneCandidateOfTheOperatorsMail_InTheSubjectOrTheSan()
    {
        var bySubject = Candidate("A1", subjectEmail: " Operator.IT@contoso.test ");
        var bySan = Candidate("B2", sanEmail: OperatorMail);
        var other = Candidate("C3", subjectEmail: "jan.kowalski@contoso.test");

        Assert.Same(bySubject, EnrollmentAgentSelection.Choose([other, bySubject], null, OperatorMail, null));
        Assert.Same(bySan, EnrollmentAgentSelection.Choose([bySan, other], null, OperatorMail, OperatorUpn));
        Assert.Null(EnrollmentAgentSelection.Choose([bySubject, bySan, other], null, OperatorMail, null));
    }

    [Fact]
    public void Choose_TheUpn_OnlyWhenTheMailMatchesNone()
    {
        var byUpn = Candidate("A1", sanUpn: OperatorUpn);
        var byMail = Candidate("B2", subjectEmail: OperatorMail);

        Assert.Same(byUpn, EnrollmentAgentSelection.Choose([byUpn], null, OperatorMail, OperatorUpn));
        Assert.Same(byMail, EnrollmentAgentSelection.Choose([byUpn, byMail], null, OperatorMail, OperatorUpn));
        Assert.Same(byUpn, EnrollmentAgentSelection.Choose([byUpn, byMail], null, null, OperatorUpn));
        Assert.Null(EnrollmentAgentSelection.Choose([byUpn], null, OperatorMail, null));
    }

    [Fact]
    public void Choose_TheRememberedThumbprintFirst_WhenItIsStillUsable()
    {
        var mine = Candidate("A1", subjectEmail: OperatorMail);
        var remembered = Candidate("B2");
        var rememberedMachine = remembered with { Agent = remembered.Agent with { Location = EnrollmentAgentLocation.LocalMachine } };

        Assert.Same(remembered, EnrollmentAgentSelection.Choose([mine, rememberedMachine, remembered], "b2", OperatorMail, null));
        Assert.Same(mine, EnrollmentAgentSelection.Choose([mine, remembered with { Chain = EnrollmentAgentChain.Untrusted }], "B2", OperatorMail, null));
        Assert.Same(mine, EnrollmentAgentSelection.Choose([mine, remembered], "D4", OperatorMail, null));
    }

    [Fact]
    public void Choose_OneCertificateInBothStores_IsOneMatch_ItsCurrentUserCopy()
    {
        var machine = Candidate("A1", subjectEmail: OperatorMail, location: EnrollmentAgentLocation.LocalMachine);
        var user = Candidate("a1", subjectEmail: OperatorMail);
        var byUpnMachine = Candidate("B2", sanUpn: OperatorUpn, location: EnrollmentAgentLocation.LocalMachine);
        var byUpnUser = Candidate("B2", sanUpn: OperatorUpn);
        var another = Candidate("C3", sanEmail: OperatorMail);

        Assert.Same(user, EnrollmentAgentSelection.Choose([machine, user], null, OperatorMail, null));
        Assert.Same(byUpnUser, EnrollmentAgentSelection.Choose([byUpnMachine, byUpnUser], null, OperatorMail, OperatorUpn));
        Assert.Same(machine, EnrollmentAgentSelection.Choose([machine, user with { Chain = EnrollmentAgentChain.Untrusted }], null, OperatorMail, null));
        Assert.Null(EnrollmentAgentSelection.Choose([machine, user, another], null, OperatorMail, null));
    }

    [Fact]
    public void Choose_NeverAnUnusableCandidate_AndNoChoiceByElimination()
    {
        var untrusted = Candidate("A1", subjectEmail: OperatorMail) with { Chain = EnrollmentAgentChain.Untrusted };
        var revoked = Candidate("B2", subjectEmail: OperatorMail) with { Revocation = new RevocationStatus(RevocationState.Revoked) };
        var elevated = Candidate("C3", subjectEmail: OperatorMail) with { NeedsElevation = true };
        var expired = Candidate("F6", subjectEmail: OperatorMail) with { Validity = EnrollmentAgentValidity.Expired };
        var unknownRevocation = Candidate("D4", subjectEmail: OperatorMail) with { Revocation = RevocationStatus.UnknownNoCrl, Chain = EnrollmentAgentChain.NotChecked };
        var someoneElses = Candidate("E5", subjectEmail: "jan.kowalski@contoso.test");

        Assert.Null(EnrollmentAgentSelection.Choose([untrusted, revoked, elevated, expired], "A1", OperatorMail, OperatorUpn));
        Assert.Same(unknownRevocation, EnrollmentAgentSelection.Choose([untrusted, revoked, elevated, expired, unknownRevocation], null, OperatorMail, null));
        Assert.Null(EnrollmentAgentSelection.Choose([someoneElses], null, OperatorMail, OperatorUpn));
        Assert.Null(EnrollmentAgentSelection.Choose([someoneElses], null, null, null));
        Assert.Null(EnrollmentAgentSelection.Choose([], "A1", OperatorMail, OperatorUpn));
        Assert.False(EnrollmentAgentSelection.IsUsable(elevated));
        Assert.True(EnrollmentAgentSelection.IsUsable(unknownRevocation));
    }

    private static EnrollmentAgentCandidate Candidate(
        string thumbprint,
        string? subjectEmail = null,
        string? sanEmail = null,
        string? sanUpn = null,
        EnrollmentAgentLocation location = EnrollmentAgentLocation.CurrentUser) => new(
        new EnrollmentAgentRef(thumbprint, location),
        new CertificateSummary
        {
            SanEmail = sanEmail is null ? [] : [sanEmail],
            SanUpn = sanUpn is null ? [] : [sanUpn],
            Ekus = [PkiFlags.CertificateRequestAgent],
        })
    {
        SubjectEmail = subjectEmail,
        Chain = EnrollmentAgentChain.Trusted,
    };

    /// <summary>An agent certificate issued by the sample issuing CA (RSA, with its key), valid around <see cref="PkiSamples.Now"/>.</summary>
    private static X509Certificate2 Agent(string? subjectEmail = null, bool eku = true, bool applicationPolicy = false)
    {
        using var key = RSA.Create(2048);
        var name = new X500DistinguishedNameBuilder();
        name.AddCommonName("Operator IT");
        if (subjectEmail is not null)
        {
            name.AddEmailAddress(subjectEmail);
        }

        var request = new CertificateRequest(name.Build(), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, critical: true));
        if (eku)
        {
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(PkiFlags.CertificateRequestAgent)], critical: false));
        }

        if (applicationPolicy)
        {
            // Application policies (1.3.6.1.4.1.311.21.10): SEQUENCE OF SEQUENCE { policyIdentifier }.
            var writer = new System.Formats.Asn1.AsnWriter(System.Formats.Asn1.AsnEncodingRules.DER);
            using (writer.PushSequence())
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(PkiFlags.CertificateRequestAgent);
            }

            request.CertificateExtensions.Add(new X509Extension("1.3.6.1.4.1.311.21.10", writer.Encode(), critical: false));
        }

        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(PkiSamples.IssuingCa, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        using var issuerKey = PkiSamples.IssuingCa.GetRSAPrivateKey()!;
        using var certificate = request.Create(
            PkiSamples.IssuingCa.SubjectName,
            X509SignatureGenerator.CreateForRSA(issuerKey, RSASignaturePadding.Pkcs1),
            PkiSamples.Now.AddDays(-30),
            PkiSamples.Now.AddDays(90),
            PkiSamples.Serial(0x7B01));
        return certificate.CopyWithPrivateKey(key);
    }
}
