using System.Reflection;
using System.Windows;
using AdMng.App.Connections;
using AdMng.App.Correspondence;
using AdMng.App.EventLogs;
using AdMng.App.Infrastructure;
using AdMng.App.Localization;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Batch;
using AdMng.Core.Correspondence.Outlook;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.GroupPolicy;
using AdMng.Core.Messaging;
using AdMng.Core.PrivilegedAccess;
using AdMng.Outlook;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.Comparison;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using AdMng.Presentation.Tests.Connections;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

[Collection(UiTestCollection.Name)]
public sealed class HostTests
{
    /// <summary>
    /// The program's module initializer (<c>ProcessStart</c>) gives regular expressions their time limit before any code of the program
    /// runs (docs/dev/r1-powershell-window.md 4.2): .NET reads the setting once, at the first regular expression of the process. This
    /// process is the test runner, whose regular expressions were made before the program's module was loaded, so only the setting is
    /// checked here; the smoke test of the published program checks that the limit is in effect there.
    /// </summary>
    [Fact]
    public void The_program_sets_the_time_limit_of_regular_expressions_when_its_module_is_loaded()
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(typeof(App).Module.ModuleHandle);

        Assert.Equal(AdMng.PowerShell.PowerShellEnvironment.RegexMatchTimeout, AppContext.GetData("REGEX_DEFAULT_MATCH_TIMEOUT"));
    }

    /// <summary>
    /// The program's module initializer also contains a script block that the trusted mode of a PowerShell window left behind
    /// (docs/dev/r1-powershell-window.md 12.8): .NET allows one handler of unhandled exceptions per process, and the engine's tests prove
    /// in child processes what it does; the smoke test of the published program leaves such a timer behind.
    /// </summary>
    [Fact]
    public void The_program_contains_a_script_block_left_behind_by_the_trusted_mode_when_its_module_is_loaded()
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunModuleConstructor(typeof(App).Module.ModuleHandle);

        Assert.True(AdMng.PowerShell.PowerShellEnvironment.LeftoverScriptBlocksContained);
    }

    /// <summary>
    /// The file properties of <c>AdMng.exe</c> name the product (ADR-0011, RN-D6 of docs/dev/rename-sternik-ad.md): Task Manager and
    /// Explorer show its file description, the Details tab and publisher rules its product name. The file keeps its name. The CI smoke
    /// step and the release workflow check the same on the published file.
    /// </summary>
    [Fact]
    public void The_program_file_names_the_product()
    {
        var assembly = typeof(App).Assembly;

        Assert.Equal("AdMng", assembly.GetName().Name);
        Assert.Equal("Sternik AD", assembly.GetCustomAttribute<AssemblyTitleAttribute>()?.Title);
        Assert.Equal("Sternik AD", assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product);
    }

    [Fact]
    public Task AppHost_RegistersTheUiServices_AndTheDialogWindows() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var services = context.Services;

        Assert.IsType<WpfUiDispatcher>(services.GetRequiredService<IUiDispatcher>());
        Assert.IsType<DialogService>(services.GetRequiredService<IDialogService>());
        Assert.IsType<FileDialogService>(services.GetRequiredService<IFileDialogService>());
        Assert.IsType<ClipboardService>(services.GetRequiredService<IClipboardService>());
        Assert.Same(services.GetRequiredService<NotificationService>(), services.GetRequiredService<INotificationService>());
        Assert.Same(services.GetRequiredService<ThemeService>(), services.GetRequiredService<IThemeService>());
        Assert.IsType<AppPaths>(services.GetRequiredService<IAppPaths>());
        Assert.IsType<FolderLauncher>(services.GetRequiredService<IFolderLauncher>());

        // The edition (docs/dev/microsoft-store.md D12): the test process runs without package identity, as the zip edition.
        var distribution = Assert.IsType<AppDistribution>(services.GetRequiredService<IAppDistribution>());
        Assert.Equal((false, null, AppPackageOrigin.Unknown, null),
            (distribution.IsPackaged, distribution.PackageFamilyName, distribution.PackageOrigin, distribution.InheritedPackageFamilyName));
        Assert.Same(distribution, context.CreateConnection().GetRequiredService<Presentation.Diagnostics.ProblemReportServices>().Distribution);
        Assert.NotNull(services.GetRequiredService<IChangePlanner>());
        Assert.NotNull(services.GetRequiredService<IBatchExecutor>());
        Assert.NotNull(services.GetRequiredService<IRollbackPlanner>());
        Assert.NotNull(services.GetRequiredService<IPowerShellExporter>());
        Assert.NotNull(services.GetRequiredService<ICsvImportPlanner>());
        Assert.NotNull(services.GetRequiredService<Core.Batch.Creation.IBulkCreatePlanner>());
        Assert.Same(services.GetRequiredService<Core.Batch.Creation.IBulkCreatePlanner>(), services.GetRequiredService<Presentation.BatchEditing.BatchEngines>().BulkCreate);
        Assert.IsType<ValueAssignmentPlanner>(services.GetRequiredService<IValueAssignmentPlanner>());
        Assert.Same(services.GetRequiredService<IValueAssignmentPlanner>(), services.GetRequiredService<Presentation.BatchEditing.BatchEngines>().ValueAssignment);

        // Assign cards (docs/dev/phase3-card-assignment.md D2): the App registers the card services once for the application,
        // and the factory of a connection window hands them to the walk of every card window it creates.
        var cards = services.GetRequiredService<Presentation.BatchEditing.Cards.CardServices>();
        Assert.Same(cards, context.CreateConnection().GetRequiredService<Presentation.BatchEditing.Cards.CardServices>());

        // The tones of D4, generated in memory (unit 4b); a UI test run plays none.
        var tones = Assert.IsType<ScanFeedback>(cards.Feedback);
        Assert.Same(services.GetRequiredService<ScanFeedback>(), tones);
        Assert.True(tones.IsMuted);
        using (var cardEditor = services.GetRequiredService<Presentation.Dialogs.IDialogViewModelFactory>().CreateBatchEditor(
            new BatchEditorRequest([]) { Cards = new Presentation.BatchEditing.Cards.CardAssignmentRequest([context.Company.JanKowalski]) }))
        {
            Assert.Same(cards.Feedback, cardEditor.Cards!.Feedback);
        }
        Assert.NotNull(services.GetRequiredService<ICsvCodec>());
        Assert.IsType<FakeDirectoryConnector>(services.GetRequiredService<IDirectoryConnector>());

        var windows = services.GetRequiredService<IWindowService>();
        Assert.True(windows.IsRegistered(typeof(MessageDialogViewModel)));
        Assert.True(windows.IsRegistered(typeof(SavedViewEditorViewModel)));
        Assert.True(windows.IsRegistered(typeof(ColumnChooserViewModel)));
        Assert.True(windows.IsRegistered(typeof(ObjectComparisonViewModel)));
        Assert.True(windows.IsRegistered(typeof(OuComparisonViewModel)));
        Assert.True(windows.IsRegistered(typeof(AccountReviewViewModel)));
        Assert.True(windows.IsRegistered(typeof(Presentation.Filters.SavedFiltersViewModel)));
        Assert.True(windows.IsRegistered(typeof(Presentation.Filters.FilterEditorViewModel)));

        // Find card owner (docs/dev/phase3-card-lookup.md L2): the window of the lookup's view model, which the factory of a connection
        // window creates with that window's tones and its Show in the tree.
        Assert.True(windows.IsRegistered(typeof(Presentation.BatchEditing.Cards.CardOwnerLookupViewModel)));
        Assert.Contains(
            services.GetServices<WindowRegistration>(),
            r => r.ViewModelType == typeof(Presentation.BatchEditing.Cards.CardOwnerLookupViewModel) && r.WindowType == typeof(Cards.CardOwnerWindow));
        using (var lookup = services.GetRequiredService<Presentation.Dialogs.IDialogViewModelFactory>().CreateCardOwnerLookup())
        {
            Assert.Same(cards.Feedback, lookup.Feedback);
        }
        Assert.Same(services.GetRequiredService<DialogService>(), services.GetRequiredService<IObjectComparisonLauncher>());
        Assert.Same(services.GetRequiredService<ILocalizer>(), TranslationSource.Localizer);

        // U1c: the App's reader of Outlook's clipboard images (8.3 names expanded) replaces the Presentation default; one
        // WebView2 environment for the whole application.
        Assert.IsType<Presentation.UserMessages.PastedImageFileSource>(services.GetRequiredService<Core.Messaging.Html.IPastedImageSource>());
        Assert.Same(services.GetRequiredService<WebView2Host>(), context.CreateConnection().GetRequiredService<WebView2Host>());
        context.AssertHealthy();
    });

    /// <summary>The App's services of one connection window (with <see cref="ConnectionLifetimes.PerConnection"/>).</summary>
    private static readonly Type[] PerConnectionApp =
    [
        typeof(IWindowService),
        typeof(DialogService),
        typeof(IDialogService),
        typeof(ToolWindows),
        typeof(NotificationService),
        typeof(INotificationService),
        typeof(IClipboardService),
        typeof(IFileDialogService),
        typeof(ConnectionNavigator),
        typeof(IUserMessageLauncher),
        typeof(IObjectComparisonLauncher),
        typeof(Presentation.GroupPolicy.IGroupPolicyDialogs),
        typeof(Presentation.Correspondence.ICorrespondenceDialogs),
        typeof(Presentation.Correspondence.ICorrespondenceLauncher),
        typeof(Presentation.PowerShell.IPowerShellWindowActions),
        typeof(Presentation.Changes.IPendingPlanDialogs),
    ];

    [Fact]
    public Task EveryRegistration_ResolvesInItsLifetime() => WpfTestHost.RunAsync(async () =>
    {
        // The host does not expose its service collection: the configure callback gets the same list object.
        IServiceCollection? registrations = null;
        await using var context = await UiTestContext.CreateAsync(configure: services => registrations = services);
        var root = context.Host.Services;
        var connection = context.CreateConnection();

        foreach (var descriptor in registrations!.Where(d => !d.ServiceType.IsGenericTypeDefinition))
        {
            // Windows need their view model (the smoke test and the window tests create them).
            if (typeof(Window).IsAssignableFrom(descriptor.ImplementationType ?? descriptor.ServiceType))
            {
                continue;
            }

            var provider = descriptor.Lifetime == ServiceLifetime.Singleton ? root : connection;
            Assert.True(provider.GetService(descriptor.ServiceType) is not null, $"{descriptor.ServiceType.Name} ({descriptor.Lifetime}) did not resolve.");
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task PerConnectionServices_AreScoped_AndTwoWindowsHaveTheirOwn() => WpfTestHost.RunAsync(async () =>
    {
        IServiceCollection? registrations = null;
        await using var context = await UiTestContext.CreateAsync(configure: services => registrations = services);
        var first = context.Services;
        var second = context.CreateConnection();

        foreach (var type in ConnectionLifetimes.PerConnection.Concat(PerConnectionApp))
        {
            // The descriptor itself: a singleton registered first would pre-empt AddAdMngPresentation's TryAddScoped.
            var descriptor = Assert.Single(registrations!, d => d.ServiceType == type);
            Assert.True(descriptor.Lifetime == ServiceLifetime.Scoped, $"{type.Name} is {descriptor.Lifetime}, not Scoped.");
            Assert.NotSame(first.GetRequiredService(type), second.GetRequiredService(type));
            Assert.Throws<InvalidOperationException>(() => context.Host.Services.GetRequiredService(type));
        }

        foreach (var type in ConnectionLifetimes.Shared.Concat(SharedApp))
        {
            Assert.Same(first.GetRequiredService(type), second.GetRequiredService(type));
        }

        // K7 (21.3): the Group Policy factory of a window uses that window's scoped settings index, not a fallback of its own.
        Assert.Same(first.GetRequiredService<Presentation.GroupPolicy.Search.IGpoSettingsIndexService>(),
            first.GetRequiredService<Presentation.GroupPolicy.GroupPolicyViewModelFactory>().Index);
        Assert.Same(first.GetRequiredService<Presentation.GroupPolicy.Search.GpoSettingsIndexService>(),
            first.GetRequiredService<Presentation.GroupPolicy.Search.IGpoSettingsIndexService>());

        // P1 (2.10): one PKI cache per window behind both registrations, the one the window's PKI services and tree use.
        Assert.Same(first.GetRequiredService<Presentation.Pki.IPkiSnapshotService>(), first.GetRequiredService<Presentation.Pki.PkiSnapshotService>());
        Assert.Same(first.GetRequiredService<Presentation.Pki.IPkiSnapshotService>(), first.GetRequiredService<Presentation.Pki.PkiServices>().Snapshot);
        Assert.Same(first.GetRequiredService<Presentation.Pki.PkiViewModelFactory>(), first.GetRequiredService<Presentation.Navigation.NavigationTreeViewModel>().Pki);

        // README U4: the grant sources (ACL delegations, local rights from GPOs) are stateless engines of the application;
        // a run reads through the session of the window that runs the review, never through a session of their own.
        Assert.All(registrations!.Where(d => d.ServiceType == typeof(IPrivilegeGrantSource)), d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));
        Assert.Equal(2, registrations!.Count(d => d.ServiceType == typeof(IPrivilegeGrantSource)));
        Assert.Equal(first.GetServices<IPrivilegeGrantSource>(), second.GetServices<IPrivilegeGrantSource>());
        context.AssertHealthy();
    });

    /// <summary>Application-wide services of the App: the same instance in every connection window.</summary>
    private static readonly Type[] SharedApp =
    [
        typeof(ConnectionWindowManager),
        typeof(Core.Computers.Remote.IRemoteComputerClient),
        typeof(Core.Computers.Remote.ILocalToolLauncher),
        typeof(Core.Computers.Remote.IPingService),
        typeof(Core.Computers.Remote.IHostAddressResolver),
        typeof(AppearanceService),
        typeof(IconStyleService),
        typeof(IFolderLauncher),
        typeof(IAppDistribution),
        typeof(MotionService),
        typeof(ISysvolFileReader),
        typeof(WebView2Host),
        typeof(Presentation.Diagnostics.IWebView2Runtime),
        typeof(ISysvolFileWriter),
        typeof(Presentation.GroupPolicy.AdministrativeTemplates.IPolicyPackageExtractor),
        typeof(Core.Correspondence.Outlook.IOutlookClient),
        typeof(Core.Correspondence.Outlook.IOutlookSignatureSource),
        typeof(Core.Messaging.IOutlookUserMessageTransportFactory),
        typeof(Presentation.Correspondence.IBrowserPreview),
        typeof(Presentation.Correspondence.ICorrespondenceKeyProtector),
        typeof(Presentation.Correspondence.ICorrespondencePlatform),
        typeof(Core.EventLogs.IEventLogConnector),

        // AD CS (P1, W7): the DC LDAPS handshake probe (stateless; the UI tests replace it with the in-memory fake).
        typeof(Core.Pki.Tls.IDomainControllerTlsProbe),

        // Track R: the engine's factory and the reads of the workstation's PowerShell policies (stateless; a window's state is in its session).
        typeof(Presentation.PowerShell.IPowerShellSessionFactory),
        typeof(Presentation.PowerShell.IPowerShellPolicySource),

        // Assign cards (docs/dev/phase3-card-assignment.md D2): the tones of the card walk (stateless; a window's state is in its walk).
        typeof(Presentation.BatchEditing.Cards.CardServices),
        typeof(ScanFeedback),
    ];

    /// <summary>
    /// Dzienniki zdarzeń (track E): the App registers the Windows reader of AdMng.EventLogs, application-wide and without
    /// touching a log in its constructor (the UI tests replace it with the in-memory fake).
    /// </summary>
    [Fact]
    public void EventLogRegistration_UsesTheWindowsReader()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var services = new ServiceCollection();
        services.AddAdMngEventLogsApp();
        using var provider = services.BuildServiceProvider();

        var connector = Assert.IsType<AdMng.EventLogs.WindowsEventLogConnector>(provider.GetRequiredService<Core.EventLogs.IEventLogConnector>());
        Assert.True(connector.IsSupported);
        Assert.Same(connector, provider.GetRequiredService<Core.EventLogs.IEventLogConnector>());
    }

    /// <summary>
    /// Korespondencja (U5): the App registers AdMng.Outlook – the signatures, the client that lists them and the U1 Outlook
    /// transport over that same client – and no constructor touches Outlook (the UI tests replace them with fakes).
    /// </summary>
    [Fact]
    public void CorrespondenceRegistration_UsesAdMngOutlook_OverOneClient()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddAdMngCorrespondenceApp();
        using var provider = services.BuildServiceProvider();

        var client = Assert.IsType<OutlookClient>(provider.GetRequiredService<IOutlookClient>());
        Assert.IsType<OutlookSignatureFiles>(provider.GetRequiredService<IOutlookSignatureSource>());
        var factory = Assert.IsType<OutlookUserMessageTransportFactory>(provider.GetRequiredService<IOutlookUserMessageTransportFactory>());
        Assert.Same(client, factory.Client);
        Assert.Single(services, d => d.ServiceType == typeof(IOutlookUserMessageTransportFactory));
        Assert.Same(factory, provider.GetRequiredService<IOutlookUserMessageTransportFactory>());
    }

    /// <summary>The Outlook of the smoke test (<see cref="OfflineOutlook"/>): not installed, never connects, no signatures.</summary>
    [Fact]
    public async Task OfflineOutlook_ReportsNotInstalled_AndHasNoSignatures()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddAdMngCorrespondenceApp();
        OfflineOutlook.Use(services);
        using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<IOutlookClient>();
        Assert.Equal(OutlookAvailability.NotInstalled, client.Availability);
        var connect = await client.ConnectAsync(TestContext.Current.CancellationToken);
        Assert.Null(connect.Session);
        Assert.Equal(OutlookFailureKind.NotInstalled, connect.Failure?.Kind);
        Assert.Equal(OfflineOutlook.NotInstalledCode, connect.Failure?.Code);
        Assert.True(connect.Failure!.StopsRun);
        var signatures = provider.GetRequiredService<IOutlookSignatureSource>();
        Assert.Empty(signatures.List());
        Assert.Null(signatures.Folder);
        var factory = Assert.IsType<OutlookUserMessageTransportFactory>(provider.GetRequiredService<IOutlookUserMessageTransportFactory>());
        Assert.Same(client, factory.Client);
    }

    [Fact]
    public Task NotificationService_ShowsAtMostFourToasts_FromAnyThread() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var notifications = context.Services.GetRequiredService<NotificationService>();

        await Task.Run(() =>
        {
            for (var i = 0; i < 6; i++)
            {
                notifications.Show(NotificationSeverity.Info, $"Komunikat {i}");
            }
        });
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal(NotificationService.MaxVisible, notifications.Toasts.Count);
        Assert.Equal("Komunikat 5", notifications.Toasts[^1].Message);
        var first = notifications.Toasts[0];
        first.DismissCommand.Execute(null);
        Assert.Equal(NotificationService.MaxVisible - 1, notifications.Toasts.Count);

        // Motion is off in the test host: a dismissed toast is gone at once and was never "leaving". Dismissing it
        // again (the close button and the timeout can meet) changes nothing.
        Assert.False(first.IsLeaving);
        Assert.DoesNotContain(first, notifications.Toasts);
        notifications.Dismiss(first);
        first.DismissCommand.Execute(null);
        Assert.Equal(NotificationService.MaxVisible - 1, notifications.Toasts.Count);
        Assert.All(notifications.Toasts, toast => Assert.False(toast.IsLeaving));
        context.AssertHealthy();
    });

    [Fact]
    public Task NotificationService_KeepsEachToastAsLongAsTheSettingsSay() => WpfTestHost.RunAsync(async () =>
    {
        // Settings renewal N2 (docs/dev/v5-settings.md): Normal 5–12 s by kind, Longer twice that, Until I close them no timer -
        // read at each toast, so a saved choice counts from the next toast on; the fifth toast still pushes out the oldest.
        await using var context = await UiTestContext.CreateAsync();
        var notifications = context.Services.GetRequiredService<NotificationService>();
        var settings = context.Services.GetRequiredService<Presentation.Settings.ISettingsStore>();

        notifications.Show(NotificationSeverity.Error, "Błąd – standardowo");
        notifications.Show(NotificationSeverity.Info, "Informacja – standardowo");
        Assert.Equal(TimeSpan.FromSeconds(12), notifications.Toasts[0].Timer?.Interval);
        Assert.Equal(TimeSpan.FromSeconds(5), notifications.Toasts[1].Timer?.Interval);

        await settings.UpdateAsync(s => s.NotificationDuration = Presentation.Settings.NotificationDurationChoice.Longer, TestContext.Current.CancellationToken);
        notifications.Show(NotificationSeverity.Warning, "Ostrzeżenie – dłużej");
        Assert.Equal(TimeSpan.FromSeconds(16), notifications.Toasts[^1].Timer?.Interval);
        Assert.Equal(TimeSpan.FromSeconds(12), notifications.Toasts[0].Timer?.Interval);

        await settings.UpdateAsync(s => s.NotificationDuration = Presentation.Settings.NotificationDurationChoice.UntilClosed, TestContext.Current.CancellationToken);
        for (var i = 1; i <= NotificationService.MaxVisible + 1; i++)
        {
            notifications.Show(NotificationSeverity.Error, $"Błąd do zamknięcia {i}");
        }

        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(NotificationService.MaxVisible, notifications.Toasts.Count);
        Assert.Equal("Błąd do zamknięcia 2", notifications.Toasts[0].Message);
        Assert.All(notifications.Toasts, toast => Assert.Null(toast.Timer));
        notifications.Toasts[0].DismissCommand.Execute(null);
        Assert.Equal(NotificationService.MaxVisible - 1, notifications.Toasts.Count);
        context.AssertHealthy();
    });
}
