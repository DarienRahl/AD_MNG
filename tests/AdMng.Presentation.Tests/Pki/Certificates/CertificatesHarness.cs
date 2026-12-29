using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Pki;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Services;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The services of the <i>Certyfikaty</i> window of one connection (docs/dev/p-certificate-services.md 3.4, 3.12) over the fake
/// directory with the PKI and key-file samples (<see cref="FakeDirectoryBuilder.AddPublicKeySample"/>,
/// <see cref="FakeDirectoryBuilder.AddKeyFileSample(SampleCompany, PublicKeySample)"/>): the real Core readers and planners, the real
/// <see cref="CertificateIssuer"/> and <see cref="KeyFileWriter"/> of <c>AdMng.Pki</c>, and the fakes of the CA, the key-file store and
/// the agent store. Its own change coordinator runs the plans through a batch executor that has the CA client and the issuer – the
/// way the App's executor of every connection window gets them – on the UI services of <see cref="B2Harness"/> (pl-PL, the fake
/// clock at <see cref="PkiSamples.Now"/>). The <c>.sig</c> files are offered (<see cref="CertificateFeatures.SigFiles"/>, which
/// the program ships off) unless a test asks for the release's state.
/// </summary>
internal sealed class CertificatesHarness : IDisposable
{
    private CertificatesHarness(PkiHarness pki, bool withFiles, bool withAgents, bool withIssuer, bool sigFiles)
    {
        Features = new CertificateFeatures { SigFiles = sigFiles };
        Pki = pki;
        Sample = pki.Builder.AddKeyFileSample(pki.Company, pki.Sample);
        Ca = new FakeCertificateAuthority(B2.Time);
        Ca.Add(KeyFileSamples.IssuingCa, PkiSamples.IssuingCa);
        Files = new FakeKeyFileStore(B2.Time);
        Writer = new KeyFileWriter(Files);
        Issuer = new CertificateIssuer(Agents, Writer, B2.Time);
        ServerIssuer = new ServerCertificateIssuer(Files, B2.Time);
        Executor = new BatchExecutor(
            B2.AuditLog, B2.Time, caClient: Ca, issuer: withIssuer ? Issuer : null, serverIssuer: withFiles && withIssuer ? ServerIssuer : null);
        Coordinator = new ChangeCoordinator(
            B2.Sessions, B2.Planner, Executor, B2.Dialogs, B2.Notifications, B2.Settings, B2.Activities, B2.Changes, B2.Errors, B2.Localizer, B2.Dispatcher, B2.PowerShell);
        Services = new DialogServices(
            B2.Sessions, B2.Localizer, B2.Dispatcher, B2.Settings, B2.Errors, B2.Changes, B2.Time, B2.Dialogs, B2.Files, B2.Clipboard, B2.Notifications,
            Coordinator, B2.Activities, B2.Lists, B2.Regional);
        Snapshot = new PkiSnapshotService(Services, null, null);
        CaSessions = new CaSessionCache(Ca);
        Lookups = new CertificateLookups(Services, Snapshot, B2.Connector);
        CaDatabase = new CaDatabaseService(Services, Snapshot, CaSessions, withFiles ? Files : null);
        _withFiles = withFiles;
        _withServerIssuer = withFiles && withIssuer;
        Session = new IssuanceSession(Services, CaDatabase);
        Inventory = new CertificateInventoryService(Services, Snapshot, CaDatabase, Lookups, withFiles ? Files : null, withAgents ? Agents : null, Features);
        Issuance = new IssuanceService(
            Services, Snapshot, Session, CaDatabase, Inventory, Lookups, withIssuer ? Issuer : null, withAgents ? Agents : null, withFiles ? Files : null,
            withFiles ? Writer : null, Features);
    }

    private readonly bool _withFiles;
    private readonly bool _withServerIssuer;

    public PkiHarness Pki { get; }

    /// <summary>What the program offers in this test.</summary>
    public CertificateFeatures Features { get; }

