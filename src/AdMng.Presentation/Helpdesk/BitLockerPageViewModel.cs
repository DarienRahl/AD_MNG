using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Core.Model;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Helpdesk;

/// <summary>
/// The BitLocker page of a computer (design note p5-helpdesk.md): its recovery keys (without passwords), read when the tab
/// is first shown. A recovery password is read only when the operator presses <em>Show</em> or <em>Copy</em>; it is masked,
/// dropped on refresh, when the sheet closes and when the session ends, and never logged. Read only.
/// </summary>
public sealed partial class BitLockerPageViewModel : HelpdeskPageViewModel
{
    public const string PageKey = L.Helpdesk.BitLockerPage;

    private string _dn = string.Empty;
    private OperationScope? _reading;
    private bool _activated;

    internal BitLockerPageViewModel(FieldContext context)
        : base(context, PageKey, context.Localizer[L.Helpdesk.BitLockerPage])
    {
    }

    /// <summary>The keys of the computer, newest first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BitLockerKeyRowViewModel> Keys { get; private set; } = [];

    /// <summary>That there are no keys, or this account may not see them; null otherwise.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    internal override IEnumerable<string> ReadAttributes => [];

    public override Task ActivateAsync()
    {
        if (_activated)
        {
            return Task.CompletedTask;
        }

        _activated = true;
        return ReloadAsync();
    }

    public override void Revert()
    {
    }

    internal override void Load(DirectoryObject obj)
    {
        DropSecrets();
        _dn = obj.DistinguishedName;
    }

    internal override Task LoadDetailsAsync(DirectoryObject obj, CancellationToken cancellationToken) =>
        _activated ? ReloadAsync(cancellationToken) : Task.CompletedTask;

    internal override IEnumerable<BatchOperation> GetOperations() => [];

    internal override void EndOperations()
    {
        base.EndOperations();
        DropSecrets();
    }

    internal override void DropSecrets()
    {
        foreach (var key in Keys)
        {
            key.Password.Clear();
        }
    }

    internal override void EndSession()
    {
        base.EndSession();
        foreach (var key in Keys)
        {
            key.Password.Disable();
        }
    }

    protected override bool ComputeHasChanges() => false;

    protected override bool ComputeHasErrors() => false;

    private protected override async Task ReloadAsync(CancellationToken sheetRead = default)
    {
        if (_dn.Length == 0 || !IsSessionCurrent)
        {
            return;
        }

        using var scope = BeginReading();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(scope.Token, sheetRead);
        _reading = scope;
        var token = cancellation.Token;
        DropSecrets();
        IsLoading = true;
        Error = null;
        Status.SetLasting(null);
        try
        {
            var session = Context.Session;
            var dn = _dn;
            var keys = await Task.Run(() => BitLockerReader.ListAsync(session, dn, token), token).ConfigureAwait(true);
            if (scope.IsEnded)
            {
                return;
            }

            var localizer = Context.Localizer;
            Keys =
            [
                .. keys.Select(k => new BitLockerKeyRowViewModel(
                    k,
                    localizer,
                    Context.Services.Time.LocalTimeZone,
                    Context.Services.Clipboard,
                    Context.Services.Notifications,
                    ReadPasswordAsync)),
            ];
            Note = Keys.Count == 0 ? localizer[L.Helpdesk.BitLockerEmpty] : null;
            Status.SetIdle(Keys.Count > 0 ? localizer.Format(L.Helpdesk.BitLockerCount, Keys.Count) : null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (scope.IsCancelling)
            {
                scope.Complete(ReadStopped(RefreshCommand));
            }
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            if (ReferenceEquals(_reading, scope) && !scope.IsEnded)
            {
                Error = Context.Services.Errors.Translate(ex);
                SetReadFailed(Error, ResultCode.Of(ex), RefreshCommand);
            }
        }
        finally
        {
            if (ReferenceEquals(_reading, scope))
            {
                _reading = null;
                IsLoading = false;
            }
        }
    }

    private async Task<string?> ReadPasswordAsync(BitLockerKeyRowViewModel row, CancellationToken cancellationToken)
    {
        // Never during a read of the page: the password's operation would replace it and the page would stay half read.
        if (!IsSessionCurrent || IsLoading)
        {
            return null;
        }

        var localizer = Context.Localizer;
        using var scope = Status.Begin(
            localizer[L.Helpdesk.BitLockerReadingPassword], new PageStatusLog(L.Helpdesk.BitLockerReadingPassword));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(scope.Token, cancellationToken);
        var token = cancellation.Token;
        Error = null;
        try
        {
            var session = Context.Session;
            var dn = row.DistinguishedName;
            var password = await Task.Run(() => BitLockerReader.ReadPasswordAsync(session, dn, token), token).ConfigureAwait(true);
            if (token.IsCancellationRequested)
            {
                return null;
            }

            row.Note = password is null ? localizer[L.Helpdesk.BitLockerNotReadable] : null;
            return password;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (scope.IsCancelling)
            {
                scope.CompleteAttention(localizer[L.Helpdesk.BitLockerReadStopped], new PageStatusLog(L.Helpdesk.BitLockerReadStopped));
            }

            return null;
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            var code = ResultCode.Of(ex);
            Error = Context.Services.Errors.Translate(ex);
            scope.CompleteError(
                PageStatusText.Failure(localizer[L.Helpdesk.BitLockerReadFailed], Error, null, code),
                new PageStatusLog(L.Helpdesk.BitLockerReadFailed).WithCode(code));
            return null;
        }
    }
}
