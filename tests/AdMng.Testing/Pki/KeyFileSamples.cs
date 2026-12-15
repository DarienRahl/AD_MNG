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

    /// <summary>The first day of the sample signing certificates (before <see cref="PkiSamples.Now"/>).</summary>
    public static DateTimeOffset SigningNotBefore { get; } = new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>The last day of the sample signing certificates (within the issuing CA's validity).</summary>
    public static DateTimeOffset SigningNotAfter { get; } = new(2027, 2, 1, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// A document-signing certificate of <paramref name="person"/> issued by <see cref="PkiSamples.IssuingCa"/> (RSA 2048,
    /// <i>digitalSignature</i> + <i>nonRepudiation</i>, <i>Document Signing</i> and <i>Secure Email</i>; subject
    /// <c>CN=&lt;displayName&gt;</c>) with the identities <paramref name="identity"/> asks for, and its private key. The caller
    /// disposes the key.
    /// </summary>
    public static (byte[] CertificateDer, HeldPrivateKey Key) IssueSigningCertificate(
        KeyFilePerson person, long serialNumber = 0x6A01, SampleCertificateIdentity identity = SampleCertificateIdentity.All)
    {
        ArgumentNullException.ThrowIfNull(person);
        using var rsa = RSA.Create(2048);
        var name = new X500DistinguishedNameBuilder();
        if (identity.HasFlag(SampleCertificateIdentity.SubjectMail) && person.Mail is { } subjectMail)
        {
            name.AddEmailAddress(subjectMail);
        }

        name.AddCommonName(person.DisplayName ?? person.SamAccountName);
        var request = new CertificateRequest(name.Build(), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(EoboRequestBuilder.DocumentSigningOid), new Oid(EoboRequestBuilder.SecureEmailOid)], critical: false));
        var san = new SubjectAlternativeNameBuilder();
        var hasSan = false;
        if (identity.HasFlag(SampleCertificateIdentity.Upn) && person.UserPrincipalName is { } upn)
        {
            san.AddUserPrincipalName(upn);
            hasSan = true;
        }

        if (identity.HasFlag(SampleCertificateIdentity.SanMail) && person.Mail is { } mail)
        {
            san.AddEmailAddress(mail);
            hasSan = true;
        }

        if (identity.HasFlag(SampleCertificateIdentity.Sid) && person.ObjectSid is { } sid)
        {
            san.AddUri(new Uri("tag:microsoft.com,2022-09-14:sid:" + sid));
            hasSan = true;
            request.CertificateExtensions.Add(new X509Extension("1.3.6.1.4.1.311.25.2", PkiSamples.SidExtension(sid), critical: false));
        }

        if (hasSan)
        {
            request.CertificateExtensions.Add(san.Build());
        }

        var issuer = PkiSamples.IssuingCa;
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        using var issuerKey = issuer.GetRSAPrivateKey()!;
        using var certificate = request.Create(issuer.SubjectName, X509SignatureGenerator.CreateForRSA(issuerKey, RSASignaturePadding.Pkcs1),
            SigningNotBefore, SigningNotAfter, PkiSamples.Serial(serialNumber));
        return (certificate.RawData, new HeldPrivateKey(new SensitiveBuffer(rsa.ExportPkcs8PrivateKey()), "RSA", 2048));
    }

    /// <summary>The chain of the sample signing certificates for a <c>.pfx</c>: the issuing CA, then the root (DER).</summary>
    public static IReadOnlyList<byte[]> SigningChain => [PkiSamples.IssuingCaDer, PkiSamples.RootCaDer];

    /// <summary>A fresh RSA key's PKCS#8 for tests that need a key without a request (2048 bits).</summary>
    public static HeldPrivateKey NewKey()
    {
        using var rsa = RSA.Create(2048);
        return new HeldPrivateKey(new SensitiveBuffer(rsa.ExportPkcs8PrivateKey()), "RSA", 2048);
    }
}

/// <summary>Which identities <see cref="KeyFileSamples.IssueSigningCertificate"/> writes into a sample certificate.</summary>
[Flags]
public enum SampleCertificateIdentity
{
    None = 0,

    /// <summary>The SID in the security extension and the SAN SID URL.</summary>
    Sid = 1,

    /// <summary>The UPN other name of the SAN.</summary>
    Upn = 2,

    /// <summary>The rfc822 name of the SAN.</summary>
    SanMail = 4,

    /// <summary><c>E=</c> in the subject.</summary>
    SubjectMail = 8,

    All = Sid | Upn | SanMail | SubjectMail,
}
