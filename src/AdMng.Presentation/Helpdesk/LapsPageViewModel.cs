using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Core.Model;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Helpdesk;

/// <summary>
/// One LAPS of a computer on the LAPS page: its expiry, and the password on demand. The password is only in
/// <see cref="Password"/>.
/// </summary>
public sealed partial class LapsEntryViewModel : ObservableObject
{
    internal LapsEntryViewModel(LapsSource source, string title, SecretValueViewModel password)
    {
        Source = source;
        Title = title;
        Password = password;
    }

    public LapsSource Source { get; }

    /// <summary>"Windows LAPS" or "Microsoft LAPS (legacy)".</summary>
    public string Title { get; }

    /// <summary>"Expires: …", "Expired: …" or that no expiry is stored.</summary>
    [ObservableProperty]
    public partial string ExpirationText { get; internal set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsExpired { get; internal set; }

    /// <summary>The managed local account, after a read that found a password that names it.</summary>
    [ObservableProperty]
    public partial string? Account { get; internal set; }

    /// <summary>"Set on: …", after a read that found the time.</summary>
    [ObservableProperty]
    public partial string? UpdatedText { get; internal set; }

    /// <summary>Why there is no password (encrypted, not readable, not stored…), after a read that found none.</summary>
    [ObservableProperty]
    public partial string? Note { get; internal set; }

    public SecretValueViewModel Password { get; }

    /// <summary>The source only.</summary>
    public override string ToString() => $"LapsEntryViewModel {{ Source = {Source} }}";
}

/// <summary>
/// The LAPS page of a computer (design note p5-helpdesk.md). The expiry times are read when the tab is first shown; a
/// password only when the operator presses <em>Show</em> or <em>Copy</em>. <em>Expire now</em> is the one write, through
/// the change pipeline after a confirmation (rule 5). Passwords are masked, dropped on refresh, when the sheet closes and
/// when the session ends, and never logged.
/// </summary>
public sealed partial class LapsPageViewModel : HelpdeskPageViewModel
{
    public const string PageKey = L.Helpdesk.LapsPage;

    private readonly LapsReader _reader;
    private string _dn = string.Empty;
    private string _name = string.Empty;
    private LapsStatus? _status;
    private OperationScope? _reading;
    private bool _activated;

    internal LapsPageViewModel(FieldContext context, ILapsPasswordDecryptor? decryptor = null)
        : base(context, PageKey, context.Localizer[L.Helpdesk.LapsPage])
    {
        _reader = new LapsReader(decryptor);
    }

    /// <summary>One entry per LAPS the schema has (Windows LAPS first).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<LapsEntryViewModel> Entries { get; private set; } = [];

    /// <summary>That the schema has no LAPS, or null.</summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    /// <summary>Why <em>Expire now</em> is off (no expiry stored, no permission), or null.</summary>
    [ObservableProperty]
    public partial string? ExpireUnavailableReason { get; private set; }

