using System.Windows;
using AdMng.App.Connections;
using AdMng.App.Views;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.Comparison;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.UserMessages;
using AdMng.Presentation.Views;
using AdMng.Presentation.Watchdog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AdMng.App.Services;

/// <summary>
/// WPF <see cref="IDialogService"/>. Message boxes, the saved view editor and the column chooser are shown through
/// <see cref="IWindowService"/> (view model → registered window). Property sheets, New Object, Reset Password, the
/// pickers and Find host the view models of <see cref="IDialogViewModelFactory"/>; the batch editor, the session log
/// and the settings go through <see cref="ToolWindows"/>.
/// </summary>
/// <remarks>
/// To plug in a dialog: register its window (<c>services.AddWindow&lt;TViewModel, TWindow&gt;()</c> in
/// <see cref="AppHost"/>), create the view model in the matching method below and show it with
/// <see cref="IWindowService.ShowDialog(object)"/> (modal) or <see cref="IWindowService.Show"/> (modeless).
/// Every method may be called from any thread; windows are always created on the UI thread.
/// One per connection window (scoped): message dialogs carry the connection's header ("Domena: contoso.test …"), and after
/// the window closed (<see cref="MarkClosed"/>) leftover background work of the connection can no longer show anything:
/// messages are dropped and confirmations answer "no" (logged by type only).
/// </remarks>
public sealed partial class DialogService : IDialogService, IUserMessageLauncher, IObjectComparisonLauncher
{
    private readonly IWindowService _windows;
    private readonly ILocalizer _localizer;
    private readonly WpfUiDispatcher _dispatcher;
    private readonly ConnectionNavigator? _navigator;
    private readonly ToolWindows _tools; // C2b
    private readonly ConnectionContext? _connection;
    private readonly ILogger<DialogService> _logger;
    private volatile bool _closed;

    // ---- C2a: dialog view model factory. Resolved lazily: DialogServices (inside the factory) depends on IDialogService.
    private readonly IServiceProvider _services;
    private IDialogViewModelFactory? _factory;

    /// <remarks>
    /// <c>navigator</c> and <c>connection</c> are those of the connection window (null in hosts without connection windows).
    /// </remarks>
    public DialogService(
        IWindowService windows,
        ILocalizer localizer,
        WpfUiDispatcher dispatcher,
        ToolWindows tools,
        IServiceProvider services,
        ConnectionNavigator? navigator = null,
        ConnectionContext? connection = null,
        ILogger<DialogService>? logger = null)
    {
        _windows = windows ?? throw new ArgumentNullException(nameof(windows));
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _navigator = navigator;
        _connection = connection;
        _logger = logger ?? NullLogger<DialogService>.Instance;
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _tools = tools ?? throw new ArgumentNullException(nameof(tools)); // C2b
    }

    /// <summary>The connection window closed: nothing is shown any more (see the remarks of the class).</summary>
    public bool IsClosed => _closed;

    /// <summary>The connection window closed: from now on no dialog of this connection is shown.</summary>
    public void MarkClosed() => _closed = true;

    /// <summary>
    /// The error dialog of an unhandled exception (<see cref="IAppErrorPresenter"/>): owned by this connection's window but
    /// WITHOUT the connection header - the exception may come from another window's work.
    /// </summary>
    public Task ShowApplicationErrorAsync(string title, string message) =>
        ShowMessageAsync(MessageDialogViewModel.Error(title, message, _localizer), withHeader: false);

    private IDialogViewModelFactory Factory => _factory ??= _services.GetRequiredService<IDialogViewModelFactory>();

    // ---- Message boxes ----------------------------------------------------------------------------------------

    public Task ShowInfoAsync(string title, string message) =>
        ShowMessageAsync(MessageDialogViewModel.Information(title, message, _localizer));

    public Task ShowErrorAsync(string title, string message) =>
        ShowMessageAsync(MessageDialogViewModel.Error(title, message, _localizer));

