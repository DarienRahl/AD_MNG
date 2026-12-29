using System.Collections;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Extraction;
using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.Correspondence;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.MailAddresses;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.PasteList;

/// <summary>
/// The basket of objects (docs/dev/p3-paste-list.md 6): what the connection window collected, with Remove and Clear, and
/// the hand-offs to the batch editor, the extraction window, the mail addresses window, the message composer,
/// correspondence and the clipboard. Before every hand-off the objects are read again (current names and DNs; the ones that
/// are gone leave the basket), and each target gets only the kinds it takes, with the number left out. Nothing is written:
/// writes go through the change plan of the window that was opened (rule 5).
/// </summary>
/// <remarks>Members are UI-thread members. The content is that of <see cref="BasketService"/>; memory only (rule 1).</remarks>
public sealed partial class BasketViewModel : WindowViewModelBase, IHasPageStatus
{
    /// <summary>The kinds the message composer takes.</summary>
    private const ExtractionObjectTypes MessageKinds = ExtractionObjectTypes.Users;

    /// <summary>The kinds correspondence takes.</summary>
    private const ExtractionObjectTypes CorrespondenceKinds = ExtractionObjectTypes.Users | ExtractionObjectTypes.Contacts;

    private static readonly (ExtractionObjectTypes Type, ObjectKind Kind)[] KindCounts =
    [
        (ExtractionObjectTypes.Users, ObjectKind.User),
        (ExtractionObjectTypes.Computers, ObjectKind.Computer),
        (ExtractionObjectTypes.Groups, ObjectKind.Group),
        (ExtractionObjectTypes.Contacts, ObjectKind.Contact),
    ];

    private readonly BasketService _basket;
    private readonly IUserMessageLauncher? _messages;
    private readonly ICorrespondenceLauncher? _correspondence;
    private IList? _selectedItems;

    public BasketViewModel(
        DialogServices services,
        BasketService basket,
        IUserMessageLauncher? messages = null,
        ICorrespondenceLauncher? correspondence = null)
        : base(services)
    {
        _basket = basket ?? throw new ArgumentNullException(nameof(basket));
        _messages = messages;
        _correspondence = correspondence;
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        _basket.Changed += OnBasketChanged;
        ShowItems();
        UpdateLasting();
    }

    public override string WindowTitle => Localizer[L.PasteList.Basket.Title];

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    /// <summary>The objects of the basket in the order added.</summary>
    public BulkObservableCollection<BasketRowViewModel> Items { get; } = [];

    /// <summary>"Objects in the basket: 12. Users: 8, Computers: 2, …" (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    /// <summary>The objects are being read again before a hand-off.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>The sentence of an empty basket; empty while it has objects or the window has no session.</summary>
    public string EmptyMessage =>
        Items.Count == 0 && !IsSessionEnded && Session is not null && !IsDisposed ? Localizer[L.PasteList.Basket.EmptyHint] : string.Empty;

    /// <summary>The list's selection (set by the view); call <see cref="NotifySelectionChanged"/> when it changes.</summary>
    public IList? SelectedItems
    {
        get => _selectedItems;
        set
        {
            _selectedItems = value;
            NotifySelectionChanged();
        }
    }

    /// <summary>"Send a message…" is shown only when the host has a message composer.</summary>
    public bool IsMessagingAvailable => _messages is not null;

    /// <summary>Correspondence is shown only when the host has it.</summary>
    public bool IsCorrespondenceAvailable => _correspondence is not null;

    /// <summary>The basket can be copied now (the "Copy as" button of the window).</summary>
    public bool IsCopyAvailable => CanHandOffAll();

    /// <summary>The mail addresses window can be opened: the basket has users, groups or contacts.</summary>
    public bool CanOpenMailAddresses => CanHandOff(MailAddressesStart.Recipients);

    /// <summary>Counts only: no name or DN.</summary>
    public override string ToString() => $"Basket ({Items.Count} objects)";

    public void NotifySelectionChanged() => RemoveSelectedCommand.NotifyCanExecuteChanged();

    // ---- The content ----------------------------------------------------------------------------------------------

    private bool CanRemove() => !IsBusy && !IsSessionEnded && Selection().Any();

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void RemoveSelected()
    {
        if (CanRemove())
        {
            _basket.Remove(Selection().Select(r => r.Item.Id).ToList());
        }
    }

    private bool CanClear() => !IsBusy && !IsSessionEnded && Items.Count > 0;