    public B2Harness B2 => Pki.B2;

    public KeyFileSample Sample { get; }

    public FakeCertificateAuthority Ca { get; }

    public FakeCaState IssuingCa => Ca[KeyFileSamples.IssuingCa];

    public FakeKeyFileStore Files { get; }

    public FakeEnrollmentAgentStore Agents { get; } = new();

    public KeyFileWriter Writer { get; }

    public CertificateIssuer Issuer { get; }

    public ServerCertificateIssuer ServerIssuer { get; }

    public BatchExecutor Executor { get; }

    public ChangeCoordinator Coordinator { get; }

    public DialogServices Services { get; }

    public PkiSnapshotService Snapshot { get; }

    public CaSessionCache CaSessions { get; }

    public CertificateLookups Lookups { get; }

    public CaDatabaseService CaDatabase { get; }

    public IssuanceSession Session { get; }

    public CertificateInventoryService Inventory { get; }

    public IssuanceService Issuance { get; }

    /// <summary>The window's dialogs (the folder picker, <i>Otwórz folder</i>).</summary>
    public FakeCertificateDialogs CertificateDialogs { get; } = new();

    /// <summary>The navigator a page falls back to without its window.</summary>
    public RecordingPkiNavigator Navigator { get; } = new();

    /// <summary>The connection's object locator (<i>Pokaż w drzewie</i>).</summary>
    public ObjectLocator Locator { get; } = new();

    /// <summary>The services of a <i>Certyfikaty</i> window of this connection, as <c>AddAdMngPki</c> puts them together.</summary>
    public CertificatesServices WindowServices(IKeyFileStore? files = null) => new(
        Services, new PkiServices(Services, new CsvCodec(), Snapshot), Issuance, Session, CaDatabase, Inventory, CertificateDialogs, Navigator, Lookups,
        B2.Engines, Locator, Features, files ?? (_withFiles ? Files : null), _withServerIssuer ? ServerIssuer : null);

    /// <summary>
    /// A <c>.sig</c> (with a <c>.pfx</c> of the same name) of <paramref name="certificateOf"/>'s signing certificate in the folder
    /// <paramref name="folder"/> below the root, under <paramref name="fileName"/> (without one: the person's layout name), written
    /// at <paramref name="written"/> (without one: now).
    /// </summary>
    public string AddKeyFile(KeyFilePerson certificateOf, string folder, string? fileName = null, long serial = 0x6C01, bool withPfx = true, DateTimeOffset? written = null)
    {
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(certificateOf, serial);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            var name = fileName ?? KeyFileNames.Layout(certificateOf).SigFileName;
            var sig = Path.Combine(KeyFileSamples.Root, folder, name);
            Files.AddFile(sig, SigContainer.Write(certificate, key.Pkcs8, password, forcePasswordChange: false), written);
            if (withPfx)
            {
                Files.AddFile(Path.ChangeExtension(sig, KeyFileNames.PfxExtension), [1], written);
            }

            return sig;
        }
    }

    /// <summary>The outcomes the test took out of the session or the executor (zeroed when the test ends).</summary>
    public List<IssuanceOutcome> Taken { get; } = [];

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <param name="culture">The UI language (default pl-PL).</param>
    /// <param name="withFiles">The host has the key-file store and writer.</param>
    /// <param name="withAgents">The host has the agent store.</param>
    /// <param name="withIssuer">The host and the executor have the issuer.</param>
    /// <param name="sigFiles">The program offers <c>.sig</c> files (off is what it ships).</param>
    public static async Task<CertificatesHarness> CreateAsync(
        CultureInfo? culture = null, bool withFiles = true, bool withAgents = true, bool withIssuer = true, bool sigFiles = true) =>
        new(await PkiHarness.CreateAsync(culture), withFiles, withAgents, withIssuer, sigFiles);

    /// <summary>The plan request of <paramref name="peopleDns"/> on the sample signing template and CA, with the sample agent.</summary>
    public async Task<IssuancePlanRequest> RequestAsync(params string[] peopleDns)
    {
        var people = await Issuance.ReadPeopleAsync(peopleDns, Ct);
        var snapshot = await Snapshot.GetAsync(false, null, Ct);
        var template = snapshot.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        return new IssuancePlanRequest(people, KeyFileSamples.IssuingCa, template, KeyFileSamples.AgentCandidate.Agent, KeyFileSamples.Root);
    }

    /// <summary>Plans and runs an issuance of <paramref name="peopleDns"/> through the service (the hand-over included).</summary>
    public async Task<(ChangePlan Plan, BatchResult Result)> IssueAsync(params string[] peopleDns)
    {
        var plan = await Issuance.PlanAsync(await RequestAsync(peopleDns), Ct);
        var result = await Issuance.ExecuteAsync(plan, plan.Title, B2.Sessions.Current!, null, Ct);
        return (plan, result);
    }

    /// <summary>The path of a person's file below the sample root (<paramref name="extension"/> with its dot).</summary>
    public static string KeyFile(KeyFilePerson person, string extension, string? root = null) =>
        Path.Combine(root ?? KeyFileSamples.Root, person.SamAccountName, KeyFileNames.Layout(person).BaseName + extension);

    public void Dispose()
    {
        Session.Dispose();
        foreach (var outcome in Taken)
        {
            outcome.Password?.Clear();
            outcome.SealingPassword?.Clear();
            outcome.HeldKey?.Dispose();
        }

        Inventory.Dispose();
        CaDatabase.Dispose();
        Lookups.Dispose();
        CaSessions.Dispose();
        Snapshot.Dispose();
    }
}

