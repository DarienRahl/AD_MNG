using AdMng.CertificateAuthority.Tests.FakeCertSrv;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Testing;
using Microsoft.Extensions.Time.Testing;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>
/// A client over the CLR fake of certcli / certadm: a fake clock for the time-outs (nothing fires until a test advances it), the
/// releaser recorded by the fake server, and a directory session of the Windows account (the sample company's domain).
/// </summary>
internal sealed class CaHarness
{
    private CaHarness(bool usesWindowCredentials, TimeSpan callTimeout, TimeSpan disposeBound)
    {
        Server = new FakeCertServer();
        Transport = new FakeCaTransport(Server, usesWindowCredentials);
        Time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        Options = new CaClientOptions
        {
            CallTimeout = callTimeout,
            DisposeBound = disposeBound,
            Time = Time,
            UseMessageFilter = false,
            Release = Server.Release,
            WindowsAccountName = () => @"CONTOSO\jan.kowalski",
        };
        Client = new CertificateAuthorityClient(Transport, Options);
        Directory = new FakeDirectorySession();
    }

    public static CaTarget Target { get; } = new("ca01.contoso.test", "Contoso Issuing CA");

    public FakeCertServer Server { get; }

    public FakeCaTransport Transport { get; }

    public FakeTimeProvider Time { get; }

    public CaClientOptions Options { get; }

    public CertificateAuthorityClient Client { get; }

    public FakeDirectorySession Directory { get; }

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static CaHarness Create(bool usesWindowCredentials = false, TimeSpan? callTimeout = null, TimeSpan? disposeBound = null) =>
        new(usesWindowCredentials, callTimeout ?? CertificateAuthorityClient.CallTimeout, disposeBound ?? CertificateAuthorityClient.DisposeBound);

    /// <summary>A directory session of the given authentication.</summary>
    public IDirectorySession SessionOf(AuthenticationMode authentication) =>
        new FakeDirectorySession(FakeDirectorySession.CreateInfo() with { Authentication = authentication, BoundIdentity = @"CONTOSO\anna.nowak" });

    public async Task<CertificateAuthoritySession> ConnectAsync() =>
        (CertificateAuthoritySession)await Client.ConnectAsync(Target, Directory, Ct);

    /// <summary>Waits (bounded) until <paramref name="condition"/> holds – for what the worker does after a call returned.</summary>
    public static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The condition did not hold in time.");
            await Task.Delay(10, Ct);
        }
    }

    public override string ToString() => nameof(CaHarness);
}