    public Task<bool> ConfirmAsync(string title, string message, bool destructive) =>
        ShowMessageAsync(MessageDialogViewModel.Confirmation(title, message, destructive, _localizer));

    /// <remarks>After <see cref="MarkClosed"/> nothing is shown and the answer is No.</remarks>
    public async Task<ConfirmAnswer> ConfirmWithAlternativeAsync(string title, string message, string alternative, bool destructive)
    {
        var dialog = MessageDialogViewModel.ConfirmationWithAlternative(title, message, alternative, destructive, _localizer);
        return ConfirmAnswerOf(await ShowMessageAsync(dialog).ConfigureAwait(true), dialog.Answer);
    }

    /// <summary>
    /// The answer of a confirmation with an alternative (<see cref="MessageDialogViewModel.ConfirmationWithAlternative"/>):
    /// No when the dialog closed without confirming (No, Enter, Esc, the title bar's close button), Alternative for its third
    /// button, otherwise Yes.
    /// </summary>
    /// <param name="confirmed">A confirming button closed the dialog (its result is true).</param>
    /// <param name="answer">Which one: the third button is <see cref="CloseAnswer.CloseAndContinue"/>.</param>
    internal static ConfirmAnswer ConfirmAnswerOf(bool confirmed, CloseAnswer answer) =>
        !confirmed ? ConfirmAnswer.No
        : answer == CloseAnswer.CloseAndContinue ? ConfirmAnswer.Alternative
        : ConfirmAnswer.Yes;

    public Task<bool> ConfirmTypedAsync(string title, string message, string expectedText) =>
        ShowMessageAsync(MessageDialogViewModel.TypedConfirmation(title, message, expectedText, _localizer));

    /// <remarks>After <see cref="MarkClosed"/> nothing is shown and the answer is "Don't close".</remarks>
    public async Task<CloseAnswer> AskCloseAsync(string title, string message, bool canContinue)
    {
        var dialog = MessageDialogViewModel.CloseQuestion(title, message, canContinue, _localizer);
        return await ShowMessageAsync(dialog).ConfigureAwait(true) ? dialog.Answer : CloseAnswer.KeepOpen;
    }

    /// <remarks>After <see cref="MarkClosed"/> nothing is shown and the answer is null.</remarks>
    public async Task<string?> AskNameAsync(NamePrompt prompt)
    {
        var dialog = MessageDialogViewModel.TextPrompt(prompt, _localizer);
        return await ShowMessageAsync(dialog).ConfigureAwait(true) ? dialog.TypedText.Trim() : null;
    }

    // ---- Dialogs of this wave ---------------------------------------------------------------------------------

    public Task<bool> ShowSavedViewEditorAsync(SavedViewEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        return OnUiThreadAsync(() => ShowModal(editor) && editor.Result is not null);
    }

    public Task<bool> ShowFilterEditorAsync(Presentation.Filters.FilterEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        return OnUiThreadAsync(() => ShowModal(editor) && editor.Result is not null);
    }

