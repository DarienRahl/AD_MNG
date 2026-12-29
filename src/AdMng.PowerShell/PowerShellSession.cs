using System.Globalization;
using System.Management.Automation;
using System.Management.Automation.PSTasks;
using System.Management.Automation.Runspaces;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using AdMng.Core.PowerShell;
using AdMng.PowerShell.Commands;
using AdMng.PowerShell.Formats;
using AdMng.PowerShell.Guards;
using AdMng.PowerShell.Hosting;
using AdMng.PowerShell.Input;
using SmaPowerShell = System.Management.Automation.PowerShell;

namespace AdMng.PowerShell;

/// <summary>
/// One window's PowerShell session (docs/dev/r1-powershell-window.md 4.1): one runspace made from the Sternik AD initial
/// session state - an allow-list of commands (<see cref="CommandGuards"/>) - never shared with another window, with the custom host
/// and Sternik AD's commands. It refuses what the text of a command would do past that list (<see cref="InputGuard"/>), runs one
/// pipeline at a time and streams what the pipeline produces as <see cref="PowerShellOutputItem"/>s, in memory only. No job
/// outlives its command: a job left in the session's job repository is stopped when the command ends, on Stop and on dispose. A
/// command that Stop cannot end (stuck in .NET code) is left to its thread after the grace period, and the session goes on in a new
/// runspace (<see cref="PowerShellRunState.Abandoned"/>). Turning the trusted mode off also gives it a new runspace, in ConstrainedLanguage
/// (<see cref="SetLanguageModeAsync"/>, audit PS-02): nothing the trusted mode defined runs in FullLanguage after it. Every runspace has a
/// host and a raw user interface of its own. Disposing it stops the pipeline and closes the runspace.
/// </summary>
public sealed class PowerShellSession : IPowerShellSession
{
    /// <summary>The most items the output channel of a run holds before the pipeline waits for the window.</summary>
    internal const int ChannelCapacity = 4096;

    /// <summary>The most characters of text (2 MB) the output channel of a run holds before the pipeline waits for the window (audit PS-09).</summary>
    internal const int ChannelCharacterCapacity = 1 << 20;

    /// <summary>How often a default session state is made before the session gives up (<see cref="CreateDefaultState"/>).</summary>
    private const int DefaultStateAttempts = 3;

    private const int RunActive = 0;
    private const int RunFinished = 1;
    private const int RunLeft = 2;

    /// <summary>The providers of the engine's default session state on every system (the window drops Function later, <see cref="CommandGuards"/>).</summary>
    private static readonly string[] DefaultProviders = ["Alias", "Environment", "FileSystem", "Function", "Variable"];

    /// <summary>One default session state at a time in the process (<see cref="CreateDefaultState"/>).</summary>
    private static readonly object DefaultStateLock = new();

    /// <summary>The wait before a default session state that came out incomplete is made again.</summary>
    private static readonly TimeSpan DefaultStatePause = TimeSpan.FromMilliseconds(20);

    private readonly PowerShellSessionOptions _options;
    private readonly Version _version;
    private readonly CultureInfo _culture;
    private readonly IPowerShellLockdownProbe _probe;
    private readonly TimeProvider _time;
    private readonly TimeSpan _grace;
    private readonly TimeSpan _completionLimit;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly object _sync = new();
    private ActiveRun? _run;
    private ActiveCompletion? _completion;
    private bool _running;
    private bool _disposed;

    /// <summary>The width of the formatting: a new runspace starts with it.</summary>
    private int _width;

    /// <summary>How many runspaces the session made (the test seam <see cref="PowerShellSessionOptions.RunspaceCreating"/> is told).</summary>
    private int _runspaces;

    /// <summary>The runspace the next command runs in; replaced when a run is left; null once disposed or when a new one could not be made.</summary>
    private Engine? _engine;

    /// <summary>Why the session has no runspace after it left a run (the next command says so).</summary>
    private Exception? _restartFailure;
    private PowerShellLanguageMode _mode = PowerShellLanguageMode.Constrained;
    private PowerShellLockdownState _lockdown;

    private PowerShellSession(PowerShellSessionOptions options)
    {
        _options = options;
        _probe = options.LockdownProbe;
        _time = options.TimeProvider;
        _grace = options.StopGracePeriod;
        _completionLimit = options.CompletionTimeLimit;
        _width = WindowHostRawUserInterface.Clamp(options.OutputWidth);
        _version = ResolveVersion(options.Context);
        _culture = options.Culture ?? CultureInfo.CurrentCulture;
        _lockdown = _probe.Probe();
        _engine = CreateEngine(PSLanguageMode.ConstrainedLanguage);
    }

    /// <summary>
    /// Creates the session on a pool thread: the first runspace of a process takes about half a second. The engine's
    /// environment (<see cref="PowerShellEnvironment"/>) is set before anything of the engine runs.
    /// </summary>
    public static Task<PowerShellSession> CreateAsync(PowerShellSessionOptions? options = null, CancellationToken cancellationToken = default)
    {
        PowerShellEnvironment.Apply();
        var resolved = options ?? new PowerShellSessionOptions();
        return Task.Run(() => new PowerShellSession(resolved), cancellationToken);
    }

    /// <inheritdoc />
    public PowerShellLanguageMode LanguageMode
    {
        get
        {
            lock (_sync)
            {
                return _mode;
            }
        }
    }

    /// <inheritdoc />
    public PowerShellTrustedModeBlock TrustedModeBlock
    {
        get
        {
            lock (_sync)
            {
                return _lockdown == PowerShellLockdownState.Enforce ? PowerShellTrustedModeBlock.SystemLockdown : PowerShellTrustedModeBlock.None;
            }
        }
    }

    /// <inheritdoc />
    public bool IsRunning
    {
        get
        {
            lock (_sync)
            {
                return _running;
            }
        }
    }

