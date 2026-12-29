using System.Globalization;
using AdMng.Core.Computers.Remote;
using AdMng.Core.Csv;
using AdMng.Presentation.Dhcp;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Dhcp;

/// <summary>
/// The DHCP services of one connection window over the fake directory with the sample authorised servers
/// (<see cref="FakeDirectoryBuilder.AddSampleDhcp"/>) and a fake DHCP client: <c>dhcp01</c> answers with the sample data,
/// <c>dc01</c> denies access, <c>dhcp02</c> does not answer, <c>dhcp-magazyn</c> has no scope and <c>dhcp01.oddzial</c> has
/// no DHCP provider. The window's UI services are those of <see cref="B2Harness"/> (en-US by default).
/// </summary>
internal sealed class DhcpHarness
{
    public const string Server = "dhcp01.contoso.test";

    private DhcpHarness(B2Harness b2, bool withClient, bool addSample)
    {
        B2 = b2;
        if (addSample)
        {
            Sample = b2.Builder.AddSampleDhcp();
        }

        var dhcp01 = FakeDhcpServer.Sample();
        Dhcp01 = dhcp01;
        Client.Servers[Server] = dhcp01;
        Client.Servers["dc01.contoso.test"] = new FakeDhcpServer { ConnectFailure = RemoteErrorKind.AccessDenied };
        Client.Servers["dhcp-magazyn.contoso.test"] = new FakeDhcpServer();
        Client.Servers["dhcp01.oddzial.contoso.test"] = new FakeDhcpServer { Failure = RemoteErrorKind.NotSupported };
        Services = new DhcpServices(b2.Services, new CsvCodec(), b2.Connector, withClient ? Client : null);
        Factory = new DhcpViewModelFactory(Services);
        Services.DocumentRequested += (_, request) => Requests.Add(request);
    }

    public B2Harness B2 { get; }

    public SampleDhcp? Sample { get; }

    public FakeDhcpClient Client { get; } = new();

    public FakeDhcpServer Dhcp01 { get; }

    public DhcpServices Services { get; }

    public DhcpViewModelFactory Factory { get; }

    /// <summary>The tabs the views asked for.</summary>
    public List<DhcpDocumentRequest> Requests { get; } = [];

    public FakeDirectorySession Session => B2.Session;

    // On a domain controller session of its own, so that reconnecting never closes the shared directory.
    public static async Task<DhcpHarness> CreateAsync(CultureInfo? culture = null, bool withClient = true, bool addSample = true) =>
        new(await B2Harness.CreateOnDomainControllerAsync(culture: culture), withClient, addSample);

    /// <summary>A loaded server list.</summary>
    public async Task<DhcpServersDocumentViewModel> OpenServersAsync()
    {
        var document = Factory.CreateServers();
        await document.LoadAsync();
        return document;
    }

    /// <summary>A loaded server tab.</summary>
    public async Task<DhcpServerDocumentViewModel> OpenServerAsync(string hostName = Server)
    {
        var document = Factory.CreateServer(new DhcpServerRequest(hostName));
        await document.LoadAsync();
        return document;
    }

    /// <summary>A loaded leases tab.</summary>
    public async Task<DhcpLeasesDocumentViewModel> OpenLeasesAsync(DhcpLeasesRequest request)
    {
        var document = Factory.CreateLeases(request);
        await document.LoadAsync();
        return document;
    }

    /// <summary>The window disconnects and connects again (a new session on the same directory): session changes.</summary>
    public Task ReconnectAsync() => B2.ReconnectAsync(new FakeDomainControllerSession(Session, "dc02.contoso.test"));

    /// <summary>The window connects to another forest (another configuration naming context).</summary>
    public Task ReconnectToAnotherForestAsync() => B2.ReconnectAsync(new FakeDomainControllerSession(
        Session, "dc01.fabrikam.test", info => info with { ConfigurationNamingContext = "CN=Configuration,DC=fabrikam,DC=test" }));

    /// <summary>A temporary CSV file, removed when disposed.</summary>
    public static TempCsv CsvFile() => new();

    internal sealed class TempCsv : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"admng-dhcp-{Guid.NewGuid():N}.csv");

        public void Dispose() => File.Delete(Path);
    }
}
