using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Renaming;
using AdMng.Core.Batch.UpnSuffixes;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.BulkCreate;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// "Surname change" of one user or inetOrgPerson (docs/dev/p3-wizards.md 3, 9): the new surname (and optionally given name)
/// lead to proposed values, one <see cref="NameFieldViewModel"/> each, which can be edited and switched off. The proposals
/// keep the account's format or follow the naming rules of the F3 profile of its container. <em>Next</em> reads the account
/// again and builds the change plan (nothing is planned from values that changed meanwhile: the proposals are renewed and
/// checked again), which the preview executes and undoes.
/// </summary>
/// <remarks>
/// Uniqueness of the logon name and the addresses is checked in the whole forest (the global catalog of the window's DC when
/// the forest has several domains), <c>cn</c> in the container and <c>sAMAccountName</c> in the domain. Nothing is saved in
/// the settings (not the profile used).
/// </remarks>
public sealed partial class SurnameChangeViewModel : PlanWizardViewModel
{
    private readonly INameChangePlanner _planner;
    private readonly ForestCatalog _catalog;
    private readonly BulkCreateProfileStore _profiles;
    private readonly string _userDn;

    private NameChangeAccount? _account;
    private NameChangeRules? _rules;
    private string _profileName = string.Empty;

    // An account that cannot be changed (kept to say why in the language of now) and why, as the state that lasts.
    private NameChangeAccount? _refused;
    private PageStatus? _unusable;

    public SurnameChangeViewModel(
        DialogServices services, BatchEngines engines, INameChangePlanner planner, IDirectoryConnector? connector, string distinguishedName)
        : base(services, engines)
    {
        _planner = planner ?? throw new ArgumentNullException(nameof(planner));
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        _userDn = distinguishedName;
        _catalog = new ForestCatalog(connector, services.Time);
        _profiles = new BulkCreateProfileStore(services.Settings, services.Localizer);
        RefreshModes();
        UpdateLasting();
    }

    public override string WindowTitle => _account is { } account
        ? Localizer.Format(L.Wizards.SurnameWindowTitle, account.Name)
        : Localizer[L.Wizards.SurnameTitle];

    public override bool IsReady => _account is not null;

    // ---- Inputs ----------------------------------------------------------------------------------------------

    /// <summary>The new surname; empty keeps the current one.</summary>
    [ObservableProperty]
    public partial string NewSurname { get; set; } = string.Empty;

    /// <summary>The new given name; empty keeps the current one.</summary>
    [ObservableProperty]
    public partial string NewGivenName { get; set; } = string.Empty;

    /// <summary>How the values are proposed (keep the account's format by default).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsesNamingRules))]
    public partial NameChangeMode Mode { get; set; }

    public bool UsesNamingRules => Mode == NameChangeMode.NamingRules;

    [ObservableProperty]
    public partial IReadOnlyList<Option<NameChangeMode>> Modes { get; private set; } = [];

    /// <summary>"Naming profile: Standard" - the profile whose rules the second mode uses.</summary>
    [ObservableProperty]
    public partial string ProfileText { get; private set; } = string.Empty;

    // ---- The values ------------------------------------------------------------------------------------------

    /// <summary>One row per value, in the order of <see cref="NameChangeField"/>.</summary>
    public BulkObservableCollection<NameFieldViewModel> Fields { get; } = [];

    /// <summary><em>Keep the old address as an alias</em> (on by default).</summary>
    [ObservableProperty]
    public partial bool KeepOldAddress { get; set; } = true;

    /// <summary>The account has a current address, so there is an old one to keep.</summary>
    [ObservableProperty]
    public partial bool HasCurrentAddress { get; private set; }

    /// <summary>How far the new logon name and address are checked for uniqueness; null when neither is written.</summary>
    [ObservableProperty]
    public partial string? ScopeNote { get; private set; }

    private protected override string ReadingKey => L.Wizards.SurnameReading;

    private protected override PageStatus? UnusableStatus => _unusable;

    private protected override bool HasSomethingToPlan => Fields.Any(f => f.IsApplied);

    /// <summary>The global catalog was needed and opened (tests).</summary>
    internal ForestCatalog Catalog => _catalog;