    /// <summary>For tests: how many items of the active run wait in its channel for the consumer (0 when no run is active).</summary>
    internal int BufferedItemCount
    {
        get
        {
            lock (_sync)
            {
                return _run?.Channel.Reader.Count ?? 0;
            }
        }
    }

    /// <summary>For tests: how many characters of text of the active run wait in its channel for the consumer (0 when no run is active).</summary>
    internal long BufferedCharacters
    {
        get
        {
            lock (_sync)
            {
                return _run?.Sink.BufferedCharacters ?? 0;
            }
        }
    }

    /// <summary>For tests: the engine's <c>Out-Default</c> that ends the pipeline of the window's commands (null without a runspace).</summary>
    internal CmdletInfo? OutDefault => CurrentEngine()?.OutDefault;

    /// <inheritdoc />
    public int OutputWidth
    {
        get => CurrentEngine()?.Raw.Width ?? Volatile.Read(ref _width);
        set
        {
            Volatile.Write(ref _width, WindowHostRawUserInterface.Clamp(value));
            if (CurrentEngine() is { } engine)
            {
                engine.Raw.Width = value;
            }
        }
    }

    /// <inheritdoc />
    public IAsyncEnumerable<PowerShellOutputItem> RunAsync(string script, CancellationToken cancellationToken) =>
        RunCoreAsync(script, objects: false, cancellationToken);

    /// <summary>
    /// Like <see cref="RunAsync"/>, but the pipeline's objects are not formatted: each arrives as a
    /// <see cref="PowerShellObjectItem"/> holding the <c>PSObject</c>. For tests and for programmatic callers; the window
    /// uses <see cref="RunAsync"/>.
    /// </summary>
    public IAsyncEnumerable<PowerShellOutputItem> RunObjectsAsync(string script, CancellationToken cancellationToken = default) =>
        RunCoreAsync(script, objects: true, cancellationToken);

    /// <inheritdoc />
    public async Task StopAsync()
    {
        ActiveRun? run;
        ActiveCompletion? completion;
        lock (_sync)
        {
            run = _run;
            completion = _completion;
        }

        if (completion is not null)
        {
            // A completion that runs the operator's code (audit PS-10) ends like a run: stopped, or left after the grace period.
            StopCompletion(completion);
            await completion.Idle.Task.ConfigureAwait(false);
        }

        if (run is null)
        {
            EndJobs(CurrentEngine()?.Jobs);
            return;
        }

        RequestStop(run);
        await run.Idle.Task.ConfigureAwait(false);
        EndJobs(CurrentEngine()?.Jobs);
    }

    /// <inheritdoc />
    /// <remarks>
    /// Completion runs the session's <c>TabExpansion2</c> and the argument completers on the window's runspace - code the operator can
    /// replace or register - with the session's gate held, so a completion that never returned held the window for good (audit PS-10).
    /// It is stopped when <paramref name="cancellationToken"/> is cancelled, on <see cref="StopAsync"/> and after
    /// <see cref="PowerShellSessionOptions.CompletionTimeLimit"/>; one that its stop cannot end (stuck in .NET code) is left after the
    /// grace period like a run, and the session goes on in a new runspace. A completion that fails or is stopped offers nothing.
    /// </remarks>
    public async ValueTask<PowerShellCompletionResult> CompleteAsync(string input, int cursorIndex, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (_disposed || _running)
            {
                return PowerShellCompletionResult.Empty;
            }
        }

        if (!_gate.Wait(0, CancellationToken.None))
        {
            return PowerShellCompletionResult.Empty;
        }

        ActiveCompletion completion;
        lock (_sync)
        {
            if (_disposed || _engine is not { } engine)
            {
                _gate.Release();
                return PowerShellCompletionResult.Empty;
            }

            var ps = SmaPowerShell.Create();
            ps.Runspace = engine.Runspace;
            completion = new ActiveCompletion(engine, ps);
            _completion = completion;
        }

        var work = Task.Run(() => Complete(completion.Ps, input, cursorIndex), CancellationToken.None);
        using var limit = _time.CreateTimer(_ => StopCompletion(completion), null, _completionLimit, Timeout.InfiniteTimeSpan);
        using var registration = cancellationToken.Register(() => StopCompletion(completion));
        await Task.WhenAny(work, completion.Left.Task).ConfigureAwait(false);
        lock (_sync)
        {
            if (ReferenceEquals(_completion, completion))
            {
                _completion = null;
            }
        }

