using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using AdMng.App.Connections;
using AdMng.App.Correspondence;
using AdMng.App.GroupPolicy;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.Core.Csv;
using AdMng.Core.Model;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Correspondence;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.GroupPolicy;
using AdMng.Presentation.GroupPolicy.AdministrativeTemplates;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.UserMessages;
using AdMng.Presentation.Views;
using AdMng.Presentation.Watchdog;
using AdMng.Watchdog.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AdMng.App;

/// <summary>
/// <c>AdMng.exe --smoke-test</c> (CI on Windows): builds the real host with every service, renders the connect window,
/// the main window (disconnected) with the Watchdog tab (not configured), the Watchdog certificate confirmation, the
/// computer windows (K1), Korespondencja with every tab (U5), the DNS documents (N1), the Certificates window (P2a) and the
/// "Paste a list" and basket windows and the dialogs of this release off-screen in English and Polish, and fails on any exception or WPF binding error. Exit codes: 0 =
/// passed, 1 = failures (printed to stderr), 2 = did not finish within <see cref="FailSafe"/> (a hang, not a slow run: each
/// language pass prints its time). Settings go to a temporary folder that is deleted afterwards; nothing touches a directory, a
/// watchdog service, a certificate authority or Outlook (<see cref="OfflineOutlook"/>).
/// </summary>
/// <remarks>
/// Every language pass works in two fresh connection scopes (design note docs/dev/multi-window.md 10.4): two main windows,
/// disconnected (the published exe has no fake directory, so connected windows and a second domain are covered by the UI
/// tests), the connect window of a new connection, and the connection chrome and message dialog header in every palette
/// colour, light and dark. A shell is disposed with its window, so a scope is never reused for the second pass.
/// </remarks>
internal static partial class SmokeTest
{
    public const int Passed = 0;
    public const int Failed = 1;
    public const int TimedOut = 2;

    private const int AttachParentProcess = -1;
    private const int StdErrorHandle = -12;

    /// <summary>The limit of a run that hangs. Rendering every window twice takes about 25 s on the CI agents, so the limit
    /// leaves room for a slow agent: it stops a hang, it is no performance budget.</summary>
    private static readonly TimeSpan FailSafe = TimeSpan.FromSeconds(120);

    // Rooted here: a timer referenced only by the (possibly stuck) async state machine could be collected and never fire.
    private static Timer? _failSafe;

