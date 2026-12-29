using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Session;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.PropertySheets;

/// <summary>
/// "Stan konta" on the Account tab (README U2, single account): lock state, password expiry with the days left (FGPP aware
/// through msDS-UserPasswordExpiryTimeComputed), account expiry ("end of day"), last logon (lastLogonTimestamp) and, on
/// demand, the lock state and the exact last logon on every domain controller. Informational: it never writes. The
/// "Wyślij wiadomość…" button is the U1 hook and stays hidden without an <see cref="IUserMessageLauncher"/>.
/// </summary>
/// <remarks>
/// "Sprawdź na wszystkich DC" is an operation of the field's page (track V, stage V2b): the status line of the sheet
/// says that the domain controllers are asked and offers Stop; the answers are the content of the field
/// (<see cref="DomainControllersText"/>), so a check that went through ends without a message.
/// </remarks>
public sealed partial class AccountStatusFieldViewModel : PropertyFieldViewModel
{
    private static readonly string[] DomainControllerAttributes = [Attr.LockoutTime, Attr.UserAccountControlComputed, Attr.LastLogon];

    private readonly SerialCancellation _reads = new();
    private DirectoryObject? _loaded;
    private DomainPolicy _policy = DomainPolicy.Unknown;

    internal AccountStatusFieldViewModel(FieldContext context)
        : base(context, Attr.PasswordExpiryComputed, context.Localizer[L.AccountStatus.Title])
    {
        IsInformational = true;
    }

    /// <summary>Locked, disabled or enabled.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string PasswordText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AccountText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string LastLogonText { get; private set; } = string.Empty;

    /// <summary>The account is locked out, its password or the account itself expired (shown as a warning).</summary>
    [ObservableProperty]
    public partial bool HasProblem { get; private set; }

