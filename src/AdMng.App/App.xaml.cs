using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using AdMng.App.Connections;
using AdMng.App.Services;
using AdMng.Presentation.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AdMng.App;

/// <summary>
/// Application entry: parses the command line, builds the host (<see cref="AppHost"/>), applies settings, language
/// and theme, installs the global exception handler and opens the connect window of the first connection window - which
/// connects at once when the settings ask for it and Shift is not held (settings renewal N1, docs/dev/v5-settings.md D16).
/// <c>--smoke-test</c> runs <see cref="SmokeTest"/> instead and exits with its result (it never connects at once), and
/// <c>--smoke-child</c> (probe P6 of the Store package) writes its file and exits before anything else (<see cref="SmokeChild"/>). The
/// application ends after its last connection window ended (<see cref="ConnectionWindowManager"/>).
/// </summary>
public partial class App : Application
{
    private IHost? _host;
    private GlobalExceptionHandler? _exceptions;
    private ConnectionWindowManager? _windows;

    /// <summary>The running host (null before start-up completed and in the smoke test).</summary>
    public IServiceProvider? Services => _host?.Services;

    /// <summary>
    /// Whether start-up builds the host and opens the connect window (default). Hosts that only need the application
    /// object and its resources - the UI tests - set it to false before the dispatcher runs: WPF raises Startup from a
    /// dispatcher callback queued by the <see cref="Application"/> constructor even when <see cref="Application.Run()"/>
    /// is never called.
    /// </summary>
    public bool StartShell { get; init; } = true;

    /// <summary>
    /// Whether the first window may connect at once (N1): not while Shift is held at program start - the operator wants to
    /// see the Connect window. Whether it does depends on the settings and the last connection (<c>ConnectAtStartAsync</c>).
    /// </summary>
    internal static bool ConnectsAtOnce(ModifierKeys modifiers) => (modifiers & ModifierKeys.Shift) == 0;

    /// <summary>
    /// The modifiers held right now, for <see cref="ConnectsAtOnce"/> at program start: <see cref="Keyboard.Modifiers"/> plus
    /// Shift as the keyboard itself reports it. Keyboard.Modifiers asks GetKeyState, the key state of this thread's input
    /// queue, which a thread that has no window yet and has handled no keyboard message may not know; GetAsyncKeyState reads
    /// the key itself.
    /// </summary>
    private static ModifierKeys ModifiersAtStart() =>
        Keyboard.Modifiers | (GetAsyncKeyState(VirtualKeyShift) < 0 ? ModifierKeys.Shift : ModifierKeys.None);

    protected override void OnStartup(StartupEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnStartup(e);
        if (!StartShell)
        {
            return;
        }

        var options = StartupOptions.Parse(e.Args);

        // Probe P6 of the Store package's smoke test (docs/dev/microsoft-store.md D16): the child writes its file and ends at once.
        if (options.SmokeChild is { } childFile)
        {
            Shutdown(SmokeChild.Run(childFile));
            return;
        }

        if (options.SmokeTest)
        {
            SmokeTest.Start(this, options);
            return;
        }

        Start(options);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _exceptions?.Detach();

        // Windows logoff or a shutdown started elsewhere: the sessions of connection windows still open are closed here
        // (bounded, concurrently), before the host stops.
        _windows?.CloseLeftoverSessions(TimeSpan.FromSeconds(10));
        _windows = null;
        if (_host is { } host)
        {
            _host = null;

            // Disposes the application-wide services. Bounded, so nothing can keep the process alive.
            var stop = Task.Run(async () =>
            {
                await host.StopAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
                if (host is IAsyncDisposable disposable)
                {
                    await disposable.DisposeAsync().ConfigureAwait(false);
                }
                else
                {
                    host.Dispose();
                }
            });
            try
            {
                _ = stop.Wait(TimeSpan.FromSeconds(10));
            }
            catch (AggregateException)
            {
                // Best effort: a service that fails to dispose must not turn a normal exit into a crash.
            }
        }

        base.OnExit(e);
    }

    private async void Start(StartupOptions options)
    {
        // Shift is read as the program starts (D16), before the host is built and started, so a Shift held at the double
        // click counts even when it is let go while the host starts. Only this first window may connect at once: a new window
        // and Disconnect always show the Connect window.
        var connectAtOnce = ConnectsAtOnce(ModifiersAtStart());
        try
        {
            _host = AppHost.Build(options);
            _exceptions = _host.Services.GetRequiredService<GlobalExceptionHandler>();
            _exceptions.Attach(this);
            await _host.StartAsync().ConfigureAwait(true);
            await AppHost.InitializeAsync(_host.Services, options).ConfigureAwait(true);
            _windows = _host.Services.GetRequiredService<ConnectionWindowManager>();
            _windows.Attach(this);
            _windows.OpenNewConnection(connectAtOnce: connectAtOnce);
        }
        catch (Exception ex)
        {
            // The host itself failed: no dialog service yet, fall back to a plain message box (still localized).
            var localizer = new ResxLocalizer(ResxLocalizer.ResolveCulture(options.Language));
            MessageBox.Show(
                localizer.Format(L.Ui.StartupFailed, ex.Message),
                localizer[L.App.Title],
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private const int VirtualKeyShift = 0x10;

    /// <summary>The state of a key as the keyboard reports it; the high bit (a negative value) means it is down now.</summary>
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);
}
