using System.Globalization;
using System.Net;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Formatting;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Views;
using AdMng.Testing;
using ManualTimeProvider = AdMng.Testing.ManualTimeProvider;

namespace AdMng.Presentation.Tests.Dialogs;

/// <summary>
/// The real presentation services and the REAL Core engines (planner, executor, rollback, CSV, templates, formatter)
/// over <see cref="FakeDirectorySession"/> with the Polish sample company - view models are tested end to end.
/// UI services are scripted doubles.
/// </summary>
internal sealed class B2Harness
{
    private B2Harness(
        CultureInfo culture, CultureInfo regional, bool bulkCreateSchema = false, bool cardsSchema = false, bool caseExactSerialNumber = false, bool cardAttributes = false,
        bool helpdeskSchema = false,
        bool copyUserSchema = false,
        bool mailSchema = false,
        bool rareTabsSchema = false,
        bool exchangeSchema = false,
        ISchemaCatalog? schema = null)
    {
        // F3: the bulk-create schema is opt-in (docs/dev/phase3-bulk-create.md 2.13), so other tests keep their attribute lists;
        // so is serialNumber of the card walk (docs/dev/phase3-card-assignment.md 5).
        Builder = new FakeDirectoryBuilder(
            timeProvider: Time,
            schema: schema is not null
                ? schema
                : exchangeSchema
                ? FakeSchema.CreateForExchangeRecipients()
                : rareTabsSchema
                ? FakeSchema.CreateWithRareTabs()
                : copyUserSchema
                ? FakeSchema.CreateForCopyUser()
                : mailSchema
                ? FakeSchema.CreateForMail()
                : bulkCreateSchema || cardsSchema || helpdeskSchema
                    ? FakeSchema.Create(bulkCreate: bulkCreateSchema, cards: cardsSchema, caseExactSerialNumber: caseExactSerialNumber, cardAttributes: cardAttributes, helpdesk: helpdeskSchema)
                    : null);
        if (exchangeSchema)
        {
            Builder.Session.Info = Builder.Session.Info with { HasExchangeSchema = true };
        }

        Company = Builder.AddSampleCompany();
        Localizer = new ResxLocalizer(culture);
        Regional = new SystemRegionalSettings(regional, regional.TextInfo.ANSICodePage);
        Errors = new ErrorTranslator(Localizer);
        ConnectToServer = (_, server, _) => Task.FromResult<IDirectorySession>(new FakeDomainControllerSession(Session, server));
        Sessions = new SessionManager(
            new SessionConnector(() => NextSession ?? Session, (current, server, ct) => ConnectToServer(current, server, ct)),
            new DelegateAttributeFormatterFactory(s => new AttributeFormatter(s)),
            Localizer);
        Lists = new ObjectListServices(Sessions, Localizer, Dispatcher, Settings, Errors, Changes, Time);
        Activities = new ActivityCenterViewModel(Dispatcher, Localizer, Errors, Time, Sessions);
        var templates = new TemplateEngine();
        Planner = new ChangePlanner(templates, new PasswordGenerator(), Time);
        Executor = new BatchExecutor(AuditLog, Time);
        PowerShell = new PowerShellHistory(new PowerShellExporter());
        Coordinator = new ChangeCoordinator(
            Sessions, Planner, new HookedExecutor(this), Dialogs, Notifications, Settings, Activities, Changes, Errors, Localizer, Dispatcher, PowerShell);
        Services = new DialogServices(Sessions, Localizer, Dispatcher, Settings, Errors, Changes, Time, Dialogs, Files, Clipboard, Notifications, Coordinator, Activities, Lists, Regional);
        var csv = new CsvCodec();
        Engines = new BatchEngines(Planner, new CsvImportPlanner(Time), new RollbackPlanner(), new PowerShellExporter(), csv, templates, new BatchReportExporter(csv),
            new BulkCreatePlanner(new PasswordGenerator(), Time));
        Views = new ViewLibrary(Settings);
        Connector = new HarnessConnector(this);

        // F3: a bulk-create harness hands its connector (the GC session of 2.2) to the factory, as a mail one does; the others
        // keep the factory without one, so the account review and "Change domain controller" behave as their tests expect.
        Factory = new DialogViewModelFactory(Services, Engines, Views, AuditLog, new AuditLogExporter(csv), PowerShell, Theme,
            connector: bulkCreateSchema || mailSchema || exchangeSchema ? Connector : null);
    }