    public static void Start(App app, StartupOptions options)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);

        // Best effort: show the report in the console the test was started from (AdMng.exe is a GUI application) -
        // unless the error output is already redirected (CI captures it into a file).
        if (GetStdHandle(StdErrorHandle) is 0 or -1)
        {
            _ = AttachConsole(AttachParentProcess);
        }

        if (!OpenReport(options))
        {
            app.Shutdown(Failed);
            return;
        }

        var failSafe = _failSafe = new Timer(
            static _ =>
            {
                Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE TEST TIMED OUT after {FailSafe.TotalSeconds:0} s."));
                Environment.Exit(TimedOut);
            },
            null,
            FailSafe,
            Timeout.InfiniteTimeSpan);

        // The seed of the Store package's AppData matrix (docs/dev/microsoft-store.md D14, P3) writes its folder and ends: no window.
        if (options.SmokeAppData is { Mode: SmokeAppDataMode.Seed } seed)
        {
            RunSeed(app, seed.Folder, failSafe);
            return;
        }

        Run(app, options, failSafe);
    }

    private static async void Run(App app, StartupOptions options, Timer failSafe)
    {
        var failures = new List<string>();
        var settingsDirectory = Path.Combine(Path.GetTempPath(), "AdMng-smoke-" + Guid.NewGuid().ToString("N"));
        using var bindings = BindingErrorListener.Install();
        IHost? host = null;
        GlobalExceptionHandler? exceptions = null;
        try
        {
            // Whether the run has package identity, before anything else: --expect-packaged fails a run without it (D8).
            CheckPackage(options, failures);

            // Never Outlook (CI agents have none, and the smoke test must not start one): Korespondencja runs over an Outlook
            // that is not installed.
            host = AppHost.Build(options with { SettingsDirectory = settingsDirectory }, OfflineOutlook.Use);
            exceptions = host.Services.GetRequiredService<GlobalExceptionHandler>();
            exceptions.Recorder = ex => failures.Add($"Unhandled exception: {ex}");
            exceptions.Attach(app);

            // The edition the About box and the problem report name (D12): the zip edition here, the package's in the package.
            CheckEdition(options, host.Services.GetRequiredService<IAppDistribution>(), failures);

            // No motion in the smoke test, whatever the command line or the settings say: every window is rendered
            // with its final values (the host also forces it off for --smoke-test; this is the explicit switch).
            host.Services.GetRequiredService<MotionService>().ForceOff();
            await AppHost.InitializeAsync(host.Services, options).ConfigureAwait(true);

            // Track R: the embedded engine runs in the published program (once; it is language independent).
            await CheckPowerShellEngineAsync().ConfigureAwait(true);

            // The probes of the Store package (M3: P1-P6, P8); nothing in a run without package identity. A probe that throws is one
            // failure, and the windows are still rendered.
            try
            {
                await ProbePackageAsync(options, failures).ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                failures.Add($"Packaged probe: {ex}");
            }

            var localizer = host.Services.GetRequiredService<ILocalizer>();
            foreach (var language in (string[])["en", "pl"])
            {
                var pass = System.Diagnostics.Stopwatch.StartNew();
                localizer.SetCulture(ResxLocalizer.ResolveCulture(language));
                await using (var first = host.Services.CreateAsyncScope())
                await using (var second = host.Services.CreateAsyncScope())
                {
                    await RenderWindowsAsync(first.ServiceProvider, second.ServiceProvider, localizer).ConfigureAwait(true);
                }

                // Where the time goes when a run comes near the fail-safe (printed at once: a run that hangs never reports).
                Console.Error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"smoke test: the {language} pass took {pass.Elapsed.TotalSeconds:0.0} s"));
            }
        }
        catch (Exception ex)
        {
            failures.Add($"Exception: {ex}");
        }
        finally
        {
            UiTestSupport.CloseAllWindows();
        }

        failures.AddRange(bindings.Errors.Select(e => $"Binding error: {e}"));
        exceptions?.Detach();
        Report(failures);
        if (host is not null)
        {
            try
            {
                await host.StopAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(true);
                if (host is IAsyncDisposable disposable)
                {
                    await disposable.DisposeAsync().ConfigureAwait(true);
                }
                else
                {
                    host.Dispose();
                }
            }
            catch (Exception ex)
            {
                // The exception handler is detached: report it here instead of crashing with an unrelated exit code.
                failures.Add($"Host shutdown: {ex}");
                Report([failures[^1]]);
            }
        }

        TryDelete(settingsDirectory);

        // Only now: a host that hangs while stopping is still caught by the fail-safe.
        await failSafe.DisposeAsync().ConfigureAwait(true);
        app.Shutdown(failures.Count == 0 ? Passed : Failed);
    }

    private static async Task RenderWindowsAsync(IServiceProvider services, IServiceProvider otherConnection, ILocalizer localizer)
    {
        var windows = services.GetRequiredService<IWindowService>();

        var connect = services.GetRequiredService<ConnectWindow>();
        UiTestSupport.ShowOffScreen(connect);
        connect.ViewModel.Authentication = Core.Directory.AuthenticationMode.Credentials;
        connect.ViewModel.SaveProfile = true;

        var main = services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync().ConfigureAwait(true);
        await RenderWatchdogTabAsync(main).ConfigureAwait(true);
        await RenderGroupPolicyAsync(main, services).ConfigureAwait(true);
        await RenderEventLogsAsync(main).ConfigureAwait(true);
        await RenderReadinessAsync(main).ConfigureAwait(true);
        await RenderDnsAsync(main, services).ConfigureAwait(true);
        await RenderDhcpAsync(main, services).ConfigureAwait(true);
        await RenderPkiAsync(main, services).ConfigureAwait(true);
        await RenderPkiSecurityAsync(services).ConfigureAwait(true);
        await RenderCertificatesAsync(services).ConfigureAwait(true);
        await RenderBulkCreateAsync(main, services).ConfigureAwait(true);
        await RenderPowerShellWindowsAsync(services, windows).ConfigureAwait(true);
        main.Shell.CommandPalette.OpenCommand.Execute(null);

        // A second connection window (its own scope, disconnected: grey strip, "Nie połączono") and the connect window of
        // a new connection while another window is open.
        await RenderSecondConnectionAsync(otherConnection, localizer).ConfigureAwait(true);
        RenderConnectionChrome(windows, services.GetRequiredService<IDialogViewModelFactory>(), services.GetRequiredService<IThemeService>(), localizer);

        var dialog = windows.CreateWindow(MessageDialogViewModel.TypedConfirmation(
            localizer[L.Commands.Delete], localizer.Format(L.Delete.ConfirmMany, 3, "contoso.test"), "3", localizer));
        UiTestSupport.ShowOffScreen(dialog);
        RenderCloseQuestions(windows, localizer);

        var editor = windows.CreateWindow(services.GetRequiredService<SavedViewEditorViewModel>());
        UiTestSupport.ShowOffScreen(editor);
        await RenderNamePromptAsync(windows, localizer).ConfigureAwait(true);

        var chooser = windows.CreateWindow(new ColumnChooserViewModel(localizer, null, ColumnSets.Search, ColumnSets.Container));
        UiTestSupport.ShowOffScreen(chooser);

        // Logon Hours: a sample schedule (no directory involved), editable and read-only.
        var office = Core.ActiveDirectory.LogonHours.FromLocalGrid(
            Core.ActiveDirectory.LogonHoursGrid.Create((day, hour) => day is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && hour is >= 8 and < 16), 0);
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new LogonHoursViewModel(localizer, office, TimeZoneInfo.Local, DateTimeOffset.UtcNow, "Jan Kowalski")));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new LogonHoursViewModel(localizer, null, TimeZoneInfo.Local, DateTimeOffset.UtcNow, null, localizer[L.Fields.ReadOnlyPermission])));

        // Watchdog: the certificate confirmation on the first connection and after a change (stage B design 18 item 1).
        RenderWatchdogCertificateWindows(windows, localizer);

        // ---- C2a: object dialogs in the disconnected state the factory produces without a DC (the property sheet and
        // Reset Password show "not connected"). The object and container pickers need a session: UI tests cover them.
        RenderComputerWindows(services, windows);
        RenderObjectDialogs(windows, services.GetRequiredService<IDialogViewModelFactory>());
        await RenderToolWindowsAsync(services, windows).ConfigureAwait(true); // C2b
        await RenderCorrespondenceAsync(services, windows, localizer).ConfigureAwait(true);
        await RenderHelpdeskAsync(main, services).ConfigureAwait(true);
        await RenderPermissionOptionsAsync(main, services).ConfigureAwait(true);
        await RenderSecurityViewAsync().ConfigureAwait(true);
        await RenderPasteListAsync(main, services).ConfigureAwait(true);
        await RenderGroupSyncAsync(main, services).ConfigureAwait(true);
        await RenderReportsAsync(main, services).ConfigureAwait(true);
        await RenderComparisonsAsync(services, windows).ConfigureAwait(true);
        await RenderDelegationAsync(main, services).ConfigureAwait(true);
        RenderRareTabs(services, windows);
        RenderExchangeAttributes(services, windows);

        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        main.Shell.CommandPalette.CloseCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        UiTestSupport.CloseAllWindows();
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
    }

    /// <summary>
    /// The close question of a window that executes changes (the owner's decision D-A): with three answers, and with two and
    /// the reason why the execution cannot go on without the window. Enter and Esc keep the window; Stop is destructive.
    /// </summary>
    private static void RenderCloseQuestions(IWindowService windows, ILocalizer localizer)
    {
        var running = localizer.Format(
            L.ChangeStatus.Executing, localizer[L.Commands.ResetPassword].TrimEnd('.', '…'), "contoso.test", Presentation.Feedback.PageStatusText.Progress(localizer, 12, 300));
        var questions = new (string Message, bool CanContinue)[]
        {
            (localizer.Format(L.CloseWork.Changes, running), true),
            ($"{localizer.Format(L.CloseWork.StopChanges, running)}\n\n{localizer[L.CloseWork.NoBackgroundPasswords]}", false),
        };
        foreach (var (message, canContinue) in questions)
        {
            var question = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.CloseQuestion(localizer[L.Commands.ResetPassword], message, canContinue, localizer));
            UiTestSupport.ShowOffScreen(question);
            if ((question.ContinueButton.Visibility == System.Windows.Visibility.Visible) != canContinue
                || !question.CancelButton.IsDefault || !question.CancelButton.IsCancel
                || !Equals(question.CancelButton.Content, localizer[L.CloseWork.KeepOpen])
                || !Equals(question.ConfirmButton.Content, localizer[L.CloseWork.StopAndClose]))
            {
                throw new InvalidOperationException($"The close question with {(canContinue ? 3 : 2)} answers has the wrong buttons.");
            }
        }
    }

    /// <summary>
    /// The name prompt of the folders of saved queries (docs/dev/p4-saved-queries.md) with a name it refuses: the reason shows
    /// and OK is not offered.
    /// </summary>
    private static async Task RenderNamePromptAsync(IWindowService windows, ILocalizer localizer)
    {
        var prompt = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.TextPrompt(
            new NamePrompt(localizer[L.SavedQueries.NewFolderTitle], localizer[L.Views.Name], "Konta", _ => localizer[L.SavedQueries.NameTaken]),
            localizer));
        UiTestSupport.ShowOffScreen(prompt);
        await UiTestSupport.WaitForIdleAsync(rounds: 1).ConfigureAwait(true);
        if (prompt.ViewModel.ConfirmCommand.CanExecute(null)
            || prompt.InputErrorNote.Visibility != System.Windows.Visibility.Visible
            || prompt.InputErrorText.Text != localizer[L.SavedQueries.NameTaken])
        {
            throw new InvalidOperationException("The name prompt accepts a refused name or does not say why it is refused.");
        }
    }

    /// <summary>The main window of another connection scope and the connect window of a new connection.</summary>
    private static async Task RenderSecondConnectionAsync(IServiceProvider services, ILocalizer localizer)
    {
        var main = services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync().ConfigureAwait(true);
        if (main.Shell.ConnectionColor is not null || main.Shell.IsConnected || ConnectionChrome.GetConnectionId(main) is null)
        {
            throw new InvalidOperationException("A disconnected connection window should have a connection id and a grey strip.");
        }

        var connect = services.GetRequiredService<ConnectWindow>();
        connect.Title = localizer.Format(L.Connections.NewConnectionTitle, localizer[L.App.Title]);
        UiTestSupport.ShowOffScreen(connect);
    }

    /// <summary>
    /// The identity chrome of a child window and the header of a message dialog in every palette colour, in the light and
    /// the dark theme (no session needed: the identity is a sample).
    /// </summary>
    private static void RenderConnectionChrome(IWindowService windows, IDialogViewModelFactory factory, IThemeService theme, ILocalizer localizer)
    {
        var modes = (ThemePreference[])[ThemePreference.Light, ThemePreference.Dark];
        for (var m = 0; m < modes.Length; m++)
        {
            theme.Apply(modes[m]);
            foreach (var color in ConnectionColors.Palette)
            {
                var identity = Sample(color);
                var dialog = MessageDialogViewModel.Confirmation(localizer[L.Commands.Delete], localizer.Format(L.Delete.ConfirmMany, 3, "fabrikam.test"), destructive: true, localizer);
                dialog.ConnectionHeader = ConnectionChrome.HeaderText(identity, localizer);
                dialog.ConnectionColor = color;
                UiTestSupport.ShowOffScreen(windows.CreateWindow(dialog));
            }

            // A child window with the strip and header line (one per theme keeps the run short).
            var log = windows.CreateWindow(factory.CreateSessionLog());
            ConnectionChrome.Apply(log, Sample(ConnectionColors.Palette[m]), localizer);
            UiTestSupport.ShowOffScreen(log);
            if (!log.Title.EndsWith(" – fabrikam.test", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"The child window title has no connection suffix: {log.Title}");
            }
        }

        theme.Apply(ThemePreference.System);

        static ConnectionIdentity Sample(ConnectionColor color) => new()
        {
            DomainDnsName = "fabrikam.test",
            DomainNetBiosName = "FABRIKAM",
            BoundIdentity = @"FABRIKAM\anna.zielińska",
            Color = color,
        };
    }

    /// <summary>
    /// "Potwierdź certyfikat usługi Watchdog" for a sample self-signed certificate: not trusted yet, and changed since it was
    /// pinned (old and new fingerprint). No service is contacted.
    /// </summary>
    private static void RenderWatchdogCertificateWindows(IWindowService windows, ILocalizer localizer)
    {
        var now = DateTimeOffset.UtcNow;
        var certificate = new WatchdogServerCertificate
        {
            Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("admng-wd.contoso.com"))),
            Subject = "CN=admng-wd.contoso.com",
            DnsNames = ["admng-wd.contoso.com", "admng-wd"],
            NotBefore = now.AddDays(-1),
            NotAfter = now.AddYears(2),
        };
        var previous = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("previous")));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new WatchdogCertificateTrustViewModel(localizer, certificate, null, "admng-wd.contoso.com:8443", now, TimeZoneInfo.Local)));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new WatchdogCertificateTrustViewModel(localizer, certificate, previous, "admng-wd.contoso.com:8443", now, TimeZoneInfo.Local)));
    }

    /// <summary>
    /// The Watchdog tab (Tools → Watchdog) of a fresh installation: no service address in the settings, so the tab shows
    /// the connection banner and the address editor without any network call; "Change address" is exercised too.
    /// </summary>
    private static async Task RenderWatchdogTabAsync(MainWindow main)
    {
        var shell = main.Shell;
        if (!shell.ShowWatchdogCommand.CanExecute(null))
        {
            throw new InvalidOperationException("Tools → Watchdog is not available.");
        }

        shell.ShowWatchdogCommand.Execute(null);
        var watchdog = shell.Documents.OfType<WatchdogDocumentViewModel>().SingleOrDefault()
            ?? throw new InvalidOperationException("Tools → Watchdog did not open the Watchdog tab.");
        await watchdog.Connecting.ConfigureAwait(true);
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        if (watchdog.ConnectionState != WatchdogConnectionState.NotConfigured || !watchdog.ShowAddressEditor)
        {
            throw new InvalidOperationException($"The Watchdog tab should wait for an address, but is {watchdog.ConnectionState}.");
        }

        // An address that is not https:// is refused before anything is stored or sent.
        watchdog.ServiceUrlInput = "http://admng-wd.contoso.com:8443";
        await watchdog.ConnectCommand.ExecuteAsync(null).ConfigureAwait(true);
        if (watchdog.ServiceUrlError is null || watchdog.ConnectionState != WatchdogConnectionState.NotConfigured)
        {
            throw new InvalidOperationException("The Watchdog tab accepted an http:// address.");
        }

        watchdog.ServiceUrlInput = string.Empty;
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
    }

    /// <summary>
    /// Group Policy (K2, K3, K4, K5, K6), disconnected: the eight documents ("not connected"; the administrative templates editor, the
    /// security settings editor, the model of a computer and the Group Policy diagnostics too), the name dialog (new, copy, rename), the GPO
    /// picker, the backup window in every mode, the comparison, the WMI filter editor (new, edit) and the change plan
    /// preview with SYSVOL rows (a sample plan; nothing is executed). No DC and no SYSVOL share is contacted.
    /// </summary>
    /// <summary>
    /// Track E: the reader, the lockout source of an account, the failed logons, the account history, the logons on a computer
    /// and the hardening readiness as tabs of the (disconnected) main window – every view with its "not connected" or "not
    /// supported" state.
    /// </summary>
    private static async Task RenderEventLogsAsync(MainWindow main)
    {
        var shell = main.Shell;
        if (!shell.IsEventLogsAvailable)
        {
            throw new InvalidOperationException("The main window has no event log services.");
        }

        foreach (var request in new Presentation.EventLogs.EventLogDocumentRequest[]
        {
            new(Presentation.EventLogs.EventLogDocumentKind.Reader),
            new(Presentation.EventLogs.EventLogDocumentKind.Lockout) { UserDn = "CN=Jan Kowalski,OU=IT,OU=Pracownicy,OU=Firma," + GroupPolicySamples.DomainDn, Name = "Jan Kowalski" },
            new(Presentation.EventLogs.EventLogDocumentKind.FailedLogons),
            new(Presentation.EventLogs.EventLogDocumentKind.History) { ObjectDn = "CN=Jan Kowalski,OU=IT,OU=Pracownicy,OU=Firma," + GroupPolicySamples.DomainDn, Name = "Jan Kowalski" },
            new(Presentation.EventLogs.EventLogDocumentKind.ComputerLogons) { ComputerDn = "CN=WAW-PC001,OU=Komputery,OU=Firma," + GroupPolicySamples.DomainDn, Name = "WAW-PC001" },
            new(Presentation.EventLogs.EventLogDocumentKind.Hardening),
        })
        {
            _ = shell.OpenEventLogDocument(request) ?? throw new InvalidOperationException("An event log document did not open.");
            await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Stage S: "Gotowość środowiska" as a tab of the (disconnected) main window – no check runs without a session, so the view
    /// shows its notes and "not connected"; a check over the fake directory is covered by the UI tests.
    /// </summary>
    private static async Task RenderReadinessAsync(MainWindow main)
    {
        var shell = main.Shell;
        if (!shell.IsReadinessAvailable || !shell.ShowReadinessCommand.CanExecute(null))
        {
            throw new InvalidOperationException("Tools → Check environment readiness is not available.");
        }

        shell.ShowReadinessCommand.Execute(null);
        var readiness = shell.Documents.OfType<Presentation.Readiness.ReadinessDocumentViewModel>().SingleOrDefault()
            ?? throw new InvalidOperationException("The readiness check did not open as a tab.");
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
        if (readiness.IsLoading || readiness.QuickCheckCommand.CanExecute(null))
        {
            throw new InvalidOperationException("The readiness check of a disconnected window should wait for a connection.");
        }
    }

    private static async Task RenderGroupPolicyAsync(MainWindow main, IServiceProvider services)
    {
        var shell = main.Shell;
        if (!shell.IsGroupPolicyAvailable)
        {
            throw new InvalidOperationException("The main window has no Group Policy services.");
        }

        foreach (var request in new GroupPolicyDocumentRequest[]
        {
            new(GroupPolicyDocumentKind.Objects),
            new(GroupPolicyDocumentKind.Object) { GpoId = GroupPolicySamples.PasswordsId, Name = "Stacje robocze – Zasady haseł", Tab = GpoDocumentTab.Status },
            new(GroupPolicyDocumentKind.Scope) { ContainerDn = "OU=Komputery,OU=Firma," + GroupPolicySamples.DomainDn, Name = "Komputery" },
            new(GroupPolicyDocumentKind.WmiFilters),
            new(GroupPolicyDocumentKind.AdministrativeTemplates) { GpoId = GroupPolicySamples.PasswordsId, Name = "Stacje robocze – Zasady haseł" },
            new(GroupPolicyDocumentKind.SecuritySettings) { GpoId = GroupPolicySamples.PasswordsId, Name = "Stacje robocze – Zasady haseł" },
            new(GroupPolicyDocumentKind.Modeling) { ComputerDn = "CN=WAW-PC001,OU=Komputery,OU=Firma," + GroupPolicySamples.DomainDn, Name = "WAW-PC001" },
            new(GroupPolicyDocumentKind.Diagnostics),
            new(GroupPolicyDocumentKind.SettingsSearch) { SearchText = "hasło" },
            new(GroupPolicyDocumentKind.Cleanup),
        })
        {
            var document = shell.OpenGroupPolicyDocument(request) ?? throw new InvalidOperationException("A Group Policy document did not open.");
            await document.LoadAsync().ConfigureAwait(true);
            await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        }

        var windows = services.GetRequiredService<IWindowService>();
        var gp = services.GetRequiredService<GroupPolicyServices>();
        var passwords = GroupPolicySamples.Gpo(GroupPolicySamples.PasswordsId, "Stacje robocze – Zasady haseł");
        var remoteDesktop = GroupPolicySamples.Gpo(GroupPolicySamples.RemoteDesktopId, "Stacje robocze – Pulpit zdalny");
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new NewGpoViewModel(gp.Ui, NewGpoMode.New, "Nowy obiekt zasad grupy", "Komputery")));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new NewGpoViewModel(gp.Ui, NewGpoMode.Copy, "Kopia Stacje robocze – Zasady haseł", null, passwords.DisplayName)));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new NewGpoViewModel(gp.Ui, NewGpoMode.Rename, passwords.DisplayName, null, passwords.DisplayName)));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new GpoPickerViewModel(gp.Ui, gp.Reader, "Połącz istniejący GPO z Komputery", multiSelect: false, [])));
        foreach (var mode in Enum.GetValues<GpoBackupMode>())
        {
            UiTestSupport.ShowOffScreen(windows.CreateWindow(new GpoBackupViewModel(gp, mode, mode == GpoBackupMode.Restore ? [] : [passwords])));
        }

        UiTestSupport.ShowOffScreen(windows.CreateWindow(new GpoComparisonViewModel(gp, passwords, remoteDesktop)));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new WmiFilterEditorViewModel(gp.Ui, null)));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new WmiFilterEditorViewModel(gp.Ui, GroupPolicySamples.Filter())));
        var templates = services.GetRequiredService<GroupPolicyViewModelFactory>();
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new CentralStoreUpdateViewModel(gp, templates.Definitions, templates.Loader)));

        // K7: "Kopiuj ustawienia" in copy mode (one refused setting) and in merge mode.
        IReadOnlyList<Presentation.GroupPolicy.Copy.GpoCopyItem> copyItems =
        [
            new(new(passwords.Id, "S|Computer|System Access|MinimumPasswordLength"), passwords.DisplayName, "Minimalna długość hasła",
                "Konfiguracja komputera › Zasady › Ustawienia systemu Windows › Ustawienia zabezpieczeń › Zasady konta › Zasady haseł", "12 znaków", null),
            new(new(passwords.Id, "I|Computer|Groups|User|serwis_łódź", "{7A1B2C3D-4E5F-4061-8273-94A5B6C7D8E9}"), passwords.DisplayName, "serwis_łódź",
                "Konfiguracja komputera › Preferencje › Ustawienia panelu sterowania › Użytkownicy i grupy lokalne", "(ustawione – ukryte)",
                Core.GroupPolicy.Search.GpoUnitRefusal.Secret),
        ];
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new Presentation.GroupPolicy.Copy.GpoCopySettingsViewModel(gp.Ui, copyItems, remoteDesktop.DisplayName)));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new Presentation.GroupPolicy.Copy.GpoCopySettingsViewModel(gp.Ui, copyItems,
            new Presentation.GroupPolicy.Copy.GpoMergeInfo(passwords.DisplayName, remoteDesktop.DisplayName, null, true, true, ["Obiekty GPO mają różne filtry WMI."]))));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new ChangePlanPreviewViewModel(gp.Ui, gp.Engines,
            new ChangePlanPreviewRequest(GroupPolicySamples.Plan("dc01.contoso.test"), "Import ustawień")
            {
                Notes = [gp.Localizer.Format(L.GroupPolicy.PdcNote, "dc01.contoso.test", "dc02.contoso.test")],
            })));
        await UiTestSupport.WaitForIdleAsync(rounds: 2).ConfigureAwait(true);
    }

    /// <summary>
    /// C2a: property sheet, New Object (every kind), Reset Password (one and many accounts), Copy user, Extract values (of a
    /// container and of a selection), Mail addresses (of an OU and of the members of a group), the sheet editor, Surname change,
    /// Copy memberships, UPN suffix change (of an OU and of the members of a group), Inactive accounts (of the domain, of an
    /// OU and of accounts handed over from the account review), Delete quarantined accounts, Find and Change Domain
    /// Controller.
    /// </summary>
    private static void RenderObjectDialogs(IWindowService windows, IDialogViewModelFactory factory)
    {
        const string Parent = "OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test";
        const string User = "CN=Jan Kowalski," + Parent;
        IWindowViewModel[] dialogs =
        [
            factory.CreatePropertySheet(User),
            factory.CreateNewObject(ObjectKind.User, Parent),
            factory.CreateNewObject(ObjectKind.Group, Parent),
            factory.CreateNewObject(ObjectKind.OrganizationalUnit, Parent),
            factory.CreateNewObject(ObjectKind.Computer, Parent),
            factory.CreateNewObject(ObjectKind.Contact, Parent),
            factory.CreateResetPassword([User]),
            factory.CreateResetPassword([User, "CN=Łukasz Wiśniewski," + Parent]),
            factory.CreateCopyUser(User),
            factory.CreateExtractValues(Presentation.Extraction.ExtractValuesStart.ForContainer(Parent)),
            factory.CreateExtractValues(Presentation.Extraction.ExtractValuesStart.ForSelection([User])),
            factory.CreateMailAddresses(Presentation.MailAddresses.MailAddressesStart.ForContainer(Parent)),
            factory.CreateMailAddresses(Presentation.MailAddresses.MailAddressesStart.ForGroup("CN=GG_IT," + Parent)),
            factory.CreateSheetEditor(new Presentation.Sheets.SheetStart([User])),
            factory.CreateSurnameChange(User),
            factory.CreateCopyMemberships(User, ["CN=Łukasz Wiśniewski," + Parent]),
            factory.CreateUpnSuffixChange(Presentation.Wizards.UpnSuffixStart.ForContainer(Parent)),
            factory.CreateUpnSuffixChange(Presentation.Wizards.UpnSuffixStart.ForGroup("CN=GG_IT," + Parent)),
            factory.CreateInactiveAccounts(new Presentation.Wizards.InactiveAccountsStart()),
            factory.CreateInactiveAccounts(new Presentation.Wizards.InactiveAccountsStart(Parent)),
            factory.CreateInactiveAccounts(new Presentation.Wizards.InactiveAccountsStart { AccountDns = [User] }),
            factory.CreateQuarantineDelete(),
            factory.CreateFind(null),
            factory.CreateChangeDomainController(),
        ];
        foreach (var dialog in dialogs)
        {
            UiTestSupport.ShowOffScreen(windows.CreateWindow(dialog));
        }
    }

    // ---- C2b: batch and tool windows ----------------------------------------------------------------------------

    /// <summary>
    /// Settings (both tabs), session log, PowerShell history, the problem report, the AD Recycle Bin, the account review (both tabs), the saved
    /// filters and the filter builder, the message window, the comparison window, the CSV import with a parsed table and the
    /// batch editor with every operation editor, and the batch editor in Cards mode with its check scan and settings pane
    /// (<see cref="RenderCardsAsync"/>). None of them needs a directory: without a session the batch editor and the Recycle
    /// Bin show "not connected", the account review cannot run.
    /// </summary>
    private static async Task RenderToolWindowsAsync(IServiceProvider services, IWindowService windows)
    {
        var factory = services.GetRequiredService<IDialogViewModelFactory>();
        var settingsViewModel = factory.CreateSettings();
        var settings = (SettingsWindow)windows.CreateWindow(settingsViewModel);
        UiTestSupport.ShowOffScreen(settings);
        RenderSettingsPages(settings, settingsViewModel);

        // U5: the transport "Przez Outlooka" shows its account box and "w imieniu" (not saved: the window is never applied).
        // Put back once drawn: a window with unsaved settings asks before it closes (docs/dev/v5-settings.md D10).
        settingsViewModel.SelectedCategoryId = SettingsViewModel.MessagesCategory;
        settings.UpdateLayout();
        if (settingsViewModel.Messages is { } messageSettings)
        {
            var transport = messageSettings.Transport;
            messageSettings.Transport = messageSettings.TransportChoices.First(c => c.Value == UserMessageTransportChoice.Outlook);
            settings.UpdateLayout();
            messageSettings.Transport = transport;
        }

        settings.UpdateLayout();
        UiTestSupport.ShowOffScreen(windows.CreateWindow(factory.CreateSessionLog()));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(factory.CreatePowerShellHistory()));

        // Problem report (Pomoc → Zgłoś problem…), disconnected: "not connected", the optional components, the log templates.
        UiTestSupport.ShowOffScreen(windows.CreateWindow(factory.CreateProblemReport()));

        // AD Recycle Bin, disconnected: the banner and the error say "not connected", the commands are disabled.
        UiTestSupport.ShowOffScreen(windows.CreateWindow(factory.CreateRecycleBin()));

        // Account review (U2), disconnected: scope, parameters and checks; "Sprawdź" is disabled. Then the "Uprawnienia" tab
        // (U4) with its settings expanded: the built-in groups with their levels, marks and rules.
        var review = (AccountReviewWindow)windows.CreateWindow(factory.CreateAccountReview());
        UiTestSupport.ShowOffScreen(review);
        review.ViewModel.SelectedTabIndex = Presentation.AccountReview.AccountReviewViewModel.PrivilegesTab;
        review.PrivilegesSettingsExpander.IsExpanded = true;
        review.UpdateLayout();

        // Saved filters (U4) and the filter builder with a condition and a second group.
        UiTestSupport.ShowOffScreen(windows.CreateWindow(factory.CreateSavedFilters()));
        var dialogServices = services.GetRequiredService<DialogServices>();
        var editor = new Presentation.Filters.FilterEditorViewModel(
            dialogServices.Sessions, dialogServices.Dialogs, dialogServices.Localizer, dialogServices.Errors, dialogServices.Time, dialogServices.Dispatcher);
        editor.Groups[0].Conditions[0].Attribute = Core.ActiveDirectory.Attr.Department;
        editor.Groups[0].Conditions[0].Value = "Księgowość";
        editor.AddGroupCommand.Execute(null);
        UiTestSupport.ShowOffScreen(windows.CreateWindow(editor));

        // Messages to users (U1), disconnected: the editor with a built-in template; "Przygotuj podgląd" is disabled. U1c: the
        // formatted-content section expanded with the formatting preview of an HTML body (WebView2, or the HTML source where
        // the runtime is missing).
        var composer = factory.CreateUserMessageComposer(
            new UserMessageRequest(["CN=Jan Kowalski,OU=IT,DC=contoso,DC=test"], Core.Messaging.BuiltInMessageTemplates.PasswordExpiring));
        composer.Html = "<p style=\"font-family:'Aptos',sans-serif\">Dzień dobry <b>{givenName}</b>,</p>\n<p>hasło wygaśnie {$passwordExpires:d MMMM yyyy}.</p>\n";
        composer.ShowHtmlPreview = true;
        var messages = (UserMessagesWindow)windows.CreateWindow(composer);
        UiTestSupport.ShowOffScreen(messages);
        messages.HtmlExpander.IsExpanded = true;
        messages.UpdateLayout();

        // Comparison of objects between connections, in its initial state: no other connection is open, so the window
        // says how to open one (the published app has no directory; the UI tests render a finished comparison).
        UiTestSupport.ShowOffScreen(windows.CreateWindow(factory.CreateObjectComparison("CN=Łukasz Wiśniewski,OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test")));

        var import = factory.CreateBatchEditor(new BatchEditorRequest([]));
        import.CsvImport!.Load(new CsvTable(
            ["sAMAccountName", "department", "title"],
            [["jan.kowalski", "IT", "Kierownik zespołu"], ["zaneta.szymanska", "Sprzedaż", "Handlowiec"]],
            ';'));
        import.CsvImport.Mappings[1].Attribute = "department";
        UiTestSupport.ShowOffScreen(windows.CreateWindow(import));

        var batch = factory.CreateBatchEditor(new BatchEditorRequest(["CN=Jan Kowalski,OU=IT,DC=contoso,DC=test"]));
        foreach (var type in Enum.GetValues<OperationType>())
        {
            batch.AddOperationCommand.Execute(type);
        }

        UiTestSupport.ShowOffScreen(windows.CreateWindow(batch));
        await RenderCardsAsync(factory, windows).ConfigureAwait(true);
    }

    private static void Report(IReadOnlyList<string> failures)
    {
        var report = new StringBuilder();
        if (failures.Count == 0)
        {
            report.AppendLine("SMOKE TEST PASSED");
            Console.Out.Write(report.ToString());
            return;
        }

        report.AppendLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE TEST FAILED ({failures.Count} problems):"));
        foreach (var failure in failures)
        {
            report.AppendLine(failure);
        }

        Console.Error.Write(report.ToString());
        System.Diagnostics.Debug.Write(report.ToString());
    }

    private static void TryDelete(string directory)
    {
        try
        {
            if (System.IO.Directory.Exists(directory))
            {
                System.IO.Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A temporary folder left behind is harmless.
        }
    }

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachConsole(int processId);

    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int standardHandle);

    /// <summary>
    /// Korespondencja (U5), disconnected and over an Outlook that is not installed (<see cref="OfflineOutlook"/>): the window
    /// of Tools → Korespondencja with the "Skrzynki" tab shown and every tab selected once (the mailbox owners, the recipient
    /// grid, the editor, the preview, sending and responses), then its text prompt (one line and multiline) and its report
    /// window. Nothing is read from a directory, no Outlook is started.
    /// </summary>
    private static async Task RenderCorrespondenceAsync(IServiceProvider services, IWindowService windows, ILocalizer localizer)
    {
        var correspondence = services.GetRequiredService<CorrespondenceViewModelFactory>().Create(new CorrespondenceRequest([]));
        var window = (CorrespondenceWindow)windows.CreateWindow(correspondence);
        UiTestSupport.ShowOffScreen(window);
        correspondence.ShowMailboxesCommand.Execute(null);
        window.UpdateLayout();
        if (window.MailboxesTab.Visibility != System.Windows.Visibility.Visible)
        {
            throw new InvalidOperationException("The \"Skrzynki\" tab of Korespondencja is not shown.");
        }

        foreach (var tab in window.CorrespondenceTabs.Items.OfType<System.Windows.Controls.TabItem>().ToList())
        {
            window.CorrespondenceTabs.SelectedItem = tab;
            window.UpdateLayout();
            await UiTestSupport.WaitForIdleAsync(rounds: 1).ConfigureAwait(true);
            if (!Equals(correspondence.SelectedTab, tab.Tag))
            {
                throw new InvalidOperationException($"Korespondencja shows the tab {tab.Tag}, its view model {correspondence.SelectedTab}.");
            }
        }

        // The dialogs of the window (modal there, shown modeless here): the link prompt of the editor, the multiline prompt
        // of typed addresses and a report.
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new TextPromptViewModel(
            localizer[L.CorrespondenceApp.LinkTitle], localizer[L.CorrespondenceApp.LinkMessage], "https://www.contoso.pl", multiline: false)));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new TextPromptViewModel(
            localizer[L.CorrespondenceApp.TabRecipients], string.Empty, "anna.zielinska@contoso.pl\nŁukasz Wiśniewski <lukasz.wisniewski@contoso.pl>", multiline: true)));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(new ReportViewModel(
            localizer[L.CorrespondenceApp.CheckOutlook],
            "Outlook: nie jest zainstalowany\nFolder podpisów: –\nDziennik „już wysłane”: 0 wpisów",
            services.GetRequiredService<IClipboardService>())));
    }

    /// <summary>
    /// Computers (K1), disconnected: the computer review (scope, parameters, reports; "Sprawdź" disabled), the remote actions
    /// of a computer ("not connected", every action disabled), the restart dialog of a server (typed name) and of a
    /// workstation, and the "Komputery" tab of the settings. No computer, DC or DNS server is contacted.
    /// </summary>
    private static void RenderComputerWindows(IServiceProvider services, IWindowService windows)
    {
        var computers = services.GetRequiredService<Presentation.Computers.ComputerViewModelFactory>();
        UiTestSupport.ShowOffScreen(windows.CreateWindow(computers.CreateReview()));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(computers.CreateRemote("CN=WAW-PC001,OU=Komputery,OU=Firma,DC=contoso,DC=test")));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(computers.CreateRestart(new Core.Computers.Remote.RemoteTarget(
            "CN=SRV-PLIKI01,OU=Serwery,OU=Firma,DC=contoso,DC=test", "SRV-PLIKI01", "srv-pliki01.contoso.test", Core.Computers.ComputerType.Server))));
        UiTestSupport.ShowOffScreen(windows.CreateWindow(computers.CreateRestart(new Core.Computers.Remote.RemoteTarget(
            "CN=WAW-PC001,OU=Komputery,OU=Firma,DC=contoso,DC=test", "WAW-PC001", "waw-pc001.contoso.test", Core.Computers.ComputerType.Workstation))));

        var settings = (SettingsWindow)windows.CreateWindow(services.GetRequiredService<IDialogViewModelFactory>().CreateSettings());
        UiTestSupport.ShowOffScreen(settings);
        settings.ViewModel.SelectedCategoryId = Presentation.Settings.Catalog.SettingsCatalog.ComputersCategory;
        settings.UpdateLayout();
    }

    /// <summary>
    /// Every category of the settings window (docs/dev/v5-settings.md, unit 2), selected by id with every expander open, then the
    /// search results and the empty search; the window is left on General with an empty search.
    /// </summary>
    private static void RenderSettingsPages(SettingsWindow window, SettingsViewModel settings)
    {
        foreach (var category in settings.Categories)
        {
            settings.SelectedCategoryId = category.Id;
            window.UpdateLayout();
            foreach (var expander in window.Cards.OfType<System.Windows.Controls.Expander>())
            {
                expander.IsExpanded = true;
            }

            window.UpdateLayout();
        }

        settings.SearchText = "smtp";
        window.UpdateLayout();
        settings.SearchText = "qqqzzz";
        window.UpdateLayout();
        settings.SearchText = string.Empty;
        settings.SelectedCategoryId = SettingsViewModel.GeneralCategory;
        window.UpdateLayout();
    }
}
