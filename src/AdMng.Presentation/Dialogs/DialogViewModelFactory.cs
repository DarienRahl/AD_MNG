using AdMng.Core.Audit;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Batch.Renaming;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Views;
using AdMng.Presentation.Watchdog;

namespace AdMng.Presentation.Dialogs;

/// <summary>
/// Creates the view models of the windows opened by <see cref="IDialogService"/>. The WPF dialog service calls the
/// method matching the request, hosts the result as described by <see cref="IWindowViewModel"/> and reads the
/// result property after the window closed.
/// </summary>
public interface IDialogViewModelFactory
{
    /// <summary>For <see cref="IDialogService.ShowPropertiesAsync"/> (modeless).</summary>
    PropertySheetViewModel CreatePropertySheet(string distinguishedName);

    /// <summary>
    /// For <see cref="IDialogService.ShowBatchEditorAsync"/> (modeless). Empty targets = CSV import;
    /// <see cref="BatchEditorRequest.Create"/> = the bulk creation wizard (docs/dev/phase3-bulk-create.md 2.6).
    /// </summary>
    BatchEditorViewModel CreateBatchEditor(BatchEditorRequest request);

    /// <summary>For <see cref="IDialogService.ShowResetPasswordAsync"/> (modal).</summary>
    ResetPasswordViewModel CreateResetPassword(IReadOnlyList<string> distinguishedNames);

    /// <summary>For <see cref="IDialogService.ShowNewObjectAsync"/> (modal); the result is <see cref="NewObjectViewModel.CreatedDn"/>.</summary>
    NewObjectViewModel CreateNewObject(ObjectKind kind, string parentDn);

    /// <summary>For <see cref="IDialogService.ShowFindAsync"/> (modeless).</summary>
    FindViewModel CreateFind(string? startDn);

    /// <summary>For <see cref="IDialogService.PickObjectsAsync"/> (modal); the result is <see cref="ObjectPickerViewModel.Result"/>.</summary>
    ObjectPickerViewModel CreateObjectPicker(IDirectorySession session, IReadOnlyList<ObjectKind> kinds, bool multiSelect);

    /// <summary>For <see cref="IDialogService.PickContainerAsync"/> (modal); the result is <see cref="ContainerPickerViewModel.Result"/>.</summary>
    ContainerPickerViewModel CreateContainerPicker(IDirectorySession session, string? startDn);

    /// <summary>For <see cref="IDialogService.ShowChangeDomainControllerAsync"/> (modal): switch the session to another DC.</summary>
    ChangeDomainControllerViewModel CreateChangeDomainController();

    /// <summary>For <see cref="IDialogService.ShowSessionLogAsync"/> (modeless).</summary>
    SessionLogViewModel CreateSessionLog();

    /// <summary>PowerShell of the changes executed in this session (Tools menu; modeless).</summary>
    PowerShellHistoryViewModel CreatePowerShellHistory();

    /// <summary>
    /// For <see cref="IDialogService.ShowProblemReportAsync"/> (modeless, one window): the value-free problem report of this
    /// connection window. Throws <see cref="InvalidOperationException"/> when the host registered no
    /// <see cref="Diagnostics.ProblemReportServices"/>.
    /// </summary>
    Diagnostics.ProblemReportViewModel CreateProblemReport();

    /// <summary>
    /// The PowerShell window of this connection window (track R, stage R1; modeless, one per launch): its own runspace, disposed with
    /// the window. Throws <see cref="InvalidOperationException"/> when the host registered no
    /// <see cref="PowerShell.PowerShellServices"/>.
    /// </summary>
    PowerShell.PowerShellWindowViewModel CreatePowerShell();

    /// <summary>
    /// <em>Find card owner</em> of this connection window (docs/dev/phase3-card-lookup.md L2; modeless, one per connection
    /// window): looks cards up on the connection's current session, with the window's tones and <em>Show in the tree</em>.
    /// </summary>
    BatchEditing.Cards.CardOwnerLookupViewModel CreateCardOwnerLookup();