    public ManualTimeProvider Time { get; } = new();

    public FakeDirectoryBuilder Builder { get; }

    public FakeDirectorySession Session => Builder.Session;

    /// <summary>What the next connect returns (default: <see cref="Session"/>), e.g. a session of another identity.</summary>
    public IDirectorySession? NextSession { get; set; }

    /// <summary>
    /// "Change domain controller": what the connector opens for (current session, server). Default: a
    /// <see cref="FakeDomainControllerSession"/> of that server over the same in-memory directory.
    /// </summary>
    public Func<IDirectorySession, string, CancellationToken, Task<IDirectorySession>> ConnectToServer { get; set; }

    public SampleCompany Company { get; }

    public ResxLocalizer Localizer { get; }

    /// <summary>Regional settings of the "machine" (by default those of the UI culture).</summary>
    public SystemRegionalSettings Regional { get; }

    public ErrorTranslator Errors { get; }

    public SessionManager Sessions { get; }

    public SynchronousUiDispatcher Dispatcher { get; } = new();

    public InMemorySettingsStore Settings { get; } = new();

    public DirectoryChangeNotifier Changes { get; } = new();

    public ObjectListServices Lists { get; }

    public ActivityCenterViewModel Activities { get; }

    public InMemoryAuditLog AuditLog { get; } = new();

    public ChangePlanner Planner { get; }

    public BatchExecutor Executor { get; }

    /// <summary>
    /// Runs before every execution of a plan through <see cref="Coordinator"/>, on the thread of the activity (null: none): a
    /// test holds an execution there - the real executor has not started yet, so it ignores a Stop - or makes it fail as a whole
    /// by throwing, which the real executor does only for a plan of another domain controller or a failing SYSVOL write.
    /// </summary>
    public Action<CancellationToken>? BeforeExecution { get; set; }

    public PowerShellHistory PowerShell { get; }

    public ChangeCoordinator Coordinator { get; }

    public ScriptedDialogService Dialogs { get; } = new();

    public RecordingNotificationService Notifications { get; } = new();

    public FakeFileDialogService Files { get; } = new();

    public FakeClipboard Clipboard { get; } = new();

    public FakeThemeService Theme { get; } = new();

    public DialogServices Services { get; }

    public BatchEngines Engines { get; }

    public ViewLibrary Views { get; }

    public DialogViewModelFactory Factory { get; }

    /// <summary>F3: the connector of the GC session (handed to <see cref="Factory"/> by a bulk-create harness only).</summary>
    public HarnessConnector Connector { get; }

    /// <param name="culture">UI language (default en-US).</param>
    /// <param name="regional">Regional format of the system (default: the UI culture).</param>
    /// <param name="bulkCreateSchema">F3: the fake uses the bulk-create schema and the factory gets <see cref="Connector"/>.</param>
    /// <param name="cardsSchema">The fake's schema has serialNumber on person (the card walk).</param>
    /// <param name="caseExactSerialNumber">With <paramref name="cardsSchema"/>: serialNumber is matched case-exactly.</param>
    /// <param name="cardAttributes">
    /// With <paramref name="cardsSchema"/>: the custom card attributes of <em>Find card owner</em> (<c>FakeSchema.Cards.cs</c>).
    /// </param>
    /// <param name="helpdeskSchema">The fake's schema has the LAPS, BitLocker and linked value metadata attributes (phase 5).</param>
    /// <param name="copyUserSchema">Copy user: the bulk-create schema with the attributes of <c>FakeSchema.CopyUser.cs</c>.</param>
    /// <param name="mailSchema">Mail addresses: the attributes of <c>FakeSchema.Mail.cs</c>, and the factory gets <see cref="Connector"/>.</param>
    /// <param name="rareTabsSchema">Rarer ADUC tabs: the attributes of <c>FakeSchema.RareTabs.cs</c> (Dial-in, UNIX, RODC policy).</param>
    /// <param name="exchangeSchema">
    /// Exchange attributes of recipients: <see cref="FakeSchema.CreateForExchangeRecipients"/>, a session with the Exchange
    /// schema, and the factory gets <see cref="Connector"/>.
    /// </param>
    /// <param name="schema">A schema of the test's own (instead of the flags above).</param>
    public static async Task<B2Harness> CreateAsync(
        CultureInfo? culture = null,
        CultureInfo? regional = null,
        bool bulkCreateSchema = false,
        bool cardsSchema = false,
        bool caseExactSerialNumber = false,
        bool cardAttributes = false,
        bool helpdeskSchema = false,
        bool copyUserSchema = false,
        bool mailSchema = false,
        bool rareTabsSchema = false,
        bool exchangeSchema = false,
        ISchemaCatalog? schema = null)
    {
        culture ??= CultureInfo.GetCultureInfo("en-US");
        var harness = new B2Harness(
            culture, regional ?? culture, bulkCreateSchema, cardsSchema, caseExactSerialNumber, cardAttributes, helpdeskSchema, copyUserSchema, mailSchema,
            rareTabsSchema, exchangeSchema, schema);
        await harness.Sessions.ConnectAsync(new ConnectionOptions { Domain = FakeDirectoryBuilder.DefaultDomain }, null, CancellationToken.None);
        return harness;
    }

