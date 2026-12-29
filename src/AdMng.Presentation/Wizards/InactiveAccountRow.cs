using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Model;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// One account of the inactive accounts wizard (docs/dev/p3-inactive-wizard.md 4, 8): what was read, why it is not checked
/// by default, and its box. It holds directory values, so <see cref="ToString"/> names the reasons and flags only; it lives
/// only as long as the window.
/// </summary>
/// <remarks>A box the operator set stays while the reasons of the row stay (design note 4).</remarks>
public sealed partial class InactiveAccountRow : ObservableObject
{
    private readonly Action<InactiveAccountRow> _includedChanged;
    private readonly TimeZoneInfo _timeZone;
    private QuarantineRuleOptions _options;
    private bool? _choice;

    internal InactiveAccountRow(
        QuarantineAccount account,
        QuarantineRuleOptions options,
        ILocalizer localizer,
        TimeZoneInfo timeZone,
        Action<InactiveAccountRow> includedChanged)
    {
        Account = account;
        _options = options;
        _timeZone = timeZone;
        _includedChanged = includedChanged;
        Reasons = QuarantineRules.ReasonsOf(account, options);
        Path = Core.Ldap.DistinguishedName.TryParse(account.DistinguishedName, out var dn) && dn.Parent is { } parent
            ? AddressResolver.ToDisplayPath(parent.ToString())
            : string.Empty;
        RefreshTexts(localizer);
    }

    /// <summary>The account as read last.</summary>
    internal QuarantineAccount Account { get; private set; }

    public string DistinguishedName => Account.DistinguishedName;

    public string Name => Account.Name;

    public string? DisplayName => Account.DisplayName;

    public string? SamAccountName => Account.SamAccountName;

    public ObjectKind Kind => Account.Kind;

    /// <summary><c>operatingSystem</c> of a computer.</summary>
    public string? OperatingSystem => Account.OperatingSystem;

    public bool IsDisabled => Account.Status.IsDisabled;

    /// <summary>The replicated last logon (<c>lastLogonTimestamp</c>), for sorting; null = never.</summary>
    public DateTimeOffset? LastLogon => Account.Status.LastLogon;

    /// <summary>The newest logon of the domain controllers; null until they were read, or when none had one.</summary>
    public DateTimeOffset? ExactLastLogon => Account.ExactLastLogon;

    public DateTimeOffset? Created => Account.Status.Created;

    /// <summary>The container ("contoso.test/Firma/IT").</summary>
    public string Path { get; }

    /// <summary>Why the account is not checked by default (whatever the switches say).</summary>
    public QuarantineReasons Reasons { get; private set; }

    /// <summary>
    /// The one DC asked for <see cref="ExactLastLogon"/> because the domain's list could not be read (other DCs may have a
    /// later logon), else null. Set with the value, before the texts are built.
    /// </summary>
    internal string? ExactLastLogonOnlyServer { get; set; }

    /// <summary>The second read did not find the account any more (deleted, moved or no longer offered).</summary>
    public bool IsGone { get; private set; }

    /// <summary>Checked by default and by <em>Select suggested</em> (never a privileged or protected account).</summary>
    public bool IsSuggested => !IsGone && QuarantineRules.IsSuggested(Reasons, _options);

    /// <summary>The row has a box.</summary>
    public bool CanInclude => !IsGone;

    /// <summary>The next plan takes the account.</summary>
    public bool IsIncluded
    {
        get => CanInclude && (_choice ?? IsSuggested);
        set
        {
            if (!CanInclude || IsIncluded == value)
            {
                return;
            }

            _choice = value;
            OnPropertyChanged();
            _includedChanged(this);
        }
    }

    [ObservableProperty]
    public partial string TypeText { get; private set; } = string.Empty;

    /// <summary>The date of <see cref="LastLogon"/>, or "never".</summary>
    [ObservableProperty]
    public partial string LastLogonText { get; private set; } = string.Empty;

