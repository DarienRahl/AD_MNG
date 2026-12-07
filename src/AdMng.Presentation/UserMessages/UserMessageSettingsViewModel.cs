using System.Collections.ObjectModel;
using AdMng.Core.Correspondence.Outlook;
using AdMng.Core.Messaging;
using AdMng.Presentation.Correspondence;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.UserMessages;

/// <summary>
/// The "Wiadomości e-mail" tab of the settings window (README U1): sender, reply-to, CC, test address, default language,
/// rate limit, daily budget, confirmation threshold, allowed link domains, transport and the direct SMTP connection, with
/// "Testuj połączenie" and "Wyślij wiadomość testową do mnie" on the values typed (saved or not). The SMTP password is read
/// from the window's box only for a test and then kept in the session memory – never in the settings. The transport
/// Outlook (U5) adds the account of the Outlook profile ("Pobierz konta z Outlooka" connects to Outlook to list them) and
/// "w imieniu nadawcy".
/// </summary>
/// <remarks>
/// What the tab does is said in the status line of the settings window, through <see cref="Status"/> (track V, stage
/// V2b; design note docs/dev/v-interface-renewal.md "V2b-2 as built") - the tab is the page in front while it is shown:
/// the connection test, the test message and the read of the Outlook accounts are its operations, with Stop, and say
/// how they ended. They never overlap - each command waits for the others - so they share the one holder. What the
/// server showed in the last test (<see cref="TestDetails"/>) is content of the tab; why Save is not possible
/// (<see cref="Error"/>) is a note of the window. The SMTP password is never part of a text.
/// </remarks>
public sealed partial class UserMessageSettingsViewModel : ObservableObject, IHasPageStatus
{
    private readonly DialogServices _services;
    private readonly UserMessageServices _messages;

