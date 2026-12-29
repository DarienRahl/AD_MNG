using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Services;

/// <summary>
/// Opens dialogs and secondary windows. Implemented by the WPF app; every method is asynchronous so the
/// implementation may use modal windows, Fluent content dialogs or modeless windows as appropriate.
/// All texts passed in are already localized.
/// </summary>
public interface IDialogService
{
    Task ShowInfoAsync(string title, string message);

    Task ShowErrorAsync(string title, string message);

    /// <summary>Yes/No confirmation. <paramref name="destructive"/> styles the confirm button as dangerous.</summary>
    Task<bool> ConfirmAsync(string title, string message, bool destructive);

    /// <summary>
    /// Yes/No confirmation with a third, labelled answer between them (<paramref name="alternative"/>, e.g. "Export the list
    /// first"). <paramref name="destructive"/> as in <see cref="ConfirmAsync"/>: Yes is styled as dangerous, and Enter and Esc
    /// decline. A dialog that cannot be shown answers <see cref="ConfirmAnswer.No"/>.
    /// </summary>
    Task<ConfirmAnswer> ConfirmWithAlternativeAsync(string title, string message, string alternative, bool destructive);

    /// <summary>
    /// Confirmation that requires the operator to type <paramref name="expectedText"/> (e.g. the number of objects)
    /// before the confirm button is enabled. Used for large or risky operations.
    /// </summary>
    Task<bool> ConfirmTypedAsync(string title, string message, string expectedText);

    /// <summary>
    /// The close question of a window that works (<see cref="Feedback.RunningWork"/>; the owner's decision D-A): labelled
    /// buttons - "Stop and close", "Close and continue in the background" when <paramref name="canContinue"/>, and "Don't close",
    /// which is also Enter and Esc. A dialog that cannot be shown (its connection window closed) answers
    /// <see cref="CloseAnswer.KeepOpen"/>.
    /// </summary>
    Task<CloseAnswer> AskCloseAsync(string title, string message, bool canContinue);

    /// <summary>ADUC-style container browser. Returns the chosen container DN or null when cancelled.</summary>
    Task<string?> PickContainerAsync(IDirectorySession session, string? startDn);

    /// <summary>
    /// "Select Users, Computers, or Groups" dialog. Returns the chosen DNs (empty when cancelled).
    /// </summary>
    Task<IReadOnlyList<string>> PickObjectsAsync(IDirectorySession session, IReadOnlyList<ObjectKind> kinds, bool multiSelect);

    /// <summary>Opens the (modeless) property sheet of an object. Completes when the window is shown.</summary>
    Task ShowPropertiesAsync(string distinguishedName);

    /// <summary>Opens the batch editor for the given targets, optionally pre-filled and positioned on the preview step.</summary>
    Task ShowBatchEditorAsync(BatchEditorRequest request);

    Task ShowResetPasswordAsync(IReadOnlyList<string> distinguishedNames);

    /// <summary>Opens the "New object" wizard. Returns the DN of the created object, or null when cancelled.</summary>
    Task<string?> ShowNewObjectAsync(ObjectKind kind, string parentDn);

    /// <summary>
    /// "Copy user" (modal; docs/dev/p3-copy-user.md): a new account like <paramref name="templateDn"/>. Returns the DN of the
    /// created account - also when the window was closed by its title bar - or null when none was created (or its creation was
    /// undone).
    /// </summary>
    Task<string?> ShowCopyUserAsync(string templateDn);

    /// <summary>
    /// "Surname change" (modal; docs/dev/p3-wizards.md 3, 9): the window reads the user or inetOrgPerson at
    /// <paramref name="distinguishedName"/> itself and writes through its change plan. Completes when the window closed; the
    /// lists follow the change notification of what was written.
    /// </summary>
    Task ShowSurnameChangeAsync(string distinguishedName);

    /// <summary>
    /// "Copy memberships" (modal; docs/dev/p3-wizards.md 5, 9): adds other accounts to the groups of the user, inetOrgPerson
    /// or computer at <paramref name="sourceDn"/>; the window writes through its change plan. Completes when the window
    /// closed.
    /// </summary>
    /// <param name="sourceDn">The account whose groups are copied.</param>
    /// <param name="targetDns">
    /// The accounts the window starts with (e.g. the other object of a comparison); null or empty: the operator chooses
    /// them in the window, which can add more in either case.
    /// </param>
    Task ShowCopyMembershipsAsync(string sourceDn, IReadOnlyList<string>? targetDns = null);

