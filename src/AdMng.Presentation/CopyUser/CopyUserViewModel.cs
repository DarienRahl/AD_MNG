using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.BulkCreate;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.CopyUser;

/// <summary>The steps of the "copy user" window.</summary>
public enum CopyUserStep
{
    /// <summary>Names, options, password, attributes and groups.</summary>
    Details,

    /// <summary>The change plan: preview, execution, results and undo.</summary>
    Preview,
}

/// <summary>
/// "Copy user" (docs/dev/p3-copy-user.md 7): the new account takes the template's copied attributes and group memberships;
/// its names come from the F3 naming profile of the target container and follow its rules until typed; the password is typed
/// (read only when the plan is made) or generated (kept in a <see cref="Core.Pki.KeyFiles.SensitiveBuffer"/>). <em>Next</em> builds the change
/// plan and shows it in a <see cref="Changes.ChangePlanPreviewViewModel"/> (rule 5): preview, execution, results and undo.
/// </summary>
/// <remarks>
/// <para><b>One status line</b> (<see cref="Status"/>): reading the template, checking the account, why nothing was created,
/// at rest what is copied, and that the template cannot be copied or the session ended. While the plan is shown the line is
/// the preview's (<see cref="PageStatusHolder.Front"/>), so closing during the execution asks like every window.</para>
/// <para>The template and the computed accounts are directory data and stay in memory (rule 1): nothing is written to the
/// settings - not even the template's DN or the profile used - and nothing but message keys and counts reaches the log.
/// The names are checked in the window's domain only; the DC still refuses a duplicate UPN.</para>
/// </remarks>
public sealed partial class CopyUserViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly BatchEngines _engines;
    private readonly IUserCopyReader _reader;
    private readonly IUserCopyPlanner _planner;
    private readonly PasswordGenerator _passwords;
    private readonly BulkCreateProfileStore _profiles;
    private readonly string _sourceDn;
    private readonly Debouncer _computeDebouncer;
    private readonly IAsyncRelayCommand _readAgainCommand;
    private readonly IRelayCommand _checkAgainCommand;

    // One window, one cache. No forest reader: names are checked in the domain only.
    private readonly BulkCreateLookups _lookups = new();

    private UserCopyTemplate? _template;
    private UserCopyComputation? _computation;
    private IReadOnlyDictionary<int, int> _pins = new Dictionary<int, int>();
    private BulkCreateRules _rules = new();
    private string? _profileId;
    private string? _replacedProfileName;

    // The forest's UPN suffixes and domains, what the planner checks against; UpnSuffixes may show one more. The suffix
    // the operator picked (null: the computed one is shown) and the one the window started with.
    private IReadOnlyList<string> _forestSuffixes = [];
    private string? _chosenSuffix;
    private string _defaultSuffix = string.Empty;

    // A template that cannot be copied (kept to say why in the language of now) and why, as the state that lasts.
    private UserCopyTemplate? _refused;
    private PageStatus? _unusable;

    // True while the view model writes its own fields: they are then neither typed nor a reason to check again.
    private bool _applying;
    private bool _fullNameTyped;
    private bool _displayNameTyped;
    private bool _samTyped;
    private bool _upnTyped;
    private bool _mailTyped;
    private bool _mustChange = true;
    private int? _domainMinimum;

    // The line says that the last check failed: the next one that succeeds takes it back.
    private bool _checkFailed;

    public CopyUserViewModel(
        DialogServices services, BatchEngines engines, IUserCopyReader reader, IUserCopyPlanner planner, PasswordGenerator passwords,
        string sourceDn)
        : base(services)
    {
        _engines = engines ?? throw new ArgumentNullException(nameof(engines));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _planner = planner ?? throw new ArgumentNullException(nameof(planner));
        _passwords = passwords ?? throw new ArgumentNullException(nameof(passwords));
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDn);
        _sourceDn = sourceDn;
        _profiles = new BulkCreateProfileStore(services.Settings, services.Localizer);
        _computeDebouncer = new Debouncer(services.Time, TimeSpan.FromMilliseconds(300));
        _readAgainCommand = new AsyncRelayCommand(InitializeAsync);
        _checkAgainCommand = new RelayCommand(ScheduleComputation);
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        UpdateLasting();
    }

    /// <summary>What the window says in its one status line.</summary>
    public PageStatusHolder Status { get; }

    public override string WindowTitle => TemplateName.Length == 0
        ? Localizer[L.CopyUser.Title]
        : Localizer.Format(L.CopyUser.WindowTitle, TemplateName);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetailsStep), nameof(IsPreviewStep), nameof(CanEdit))]
    public partial CopyUserStep Step { get; private set; }

    public bool IsDetailsStep => Step == CopyUserStep.Details;

    public bool IsPreviewStep => Step == CopyUserStep.Preview;

    // ---- Template --------------------------------------------------------------------------------------------

    /// <summary>The template's object name.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle))]
    public partial string TemplateName { get; private set; } = string.Empty;

    /// <summary>The template's logon name (sAMAccountName).</summary>
    [ObservableProperty]
    public partial string TemplateLogonName { get; private set; } = string.Empty;

    /// <summary>Where the template is ("contoso.test/Firma/IT").</summary>
    [ObservableProperty]
    public partial string TemplatePath { get; private set; } = string.Empty;

    /// <summary>The template was read and can be copied.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsTemplateLoaded { get; private set; }

    /// <summary><em>Next</em> is checking the account.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    public partial bool IsBusy { get; private set; }

    /// <summary>The names are checked while the operator types.</summary>
    [ObservableProperty]
    public partial bool IsComputing { get; private set; }

    /// <summary>The fields of the Details step can be changed.</summary>
    public bool CanEdit => IsTemplateLoaded && !IsBusy && !IsSessionEnded && Step == CopyUserStep.Details;

    // ---- Where and how it is named ---------------------------------------------------------------------------

    /// <summary>The container of the new account (the template's at first).</summary>
    [ObservableProperty]
    public partial string ContainerDn { get; private set; } = string.Empty;

    /// <summary>"contoso.test/Firma/Kadry".</summary>
    [ObservableProperty]
    public partial string ContainerPath { get; private set; } = string.Empty;

    /// <summary>The naming profile whose rules are used (the container's default, else the last one, else <em>Standardowy</em>).</summary>
    [ObservableProperty]
    public partial string ProfileName { get; private set; } = string.Empty;

    /// <summary>Why another profile than the chosen one is used (it needs sheet columns), or null.</summary>
    [ObservableProperty]
    public partial string? NamingNote { get; private set; }

    // ---- The new person --------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial string GivenName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Initials { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Surname { get; set; } = string.Empty;

    /// <summary>The object name (<c>cn</c>); follows the rules until typed, an emptied field follows them again.</summary>
    [ObservableProperty]
    public partial string FullName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DisplayName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SamAccountName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string UpnPrefix { get; set; } = string.Empty;

    /// <summary>The forest's UPN suffixes and domain names, and a suffix outside them while a rule writes it.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> UpnSuffixes { get; private set; } = [];

    [ObservableProperty]
    public partial string UpnSuffix { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Mail { get; set; } = string.Empty;

    // ---- Account options -------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool AccountDisabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMustChangePassword), nameof(MustChangePassword))]
    public partial bool PasswordNeverExpires { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMustChangePassword), nameof(MustChangePassword))]
    public partial bool CannotChangePassword { get; set; }

    [ObservableProperty]
    public partial bool SmartCardRequired { get; set; }

    [ObservableProperty]
    public partial bool NotDelegated { get; set; }

    /// <summary>Off (and not choosable) when the password never expires or the user may not change it.</summary>
    public bool CanMustChangePassword => !PasswordNeverExpires && !CannotChangePassword;

    /// <summary><em>User must change password at next logon</em> (on by default).</summary>
    public bool MustChangePassword
    {
        get => _mustChange && CanMustChangePassword;
        set
        {
            if (CanMustChangePassword && _mustChange != value)
            {
                _mustChange = value;
                OnPropertyChanged();
                OnInputChanged();
            }
        }
    }

    [ObservableProperty]
    public partial bool HasExpiry { get; set; }

    /// <summary>The last day the account works (ADUC "End of").</summary>
    [ObservableProperty]
    public partial DateTime? ExpiryDate { get; set; }

    // ---- What is copied --------------------------------------------------------------------------------------

    public BulkObservableCollection<CopyAttributeViewModel> Attributes { get; } = [];

    public BulkObservableCollection<CopyGroupViewModel> Groups { get; } = [];

    public BulkObservableCollection<CopySkippedViewModel> Skipped { get; } = [];

    /// <summary>The findings of the template and of the account to create.</summary>
    public BulkObservableCollection<CopyUserMessage> Messages { get; } = [];

    /// <summary>A finding is an error: <em>Next</em> does not build a plan.</summary>
    [ObservableProperty]
    public partial bool HasErrors { get; private set; }

    /// <summary>Delay of the check while the operator types (tests use zero).</summary>
    internal TimeSpan ComputeDelay
    {
        get => _computeDebouncer.Delay;
        set => _computeDebouncer.Delay = value;
    }

    /// <summary>The pending check (tests await it).</summary>
    internal Task PendingComputation { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Reads the template on the window's DC, then fills the window. Never throws; a read that was stopped or failed can be
    /// run again from the status line.
    /// </summary>
    public override async Task InitializeAsync()
    {
        var session = Session;
        if (session is null)
        {
            UpdateLasting();
            return;
        }

        using var reading = Status.Begin(Localizer[L.CopyUser.Reading], new PageStatusLog(L.CopyUser.Reading));
        var token = reading.Token;
        try
        {
            var template = await Task.Run(() => _reader.ReadAsync(session, _sourceDn, token), token).ConfigureAwait(true);
            if (reading.IsEnded)
            {
                return;
            }

            if (!template.CanCopy)
            {
                _refused = template;
                ShowRefused();
                return;
            }

            var suffixes = await UpnFieldViewModel.ReadUpnSuffixesAsync(session, token).ConfigureAwait(true);
            var minimum = await ReadDomainMinimumAsync(session, token).ConfigureAwait(true);
            if (reading.IsEnded)
            {
                return;
            }

            Load(session, template, suffixes, minimum);
        }
        catch (OperationCanceledException)
        {
            if (reading.IsCancelling)
            {
                reading.CompleteAttention(
                    Localizer[L.CopyUser.ReadStopped], new PageStatusLog(L.CopyUser.ReadStopped),
                    new PageStatusAction(Localizer[L.Common.Retry], _readAgainCommand));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!reading.IsEnded)
            {
                var code = ResultCode.Of(ex);
                reading.CompleteError(
                    PageStatusText.Failure(Localizer[L.CopyUser.ReadFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                    new PageStatusLog(L.CopyUser.ReadFailed).WithCode(code),
                    new PageStatusAction(Localizer[L.Common.Retry], _readAgainCommand));
            }
        }
    }

    /// <summary>The container browser of the new account's place.</summary>
    [RelayCommand(CanExecute = nameof(CanEdit))]
    private async Task PickContainerAsync()
    {
        var session = Session;
        if (session is null)
        {
            return;
        }

        var picked = await Services.Dialogs.PickContainerAsync(session, ContainerDn).ConfigureAwait(true);
        if (picked is null || IsDisposed || !CanEdit || DistinguishedName.AreEqual(picked, ContainerDn))
        {
            return;
        }

        SetContainer(picked);
        SelectProfile(session);
        OnInputChanged();
    }

    protected override void OnSessionEnded()
    {
        _computeDebouncer.Cancel();
        IsComputing = false;

        // A read or a check that still runs says nothing any more; the line says for good that the session ended.
        Status.Operation?.Dispose();
        UpdateLasting();
        OnPropertyChanged(nameof(CanEdit));
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        RefreshTexts();
        ShowRefused();
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _computeDebouncer.Cancel();
            Status.Operation?.Dispose();
            Status.Front = null;
            ClosePreview();

            // The password and the template's data live only as long as the window.
            DiscardGeneratedPassword();
            ClearPasswordBoxes();
            PasswordInput = null;
            ConfirmPasswordInput = null;
            _template = null;
            _refused = null;
            _computation = null;
            Attributes.ReplaceAll([]);
            Groups.ReplaceAll([]);
            Skipped.ReplaceAll([]);
            Messages.ReplaceAll([]);
        }

        base.Dispose(disposing);
    }

    /// <summary>Flags only: no name, DN or value.</summary>
    public override string ToString() => $"Copy user ({Step}, loaded={IsTemplateLoaded}, generated password={HasGeneratedPassword})";

    // ---- Loading ---------------------------------------------------------------------------------------------

    private void Load(IDirectorySession session, UserCopyTemplate template, IReadOnlyList<string> suffixes, int? minimum)
    {
        _template = template;
        _domainMinimum = minimum;
        _refused = null;
        _unusable = null;
        TemplateName = template.Name;
        TemplateLogonName = template.SamAccountName;
        var parent = DistinguishedName.TryParse(template.DistinguishedName, out var dn) ? dn.Parent?.ToString() : null;
        TemplatePath = AddressResolver.ToDisplayPath(parent ?? string.Empty);

        _applying = true;
        try
        {
            AccountDisabled = template.Flags.Disabled;
            PasswordNeverExpires = template.Flags.PasswordNeverExpires;
            CannotChangePassword = template.Flags.CannotChangePassword;
            SmartCardRequired = template.Flags.SmartCardRequired;
            NotDelegated = template.Flags.NotDelegated;
            HasExpiry = template.ExpiresAt is not null;
            ExpiryDate = template.ExpiresAt is { } expires ? LastDayOf(expires) : null;
            SetContainer(parent ?? session.Info.DefaultNamingContext);
            _forestSuffixes = suffixes;
            SelectProfile(session);
            _defaultSuffix = UserCopyPolicy.UpnSuffixFor(
                template.UserPrincipalName, suffixes, _rules.UpnSuffix, session.Info.DomainDnsName, out _);
            ShowSuffix(_defaultSuffix);

            Attributes.ReplaceAll(template.Attributes.Select(a => new CopyAttributeViewModel(a, OnSelectionChanged)));
            Groups.ReplaceAll(GroupRows(template));
            Skipped.ReplaceAll(template.Skipped.Select(s => new CopySkippedViewModel(s)));
        }
        finally
        {
            _applying = false;
        }

        IsTemplateLoaded = true;
        RefreshTexts();
        UpdateLasting();
        NotifyCommands();
        ScheduleComputation();
    }

    /// <summary>The template cannot be copied: its findings, and why as the state of the window. Nothing without one.</summary>
    private void ShowRefused()
    {
        if (_refused is not { } template)
        {
            return;
        }

        TemplateName = DistinguishedName.TryParse(template.DistinguishedName, out var dn) && !dn.IsRoot ? dn.Leaf.Value : template.DistinguishedName;
        var messages = template.Issues
            .Select(i => new CopyUserMessage(i.Severity, Errors.TranslateIssue(i, Session?.Schema ?? OpenedSessionSchema)))
            .ToList();
        Messages.ReplaceAll(messages);
        HasErrors = true;
        var reason = messages.FirstOrDefault(m => m.Severity == IssueSeverity.Error)?.Text ?? string.Empty;
        var lead = Localizer.Format(L.CopyUser.CannotCopy, TemplateName);
        _unusable = PageStatus.Error(PageStatusText.Failure(lead, reason), new PageStatusLog(L.CopyUser.CannotCopy), canClose: false);
        UpdateLasting();
        NotifyCommands();
    }

    private IEnumerable<CopyGroupViewModel> GroupRows(UserCopyTemplate template)
    {
        // The primary group first (ADUC shows it apart); the others by name.
        if (template.PrimaryGroup is { } primary)
        {
            yield return new CopyGroupViewModel(primary, PathOf(primary.DistinguishedName), OnSelectionChanged);
        }

        foreach (var group in template.Groups)
        {
            yield return new CopyGroupViewModel(group, PathOf(group.DistinguishedName), OnSelectionChanged);
        }
    }

    private static string PathOf(string groupDn) =>
        DistinguishedName.TryParse(groupDn, out var dn) && dn.Parent is { } parent ? AddressResolver.ToDisplayPath(parent.ToString()) : string.Empty;

    private static async Task<int?> ReadDomainMinimumAsync(IDirectorySession session, CancellationToken cancellationToken)
    {
        try
        {
            var domain = await Task.Run(() => session.GetAsync(session.Info.DefaultNamingContext, ["minPwdLength"], cancellationToken), cancellationToken)
                .ConfigureAwait(true);
            return domain?.GetInt32("minPwdLength");
        }
        catch (DirectoryException)
        {
            return null;
        }
    }

    // ---- Where and how it is named ---------------------------------------------------------------------------

    private void SetContainer(string containerDn)
    {
        ContainerDn = containerDn;
        ContainerPath = AddressResolver.ToDisplayPath(containerDn);

        // The counter numbers belonged to the other place.
        _pins = new Dictionary<int, int>();
    }

    /// <summary>
    /// The naming part of the container's default user profile, else the last used one, else <em>Standardowy</em>. A profile
    /// that reads sheet columns has nothing to read them from here: <em>Standardowy</em> takes its place, with a note.
    /// </summary>
    private void SelectProfile(IDirectorySession session)
    {
        var kind = _template!.Kind;
        var profile = _profiles.Select(ObjectKind.User, ContainerDn, session.Info.DefaultNamingContext);
        _replacedProfileName = null;
        if (NeedsSheetColumns(profile, kind, session.Schema))
        {
            _replacedProfileName = profile.Name;
            profile = _profiles.BuiltIns(ObjectKind.User)[0];
        }

        _profileId = profile.Id;
        _rules = NamingOf(profile, kind);
        RefreshProfileTexts();
    }

    /// <summary>A rule of the profile reads a column of a sheet (<c>{$column:…}</c>).</summary>
    private static bool NeedsSheetColumns(BulkCreateProfile profile, ObjectKind kind, ISchemaCatalog schema) =>
        CreationPatternSet.Compile(RulesOf(profile), new PatternScope(kind, [], [], schema))
            .Errors.Any(e => e.Code == PatternErrorCode.UnknownColumn);

    /// <summary>The naming rules of a profile as the planner takes them (as the bulk creation wizard reads them).</summary>
    private static List<AttributeRule> RulesOf(BulkCreateProfile profile) =>
        [.. (profile.Rules ?? [])
            .Where(r => r is not null && r.Attribute.Trim().Length > 0 && r.Pattern.Trim().Length > 0)
            .Select(r => new AttributeRule(r.Attribute.Trim(), r.Pattern, r.OverridesColumn))];

    /// <summary>The rules and name options of a profile; its account options and groups are not taken.</summary>
    private static BulkCreateRules NamingOf(BulkCreateProfile profile, ObjectKind kind) => new()
    {
        Kind = kind,
        Attributes = RulesOf(profile),
        UpnSuffix = string.IsNullOrWhiteSpace(profile.UpnSuffix) ? null : profile.UpnSuffix.Trim(),
        MailDomain = string.IsNullOrWhiteSpace(profile.MailDomain) ? null : profile.MailDomain.Trim(),
        CounterMode = profile.CounterMode,
        ReuseRecycleBinNumbers = profile.ReuseRecycleBinNumbers,
        Collisions = profile.Collisions,
        SanitizeIdentifiers = profile.SanitizeIdentifiers,
        TruncateNames = profile.TruncateNames,
        AddPrimarySmtp = profile.AddPrimarySmtp,
        Phones = profile.Phones,
    };

    private void RefreshProfileTexts()
    {
        ProfileName = _profiles.Find(_profileId)?.Name ?? string.Empty;
        NamingNote = _replacedProfileName is { } replaced
            ? Localizer.Format(L.CopyUser.ProfileNeedsColumns, replaced, ProfileName)
            : null;
    }

    // ---- Inputs ----------------------------------------------------------------------------------------------

    partial void OnGivenNameChanged(string value) => OnInputChanged();

    partial void OnInitialsChanged(string value) => OnInputChanged();

    partial void OnSurnameChanged(string value) => OnInputChanged();

    partial void OnFullNameChanged(string value) => OnNameFieldChanged(ref _fullNameTyped, value);

    partial void OnDisplayNameChanged(string value) => OnNameFieldChanged(ref _displayNameTyped, value);

    partial void OnSamAccountNameChanged(string value) => OnNameFieldChanged(ref _samTyped, value);

    partial void OnUpnPrefixChanged(string value)
    {
        if (!_applying)
        {
            // A typed address is the whole logon name: no suffix is shown beside it.
            _applying = true;
            try
            {
                if (value.Contains('@', StringComparison.Ordinal))
                {
                    UpnSuffix = string.Empty;
                }
                else if (string.IsNullOrEmpty(UpnSuffix))
                {
                    ShowSuffix(_chosenSuffix ?? _computation?.UpnSuffix ?? _defaultSuffix);
                }
            }
            finally
            {
                _applying = false;
            }
        }

        OnNameFieldChanged(ref _upnTyped, value);
    }

    partial void OnMailChanged(string value) => OnNameFieldChanged(ref _mailTyped, value);

    partial void OnUpnSuffixChanged(string value)
    {
        // A list that is being replaced may pass no selection through: that is no choice.
        if (_applying || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        _chosenSuffix = value;

        // The picked suffix takes the place of the one of a typed address.
        var at = UpnPrefix.IndexOf('@', StringComparison.Ordinal);
        if (_upnTyped && at >= 0)
        {
            _applying = true;
            try
            {
                UpnPrefix = UpnPrefix[..at];
            }
            finally
            {
                _applying = false;
            }

            _upnTyped = UpnPrefix.Trim().Length > 0;
        }

        OnInputChanged();
    }

    partial void OnAccountDisabledChanged(bool value) => OnInputChanged();

    partial void OnPasswordNeverExpiresChanged(bool value) => OnInputChanged();

    partial void OnCannotChangePasswordChanged(bool value) => OnInputChanged();

    partial void OnSmartCardRequiredChanged(bool value) => OnInputChanged();

    partial void OnNotDelegatedChanged(bool value) => OnInputChanged();

    partial void OnHasExpiryChanged(bool value)
    {
        if (value && ExpiryDate is null && !_applying)
        {
            ExpiryDate = TimeZoneInfo.ConvertTime(Services.Time.GetUtcNow(), Services.Time.LocalTimeZone).Date.AddMonths(3);
        }

        OnInputChanged();
    }

    partial void OnExpiryDateChanged(DateTime? value) => OnInputChanged();

    private void OnNameFieldChanged(ref bool typed, string value)
    {
        if (_applying)
        {
            return;
        }

        typed = value.Trim().Length > 0;
        OnInputChanged();
    }

    private void OnSelectionChanged()
    {
        RefreshGroupNotes();
        UpdateSummary();
        OnInputChanged();
    }

    private void OnInputChanged()
    {
        if (!_applying)
        {
            ScheduleComputation();
        }
    }

    // ---- Computation -----------------------------------------------------------------------------------------

    /// <summary>A name is there to compute an account from.</summary>
    private bool HasPersonName => GivenName.Trim().Length > 0 || Surname.Trim().Length > 0 || (_fullNameTyped && FullName.Trim().Length > 0);

    private void ScheduleComputation()
    {
        if (_template is null || IsBusy || IsSessionEnded || Step != CopyUserStep.Details)
        {
            return;
        }

        if (!HasPersonName)
        {
            _computeDebouncer.Cancel();
            ClearComputation();
            return;
        }

        PendingComputation = _computeDebouncer.RunAsync(ComputeAsync);
    }

    private async Task ComputeAsync(CancellationToken token)
    {
        var session = Session;
        if (session is null || _template is null)
        {
            return;
        }

        // Whether a password is set is decided when the plan is made; until then the account is checked as one with a password.
        var request = BuildRequest(setPassword: true);
        IsComputing = true;
        try
        {
            var computation = await Task.Run(() => _planner.ComputeAsync(session, request, _lookups, null, token), token).ConfigureAwait(true);
            if (token.IsCancellationRequested || IsDisposed)
            {
                return;
            }

            Apply(computation);
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            if (!token.IsCancellationRequested && !IsDisposed)
            {
                ClearComputation();
                _checkFailed = true;
                var code = ResultCode.Of(ex);
                Status.Show(PageStatus.Attention(
                    PageStatusText.Failure(Localizer[L.CopyUser.CheckFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                    new PageStatusLog(L.CopyUser.CheckFailed).WithCode(code),
                    new PageStatusAction(Localizer[L.Common.Retry], _checkAgainCommand)));
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsComputing = false;
            }
        }
    }

    private UserCopyPerson BuildPerson() => new()
    {
        GivenName = GivenName.Trim(),
        Initials = Initials.Trim(),
        Surname = Surname.Trim(),
        Name = _fullNameTyped ? FullName.Trim() : null,
        DisplayName = _displayNameTyped ? DisplayName.Trim() : null,
        SamAccountName = _samTyped ? SamAccountName.Trim() : null,
        UserPrincipalName = _upnTyped ? UpnPrefix.Trim() : null,
        Mail = _mailTyped ? Mail.Trim() : null,
    };

    private UserCopyRequest BuildRequest(bool setPassword) => new()
    {
        Template = _template!,
        ContainerDn = ContainerDn,
        People = [BuildPerson()],
        Rules = _rules,
        UpnSuffixes = _forestSuffixes,
        UpnSuffix = _chosenSuffix,
        Flags = new UserCopyFlags(AccountDisabled, PasswordNeverExpires, CannotChangePassword, SmartCardRequired, NotDelegated),
        SetPassword = setPassword,
        MustChangeAtLogon = _mustChange,
        ExpiresAt = ChosenExpiry(),
        ExcludedAttributes = [.. Attributes.Where(a => !a.IsSelected).Select(a => a.Attribute)],
        GroupDns = [.. Groups.Where(g => g.CanSelect && g.IsSelected).Select(g => g.DistinguishedName)],
        PinnedNumbers = _pins,
        MaxParallelLookups = Services.Settings.Current.BatchMaxParallelism,
    };

    /// <summary>The expiry of the new account: the template's exact time while its day is unchanged, else the end of the day.</summary>
    private DateTimeOffset? ChosenExpiry()
    {
        if (!HasExpiry || ExpiryDate is not { } date)
        {
            return null;
        }

        if (_template?.ExpiresAt is { } original && LastDayOf(original) == date.Date)
        {
            return original;
        }

        var midnight = DateTime.SpecifyKind(date.Date.AddDays(1), DateTimeKind.Unspecified);
        return new DateTimeOffset(midnight, Services.Time.LocalTimeZone.GetUtcOffset(midnight));
    }

    /// <summary>The local day an expiry time ends ("End of" of ADUC: midnight at the start of the next day).</summary>
    private DateTime LastDayOf(DateTimeOffset expires) =>
        TimeZoneInfo.ConvertTime(expires.AddTicks(-1), Services.Time.LocalTimeZone).Date;

    /// <summary>The computed names in the fields that follow the rules, the copied values and the findings.</summary>
    private void Apply(UserCopyComputation computation)
    {
        _computation = computation;
        _pins = computation.Bulk.Numbers;
        if (_checkFailed && !Status.IsWorking)
        {
            _checkFailed = false;
            Status.Clear();
        }

        var row = computation.Rows[0].Row;
        _applying = true;
        try
        {
            if (!_fullNameTyped)
            {
                FullName = row.Value(Attr.Cn) ?? string.Empty;
            }

            if (!_displayNameTyped)
            {
                DisplayName = row.Value(Attr.DisplayName) ?? string.Empty;
            }

            if (!_samTyped)
            {
                SamAccountName = row.Value(Attr.SamAccountName) ?? string.Empty;
            }

            var upn = row.Value(Attr.UserPrincipalName) ?? string.Empty;
            var at = upn.LastIndexOf('@');
            if (!_upnTyped)
            {
                UpnPrefix = at < 0 ? upn : upn[..at];
            }

            if (!_mailTyped)
            {
                Mail = row.Value(Attr.Mail) ?? string.Empty;
            }

            if (!(_upnTyped && UpnPrefix.Contains('@', StringComparison.Ordinal)))
            {
                // What the account gets: a rule may write a whole address, whatever was picked.
                ShowSuffix(at >= 0 ? upn[(at + 1)..] : _chosenSuffix ?? computation.UpnSuffix);
            }
        }
        finally
        {
            _applying = false;
        }

        UpdateNewValues();
        UpdateMessages();
    }

    /// <summary>No name yet, or the check failed: the computed fields empty and only the template's findings.</summary>
    private void ClearComputation()
    {
        _computation = null;
        IsComputing = false;
        _applying = true;
        try
        {
            if (!_fullNameTyped)
            {
                FullName = string.Empty;
            }

            if (!_displayNameTyped)
            {
                DisplayName = string.Empty;
            }

            if (!_samTyped)
            {
                SamAccountName = string.Empty;
            }

            if (!_upnTyped)
            {
                UpnPrefix = string.Empty;
            }

            if (!_mailTyped)
            {
                Mail = string.Empty;
            }
        }
        finally
        {
            _applying = false;
        }

        UpdateNewValues();
        UpdateMessages();
    }

    /// <summary>
    /// Shows <paramref name="suffix"/>. The list is the forest's; one outside it (a rule writes a whole address) is shown with
    /// it for as long as it is shown, and never counts as known (the planner's warning stays). Called while <c>_applying</c>.
    /// </summary>
    private void ShowSuffix(string suffix)
    {
        var known = _forestSuffixes.FirstOrDefault(s => string.Equals(s, suffix, StringComparison.OrdinalIgnoreCase));
        IReadOnlyList<string> shown = suffix.Length == 0 || known is not null ? _forestSuffixes : [.. _forestSuffixes, suffix];
        if (!shown.SequenceEqual(UpnSuffixes, StringComparer.Ordinal))
        {
            UpnSuffixes = shown;
        }

        UpnSuffix = known ?? suffix;
    }

    // ---- Texts -----------------------------------------------------------------------------------------------

    /// <summary>Every text of the rows, in the current language.</summary>
    private void RefreshTexts()
    {
        if (_template is null)
        {
            return;
        }

        var schema = Session?.Schema ?? OpenedSessionSchema;
        RefreshProfileTexts();
        foreach (var attribute in Attributes)
        {
            attribute.Label = Localizer.AttributeName(attribute.Attribute, schema);
            attribute.TemplateValue = Display(attribute.Attribute, attribute.Source.Values, schema);
        }

        foreach (var skipped in Skipped)
        {
            skipped.Label = Localizer.AttributeName(skipped.Attribute, schema);
            skipped.Reason = Localizer[L.CopyUser.SkipReason(skipped.Skipped.Reason)];
        }

        RefreshGroupNotes();
        UpdateNewValues();
        UpdateMessages();
        UpdateSummary();
    }

    private void RefreshGroupNotes()
    {
        var domainUsers = _template?.DomainUsersDn is { } dn && DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot
            ? parsed.Leaf.Value
            : "Domain Users";
        foreach (var group in Groups)
        {
            var notes = new List<string>();
            if (group.IsPrimary)
            {
                var key = !group.CanSelect ? L.CopyUser.PrimaryGroupAlways
                    : !group.IsSelected ? L.CopyUser.PrimaryGroupUnchecked
                    : _template!.IsDomainUsersMember ? L.CopyUser.PrimaryGroupSetMember
                    : L.CopyUser.PrimaryGroupSet;
                notes.Add(Localizer.Format(key, domainUsers));
            }

            if (group.IsPrivileged)
            {
                notes.Add(Localizer[L.CopyUser.PrivilegedGroup]);
            }

            group.Note = notes.Count == 0 ? null : string.Join(" ", notes);
        }
    }

    /// <summary>The value the new account gets for every copied attribute, and the note of a folder that stays the template's.</summary>
    private void UpdateNewValues()
    {
        var schema = Session?.Schema ?? OpenedSessionSchema;
        var row = _computation?.Rows[0];
        foreach (var attribute in Attributes)
        {
            attribute.Note = null;
            if (row is null)
            {
                attribute.NewValue = string.Empty;
                continue;
            }

            // A rule of the naming profile or a typed value wins over the template's.
            var computed = row.Row.Values.FirstOrDefault(v => string.Equals(v.Attribute, attribute.Attribute, StringComparison.OrdinalIgnoreCase)
                && v.Source is BulkValueSource.Pattern or BulkValueSource.Fixed or BulkValueSource.Edited or BulkValueSource.Frozen);
            var copied = row.Attributes.FirstOrDefault(a => string.Equals(a.Attribute, attribute.Attribute, StringComparison.OrdinalIgnoreCase));
            var values = computed?.Values ?? copied?.Values;

            // The manager is written through F3's column, so it is not among the row's copied values: the one that was found.
            if (values is null && attribute.IsSelected && string.Equals(attribute.Attribute, Attr.Manager, StringComparison.OrdinalIgnoreCase)
                && row.Row.ManagerDn is { } manager)
            {
                values = [manager];
            }

            attribute.NewValue = values is null ? string.Empty : Display(attribute.Attribute, values, schema);
            if (copied is not null && computed is null && IsFolder(attribute.Attribute)
                && copied.Values.SequenceEqual(attribute.Source.Values, StringComparer.OrdinalIgnoreCase))
            {
                attribute.Note = Localizer.Format(L.CopyUser.SameFolder, attribute.Label);
            }
        }
    }

    private static bool IsFolder(string attribute) =>
        string.Equals(attribute, Attr.HomeDirectory, StringComparison.OrdinalIgnoreCase)
        || string.Equals(attribute, Attr.ProfilePath, StringComparison.OrdinalIgnoreCase);

    private string Display(string attribute, IReadOnlyList<string> values, ISchemaCatalog? schema)
    {
        if (string.Equals(attribute, Attr.LogonHours, StringComparison.OrdinalIgnoreCase)
            && values.Count > 0 && LogonHours.TryParseHex(values[0], out var hours))
        {
            return LogonHoursText.Describe(hours, Localizer, Services.Time.LocalTimeZone, Services.Time.GetUtcNow());
        }

        if (schema?.FindAttribute(attribute)?.Syntax == AttributeSyntax.DistinguishedName)
        {
            return string.Join("; ", values.Select(v => DistinguishedName.TryParse(v, out var dn) && !dn.IsRoot ? dn.Leaf.Value : v));
        }

        return string.Join("; ", values);
    }

    /// <summary>The template's findings, the check's and the copy's, errors first.</summary>
    private void UpdateMessages()
    {
        if (_template is null)
        {
            return;
        }

        var schema = Session?.Schema ?? OpenedSessionSchema;
        var issues = new List<ValidationIssue>(_template.Issues);
        if (_computation is { } computation)
        {
            issues.AddRange(computation.Issues);
            foreach (var row in computation.Rows)
            {
                issues.AddRange(row.Row.Issues);
                issues.AddRange(row.Issues);
            }
        }

        var messages = issues
            .Select(i => new CopyUserMessage(i.Severity, Errors.TranslateIssue(i, schema)))
            .Concat(Attributes.Where(a => a.Note is not null).Select(a => new CopyUserMessage(IssueSeverity.Warning, a.Note!)))
            .Distinct()
            .OrderByDescending(m => m.Severity)
            .ToList();
        Messages.ReplaceAll(messages);
        HasErrors = messages.Any(m => m.Severity == IssueSeverity.Error);
    }

    private void UpdateSummary() => Status.SetIdle(_template is null
        ? null
        : Localizer.Format(
            L.CopyUser.Summary,
            TemplateName,
            Attributes.Count(a => a.IsSelected).ToString(Localizer.Culture),
            Groups.Count(g => g.CanSelect && g.IsSelected).ToString(Localizer.Culture)));

    /// <summary>
    /// The state of the window that lasts: its session ended, there is none, or the template cannot be copied. None while the
    /// plan is shown: the line is the preview's then, which says itself that its session ended.
    /// </summary>
    private void UpdateLasting() => Status.SetLasting(Preview is not null
        ? null
        : SessionEndedStatus
            ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null)
            ?? _unusable);

    private void NotifyCommands()
    {
        PickContainerCommand.NotifyCanExecuteChanged();
        GeneratePasswordCommand.NotifyCanExecuteChanged();
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
    }

    partial void OnStepChanged(CopyUserStep value) => NotifyCommands();

    partial void OnIsBusyChanged(bool value) => NotifyCommands();
}
