using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using AdMng.App.Connections;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Settings;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// <em>When the program starts</em> → <em>Connect at once</em> (settings renewal N1, docs/dev/v5-settings.md D16): only the
/// first connection window at program start, only with the last connection when it uses the Windows account, Shift held at
/// start shows the Connect window, and a new window, Disconnect and the smoke test always show it.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class StartConnectUiTests
{
    private const string Profile = "Biuro Łódź";

    [Fact]
    public Task FirstWindow_ConnectsAtOnce_WithAWindowsAccountProfile() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync(AuthenticationMode.CurrentUser);
        var manager = Manager(context);

        manager.OpenNewConnection(connectAtOnce: true);

        var main = await MainWindowAsync();
        Assert.Equal(1, context.Connector.ConnectCount);
        Assert.Equal(FakeDirectoryBuilder.DefaultDomain, main.Shell.Connection?.Identity?.DomainDnsName);
        Assert.DoesNotContain(ConnectWindows(), w => w.IsVisible);
        context.AssertHealthy();
    });

    [Fact]
    public Task NewWindow_ShowsConnectWindow() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync(AuthenticationMode.CurrentUser);
        var manager = Manager(context);
        manager.OpenNewConnection(connectAtOnce: true);
        var main = await MainWindowAsync();

        // Ctrl+Shift+N: a Connect window of a new connection, which waits for the operator.
        main.Shell.NewConnectionWindowCommand.Execute(null);
        var connect = await VisibleConnectWindowAsync();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.True(connect.IsVisible);
        Assert.Equal(1, context.Connector.ConnectCount);
        Assert.False(connect.ViewModel.IsBusy);
        Assert.Equal(Profile, connect.ViewModel.SelectedProfile?.Name);
        connect.Close();
        context.AssertHealthy();
    });

    [Fact]
    public Task AfterDisconnect_ShowsConnectWindow() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync(AuthenticationMode.CurrentUser);
        var manager = Manager(context);
        manager.OpenNewConnection(connectAtOnce: true);
        var main = await MainWindowAsync();

        await main.Shell.DisconnectCommand.ExecuteAsync(null);
        var connect = await VisibleConnectWindowAsync();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.Same(main, connect.Owner);
        Assert.Equal(1, context.Connector.ConnectCount);
        Assert.False(connect.ViewModel.IsBusy);
        context.AssertHealthy();
    });

    [Fact]
    public Task FailedAutoConnect_LeavesWindowOpen() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync(AuthenticationMode.CurrentUser);
        context.Connector.ConnectError = new DirectoryException(DirectoryErrorKind.ServerUnavailable, "Kontroler domeny nie odpowiada.");
        var manager = Manager(context);

        manager.OpenNewConnection(connectAtOnce: true);
        var connect = await VisibleConnectWindowAsync();
        await UiWait.UntilAsync(() => context.Connector.ConnectCount == 1 && !connect.ViewModel.IsBusy, "the connect at once to end");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        Assert.True(connect.IsVisible);
        Assert.Equal(PageStatusKind.Error, connect.ViewModel.Status.Current.Kind);
        Assert.True(connect.ViewModel.ConnectCommand.CanExecute(null));
        Assert.DoesNotContain(Application.Current.Windows.OfType<MainWindow>(), w => w.IsVisible);

        // The operator connects by hand, as after any failed Connect.
        context.Connector.ConnectError = null;
        await connect.ViewModel.ConnectCommand.ExecuteAsync(null);
        await MainWindowAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task ShiftHeld_ShowsConnectWindow() => WpfTestHost.RunAsync(async () =>
    {
        // App.Start passes "connect at once" only without Shift (D16); the other modifiers do not count.
        Assert.False(App.ConnectsAtOnce(ModifierKeys.Shift));
        Assert.False(App.ConnectsAtOnce(ModifierKeys.Shift | ModifierKeys.Control));
        Assert.True(App.ConnectsAtOnce(ModifierKeys.None));
        Assert.True(App.ConnectsAtOnce(ModifierKeys.Control));

        await using var context = await CreateContextAsync(AuthenticationMode.CurrentUser);
        var manager = Manager(context);
        manager.OpenNewConnection(connectAtOnce: App.ConnectsAtOnce(ModifierKeys.Shift));
        var connect = await VisibleConnectWindowAsync();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.True(connect.IsVisible);
        Assert.Equal(0, context.Connector.ConnectCount);
        Assert.Equal(Profile, connect.ViewModel.SelectedProfile?.Name);
        connect.Close();
        context.AssertHealthy();
    });

    [Fact]
    public void AppStart_ReadsShiftBeforeTheHost_AndHandsItToTheFirstWindowOnly()
    {
        // Only a start with Shift held proves the key itself (Windows, by hand); this pins how App.Start reads and passes it:
        // first, from both Keyboard.Modifiers and GetAsyncKeyState, and only to the one OpenNewConnection of the first window.
        var app = File.ReadAllText(Path.Combine(SourceDirectory(), "App.xaml.cs"));
        var start = app[app.IndexOf("private async void Start(", StringComparison.Ordinal)..];
        var read = start.IndexOf("var connectAtOnce = ConnectsAtOnce(ModifiersAtStart());", StringComparison.Ordinal);
        Assert.True(read >= 0, "App.Start reads Shift into connectAtOnce.");
        Assert.True(read < start.IndexOf("AppHost.Build(", StringComparison.Ordinal), "Shift is read before the host is built.");
        Assert.Contains("_windows.OpenNewConnection(connectAtOnce: connectAtOnce);", start, StringComparison.Ordinal);
        Assert.Single(app.Split("OpenNewConnection(").Skip(1));
        Assert.Contains("Keyboard.Modifiers | (GetAsyncKeyState(VirtualKeyShift) < 0 ? ModifierKeys.Shift : ModifierKeys.None)", app, StringComparison.Ordinal);
    }

    [Fact]
    public Task ConnectAtOnce_NeedsTheWindowsAccount() => WpfTestHost.RunAsync(async () =>
    {
        // A last connection with another account would need a password: the Connect window waits for it.
        await using var context = await CreateContextAsync(AuthenticationMode.Credentials);
        var manager = Manager(context);

        manager.OpenNewConnection(connectAtOnce: true);
        var connect = await VisibleConnectWindowAsync();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.True(connect.IsVisible);
        Assert.Equal(0, context.Connector.ConnectCount);
        connect.Close();
        context.AssertHealthy();
    });

    [Fact]
    public Task SmokeTest_NeverAutoConnects() => WpfTestHost.RunAsync(async () =>
    {
        // The smoke test does not go through App.Start (App.OnStartup returns after SmokeTest.Start) and shows its Connect
        // windows as resolved from the services - such a window never connects at once, whatever the settings say.
        var files = System.IO.Directory.GetFiles(SourceDirectory(), "SmokeTest*.cs");
        Assert.Contains(files, f => Path.GetFileName(f) == "SmokeTest.cs");
        Assert.True(files.Length > 1, "The smoke test's partial files are read too.");
        foreach (var file in files)
        {
            var smokeTest = File.ReadAllText(file);
            Assert.DoesNotContain("ConnectsAtOnce", smokeTest, StringComparison.Ordinal);
            Assert.DoesNotContain("ConnectAtStart", smokeTest, StringComparison.Ordinal);
            Assert.DoesNotContain("OpenNewConnection", smokeTest, StringComparison.Ordinal);
        }

        await using var context = await CreateContextAsync(AuthenticationMode.CurrentUser);
        var connect = context.Services.GetRequiredService<ConnectWindow>();
        UiTestSupport.ShowOffScreen(connect);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.Equal(0, context.Connector.ConnectCount);
        Assert.Equal(Profile, connect.ViewModel.SelectedProfile?.Name);
        connect.Close();
        context.AssertHealthy();
    });

    /// <summary>A context whose settings ask to connect at once with the last connection <see cref="Profile"/>.</summary>
    private static async Task<UiTestContext> CreateContextAsync(AuthenticationMode authentication)
    {
        var context = await UiTestContext.CreateAsync();
        context.Connector.NonOwning = true;
        await context.Services.GetRequiredService<ISettingsStore>().UpdateAsync(
            s =>
            {
                s.Startup = StartupChoice.ConnectWithLastProfile;
                s.ConnectionProfiles.Add(new ConnectionProfile
                {
                    Name = Profile,
                    Domain = FakeDirectoryBuilder.DefaultDomain,
                    Authentication = authentication,
                    UserName = authentication == AuthenticationMode.CurrentUser ? null : "administrator@contoso.test",
                });
                s.LastProfileName = Profile;
            },
            TestContext.Current.CancellationToken);
        return context;
    }

    private static ConnectionWindowManager Manager(UiTestContext context) => context.Host.Services.GetRequiredService<ConnectionWindowManager>();

    private static List<ConnectWindow> ConnectWindows() => [.. Application.Current.Windows.OfType<ConnectWindow>()];

    private static async Task<ConnectWindow> VisibleConnectWindowAsync()
    {
        await UiWait.UntilAsync(() => ConnectWindows().Any(w => w.IsVisible), "a Connect window");
        return ConnectWindows().Single(w => w.IsVisible);
    }

    private static async Task<MainWindow> MainWindowAsync()
    {
        await UiWait.UntilAsync(
            () => Application.Current.Windows.OfType<MainWindow>().Any(w => w.IsVisible && w.Shell.Connection?.Identity is not null),
            "the main window of the connection");
        var main = Application.Current.Windows.OfType<MainWindow>().Single(w => w.IsVisible);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        return main;
    }

    private static string SourceDirectory() =>
        typeof(StartConnectUiTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "AdMng.AppSourceDirectory").Value!;
}