    [RelayCommand(CanExecute = nameof(CanClear))]
    private async Task ClearAsync()
    {
        if (!CanClear())
        {
            return;
        }

        var confirmed = await Services.Dialogs.ConfirmAsync(
            Localizer[L.PasteList.Basket.ClearTitle], Localizer.Format(L.PasteList.Basket.ClearQuestion, Items.Count), destructive: true)
            .ConfigureAwait(true);
        if (confirmed && !IsDisposed && !IsSessionEnded)
        {
            _basket.Clear();
        }
    }

    // The view's selection may still name rows that have just left the basket.
    private IEnumerable<BasketRowViewModel> Selection() =>
        _selectedItems?.OfType<BasketRowViewModel>().Where(r => _basket.Contains(r.Item.Id)) ?? [];

    // ---- Hand-offs --------------------------------------------------------------------------------------------------

    private bool CanAct() => !IsBusy && !IsSessionEnded && Session is not null;

    private bool CanHandOff(ExtractionObjectTypes kinds) => CanAct() && Items.Any(r => (r.Item.ObjectType & kinds) != 0);

    private bool CanHandOffAll() => CanHandOff(ListLookupOptions.AllTypes);

    /// <summary><em>Change many…</em>: all objects in the batch editor.</summary>
    [RelayCommand(CanExecute = nameof(CanHandOffAll))]
    private async Task EditInBatchAsync()
    {
        if (await PassAsync(ListLookupOptions.AllTypes).ConfigureAwait(true) is { } dns)
        {
            await Services.Dialogs.ShowBatchEditorAsync(new BatchEditorRequest(dns) { Title = Localizer[L.Commands.BatchEdit] })
                .ConfigureAwait(true);
        }
    }

