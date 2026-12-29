using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>
/// The P2a contract commit (docs/dev/p-certificate-services.md 3.12) on <c>AdMng.CertificateAuthority</c>: the client implements
/// the Core contract, and creating it touches no COM (it is a singleton of the App, created at start-up on every platform).
/// </summary>
public sealed class ClientContractTests
{
    [Fact]
    public void TheClient_ImplementsTheCoreContract_AndItsConstructorTouchesNoCom()
    {
        ICertificateAuthorityClient client = new CertificateAuthorityClient();

        Assert.IsType<CertificateAuthorityClient>(client);
    }

    [Fact]
    public void TheLabVariables_AreTheOnesOfTheDesign()
    {
        Assert.Equal("ADMNG_TEST_CA_CONFIG", CaLabVariables.Config);
        Assert.Equal("ADMNG_TEST_CA_STANDALONE", CaLabVariables.Standalone);
    }
}
