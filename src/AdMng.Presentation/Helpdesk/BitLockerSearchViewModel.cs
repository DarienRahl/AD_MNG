using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Helpdesk;

/// <summary>
/// The window "find a BitLocker recovery key by its ID" (design note p5-helpdesk.md): the operator types the first 8
/// characters or the whole key ID, the domain is searched (no passwords) and each result shows its computer. A recovery
/// password is read only on <em>Show</em> or <em>Copy</em>, masked, dropped on a new search, when the window closes and
/// when the session ends, and never logged. Read only; the window stays on the session it was opened in.
/// </summary>
public sealed partial class BitLockerSearchViewModel : WindowViewModelBase, IHasPageStatus
{
    public BitLockerSearchViewModel(DialogServices services)
        : base(services)
    {
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        if (Session is null)
        {
            Status.SetLasting(PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false));
        }
    }

    public override string WindowTitle => Localizer[L.Helpdesk.BitLockerSearchTitle];

    public PageStatusHolder Status { get; }

    /// <summary>The key ID as typed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InputError))]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    public partial string KeyIdText { get; set; } = string.Empty;

    /// <summary>What a key ID looks like, while the typed text is not one; null for an empty or a valid input.</summary>
    public string? InputError =>
        KeyIdText.Trim().Length > 0 && !BitLockerKeyId.TryParse(KeyIdText, out _) ? Localizer[L.Helpdesk.BitLockerInvalidKeyId] : null;

    /// <summary>The keys the last search found, newest first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BitLockerKeyRowViewModel> Results { get; private set; } = [];

    /// <summary>That more keys match than are shown, or null.</summary>
    [ObservableProperty]
    public partial string? TruncatedNote { get; private set; }

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchAsync()
    {
        if (Session is not { } session || !BitLockerKeyId.TryParse(KeyIdText, out var keyId))
        {
            return;
        }

        ClearSecrets();
        Results = [];
        TruncatedNote = null;
        Status.SetIdle(null);
        using var scope = Status.Begin(
            Localizer.Format(L.Helpdesk.BitLockerSearching, ConfirmationText.Domain(session)),
            new PageStatusLog(L.Helpdesk.BitLockerSearching));
        var token = scope.Token;
        try
        {
            var found = await Task.Run(() => BitLockerReader.SearchAsync(session, keyId, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            Results =
            [
                .. found.Keys.Select(k => new BitLockerKeyRowViewModel(
                    k,
                    Localizer,
                    Services.Time.LocalTimeZone,
                    Services.Clipboard,
                    Services.Notifications,
                    ReadPasswordAsync)),
            ];
            TruncatedNote = found.Truncated ? Localizer.Format(L.Helpdesk.BitLockerTruncated, BitLockerReader.MaxSearchResults) : null;
            Status.SetIdle(Results.Count > 0
                ? Localizer.Format(L.Helpdesk.BitLockerFound, Results.Count)
                : Localizer.Format(L.Helpdesk.BitLockerNotFound, ConfirmationText.Domain(session)));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (scope.IsCancelling)
            {
                scope.CompleteAttention(Localizer[L.Helpdesk.BitLockerSearchStopped], new PageStatusLog(L.Helpdesk.BitLockerSearchStopped));
            }
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            var code = ResultCode.Of(ex);
            scope.CompleteError(
                PageStatusText.Failure(Localizer[L.Helpdesk.BitLockerSearchFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Helpdesk.BitLockerSearchFailed).WithCode(code));
        }
    }

    private bool CanSearch() => Session is not null && !IsSessionEnded && BitLockerKeyId.TryParse(KeyIdText, out _);

    /// <summary>The Close button and Esc: the same close as the title bar's (a running read is cancelled).</summary>
    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(null);

    /// <summary>The property sheet of the computer of a result.</summary>
    [RelayCommand]
    private Task OpenComputerAsync(BitLockerKeyRowViewModel? row) =>
        row is { ComputerDn.Length: > 0 } && !IsSessionEnded ? Services.Dialogs.ShowPropertiesAsync(row.ComputerDn) : Task.CompletedTask;

    protected override void OnSessionEnded()
    {
        Status.Operation?.Dispose();
        foreach (var row in Results)
        {
            row.Password.Disable();
        }

        Status.SetLasting(SessionEndedStatus);
        SearchCommand.NotifyCanExecuteChanged();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
            ClearSecrets();
        }
    }

    private void ClearSecrets()
    {
        foreach (var row in Results)
        {
            row.Password.Clear();
        }
    }

    private async Task<string?> ReadPasswordAsync(BitLockerKeyRowViewModel row, CancellationToken cancellationToken)
    {
        if (Session is not { } session)
        {
            return null;
        }

        using var scope = Status.Begin(
            Localizer[L.Helpdesk.BitLockerReadingPassword], new PageStatusLog(L.Helpdesk.BitLockerReadingPassword));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(scope.Token, cancellationToken);
        var token = cancellation.Token;
        try
        {
            var dn = row.DistinguishedName;
            var password = await Task.Run(() => BitLockerReader.ReadPasswordAsync(session, dn, token), token).ConfigureAwait(true);
            if (token.IsCancellationRequested)
            {
                return null;
            }

            row.Note = password is null ? Localizer[L.Helpdesk.BitLockerNotReadable] : null;
            return password;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (scope.IsCancelling)
            {
                scope.CompleteAttention(Localizer[L.Helpdesk.BitLockerReadStopped], new PageStatusLog(L.Helpdesk.BitLockerReadStopped));
            }

            return null;
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            var code = ResultCode.Of(ex);
            scope.CompleteError(
                PageStatusText.Failure(Localizer[L.Helpdesk.BitLockerReadFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Helpdesk.BitLockerReadFailed).WithCode(code));
            return null;
        }
    }
}
