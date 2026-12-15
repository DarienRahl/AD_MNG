using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Testing.Pki;

/// <summary>
/// Shared samples of P2a + P4a (docs/dev/p-certificate-services.md 3.9): the issuing CA of <see cref="PkiSamples"/> as a
/// <see cref="CaTarget"/>, an operator's enrollment-agent certificate (EKU <i>Certificate Request Agent</i>, with its key,
/// issued by <see cref="PkiSamples.IssuingCa"/>) and people with Polish names for the file-name, ownership and request tests.
/// Generic names only – nothing of any organisation.
/// </summary>
public static class KeyFileSamples
{
    /// <summary>The operator's e-mail the automatic agent choice matches.</summary>
    public const string AgentEmail = "operator.it@contoso.test";

    /// <summary>The NetBIOS name of the sample domain.</summary>
    public const string NetBiosDomain = "CONTOSO";

    /// <summary>A root folder of key files (a path of the test host's form).</summary>
    public static string Root { get; } = Path.Combine(Path.GetTempPath(), "admng-keyfiles-sample");

    private static readonly Lazy<X509Certificate2> LazyAgent = new(() => PkiSamples.Issue(new PkiCertificateOptions
    {
        CommonName = "Operator IT",
        SerialNumber = 0x7A01,
        NotBefore = new(2026, 1, 5, 8, 0, 0, TimeSpan.Zero),
        NotAfter = new(2027, 1, 5, 8, 0, 0, TimeSpan.Zero),
        Ekus = [PkiFlags.CertificateRequestAgent],
        Email = AgentEmail,
        Rsa = true,
        Issuer = PkiSamples.IssuingCa,
    }));

    /// <summary>The issuing CA of the samples as a CA target.</summary>
    public static CaTarget IssuingCa { get; } = new(PkiSamples.IssuingCaHost, PkiSamples.IssuingCaName);

    /// <summary>The operator's enrollment-agent certificate with its private key. Shared by the process – never dispose it.</summary>
    public static X509Certificate2 AgentCertificate => LazyAgent.Value;

    /// <summary>The agent certificate as a candidate of <c>CurrentUser\My</c> that chains to AD.</summary>
    public static EnrollmentAgentCandidate AgentCandidate => new(
        new EnrollmentAgentRef(AgentCertificate.Thumbprint, EnrollmentAgentLocation.CurrentUser),
        CertificateSummary.Of(AgentCertificate.RawData)!)
    {
        SubjectEmail = AgentEmail,
        Chain = EnrollmentAgentChain.Trusted,
    };

    /// <summary><i>Łucja Żółć-Nowak</i> – base name <c>lzolc-nowak</c>.</summary>
    public static KeyFilePerson Lucja { get; } = new("CN=Łucja Żółć-Nowak,OU=Pracownicy,DC=contoso,DC=test", "lucja.zolc")
    {
        NetBiosDomain = NetBiosDomain,
        DomainDnsName = PkiSamples.DomainDns,
        ObjectSid = "S-1-5-21-3623811015-3361044348-30300820-2101",
        DisplayName = "Łucja Żółć-Nowak",
        GivenName = "Łucja",
        Surname = "Żółć-Nowak",
        Mail = "lucja.zolc-nowak@contoso.test",
        UserPrincipalName = "lucja.zolc@contoso.test",
    };

    /// <summary><i>Jan de la Cruz</i> – base name <c>jde.la.cruz</c>.</summary>
    public static KeyFilePerson Jan { get; } = new("CN=Jan de la Cruz,OU=Pracownicy,DC=contoso,DC=test", "jan.delacruz")
    {
        NetBiosDomain = NetBiosDomain,
        DomainDnsName = PkiSamples.DomainDns,
        ObjectSid = "S-1-5-21-3623811015-3361044348-30300820-2102",
        DisplayName = "Jan de la Cruz",
        GivenName = "Jan",
        Surname = "de la Cruz",
        Mail = "jan.delacruz@contoso.test",
        UserPrincipalName = "jan.delacruz@contoso.test",
    };

    /// <summary>A disabled account without mail – base name from the <c>sAMAccountName</c> fallbacks.</summary>
    public static KeyFilePerson Disabled { get; } = new("CN=Grzegorz Brzęczyszczykiewicz,OU=Byli,DC=contoso,DC=test", "g.brzeczyszczykiewicz")
    {
        NetBiosDomain = NetBiosDomain,
        DomainDnsName = PkiSamples.DomainDns,
        ObjectSid = "S-1-5-21-3623811015-3361044348-30300820-2103",
        DisplayName = "Grzegorz Brzęczyszczykiewicz",
        IsDisabled = true,
    };

    /// <summary>A fresh RSA key's PKCS#8 for tests that need a key without a request (2048 bits).</summary>
    public static HeldPrivateKey NewKey()
    {
        using var rsa = RSA.Create(2048);
        return new HeldPrivateKey(new SensitiveBuffer(rsa.ExportPkcs8PrivateKey()), "RSA", 2048);
    }
}