    /// <summary>
    /// For <see cref="IDialogService.ShowBitLockerSearchAsync"/> (modeless): the search for a BitLocker recovery key by
    /// its ID in the current session's domain (docs/dev/p5-helpdesk.md).
    /// </summary>
    Helpdesk.BitLockerSearchViewModel CreateBitLockerSearch();

    /// <summary>
    /// For <see cref="IDialogService.ShowPasswordPoliciesAsync"/> (modeless): the domain password policy and the
    /// fine-grained ones (docs/dev/p5-helpdesk.md).
    /// </summary>
    Helpdesk.PasswordPoliciesViewModel CreatePasswordPolicies();

    /// <summary>
    /// For <see cref="IDialogService.ShowPermissionOptionsAsync"/> (modeless): ADUC's permission-based options of the
    /// objects at <paramref name="distinguishedNames"/> (docs/dev/p5-acl.md).
    /// </summary>
    Permissions.PermissionOptionsViewModel CreatePermissionOptions(IReadOnlyList<string> distinguishedNames);

    /// <summary>
    /// For <c>IDelegationDialogs.ShowDelegateControlAsync</c> (modal): the Delegate Control wizard of the OU or domain at
    /// <paramref name="containerDn"/> (docs/dev/p6-delegation.md 5 and 7).
    /// </summary>
    Delegation.DelegateControlViewModel CreateDelegateControl(string containerDn);

    /// <summary>
    /// For <c>IDelegationDialogs.ShowDelegationReviewAsync</c> (modeless, one per connection window): the delegation review,
    /// with <paramref name="containerDn"/> preset as its root (null: the domain; docs/dev/p6-delegation.md 4 and 7).
    /// </summary>
    Delegation.DelegationReviewViewModel CreateDelegationReview(string? containerDn = null);

    /// <summary>The grid of <c>Out-AdmGrid</c> (track R, stage R1; modeless, one per call) over the objects the command made into a table.</summary>
    PowerShell.PowerShellGridViewModel CreatePowerShellGrid(Core.PowerShell.PowerShellGridTable table);

    /// <summary>For <see cref="IDialogService.ShowRecycleBinAsync"/> (modeless): deleted objects of the current session's domain.</summary>
    RecycleBinViewModel CreateRecycleBin();

    /// <summary>For <see cref="IDialogService.ShowAccountReviewAsync"/> (modeless, one window): the account review (U2, U4).</summary>
    AccountReview.AccountReviewViewModel CreateAccountReview();

    /// <summary>For <see cref="IDialogService.ShowLargeGroupsAsync"/> (modeless, one window): the large groups report.</summary>
    Reports.LargeGroupsViewModel CreateLargeGroups();

    /// <summary>
    /// For <see cref="IDialogService.ShowContainerCountsAsync"/> (modeless, one window): the object counts per OU, with
    /// <paramref name="containerDn"/> preset as the container to count (null: the whole domain).
    /// </summary>
    Reports.ContainerCountsViewModel CreateContainerCounts(string? containerDn = null);

    /// <summary>
    /// For <see cref="IDialogService.ShowMembershipReportAsync"/> (modeless, one window): the membership of several users, with
    /// the users of <paramref name="start"/> listed.
    /// </summary>
    Reports.MembershipReportViewModel CreateMembershipReport(Reports.MembershipReportStart start);

    /// <summary>For <see cref="IDialogService.ShowSavedFiltersAsync"/> (modeless, one window): the saved filters (U4).</summary>
    Filters.SavedFiltersViewModel CreateSavedFilters();

    /// <summary>
    /// The message window of README U1 (modeless, one per launch), opened through <see cref="AccountReview.IUserMessageLauncher"/>.
    /// Throws <see cref="InvalidOperationException"/> when the host registered no <see cref="UserMessages.UserMessageServices"/>.
    /// </summary>
    UserMessages.UserMessageComposerViewModel CreateUserMessageComposer(UserMessages.UserMessageRequest request);