    /// <summary>Result of "Sprawdź na wszystkich DC" (one line per finding), empty before.</summary>
    [ObservableProperty]
    public partial string DomainControllersText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckDomainControllersCommand))]
    public partial bool IsCheckingDomainControllers { get; private set; }

    /// <summary>The state as computed for the last load (null before).</summary>
    public AccountStatus? Status { get; private set; }

    /// <summary>U1 hook: "Wyślij wiadomość…" only when a message launcher is registered.</summary>
    public bool CanSendMessages => Context.Messages is not null;

    /// <summary>"Skąd blokada konta…" (track E) is offered: the window has the event log documents.</summary>
    public bool CanFindLockoutSource => Context.EventLogs is not null;

    internal override IReadOnlyList<string> ReadAttributes => AccountStatus.Attributes;

    internal override IReadOnlyList<string> WrittenAttributes => [];

    internal override async Task LoadDetailsAsync(CancellationToken cancellationToken)
    {
        try
        {
            _policy = await Context.Services.Sessions.GetDomainPolicyAsync(cancellationToken).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException)
        {
            _policy = DomainPolicy.Unknown;
        }

        Recompute();
    }

    /// <summary>Reads the lock state and lastLogon of the account on every domain controller of the domain.</summary>
    [RelayCommand(CanExecute = nameof(CanCheckDomainControllers))]
    private async Task CheckDomainControllersAsync()
    {
        if (_loaded is not { } account || Context.Services.Sessions.Current is not { } session || !ReferenceEquals(session, Context.Session))
        {
            return;
        }

        var reader = Context.DomainControllers ?? new DomainControllerReader(null, Context.Services.Errors);

        // A fresh read of the object supersedes the check (_reads); the operator stops it in the status line (the
        // operation of the page). Without a page - a field on its own - the place of the answers says that it reads.
        var superseded = _reads.Next();
        using var scope = PageStatus?.Begin(Localizer[L.PropertySheetStatus.AccountChecking], new PageStatusLog(L.PropertySheetStatus.AccountChecking));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(superseded, scope?.Token ?? CancellationToken.None);
        var token = linked.Token;
        IsCheckingDomainControllers = true;
        DomainControllersText = scope is null ? Localizer[L.AccountStatus.ReadingDomainControllers] : string.Empty;
        try
        {
            var dn = account.DistinguishedName;
            var read = await Task.Run(() => reader.ReadWithListAsync(session, [dn], DomainControllerAttributes, token), token).ConfigureAwait(true);
            DomainControllersText = Describe(read, dn);
            if (read.OnlyServer is { } only && scope is { IsEnded: false })
            {
                // Not every DC could be asked: a check that went through otherwise ends without a message.
                scope.CompleteAttention(Localizer.Format(L.AccountStatus.DcListNotRead, only), new PageStatusLog(L.AccountStatus.DcListNotRead));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            DomainControllersText = string.Empty;
            if (scope is { IsEnded: false } && !superseded.IsCancellationRequested)
            {
                // Stopped by the operator, not by a newer read of the object.
                scope.CompleteAttention(
                    Localizer.Format(L.PropertySheetStatus.AccountCheckStopped, Localizer[L.AccountStatus.CheckDomainControllers]),
                    new PageStatusLog(L.PropertySheetStatus.AccountCheckStopped));
            }
        }
        finally
        {
            IsCheckingDomainControllers = false;
        }
    }

    private bool CanCheckDomainControllers() => !IsCheckingDomainControllers && _loaded is not null;

    /// <summary>"Skąd blokada konta…": the lockout source document of this account in the main window.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenLockoutSource))]
    private void FindLockoutSource()
    {
        if (_loaded is { } account)
        {
            Context.EventLogs?.OpenLockout(account.DistinguishedName, account.Name);
        }
    }

    private bool CanOpenLockoutSource() => _loaded is not null && Context.EventLogs is not null;

    [RelayCommand]
    private Task SendMessageAsync() =>
        Context.Messages is { } messages && _loaded is { } account ? messages.ShowComposerAsync([account.DistinguishedName], null) : Task.CompletedTask;

    protected override void LoadCore(DirectoryObject obj)
    {
        _loaded = obj;
        _reads.Cancel();
        DomainControllersText = string.Empty;
        Recompute();
        CheckDomainControllersCommand.NotifyCanExecuteChanged();
        FindLockoutSourceCommand.NotifyCanExecuteChanged();
    }

    protected override void RevertCore()
    {
    }

    protected override bool ComputeIsDirty() => false;

    protected override IEnumerable<BatchOperation> CreateOperations() => [];

    private AccountReviewFormatter Formatter => new(Localizer, Context.Services.Time.LocalTimeZone, new AccountReviewParameters());

    private void Recompute()
    {
        if (_loaded is not { } obj)
        {
            return;
        }

        var now = Context.Services.Time.GetUtcNow();
        var policy = _policy;
        var status = AccountStatus.Evaluate(
            obj, now, Context.Services.Time.LocalTimeZone, policy.MaxPasswordAge,
            lockoutTime => policy.GetLockState(lockoutTime, now) != LockState.NotLocked);
        Status = status;
        var f = Formatter;
        StateText = status.IsLocked
            ? Localizer.Format(L.AccountStatus.LockedSince, f.Moment(status.LockedSince))
            : status.IsDisabled ? Localizer[L.AccountStatus.Disabled] : Localizer[L.AccountStatus.Active];
        PasswordText = status.Password switch
        {
            PasswordState.Expires or PasswordState.Expired when status.PasswordExpiresAt is { } at => Estimate(
                Localizer.Format(
                    status.Password == PasswordState.Expires ? L.AccountStatus.PasswordExpires : L.AccountStatus.PasswordExpired,
                    f.Moment(at),
                    f.Days(status.PasswordDaysLeft)),
                status.IsPasswordExpiryEstimated),
            PasswordState.Expired => Localizer[L.AccountReview.PasswordExpiredValue],
            PasswordState.NeverExpires => Localizer[L.AccountStatus.PasswordNever],
            PasswordState.MustChange => Localizer[L.AccountStatus.PasswordMustChange],
            _ => Localizer[L.Common.Unknown],
        };
        AccountText = status.AccountLastDay is { } day
            ? Localizer.Format(status.IsAccountExpired ? L.AccountStatus.AccountExpired : L.AccountStatus.AccountExpires, f.Date(day), f.Days(status.AccountDaysLeft))
            : Localizer[L.AccountStatus.AccountNever];
        LastLogonText = status.LastLogon is { } logon
            ? Localizer.Format(L.AccountStatus.LastLogonApproximate, f.Moment(logon), f.Days(-status.DaysSinceLogon))
            : Localizer[L.AccountReview.Never];
        HasProblem = status.IsLocked || status.IsAccountExpired || status.Password is PasswordState.Expired;
    }

    /// <summary>Lock state on one DC: the computed lock bit, else lockoutTime within the lockout duration of the policy.</summary>
    private bool IsLockedOn(DirectoryObject obj)
    {
        if (obj.GetInt32(Attr.UserAccountControlComputed) is { } computed)
        {
            return (computed & (int)UserAccountControl.Lockout) != 0;
        }

        return _policy.GetLockState(obj.GetInt64(Attr.LockoutTime), Context.Services.Time.GetUtcNow()) != LockState.NotLocked;
    }

    private string Estimate(string text, bool estimated) =>
        estimated ? Localizer.Format(L.AccountStatus.PasswordEstimate, text) : text;

    private string Describe(DomainControllerReads read, string dn)
    {
        var f = Formatter;
        var lines = new List<string>();
        var reads = read.Reads;
        var only = read.OnlyServer;
        if (only is not null)
        {
            lines.Add(Localizer.Format(L.AccountStatus.DcListNotRead, only));
        }

        var answered = reads.Where(r => r.Succeeded).ToList();
        if (answered.Count > 0)
        {
            // With no answer at all nothing is said about the lock or the logon.
            var locked = answered
                .Select(r => (r.Server, Object: r.Find(dn)))
                .Where(r => r.Object is { } o && IsLockedOn(o))
                .Select(r => $"{r.Server} ({f.Moment(r.Object!.GetFileTime(Attr.LockoutTime))})")
                .ToList();
            lines.Add(locked.Count > 0
                ? Localizer.Format(L.AccountStatus.LockedOn, string.Join(", ", locked))
                : only is not null
                    ? Localizer.Format(L.AccountStatus.NotLockedOnAsked, only)
                    : Localizer.Format(L.AccountStatus.NotLockedOn, answered.Count));
            var newest = answered
                .Select(r => (r.Server, Time: r.Find(dn)?.GetFileTime(Attr.LastLogon)))
                .Where(r => r.Time is not null)
                .OrderByDescending(r => r.Time)
                .FirstOrDefault();
            lines.Add(newest.Time is { } time
                ? Localizer.Format(L.AccountStatus.ExactLastLogon, f.Moment(time), newest.Server)
                : only is not null
                    ? Localizer.Format(L.AccountStatus.ExactNeverOnAsked, only)
                    : answered.Count < reads.Count ? Localizer[L.AccountStatus.ExactNeverOnAnswered] : Localizer[L.AccountStatus.ExactNever]);
        }

        lines.AddRange(reads.Where(r => !r.Succeeded).Select(r => Localizer.Format(L.AccountStatus.DomainControllerFailed, r.Server, r.Error)));
        return string.Join(Environment.NewLine, lines);
    }
}