    private bool HasNewName => _account is { } account
        && (IsNewValue(NewSurname, account.Surname) || IsNewValue(NewGivenName, account.GivenName));

    /// <summary>Flags only: no name, DN or value.</summary>
    public override string ToString() => $"Surname change ({Step}, loaded={IsReady}, mode={Mode}, applied={Fields.Count(f => f.IsApplied)})";

    // ---- Reading ---------------------------------------------------------------------------------------------

    private protected override async Task LoadAsync(IDirectorySession session, OperationScope reading, CancellationToken cancellationToken)
    {
        var parent = DistinguishedName.TryParse(_userDn, out var dn) ? dn.Parent?.ToString() : null;
        var profile = _profiles.Select(ObjectKind.User, parent ?? session.Info.DefaultNamingContext, session.Info.DefaultNamingContext);
        var now = Services.Time.GetUtcNow();
        var rules = NameChangeRules.Compile(BulkCreateProfileStore.NamingRules(profile, ObjectKind.User), ObjectKind.User, session.Schema, now);
        var account = await Task.Run(
            () => NameChangeReader.ReadAsync(session, _userDn, rules.ReferencedAttributes, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, reading))
        {
            return;
        }

        if (!account.CanChange)
        {
            ShowRefused(account);
            return;
        }

        if (account.Kind != ObjectKind.User)
        {
            rules = NameChangeRules.Compile(BulkCreateProfileStore.NamingRules(profile, account.Kind), account.Kind, session.Schema, now);
        }

        _account = account;
        _rules = rules;
        _profileName = profile.Name;
        HasCurrentAddress = account.PrimaryAddress is not null;
        Fields.ReplaceAll(Enum.GetValues<NameChangeField>().Select(field => new NameFieldViewModel(field, OnFieldChanged)));
        RefreshLabels();
        Renew();
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(IsReady));
        NotifyCommands();
    }

    private protected override void ResetData()
    {
        _account = null;
        _rules = null;
        _refused = null;
        _unusable = null;
        _profileName = string.Empty;
        ProfileText = string.Empty;
        HasCurrentAddress = false;
        ScopeNote = null;
        Fields.ReplaceAll([]);
        Status.SetIdle(null);
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(IsReady));
        NotifyCommands();
    }

    private protected override Task ReadContextAsync(IDirectorySession session)
    {
        _catalog.Changed += OnCatalogChanged;
        _catalog.Open(session);
        return _catalog.Opened;
    }

    private protected override void Release()
    {
        _catalog.Changed -= OnCatalogChanged;
        _catalog.Dispose();
        ScopeNote = null;
    }

    private void OnCatalogChanged(object? sender, EventArgs e) => UpdateScopeNote();

    // The account cannot be changed: why, as the state of the window. Nothing to plan from it.
    private void ShowRefused(NameChangeAccount account)
    {
        _refused = account;
        var name = DistinguishedName.TryParse(account.DistinguishedName, out var dn) && !dn.IsRoot ? dn.Leaf.Value : account.DistinguishedName;
        var reason = account.Issues.Where(i => i.Severity == IssueSeverity.Error)
            .Select(i => Errors.TranslateIssue(i, Session?.Schema ?? OpenedSessionSchema))
            .FirstOrDefault();
        var lead = Localizer.Format(L.Wizards.SurnameCannotChange, name);
        _unusable = PageStatus.Error(
            PageStatusText.Failure(lead, reason), new PageStatusLog(L.Wizards.SurnameCannotChange), canClose: false);
        UpdateLasting();
    }

    // ---- The proposals ---------------------------------------------------------------------------------------

    partial void OnNewSurnameChanged(string value) => OnInputChanged();

    partial void OnNewGivenNameChanged(string value) => OnInputChanged();

    partial void OnModeChanged(NameChangeMode value) => OnInputChanged();

    partial void OnKeepOldAddressChanged(bool value) => Error = null;

    private void OnInputChanged()
    {
        Error = null;
        Renew();
    }

    // The proposals from the account as read and the names as typed. Without a new name nothing is to change, so the naming
    // rules are not used either: they would propose to rewrite the account's values as they are.
    private void Renew()
    {
        if (_account is not { } account || _rules is not { } rules)
        {
            return;
        }

        var mode = HasNewName ? Mode : NameChangeMode.KeepFormat;
        var proposal = NameChangeProposer.Propose(account, new NameChangeInput(NewSurname, NewGivenName, mode, rules));
        foreach (var field in Fields)
        {
            field.Propose(proposal[field.Field]);
        }

        UpdateTexts();
    }

    private void OnFieldChanged()
    {
        Error = null;
        UpdateTexts();
    }

    // What follows from the values: the notes, the summary, the scope note and whether Next can be pressed.
    private void UpdateTexts()
    {
        if (_account is not { } account)
        {
            return;
        }

        var newName = HasNewName;
        foreach (var field in Fields)
        {
            field.Note = NoteOf(field, account, newName);
        }

        ProfileText = Localizer.Format(L.Wizards.SurnameProfile, _profileName);
        var applied = Fields.Count(f => f.IsApplied);
        Status.SetIdle(!newName && applied == 0
            ? Localizer[L.Wizards.SurnameEnterName]
            : Localizer.Format(L.Wizards.SurnameSummary, applied));
        UpdateScopeNote();
        NextCommand.NotifyCanExecuteChanged();
    }

    private string? NoteOf(NameFieldViewModel field, NameChangeAccount account, bool newName)
    {
        var notes = new List<string>(2);
        var isName = field.Field is NameChangeField.Surname or NameChangeField.GivenName;
        if (!field.IsTyped && !isName)
        {
            if (field.Origin == NameChangeOrigin.Unchanged && newName)
            {
                notes.Add(Localizer[L.Wizards.NoteNoOldName]);
            }
            else if (field.Origin == NameChangeOrigin.AlreadyNew)
            {
                notes.Add(Localizer[L.Wizards.NoteAlreadyNew]);
            }
            else if (field.Origin == NameChangeOrigin.Rule)
            {
                notes.Add(Localizer[L.Wizards.NoteFromRules]);
            }
            else if (field.Origin == NameChangeOrigin.None && field.Current.Length == 0)
            {
                notes.Add(Localizer[L.Wizards.NoteNoCurrent]);
            }
        }

        if (field.Field == NameChangeField.Mail && account.MailDiffersFromPrimary)
        {
            notes.Add(Localizer[L.Wizards.NoteMailDiffers]);
        }

        if (field.Field == NameChangeField.SamAccountName && field.CanApply)
        {
            notes.Add(field.IsApplied
                ? Localizer[DisplayNames.IssueKey(WizardIssueCodes.NameChangeSamAccountName)]
                : Localizer[L.Wizards.NoteSamOff]);
        }

        return notes.Count == 0 ? null : string.Join(" ", notes);
    }

    private void UpdateScopeNote()
    {
        var written = Fields.Any(f => f.IsApplied && f.Field is NameChangeField.UserPrincipalName or NameChangeField.Mail);
        if (!written || (!_catalog.IsRead && !_catalog.IsConnecting) || IsDisposed || IsSessionEnded || Session is not { } session)
        {
            ScopeNote = null;
            return;
        }

        ScopeNote = _catalog.IsConnecting
            ? Localizer[L.Wizards.ScopeConnecting]
            : _catalog.ScopeText(Localizer, session, _catalog.Reader is not null);
    }

    // ---- Next ------------------------------------------------------------------------------------------------

    // The proposals keep the suffix; a typed logon name must have one too, or the account would lose it.
    private protected override string? InputProblem()
    {
        var logonName = Fields.FirstOrDefault(f => f.Field == NameChangeField.UserPrincipalName);
        if (logonName?.Chosen is not { } typed || UpnSuffixRules.SuffixOf(typed) is not null)
        {
            return null;
        }

        if (UpnSuffixRules.SuffixOf(logonName.Current) is { } suffix)
        {
            return Localizer.Format(L.Wizards.SurnameUpnNeedsSuffix, suffix);
        }

        // A logon name that has no suffix now keeps that form; an account without a logon name gets a full one.
        return logonName.Current.Length == 0 ? Localizer[L.Wizards.SurnameUpnNeedsAt] : null;
    }

    private protected override async Task<WizardPlan?> BuildPlanAsync(
        IDirectorySession session, OperationScope checking, CancellationToken cancellationToken)
    {
        var forest = await _catalog.GetReaderAsync(cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (_account is not { } account || _rules is not { } rules || IsStale(session, checking))
        {
            return null;
        }

        // Read again: nothing is planned from values that changed since the window read them.
        var fresh = await Task.Run(
            () => NameChangeReader.ReadAsync(session, _userDn, rules.ReferencedAttributes, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, checking))
        {
            return null;
        }

        if (!fresh.CanChange)
        {
            ResetData();
            ShowRefused(fresh);
            return null;
        }

        if (!fresh.HasSameValues(account))
        {
            _account = fresh;
            HasCurrentAddress = fresh.PrimaryAddress is not null;
            Renew();
            OnPropertyChanged(nameof(WindowTitle));
            checking.CompleteAttention(
                Localizer[L.Wizards.SurnameAccountChanged], new PageStatusLog(L.Wizards.SurnameAccountChanged));
            return null;
        }

        var choice = BuildChoice();
        var options = new PlanningOptions
        {
            ForestReader = forest,
            MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism,
        };
        var title = Localizer.Format(L.Wizards.SurnameWindowTitle, account.Name);
        var plan = await Task.Run(
            () => _planner.PlanAsync(session, fresh, choice, options, title, null, cancellationToken), cancellationToken).ConfigureAwait(true);

        var notes = new List<string>(2);
        if (choice.UserPrincipalName is not null || choice.Mail is not null)
        {
            notes.Add(_catalog.SearchedScopeText(Localizer, session, plan, forest is not null));
        }

        if (choice.Mail is not null)
        {
            notes.Add(Localizer[L.MailAddresses.ExchangeNote]);
        }

        return new WizardPlan(plan, title, notes);
    }

    private NameChangeChoice BuildChoice()
    {
        string? Chosen(NameChangeField field) => Fields.First(f => f.Field == field).Chosen;
        return new NameChangeChoice
        {
            Surname = Chosen(NameChangeField.Surname),
            GivenName = Chosen(NameChangeField.GivenName),
            DisplayName = Chosen(NameChangeField.DisplayName),
            FullName = Chosen(NameChangeField.FullName),
            UserPrincipalName = Chosen(NameChangeField.UserPrincipalName),
            Mail = Chosen(NameChangeField.Mail),
            SamAccountName = Chosen(NameChangeField.SamAccountName),
            KeepOldAddress = KeepOldAddress,
        };
    }

    // ---- Texts -----------------------------------------------------------------------------------------------

    private protected override void RefreshTexts()
    {
        RefreshModes();
        RefreshLabels();
        if (_refused is { } refused)
        {
            ShowRefused(refused);
        }

        UpdateTexts();
    }

    private void RefreshModes()
    {
        var chosen = Mode;
        Modes =
        [
            new(NameChangeMode.KeepFormat, Localizer[L.Wizards.ModeKey(NameChangeMode.KeepFormat)]),
            new(NameChangeMode.NamingRules, Localizer[L.Wizards.ModeKey(NameChangeMode.NamingRules)]),
        ];
        Mode = chosen;

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(Mode));
    }

    private void RefreshLabels()
    {
        var schema = Session?.Schema ?? OpenedSessionSchema;
        foreach (var field in Fields)
        {
            field.Label = Localizer.AttributeName(AttributeOf(field.Field), schema);
        }
    }

    private static string AttributeOf(NameChangeField field) => field switch
    {
        NameChangeField.Surname => Attr.Sn,
        NameChangeField.GivenName => Attr.GivenName,
        NameChangeField.DisplayName => Attr.DisplayName,
        NameChangeField.FullName => Attr.Cn,
        NameChangeField.UserPrincipalName => Attr.UserPrincipalName,
        NameChangeField.Mail => Attr.Mail,
        NameChangeField.SamAccountName => Attr.SamAccountName,
        _ => throw new ArgumentOutOfRangeException(nameof(field), field, null),
    };

    private static bool IsNewValue(string typed, string? current) =>
        typed.Trim() is { Length: > 0 } value && !string.Equals(value, current, StringComparison.Ordinal);
}