    /// <summary>
    /// For <see cref="IDialogService.ShowSettingsAsync"/> (modal), open on <paramref name="categoryId"/> (null: <em>General</em>).
    /// The settings are shared by all connection windows; every window's shell applies a changed Advanced Features setting itself.
    /// </summary>
    SettingsViewModel CreateSettings(string? categoryId = null);

    /// <summary>
    /// "Porównaj z obiektem w innym połączeniu…" (modeless, one per launch): the object of this window against the matching
    /// object of another open connection, read-only.
    /// </summary>
    Comparison.ObjectComparisonViewModel CreateObjectComparison(string distinguishedName);

    /// <summary>
    /// For <see cref="Comparison.IObjectComparisonLauncher.ComparePairAsync"/> (modeless, one per launch): two objects of
    /// this connection, read only (docs/dev/p4-compare.md 2).
    /// </summary>
    Comparison.ObjectComparisonViewModel CreateObjectComparisonPair(string distinguishedNameA, string distinguishedNameB);

    /// <summary>
    /// For <see cref="Comparison.IObjectComparisonLauncher.CompareOusAsync"/> (modeless, one per launch): the comparison of
    /// two OUs of the domain (docs/dev/p4-compare.md 3); <paramref name="baseDnA"/> presets the OU of side A.
    /// </summary>
    Comparison.OuComparisonViewModel CreateOuComparison(string? baseDnA = null);

    /// <summary>
    /// "Copy user" of the account at <paramref name="sourceDn"/> (docs/dev/p3-copy-user.md 7; modal, one per call); the DN of
    /// the created account is <see cref="CopyUser.CopyUserViewModel.CreatedDn"/>.
    /// </summary>
    CopyUser.CopyUserViewModel CreateCopyUser(string sourceDn);

    /// <summary>
    /// For <see cref="IDialogService.ShowExtractValuesAsync"/> (modeless, one per call): values from many objects
    /// (docs/dev/p4-extract-values.md).
    /// </summary>
    Extraction.ExtractValuesViewModel CreateExtractValues(Extraction.ExtractValuesStart start);

    /// <summary>For <see cref="IDialogService.ShowPasteListAsync"/> (modeless, one window): paste a list or load a file.</summary>
    PasteList.PasteListViewModel CreatePasteList();

    /// <summary>For <see cref="IDialogService.ShowBasketAsync"/> (modeless, one window): the basket of the connection window.</summary>
    PasteList.BasketViewModel CreateBasket();

    /// <summary>
    /// For <see cref="IDialogService.ShowMailAddressesAsync"/> (modal): the mail addresses of a selection, an OU or a group,
    /// and bulk work on them (docs/dev/p3-mail-addresses.md 9).
    /// </summary>
    MailAddresses.MailAddressesViewModel CreateMailAddresses(MailAddresses.MailAddressesStart start);

    /// <summary>
    /// For <see cref="IDialogService.ShowSheetEditorAsync"/> (modal): the spreadsheet editor over the selected objects
    /// (docs/dev/p3-sheet-editor.md 9).
    /// </summary>
    Sheets.SheetEditorViewModel CreateSheetEditor(Sheets.SheetStart start);

    /// <summary>
    /// For <see cref="IDialogService.ShowGroupSyncAsync"/> (modal): make the members of a group match a list or a query
    /// (docs/dev/p3-group-sync.md). <paramref name="groupDn"/>: the group to start with, null when the operator chooses it.
    /// </summary>
    GroupSync.GroupSyncViewModel CreateGroupSync(string? groupDn = null);

    /// <summary>
    /// For <see cref="IDialogService.ShowSurnameChangeAsync"/> (modal): the surname change of the user at
    /// <paramref name="distinguishedName"/> (docs/dev/p3-wizards.md 9).
    /// </summary>
    Wizards.SurnameChangeViewModel CreateSurnameChange(string distinguishedName);