    /// <summary>Which LAPS <em>Expire now</em> leaves out because this account may not change its expiry time, or null.</summary>
    [ObservableProperty]
    public partial string? ExpireLeftOutNote { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExpireNowCommand))]
    public partial bool IsExpiring { get; private set; }

    /// <summary>When the computer changes the password after <em>Expire now</em>.</summary>
    public string ExpireExplanation => Context.Localizer[L.Helpdesk.LapsExpireExplanation];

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
        _name = obj.Name;
        UpdateExpireState();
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
        foreach (var entry in Entries)
        {
            entry.Password.Clear();
        }
    }

    internal override void EndSession()
    {
        base.EndSession();
        foreach (var entry in Entries)
        {
            entry.Password.Disable();
        }

        UpdateExpireState();
    }

    protected override bool ComputeHasChanges() => false;

    protected override bool ComputeHasErrors() => false;

    /// <summary>
    /// "Expire now": writes the current time to the expiry attributes the computer has and this account may write, after a
    /// confirmation that names any left out, through <see cref="IChangeCoordinator.ApplyAsync"/>. The computer changes the
    /// password at its next policy processing.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExpireNow))]
    private async Task ExpireNowAsync()
    {
        if (_status is not { } status || !CanExpireNow())
        {
            return;
        }

        var localizer = Context.Localizer;
        var title = localizer[L.Helpdesk.LapsExpireTitle];
        var message = localizer.Format(L.Helpdesk.LapsExpireConfirm, _name, ConfirmationText.Domain(Context.Session));

        // What the question says is what is written, whatever is read again while it is open.
        var writable = WritableExpiry(status);
        if (LeftOutNote(status, writable) is { } leftOut)
        {
            message += Environment.NewLine + Environment.NewLine + leftOut;
        }

        IsExpiring = true;
        try
        {
            if (!await Context.Services.Dialogs.ConfirmAsync(title, message, destructive: true).ConfigureAwait(true))
            {
                return;
            }

            // The coordinator writes in the current session: never as the identity of another one.
            if (!IsSessionCurrent)
            {
                Context.Services.Notifications.Show(NotificationSeverity.Warning, localizer[L.WindowSession.Ended]);
                return;
            }

            var operations = LapsExpiry.ExpireNow(status, Context.Services.Time.GetUtcNow(), writable.Contains);
            var outcome = await Context.Services.Coordinator
                .ApplyAsync(new ChangeRequest([_dn], operations, title))
                .ConfigureAwait(true);
            if (outcome is ChangeOutcome.Executed or ChangeOutcome.PartiallyFailed or ChangeOutcome.Failed)
            {
                await ReloadAsync().ConfigureAwait(true);
            }
        }
        finally
        {
            IsExpiring = false;
        }
    }

    private bool CanExpireNow() =>
        !IsExpiring && !IsLoading && IsSessionCurrent && _status is { } status && WritableExpiry(status).Count > 0;

    /// <summary>The expiry attributes the computer has and this account may write: the ones <em>Expire now</em> writes.</summary>
    private List<string> WritableExpiry(LapsStatus status) =>
        [.. LapsExpiry.Attributes(status).Where(a => Context.ReadOnlyReason(a) is null)];

    /// <summary>Which LAPS keeps its expiry time when only <paramref name="writable"/> are written; null when none or all do.</summary>
    private string? LeftOutNote(LapsStatus status, IReadOnlyList<string> writable)
    {
        if (writable.Count == 0)
        {
            return null;
        }

        var localizer = Context.Localizer;
        var leftOut = LapsExpiry.Attributes(status)
            .Except(writable)
            .Select(a => localizer[a == LapsAttributes.WindowsExpiration ? L.Helpdesk.LapsSourceWindows : L.Helpdesk.LapsSourceLegacy])
            .ToList();
        return leftOut.Count == 0 ? null : localizer.Format(L.Helpdesk.LapsExpireLeftOut, string.Join(", ", leftOut));
    }

    private void UpdateExpireState()
    {
        ExpireUnavailableReason = null;
        ExpireLeftOutNote = null;
        if (_status is { InSchema: true } status)
        {
            var attributes = LapsExpiry.Attributes(status);
            var writable = WritableExpiry(status);
            if (attributes.Count == 0)
            {
                ExpireUnavailableReason = Context.Localizer[L.Helpdesk.LapsExpireNoExpiry];
            }
            else if (writable.Count == 0)
            {
                ExpireUnavailableReason = Context.ReadOnlyReason(attributes[0]);
            }

            ExpireLeftOutNote = LeftOutNote(status, writable);
        }

        ExpireNowCommand.NotifyCanExecuteChanged();
    }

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
        ExpireNowCommand.NotifyCanExecuteChanged();
        Error = null;
        Status.SetLasting(null);
        try
        {
            var session = Context.Session;
            var dn = _dn;
            var status = await Task.Run(() => _reader.ReadStatusAsync(session, dn, token), token).ConfigureAwait(true);
            if (scope.IsEnded)
            {
                return;
            }

            _status = status;
            Entries = CreateEntries(status);
            Note = status.InSchema ? null : Context.Localizer[L.Helpdesk.LapsNotInSchema];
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
                UpdateExpireState();
            }
        }
    }

    private List<LapsEntryViewModel> CreateEntries(LapsStatus status)
    {
        var entries = new List<LapsEntryViewModel>(2);
        if (status.WindowsInSchema)
        {
            entries.Add(CreateEntry(LapsSource.WindowsLaps, status.WindowsExpiration));
        }

        if (status.LegacyInSchema)
        {
            entries.Add(CreateEntry(LapsSource.LegacyLaps, status.LegacyExpiration));
        }

        return entries;
    }

    private LapsEntryViewModel CreateEntry(LapsSource source, DateTimeOffset? expiration)
    {
        var localizer = Context.Localizer;
        var secret = new SecretValueViewModel(
            token => ReadPasswordAsync(source, token),
            value => ClipboardCopy.Secret(
                Context.Services.Clipboard, Context.Services.Notifications, value, localizer[L.Helpdesk.LapsPasswordCopied]));
        var entry = new LapsEntryViewModel(
            source, localizer[source == LapsSource.WindowsLaps ? L.Helpdesk.LapsSourceWindows : L.Helpdesk.LapsSourceLegacy], secret);
        ShowExpiration(entry, expiration);
        return entry;
    }

    private void ShowExpiration(LapsEntryViewModel entry, DateTimeOffset? expiration)
    {
        var localizer = Context.Localizer;
        var now = Context.Services.Time.GetUtcNow();
        entry.IsExpired = expiration <= now;
        entry.ExpirationText = expiration is { } time
            ? localizer.Format(
                entry.IsExpired ? L.Helpdesk.LapsExpired : L.Helpdesk.LapsExpires,
                HelpdeskText.Moment(localizer, time, Context.Services.Time.LocalTimeZone))
            : localizer[L.Helpdesk.LapsNoExpiry];
    }

    /// <summary>
    /// Reads the passwords and says on every entry what there is; returns the password of <paramref name="source"/>, or
    /// null. The value is kept only by the caller.
    /// </summary>
    private async Task<string?> ReadPasswordAsync(LapsSource source, CancellationToken cancellationToken)
    {
        // Never during a read of the page: the password's operation would replace it and the page would stay half read.
        if (!IsSessionCurrent || IsLoading)
        {
            return null;
        }

        var localizer = Context.Localizer;
        using var scope = Status.Begin(
            localizer.Format(L.Helpdesk.LapsReadingPassword, _name), new PageStatusLog(L.Helpdesk.LapsReadingPassword));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(scope.Token, cancellationToken);
        var token = cancellation.Token;
        Error = null;
        try
        {
            var session = Context.Session;
            var dn = _dn;
            var result = await Task.Run(() => _reader.ReadPasswordAsync(session, dn, token), token).ConfigureAwait(true);
            if (token.IsCancellationRequested)
            {
                return null;
            }

            foreach (var entry in Entries)
            {
                if (result.Entry(entry.Source) is { } read)
                {
                    Describe(entry, read);
                }
            }

            return result.Entry(source)?.Secret?.Password;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (scope.IsCancelling)
            {
                scope.CompleteAttention(localizer[L.Helpdesk.LapsReadStopped], new PageStatusLog(L.Helpdesk.LapsReadStopped));
            }

            return null;
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            var code = ResultCode.Of(ex);
            Error = Context.Services.Errors.Translate(ex);
            scope.CompleteError(
                PageStatusText.Failure(localizer[L.Helpdesk.LapsReadFailed], Error, null, code),
                new PageStatusLog(L.Helpdesk.LapsReadFailed).WithCode(code));
            return null;
        }
    }

    private void Describe(LapsEntryViewModel entry, LapsEntry read)
    {
        var localizer = Context.Localizer;
        ShowExpiration(entry, read.Expiration);
        entry.Account = read.Secret?.Account;
        entry.UpdatedText = read.UpdateTime is { } updated
            ? localizer.Format(L.Helpdesk.LapsUpdated, HelpdeskText.Moment(localizer, updated, Context.Services.Time.LocalTimeZone))
            : null;
        entry.Note = read.Outcome switch
        {
            LapsOutcome.Password => null,
            LapsOutcome.Encrypted => localizer[read.DecryptionFailed ? L.Helpdesk.LapsEncryptedFailed : L.Helpdesk.LapsEncrypted],
            LapsOutcome.NotReadable => localizer[L.Helpdesk.LapsNotReadable],
            LapsOutcome.NotStored => localizer[L.Helpdesk.LapsNotStored],
            _ => localizer[L.Helpdesk.LapsUnknownFormat],
        };
    }
}