        if (Interlocked.CompareExchange(ref completion.State, RunFinished, RunActive) == RunActive)
        {
            _gate.Release();
            completion.Idle.TrySetResult();
        }
        else
        {
            // The session left it (LeaveCompletion released the gate and made a new runspace); the old one is closed when it returns.
            _ = work.ContinueWith(_ => DisposeRunspace(completion.Engine.Runspace), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return work.IsCompletedSuccessfully ? work.Result : PowerShellCompletionResult.Empty;
    }

    /// <inheritdoc />
    public IReadOnlyList<PowerShellSyntaxSpan> Tokenize(string input) => PowerShellSyntax.Tokenize(input);

    /// <inheritdoc />
    public bool IsInputComplete(string input) => PowerShellSyntax.IsComplete(input);

    /// <inheritdoc />
    public bool ShouldRemember(string line) => PowerShellHistoryPolicy.ShouldRemember(line);

    /// <inheritdoc />
    public string HideSecrets(string line) => PowerShellHistoryPolicy.HideSecrets(line);

    /// <inheritdoc />
    /// <remarks>
    /// Turning the trusted mode on sets the language mode of the runspace: its variables stay (the engine itself drops the functions that
    /// were defined in ConstrainedLanguage). Turning it off does not set the mode of the same runspace back - a function, an alias, a
    /// script block in a variable or a member the trusted mode defined would go on running in FullLanguage (audit PS-02) - but makes a
    /// new runspace in ConstrainedLanguage, on a pool thread, with a new host; the old one is closed on a pool thread, its jobs ended,
    /// and the lockdown is asked again. When the new runspace cannot be made, the session has none any more: the method throws
    /// <see cref="PowerShellSessionUnavailableException"/> and so does every later command; the trusted runspace is closed all the same.
    /// </remarks>
    public async Task SetLanguageModeAsync(PowerShellLanguageMode mode, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!await _gate.WaitAsync(0, cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("The language mode cannot be changed while a command runs.");
        }

        try
        {
            lock (_sync)
            {
                if (_running)
                {
                    throw new InvalidOperationException("The language mode cannot be changed while a command runs.");
                }
            }

            var engine = CurrentEngine() ?? throw NoRunspace();
            if (mode == PowerShellLanguageMode.Full)
            {
                var state = _probe.Probe();
                lock (_sync)
                {
                    _lockdown = state;
                }

                if (state == PowerShellLockdownState.Enforce)
                {
                    throw new InvalidOperationException("A system lockdown (WDAC or AppLocker) enforces ConstrainedLanguage: the trusted mode is not available.");
                }

                engine.Runspace.SessionStateProxy.LanguageMode = PSLanguageMode.FullLanguage;
                lock (_sync)
                {
                    _mode = PowerShellLanguageMode.Full;
                }

                return;
            }

            if (LanguageMode == PowerShellLanguageMode.Full)
            {
                await EndTrustedModeAsync(engine).ConfigureAwait(false);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        ActiveRun? run;
        ActiveCompletion? completion;
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            run = _run;
            completion = _completion;
        }

        if (completion is not null)
        {
            // Closing the runspace below ends a completion that its stop does not; no new runspace is made for a disposed session.
            StopCompletion(completion);
        }

        if (run is not null)
        {
            // A run that does not end within the grace period is left (Leave), and no new runspace is made for a disposed session.
            RequestStop(run);
            await run.Idle.Task.ConfigureAwait(false);
        }

        Engine? engine;
        lock (_sync)
        {
            engine = _engine;
            _engine = null;
        }

        if (engine is null)
        {
            return;
        }

        EndJobs(engine.Jobs);
        WindowRegistry.Remove(engine.Runspace);
        await Task.Run(() => DisposeRunspace(engine.Runspace)).ConfigureAwait(false);
    }

    /// <summary>
    /// The trusted mode ends in a new runspace (<see cref="SetLanguageModeAsync"/>): made on a pool thread - the window's caller is its
    /// UI thread - while the session's gate is held, so no command and no completion reaches either runspace meanwhile. The session is
    /// constrained from here on whatever happens; a session disposed meanwhile closes the new runspace too.
    /// </summary>
    private async Task EndTrustedModeAsync(Engine trusted)
    {
        Engine? fresh = null;
        Exception? failure = null;
        var lockdown = PowerShellLockdownState.None;
        try
        {
            (fresh, lockdown) = await Task.Run(() => (CreateEngine(PSLanguageMode.ConstrainedLanguage), _probe.Probe()), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            failure = ex;
        }

        bool disposed;
        bool ours;
        lock (_sync)
        {
            disposed = _disposed;

            // DisposeAsync takes the runspace it finds; the trusted one is retired here only when it did not.
            ours = ReferenceEquals(_engine, trusted);
            _mode = PowerShellLanguageMode.Constrained;
            if (fresh is not null)
            {
                _lockdown = lockdown;
            }

            if (!disposed)
            {
                _engine = fresh;
                _restartFailure = failure;
            }
        }

        if (ours)
        {
            Retire(trusted);
        }

        if (disposed)
        {
            if (fresh is not null)
            {
                Retire(fresh);
            }

            throw new ObjectDisposedException(nameof(PowerShellSession));
        }

        if (failure is not null)
        {
            throw NoRunspace();
        }
    }

    /// <summary>A runspace the session no longer uses: out of the registry, its jobs ended, closed on a pool thread (the caller does not wait).</summary>
    private static void Retire(Engine engine)
    {
        engine.Host.Output.Attach(null);
        WindowRegistry.Remove(engine.Runspace);
        EndJobs(engine.Jobs);
        _ = Task.Run(() => DisposeRunspace(engine.Runspace));
    }

    private static Version ResolveVersion(IAdmWindowContext? context)
    {
        var text = context?.ApplicationVersion;
        if (!string.IsNullOrEmpty(text))
        {
            var core = text.Split('-', '+')[0];
            if (Version.TryParse(core, out var parsed))
            {
                return parsed;
            }
        }

        return typeof(PowerShellSession).Assembly.GetName().Version ?? new Version(0, 0);
    }

    /// <summary>
    /// The engine's default state (it brings the formatting and type data, the providers and the built-in variables) reduced to the
    /// window's allow-list of commands (<see cref="CommandGuards.Apply"/>), plus Sternik AD's commands.
    /// </summary>
    private static InitialSessionState CreateInitialState(PowerShellSessionOptions options)
    {
        var state = CreateDefaultState(options.DefaultState ?? InitialSessionState.CreateDefault);
        state.LanguageMode = PSLanguageMode.ConstrainedLanguage;
        state.ThrowOnRunspaceOpenError = true;

        // No .ps1 file runs in R1 (ScriptFileGuard): the window's authorization manager refuses every script file on Windows, whatever
        // the execution policy says. The policy itself exists on Windows only (setting it elsewhere throws) and stays Restricted.
        state.AuthorizationManager = new WindowAuthorizationManager();
        if (OperatingSystem.IsWindows())
        {
            state.ExecutionPolicy = Microsoft.PowerShell.ExecutionPolicy.Restricted;
        }

        // Module auto-loading off: a command that is not in the session is not found, and discovery writes no analysis cache.
        state.Variables.Add(new SessionStateVariableEntry(
            "PSModuleAutoLoadingPreference",
            PSModuleAutoLoadingPreference.None,
            "Modules are not loaded automatically in the Sternik AD PowerShell window."));
        CommandGuards.Apply(state);
        AdmFormats.Apply(state);
        foreach (var entry in AdmCommands.Entries())
        {
            state.Commands.Add(entry);
        }

        if (options.PlanHost is not null)
        {
            // The commands that fill the window's pending plan (R2a): only a window that has a plan offers them.
            foreach (var entry in AdmCommands.PlanEntries())
            {
                state.Commands.Add(entry);
            }
        }

        foreach (var entry in options.ExtraCommands)
        {
            state.Commands.Add(entry);
        }

        return state;
    }

    /// <summary>
    /// The engine's default session state, made one at a time in the process (audit CI-E). PowerShell 7.6 keeps what it finds in its
    /// core assembly in two caches, the cmdlets and the providers, which the first default state of a process fills one after the other
    /// without a lock (<c>PSSnapInHelpers.AnalyzePSSnapInAssembly</c>): a default state made at the same moment by another thread came
    /// out with the cmdlets and none of the providers - no drive at all, <c>$env:NAME</c> silently empty, <c>Get-Location</c> failing -
    /// or with the providers and none of the engine's cmdlets. Under the lock the first state fills both caches before the next one reads
    /// them. A state that still lacks them (made by code outside the lock at that moment) is made again, a little later; after
    /// <see cref="DefaultStateAttempts"/> the session does not start (<see cref="InvalidOperationException"/>) rather than run without drives.
    /// </summary>
    private static InitialSessionState CreateDefaultState(Func<InitialSessionState> create)
    {
        lock (DefaultStateLock)
        {
            for (var attempt = 1; ; attempt++)
            {
                var state = create();
                if (HasTheEngineDefaults(state))
                {
                    return state;
                }

                if (attempt == DefaultStateAttempts)
                {
                    throw new InvalidOperationException(
                        "The PowerShell engine made its default session state without its providers or its cmdlets, also when asked again.");
                }

                Thread.Sleep(DefaultStatePause);
            }
        }
    }

    /// <summary>Whether a default state has the engine's providers (the drives) and its cmdlets (<c>Out-Default</c> stands for them).</summary>
    private static bool HasTheEngineDefaults(InitialSessionState state) =>
        DefaultProviders.All(name => state.Providers[name].Count > 0)
        && state.Commands["Out-Default"].Any(entry => entry is SessionStateCmdletEntry);

    /// <summary>
    /// A runspace of the window with its own host: made when the session starts and again when the session leaves a run that Stop could not
    /// end, so that the next command runs at once and nothing the left run still writes reaches it. The window's entry (context and bridge)
    /// goes into <see cref="WindowRegistry"/>; <paramref name="mode"/> is set last, after the set-up.
    /// </summary>
    private Engine CreateEngine(PSLanguageMode mode)
    {
        _options.RunspaceCreating?.Invoke(Interlocked.Increment(ref _runspaces));

        // Before anything of the window's engine is compiled: no [adsi], WMI or CIM session in ConstrainedLanguage (rule 5).
        ConstrainedTypeGuard.Apply();
        var raw = new WindowHostRawUserInterface(Volatile.Read(ref _width));
        var host = new WindowHost(_version, _culture, raw);
        var runspace = RunspaceFactory.CreateRunspace(host, CreateInitialState(_options));
        runspace.ThreadOptions = PSThreadOptions.ReuseThread;
        if (OperatingSystem.IsWindows())
        {
            runspace.ApartmentState = ApartmentState.STA;
        }

        runspace.Open();
        try
        {
            SetInitialLocation(runspace, _options.InitialLocation);
            runspace.SessionStateProxy.InvokeCommand.PostCommandLookupAction = ScriptFileGuard.DropScriptFiles;
            var setup = SetUp(runspace);
            WindowRegistry.Register(runspace, new WindowEntry(_options.Context, setup.Bridge, _options.PlanHost));
            runspace.SessionStateProxy.LanguageMode = mode;
            return new Engine(runspace, host, raw, setup.Jobs, setup.OutDefault);
        }
        catch
        {
            WindowRegistry.Remove(runspace);
            runspace.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Sets the runspace's location to <paramref name="folder"/> (docs/dev/microsoft-store.md D28), taken literally – its name may hold
    /// brackets –; nothing when it is empty or the engine cannot enter it (a Documents folder on a share that is gone): the runspace then
    /// keeps the process's current directory, and the window works as before.
    /// </summary>
    private static void SetInitialLocation(Runspace runspace, string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            return;
        }

        try
        {
            runspace.SessionStateProxy.Path.SetLocation(WildcardPattern.Escape(folder));
        }
        catch (Exception error) when (error is ItemNotFoundException or System.Management.Automation.DriveNotFoundException or ProviderNotFoundException
            or PSArgumentException or PSNotSupportedException or PSInvalidOperationException or ArgumentException or IOException
            or UnauthorizedAccessException)
        {
            // Not there or not allowed: the process's current directory stays the location.
        }
    }

    /// <summary>
    /// Runs <see cref="WindowSetupCommand"/> once, before anything of the operator runs, with the runspace briefly in FullLanguage: the
    /// bridge of the replacement commands takes that mode, which lets them build a steppable pipeline in a constrained session (their
    /// cmdlet itself then runs in the caller's mode). The runspace is constrained again before this returns, also when it fails.
    /// </summary>
    private static WindowSetup SetUp(Runspace runspace)
    {
        runspace.SessionStateProxy.LanguageMode = PSLanguageMode.FullLanguage;
        try
        {
            using var ps = SmaPowerShell.Create();
            ps.Runspace = runspace;
            ps.AddCommand(new CmdletInfo("Initialize-AdmWindowSession", typeof(WindowSetupCommand)));
            var result = ps.Invoke();
            return result.Count == 1 && result[0].BaseObject is WindowSetup setup
                ? setup
                : throw new InvalidOperationException("The PowerShell session of the window could not be set up.");
        }
        finally
        {
            runspace.SessionStateProxy.LanguageMode = PSLanguageMode.ConstrainedLanguage;
        }
    }

    private Engine? CurrentEngine()
    {
        lock (_sync)
        {
            return _engine;
        }
    }

    private PowerShellSessionUnavailableException NoRunspace()
    {
        Exception? failure;
        lock (_sync)
        {
            failure = _restartFailure;
        }

        return new PowerShellSessionUnavailableException(PowerShellSessionUnavailableException.DefaultMessage, failure);
    }

    private static void DisposeRunspace(Runspace runspace)
    {
        try
        {
            runspace.Dispose();
        }
        catch (InvalidRunspaceStateException)
        {
            // Already closed.
        }
    }

    /// <summary>
    /// Stops and forgets every job in a job repository of the session (no command of the window creates one; .NET code of the trusted
    /// mode can, e.g. ForEach-Object -Parallel -AsJob through the engine's cmdlet object). <c>Jobs</c> is a copy; the end of the session
    /// that removes a job from the repository ends it (<see cref="EndJobAsync"/>), on a pool thread: a job stuck in .NET code cannot be
    /// interrupted, and the window does not wait for it.
    /// </summary>
    private static void EndJobs(JobRepository? jobs)
    {
        if (jobs is null)
        {
            return;
        }

        foreach (var job in jobs.Jobs)
        {
            try
            {
                jobs.Remove(job);
            }
            catch (ArgumentException)
            {
                // Already removed: the end of the session that removed it ends it.
                continue;
            }

            _ = Task.Run(() => EndJobAsync(job));
        }
    }

    /// <summary>
    /// Stops and disposes a job; a job that has finished is only disposed. A ForEach-Object -Parallel job (<see cref="PSTaskJob"/>) is
    /// stopped only once the engine's work item that hands its children to its pool is done with the pool, after the session took away
    /// the pool's free place so that the children waiting for one do not start (<see cref="ParallelJobs.PrepareEndAsync"/>): stopping or disposing the job closes the
    /// runspaces of the pool - also one that work item is still opening, which then fails on that thread and ends the process (CI run
    /// 45315307313; <c>EscapeTests</c>, the probe's <c>parallel-job-open</c> and <c>parallel-job-children</c>). A parallel job that
    /// something else stopped first is left as it is. No child is stopped by itself: a child's stop while the pool's thread still starts
    /// it left the pool stuck in the engine.
    /// </summary>
    private static async Task EndJobAsync(Job job)
    {
        try
        {
            if (job is PSTaskJob parallel && !await ParallelJobs.PrepareEndAsync(parallel).ConfigureAwait(false))
            {
                return;
            }

            if (job.JobStateInfo.State is not (JobState.Completed or JobState.Failed or JobState.Stopped))
            {
                job.StopJob();
            }

            job.Dispose();
        }
        catch (Exception)
        {
            // A job that fails to stop has nothing left for the window to do; the window is not told.
        }
    }

    private static PowerShellCompletionResult Complete(SmaPowerShell ps, string input, int cursorIndex)
    {
        using (ps)
        {
            try
            {
                return CompleteWith(ps, input, cursorIndex);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // A completion that was stopped, or whose TabExpansion2 or completer failed: nothing to offer (as in the console).
                return PowerShellCompletionResult.Empty;
            }
        }
    }

    private static PowerShellCompletionResult CompleteWith(SmaPowerShell ps, string input, int cursorIndex)
    {
        // The engine's completion parses the whole input on this thread: nothing is completed in a text too long or too deep to walk.
        if (InputParser.Parse(input).Ast is null)
        {
            return PowerShellCompletionResult.Empty;
        }

        var result = CommandCompletion.CompleteInput(input, Math.Clamp(cursorIndex, 0, input.Length), options: null, ps);
        var matches = new List<PowerShellCompletionMatch>(result.CompletionMatches.Count);
        foreach (var match in result.CompletionMatches)
        {
            if (KindOf(match.ResultType) is { } kind)
            {
                matches.Add(new PowerShellCompletionMatch(match.CompletionText, match.ListItemText, kind, match.ToolTip));
            }
        }

        return matches.Count == 0
            ? PowerShellCompletionResult.Empty
            : new PowerShellCompletionResult(result.ReplacementIndex, result.ReplacementLength, matches);
    }

    /// <summary>The kind of a match, or null for the file system kinds that R1 does not offer.</summary>
    private static PowerShellCompletionKind? KindOf(CompletionResultType type) => type switch
    {
        CompletionResultType.ProviderItem or CompletionResultType.ProviderContainer => null,
        CompletionResultType.Command => PowerShellCompletionKind.Command,
        CompletionResultType.ParameterName => PowerShellCompletionKind.Parameter,
        CompletionResultType.ParameterValue => PowerShellCompletionKind.ParameterValue,
        CompletionResultType.Variable => PowerShellCompletionKind.Variable,
        CompletionResultType.Property => PowerShellCompletionKind.Property,
        CompletionResultType.Method => PowerShellCompletionKind.Method,
        CompletionResultType.Type or CompletionResultType.Namespace => PowerShellCompletionKind.Type,
        CompletionResultType.Keyword or CompletionResultType.DynamicKeyword => PowerShellCompletionKind.Keyword,
        CompletionResultType.History => PowerShellCompletionKind.History,
        _ => PowerShellCompletionKind.Other,
    };

    private async IAsyncEnumerable<PowerShellOutputItem> RunCoreAsync(
        string script,
        bool objects,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(script);
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_running)
            {
                throw new InvalidOperationException("A command is already running in this window.");
            }

            _running = true;
        }

        string? refusal;
        try
        {
            refusal = InputGuard.Refusal(script);
        }
        catch
        {
            // Nothing started: a check that fails must not leave the session counted as running (every later command was refused).
            lock (_sync)
            {
                _running = false;
            }

            throw;
        }

        if (refusal is not null)
        {
            // Refused before it runs, like a command that does not parse: the error, then the end of a failed run.
            lock (_sync)
            {
                _running = false;
            }

            yield return new PowerShellTextItem(PowerShellStream.Error, refusal + "\n");
            yield return new PowerShellRunEndItem(PowerShellRunState.Failed, HadErrors: true);
            yield break;
        }

        try
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            lock (_sync)
            {
                _running = false;
            }

            throw;
        }

        ActiveRun run;
        try
        {
            run = StartRun(script, objects);
        }
        catch
        {
            lock (_sync)
            {
                _running = false;
            }

            _gate.Release();
            throw;
        }

        using var registration = cancellationToken.Register(() => RequestStop(run));
        var reader = run.Channel.Reader;
        try
        {
            while (!run.Left.Task.IsCompleted)
            {
                var read = reader.WaitToReadAsync(CancellationToken.None).AsTask();
                await Task.WhenAny(read, run.Left.Task).ConfigureAwait(false);
                if (!read.IsCompleted)
                {
                    break;
                }

                if (!await read.ConfigureAwait(false))
                {
                    if (Volatile.Read(ref run.State) != RunLeft)
                    {
                        // The end item is not in the channel (audit PS-07): a stopped run whose consumer fell behind dropped it there.
                        yield return run.End ?? throw new InvalidOperationException("The run ended without its end item.");
                        yield break;
                    }

                    // The thread of a run being left returned while the session was making its new runspace.
                    await run.Left.Task.ConfigureAwait(false);
                    break;
                }

                while (!run.Left.Task.IsCompleted && reader.TryRead(out var item))
                {
                    run.Sink.Taken(item);
                    yield return item;
                }
            }

            // The run was stopped and did not end within the grace period: the session left it and runs the next command in a new
            // runspace. What it wrote before is shown (at most one channel's worth), then the end of a left run.
            for (var i = 0; i < ChannelCapacity && reader.TryRead(out var early); i++)
            {
                run.Sink.Taken(early);
                yield return early;
            }

            yield return new PowerShellRunEndItem(PowerShellRunState.Abandoned, HadErrors: false);
        }
        finally
        {
            if (!run.Idle.Task.IsCompleted)
            {
                // The consumer left before the end item (it broke out of its loop): stop the run and wait until the session is idle.
                RequestStop(run);
                await run.Idle.Task.ConfigureAwait(false);
            }

            if (run.Left.Task.IsCompleted)
            {
                // Nothing reads a left run's channel any more; what its thread may still write is dropped.
                run.Channel.Writer.TryComplete();
                while (reader.TryRead(out _))
                {
                }
            }
        }
    }

    private ActiveRun StartRun(string script, bool objects)
    {
        var engine = CurrentEngine() ?? throw NoRunspace();
        var channel = Channel.CreateBounded<PowerShellOutputItem>(new BoundedChannelOptions(ChannelCapacity)
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
        });
        var stop = new CancellationTokenSource();
        var sink = new OutputSink(channel.Writer, stop.Token, ChannelCharacterCapacity);
        var ps = SmaPowerShell.Create();
        ps.Runspace = engine.Runspace;
        ps.AddScript(script, useLocalScope: false);

        // A script the history would not take (a plain-text secret, or a text it cannot judge): no error of it quotes a line (ErrorText).
        var hidesSource = !PowerShellHistoryPolicy.ShouldRemember(script);
        var output = new PSDataCollection<PSObject>();
        if (objects)
        {
            output.DataAdded += (_, e) => sink.Post(new PowerShellObjectItem(output[e.Index]));
            ps.Streams.Error.DataAdded += (_, e) => sink.Post(new PowerShellTextItem(PowerShellStream.Error, ps.Streams.Error[e.Index].ToString() + "\n"));
        }
        else
        {
            // The way the console host runs a command: the pipeline ends in Out-Default, which formats with the engine's own
            // formatting and writes to the host; the script's errors are merged into its output so they are formatted the same way.
            // Two details are for console programs (audit PS-06): the window's pass-through stands before Out-Default, so the engine
            // captures the output of a program last in the script instead of handing it the process's own standard output (in
            // AdMng.exe on Windows a hidden console); and the merge is the script's own (not "the unclaimed results" of Out-Default),
            // which also takes in what such a program writes to its error output - the engine drops that otherwise. Out-Default is the
            // engine's cmdlet the set-up took from the session (audit PS-12), not a name the operator's alias or function could take, and
            // its -Transcript is bound to false: a parameter bound here is never taken from $PSDefaultParameterValues, where one allowed
            // line ('Out-Default:Transcript' = $true) would otherwise send the output of Out-Default to the transcript only.
            ps.Commands.Commands[0].MergeMyResults(PipelineResultTypes.Error, PipelineResultTypes.Output);
            ps.AddCommand(new CmdletInfo(WindowOutputCommand.Name, typeof(WindowOutputCommand))).AddParameter("HideSource", hidesSource);
            ps.AddCommand(engine.OutDefault).AddParameter("Transcript", false);

            // Nothing is expected here; whatever still reaches the pipeline's own error stream is shown rather than lost.
            ps.Streams.Error.DataAdded += (_, e) => sink.Post(new PowerShellTextItem(PowerShellStream.Error, ps.Streams.Error[e.Index].ToString() + "\n"));
        }

        var run = new ActiveRun(engine, ps, channel, stop, sink) { HidesSource = hidesSource };
        lock (_sync)
        {
            _run = run;
        }

        engine.Host.TakeExit();

        engine.Host.Output.Attach(sink);
        try
        {
            var started = ps.BeginInvoke<PSObject, PSObject>(null, output);
            var invoke = Task.Factory.FromAsync(started, ps.EndInvoke);
            _ = invoke.ContinueWith(task => FinishRun(run, task), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
        catch
        {
            engine.Host.Output.Attach(null);
            lock (_sync)
            {
                _run = null;
            }

            ps.Dispose();
            throw;
        }

        return run;
    }

    private void FinishRun(ActiveRun run, Task<PSDataCollection<PSObject>> invoke)
    {
        if (Interlocked.CompareExchange(ref run.State, RunFinished, RunActive) != RunActive)
        {
            FinishLeftRun(run, invoke);
            return;
        }

        var stopped = Volatile.Read(ref run.StopRequested) == 1;
        var state = PowerShellRunState.Completed;
        var hadErrors = run.Sink.HadErrorText || run.Ps.HadErrors;
        var exitCode = run.Engine.Host.TakeExit();
        if (invoke.IsFaulted)
        {
            var error = invoke.Exception!.GetBaseException();
            if (error is PipelineStoppedException || stopped)
            {
                state = PowerShellRunState.Stopped;
            }
            else
            {
                state = PowerShellRunState.Failed;
                hadErrors = true;
                run.Sink.Post(new PowerShellTextItem(PowerShellStream.Error, ErrorText.Describe(error, quoteScript: !run.HidesSource) + "\n"));
            }
        }
        else if (stopped || run.Ps.InvocationStateInfo.State == PSInvocationState.Stopped)
        {
            state = PowerShellRunState.Stopped;
        }

        if (state == PowerShellRunState.Stopped)
        {
            // The engine counts the stop itself as an error (HadErrors); only an error the command wrote before it counts (audit PS-12).
            hadErrors = run.Sink.HadErrorText;
            exitCode = null;
        }

        // No job the command left in the session outlives it.
        EndJobs(run.Engine.Jobs);

        // The session is idle before the consumer sees the end item, so it can run the next command at once.
        run.Engine.Host.Output.Attach(null);
        lock (_sync)
        {
            _run = null;
            _running = false;
        }

        run.Ps.Dispose();
        _gate.Release();

        // The end item is kept on the run, never posted: a post drops an item when the channel is full and the run was stopped, the
        // case Stop exists for (a flood). The consumer yields it after the channel's last item (audit PS-07).
        run.End = new PowerShellRunEndItem(state, hadErrors, exitCode);

        // Idle first: a consumer that sees the channel end must also see the run as finished.
        run.Idle.TrySetResult();
        run.Channel.Writer.TryComplete();
    }

    /// <summary>
    /// The thread of a run the session left (<see cref="Leave"/>) returned at last: the pipeline ends in its old runspace, which nothing
    /// else uses any more, and the session it belonged to is not touched.
    /// </summary>
    private static void FinishLeftRun(ActiveRun run, Task<PSDataCollection<PSObject>> invoke)
    {
        _ = invoke.Exception;
        run.Channel.Writer.TryComplete();
        try
        {
            run.Ps.Dispose();
        }
        catch (Exception)
        {
            // The runspace of a left run has nothing left for the window to do; the window is not told.
        }

        DisposeRunspace(run.Engine.Runspace);
    }

    private void RequestStop(ActiveRun run)
    {
        if (Interlocked.Exchange(ref run.StopRequested, 1) == 1)
        {
            return;
        }

        run.Stop.Cancel();

        // The engine's stop waits until the pipeline stopped. BeginStop waits on a foreground thread of its own, which for a pipeline
        // that never returns would keep the process alive after its last window closed; the window stops on a background thread.
        var stopper = new Thread(() => StopPipeline(run.Ps)) { IsBackground = true, Name = "Sternik AD PowerShell stop" };
        stopper.Start();
        _ = Task.Delay(_grace, _time).ContinueWith(_ => Leave(run), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>Stops a completion (its token, Stop, its time limit, dispose); one that has not ended after the grace period is left.</summary>
    private void StopCompletion(ActiveCompletion completion)
    {
        if (Interlocked.Exchange(ref completion.StopRequested, 1) == 1)
        {
            return;
        }

        var stopper = new Thread(() => StopPipeline(completion.Ps)) { IsBackground = true, Name = "Sternik AD PowerShell completion stop" };
        stopper.Start();
        _ = Task.Delay(_grace, _time).ContinueWith(_ => LeaveCompletion(completion), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    /// <summary>
    /// The grace period of a completion's stop passed and it has not returned: it is stuck in .NET code (a completer of the operator's).
    /// The session leaves it as it leaves a run (<see cref="Leave"/>): the next command and the next completion run in a new runspace.
    /// </summary>
    private void LeaveCompletion(ActiveCompletion completion)
    {
        if (Interlocked.CompareExchange(ref completion.State, RunLeft, RunActive) != RunActive)
        {
            return;
        }

        var (fresh, failure) = (default(Engine), default(Exception));
        try
        {
            (fresh, failure) = ReplaceLeftEngine(completion.Engine);
        }
        finally
        {
            lock (_sync)
            {
                _engine = fresh;
                _restartFailure = failure;
                if (ReferenceEquals(_completion, completion))
                {
                    _completion = null;
                }
            }

            _gate.Release();
            completion.Left.TrySetResult();
            completion.Idle.TrySetResult();
        }
    }

    /// <summary>
    /// The runspace of a left run or completion leaves the window - out of the registry, its host detached, its jobs ended - and a new
    /// runspace in the same language mode (constrained when a lockdown is now enforced) takes its place; none for a disposed session.
    /// </summary>
    private (Engine? Fresh, Exception? Failure) ReplaceLeftEngine(Engine left)
    {
        try
        {
            left.Host.Output.Attach(null);
            WindowRegistry.Remove(left.Runspace);
            EndJobs(left.Jobs);
            bool disposed;
            PowerShellLanguageMode mode;
            lock (_sync)
            {
                disposed = _disposed;
                mode = _mode;
            }

            if (disposed)
            {
                return (null, null);
            }

            if (mode == PowerShellLanguageMode.Full && _probe.Probe() == PowerShellLockdownState.Enforce)
            {
                mode = PowerShellLanguageMode.Constrained;
                lock (_sync)
                {
                    _lockdown = PowerShellLockdownState.Enforce;
                    _mode = mode;
                }
            }

            return (CreateEngine(mode == PowerShellLanguageMode.Full ? PSLanguageMode.FullLanguage : PSLanguageMode.ConstrainedLanguage), null);
        }
        catch (Exception ex)
        {
            // The window cannot run another command; the next one says so.
            return (null, ex);
        }
    }

    private static void StopPipeline(SmaPowerShell ps)
    {
        try
        {
            ps.Stop();
        }
        catch (Exception)
        {
            // The run just ended or its pipeline is not running (any more); an exception here would end the process.
        }
    }

    /// <summary>
    /// The grace period of a stop passed. A run that has not ended by then is stuck in .NET code that Stop cannot interrupt (a
    /// <c>[regex]</c> made with a long time limit of its own is enough in ConstrainedLanguage, red team of R1): the session leaves it to
    /// its thread - its runspace leaves the window's registry, its host is detached, its jobs are ended - and goes on in a new runspace in
    /// the same language mode (constrained again when a lockdown is now enforced), so that the next command runs at once. Its thread runs
    /// on until it returns (<see cref="FinishLeftRun"/>) or the process ends. A disposed session makes no new runspace.
    /// </summary>
    private void Leave(ActiveRun run)
    {
        if (Interlocked.CompareExchange(ref run.State, RunLeft, RunActive) != RunActive)
        {
            return;
        }

        var (fresh, failure) = (default(Engine), default(Exception));
        try
        {
            (fresh, failure) = ReplaceLeftEngine(run.Engine);
        }
        finally
        {
            lock (_sync)
            {
                _engine = fresh;
                _restartFailure = failure;
                _run = null;
                _running = false;
            }

            _gate.Release();
            run.Left.TrySetResult();
            run.Idle.TrySetResult();
        }
    }

    /// <summary>A completion (Tab) on the window's runspace: it holds the session's gate until it returns or the session leaves it.</summary>
    private sealed class ActiveCompletion(Engine engine, SmaPowerShell ps)
    {
        /// <summary>The runspace the completion runs in.</summary>
        public Engine Engine { get; } = engine;

        /// <summary>The engine's pipeline of the completion: what a stop stops.</summary>
        public SmaPowerShell Ps { get; } = ps;

        /// <summary>Set (to 1) by the first stop request.</summary>
        public int StopRequested;

        /// <summary><see cref="RunActive"/>, then <see cref="RunFinished"/> (it returned) or <see cref="RunLeft"/> (the session left it).</summary>
        public int State;

        /// <summary>Completed when the session left the completion (<see cref="LeaveCompletion"/>).</summary>
        public TaskCompletionSource Left { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Completed when the gate is free again: the completion returned, or the session left it.</summary>
        public TaskCompletionSource Idle { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>
    /// A runspace of the window, its host, the host's raw user interface, its job repository and the engine's <c>Out-Default</c> that ends
    /// the pipeline of each of its commands (<see cref="WindowSetup.OutDefault"/>).
    /// </summary>
    private sealed record Engine(Runspace Runspace, WindowHost Host, WindowHostRawUserInterface Raw, JobRepository Jobs, CmdletInfo OutDefault);

    private sealed class ActiveRun
    {
        public ActiveRun(Engine engine, SmaPowerShell ps, Channel<PowerShellOutputItem> channel, CancellationTokenSource stop, OutputSink sink)
        {
            Engine = engine;
            Ps = ps;
            Channel = channel;
            Stop = stop;
            Sink = sink;
        }

        /// <summary>The runspace the run runs in.</summary>
        public Engine Engine { get; }

        public SmaPowerShell Ps { get; }

        public Channel<PowerShellOutputItem> Channel { get; }

        public CancellationTokenSource Stop { get; }

        public OutputSink Sink { get; }

        /// <summary>The script carries a plain-text secret: the text of its terminating error quotes no line.</summary>
        public bool HidesSource { get; init; }

        /// <summary>Set (to 1) by the first stop request.</summary>
        public int StopRequested;

        /// <summary>How the run ended: set by <see cref="FinishRun"/> before the channel completes, yielded after its last item.</summary>
        public PowerShellRunEndItem? End
        {
            get => Volatile.Read(ref _end);
            set => Volatile.Write(ref _end, value);
        }

        private PowerShellRunEndItem? _end;

        /// <summary><see cref="RunActive"/>, then <see cref="RunFinished"/> (the pipeline ended) or <see cref="RunLeft"/> (the session left it), whichever comes first.</summary>
        public int State;

        /// <summary>Completed when the session is idle again: the run ended, or the session left it.</summary>
        public TaskCompletionSource Idle { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Completed when the session left the run (<see cref="Leave"/>), before <see cref="Idle"/>.</summary>
        public TaskCompletionSource Left { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