    /// <summary>
    /// "UPN suffix change" (modal; docs/dev/p3-wizards.md 4, 9): the logon name suffix of the users and inetOrgPerson of
    /// <paramref name="start"/> (a selection, a container or a group); the window reads them itself and writes through its
    /// change plan. Completes when the window closed.
    /// </summary>
    Task ShowUpnSuffixChangeAsync(Wizards.UpnSuffixStart start);

    /// <summary>
    /// "Inactive accounts" (modal; docs/dev/p3-inactive-wizard.md 9): find the inactive users and computers of the domain or
    /// of the container of <paramref name="start"/>, then disable, note and move them through a change plan in the window.
    /// Completes when the window closed; the lists follow the change notification of what was written.
    /// </summary>
    Task ShowInactiveAccountsAsync(Wizards.InactiveAccountsStart start);

    /// <summary>
    /// "Delete quarantined accounts" (modal; docs/dev/p3-inactive-delete.md 8): the accounts of the quarantine OU whose note
    /// is old enough, deleted through a change plan in the window. Completes when the window closed; the lists follow the
    /// change notification of what was deleted.
    /// </summary>
    Task ShowQuarantineDeleteAsync();

    /// <summary>
    /// "Extract values" (modeless, one window per call; docs/dev/p4-extract-values.md): values from many objects, with the
    /// source of <paramref name="start"/> preset.
    /// </summary>
    Task ShowExtractValuesAsync(Extraction.ExtractValuesStart start);

    /// <summary>
    /// "Mail addresses" (modal; docs/dev/p3-mail-addresses.md): the addresses of the recipients of
    /// <paramref name="start"/> and one change of them through a change plan. Completes when the window closed; the lists
    /// follow the change notification of what was written.
    /// </summary>
    Task ShowMailAddressesAsync(MailAddresses.MailAddressesStart start);

    /// <summary>
    /// The spreadsheet editor over the selected objects (modal): their attributes edited like a sheet, written through the
    /// change plan of the window (docs/dev/p3-sheet-editor.md 10).
    /// </summary>
    Task ShowSheetEditorAsync(Sheets.SheetStart start);

    /// <summary>
    /// "Synchronise group members" (modal; docs/dev/p3-group-sync.md): the difference between the members of a group and a
    /// list or a query, executed as a change plan in the window. <paramref name="groupDn"/>: the group to start with, null
    /// when the operator chooses it in the window. Completes when the window closed; the lists follow the change notification
    /// of what was written.
    /// </summary>
    Task ShowGroupSyncAsync(string? groupDn);

    /// <summary>
    /// "Tools → Paste a list…" (docs/dev/p3-paste-list.md): the window that looks a pasted list or a file up and adds what
    /// was found to the basket (modeless, one per connection window; an open one is activated).
    /// </summary>
    Task ShowPasteListAsync();

    /// <summary>
    /// "Tools → Basket…" (docs/dev/p3-paste-list.md 6): the basket of this connection window (modeless, one per connection
    /// window; an open one is activated).
    /// </summary>
    Task ShowBasketAsync();

    /// <summary>Opens the Find dialog (modeless) starting in <paramref name="startDn"/> (null = entire domain).</summary>
    Task ShowFindAsync(string? startDn);

    Task ShowSessionLogAsync();

    /// <summary>
    /// "Tools → PowerShell…" (track R, stage R1): the PowerShell window of this connection window - its own runspace, disposed with
    /// the window (modeless, one per connection window; an open one is activated).
    /// </summary>
    Task ShowPowerShellAsync();

    /// <summary>
    /// "Tools → Find card owner…" (design note docs/dev/phase3-card-lookup.md L1, L2): the card owner lookup of this connection
    /// window (modeless, one per connection window; an open one is activated).
    /// </summary>
    Task ShowCardOwnerAsync();

    /// <summary>
    /// "Tools → Find BitLocker recovery key…" (design note docs/dev/p5-helpdesk.md): the search of the domain by key ID
    /// (modeless, one per connection window; an open one is activated).
    /// </summary>
    Task ShowBitLockerSearchAsync();

