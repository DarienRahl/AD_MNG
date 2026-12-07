using AdMng.Core.Directory;
using AdMng.Presentation.Connection;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Session;

/// <summary>
/// N1, N3 and N4 of the settings renewal (docs/dev/v5-settings.md, D16): the Connect window connects at once at program start
/// only with the last profile on the Windows account, and every connection carries the time limits of the settings.
/// </summary>
public class ConnectSettingsTests
{
    private const string Profile = "Biuro Łódź";

    [Fact]
    public async Task Connect_PassesTheTimeLimits()
    {
        var (vm, harness) = Create();
        await harness.Settings.UpdateAsync(
            s => s.Connection = new ConnectionTimeSettings { RequestTimeoutSeconds = 90, ConnectTimeoutSeconds = 20 },
            TestContext.Current.CancellationToken);
        vm.Initialize();

        await vm.ConnectCommand.ExecuteAsync(null);

        var options = Assert.IsType<ConnectionOptions>(harness.Connector.LastOptions);
        Assert.Equal(TimeSpan.FromSeconds(90), options.RequestTimeout);
        Assert.Equal(TimeSpan.FromSeconds(20), options.ConnectTimeout);
    }

    [Fact]
    public async Task Connect_WithDefaultSettings_PassesTheDefaultLimits()
    {
        var (vm, harness) = Create();
        vm.Initialize();

        await vm.ConnectCommand.ExecuteAsync(null);

        var options = Assert.IsType<ConnectionOptions>(harness.Connector.LastOptions);
        Assert.Equal(new ConnectionOptions().RequestTimeout, options.RequestTimeout);
        Assert.Equal(new ConnectionOptions().ConnectTimeout, options.ConnectTimeout);
    }

    [Fact]
    public async Task ChangeDomainController_KeepsTheLimitsOfTheConnection_WhenTheSettingsChangedSince()
    {
        // Section 5 of the note: new limits count from the next connection. Change domain controller is not one - the new
        // session takes the options of the session it replaces, whatever the settings say now.
        // What this proves about Presentation is that the session manager switches through ConnectToServerAsync and does
        // not reconnect with options built from today's settings (ConnectCount stays 1). The 90/20 s below come from the
        // fake connector's copy of the options it opened the session with; the real copy (ConnectionSettings.ForServer) is
        // tested by the unit test ConnectionSettingsForServerTests (AdMng.Directory.IntegrationTests, Unit/).
        var (vm, harness) = Create();
        harness.Connector.SupportsServerSwitch = true;
        await harness.Settings.UpdateAsync(
            s => s.Connection = new ConnectionTimeSettings { RequestTimeoutSeconds = 90, ConnectTimeoutSeconds = 20 },
            TestContext.Current.CancellationToken);
        vm.Initialize();
        await vm.ConnectCommand.ExecuteAsync(null);
        await harness.Settings.UpdateAsync(
            s => s.Connection = new ConnectionTimeSettings { RequestTimeoutSeconds = 30, ConnectTimeoutSeconds = 5 },
            TestContext.Current.CancellationToken);

        var switched = await harness.Sessions.SwitchDomainControllerAsync("dc02.contoso.test", null, TestContext.Current.CancellationToken);

        Assert.Equal("dc02.contoso.test", switched.Session.Info.Server);
        Assert.Same(switched.Session, harness.Sessions.Current);
        Assert.Equal(1, harness.Connector.ConnectCount);
        var options = Assert.IsType<ConnectionOptions>(harness.Connector.LastServerSwitchOptions);
        Assert.Equal("dc02.contoso.test", options.Server);
        Assert.Equal(TimeSpan.FromSeconds(90), options.RequestTimeout);
        Assert.Equal(TimeSpan.FromSeconds(20), options.ConnectTimeout);
    }

