using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.UserMessages;
using AdMng.Presentation.Views;
using AdMng.Presentation.Watchdog;

namespace AdMng.Presentation.Tests.Connections;

/// <summary>
/// The one list of services that exist once per connection window (design note docs/dev/multi-window.md 2.2/2.3). The
/// registration tests assert that each is registered Scoped - a singleton registered before <c>AddAdMngPresentation</c>
/// would win over the TryAdd and silently share, for example, one audit log between all windows - and that two scopes
/// get two instances. The UI tests link this file and add the App services.
/// </summary>
internal static class ConnectionLifetimes
{
    /// <summary>Presentation services of one connection window.</summary>
    public static IReadOnlyList<Type> PerConnection { get; } =
    [
        typeof(ISessionManager),
        typeof(IDirectoryChangeNotifier),
        typeof(IAuditLog),
        typeof(IBatchExecutor),
        typeof(IChangeCoordinator),
        typeof(ActivityCenterViewModel),
        typeof(ObjectListServices),
        typeof(Presentation.PasteList.BasketService),
        typeof(PowerShellHistory),
        typeof(DialogServices),
        typeof(Presentation.GroupPolicy.IGroupPolicyDialogs),
        typeof(Presentation.GroupPolicy.GroupPolicyServices),
        typeof(Presentation.GroupPolicy.GroupPolicyActions),
        typeof(Presentation.GroupPolicy.GroupPolicyViewModelFactory),
        typeof(Presentation.GroupPolicy.AdministrativeTemplates.PolicyDefinitionsService),
        typeof(Presentation.GroupPolicy.Search.GpoSettingsIndexService),
        typeof(Presentation.GroupPolicy.Search.IGpoSettingsIndexService),
        typeof(IDialogViewModelFactory),
        typeof(UserMessageServices),
        typeof(Presentation.Correspondence.CorrespondenceServices),
        typeof(Presentation.Correspondence.CorrespondenceViewModelFactory),
        typeof(WatchdogServices),
        typeof(WatchdogObjectHistoryLauncher),
        typeof(Presentation.Computers.ComputerViewModelFactory),
        typeof(Presentation.Computers.ComputerActions),
        typeof(Presentation.EventLogs.EventLogLauncher),
        typeof(Presentation.EventLogs.EventLogServices),
        typeof(Presentation.Diagnostics.ProblemReportServices),
        typeof(Presentation.PowerShell.PowerShellServices),
        typeof(Presentation.Readiness.ReadinessResults),
        typeof(Presentation.Readiness.IReadinessResults),
        typeof(Presentation.Readiness.ReadinessServices),
        typeof(Func<Presentation.Readiness.ReadinessDocumentViewModel>),
        typeof(Presentation.Pki.PkiServices),
        typeof(Presentation.Pki.PkiSnapshotService),
        typeof(Presentation.Pki.IPkiSnapshotService),
        typeof(Presentation.Pki.PkiViewModelFactory),
        typeof(Presentation.DnsZones.IDnsDialogs),
        typeof(Presentation.DnsZones.DnsZonesServices),
        typeof(Presentation.DnsZones.DnsViewModelFactory),
        typeof(Presentation.Dhcp.DhcpServices),
        typeof(Presentation.Dhcp.DhcpViewModelFactory),
        typeof(Presentation.Pki.Certificates.IPkiNavigator),
        typeof(Presentation.Pki.Certificates.ICertificateDialogs),
        typeof(Presentation.Pki.Certificates.CaSessionCache),
        typeof(Presentation.Pki.Certificates.CertificateLookups),
        typeof(Presentation.Pki.Certificates.CaDatabaseService),
        typeof(Presentation.Pki.Certificates.ICaDatabaseService),
        typeof(Presentation.Pki.Certificates.IssuanceSession),
        typeof(Presentation.Pki.Certificates.IIssuanceSession),
        typeof(Presentation.Pki.Certificates.CertificateInventoryService),
        typeof(Presentation.Pki.Certificates.ICertificateInventoryService),
        typeof(Presentation.Pki.Certificates.IssuanceService),
        typeof(Presentation.Pki.Certificates.IIssuanceService),
        typeof(Presentation.Pki.Certificates.CertificatesServices),
        typeof(Func<WatchdogDocumentViewModel>),
        typeof(ConnectionContext),
        typeof(Presentation.Services.IObjectLocator),
        typeof(ShellViewModel),
    ];

    /// <summary>Application-wide services: the same instance in every connection window.</summary>
    public static IReadOnlyList<Type> Shared { get; } =
    [
        typeof(ISettingsStore),
        typeof(ViewLibrary),
        typeof(Presentation.Filters.FilterLibrary),
        typeof(Presentation.Extraction.ExtractionRecipeLibrary),
        typeof(Core.GroupPolicy.Management.GroupPolicyReader),
        typeof(Core.GroupPolicy.Management.GroupPolicyPlanner),
        typeof(Core.DnsZones.Changes.DnsRecordPlanner),
        typeof(Core.Messaging.MessageRateLimiter),
        typeof(SmtpCredentialCache),
        typeof(MessageImageStore),
        typeof(Core.Messaging.Html.IPastedImageSource),
        typeof(Presentation.Correspondence.CorrespondenceTemplateLibrary),
        typeof(Presentation.Correspondence.CorrespondenceJournal),
        typeof(WatchdogConnectionService),
        typeof(ConnectionRegistry),
        typeof(Presentation.Diagnostics.DiagnosticLogBuffer),
        typeof(Core.Computers.WindowsReleaseCatalog),
        typeof(Presentation.GroupPolicy.AdministrativeTemplates.ILocalPolicyDefinitions),
        typeof(Presentation.GroupPolicy.AdministrativeTemplates.PolicyTemplatePackageLoader),
        typeof(Presentation.EventLogs.IHostNameLookup),
        typeof(Presentation.Readiness.ILocalComputerInfo),
        typeof(Presentation.Pki.IPkiHealthProbe),
        typeof(Core.Batch.Copying.IUserCopyReader),
        typeof(Core.Batch.Copying.IUserCopyPlanner),
        typeof(Core.Batch.Renaming.INameChangePlanner),
        typeof(Core.Batch.Copying.IMembershipCopyReader),
        typeof(Core.Batch.Copying.IMembershipCopyPlanner),
    ];
}