/// <summary>An <see cref="ICertificateDialogs"/> that answers from queues and records what it was asked.</summary>
internal sealed class FakeCertificateDialogs : ICertificateDialogs
{
    /// <summary>The answers of the folder picker, in order; without one it is cancelled.</summary>
    public Queue<string?> Folders { get; } = new();

    /// <summary>The initial folder of each folder picker shown.</summary>
    public List<string?> FolderPickers { get; } = [];

    /// <summary>The answers of the <c>.pfx</c> picker, in order; without one it is cancelled.</summary>
    public Queue<string?> PfxFiles { get; } = new();

    /// <summary>The paths <i>Otwórz folder</i> was asked to show.</summary>
    public List<string> ShownInFolder { get; } = [];

    /// <summary>What <i>Otwórz folder</i> answers.</summary>
    public bool CanShowInFolder { get; set; } = true;

    public Task<string?> PickFolderAsync(string title, string? initialFolder)
    {
        FolderPickers.Add(initialFolder);
        return Task.FromResult(Folders.Count > 0 ? Folders.Dequeue() : null);
    }

    public Task<string?> PickPfxAsync(string title, string? initialFolder) => Task.FromResult(PfxFiles.Count > 0 ? PfxFiles.Dequeue() : null);

    public bool ShowInFolder(string filePath)
    {
        ShownInFolder.Add(filePath);
        return CanShowInFolder;
    }

    /// <summary>What the operator does in a plan preview; without it the preview is closed without running.</summary>
    public Func<ChangePlanPreviewViewModel, Task>? Preview { get; set; }

    /// <summary>The titles of the previews shown.</summary>
    public List<string> Previews { get; } = [];

    public async Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview)
    {
        Previews.Add(preview.ChangeTitle);
        if (Preview is null)
        {
            return false;
        }

        await Preview(preview);
        return preview.ChangedDirectory;
    }
}

/// <summary>An <see cref="IPkiNavigator"/> that keeps the requests it was given.</summary>
internal sealed class RecordingPkiNavigator : IPkiNavigator
{
    public List<PkiPageRequest> Opened { get; } = [];

    public bool CanOpen { get; set; } = true;

    public void Open(PkiPageRequest request) => Opened.Add(request);
}