    /// <summary>Empty until the domain controllers were read, then the moment or "never".</summary>
    [ObservableProperty]
    public partial string ExactLastLogonText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string CreatedText { get; private set; } = string.Empty;

    /// <summary>"Disabled" for a disabled account, else empty.</summary>
    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    /// <summary>The reasons in words, or that the account is gone.</summary>
    [ObservableProperty]
    public partial string ReasonsText { get; private set; } = string.Empty;

    /// <summary>The switches or the days changed: the reasons again; a box set by the operator stays while they stay.</summary>
    internal void Evaluate(QuarantineRuleOptions options, ILocalizer localizer)
    {
        _options = options;
        SetReasons(QuarantineRules.ReasonsOf(Account, options));
        RefreshTexts(localizer);
        NotifyIncluded();
    }

    /// <summary>The exact last logon of the domain controllers was read.</summary>
    internal void SetExactLastLogon(DateTimeOffset? exactLastLogon, ILocalizer localizer)
    {
        Account = Account.WithExactLastLogon(exactLastLogon);
        Evaluate(_options, localizer);
        OnPropertyChanged(nameof(ExactLastLogon));
    }

    /// <summary>
    /// What the second read found (design note 6): the row shows it and the box is cleared. A gone account has no box.
    /// </summary>
    internal void Update(QuarantineAccount? fresh, ILocalizer localizer)
    {
        if (fresh is null)
        {
            IsGone = true;
        }
        else
        {
            // The exact logon read for the listed account counts for the fresh read too.
            Account = Account.HasExactLastLogon && !fresh.HasExactLastLogon
                ? fresh.WithExactLastLogon(Account.ExactLastLogon)
                : fresh;
            SetReasons(QuarantineRules.ReasonsOf(Account, _options));
        }

        _choice = false;
        RefreshTexts(localizer);
        NotifyIncluded();
        OnPropertyChanged(nameof(IsGone));
        OnPropertyChanged(nameof(IsDisabled));
        OnPropertyChanged(nameof(LastLogon));
    }

    /// <summary><em>Select suggested</em> (null) or <em>Clear</em> (false).</summary>
    internal void SetChoice(bool? choice)
    {
        _choice = choice;
        OnPropertyChanged(nameof(IsIncluded));
    }

    internal void RefreshTexts(ILocalizer localizer)
    {
        var culture = localizer.Culture;
        TypeText = localizer.ObjectKindName(Kind);
        LastLogonText = Account.Status.LastLogon is { } logon
            ? Local(logon).ToString("d", culture)
            : localizer[L.Quarantine.LogonNever];
        ExactLastLogonText = !Account.HasExactLastLogon
            ? string.Empty
            : QuarantineLogonText.Exact(localizer, Account.ExactLastLogon is { } exact ? Local(exact) : null, ExactLastLogonOnlyServer);
        CreatedText = Created is { } created ? Local(created).ToString("d", culture) : string.Empty;
        StateText = IsDisabled ? localizer[L.Quarantine.Disabled] : string.Empty;
        ReasonsText = IsGone
            ? localizer[L.Quarantine.Gone]
            : string.Join("; ", Enum.GetValues<QuarantineReasons>()
                .Where(r => r != QuarantineReasons.None && Reasons.HasFlag(r))
                .Select(r => localizer[L.Quarantine.ReasonKey(r)]));
    }

    private void SetReasons(QuarantineReasons reasons)
    {
        if (reasons == Reasons)
        {
            return;
        }

        _choice = null;
        Reasons = reasons;
        OnPropertyChanged(nameof(Reasons));
    }

    private void NotifyIncluded()
    {
        OnPropertyChanged(nameof(CanInclude));
        OnPropertyChanged(nameof(IsSuggested));
        OnPropertyChanged(nameof(IsIncluded));
    }

    private DateTime Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, _timeZone).DateTime;

    /// <summary>The reasons and flags; no name, DN or logon name.</summary>
    public override string ToString() =>
        $"Inactive account row (reasons={Reasons}, included={IsIncluded}, disabled={IsDisabled}, gone={IsGone})";
}