    /// <summary>
    /// "Tools → Password policies…" (design note docs/dev/p5-helpdesk.md): the domain policy and the fine-grained
    /// policies of the connected domain (modeless, one per connection window; an open one is activated).
    /// </summary>
    Task ShowPasswordPoliciesAsync();

    /// <summary>
    /// The permission options of several objects (docs/dev/p5-acl.md; modeless, a window per call): their state is read
    /// and counted, one choice per option, and Apply changes them through the change plan - with the preview of the batch
    /// editor for more than one object.
    /// </summary>
    Task ShowPermissionOptionsAsync(IReadOnlyList<string> distinguishedNames);

    /// <summary>
    /// The grid of <c>Out-AdmGrid</c> (track R, stage R1): the objects of a pipeline as rows that can be sorted, filtered, copied,
    /// exported and opened in the program (modeless, a new window for every call, like <c>Out-GridView</c>).
    /// </summary>
    /// <param name="table">The rows.</param>
    /// <param name="closed">
    /// Called once when the grid window has closed (by the operator, or with its connection window) - or at once when no window was
    /// shown because the connection window is closing. The PowerShell window counts its open grids with it (at most ten at a time).
    /// </param>
    Task ShowPowerShellGridAsync(Core.PowerShell.PowerShellGridTable table, Action? closed = null);

    /// <summary>
    /// "Pomoc → Zgłoś problem…": the value-free problem report of this connection window (modeless, one per connection
    /// window; an open one is activated).
    /// </summary>
    Task ShowProblemReportAsync();

    /// <summary>
    /// Opens the AD Recycle Bin window (modeless, one per application; an open one is activated). With
    /// <paramref name="select"/> the deleted object with that objectGUID is selected once the list is loaded (the
    /// Watchdog tab opens a deleted object this way).
    /// </summary>
    Task ShowRecycleBinAsync(Guid? select = null);

    /// <summary>Opens the account review window (modeless, one per application; an open one is activated).</summary>
    Task ShowAccountReviewAsync();

    /// <summary>
    /// "Tools → Large groups…" (docs/dev/p4-reports.md): the groups of the domain or of a container by their number of
    /// direct members (modeless, one per connection window; an open one is activated).
    /// </summary>
    Task ShowLargeGroupsAsync();

    /// <summary>
    /// "Object counts…" (docs/dev/p4-reports.md): users, computers, groups and contacts per OU and container (modeless,
    /// one per connection window; an open one is activated). <paramref name="containerDn"/>: the container to count (its
    /// context menu), preset in the window; null keeps the window's choice (the whole domain for a new one). Nothing is
    /// read until the operator asks for it.
    /// </summary>
    Task ShowContainerCountsAsync(string? containerDn);

    /// <summary>
    /// "Membership of several users…" (docs/dev/p4-reports.md): every group of up to 200 users, as a matrix and a list with
    /// the path (modeless, one per connection window; an open one is activated). The users of <paramref name="start"/> are
    /// listed in the window, also in an open one. Nothing is read until the operator asks for it.
    /// </summary>
    Task ShowMembershipReportAsync(Reports.MembershipReportStart start);

    /// <summary>
    /// The settings (modal), open on <paramref name="categoryId"/> (null: <em>General</em>; docs/dev/v5-settings.md D8). Returns the
    /// palette command a link card of the window asked for (<c>tools.savedFilters</c>, D12) - the connection window runs it when
    /// it can - or null.
    /// </summary>
    Task<string?> ShowSettingsAsync(string? categoryId = null);

    /// <summary>Shows the connection window (used after Disconnect).</summary>
    Task ShowConnectAsync();

    /// <summary>
    /// "Change domain controller" (modal): switches the session to another DC of the domain. True when the session
    /// was switched.
    /// </summary>
    Task<bool> ShowChangeDomainControllerAsync();

    /// <summary>
    /// Asks for one line of text, e.g. the name of a folder of saved queries (modal). Returns the text, trimmed, or null when
    /// cancelled. OK is offered only for a text that is not empty and that <see cref="NamePrompt.Validate"/> accepts.
    /// </summary>
    Task<string?> AskNameAsync(NamePrompt prompt);

    /// <summary>Shows the saved view editor. Returns true when the operator saved.</summary>
    Task<bool> ShowSavedViewEditorAsync(SavedViewEditorViewModel editor);