    // ---- Saved filters, README U4 (modeless, one window) ----
    public Task ShowSavedFiltersAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowSavedFilters();
        return true;
    });

    public Task<bool> ShowColumnChooserAsync(ColumnChooserViewModel chooser)
    {
        ArgumentNullException.ThrowIfNull(chooser);
        return OnUiThreadAsync(() => ShowModal(chooser) && chooser.Result.Count > 0);
    }

    public Task<bool> ShowLogonHoursAsync(LogonHoursViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        return OnUiThreadAsync(() => ShowModal(editor));
    }

    public Task<bool> ShowWatchdogCertificateTrustAsync(WatchdogCertificateTrustViewModel dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);
        return OnUiThreadAsync(() => ShowModal(dialog));
    }

    public Task ShowConnectAsync() => OnUiThreadAsync(() =>
    {
        _navigator?.ShowConnect();
        return true;
    });

    /// <summary>"Change Domain Controller" (modal). True when the session moved to another DC.</summary>
    public Task<bool> ShowChangeDomainControllerAsync() =>
        OnUiThreadAsync(() => ShowWindowModal(Factory.CreateChangeDomainController()));

    // ---- Dialogs of the next wave (property sheets, wizards, pickers) ----------------------------------------

    // ---- C2a: object dialogs (property sheets, New Object, Reset Password, pickers, Find) ----------------------
    // The windows call InitializeAsync when they are loaded and dispose their view model when they are closed.

    public async Task<string?> PickContainerAsync(IDirectorySession session, string? startDn)
    {
        ArgumentNullException.ThrowIfNull(session);
        string? result = null;
        await OnUiThreadAsync(() =>
        {
            var picker = Factory.CreateContainerPicker(session, startDn);
            result = ShowWindowModal(picker) ? picker.Result : null;
            return result is not null;
        }).ConfigureAwait(true);
        return result;
    }

    public async Task<IReadOnlyList<string>> PickObjectsAsync(IDirectorySession session, IReadOnlyList<ObjectKind> kinds, bool multiSelect)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(kinds);
        IReadOnlyList<string> result = [];
        await OnUiThreadAsync(() =>
        {
            var picker = Factory.CreateObjectPicker(session, kinds, multiSelect);
            result = ShowWindowModal(picker) ? picker.Result : [];
            return result.Count > 0;
        }).ConfigureAwait(true);
        return result;
    }

    /// <summary>
    /// One property sheet per object: a second request activates the open window. Sheets are found by their CURRENT DN
    /// (a sheet follows renames and moves of its object), not by the DN they were opened with, so the renamed object
    /// does not get a second sheet and a new object at the old DN does not reuse the stale one.
    /// </summary>
    public Task ShowPropertiesAsync(string distinguishedName)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        return OnUiThreadAsync(() =>
        {
            if (FindPropertySheet(distinguishedName) is { } open)
            {
                if (open.WindowState == WindowState.Minimized)
                {
                    open.WindowState = WindowState.Normal;
                }

                open.Activate();
                return true;
            }

            ShowWindowModeless(Factory.CreatePropertySheet(distinguishedName), singletonKey: null);
            return true;
        });
    }

    /// <summary>The open property sheet showing <paramref name="distinguishedName"/> (escaping and case ignored), or null.</summary>
    internal Window? FindPropertySheet(string distinguishedName) =>
        _windows.FindOpen(viewModel => viewModel is PropertySheetViewModel sheet && sheet.Shows(distinguishedName));

    // ---- C2b: batch editor / CSV import (modeless) ----
    public Task ShowBatchEditorAsync(BatchEditorRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OnUiThreadAsync(() =>
        {
            _tools.ShowBatchEditor(request);
            return true;
        });
    }

    public Task ShowResetPasswordAsync(IReadOnlyList<string> distinguishedNames)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        return OnUiThreadAsync(() => ShowWindowModal(Factory.CreateResetPassword(distinguishedNames)));
    }

    public async Task<string?> ShowNewObjectAsync(ObjectKind kind, string parentDn)
    {
        ArgumentNullException.ThrowIfNull(parentDn);
        string? created = null;
        await OnUiThreadAsync(() =>
        {
            var dialog = Factory.CreateNewObject(kind, parentDn);
            ShowWindowModal(dialog);

            // Set as soon as the object exists (also when not all of its settings could be applied).
            created = dialog.CreatedDn;
            return created is not null;
        }).ConfigureAwait(true);
        return created;
    }

    // ---- Copy user (docs/dev/p3-copy-user.md 7; modal) ----
    public async Task<string?> ShowCopyUserAsync(string templateDn)
    {
        ArgumentNullException.ThrowIfNull(templateDn);
        string? created = null;
        await OnUiThreadAsync(() =>
        {
            var dialog = Factory.CreateCopyUser(templateDn);
            ShowWindowModal(dialog);

            // Not the window's result: a close by the title bar has none, and the account may exist all the same.
            created = dialog.CreatedDn;
            return created is not null;
        }).ConfigureAwait(true);
        return created;
    }

    // ---- Guided operations (docs/dev/p3-wizards.md 9; modal): each window plans and executes its own change. ----
    public Task ShowSurnameChangeAsync(string distinguishedName)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModal(Factory.CreateSurnameChange(distinguishedName));
            return true;
        });
    }

    public Task ShowCopyMembershipsAsync(string sourceDn, IReadOnlyList<string>? targetDns = null)
    {
        ArgumentNullException.ThrowIfNull(sourceDn);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModal(Factory.CreateCopyMemberships(sourceDn, targetDns));
            return true;
        });
    }

    public Task ShowUpnSuffixChangeAsync(Presentation.Wizards.UpnSuffixStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModal(Factory.CreateUpnSuffixChange(start));
            return true;
        });
    }

    /// <summary>"Inactive accounts" (modal; docs/dev/p3-inactive-wizard.md 9): the window plans and executes its own change.</summary>
    public Task ShowInactiveAccountsAsync(Presentation.Wizards.InactiveAccountsStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModal(Factory.CreateInactiveAccounts(start));
            return true;
        });
    }

    /// <summary>"Delete quarantined accounts" (modal; docs/dev/p3-inactive-delete.md 8): the window plans and executes its own delete.</summary>
    public Task ShowQuarantineDeleteAsync() => OnUiThreadAsync(() =>
    {
        ShowWindowModal(Factory.CreateQuarantineDelete());
        return true;
    });

    /// <summary>"Mail addresses" (modal; docs/dev/p3-mail-addresses.md 9): the window plans and executes its own change.</summary>
    public Task ShowMailAddressesAsync(Presentation.MailAddresses.MailAddressesStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModal(Factory.CreateMailAddresses(start));
            return true;
        });
    }

    // ---- Edit in a sheet (docs/dev/p3-sheet-editor.md; modal) ----
    public Task ShowSheetEditorAsync(Presentation.Sheets.SheetStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModal(Factory.CreateSheetEditor(start));
            return true;
        });
    }

    // ---- Extract values (docs/dev/p4-extract-values.md; modeless, one per call) ----
    public Task ShowExtractValuesAsync(Presentation.Extraction.ExtractValuesStart start)
    {
        ArgumentNullException.ThrowIfNull(start);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModeless(Factory.CreateExtractValues(start), singletonKey: null);
            return true;
        });
    }

    // ---- Synchronise group members (docs/dev/p3-group-sync.md; modal: the window plans and executes its own change) ----
    public Task ShowGroupSyncAsync(string? groupDn) => OnUiThreadAsync(() =>
    {
        ShowWindowModal(Factory.CreateGroupSync(groupDn));
        return true;
    });

    // ---- Paste a list and the basket (docs/dev/p3-paste-list.md; modeless, one of each per connection window) ----
    public Task ShowPasteListAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowPasteList();
        return true;
    });

    public Task ShowBasketAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowBasket();
        return true;
    });

    public Task ShowFindAsync(string? startDn) => OnUiThreadAsync(() =>
    {
        ShowWindowModeless(Factory.CreateFind(startDn), singletonKey: null);
        return true;
    });

    // ---- C2b: session log (modeless, one window) and settings (modal) ----
    public Task ShowSessionLogAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowSessionLog();
        return true;
    });

    public Task<string?> ShowSettingsAsync(string? categoryId = null) => OnUiThreadAsync(() => _tools.ShowSettings(categoryId), closed: (string?)null);

    // ---- Helpdesk windows (docs/dev/p5-helpdesk.md; modeless, one of each per connection window) ----
    public Task ShowBitLockerSearchAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowBitLockerSearch();
        return true;
    });

    public Task ShowPasswordPoliciesAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowPasswordPolicies();
        return true;
    });

    // ---- Permission options of the selected objects (docs/dev/p5-acl.md; modeless, a window per call) ----
    public Task ShowPermissionOptionsAsync(IReadOnlyList<string> distinguishedNames)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModeless(Factory.CreatePermissionOptions(distinguishedNames), singletonKey: null);
            return true;
        });
    }

    // ---- PowerShell, track R, stage R1 (modeless; the window is one per connection window, a grid is one per Out-AdmGrid) ----
    public Task ShowPowerShellAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowPowerShell();
        return true;
    });

    // ---- Find card owner (docs/dev/phase3-card-lookup.md L1, L2; modeless, one per connection window) ----
    public Task ShowCardOwnerAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowCardOwner();
        return true;
    });

    public async Task ShowPowerShellGridAsync(Core.PowerShell.PowerShellGridTable table, Action? closed = null)
    {
        ArgumentNullException.ThrowIfNull(table);
        var shown = await OnUiThreadAsync(() =>
        {
            var window = _tools.ShowPowerShellGrid(table);
            if (closed is not null)
            {
                // The PowerShell window counts its open grids (at most ten at a time): a closed grid frees its place.
                window.Closed += (_, _) => closed();
            }

            return true;
        }).ConfigureAwait(true);
        if (!shown)
        {
            // The connection window is closing and no grid was shown: nothing holds a place.
            closed?.Invoke();
        }
    }

    // ---- Problem report, Pomoc → Zgłoś problem… (modeless, one window) ----
    public Task ShowProblemReportAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowProblemReport();
        return true;
    });

    // ---- AD Recycle Bin (modeless, one window) ----
    public Task ShowRecycleBinAsync(Guid? select = null) => OnUiThreadAsync(() =>
    {
        _tools.ShowRecycleBin(select);
        return true;
    });

    // ---- Account review, README U2 (modeless, one window) ----
    public Task ShowAccountReviewAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowAccountReview();
        return true;
    });

    // ---- Read-only reports, phase 4 (docs/dev/p4-reports.md; modeless, one of each per connection window) ----
    public Task ShowLargeGroupsAsync() => OnUiThreadAsync(() =>
    {
        _tools.ShowLargeGroups();
        return true;
    });

    public Task ShowContainerCountsAsync(string? containerDn) => OnUiThreadAsync(() =>
    {
        _tools.ShowContainerCounts(containerDn);
        return true;
    });

    public Task ShowMembershipReportAsync(Presentation.Reports.MembershipReportStart start) => OnUiThreadAsync(() =>
    {
        _tools.ShowMembershipReport(start);
        return true;
    });

    // ---- Messages to users, README U1 (modeless, one window per launch) ----

    /// <summary>
    /// <see cref="IUserMessageLauncher"/>: the message window for the accounts, with the template matching the account
    /// review check (and its N days from the remembered review parameters).
    /// </summary>
    public Task ShowComposerAsync(IReadOnlyList<string> distinguishedNames, AccountCheck? reason)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        return OnUiThreadAsync(() =>
        {
            var parameters = _services.GetRequiredService<ISettingsStore>().Current.AccountReview.Parameters;
            _windows.Show(Factory.CreateUserMessageComposer(UserMessageRequest.For(distinguishedNames, reason, parameters)));
            return true;
        });
    }

    // ---- Comparisons of objects and OUs (modeless, one window per launch) ----

    /// <summary>
    /// <see cref="IObjectComparisonLauncher"/>: "Porównaj z obiektem w innym połączeniu…" for the object - read-only, owned by
    /// this connection's main window; the other connection is chosen in the window.
    /// </summary>
    public Task CompareAsync(string distinguishedName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModeless(Factory.CreateObjectComparison(distinguishedName), singletonKey: null);
            return true;
        });
    }

    /// <summary><see cref="IObjectComparisonLauncher"/>: "Compare…" of two objects of this connection - read only.</summary>
    public Task ComparePairAsync(string distinguishedNameA, string distinguishedNameB)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedNameA);
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedNameB);
        return OnUiThreadAsync(() =>
        {
            ShowWindowModeless(Factory.CreateObjectComparisonPair(distinguishedNameA, distinguishedNameB), singletonKey: null);
            return true;
        });
    }

    /// <summary><see cref="IObjectComparisonLauncher"/>: "Compare OUs…" - read only.</summary>
    public Task CompareOusAsync(string? baseDnA) => OnUiThreadAsync(() =>
    {
        ShowWindowModeless(Factory.CreateOuComparison(baseDnA), singletonKey: null);
        return true;
    });

    // ---- Helpers ----------------------------------------------------------------------------------------------

    /// <summary>"«Feature» is not available in this version yet."</summary>
    private Task NotAvailableAsync(string featureTitleKey)
    {
        var feature = _localizer[featureTitleKey].TrimEnd('.', '…');
        return ShowInfoAsync(feature, _localizer.Format(L.Ui.NotAvailableYet, feature));
    }

    private Task<bool> ShowMessageAsync(MessageDialogViewModel dialog, bool withHeader = true) => OnUiThreadAsync(() =>
    {
        if (withHeader && HeaderIdentity() is { } identity)
        {
            // Every information, error and confirmation dialog names the domain it is about.
            dialog.ConnectionHeader = ConnectionChrome.HeaderText(identity, _localizer);
            dialog.ConnectionColor = identity.Color;
        }

        var window = _windows.CreateWindow(dialog);
        _windows.ShowDialog(window);
        return window is IDialogResultWindow { Result: true };
    });

    /// <summary>
    /// The domain a message is about: that of the window it is shown over, when that child window keeps the identity it
    /// was opened with (a batch editor of contoso.test still asks about contoso's passwords after the main window
    /// reconnected to fabrikam.test); else the connection's current identity (main window, background work).
    /// </summary>
    private ConnectionIdentity? HeaderIdentity() =>
        (_windows.GetOwner() is { } owner ? ConnectionChrome.GetIdentity(owner) : null) ?? _connection?.Identity;

    /// <summary>Shows a modal dialog for <paramref name="viewModel"/>; true when it reported a positive result.</summary>
    private bool ShowModal(object viewModel)
    {
        var window = _windows.CreateWindow(viewModel);
        var dialogResult = _windows.ShowDialog(window);
        return window is IDialogResultWindow resultWindow ? resultWindow.Result == true : dialogResult == true;
    }

    // ---- C2a: hosting window view models -------------------------------------------------------------------

    /// <summary>
    /// Shows a window view model modally (the window initializes and disposes it). True when the window reported a
    /// positive result.
    /// </summary>
    private bool ShowWindowModal(IWindowViewModel viewModel)
    {
        Window window;
        try
        {
            window = _windows.CreateWindow(viewModel);
        }
        catch
        {
            viewModel.Dispose();
            throw;
        }

        bool? dialogResult;
        try
        {
            dialogResult = _windows.ShowDialog(window);
        }
        catch
        {
            // The window could not be shown, so it never closes and never disposes the view model (disposing twice is safe).
            viewModel.Dispose();
            throw;
        }

        return window is IDialogResultWindow resultWindow ? resultWindow.Result == true : dialogResult == true;
    }

    /// <summary>Shows a window view model modelessly (the window initializes and disposes it).</summary>
    private void ShowWindowModeless(IWindowViewModel viewModel, string? singletonKey)
    {
        try
        {
            _windows.Show(viewModel, singletonKey);
        }
        catch
        {
            viewModel.Dispose();
            throw;
        }
    }

    private Task<bool> OnUiThreadAsync(Func<bool> show) => OnUiThreadAsync(show, closed: false);

    /// <summary>Shows a dialog on the UI thread; <paramref name="closed"/> is the answer when the connection window is gone.</summary>
    private Task<T> OnUiThreadAsync<T>(Func<T> show, T closed)
    {
        if (_closed)
        {
            // Leftover work of a closed connection window: no window may appear (unowned, after the window is gone).
            _logger.LogInformation("A dialog of a closed connection window was not shown.");
            return Task.FromResult(closed);
        }

        if (_dispatcher.CheckAccess())
        {
            return Task.FromResult(show());
        }

        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = _dispatcher.InvokeAsync(() =>
        {
            try
            {
                completion.SetResult(show());
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });
        return completion.Task;
    }
}
