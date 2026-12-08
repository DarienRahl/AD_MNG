using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Formatting;
using AdMng.Core.Model;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Tests.TestDoubles;

/// <summary>Runs dispatched actions inline, serialized by a lock (tests have no UI thread).</summary>
/// <remarks>
/// "On the UI thread" means inside a dispatched action, as in the app: a caller outside one goes through the lock, so
/// <c>RunAsync</c> from two pool threads (e.g. the tree merging children while the well-known containers are applied)
/// never runs two actions at once.
/// </remarks>
internal sealed class SynchronousUiDispatcher : IUiDispatcher
{
    private readonly Lock _gate = new();

    public int InvokeCount { get; private set; }

    /// <summary>How many of <see cref="InvokeCount"/> asked for <see cref="UiDispatchPriority.Background"/>.</summary>
    public int BackgroundInvokeCount { get; private set; }

    public bool CheckAccess() => _gate.IsHeldByCurrentThread;

    public Task InvokeAsync(Action action)
    {
        lock (_gate)
        {
            InvokeCount++;
            action();
        }

        return Task.CompletedTask;
    }

    public Task InvokeAsync(Action action, UiDispatchPriority priority)
    {
        lock (_gate)
        {
            InvokeCount++;
            if (priority == UiDispatchPriority.Background)
            {
                BackgroundInvokeCount++;
            }

            action();
        }

        return Task.CompletedTask;
    }
}