    /// <summary>Shows the filter builder (modal, README U4). Returns true when the operator saved.</summary>
    Task<bool> ShowFilterEditorAsync(Filters.FilterEditorViewModel editor);

    /// <summary>Opens "Zapisane filtry" (modeless, one per application; an open one is activated).</summary>
    Task ShowSavedFiltersAsync();

    /// <summary>Shows the column chooser of a list. Returns true when the operator applied the selection.</summary>
    Task<bool> ShowColumnChooserAsync(ColumnChooserViewModel chooser);

    /// <summary>Shows the Logon Hours dialog (modal). Returns true when the operator pressed OK.</summary>
    Task<bool> ShowLogonHoursAsync(Dialogs.LogonHoursViewModel editor);

    /// <summary>
    /// "Potwierdź certyfikat usługi Watchdog" (modal, stage B design 18 item 1). Returns true only when the operator chose
    /// "Ufam temu certyfikatowi".
    /// </summary>
    Task<bool> ShowWatchdogCertificateTrustAsync(Watchdog.WatchdogCertificateTrustViewModel dialog);
}

/// <summary>The answer to the close question of a window that works (<see cref="IDialogService.AskCloseAsync"/>).</summary>
public enum CloseAnswer
{
    /// <summary>"Don't close": the window stays and what runs goes on.</summary>
    KeepOpen,

    /// <summary>"Stop and close": what runs is stopped (the object in progress is finished) and the window closes once it ended.</summary>
    StopAndClose,

    /// <summary>"Close and continue in the background": the window closes at once and the execution goes on to its end.</summary>
    CloseAndContinue,
}

/// <summary>The answer to <see cref="IDialogService.ConfirmWithAlternativeAsync"/>.</summary>
public enum ConfirmAnswer
{
    /// <summary>"No" (also Esc, Enter of a destructive question, and a dialog that could not be shown).</summary>
    No,

    /// <summary>"Yes".</summary>
    Yes,

    /// <summary>The third, labelled answer.</summary>
    Alternative,
}

/// <summary>A question for one line of text (<see cref="IDialogService.AskNameAsync"/>).</summary>
/// <param name="Title">The dialog's title (localized).</param>
/// <param name="Label">The label of the text box (localized).</param>
/// <param name="Text">The text the box starts with.</param>
/// <param name="Validate">The localized reason why a (trimmed) text cannot be used, or null; null = any text that is not empty.</param>
public sealed record NamePrompt(string Title, string Label, string Text = "", Func<string, string?>? Validate = null);

/// <summary>What the batch editor should open with.</summary>
/// <param name="TargetDns">Objects the operations apply to.</param>
public sealed record BatchEditorRequest(IReadOnlyList<string> TargetDns)
{
    /// <summary>Operations to pre-fill (e.g. a simple action on more objects than the confirmation threshold).</summary>
    public IReadOnlyList<BatchOperation> Operations { get; init; } = [];

    /// <summary>Plan immediately and open on the preview step (only meaningful with <see cref="Operations"/>).</summary>
    public bool OpenPreview { get; init; }

    /// <summary>Localized title of the change ("Disable 120 accounts").</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// Opens the batch editor in create mode – the bulk creation wizard <em>Zakładanie wielu kont</em>
    /// (docs/dev/phase3-bulk-create.md 2.6); <see cref="TargetDns"/> and <see cref="Operations"/> are ignored then.
    /// </summary>
    public BulkCreateRequest? Create { get; init; }

    /// <summary>
    /// Opens the batch editor in Cards mode – <em>Assign cards…</em>, the card walk of docs/dev/phase3-card-assignment.md (D2)
    /// as its first step; <see cref="TargetDns"/> and <see cref="Operations"/> are ignored then (the people are the request's).
    /// </summary>
    public BatchEditing.Cards.CardAssignmentRequest? Cards { get; init; }
}

/// <summary>What the bulk creation wizard opens with (docs/dev/phase3-bulk-create.md 2.6).</summary>
/// <param name="Kind">The kind of the created objects (user, contact, group or computer).</param>
/// <param name="ParentDn">The pre-filled target container; null = chosen in the wizard.</param>
public sealed record BulkCreateRequest(ObjectKind Kind, string? ParentDn)
{
    /// <summary>The kind only – never the container's DN.</summary>
    public override string ToString() => $"Bulk create {Kind} (container={(ParentDn is not null)})";
}