    /// <summary>
    /// For <see cref="IDialogService.ShowUpnSuffixChangeAsync"/> (modal): the UPN suffix change of the accounts of a
    /// selection, a container or a group (docs/dev/p3-wizards.md 9).
    /// </summary>
    Wizards.UpnSuffixViewModel CreateUpnSuffixChange(Wizards.UpnSuffixStart start);

    /// <summary>
    /// For <see cref="IDialogService.ShowCopyMembershipsAsync"/> (modal): copying the memberships of the account at
    /// <paramref name="sourceDn"/> to <paramref name="targetDns"/> (more can be picked in the window;
    /// docs/dev/p3-wizards.md 9).
    /// </summary>
    Wizards.CopyMembershipsViewModel CreateCopyMemberships(string sourceDn, IReadOnlyList<string>? targetDns = null);

    /// <summary>"Inactive accounts…" (docs/dev/p3-inactive-wizard.md): find, disable, note and move to quarantine.</summary>
    Wizards.InactiveAccountsViewModel CreateInactiveAccounts(Wizards.InactiveAccountsStart start);

    /// <summary>
    /// "Delete quarantined accounts…" (docs/dev/p3-inactive-delete.md, modal): the second stage of the inactive accounts
    /// wizard.
    /// </summary>
    Wizards.QuarantineDeleteViewModel CreateQuarantineDelete();
}