    /// <summary><em>Extract values…</em>: all objects as the selection of the extraction window.</summary>
    [RelayCommand(CanExecute = nameof(CanHandOffAll))]
    private async Task ExtractValuesAsync()
    {
        if (await PassAsync(ListLookupOptions.AllTypes).ConfigureAwait(true) is { } dns)
        {
            await Services.Dialogs.ShowExtractValuesAsync(ExtractValuesStart.ForSelection(dns)).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Reads the objects again and gives the mail addresses window's start for the users, groups and contacts; null when
    /// there is nothing to open (the window says why).
    /// </summary>
    public async Task<MailAddressesStart?> PrepareMailAddressesAsync()
    {
        if (!CanOpenMailAddresses)
        {
            return null;
        }

        return await PassAsync(MailAddressesStart.Recipients).ConfigureAwait(true) is { } dns
            ? MailAddressesStart.ForSelection(dns)
            : null;
    }

    private bool CanShowMailAddresses() => CanOpenMailAddresses;

    /// <summary><em>Mail addresses…</em>: the users, groups and contacts.</summary>
    [RelayCommand(CanExecute = nameof(CanShowMailAddresses))]
    private async Task ShowMailAddressesAsync()
    {
        if (await PrepareMailAddressesAsync().ConfigureAwait(true) is { } start)
        {
            await Services.Dialogs.ShowMailAddressesAsync(start).ConfigureAwait(true);
        }
    }

    private bool CanSendMessage() => _messages is not null && CanHandOff(MessageKinds);

    /// <summary><em>Send a message…</em>: the users.</summary>
    [RelayCommand(CanExecute = nameof(CanSendMessage))]
    private async Task SendMessageAsync()
    {
        if (_messages is { } messages && await PassAsync(MessageKinds).ConfigureAwait(true) is { } dns)
        {
            await messages.ShowComposerAsync(dns, null).ConfigureAwait(true);
        }
    }

    private bool CanShowCorrespondence() => _correspondence is not null && CanHandOff(CorrespondenceKinds);

    /// <summary><em>Correspondence…</em>: the users and contacts.</summary>
    [RelayCommand(CanExecute = nameof(CanShowCorrespondence))]
    private async Task ShowCorrespondenceAsync()
    {
        if (_correspondence is { } correspondence && await PassAsync(CorrespondenceKinds).ConfigureAwait(true) is { } dns)
        {
            await correspondence.ShowCorrespondenceAsync(new CorrespondenceRequest(dns)).ConfigureAwait(true);
        }
    }

    private bool CanCopy(CopyFormat format) => format is CopyFormat.Name or CopyFormat.SamAccountName or CopyFormat.UserPrincipalName
        or CopyFormat.Mail or CopyFormat.DistinguishedName && CanHandOffAll();

    /// <summary>One value per object: name, logon name, UPN, e-mail or DN.</summary>
    [RelayCommand(CanExecute = nameof(CanCopy))]
    private async Task CopyAsync(CopyFormat format)
    {
        if (!CanCopy(format) || await ReadAgainAsync().ConfigureAwait(true) is not { } outcome)
        {
            return;
        }

        ReportGone(outcome.Gone);
        var values = outcome.Items.Select(i => ValueOf(i, format)).Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).ToList();
        ClipboardCopy.Values(
            Services.Clipboard,
            Services.Notifications,
            Localizer,
            values,
            outcome.Items.Count - values.Count,
            ObjectCopyFormats.Separator(format, Services.Settings.Current.MailSeparator),
            Localizer[ObjectCopyFormats.LabelKey(format)],
            isMail: format == CopyFormat.Mail);
    }

    private static string? ValueOf(BasketItem item, CopyFormat format) => format switch
    {
        CopyFormat.Name => item.Name,
        CopyFormat.SamAccountName => item.LogonName,
        CopyFormat.UserPrincipalName => item.Upn,
        CopyFormat.Mail => item.Mail,
        CopyFormat.DistinguishedName => item.DistinguishedName,
        _ => null,
    };

    /// <summary>The objects as a table with headers (tab separated, for Excel).</summary>
    [RelayCommand(CanExecute = nameof(CanHandOffAll))]
    private async Task CopyTableAsync()
    {
        if (await ReadAgainAsync().ConfigureAwait(true) is not { } outcome)
        {
            return;
        }

        ReportGone(outcome.Gone);
        if (outcome.Items.Count == 0)
        {
            // Every object is gone: a header line alone must not replace what the clipboard holds.
            return;
        }

        var schema = Session?.Schema;
        string[] headers =
        [
            Localizer.AttributeName(Attr.Name, schema), Localizer[L.Columns.Type], Localizer.AttributeName(Attr.SamAccountName, schema),
            Localizer.AttributeName(Attr.UserPrincipalName, schema), Localizer.AttributeName(Attr.Mail, schema),
            Localizer.AttributeName(Attr.Department, schema), Localizer.AttributeName(Attr.EmployeeId, schema),
            Localizer[L.PasteList.Basket.ColumnDisabled], Localizer.AttributeName(Attr.DistinguishedName, schema),
        ];
        var items = outcome.Items;
        var yes = Localizer[L.Common.Yes];
        var no = Localizer[L.Common.No];
        var kinds = items.Select(i => i.Kind).Distinct().ToDictionary(k => k, Localizer.ObjectKindName);
        var text = await Task.Run(() => ListClipboardText.Format(
            headers,
            items.Select(i => (IReadOnlyList<string>)
            [
                i.Name, kinds[i.Kind], i.LogonName ?? string.Empty, i.Upn ?? string.Empty, i.Mail ?? string.Empty,
                i.Department ?? string.Empty, i.EmployeeId ?? string.Empty, i.IsDisabled ? yes : no, i.DistinguishedName,
            ]),
            includeHeaders: true)).ConfigureAwait(true);
        if (!IsDisposed)
        {
            ClipboardCopy.Text(Services.Clipboard, Services.Notifications, text, Localizer.Format(L.Copy.CopiedRows, items.Count));
        }
    }

    /// <summary>
    /// The objects of the kinds a target takes, read again; null when nothing is to be passed on (stopped, failed, ended or
    /// none of these kinds is left). The status line says how many went, were left out and are gone.
    /// </summary>
    private async Task<IReadOnlyList<string>?> PassAsync(ExtractionObjectTypes kinds)
    {
        if (await ReadAgainAsync().ConfigureAwait(true) is not { } outcome)
        {
            return null;
        }

        var dns = outcome.Items.Where(i => (i.ObjectType & kinds) != 0).Select(i => i.DistinguishedName).ToList();
        var leftOut = outcome.Items.Count - dns.Count;
        var parts = new List<string>
        {
            dns.Count == 0 ? Localizer[L.PasteList.Basket.NothingToPass] : Localizer.Format(L.PasteList.Basket.Passed, dns.Count),
        };
        if (leftOut > 0)
        {
            parts.Add(Localizer.Format(L.PasteList.Basket.LeftOut, leftOut));
        }

        if (outcome.Gone > 0)
        {
            parts.Add(Localizer.Format(L.PasteList.Basket.Gone, outcome.Gone));
        }

        var message = string.Join(" ", parts);
        var log = new PageStatusLog(L.PasteList.Basket.Passed, dns.Count, leftOut, outcome.Gone);
        Status.Show(dns.Count == 0 || leftOut > 0 || outcome.Gone > 0 ? PageStatus.Attention(message, log) : PageStatus.Done(message, log));
        return dns.Count == 0 ? null : dns;
    }

    private void ReportGone(int gone)
    {
        if (gone > 0)
        {
            Status.Show(PageStatus.Attention(Localizer.Format(L.PasteList.Basket.Gone, gone), new PageStatusLog(L.PasteList.Basket.Gone, gone)));
        }
    }

    /// <summary>The basket read again; null when nothing may be handed on (the window says why, unless it is closing).</summary>
    private async Task<BasketRefreshOutcome?> ReadAgainAsync()
    {
        if (!CanAct())
        {
            return null;
        }

        using var reading = Status.Begin(
            Localizer[L.PasteList.Basket.Refreshing], new PageStatusLog(L.PasteList.Basket.Refreshing, Items.Count));
        var token = reading.Token;
        IsBusy = true;
        try
        {
            var outcome = await _basket.RefreshAsync(token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (IsDisposed || IsSessionEnded)
            {
                return null;
            }

            reading.Complete(null);
            return outcome;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (!IsDisposed && !IsSessionEnded && reading.IsCancelling)
            {
                reading.CompleteAttention(Localizer[L.PasteList.Basket.RefreshStopped], new PageStatusLog(L.PasteList.Basket.RefreshStopped));
            }

            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.PasteList.Basket.RefreshFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.PasteList.Basket.RefreshFailed).WithCode(code));
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    // ---- The window ------------------------------------------------------------------------------------------------

    /// <summary><em>Paste a list…</em>: the window that adds more (an open one is activated).</summary>
    [RelayCommand]
    private Task ShowPasteListAsync() => Services.Dialogs.ShowPasteListAsync();

    /// <summary>The window's Close button and Esc.</summary>
    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    // ---- State ------------------------------------------------------------------------------------------------------

    private void OnBasketChanged(object? sender, EventArgs e)
    {
        if (!IsSessionEnded)
        {
            ShowItems();
        }
    }

    private void ShowItems()
    {
        // A window of an ended session shows nothing: the basket may belong to the next connection by now.
        Items.ReplaceAll(IsSessionEnded || Session is null ? [] : _basket.Items.Select(i => new BasketRowViewModel(i, Localizer)).ToList());
        OnPropertyChanged(nameof(EmptyMessage));
        UpdateSummary();
        NotifyCommands();
    }

    private void UpdateSummary()
    {
        if (Items.Count == 0)
        {
            Summary = Localizer[L.PasteList.Basket.Empty];
        }
        else
        {
            var kinds = KindCounts
                .Select(k => (k.Kind, Count: Items.Count(r => r.Item.ObjectType == k.Type)))
                .Where(k => k.Count > 0)
                .Select(k => $"{Localizer[DisplayNames.KindPluralKey(k.Kind)]}: {k.Count}");
            Summary = $"{Localizer.Format(L.PasteList.Basket.Count, Items.Count)} {string.Join(", ", kinds)}.";
        }

        Status.SetIdle(Summary);
    }

    protected override void OnSessionEnded()
    {
        // A read that still runs says nothing any more.
        Status.Operation?.Dispose();
        ShowItems();
        UpdateLasting();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        foreach (var row in Items)
        {
            row.RefreshTexts();
        }

        OnPropertyChanged(nameof(EmptyMessage));
        UpdateSummary();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
            _basket.Changed -= OnBasketChanged;
            _selectedItems = null;
            Items.ReplaceAll([]);
        }

        base.Dispose(disposing);
    }

    private void UpdateLasting() => Status.SetLasting(
        SessionEndedStatus ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null));

    private void NotifyCommands()
    {
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        EditInBatchCommand.NotifyCanExecuteChanged();
        ExtractValuesCommand.NotifyCanExecuteChanged();
        ShowMailAddressesCommand.NotifyCanExecuteChanged();
        SendMessageCommand.NotifyCanExecuteChanged();
        ShowCorrespondenceCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        CopyTableCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanOpenMailAddresses));
        OnPropertyChanged(nameof(IsCopyAvailable));
    }

    partial void OnIsBusyChanged(bool value) => NotifyCommands();
}