    /// <summary>
    /// Connected to a <see cref="FakeDomainControllerSession"/> of <paramref name="server"/> instead of the directory itself, so
    /// that "Change domain controller" can close it without closing the shared in-memory directory.
    /// </summary>
    /// <param name="server">The DC the session is pinned to.</param>
    /// <param name="culture">UI language (default en-US).</param>
    /// <param name="helpdeskSchema">The fake's schema has the LAPS, BitLocker and linked value metadata attributes (phase 5).</param>
    public static async Task<B2Harness> CreateOnDomainControllerAsync(
        string server = "dc01.contoso.test", CultureInfo? culture = null, bool helpdeskSchema = false)
    {
        culture ??= CultureInfo.GetCultureInfo("en-US");
        var harness = new B2Harness(culture, culture, helpdeskSchema: helpdeskSchema);
        harness.NextSession = new FakeDomainControllerSession(harness.Session, server);
        await harness.Sessions.ConnectAsync(new ConnectionOptions { Domain = FakeDirectoryBuilder.DefaultDomain }, null, CancellationToken.None);
        harness.NextSession = null;
        return harness;
    }

    /// <summary>The main window's view model over the same services (real engines, fake directory).</summary>
    /// <param name="locator">The connection's <em>Show in the tree</em> (docs/dev/phase3-card-lookup.md L9); none by default.</param>
    /// <param name="connection">The window's connection (its lifetime); none by default.</param>
    /// <param name="basket">The window's basket ("Add to basket"); none by default, so those commands are off.</param>
    /// <param name="comparison">The comparison windows; none by default, so those commands are off.</param>
    public ShellViewModel CreateShell(
        IObjectLocator? locator = null,
        Presentation.Connections.ConnectionContext? connection = null,
        Presentation.PasteList.BasketService? basket = null,
        Presentation.Comparison.IObjectComparisonLauncher? comparison = null) => new(
        Lists,
        new NavigationTreeViewModel(Sessions, Settings, Localizer, Dispatcher, Errors, Views, Changes),
        Activities,
        Coordinator,
        Views,
        Dialogs,
        Files,
        Clipboard,
        Notifications,
        new CsvCodec(),
        Regional,
        connection: connection,
        locator: locator,
        basket: basket,
        comparison: comparison);

    /// <summary>
    /// The operator disconnects and connects again - to <paramref name="next"/>, a new session (e.g. another identity
    /// with the same sample company).
    /// </summary>
    public async Task ReconnectAsync(IDirectorySession next)
    {
        await Sessions.DisconnectAsync();
        NextSession = next;
        await Sessions.ConnectAsync(new ConnectionOptions { Domain = FakeDirectoryBuilder.DefaultDomain }, null, CancellationToken.None);
    }

    /// <summary>Values of an attribute as stored in the fake directory.</summary>
    public IReadOnlyList<string> Values(string dn, string attribute) => Session.GetValues(dn, attribute);

    public string? Value(string dn, string attribute) => Session.GetValues(dn, attribute).FirstOrDefault();