    /// <param name="services">The window's services.</param>
    /// <param name="messages">The services of messages to users.</param>
    /// <param name="source">The settings the tab shows (the settings window's draft); null: the stored settings.</param>
    public UserMessageSettingsViewModel(DialogServices services, UserMessageServices messages, AppSettings? source = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _messages = messages ?? throw new ArgumentNullException(nameof(messages));
        Status = new PageStatusHolder(services.Localizer, services.Dispatcher, services.Lists.StatusLog);
        var l = services.Localizer;
        Languages = [new("pl", l[L.UserMessages.LanguagePolish]), new("en", l[L.UserMessages.LanguageEnglish])];
        TransportChoices = [.. Enum.GetValues<UserMessageTransportChoice>().Select(c => new Option<UserMessageTransportChoice>(c, l[UserMessageText.TransportKey(c)]))];
        TlsModes = [.. Enum.GetValues<SmtpTlsMode>().Select(m => new Option<SmtpTlsMode>(m, l[UserMessageText.TlsKey(m)]))];
        CertificateChecks = [.. Enum.GetValues<SmtpCertificateCheck>().Select(c => new Option<SmtpCertificateCheck>(c, l[UserMessageText.CertificateKey(c)]))];
        Authentications = [.. Enum.GetValues<SmtpAuthentication>().Select(a => new Option<SmtpAuthentication>(a, l[UserMessageText.AuthKey(a)]))];

        TimeZones = [.. TimeZoneChoices.Create()];
        var settings = source ?? services.Settings.Current;
        Salutations = new SalutationSettingsViewModel(l, settings.UserMessages.Salutations ?? new());
        Salutations.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SalutationSettingsViewModel.Error))
            {
                OnPropertyChanged(nameof(Error));
            }
        };
        Load(settings);
    }

    /// <summary>
    /// Sets the fields of the tab from <paramref name="source"/> in place (design note docs/dev/v5-settings.md D10): a reset or an
    /// import of the settings window reloads the tab without replacing it, so its status, the SMTP password box and a test that
    /// runs keep their holders. What a test showed and the accounts read from Outlook stay.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(
        nameof(FromAddress), nameof(FromName), nameof(ReplyTo), nameof(Cc), nameof(TestAddress), nameof(Language), nameof(AllowedDomainsText),
        nameof(Transport), nameof(OutlookAccount), nameof(TimeZone), nameof(SmtpHost), nameof(Tls), nameof(Certificate), nameof(PinnedSha256),
        nameof(Authentication), nameof(SmtpUserName), nameof(LocalDomain))]
    public void Load(AppSettings source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var current = source.UserMessages;
        FromAddress = current.FromAddress ?? string.Empty;
        FromName = current.FromName ?? string.Empty;
        ReplyTo = current.ReplyTo ?? string.Empty;
        Cc = current.Cc ?? string.Empty;
        TestAddress = current.TestAddress ?? string.Empty;
        Language = Languages.FirstOrDefault(o => o.Value == current.DefaultLanguage) ?? Languages[0];
        MessagesPerMinute = current.MessagesPerMinute;
        RecipientsPerDay = current.RecipientsPerDay;
        ConfirmationThreshold = current.ConfirmationThreshold;
        AllowedDomainsText = string.Join(Environment.NewLine, current.AllowedLinkDomains);
        Transport = TransportChoices.FirstOrDefault(o => o.Value == current.Transport) ?? TransportChoices[0];
        OutlookAccount = current.OutlookAccount ?? string.Empty;
        OutlookOnBehalfOfSender = current.OutlookOnBehalfOfSender;
        if (OutlookAccount.Length > 0 && !OutlookAccounts.Contains(OutlookAccount, StringComparer.OrdinalIgnoreCase))
        {
            OutlookAccounts.Add(OutlookAccount);
        }

        RenderedPreview = current.RenderedPreview;
        TimeZone = TimeZoneChoices.Select(TimeZones, current.TimeZone, _services.Localizer);

        var smtp = current.Smtp;
        SmtpHost = smtp.Host ?? string.Empty;
        SmtpPort = smtp.Port;
        Tls = TlsModes.FirstOrDefault(o => o.Value == smtp.Tls) ?? TlsModes[0];
        InsecureTlsConfirmed = smtp.InsecureTlsConfirmed;
        Certificate = CertificateChecks.FirstOrDefault(o => o.Value == smtp.Certificate) ?? CertificateChecks[0];
        PinnedSha256 = smtp.PinnedSha256 ?? string.Empty;
        Authentication = Authentications.FirstOrDefault(o => o.Value == smtp.Authentication) ?? Authentications[0];
        SmtpUserName = smtp.UserName ?? string.Empty;
        LocalDomain = smtp.LocalDomain ?? string.Empty;
        Salutations.Load(current.Salutations ?? new());
    }

    /// <summary>
    /// <em>Formatted preview</em> (N11): HTML messages shown as they will look in the embedded browser; off shows the HTML
    /// source only.
    /// </summary>
    [ObservableProperty]
    public partial bool RenderedPreview { get; set; }

    /// <summary>
    /// The zones of <em>Time zone of dates</em> by display name, the value an IANA id (D17); a stored id the list lacks is
    /// its own entry.
    /// </summary>
    public System.Collections.ObjectModel.ObservableCollection<Option<string>> TimeZones { get; }

    /// <summary>The time zone of the dates in messages and in Correspondence (N11), stored as its IANA id.</summary>
    [ObservableProperty]
    public partial Option<string> TimeZone { get; set; }

    /// <summary>
    /// The status of the tab: the connection test, the test message and the read of the Outlook accounts, and how they
    /// ended. The settings window shows it in its status line while the tab is in front.
    /// </summary>
    public PageStatusHolder Status { get; }

    /// <summary>The "Zwroty grzecznościowe" section (U1d).</summary>
    public SalutationSettingsViewModel Salutations { get; }

    public IReadOnlyList<Option<string>> Languages { get; }

    public IReadOnlyList<Option<UserMessageTransportChoice>> TransportChoices { get; }

    public IReadOnlyList<Option<SmtpTlsMode>> TlsModes { get; }

    public IReadOnlyList<Option<SmtpCertificateCheck>> CertificateChecks { get; }

    public IReadOnlyList<Option<SmtpAuthentication>> Authentications { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial string FromAddress { get; set; }

    [ObservableProperty]
    public partial string FromName { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial string ReplyTo { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial string Cc { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyCanExecuteChangedFor(nameof(SendTestMessageCommand))]
    public partial string TestAddress { get; set; }

    [ObservableProperty]
    public partial Option<string> Language { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial int MessagesPerMinute { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial int RecipientsPerDay { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial int ConfirmationThreshold { get; set; }

    /// <summary>Allowed link domains, one per line (commas and spaces separate too).</summary>
    [ObservableProperty]
    public partial string AllowedDomainsText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOutlookTransport))]
    public partial Option<UserMessageTransportChoice> Transport { get; set; }

    /// <summary>The transport Outlook is chosen (the account box and "w imieniu nadawcy" are shown).</summary>
    public bool IsOutlookTransport => Transport?.Value == UserMessageTransportChoice.Outlook;

    /// <summary>The SMTP address of the Outlook profile account to send from; empty: the profile's default account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial string OutlookAccount { get; set; }

    /// <summary>Put the sender address (<see cref="FromAddress"/>) into "w imieniu" (SentOnBehalfOfName).</summary>
    [ObservableProperty]
    public partial bool OutlookOnBehalfOfSender { get; set; }

    /// <summary>The SMTP addresses of the Outlook profile's accounts (after "Pobierz konta z Outlooka"; the saved account
    /// before).</summary>
    public ObservableCollection<string> OutlookAccounts { get; } = [];

    /// <summary>"Pobierz konta z Outlooka" is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadOutlookAccountsCommand), nameof(TestConnectionCommand), nameof(SendTestMessageCommand))]
    public partial bool IsLoadingOutlookAccounts { get; private set; }

    /// <summary>The outcome of the last "Pobierz konta z Outlooka", or null.</summary>
    [ObservableProperty]
    public partial string? OutlookAccountsText { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    [NotifyCanExecuteChangedFor(nameof(TestConnectionCommand), nameof(SendTestMessageCommand))]
    public partial string SmtpHost { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial int SmtpPort { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInsecureTls), nameof(Error))]
    public partial Option<SmtpTlsMode> Tls { get; set; }

    /// <summary>STARTTLS when offered / no TLS: messages (and with a relay possibly more) travel unencrypted.</summary>
    public bool IsInsecureTls => Tls.Value is SmtpTlsMode.None or SmtpTlsMode.StartTlsWhenAvailable;

    /// <summary>The operator confirmed the warning of an insecure TLS mode.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial bool InsecureTlsConfirmed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPinned), nameof(Error))]
    public partial Option<SmtpCertificateCheck> Certificate { get; set; }

    public bool IsPinned => Certificate.Value == SmtpCertificateCheck.PinnedSha256;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial string PinnedSha256 { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesUserName), nameof(Error))]
    public partial Option<SmtpAuthentication> Authentication { get; set; }

    public bool UsesUserName => Authentication.Value == SmtpAuthentication.Basic;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Error))]
    public partial string SmtpUserName { get; set; }

    [ObservableProperty]
    public partial string LocalDomain { get; set; }

    /// <summary>The settings window's SMTP password box (read only for a test; kept in the session memory afterwards).</summary>
    public IPasswordInput? SmtpPasswordInput { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestConnectionCommand), nameof(SendTestMessageCommand), nameof(LoadOutlookAccountsCommand))]
    public partial bool IsTesting { get; private set; }

    /// <summary>Outcome of the last connection test or test message.</summary>
    [ObservableProperty]
    public partial string? TestResult { get; private set; }

    /// <summary>
    /// What the server showed in the last connection test - the authentication mechanisms it offers and the SHA-256
    /// of its certificate (what "Pin the certificate from the test" pins) - or null. Content of the tab, shown until the
    /// next test; how the test ended is said by the status line.
    /// </summary>
    [ObservableProperty]
    public partial string? TestDetails { get; private set; }

    [ObservableProperty]
    public partial bool TestSucceeded { get; private set; }

    /// <summary>The SHA-256 of the certificate the server presented in the last test (offered for pinning).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PinSeenCertificateCommand))]
    public partial string? SeenCertificate { get; private set; }

    /// <summary>Localized validation error of the tab, or null.</summary>
    public string? Error => Invalid?.Message;

    /// <summary>
    /// The first value of the tab that is not valid - the card of the settings window that shows it (its catalog id, D11:
    /// <em>Show</em> opens it) and the localized message - or null.
    /// </summary>
    internal (string CardId, string Message)? Invalid
    {
        get
        {
            var l = _services.Localizer;
            string? Address(string label, string value) =>
                value.Trim().Length > 0 && !UserMessageRules.TryParseAddress(value, out _) ? l.Format(L.UserMessages.InvalidAddress, l[label]) : null;
            string? Range(string label, int value, int min, int max) =>
                value < min || value > max ? l.Format(L.Settings.OutOfRange, l[label], min, max) : null;
            var errors = new (string CardId, Func<string?> Message)[]
            {
                ("messages.fromAddress", () => Address(L.UserMessages.FromAddress, FromAddress)),
                ("messages.replyTo", () => Address(L.UserMessages.ReplyToLabel, ReplyTo)),
                ("messages.cc", () => Address(L.UserMessages.CcLabel, Cc)),
                ("messages.testAddress", () => Address(L.UserMessages.TestAddress, TestAddress)),
                ("messages.outlookAccount", () => Address(L.UserMessagesOutlook.Account, OutlookAccount)),
                ("messages.messagesPerMinute", () => Range(L.UserMessages.MessagesPerMinute, MessagesPerMinute, 1, 600)),
                ("messages.recipientsPerDay", () => Range(L.UserMessages.RecipientsPerDay, RecipientsPerDay, 1, 1_000_000)),
                ("messages.confirmationThreshold", () => Range(L.UserMessages.MessageThreshold, ConfirmationThreshold, 1, 100_000)),
                ("messages.smtpPort", () => Range(L.UserMessages.SmtpPort, SmtpPort, 1, 65535)),
                ("messages.smtpInsecureConfirmed", () => IsInsecureTls && !InsecureTlsConfirmed ? l[L.UserMessages.InsecureNotConfirmed] : null),
                ("messages.smtpPin", () => IsPinned && DirectSmtpOptions.NormalizePin(PinnedSha256) is null ? l[L.UserMessages.InvalidPin] : null),
                ("messages.smtpUserName", () => UsesUserName && SmtpHost.Trim().Length > 0 && SmtpUserName.Trim().Length == 0 ? l[L.UserMessages.UserNameRequired] : null),
                ("messages.salutations", () => Salutations.Error),
            };
            foreach (var (cardId, message) in errors)
            {
                if (message() is { } text)
                {
                    return (cardId, text);
                }
            }

            return null;
        }
    }

    /// <summary>Writes the values into the settings (called by Save of the settings window).</summary>
    public void Apply(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var target = settings.UserMessages;
        target.FromAddress = Clean(FromAddress);
        target.FromName = Clean(FromName);
        target.ReplyTo = Clean(ReplyTo);
        target.Cc = Clean(Cc);
        target.TestAddress = Clean(TestAddress);
        target.DefaultLanguage = Language.Value;
        target.MessagesPerMinute = MessagesPerMinute;
        target.RecipientsPerDay = RecipientsPerDay;
        target.ConfirmationThreshold = ConfirmationThreshold;
        target.AllowedLinkDomains = [.. Domains()];
        target.Transport = Transport.Value;
        target.OutlookAccount = Clean(OutlookAccount);
        target.OutlookOnBehalfOfSender = OutlookOnBehalfOfSender;
        target.RenderedPreview = RenderedPreview;
        target.TimeZone = TimeZone.Value;
        target.Smtp = Connection();
        Salutations.Apply(target);
        target.Normalize();
    }

    /// <summary>
    /// "Testuj połączenie": connect, TLS and authentication with the typed values (nothing is sent). An operation of
    /// the tab: the status line says "Testing the connection to smtp.contoso.com:587…" with Stop, then that the
    /// connection works - encrypted or not, signed in how - or which stage failed and why.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task TestConnectionAsync()
    {
        if (CreateTransport(L.SettingsStatus.NotTested) is not IDirectSmtpTransport transport)
        {
            return;
        }

        var l = _services.Localizer;
        var server = transport.Description;
        IsTesting = true;
        TestResult = l[L.UserMessages.Testing];
        TestDetails = null;
        using var testing = Status.Begin(l.Format(L.SettingsStatus.Testing, server), new PageStatusLog(L.SettingsStatus.Testing));
        var token = testing.Token;
        try
        {
            SmtpConnectionTest result;
            try
            {
                result = await Task.Run(() => transport.TestConnectionAsync(token), token).ConfigureAwait(true);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Only a test the operator stopped says so (the window that closes ends it without a word).
                if (testing.IsCancelling)
                {
                    TestSucceeded = false;
                    TestResult = l.Format(L.SettingsStatus.TestStopped, server);
                    testing.CompleteAttention(TestResult, new PageStatusLog(L.SettingsStatus.TestStopped));
                }

                return;
            }

            SeenCertificate = result.CertificateSha256;
            TestSucceeded = result.Success;
            TestResult = Describe(result);
            TestDetails = Details(result);
            if (result.Failure?.Outcome == UserMessageDeliveryOutcome.AuthenticationFailed)
            {
                _messages.Transports.Credentials.Clear();
            }

            if (result.Success)
            {
                testing.CompleteDone(
                    l.Format(L.SettingsStatus.TestOk, server, Encryption(result), SignedInWith(result)), new PageStatusLog(L.SettingsStatus.TestOk));
            }
            else
            {
                // Which stage failed and the reason of the transport (its code and what it means) - no result code of
                // ours: the code is part of that reason.
                testing.CompleteError(
                    PageStatusText.Failure(l.Format(L.SettingsStatus.TestFailed, server), StageFailure(result)),
                    new PageStatusLog(L.SettingsStatus.TestFailed));
            }
        }
        finally
        {
            IsTesting = false;
        }
    }

    /// <summary>"Wyślij wiadomość testową do mnie": a short sample message to the test address over the typed connection.</summary>
    [RelayCommand(CanExecute = nameof(CanSendTestMessage))]
    private async Task SendTestMessageAsync()
    {
        if (!UserMessageRules.TryParseAddress(TestAddress, out var address) || CreateTransport(L.MessageWindowStatus.TestNotSent) is not { } transport)
        {
            return;
        }

        var l = _services.Localizer;
        var language = MessageLanguages.FromCode(Language.Value) ?? MessageLanguage.Polish;
        var domain = _services.Sessions.Current?.Info.DomainDnsName;
        var from = UserMessageRules.TryParseAddress(FromAddress, out var fromAddress)
            ? fromAddress
            : string.IsNullOrWhiteSpace(domain) ? address : "noreply@" + domain.ToLowerInvariant();
        var footer = BuiltInMessageTemplates.Footer(language);
        var body = l[L.UserMessages.SampleBody];
        var message = new OutgoingUserMessage
        {
            Id = Guid.NewGuid(),
            From = new MessageAddress(from, Clean(FromName) ?? BuiltInMessageTemplates.SenderName(language)),
            To = [new MessageAddress(address)],
            ReplyTo = UserMessageRules.TryParseAddress(ReplyTo, out var reply) ? new MessageAddress(reply) : null,
            Subject = l[L.UserMessages.SampleSubject],
            TextBody = UserMessageRules.TextDocument(body, footer),
            HtmlBody = UserMessageRules.HtmlDocument(UserMessageRules.TextToHtml(body), footer, language),
            Language = language,
        };
        var planned = new PlannedUserMessage
        {
            Index = 0,
            DistinguishedName = string.Empty,
            Name = address,
            Status = PlannedMessageStatus.Ready,
            Message = message,
        };
        IsTesting = true;
        TestResult = l[L.UserMessages.TestSending];
        TestDetails = null;

        // The address is the operator's own, typed into the tab: it may be named on screen - never in the log copy.
        using var sending = Status.Begin(
            l.Format(L.MessageWindowStatus.TestSending, address), new PageStatusLog(L.MessageWindowStatus.TestSending), writes: OperationWrites.Messages);
        var token = sending.Token;
        try
        {
            _messages.RateLimiter.MessagesPerMinute = MessagesPerMinute is >= 1 and <= 600 ? MessagesPerMinute : MessageRateLimiter.DefaultMessagesPerMinute;
            var results = await Task.Run(() => _messages.Dispatcher.SendAsync(transport, [planned], _messages.RateLimiter, _messages.DispatchOptions, null, token)).ConfigureAwait(true);
            var result = results[0];
            TestSucceeded = result.Status == UserMessageSendStatus.Accepted;
            if (TestSucceeded)
            {
                TestResult = l.Format(L.UserMessages.TestSent, address);
                sending.CompleteDone(TestResult, new PageStatusLog(L.UserMessages.TestSent));
            }
            else
            {
                var detail = UserMessageText.ResultDetail(l, result);
                TestResult = l.Format(L.UserMessages.TestFailed, detail);
                if (result.NotSentReason == UserMessageNotSentReason.Cancelled && sending.IsCancelling)
                {
                    // Stopped by the operator before the server took it.
                    sending.CompleteAttention(l[L.MessageWindowStatus.TestStopped], new PageStatusLog(L.MessageWindowStatus.TestStopped));
                }
                else
                {
                    sending.CompleteError(
                        PageStatusText.Failure(l[L.MessageWindowStatus.TestNotSent], detail), new PageStatusLog(L.MessageWindowStatus.TestNotSent));
                }
            }
        }
        finally
        {
            IsTesting = false;
        }
    }

    /// <summary>
    /// "Pobierz konta z Outlooka" (U5): connects to classic Outlook (attaches to the running one or starts it), lists the
    /// SMTP addresses of the profile's accounts and ends the session. Only with Outlook installed. An operation of the
    /// tab: the status line says "Connecting to Outlook…" with Stop, then how many accounts the profile has - they are
    /// the list of the box - or why they could not be read.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanLoadOutlookAccounts))]
    private async Task LoadOutlookAccountsAsync()
    {
        if (_messages.Transports.Outlook is not { } outlook)
        {
            return;
        }

        var l = _services.Localizer;
        IsLoadingOutlookAccounts = true;
        OutlookAccountsText = l[L.UserMessagesOutlook.LoadingAccounts];
        using var reading = Status.Begin(l[L.UserMessagesOutlook.LoadingAccounts], new PageStatusLog(L.UserMessagesOutlook.LoadingAccounts));
        var token = reading.Token;
        try
        {
            OutlookConnectResult result;
            try
            {
                result = await outlook.ConnectAsync(token).ConfigureAwait(true);
            }
            catch (OutlookException ex)
            {
                result = new OutlookConnectResult(null, ex.Failure);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Only a read the operator stopped says so (the window that closes ends it without a word).
                if (reading.IsCancelling)
                {
                    OutlookStopped(reading);
                }

                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A client that breaks its contract: "unknown" with its HRESULT, never the message (it may hold an address).
                result = new OutlookConnectResult(null, new OutlookFailure(OutlookFailureKind.Unknown, OutlookFailureCodes.Unknown, "connect", ex.HResult));
            }

            if (result.Session is not { } session)
            {
                var failure = result.Failure ?? new OutlookFailure(OutlookFailureKind.Unknown, OutlookFailureCodes.Unknown, null, null);
                var reason = CorrespondenceText.FailureText(l, failure);
                OutlookAccountsText = l.Format(L.UserMessagesOutlook.AccountsFailed, reason);
                reading.CompleteError(
                    PageStatusText.Failure(l[L.SettingsStatus.OutlookFailed], reason), new PageStatusLog(L.SettingsStatus.OutlookFailed));
                return;
            }

            await using (session.ConfigureAwait(true))
            {
                if (reading.IsCancelling)
                {
                    // Stop was pressed while Outlook answered: the operator said stop, so the list stays as it was.
                    OutlookStopped(reading);
                    return;
                }

                var addresses = session.Profile.Accounts
                    .Select(a => a?.SmtpAddress?.Trim())
                    .Where(a => !string.IsNullOrEmpty(a))
                    .Select(a => a!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var chosen = OutlookAccount;
                OutlookAccounts.Clear();
                foreach (var address in addresses)
                {
                    OutlookAccounts.Add(address);
                }

                if (chosen.Trim().Length > 0 && !addresses.Contains(chosen.Trim(), StringComparer.OrdinalIgnoreCase))
                {
                    OutlookAccounts.Add(chosen.Trim());   // kept: it may be an account of another profile
                }

                OutlookAccount = chosen;
                if (addresses.Count == 0)
                {
                    OutlookAccountsText = l[L.UserMessagesOutlook.NoAccounts];
                    reading.CompleteAttention(OutlookAccountsText, new PageStatusLog(L.UserMessagesOutlook.NoAccounts));
                }
                else
                {
                    // The accounts are the list of the box: the line says how many, of which profile - not which.
                    OutlookAccountsText = l.Format(L.UserMessagesOutlook.AccountsLoaded, session.Profile.ProfileName, string.Join(", ", addresses));
                    var accounts = PageStatusText.Count(
                        l, addresses.Count, L.SettingsStatus.AccountsOne, L.SettingsStatus.AccountsFew, L.SettingsStatus.AccountsMany);
                    reading.CompleteDone(
                        l.Format(L.SettingsStatus.OutlookRead, session.Profile.ProfileName, accounts),
                        new PageStatusLog(L.SettingsStatus.OutlookRead, addresses.Count));
                }
            }
        }
        finally
        {
            IsLoadingOutlookAccounts = false;
        }
    }

    /// <summary>"Reading the accounts from Outlook was stopped: the list was not changed."</summary>
    private void OutlookStopped(OperationScope reading)
    {
        OutlookAccountsText = _services.Localizer[L.SettingsStatus.OutlookStopped];
        reading.CompleteAttention(OutlookAccountsText, new PageStatusLog(L.SettingsStatus.OutlookStopped));
    }

    /// <summary>The window closed: what still runs ends without a message, and its token is cancelled.</summary>
    internal void EndOperations() => Status.Operation?.Dispose();

    // The three operations of the tab share its status: each waits for the others.
    private bool CanLoadOutlookAccounts() =>
        !IsLoadingOutlookAccounts && !IsTesting && _messages.Transports.Outlook?.Availability == OutlookAvailability.Installed;

    /// <summary>Copies the certificate seen in the last test into the pin (and switches to pinning).</summary>
    [RelayCommand(CanExecute = nameof(HasSeenCertificate))]
    private void PinSeenCertificate()
    {
        PinnedSha256 = SeenCertificate ?? string.Empty;
        Certificate = CertificateChecks.First(c => c.Value == SmtpCertificateCheck.PinnedSha256);
    }

    private bool HasSeenCertificate() => SeenCertificate is not null;

    private bool CanTest() => !IsTesting && !IsLoadingOutlookAccounts && SmtpHost.Trim().Length > 0;

    private bool CanSendTestMessage() => CanTest() && UserMessageRules.TryParseAddress(TestAddress, out _);

    /// <summary>
    /// The direct SMTP transport of the typed values (the password from the box goes to the session memory - it is
    /// never part of a text). Without one nothing is started, and the status line says why: "The connection was not
    /// tested: Enter the SMTP password…".
    /// </summary>
    /// <param name="notStartedKey">The resource key of what was not started ("The connection was not tested").</param>
    private IUserMessageTransport? CreateTransport(string notStartedKey)
    {
        if (Error is { } error)
        {
            // The same sentence the window shows as its note: why the values cannot be used.
            NotStarted(notStartedKey, notStartedKey, error);
            return null;
        }

        var password = UsesUserName ? SmtpPasswordInput?.GetPassword() : null;
        var choice = _messages.Transports.Smtp(Connection(), password);
        if (!string.IsNullOrEmpty(password))
        {
            SmtpPasswordInput?.Clear();
        }

        if (choice.Transport is null || choice.NeedsPassword)
        {
            var reasonKey = choice.NeedsPassword
                ? L.UserMessages.PasswordRequired
                : UserMessageText.ProblemKey(choice.Problem ?? UserMessageTransportChoiceResult.SmtpNotConfigured);
            NotStarted(notStartedKey, reasonKey, _services.Localizer[reasonKey]);
            return null;
        }

        return choice.Transport;
    }

    /// <summary>
    /// The button was pressed and nothing was started: "The connection was not tested: why." - an attention the
    /// operator can close; the log copy is the key of the reason, never its text.
    /// </summary>
    private void NotStarted(string notStartedKey, string reasonKey, string reason)
    {
        TestSucceeded = false;
        TestResult = reason;
        TestDetails = null;
        Status.Show(PageStatus.Attention(
            PageStatusText.Failure(_services.Localizer[notStartedKey], reason), new PageStatusLog(reasonKey)));
    }

    private string Describe(SmtpConnectionTest result)
    {
        var l = _services.Localizer;
        var lines = new List<string>
        {
            result.Success ? l.Format(L.UserMessages.TestConnectionOk, Encryption(result), SignedInWith(result)) : StageFailure(result),
        };
        lines.AddRange(DetailLines(result));
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>"encrypted (Tls13)" or "NOT encrypted".</summary>
    private string Encryption(SmtpConnectionTest result) => result.IsEncrypted
        ? _services.Localizer.Format(L.UserMessages.Encrypted, result.TlsProtocol ?? string.Empty)
        : _services.Localizer[L.UserMessages.NotEncrypted];

    /// <summary>The mechanism the test signed in with, or "none".</summary>
    private string SignedInWith(SmtpConnectionTest result) =>
        result.AuthenticatedWith ?? _services.Localizer[UserMessageText.AuthKey(SmtpAuthentication.None)];

    /// <summary>"Stage "TLS" failed: smtp.notSupported – The server does not offer STARTTLS."</summary>
    private string StageFailure(SmtpConnectionTest result) => _services.Localizer.Format(
        L.UserMessages.TestConnectionFailed, _services.Localizer[UserMessageText.StageKey(result.Stage)], UserMessageText.Delivery(_services.Localizer, result.Failure!));

    /// <summary>What the server showed, one fact per line; null when it showed nothing.</summary>
    private string? Details(SmtpConnectionTest result) =>
        DetailLines(result).ToList() is { Count: > 0 } lines ? string.Join(Environment.NewLine, lines) : null;

    private IEnumerable<string> DetailLines(SmtpConnectionTest result)
    {
        var l = _services.Localizer;
        if (result.AuthenticationMechanisms.Count > 0)
        {
            yield return l.Format(L.UserMessages.Mechanisms, string.Join(", ", result.AuthenticationMechanisms));
        }

        if (result.CertificateSha256 is { } sha)
        {
            yield return l.Format(L.UserMessages.CertificateSeen, sha);
        }
    }

    private SmtpConnectionSettings Connection() => new()
    {
        Host = Clean(SmtpHost),
        Port = SmtpPort,
        Tls = Tls.Value,
        InsecureTlsConfirmed = IsInsecureTls && InsecureTlsConfirmed,
        Certificate = Certificate.Value,
        PinnedSha256 = Clean(PinnedSha256),
        Authentication = Authentication.Value,
        UserName = Clean(SmtpUserName),
        LocalDomain = Clean(LocalDomain),
    };

    private IEnumerable<string> Domains() =>
        (AllowedDomainsText ?? string.Empty)
            .Split(['\r', '\n', ',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(UserMessageRules.NormalizeDomain)
            .Where(d => d.Length > 0)
            .Distinct(StringComparer.Ordinal);

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