/// <summary>Deterministic clock: timers fire only when the test calls <see cref="Advance"/>.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private readonly Lock _gate = new();
    private DateTimeOffset _now = start;
    private long _timestamp;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_gate)
        {
            return _now;
        }
    }

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp()
    {
        lock (_gate)
        {
            return _timestamp;
        }
    }

    public int ActiveTimers
    {
        get
        {
            lock (_gate)
            {
                return _timers.Count(t => t.Due is not null);
            }
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        lock (_gate)
        {
            _timers.Add(timer);
        }

        timer.Change(dueTime, period);
        return timer;
    }

    public void Advance(TimeSpan by)
    {
        List<ManualTimer> due;
        lock (_gate)
        {
            _now += by;
            _timestamp += by.Ticks;
            due = [.. _timers.Where(t => t.Due is { } d && d <= _now)];
            foreach (var t in due)
            {
                t.Due = t.Period > TimeSpan.Zero ? _now + t.Period : null;
            }
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset? Due { get; set; }

        public TimeSpan Period { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (owner._gate)
            {
                Period = period == Timeout.InfiniteTimeSpan ? TimeSpan.Zero : period;
                Due = dueTime == Timeout.InfiniteTimeSpan ? null : owner._now + dueTime;
            }

            return true;
        }

        public void Fire() => callback(state);

        public void Dispose()
        {
            lock (owner._gate)
            {
                Due = null;
                owner._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>Formatter double: values joined with "; " (the real AttributeFormatter lives in AdMng.Core).</summary>
internal sealed class PassThroughAttributeFormatter : IAttributeFormatter
{
    public string Format(string attribute, AttributeValues? values, CultureInfo culture) =>
        values is null ? string.Empty : string.Join("; ", values.Strings);

    public string FormatValue(string attribute, object value, CultureInfo culture) => value as string ?? Convert.ToHexString((byte[])value);

    public bool TryParse(string attribute, string input, CultureInfo culture, out object? value, out string? error)
    {
        value = input;
        error = null;
        return true;
    }
}

/// <summary>Connector double returning a prepared session (or throwing a prepared error).</summary>
internal sealed class FakeDirectoryConnector(InMemoryDirectorySession session) : IDirectoryConnector
{
    private readonly ConditionalWeakTable<IDirectorySession, ConnectionOptions> _openedWith = [];

    public string? ComputerDomain { get; set; } = "contoso.test";

    public Exception? ConnectError { get; set; }

    public ConnectionOptions? LastOptions { get; private set; }

    public NetworkCredential? LastCredential { get; private set; }

    public int ConnectCount { get; private set; }

    /// <summary>What the following connects return instead of the directory itself (e.g. another identity).</summary>
    public IDirectorySession? NextSession { get; set; }

    public IReadOnlyList<DomainControllerInfo> DomainControllers { get; set; } =
    [
        new("dc02.contoso.test", "Kraków", true, false, false),
        new("dc01.contoso.test", "Warszawa", true, false, true),
    ];

    /// <summary>
    /// When set, a connect waits for it before it answers (a slow domain controller); it gets the token of the connect
    /// and may honour it or not (a native bind does not).
    /// </summary>
    public Func<CancellationToken, Task>? BeforeConnect { get; set; }

    /// <summary>What the search for domain controllers throws instead of answering.</summary>
    public Exception? FindError { get; set; }

    /// <summary>When set, the search for domain controllers waits for it before it answers.</summary>
    public Func<CancellationToken, Task>? BeforeFind { get; set; }

    public string? GetComputerDomain() => ComputerDomain;

    public async Task<IReadOnlyList<DomainControllerInfo>> FindDomainControllersAsync(string domain, CancellationToken cancellationToken)
    {
        if (BeforeFind is { } wait)
        {
            await wait(cancellationToken).ConfigureAwait(false);
        }

        if (FindError is { } error)
        {
            throw error;
        }

        return DomainControllers;
    }

    public async Task<IDirectorySession> ConnectAsync(ConnectionOptions options, NetworkCredential? credential, CancellationToken cancellationToken)
    {
        ConnectCount++;
        LastOptions = options;
        LastCredential = credential;
        if (BeforeConnect is { } wait)
        {
            await wait(cancellationToken).ConfigureAwait(false);
        }

        if (ConnectError is { } error)
        {
            throw error;
        }

        var connected = NextSession ?? session;
        _openedWith.AddOrUpdate(connected, options);
        return connected;
    }

    /// <summary>
    /// "Change domain controller" (false: not supported, the default member's behaviour). When true, it works as the real
    /// connector does: a new session on the server with the options the current session was opened with
    /// (<c>ConnectionSettings.ForServer</c>) - never options built from the settings of now.
    /// </summary>
    public bool SupportsServerSwitch { get; set; }

    /// <summary>The options of the last "Change domain controller": those of the current session, on the new server.</summary>
    public ConnectionOptions? LastServerSwitchOptions { get; private set; }

    public Task<IDirectorySession> ConnectToServerAsync(IDirectorySession current, string server, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (!SupportsServerSwitch)
        {
            return Task.FromException<IDirectorySession>(new NotSupportedException("This connector cannot open a session with the credential of another session."));
        }

        if (!_openedWith.TryGetValue(current, out var opened))
        {
            return Task.FromException<IDirectorySession>(new NotSupportedException("The session was not opened by this connector."));
        }

        var options = opened with { Server = server.Trim() };
        LastServerSwitchOptions = options;
        IDirectorySession switched = new InMemoryDirectorySession(current.Info with { Server = options.Server! }, current.Schema);
        _openedWith.AddOrUpdate(switched, options);
        return Task.FromResult(switched);
    }

    /// <summary>F3: the session <see cref="ConnectGlobalCatalogAsync"/> returns; null = not supported (the default member's behaviour).</summary>
    public IDirectorySession? GlobalCatalogSession { get; set; }

    /// <summary>F3: what the global-catalog connect throws (a DC that is no GC: <c>ServerUnavailable</c>).</summary>
    public Exception? GlobalCatalogError { get; set; }

    /// <summary>F3: when set, the global-catalog connect waits for it (a late connect, possibly after the wizard closed).</summary>
    public TaskCompletionSource? GlobalCatalogGate { get; set; }

    public int GlobalCatalogConnectCount { get; private set; }

    public async Task<IDirectorySession> ConnectGlobalCatalogAsync(IDirectorySession current, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(current);
        GlobalCatalogConnectCount++;
        if (GlobalCatalogGate is { } gate)
        {
            await gate.Task.ConfigureAwait(false);
        }

        if (GlobalCatalogError is { } error)
        {
            throw error;
        }

        return GlobalCatalogSession ?? throw new NotSupportedException("This connector cannot open a global catalog session with the credential of another session.");
    }
}

internal sealed class FakePasswordInput(string password) : IPasswordInput
{
    public string Password { get; set; } = password;

    public int Reads { get; private set; }

    public bool Cleared { get; private set; }

    public string GetPassword()
    {
        Reads++;
        return Password;
    }

    public void Clear()
    {
        Cleared = true;
        Password = string.Empty;
    }
}

internal sealed class TempAppPaths : IAppPaths, IDisposable
{
    public string SettingsDirectory { get; } = Path.Combine(Path.GetTempPath(), "admng-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        // A setting saved as it changes (a toggle, a level) is written fire-and-forget: its file may still be appearing
        // while the folder is deleted ("Directory not empty"), and Windows refuses the deletion of a file that is being
        // moved over another ("Access to the path 'settings.json.tmp' is denied"). Retry briefly.
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                if (Directory.Exists(SettingsDirectory))
                {
                    Directory.Delete(SettingsDirectory, recursive: true);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 40)
            {
                Thread.Sleep(25);
            }
        }
    }
}

internal sealed class InMemorySettingsStore : ISettingsStore
{
    public AppSettings Current { get; private set; } = new();

    public int SaveCount { get; private set; }

    /// <summary>
    /// When set, a save changes <see cref="Current"/> at once and completes only with this task – a slow disk: the caller's
    /// code after <c>await UpdateAsync</c> waits until the test completes it.
    /// </summary>
    public TaskCompletionSource? HeldSave { get; set; }

    public event EventHandler? Changed;

    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task UpdateAsync(Action<AppSettings> change, CancellationToken cancellationToken = default)
    {
        change(Current);
        Current.Normalize();
        SaveCount++;
        Changed?.Invoke(this, EventArgs.Empty);
        return HeldSave?.Task ?? Task.CompletedTask;
    }
}

internal sealed class RecordingNotificationService : INotificationService
{
    private readonly List<(NotificationSeverity Severity, string Message)> _items = [];

    public IReadOnlyList<(NotificationSeverity Severity, string Message)> Items
    {
        get
        {
            lock (_items)
            {
                return [.. _items];
            }
        }
    }

    /// <summary>Called with every toast as it is shown - e.g. to see whether a window was closed by then.</summary>
    public Action<NotificationSeverity, string>? OnShow { get; set; }

    public void Show(NotificationSeverity severity, string message)
    {
        lock (_items)
        {
            _items.Add((severity, message));
        }

        OnShow?.Invoke(severity, message);
    }

    /// <summary>Forgets the toasts shown so far (e.g. those of the setup).</summary>
    public void Clear()
    {
        lock (_items)
        {
            _items.Clear();
        }
    }
}

internal sealed class FakeClipboard : IClipboardService
{
    public string? Text { get; private set; }

    /// <summary>What "Wklej sformatowaną treść" reads (U1c); null = nothing formatted.</summary>
    public ClipboardContent? Formatted { get; set; }

    public ClipboardContent? ReadFormatted() => Formatted;

    /// <summary>The last text was put there with <see cref="SetSecret"/>.</summary>
    public bool IsSecret { get; private set; }

    /// <summary>Simulates a clipboard held by another process: writes fail.</summary>
    public bool IsBusy { get; set; }

    public bool SetText(string text)
    {
        if (IsBusy)
        {
            return false;
        }

        Text = text;
        IsSecret = false;
        return true;
    }

    public bool SetSecret(string secret)
    {
        if (IsBusy)
        {
            return false;
        }

        Text = secret;
        IsSecret = true;
        return true;
    }
}

internal sealed class FakeFileDialogService : IFileDialogService
{
    public string? NextOpenPath { get; set; }

    public string? NextSavePath { get; set; }

    public string? LastDefaultFileName { get; private set; }

    public Task<string?> OpenFileAsync(string title, IReadOnlyList<FileFilter> filters) => Task.FromResult(NextOpenPath);

    public Task<string?> SaveFileAsync(string title, string defaultFileName, IReadOnlyList<FileFilter> filters)
    {
        LastDefaultFileName = defaultFileName;
        return Task.FromResult(NextSavePath);
    }
}

/// <summary>Minimal RFC 4180 writer with formula protection (the real codec lives in AdMng.Core).</summary>
internal sealed class SimpleCsvCodec : ICsvCodec
{
    public CsvTable Read(TextReader reader, char? delimiter = null) => throw new NotSupportedException();

    public void Write(TextWriter writer, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows, char delimiter = ';', bool protectFormulas = true)
    {
        writer.WriteLine(string.Join(delimiter, headers.Select(h => Quote(h, delimiter, protectFormulas))));
        foreach (var row in rows)
        {
            writer.WriteLine(string.Join(delimiter, row.Select(c => Quote(c, delimiter, protectFormulas))));
        }
    }

    private static string Quote(string value, char delimiter, bool protect)
    {
        if (protect && value.Length > 0 && value[0] is '=' or '+' or '-' or '@')
        {
            value = "'" + value;
        }

        return value.Contains(delimiter) || value.Contains('"') || value.Contains('\n')
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;
    }
}

/// <summary>The edition of the program (docs/dev/microsoft-store.md D12): the zip edition without a family name, the Store
/// edition with one; a zip edition started by a packaged program has that program's package identity.</summary>
internal sealed class FakeAppDistribution(
    string? packageFamilyName = null,
    AppPackageOrigin origin = AppPackageOrigin.Unknown,
    string? inheritedPackageFamilyName = null) : IAppDistribution
{
    public bool IsPackaged => packageFamilyName is not null;

    public string? PackageFamilyName => packageFamilyName;

    public AppPackageOrigin PackageOrigin => origin;

    public string? InheritedPackageFamilyName => inheritedPackageFamilyName;
}