    /// <summary>
    /// Waits until a condition holds (background work started fire-and-forget by view models). Work that does not run on
    /// the test's UI thread (pool threads, the inline test dispatcher) may change a collection while the condition
    /// enumerates it: that read counts as "not yet". After the time limit the condition is evaluated once more without
    /// that allowance, so a condition that always throws reports its own exception.
    /// </summary>
    public static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 5000)
    {
        var started = Environment.TickCount64;
        while (!Evaluate(condition))
        {
            if (Environment.TickCount64 - started > timeoutMs)
            {
                if (condition())
                {
                    return;
                }

                throw new TimeoutException("The condition was not met in time.");
            }

            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static bool Evaluate(Func<bool> condition)
    {
        try
        {
            return condition();
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>The real executor of the harness behind <see cref="BeforeExecution"/>.</summary>
    private sealed class HookedExecutor(B2Harness harness) : IBatchExecutor
    {
        public Task<BatchResult> ExecuteAsync(
            IDirectorySession session, ChangePlan plan, BatchOptions? options, IProgress<BatchProgress>? progress, CancellationToken cancellationToken)
        {
            harness.BeforeExecution?.Invoke(cancellationToken);
            return harness.Executor.ExecuteAsync(session, plan, options, progress, cancellationToken);
        }
    }

    private sealed class SessionConnector(
        Func<IDirectorySession> session,
        Func<IDirectorySession, string, CancellationToken, Task<IDirectorySession>> connectToServer) : IDirectoryConnector
    {
        public string? GetComputerDomain() => FakeDirectoryBuilder.DefaultDomain;

        public Task<IReadOnlyList<DomainControllerInfo>> FindDomainControllersAsync(string domain, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DomainControllerInfo>>([]);

        public Task<IDirectorySession> ConnectAsync(ConnectionOptions options, NetworkCredential? credential, CancellationToken cancellationToken) =>
            Task.FromResult(session());

        public Task<IDirectorySession> ConnectToServerAsync(IDirectorySession current, string server, CancellationToken cancellationToken) =>
            connectToServer(current, server, cancellationToken);
    }
}

/// <summary>Theme service double recording the applied preference.</summary>
internal sealed class FakeThemeService : IThemeService
{
    public ThemePreference? Applied { get; private set; }

    public void Apply(ThemePreference preference) => Applied = preference;
}

/// <summary>Password box double for views that hand passwords over through <see cref="IPasswordInput"/>.</summary>
internal sealed class TestPasswordInput(string password) : IPasswordInput
{
    public string Password { get; set; } = password;

    public bool Cleared { get; private set; }

    public string GetPassword() => Password;

    public void Clear()
    {
        Cleared = true;
        Password = string.Empty;
    }
}

/// <summary>
/// The connector of <see cref="B2Harness"/> (F3, docs/dev/phase3-bulk-create.md 2.2): connects to the harness's fake, opens
/// other DCs through <see cref="B2Harness.ConnectToServer"/>, and the global-catalog session the bulk creation wizard asks for
/// (<see cref="GlobalCatalogSession"/>; none = <see cref="NotSupportedException"/>, like the default member).
/// </summary>
internal sealed class HarnessConnector(B2Harness harness) : IDirectoryConnector
{
    /// <summary>What <see cref="ConnectGlobalCatalogAsync"/> returns (e.g. a GC view over several fake domains); null = not supported.</summary>
    public IDirectorySession? GlobalCatalogSession { get; set; }

    /// <summary>What the global-catalog connect throws (a DC that is no GC: <c>ServerUnavailable</c>).</summary>
    public Exception? GlobalCatalogError { get; set; }

    /// <summary>When set, the global-catalog connect waits for it (a late connect, possibly after the wizard closed).</summary>
    public TaskCompletionSource? GlobalCatalogGate { get; set; }

    public int GlobalCatalogConnectCount { get; private set; }

    public string? GetComputerDomain() => FakeDirectoryBuilder.DefaultDomain;

    public Task<IReadOnlyList<DomainControllerInfo>> FindDomainControllersAsync(string domain, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DomainControllerInfo>>([new(harness.Session.Info.Server, "Warszawa", true, false, true)]);

    public Task<IDirectorySession> ConnectAsync(ConnectionOptions options, NetworkCredential? credential, CancellationToken cancellationToken) =>
        Task.FromResult<IDirectorySession>(harness.NextSession ?? harness.Session);

    public Task<IDirectorySession> ConnectToServerAsync(IDirectorySession current, string server, CancellationToken cancellationToken) =>
        harness.ConnectToServer(current, server, cancellationToken);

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
