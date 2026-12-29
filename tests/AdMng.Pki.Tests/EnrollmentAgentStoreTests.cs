using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Issuance;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>
/// The operator's enrollment-agent certificates over the stores (docs/dev/p-certificate-services.md 3.3, <i>The agent
/// certificate</i>): both stores listed through the internal seam (certificates in memory – a test never adds anything to a
/// real store), an expired agent certificate listed with its state, the platform's additions (elevation for
/// <c>LocalMachine</c>), <see cref="EnrollmentAgentStore.Open"/> by
/// thumbprint, and the real stores read without error and without creating anything.
/// </summary>
public sealed class EnrollmentAgentStoreTests
{
    private static readonly PkiTrustMaterial Trust = new([PkiSamples.RootCaDer], [PkiSamples.IssuingCaDer], []);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListAsync_FindsTheAgentCertificatesOfBothStores()
    {
        var store = new EnrollmentAgentStore(location => location == EnrollmentAgentLocation.CurrentUser
            ? [Copy(KeyFileSamples.AgentCertificate), NotAnAgent()]
            : [Copy(KeyFileSamples.AgentCertificate), WithoutKey(KeyFileSamples.AgentCertificate)]);

        var candidates = await store.ListAsync(Trust, CrlRevocationIndex.Empty(PkiSamples.Now), PkiSamples.Now, Ct);

        Assert.Equal([EnrollmentAgentLocation.CurrentUser, EnrollmentAgentLocation.LocalMachine], candidates.Select(c => c.Agent.Location));
        Assert.All(candidates, c => Assert.Equal(KeyFileSamples.AgentCertificate.Thumbprint, c.Agent.Thumbprint));
        Assert.All(candidates, c => Assert.Equal(EnrollmentAgentChain.Trusted, c.Chain));
        Assert.All(candidates, c => Assert.Same(RevocationStatus.UnknownNoCrl, c.Revocation));
        Assert.All(candidates, c => Assert.False(c.IsHardwareKey));
        Assert.False(candidates[0].NeedsElevation);
        Assert.Equal(!Environment.IsPrivilegedProcess, candidates[1].NeedsElevation);
        Assert.Contains(KeyFileSamples.AgentEmail, candidates[0].Certificate.SanEmail);
    }

    [Fact]
    public async Task ListAsync_OutsideTheValidity_ListsTheCertificateWithItsState_NeverUsable()
    {
        var store = new EnrollmentAgentStore(location => location == EnrollmentAgentLocation.CurrentUser ? [Copy(KeyFileSamples.AgentCertificate)] : []);

        var expired = Assert.Single(await store.ListAsync(Trust, null, KeyFileSamples.AgentCertificate.NotAfter.ToUniversalTime().AddDays(1), Ct));
        var notYetValid = Assert.Single(await store.ListAsync(Trust, null, KeyFileSamples.AgentCertificate.NotBefore.ToUniversalTime().AddDays(-1), Ct));

        Assert.Equal(EnrollmentAgentValidity.Expired, expired.Validity);
        Assert.Equal(EnrollmentAgentValidity.NotYetValid, notYetValid.Validity);
        Assert.Equal(KeyFileSamples.AgentCertificate.Thumbprint, expired.Agent.Thumbprint);
        Assert.False(EnrollmentAgentSelection.IsUsable(expired));
        Assert.False(EnrollmentAgentSelection.IsUsable(notYetValid));
    }

    [Fact]
    public async Task ListAsync_Cancelled_Throws()
    {
        var store = new EnrollmentAgentStore(_ => [Copy(KeyFileSamples.AgentCertificate)]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.ListAsync(Trust, null, PkiSamples.Now, new CancellationToken(canceled: true)));
    }

    [Fact]
    public void Open_ReturnsTheCertificateWithItsKey_ByThumbprint()
    {
        var store = new EnrollmentAgentStore(location => location == EnrollmentAgentLocation.CurrentUser
            ? [NotAnAgent(), Copy(KeyFileSamples.AgentCertificate)]
            : [WithoutKey(KeyFileSamples.AgentCertificate)]);

        using var found = store.Open(new EnrollmentAgentRef(KeyFileSamples.AgentCertificate.Thumbprint.ToLowerInvariant(), EnrollmentAgentLocation.CurrentUser));
        using var keyless = store.Open(new EnrollmentAgentRef(KeyFileSamples.AgentCertificate.Thumbprint, EnrollmentAgentLocation.LocalMachine));
        using var missing = store.Open(new EnrollmentAgentRef("0123456789ABCDEF0123456789ABCDEF01234567", EnrollmentAgentLocation.CurrentUser));

        Assert.NotNull(found);
        Assert.True(found.HasPrivateKey);
        Assert.Equal(KeyFileSamples.AgentCertificate.RawData, found.RawData);
        Assert.Null(keyless);
        Assert.Null(missing);
    }

    [Fact]
    public async Task TheRealStores_AreReadWithoutErrorAndWithoutCreatingAStore()
    {
        // Linux keeps CurrentUser\My in a folder of the profile; a read-only open of a store that does not exist must not create it.
        var userStore = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet", "corefx", "cryptography", "x509stores", "my");
        var existed = Directory.Exists(userStore);
        var store = new EnrollmentAgentStore();

        var candidates = await store.ListAsync(Trust, null, PkiSamples.Now, Ct);
        using var none = store.Open(new EnrollmentAgentRef("0123456789ABCDEF0123456789ABCDEF01234567", EnrollmentAgentLocation.LocalMachine));

        Assert.All(candidates, c => Assert.NotEqual(EnrollmentAgentChain.NotChecked, c.Chain));
        Assert.Null(none);
        if (OperatingSystem.IsLinux())
        {
            Assert.Equal(existed, Directory.Exists(userStore));
        }
    }

    internal static X509Certificate2 Copy(X509Certificate2 certificate)
    {
        using var key = certificate.GetRSAPrivateKey()!;
        using var copy = X509CertificateLoader.LoadCertificate(certificate.RawData);
        return copy.CopyWithPrivateKey(key);
    }

    private static X509Certificate2 WithoutKey(X509Certificate2 certificate) => X509CertificateLoader.LoadCertificate(certificate.RawData);

    private static X509Certificate2 NotAnAgent() => PkiSamples.Issue(new PkiCertificateOptions
    {
        CommonName = "Łukasz Wiśniewski",
        SerialNumber = 0x7C01,
        NotBefore = PkiSamples.Now.AddDays(-10),
        NotAfter = PkiSamples.Now.AddDays(100),
        Ekus = [PkiFlags.ClientAuthentication],
        Rsa = true,
        Issuer = PkiSamples.IssuingCa,
    });
}