/// <summary>Default <see cref="IDialogViewModelFactory"/> (one per connection window: it creates the window's dialogs).</summary>
/// <remarks>
/// With a <see cref="WatchdogObjectHistoryLauncher"/> the property sheets offer "Historia zmian (Watchdog)"; with the
/// <see cref="IDirectoryConnector"/> "Change domain controller" also lists what the DC locator knows (client site), and
/// the account review and the Account tab read other domain controllers. With an
/// <see cref="AccountReview.IUserMessageLauncher"/> (path U1) "Wyślij wiadomość…" is shown; with
/// <see cref="UserMessages.UserMessageServices"/> the message window and the settings tab "Wiadomości e-mail" exist. The
/// registered <see cref="Core.PrivilegedAccess.IPrivilegeGrantSource"/>s (U4b ACL delegations, U4c local rights from
/// GPOs) are handed to the "Uprawnienia" tab of every account review, which offers their sources. They are
/// application-wide and stateless: a run reads only through the session of this connection window (the scan context's
/// session). The <see cref="Filters.FilterLibrary"/> is shared by every window (saved filters are settings).
/// </remarks>
public sealed class DialogViewModelFactory(
    DialogServices services,
    BatchEngines engines,
    ViewLibrary views,
    IAuditLog auditLog,
    AuditLogExporter auditExporter,
    PowerShellHistory powerShellHistory,
    IThemeService theme,
    WatchdogObjectHistoryLauncher? historyLauncher = null,
    IDirectoryConnector? connector = null,
    AccountReview.IUserMessageLauncher? messages = null,
    UserMessages.UserMessageServices? userMessages = null,
    Filters.FilterLibrary? filters = null,
    IEnumerable<Core.PrivilegedAccess.IPrivilegeGrantSource>? grantSources = null,
    Connections.ConnectionRegistry? connections = null,
    Comparison.IObjectComparisonLauncher? comparison = null,
    EventLogs.EventLogLauncher? eventLogs = null,
    Diagnostics.ProblemReportServices? problemReport = null,
    PowerShell.PowerShellServices? powerShell = null,
    BatchEditing.Cards.CardServices? cards = null,
    IObjectLocator? locator = null,
    IAppPaths? paths = null,
    IFolderLauncher? folders = null,
    IUserCopyReader? copyReader = null,
    IUserCopyPlanner? copyPlanner = null,
    PasswordGenerator? passwords = null,
    Pki.Certificates.CertificateFeatures? certificateFeatures = null,
    Extraction.ExtractionRecipeLibrary? extractionRecipes = null,
    PasteList.BasketService? basket = null,
    Correspondence.ICorrespondenceLauncher? correspondence = null,
    INameChangePlanner? nameChange = null,
    IMembershipCopyReader? membershipReader = null,
    IMembershipCopyPlanner? membershipPlanner = null) : IDialogViewModelFactory
{
    private readonly AccountReview.DomainControllerReader _domainControllers = new(connector, services.Errors);
    private readonly Filters.FilterLibrary _filters = filters ?? new Filters.FilterLibrary(services.Settings);
    private readonly Extraction.ExtractionRecipeLibrary _extractionRecipes =
        extractionRecipes ?? new Extraction.ExtractionRecipeLibrary(services.Settings);
    private readonly Core.PrivilegedAccess.IPrivilegeGrantSource[] _grantSources = [.. grantSources ?? []];

    public PropertySheetViewModel CreatePropertySheet(string distinguishedName) =>
        new(services, engines.Planner, distinguishedName)
        {
            Csv = engines.Csv,
            Connector = connector,
            HistoryLauncher = historyLauncher,
            DomainControllers = _domainControllers,
            MessageLauncher = messages,
            ComparisonLauncher = comparison,
            EventLogLauncher = eventLogs,
        };

    public BatchEditorViewModel CreateBatchEditor(BatchEditorRequest request) => new(services, engines, request, connector, cards);

    public ResetPasswordViewModel CreateResetPassword(IReadOnlyList<string> distinguishedNames) =>
        new(services, engines.Planner, engines.Reports, distinguishedNames);

    public NewObjectViewModel CreateNewObject(ObjectKind kind, string parentDn) => new(services, engines.Templates, kind, parentDn);

    public FindViewModel CreateFind(string? startDn) => new(services, startDn, basket, comparison);

    public ObjectPickerViewModel CreateObjectPicker(IDirectorySession session, IReadOnlyList<ObjectKind> kinds, bool multiSelect) =>
        new(services, session, kinds, multiSelect);

    public ContainerPickerViewModel CreateContainerPicker(IDirectorySession session, string? startDn) =>
        new(services, CreateTree(), session, startDn);

    public ChangeDomainControllerViewModel CreateChangeDomainController() => new(services, auditLog, connector);

    public SessionLogViewModel CreateSessionLog() => new(services, auditLog, auditExporter);

    public PowerShellHistoryViewModel CreatePowerShellHistory() => new(services, powerShellHistory);

    public Diagnostics.ProblemReportViewModel CreateProblemReport() =>
        new(services, problemReport ?? throw new InvalidOperationException("The problem report services are not registered."));

    public PowerShell.PowerShellWindowViewModel CreatePowerShell() =>
        new(services, powerShell ?? throw new InvalidOperationException("The PowerShell window's services are not registered."));

    public BatchEditing.Cards.CardOwnerLookupViewModel CreateCardOwnerLookup() => new(services, cards, locator);

    public PowerShell.PowerShellGridViewModel CreatePowerShellGrid(Core.PowerShell.PowerShellGridTable table) => new(services, engines.Csv, table);

    public RecycleBinViewModel CreateRecycleBin() => new(services);

    public Helpdesk.BitLockerSearchViewModel CreateBitLockerSearch() => new(services);

    public Helpdesk.PasswordPoliciesViewModel CreatePasswordPolicies() => new(services);

    public Permissions.PermissionOptionsViewModel CreatePermissionOptions(IReadOnlyList<string> distinguishedNames) =>
        new(services, distinguishedNames);

    public Delegation.DelegateControlViewModel CreateDelegateControl(string containerDn)
    {
        var wizard = new Delegation.DelegateControlViewModel(services, engines);
        wizard.StartAt(containerDn);
        return wizard;
    }

    public Delegation.DelegationReviewViewModel CreateDelegationReview(string? containerDn = null)
    {
        var review = new Delegation.DelegationReviewViewModel(services, engines, connector);
        review.StartAt(containerDn);
        return review;
    }

    public AccountReview.AccountReviewViewModel CreateAccountReview() =>
        new(services, views, engines.Csv, _domainControllers, messages, _filters, _grantSources) { EventLogs = eventLogs };

    public Reports.LargeGroupsViewModel CreateLargeGroups() => new(services, engines.Csv, Basket, locator);

    public Reports.ContainerCountsViewModel CreateContainerCounts(string? containerDn = null)
    {
        var report = new Reports.ContainerCountsViewModel(services, engines.Csv, locator);
        report.StartAt(containerDn);
        return report;
    }

    public Reports.MembershipReportViewModel CreateMembershipReport(Reports.MembershipReportStart start) =>
        new(services, engines.Csv, Basket, start);

    public Filters.SavedFiltersViewModel CreateSavedFilters() => new(services, _filters);

    public UserMessages.UserMessageComposerViewModel CreateUserMessageComposer(UserMessages.UserMessageRequest request) =>
        new(services, userMessages ?? throw new InvalidOperationException("Messages to users are not registered."), request);

    public SettingsViewModel CreateSettings(string? categoryId = null) =>
        new(services, theme, userMessages, categoryId, paths, folders, certificateFeatures);

    public Comparison.ObjectComparisonViewModel CreateObjectComparison(string distinguishedName) =>
        new(services, engines.Csv, distinguishedName, connections);

    public Comparison.ObjectComparisonViewModel CreateObjectComparisonPair(string distinguishedNameA, string distinguishedNameB) =>
        new(services, engines.Csv, distinguishedNameA, distinguishedNameB);

    public Comparison.OuComparisonViewModel CreateOuComparison(string? baseDnA = null) => new(services, engines.Csv, comparison, baseDnA);

    public CopyUser.CopyUserViewModel CreateCopyUser(string sourceDn) =>
        new(services, engines, copyReader ?? new UserCopyReader(services.Time), copyPlanner ?? new UserCopyPlanner(engines.BulkCreate),
            passwords ?? new PasswordGenerator(), sourceDn);

    public Extraction.ExtractValuesViewModel CreateExtractValues(Extraction.ExtractValuesStart start) =>
        new(services, _extractionRecipes, views, _filters, engines.Csv, auditLog, start);

    public PasteList.PasteListViewModel CreatePasteList() => new(services, Basket);

    public PasteList.BasketViewModel CreateBasket() => new(services, Basket, messages, correspondence);

    private PasteList.BasketService Basket => basket ?? throw new InvalidOperationException("The basket is not registered.");

    public MailAddresses.MailAddressesViewModel CreateMailAddresses(MailAddresses.MailAddressesStart start) =>
        new(services, engines, connector, start);

    public Sheets.SheetEditorViewModel CreateSheetEditor(Sheets.SheetStart start) => new(services, engines, start, connector);

    public GroupSync.GroupSyncViewModel CreateGroupSync(string? groupDn = null) =>
        new(services, engines, views, _filters, Basket) { StartGroupDn = groupDn };

    public Wizards.SurnameChangeViewModel CreateSurnameChange(string distinguishedName) =>
        new(services, engines, nameChange ?? new NameChangePlanner(engines.Planner), connector, distinguishedName);

    public Wizards.UpnSuffixViewModel CreateUpnSuffixChange(Wizards.UpnSuffixStart start) => new(services, engines, connector, start);

    public Wizards.InactiveAccountsViewModel CreateInactiveAccounts(Wizards.InactiveAccountsStart start) =>
        new(services, engines, _domainControllers, start);

    public Wizards.QuarantineDeleteViewModel CreateQuarantineDelete() => new(services, engines, _domainControllers);

    public Wizards.CopyMembershipsViewModel CreateCopyMemberships(string sourceDn, IReadOnlyList<string>? targetDns = null) =>
        new(services, engines, membershipReader ?? new MembershipCopyReader(),
            membershipPlanner ?? new MembershipCopyPlanner(engines.Planner), sourceDn, targetDns ?? []);

    private NavigationTreeViewModel CreateTree() =>
        new(services.Sessions, services.Settings, services.Localizer, services.Dispatcher, services.Errors, views, services.Changes);
}
