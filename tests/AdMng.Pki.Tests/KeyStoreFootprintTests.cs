using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>The tests that watch the user's key stores run alone (no other test of this assembly may create a key meanwhile).</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class KeyStoreFootprintCollection
{
    public const string Name = "KeyStoreFootprint";
}

/// <summary>
/// docs/dev/p-certificate-services.md 3.9 (Windows CI): reading and writing key files – the <c>.pfx</c> built and read back in
/// both encryptions, the writer over the real folder twice (with the <c>.bak</c> renames), <c>ReadPfxAsync</c>, and a whole
/// issuance with the real <see cref="CertificateIssuer"/> – leaves no new file under the user's key containers and certificate
/// stores (<c>%APPDATA%\Microsoft\Crypto\Keys</c>, <c>…\Crypto\RSA</c>, <c>…\SystemCertificates</c>): the PKCS#12 rule of 3.3
/// at run time, beside the source scan of <see cref="PkiSourceTests"/>.
/// </summary>
/// <remarks>
/// Other test processes of the same <c>dotnet test</c> run (the TLS tests load a PFX for SChannel) create key files there and
/// delete them when they dispose their certificate, so a new file only fails the test when it is still there after a grace
/// period; a key the code under test had persisted or leaked stays.
/// </remarks>
[Collection(KeyStoreFootprintCollection.Name)]
public sealed class KeyStoreFootprintTests : IDisposable
{
    private static readonly TimeSpan Grace = TimeSpan.FromSeconds(60);

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("admng-keystore-test-");
    private readonly List<IssuanceOutcome> _outcomes = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        foreach (var outcome in _outcomes)
        {
            outcome.Password?.Clear();
            outcome.SealingPassword?.Clear();
            outcome.HeldKey?.Dispose();
        }

        _root.Delete(recursive: true);
    }

    [Fact]
    public async Task ReadingAndWritingKeyFiles_LeavesNoFileInTheUsersKeyStores()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The user's key containers and certificate stores under %APPDATA% are Windows'.");
        var before = Snapshot();
        var store = new LocalKeyFileStore();
        var writer = new KeyFileWriter(store);

        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            foreach (var encryption in new[] { KeyFilePfxEncryption.Aes256Sha256, KeyFilePfxEncryption.TripleDesSha1 })
            {
                var pfx = KeyFilePkcs12.Build(certificate, KeyFileSamples.SigningChain, key, password, Pkcs12Parameters.For(encryption), "EOBO - Łucja Żółć-Nowak");
                using var read = KeyFilePkcs12.Read(pfx, password);
                Assert.Equal(PfxReadStatus.Ok, read.Status);
            }

            var folder = Path.Combine(_root.FullName, KeyFileSamples.Lucja.SamAccountName);
            var request = new KeyFileWriteRequest(folder, KeyFileNames.Layout(KeyFileSamples.Lucja), certificate)
            {
                Chain = KeyFileSamples.SigningChain,
                BackupTime = new(2026, 10, 13, 14, 5, 9, TimeSpan.Zero),
                ExpectedOwner = KeyFileSamples.Lucja,
            };
            Assert.True((await writer.WriteAsync(request, key, password, Ct)).Succeeded);
            Assert.True((await writer.WriteAsync(request with { Pfx = KeyFilePfxEncryption.TripleDesSha1 }, key, password, Ct)).Succeeded);
            using var written = await writer.ReadPfxAsync(Path.Combine(folder, request.Layout.PfxFileName), password, Ct);
            Assert.Equal(PfxReadStatus.Ok, written.Status);
        }

        // A whole issuance: the key generated in memory, the PKCS#10, the CMS signed with the agent, the files sealed and written.
        var time = new ManualTimeProvider(PkiSamples.Now);
        var ca = new FakeCertificateAuthority(time);
        var builder = new FakeDirectoryBuilder(timeProvider: time);
        var issuer = new CertificateIssuer(new FakeEnrollmentAgentStore(), writer, time);
        await using (var session = await ca.ConnectAsync(IssuanceTestKit.Ca, builder.Session, Ct))
        {
            var issuance = IssuanceTestKit.Issuance(KeyFileSamples.Jan) with { RootFolder = _root.FullName };
            var outcome = await issuer.IssueAsync(session, issuance, null, null, Ct);
            _outcomes.Add(outcome);
            Assert.Equal(IssuanceStatus.Issued, outcome.Status);
            using var issued = await writer.ReadPfxAsync(IssuanceTestKit.Pfx(KeyFileSamples.Jan, _root.FullName), outcome.Password!, Ct);
            Assert.Equal(PfxReadStatus.Ok, issued.Status);
        }

        await AssertNothingAddedAsync(before);
    }

    /// <summary>The user's key containers (CNG, CAPI) and certificate stores.</summary>
    private static IEnumerable<string> KeyStoreFolders()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return
        [
            Path.Combine(appData, "Microsoft", "Crypto", "Keys"),
            Path.Combine(appData, "Microsoft", "Crypto", "RSA"),
            Path.Combine(appData, "Microsoft", "SystemCertificates"),
        ];
    }

    /// <summary>Every file of those folders (the key files are hidden system files).</summary>
    private static HashSet<string> Snapshot() =>
    [
        .. KeyStoreFolders()
            .Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 })),
    ];

    private static async Task AssertNothingAddedAsync(HashSet<string> before)
    {
        var deadline = DateTimeOffset.UtcNow + Grace;
        while (true)
        {
            var added = Snapshot().Where(f => !before.Contains(f)).ToList();
            if (added.Count == 0)
            {
                return;
            }

            if (DateTimeOffset.UtcNow > deadline)
            {
                Assert.Fail($"{added.Count} new file(s) in the user's key stores: {string.Join(", ", added.Select(Path.GetFileName))}");
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        }
    }
}
