using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>
/// The <c>.pfx</c> of docs/dev/p-certificate-services.md 3.3: the parameters read back with <c>Pkcs12Info</c> and the ASN.1 in
/// both encryptions (PBES2 AES-256-CBC / PBKDF2-HMAC-SHA256 / HMAC-SHA256 MAC / 2048 iterations; the warned 3DES variant with a
/// SHA-1 MAC and 2000 iterations), the bag attributes, and the reader's statuses.
/// </summary>
public sealed class KeyFilePkcs12Tests : IDisposable
{
    private const string FriendlyName = "EOBO - Łucja Żółć-Nowak";
    private readonly byte[] _certificate;
    private readonly HeldPrivateKey _key;
    private readonly KeyFilePassword _password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);

    public KeyFilePkcs12Tests()
    {
        (_certificate, _key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja);
    }

    public void Dispose()
    {
        _key.Dispose();
        _password.Clear();
    }

    [Fact]
    public void Build_Aes256_HasThePbes2ParametersOfTheDesign()
    {
        var pfx = Build(Pkcs12Parameters.Aes256);

        var structure = Pkcs12Structure.Read(pfx);
        var aes = new PbeDescription(Pkcs12Structure.Pbes2, Pkcs12Structure.HmacSha256, Pkcs12Structure.Aes256Cbc, 2048);
        Assert.Equal([(Pkcs12Structure.EncryptedData, aes), (Pkcs12Structure.Data, (PbeDescription?)null)], structure.Safes);
        Assert.Equal(Pkcs12Structure.Sha256, structure.MacDigest);
        Assert.Equal(2048, structure.MacIterations);
        Assert.Equal(aes, Pkcs12Structure.DescribeEncryptedKey(KeyBag(pfx).EncryptedPkcs8PrivateKey));
    }

    [Fact]
    public void Build_TripleDes_HasTheLegacyParameters()
    {
        var pfx = Build(Pkcs12Parameters.TripleDes);

        var structure = Pkcs12Structure.Read(pfx);
        var tripleDes = new PbeDescription(Pkcs12Structure.TripleDesPbe, null, null, 2000);
        Assert.Equal([(Pkcs12Structure.EncryptedData, tripleDes), (Pkcs12Structure.Data, (PbeDescription?)null)], structure.Safes);
        Assert.Equal(Pkcs12Structure.Sha1, structure.MacDigest);
        Assert.Equal(2000, structure.MacIterations);
        Assert.Equal(tripleDes, Pkcs12Structure.DescribeEncryptedKey(KeyBag(pfx).EncryptedPkcs8PrivateKey));
    }

    [Theory]
    [InlineData(KeyFilePfxEncryption.Aes256Sha256)]
    [InlineData(KeyFilePfxEncryption.TripleDesSha1)]
    public void Build_ReadsBackWithPkcs12Info(KeyFilePfxEncryption encryption)
    {
        var pfx = Build(Pkcs12Parameters.For(encryption));

        var info = Pkcs12Info.Decode(pfx, out var consumed);
        Assert.Equal(pfx.Length, consumed);
        Assert.Equal(Pkcs12IntegrityMode.Password, info.IntegrityMode);
        Assert.True(info.VerifyMac(PkiSamples.SamplePassword));
        Assert.False(info.VerifyMac("Złe-hasło-1234"));
        Assert.Equal([Pkcs12ConfidentialityMode.Password, Pkcs12ConfidentialityMode.None], info.AuthenticatedSafe.Select(s => s.ConfidentialityMode));

        var certificates = info.AuthenticatedSafe[0];
        certificates.Decrypt(PkiSamples.SamplePassword);
        var bags = certificates.GetBags().Cast<Pkcs12CertBag>().ToList();
        Assert.Equal([_certificate, PkiSamples.IssuingCaDer, PkiSamples.RootCaDer], bags.Select(b => b.GetCertificate().RawData));
        var key = KeyBag(pfx);
        using var leaf = X509CertificateLoader.LoadCertificate(_certificate);
        Assert.Equal(leaf.GetCertHash(), LocalKeyIdOf(bags[0]));
        Assert.Equal(leaf.GetCertHash(), LocalKeyIdOf(key));
        Assert.Equal(FriendlyName, FriendlyNameOf(bags[0]));
        Assert.Equal(FriendlyName, FriendlyNameOf(key));
        Assert.Empty(bags[1].Attributes);

        using var rsa = RSA.Create();
        rsa.ImportEncryptedPkcs8PrivateKey(PkiSamples.SamplePassword, key.EncryptedPkcs8PrivateKey.Span, out _);
        Assert.Equal(PublicKey(_key), rsa.ExportSubjectPublicKeyInfo());
    }

    [Fact]
    public void Build_WithoutAFriendlyName_WritesNone()
    {
        var pfx = KeyFilePkcs12.Build(_certificate, [], _key, _password, Pkcs12Parameters.Aes256, friendlyName: null);

        Assert.Null(FriendlyNameOf(KeyBag(pfx)));
    }

    [Fact]
    public void Build_RefusesAKeyOfAnotherCertificate()
    {
        using var other = KeyFileSamples.NewKey();

        Assert.Throws<ArgumentException>(() => KeyFilePkcs12.Build(_certificate, [], other, _password, Pkcs12Parameters.Aes256, null));
        Assert.Throws<ArgumentException>(() => KeyFilePkcs12.Build(PkiSamples.MalformedDer, [], _key, _password, Pkcs12Parameters.Aes256, null));
    }

    [Theory]
    [InlineData(KeyFilePfxEncryption.Aes256Sha256)]
    [InlineData(KeyFilePfxEncryption.TripleDesSha1)]
    public void Read_GivesTheCertificateTheChainAndTheKey(KeyFilePfxEncryption encryption)
    {
        var pfx = Build(Pkcs12Parameters.For(encryption));

        using var content = KeyFilePkcs12.Read(pfx, _password);

        Assert.Equal(PfxReadStatus.Ok, content.Status);
        Assert.Equal(_certificate, content.CertificateDer);
        Assert.Equal(KeyFileSamples.Lucja.ObjectSid, content.Certificate?.SidExtension);
        Assert.Equal([PkiSamples.IssuingCaDer, PkiSamples.RootCaDer], content.Chain);
        Assert.Equal(encryption, content.Encryption);
        Assert.NotNull(content.Key);
        Assert.Equal(("RSA", 2048), (content.Key.Algorithm, content.Key.KeySize));
        Assert.Equal(PublicKey(_key), PublicKey(content.Key));
        Assert.Equal("PfxContent(Ok)", content.ToString());

        content.Dispose();
        Assert.True(content.Key.IsDisposed);
    }

    [Fact]
    public void Read_WithAWrongPassword_IsAStatus()
    {
        var pfx = Build(Pkcs12Parameters.Aes256);
        using var wrong = KeyFilePassword.FromTyped("Zupelnie-inne-1");

        using var content = KeyFilePkcs12.Read(pfx, wrong);

        Assert.Equal(PfxReadStatus.WrongPassword, content.Status);
        Assert.Null(content.Key);
    }

    [Fact]
    public void Read_OfNoPkcs12_IsUnreadable()
    {
        Assert.Equal(PfxReadStatus.Unreadable, KeyFilePkcs12.Read([], _password).Status);
        Assert.Equal(PfxReadStatus.Unreadable, KeyFilePkcs12.Read(_certificate, _password).Status);
        Assert.Equal(PfxReadStatus.Unreadable, KeyFilePkcs12.Read(RandomNumberGenerator.GetBytes(300), _password).Status);
        Assert.Equal(PfxReadStatus.Unreadable, KeyFilePkcs12.Read(new byte[KeyFilePkcs12.MaxFileSize + 1], _password).Status);
        Assert.Equal(PfxReadStatus.Unreadable, KeyFilePkcs12.Read([.. Build(Pkcs12Parameters.Aes256), 0], _password).Status);
    }

    [Fact]
    public void Read_WithoutAKey_IsNoKey()
    {
        var builder = new Pkcs12Builder();
        var contents = new Pkcs12SafeContents();
        using var certificate = X509CertificateLoader.LoadCertificate(_certificate);
        contents.AddCertificate(certificate);
        builder.AddSafeContentsUnencrypted(contents);
        builder.SealWithMac(PkiSamples.SamplePassword, HashAlgorithmName.SHA256, 2048);

        using var content = KeyFilePkcs12.Read(builder.Encode(), _password);

        Assert.Equal(PfxReadStatus.NoKey, content.Status);
        Assert.Equal(_certificate, content.CertificateDer);
        Assert.Null(content.Key);
    }

    [Fact]
    public void Read_WithoutACertificate_IsNoCertificate()
    {
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(_key.Pkcs8, out _);
        var builder = new Pkcs12Builder();
        var contents = new Pkcs12SafeContents();
        contents.AddShroudedKey(rsa, PkiSamples.SamplePassword, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 2048));
        builder.AddSafeContentsUnencrypted(contents);
        builder.SealWithMac(PkiSamples.SamplePassword, HashAlgorithmName.SHA256, 2048);

        Assert.Equal(PfxReadStatus.NoCertificate, KeyFilePkcs12.Read(builder.Encode(), _password).Status);
    }

    [Fact]
    public void Read_AKeyOfAnotherCertificate_IsAMismatch()
    {
        using var other = KeyFileSamples.NewKey();
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(other.Pkcs8, out _);

        using var content = KeyFilePkcs12.Read(Pfx(rsa, _certificate), _password);

        Assert.Equal(PfxReadStatus.KeyMismatch, content.Status);
        Assert.Equal(_certificate, content.CertificateDer);
        Assert.Null(content.Key);
    }

    [Fact]
    public void Read_AnEcdsaKey_IsUnsupported()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Łucja Żółć-Nowak", ecdsa, HashAlgorithmName.SHA256);
        using var certificate = request.CreateSelfSigned(KeyFileSamples.SigningNotBefore, KeyFileSamples.SigningNotAfter);

        using var content = KeyFilePkcs12.Read(Pfx(ecdsa, certificate.RawData), _password);

        Assert.Equal(PfxReadStatus.UnsupportedKey, content.Status);
        Assert.Null(content.Key);
    }

    [Fact]
    public void Read_AnUnencryptedKeyBag_IsRead()
    {
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(_key.Pkcs8, out _);
        var builder = new Pkcs12Builder();
        var contents = new Pkcs12SafeContents();
        using var certificate = X509CertificateLoader.LoadCertificate(_certificate);
        contents.AddCertificate(certificate);
        contents.AddKeyUnencrypted(rsa);
        builder.AddSafeContentsUnencrypted(contents);
        builder.SealWithMac(PkiSamples.SamplePassword, HashAlgorithmName.SHA256, 2048);

        using var content = KeyFilePkcs12.Read(builder.Encode(), _password);

        Assert.Equal(PfxReadStatus.Ok, content.Status);
        Assert.Null(content.Encryption);
    }

    private byte[] Build(Pkcs12Parameters parameters) =>
        KeyFilePkcs12.Build(_certificate, KeyFileSamples.SigningChain, _key, _password, parameters, FriendlyName);

    private static byte[] Pfx(AsymmetricAlgorithm key, byte[] certificateDer)
    {
        var pbe = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 2048);
        var builder = new Pkcs12Builder();
        var certificates = new Pkcs12SafeContents();
        using var certificate = X509CertificateLoader.LoadCertificate(certificateDer);
        certificates.AddCertificate(certificate);
        var keys = new Pkcs12SafeContents();
        keys.AddShroudedKey(key, PkiSamples.SamplePassword, pbe);
        builder.AddSafeContentsEncrypted(certificates, PkiSamples.SamplePassword, pbe);
        builder.AddSafeContentsUnencrypted(keys);
        builder.SealWithMac(PkiSamples.SamplePassword, HashAlgorithmName.SHA256, 2048);
        return builder.Encode();
    }

    private static Pkcs12ShroudedKeyBag KeyBag(byte[] pfx)
    {
        var info = Pkcs12Info.Decode(pfx, out _);
        return Assert.Single(info.AuthenticatedSafe.Single(s => s.ConfidentialityMode == Pkcs12ConfidentialityMode.None).GetBags().OfType<Pkcs12ShroudedKeyBag>());
    }

    private static byte[]? LocalKeyIdOf(Pkcs12SafeBag bag)
    {
        var attribute = bag.Attributes.Cast<CryptographicAttributeObject>().SingleOrDefault(a => a.Oid.Value == "1.2.840.113549.1.9.21");
        return attribute is null ? null : AsnDecoder.ReadOctetString(attribute.Values[0].RawData, AsnEncodingRules.DER, out _);
    }

    private static string? FriendlyNameOf(Pkcs12SafeBag bag)
    {
        var attribute = bag.Attributes.Cast<CryptographicAttributeObject>().FirstOrDefault(a => a.Oid.Value == "1.2.840.113549.1.9.20");
        return attribute is null ? null : AsnDecoder.ReadCharacterString(attribute.Values[0].RawData, AsnEncodingRules.DER, UniversalTagNumber.BMPString, out _);
    }

    private static byte[] PublicKey(HeldPrivateKey key)
    {
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(key.Pkcs8, out _);
        return rsa.ExportSubjectPublicKeyInfo();
    }
}
