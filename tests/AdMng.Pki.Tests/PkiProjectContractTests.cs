using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Pki.Tests;

/// <summary>
/// The P2a contract commit (docs/dev/p-certificate-services.md 3.12) on <c>AdMng.Pki</c>: the classes implement the Core
/// contracts the App registers, and the PKCS#12 parameters of 3.3 are pinned.
/// </summary>
public sealed class PkiProjectContractTests
{
    [Fact]
    public void TheClasses_ImplementTheCoreContracts()
    {
        Assert.True(typeof(ICertificateIssuer).IsAssignableFrom(typeof(CertificateIssuer)));
        Assert.True(typeof(IKeyFileWriter).IsAssignableFrom(typeof(KeyFileWriter)));
        Assert.True(typeof(IKeyFileStore).IsAssignableFrom(typeof(LocalKeyFileStore)));
        Assert.True(typeof(IEnrollmentAgentStore).IsAssignableFrom(typeof(EnrollmentAgentStore)));
    }

    [Fact]
    public void ThePkcs12Parameters_AreThoseOfTheDesign()
    {
        Assert.Equal(new Pkcs12Parameters(KeyFilePfxEncryption.Aes256Sha256, 2048, 2048), Pkcs12Parameters.For(KeyFilePfxEncryption.Aes256Sha256));
        Assert.Equal(new Pkcs12Parameters(KeyFilePfxEncryption.TripleDesSha1, 2000, 2000), Pkcs12Parameters.For(KeyFilePfxEncryption.TripleDesSha1));
        Assert.Equal("Pkcs12Parameters(Aes256Sha256, 2048/2048)", Pkcs12Parameters.Aes256.ToString());
    }
}
