using System.Windows.Threading;
using AdMng.App.Computers;
using AdMng.App.Connections;
using AdMng.App.Correspondence;
using AdMng.App.Dhcp;
using AdMng.App.EventLogs;
using AdMng.App.GroupPolicy;
using AdMng.App.Localization;
using AdMng.App.PowerShell;
using AdMng.App.Pki;
using AdMng.App.Readiness;
using AdMng.App.Services;
using AdMng.App.Views;
using AdMng.App.Views.Watchdog;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Formatting;
using AdMng.Core.GroupPolicy;
using AdMng.Core.Messaging;
using AdMng.Core.Messaging.Html;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Directory;
using AdMng.Mail;
using AdMng.Presentation;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Comparison;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Diagnostics;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PowerShell;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.UserMessages;
using AdMng.Presentation.Views;
using AdMng.Presentation.Watchdog;
using AdMng.Watchdog.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AdMng.App;

/// <summary>
/// Composition root: the Generic Host with Core engines, the LDAP connector, the presentation layer and the WPF
/// implementations of the UI services. Used by the application, the smoke test and the UI tests (which replace single
/// services, e.g. the directory connector, through <c>configure</c>).
/// </summary>
/// <remarks>
/// Every connection window is one DI scope (design note docs/dev/multi-window.md 2): its session, change pipeline,
/// dialogs, toasts, clipboard, file dialogs, tool windows and window service are scoped and created by
/// <see cref="ConnectionWindowManager"/>; they are never resolved from the root provider. Settings, localization, theme,
/// the directory connector, the engines and the Watchdog service connection are shared singletons.
/// </remarks>
public static class AppHost
{
    /// <summary>Builds the host. Must be called on the UI thread (the dispatcher of the calling thread is captured).</summary>
    /// <param name="options">Command line options.</param>
    /// <param name="configure">Last-chance changes of the registrations (tests).</param>
    public static IHost Build(StartupOptions options, Action<IServiceCollection>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            ApplicationName = "AdMng",
            DisableDefaults = true,
        });

        // Diagnostics go to the debugger output and to the in-memory buffer of the problem report (Pomoc → Zgłoś problem…,
        // DiagnosticLogBuffer: level, category, event id, message template, exception type and HResult - never the values)
        // - never to files, and never with directory values.
        builder.Logging.ClearProviders();
        builder.Logging.AddDebug();
        builder.Logging.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, DiagnosticLoggerProvider>());
        builder.Logging.SetMinimumLevel(LogLevel.Information);

        builder.Services.AddAdMngApp(options, Dispatcher.CurrentDispatcher);
        configure?.Invoke(builder.Services);
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true,
        }));
        return builder.Build();
    }

    /// <summary>Registers every service of the application.</summary>
    public static IServiceCollection AddAdMngApp(this IServiceCollection services, StartupOptions options, Dispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(dispatcher);

        // Core engines: stateless or internally synchronized, shared by all windows. The audit log and the batch executor
        // are per connection window: AddAdMngPresentation registers them scoped (registering them here first would make
        // them singletons shared by all windows).
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ITemplateEngine, TemplateEngine>();
        services.AddSingleton<ICsvCodec, CsvCodec>();
        services.AddSingleton<PasswordGenerator>();
        services.AddSingleton<IChangePlanner, ChangePlanner>();
        services.AddSingleton<IRollbackPlanner, RollbackPlanner>();
        services.AddSingleton<IPowerShellExporter, PowerShellExporter>();
        services.AddSingleton<ICsvImportPlanner, CsvImportPlanner>();
        services.AddSingleton<IValueAssignmentPlanner, ValueAssignmentPlanner>();
        services.AddSingleton<AdMng.Core.Batch.Creation.IBulkCreatePlanner, AdMng.Core.Batch.Creation.BulkCreatePlanner>();
        services.AddSingleton<BatchReportExporter>();
        services.AddSingleton<AuditLogExporter>();

        // Directory access (System.DirectoryServices.Protocols).
        services.AddSingleton<IDirectoryConnector>(sp =>
            new LdapDirectoryConnector(sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<TimeProvider>()));

        // Privileged access review (README U4c): local rights from GPOs, read from SYSVOL of the session's DC in memory.
        // Application-wide and stateless: every run hands in the session of the connection window that runs the review, and
        // SYSVOL is opened on that session's DC with that session's credential (never another window's).
        services.AddSingleton<ISysvolFileReader, WindowsSysvolFileReader>();
        services.AddSingleton<IPrivilegeGrantSource>(sp => new GroupPolicyGrantSource(sp.GetRequiredService<ISysvolFileReader>()));

        // Group Policy (K2): the SYSVOL writer of the session's DC and the GPO windows.
        services.AddAdMngGroupPolicyApp();

        // Sternik Watchdog service (HTTPS + Kerberos; configured from the settings by WatchdogConnectionService).
        services.AddSingleton<IWatchdogClient, WatchdogHttpClient>();

        // Presentation layer.
        services.AddAdMngPresentation();
        services.AddAdMngPkiApp();
        services.AddAttributeFormatter(schema => new AttributeFormatter(schema));

        // WPF implementations of the UI services: application-wide.
        var uiDispatcher = new WpfUiDispatcher(dispatcher);
        services.AddSingleton(uiDispatcher);
        services.AddSingleton<IUiDispatcher>(uiDispatcher);
        services.AddSingleton<IAppPaths>(new AppPaths(options.SettingsDirectory));

        // The edition (docs/dev/microsoft-store.md D12): zip or the Microsoft Store package, read once; the About box and the
        // problem report show it.
        services.AddSingleton<IAppDistribution, AppDistribution>();
        services.AddSingleton<IFolderLauncher, FolderLauncher>();
        services.AddSingleton<IAppShutdown, ApplicationShutdown>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<IThemeService>(sp => sp.GetRequiredService<ThemeService>());
        services.AddSingleton<IconStyleService>();

        // Assigning RFID cards (docs/dev/phase3-card-assignment.md D2): what the card windows share - application-wide and
        // stateless; each window's walk holds its own state and the DialogViewModelFactory of its connection hands this to it.
        // The tones of D4 are generated in memory when the first card window asks for them (no sound file); a UI test run and the
        // smoke test play none, as they run without motion.
        var mutedTones = options.SmokeTest || MotionService.IsTestRun(Environment.GetEnvironmentVariable(MotionService.TestRunVariable));
        services.AddSingleton(_ => new ScanFeedback(mutedTones));
        services.AddSingleton(sp => new CardServices(sp.GetRequiredService<ScanFeedback>()));

        // Find card owner (docs/dev/phase3-card-lookup.md L2): its window, opened through ToolWindows (one per connection window);
        // the view model comes from the connection's factory with these card services and the connection's IObjectLocator.
        services.AddWindow<CardOwnerLookupViewModel, Cards.CardOwnerWindow>();

        // Motion (track V): one answer for the whole application; off for the whole run in a UI test run and in the
        // smoke test, so tests and screenshots always see final values.
        services.AddSingleton(sp => new MotionService(
            sp.GetRequiredService<WpfUiDispatcher>(),
            forcedOff: options.SmokeTest || MotionService.IsTestRun(Environment.GetEnvironmentVariable(MotionService.TestRunVariable))));
        services.AddSingleton<AppearanceService>();

        // Connection windows: one manager for the application, one scope per window.
        services.AddSingleton<ConnectionWindowManager>();
        services.AddSingleton<IConnectionWindows>(sp => sp.GetRequiredService<ConnectionWindowManager>());
        services.AddSingleton<IAppErrorPresenter>(sp => sp.GetRequiredService<ConnectionWindowManager>());
        services.AddSingleton<IConnectionAttention>(sp => sp.GetRequiredService<ConnectionWindowManager>());
        services.AddSingleton<GlobalExceptionHandler>();

        // WPF implementations of the UI services: per connection window (the windows, dialogs, toasts, clipboard and file
        // dialogs of a connection never reach another connection's windows). The clipboard service is not disposable:
        // its timer still clears a copied password after its window closed.
        services.AddScoped<IWindowService, WindowService>();
        services.AddScoped<ConnectionNavigator>();
        services.AddScoped<DialogService>();
        services.AddScoped<IDialogService>(sp => sp.GetRequiredService<DialogService>());
        services.AddScoped<IFileDialogService, FileDialogService>();
        services.AddScoped<IClipboardService, ClipboardService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<INotificationService>(sp => sp.GetRequiredService<NotificationService>());

        // Windows. The connect and main window of a connection are created by its navigator (transient, from its scope);
        // dialogs through IWindowService by view model.
        services.AddTransient<ConnectWindow>();
        services.AddTransient<MainWindow>();
        services.AddWindow<MessageDialogViewModel, MessageDialogWindow>();
        services.AddWindow<SavedViewEditorViewModel, SavedViewEditorWindow>();
        services.AddWindow<ColumnChooserViewModel, ColumnChooserWindow>();
        services.AddWindow<LogonHoursViewModel, LogonHoursWindow>();

        // ---- C2a: object dialogs (view models from IDialogViewModelFactory, opened by DialogService) ----
        services.AddWindow<PropertySheetViewModel, PropertiesWindow>();
        services.AddWindow<NewObjectViewModel, NewObjectWindow>();
        services.AddWindow<Presentation.CopyUser.CopyUserViewModel, CopyUserWindow>();
        services.AddWindow<Presentation.Extraction.ExtractValuesViewModel, ExtractValuesWindow>();
        services.AddWindow<Presentation.MailAddresses.MailAddressesViewModel, MailAddressesWindow>();
        services.AddWindow<Presentation.Sheets.SheetEditorViewModel, SheetEditorWindow>();
        services.AddWindow<Presentation.Wizards.SurnameChangeViewModel, SurnameChangeWindow>();
        services.AddWindow<Presentation.Wizards.CopyMembershipsViewModel, CopyMembershipsWindow>();
        services.AddWindow<Presentation.Wizards.UpnSuffixViewModel, UpnSuffixWindow>();
        services.AddWindow<Presentation.Wizards.InactiveAccountsViewModel, InactiveAccountsWindow>();
        services.AddWindow<Presentation.Wizards.QuarantineDeleteViewModel, QuarantineDeleteWindow>();
        services.AddWindow<Presentation.GroupSync.GroupSyncViewModel, GroupSyncWindow>();
        services.AddWindow<ResetPasswordViewModel, ResetPasswordWindow>();
        services.AddWindow<ObjectPickerViewModel, ObjectPickerWindow>();
        services.AddWindow<ContainerPickerViewModel, ContainerPickerWindow>();
        services.AddWindow<FindViewModel, FindWindow>();
        services.AddWindow<ChangeDomainControllerViewModel, ChangeDomainControllerWindow>();

        // ---- C2b: batch and tool windows (opened through ToolWindows, one per connection window) ----
        services.AddScoped<ToolWindows>();
        services.AddWindow<BatchEditorViewModel, BatchEditorWindow>();
        services.AddWindow<SessionLogViewModel, SessionLogWindow>();
        services.AddWindow<PowerShellHistoryViewModel, PowerShellHistoryWindow>();
        services.AddWindow<SettingsViewModel, SettingsWindow>();
        // ---- end C2b ----

        // ---- Paste a list and the basket, phase 3 (docs/dev/p3-paste-list.md; opened through ToolWindows, one of each per connection window) ----
        services.AddWindow<Presentation.PasteList.PasteListViewModel, PasteListWindow>();
        services.AddWindow<Presentation.PasteList.BasketViewModel, BasketWindow>();

        // ---- AD Recycle Bin (opened through ToolWindows) ----
        services.AddWindow<RecycleBinViewModel, RecycleBinWindow>();

        // ---- Helpdesk, phase 5 (docs/dev/p5-helpdesk.md; opened through ToolWindows, one of each per connection window) ----
        services.AddWindow<Presentation.Helpdesk.BitLockerSearchViewModel, Helpdesk.BitLockerSearchWindow>();
        services.AddWindow<Presentation.Helpdesk.PasswordPoliciesViewModel, Helpdesk.PasswordPoliciesWindow>();

        // ---- Read-only reports, phase 4 (docs/dev/p4-reports.md; opened through ToolWindows, one of each per connection window) ----
        services.AddWindow<Presentation.Reports.LargeGroupsViewModel, Reports.LargeGroupsWindow>();
        services.AddWindow<Presentation.Reports.ContainerCountsViewModel, Reports.ContainerCountsWindow>();
        services.AddWindow<Presentation.Reports.MembershipReportViewModel, Reports.MembershipReportWindow>();

        // ---- Permission options of the selected objects, phase 5 (docs/dev/p5-acl.md; modeless, a window per call) ----
        services.AddWindow<Presentation.Permissions.PermissionOptionsViewModel, Permissions.PermissionOptionsWindow>();

        // Delegation, phase 6 (docs/dev/p6-delegation.md 8): the Delegate Control wizard (modal) and the delegation review
        // (modeless, one per connection window).
        services.AddWindow<Presentation.Delegation.DelegateControlViewModel, Delegation.DelegateControlWindow>();
        services.AddWindow<Presentation.Delegation.DelegationReviewViewModel, Delegation.DelegationReviewWindow>();

        // ---- Certyfikaty, P2a + P4a (docs/dev/p-certificate-services.md 3.4; opened through ToolWindows, one per connection window) ----
        services.AddWindow<Presentation.Pki.Certificates.CertificatesViewModel, Views.Pki.CertificatesWindow>();

        // ---- DNS record changes, track N stage N2 (docs/dev/n2-dns-writes.md 7; opened by DialogService from the records tabs) ----
        services.AddWindow<Presentation.DnsZones.DnsRecordEditorViewModel, DnsZones.DnsRecordEditorWindow>();

        // ---- Account review, README U2 and U4 (opened through ToolWindows) ----
        services.AddWindow<AccountReviewViewModel, AccountReviewWindow>();

        // ---- Computers, K1: review, remote actions over WinRM, local tools (opened through ToolWindows / DialogService) ----
        services.AddAdMngComputersApp();

        // ---- DHCP servers, track N stage N4: the read-only CIM client (AdMng.Remote); the documents are tabs of the main window ----
        services.AddAdMngDhcpApp();

        // ---- Dzienniki zdarzeń, track E: the Windows reader (AdMng.EventLogs); the documents are tabs of the main window ----
        services.AddAdMngEventLogsApp();

        // ---- Saved filters of the filter builder, README U4 (the list through ToolWindows, the editor modal) ----
        services.AddWindow<Presentation.Filters.SavedFiltersViewModel, SavedFiltersWindow>();
        services.AddWindow<Presentation.Filters.FilterEditorViewModel, FilterEditorWindow>();

        // ---- Messages to users, README U1: direct SMTP (AdMng.Mail), the window opened by DialogService ----
        services.AddSingleton<IDirectSmtpTransportFactory>(sp => new SmtpTransportFactory(sp.GetRequiredService<TimeProvider>()));
        services.AddScoped<IUserMessageLauncher>(sp => sp.GetRequiredService<DialogService>());
        services.AddWindow<UserMessageComposerViewModel, UserMessagesWindow>();

        // ---- U1c: formatted messages (design note docs/dev/u1c-u1d-rich-html-and-salutations.md) – application-wide and
        // without per-connection state: the one WebView2 environment of the rendered previews (its temp folder is deleted at
        // exit) and the reader of Outlook's clipboard images that expands 8.3 names of the temp folder. ----
        services.AddSingleton<WebView2Host>();
        services.AddSingleton<IWebView2Runtime>(sp => sp.GetRequiredService<WebView2Host>());
        services.Replace(ServiceDescriptor.Singleton<IPastedImageSource>(_ => new PastedImageFileSource(expandShortNames: ShortPathNames.Expand)));

        // ---- Korespondencja, README U5 (design note docs/dev/u5-outlook-correspondence.md 9.1): Outlook (AdMng.Outlook), the
        // journal key protector, the platform and the browser preview (application-wide), the window's dialogs and launcher
        // (DialogService, scoped) and the windows. After AddAdMngPresentation. ----
        services.AddAdMngCorrespondenceApp();

        // ---- Comparison of objects between connections (design note docs/dev/multi-window.md 8) and of two OUs, opened by DialogService ----
        services.AddScoped<IObjectComparisonLauncher>(sp => sp.GetRequiredService<DialogService>());
        services.AddWindow<ObjectComparisonViewModel, CompareObjectsWindow>();
        // Two OUs of one domain (docs/dev/p4-compare.md 3); the two objects of a pair use the window above.
        services.AddWindow<Presentation.Comparison.OuComparisonViewModel, CompareOusWindow>();

        // ---- Gotowość środowiska (stage S): the facts of this computer (registry, WebView2 probe); the tab is a document ----
        services.AddAdMngReadinessApp();

        // ---- Watchdog: certificate confirmation on first connection (stage B design 18 item 1) ----
        services.AddWindow<WatchdogCertificateTrustViewModel, WatchdogCertificateTrustWindow>();

        // ---- Problem report, Pomoc → Zgłoś problem… (design note s-pilot-readiness.md 3; opened through ToolWindows) ----
        services.AddWindow<ProblemReportViewModel, ProblemReportWindow>();

        // ---- PowerShell, track R stages R1 and R2a (docs/dev/r1-powershell-window.md): the embedded engine (App only), the Windows reads of the
        // policies of the workstation (both application-wide and stateless), and the actions of the window's three commands, which use
        // the dialogs and files of the connection window they belong to (scoped). The window is opened through ToolWindows. ----
        services.AddSingleton<IPowerShellSessionFactory, PowerShellSessionFactory>();
        services.AddSingleton<IPowerShellPolicySource>(_ => new WindowsPowerShellPolicySource());
        services.AddWindow<PowerShellWindowViewModel, PowerShellWindow>();
        services.AddWindow<PowerShellGridViewModel, PowerShellGridWindow>();
        services.AddScoped<IPowerShellWindowActions>(sp => new PowerShellWindowActions(sp.GetRequiredService<DialogServices>(), sp.GetRequiredService<ICsvCodec>()));

        // The preview of the window's pending change plan (R2a, docs/dev/r2-powershell-writes.md): registering it is what gives the
        // engine the write commands, which only fill that plan.
        services.AddScoped<IPendingPlanDialogs>(sp => sp.GetRequiredService<DialogService>());
        return services;
    }

    /// <summary>
    /// Loads the settings and applies the window background, language, theme, icon style and motion. Call on the UI thread
    /// after <see cref="Build"/> and before the first window is created (XAML texts bind to the localizer set here, and
    /// the theme reads the window background switch when the first window gets its style).
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider services, StartupOptions options)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(options);
        TranslationSource.Localizer = services.GetRequiredService<ILocalizer>();
        var settings = services.GetRequiredService<ISettingsStore>();
        await settings.LoadAsync().ConfigureAwait(true);

        // Once per process, before the theme mode of the settings is applied and before any window exists.
        WindowBackdrop.Apply(settings.Current.WindowBackground);

        // Every window, whatever it is and wherever it was made, shows the progress of its status line on its taskbar button
        // (track V, V2b-5b): one class handler for all of them, before the first window exists.
        Behaviors.TaskbarProgress.Register();
        services.GetRequiredService<AppearanceService>().Start(options.Language);
    }
}