    [Fact]
    public async Task ConnectAtStart_ConnectsWithTheLastProfile_OnTheWindowsAccount()
    {
        var (vm, harness) = Create();
        await SeedAsync(harness, StartupChoice.ConnectWithLastProfile, AuthenticationMode.CurrentUser);
        var connected = 0;
        vm.Connected += (_, _) => connected++;

        Assert.True(await vm.ConnectAtStartAsync());

        Assert.Equal(1, harness.Connector.ConnectCount);
        Assert.Equal(1, connected);
        Assert.Equal("dc01.contoso.test", harness.Connector.LastOptions!.Server);
        Assert.Equal(Profile, vm.SelectedProfile?.Name);
    }

    [Fact]
    public async Task ConnectAtStart_ShowsTheWindow_WhenTheChoiceIsTheConnectWindow()
    {
        var (vm, harness) = Create();
        await SeedAsync(harness, StartupChoice.ShowConnectWindow, AuthenticationMode.CurrentUser);

        Assert.False(await vm.ConnectAtStartAsync());

        Assert.Equal(0, harness.Connector.ConnectCount);
        Assert.Equal(Profile, vm.SelectedProfile?.Name);
    }

    [Theory]
    [InlineData(AuthenticationMode.Credentials)]
    [InlineData(AuthenticationMode.SimpleBind)]
    public async Task ConnectAtStart_ShowsTheWindow_ForAProfileWithAnotherAccount(AuthenticationMode authentication)
    {
        var (vm, harness) = Create();
        await SeedAsync(harness, StartupChoice.ConnectWithLastProfile, authentication);

        Assert.False(await vm.ConnectAtStartAsync());

        Assert.Equal(0, harness.Connector.ConnectCount);
    }

    [Fact]
    public async Task ConnectAtStart_ShowsTheWindow_WithoutALastProfile()
    {
        var (vm, harness) = Create();
        await SeedAsync(harness, StartupChoice.ConnectWithLastProfile, AuthenticationMode.CurrentUser);
        await harness.Settings.UpdateAsync(s => s.LastProfileName = null, TestContext.Current.CancellationToken);

        Assert.False(await vm.ConnectAtStartAsync());

        Assert.Equal(0, harness.Connector.ConnectCount);
    }

    [Fact]
    public async Task ConnectAtStart_Failure_LeavesTheWindowWithItsStatusLine()
    {
        var (vm, harness) = Create();
        await SeedAsync(harness, StartupChoice.ConnectWithLastProfile, AuthenticationMode.CurrentUser);
        harness.Connector.ConnectError = new DirectoryException(DirectoryErrorKind.ServerUnavailable, "down");
        var connected = 0;
        vm.Connected += (_, _) => connected++;

        Assert.True(await vm.ConnectAtStartAsync());

        Assert.Equal(1, harness.Connector.ConnectCount);
        Assert.Equal(0, connected);
        Assert.Equal(PageStatusKind.Error, vm.Status.Current.Kind);
        Assert.False(vm.IsBusy);
        Assert.True(vm.ConnectCommand.CanExecute(null));
    }

    private static async Task SeedAsync(TestHarness harness, StartupChoice startup, AuthenticationMode authentication) =>
        await harness.Settings.UpdateAsync(
            s =>
            {
                s.Startup = startup;
                s.ConnectionProfiles.Add(new ConnectionProfile
                {
                    Name = Profile,
                    Domain = "contoso.test",
                    Server = "dc01.contoso.test",
                    Authentication = authentication,
                    Security = authentication == AuthenticationMode.SimpleBind ? TransportSecurity.Tls : TransportSecurity.SignAndSeal,
                    UserName = authentication == AuthenticationMode.CurrentUser ? null : "admin@contoso.test",
                });
                s.LastProfileName = Profile;
            },
            TestContext.Current.CancellationToken);

    private static (ConnectViewModel Vm, TestHarness Harness) Create()
    {
        var harness = TestHarness.Disconnected();
        var vm = new ConnectViewModel(harness.Connector, harness.Sessions, harness.Settings, harness.Localizer, harness.Errors, harness.Dispatcher)
        {
            PasswordInput = new FakePasswordInput("Tajne!Hasło1"),
        };
        return (vm, harness);
    }
}
