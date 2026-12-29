using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Model;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// One account of the delete after quarantine (docs/dev/p3-inactive-delete.md 4, 8): what was read, why it has no box or why
/// <em>Select all eligible</em> does not check it, and its box (nothing is checked after <em>Find</em>). It holds directory
/// values, so <see cref="ToString"/> names the reasons and flags only; it lives only as long as the window.
/// </summary>
public sealed partial class QuarantineDeleteRow : ObservableObject
{
    private readonly Action<QuarantineDeleteRow> _includedChanged;
    private readonly TimeZoneInfo _timeZone;
    private bool _childrenAllowed;
    private bool _included;

    internal QuarantineDeleteRow(
        QuarantineDeleteCandidate candidate,
        bool childrenAllowed,
        ILocalizer localizer,
        TimeZoneInfo timeZone,
        Action<QuarantineDeleteRow> includedChanged)
    {
        Candidate = candidate;
        _childrenAllowed = childrenAllowed;
        _timeZone = timeZone;
        _includedChanged = includedChanged;
        Blocks = QuarantineDeleteRules.BlocksOf(candidate);
        Path = Core.Ldap.DistinguishedName.TryParse(candidate.DistinguishedName, out var dn) && dn.Parent is { } parent
            ? AddressResolver.ToDisplayPath(parent.ToString())
            : string.Empty;
        RefreshTexts(localizer);
    }

    /// <summary>The account as read last.</summary>
    internal QuarantineDeleteCandidate Candidate { get; private set; }

    public string DistinguishedName => Candidate.DistinguishedName;

    public string Name => Candidate.Account.Name;

    public string? DisplayName => Candidate.Account.DisplayName;

    public string? SamAccountName => Candidate.Account.SamAccountName;

    public ObjectKind Kind => Candidate.Account.Kind;

    /// <summary>The container ("contoso.test/Firma/Kwarantanna").</summary>
    public string Path { get; }

    /// <summary>The date of the wizard's note.</summary>
    public DateOnly NotedOn => Candidate.NoteDate;

    /// <summary>The replicated last logon (<c>lastLogonTimestamp</c>), for sorting; null = never.</summary>
    public DateTimeOffset? LastLogon => Candidate.Account.Status.LastLogon;

    /// <summary>The newest logon of the domain controllers; null until they were read, or when none had one.</summary>
    public DateTimeOffset? ExactLastLogon => Candidate.Account.ExactLastLogon;

    /// <summary>The objects below the account.</summary>
    public int ChildCount => Candidate.Children.Count;

    /// <summary>Why the account has no box; <see cref="QuarantineDeleteBlocks.None"/> when it can have one.</summary>
    public QuarantineDeleteBlocks Blocks { get; private set; }

    /// <summary>
    /// The one DC asked for <see cref="ExactLastLogon"/> because the domain's list could not be read (other DCs may have a
    /// later logon), else null. Set with the value, before the texts are built.
    /// </summary>
    internal string? ExactLastLogonOnlyServer { get; set; }

    /// <summary>The second read did not find the account in the quarantine as listed any more.</summary>
    public bool IsGone { get; private set; }

    public bool IsServiceAccount => QuarantineRules.IsServiceAccount(Candidate.Account);

    /// <summary>
    /// The row has a box: nothing keeps the account, and one with child objects only while <em>Also delete child objects</em>
    /// is on.
    /// </summary>
    public bool CanInclude => !IsGone && Blocks == QuarantineDeleteBlocks.None && (ChildCount == 0 || _childrenAllowed);

    /// <summary><em>Select all eligible</em> checks it: a box and no remark (no service account, no child objects).</summary>
    public bool IsEligible => CanInclude && ChildCount == 0 && !IsServiceAccount;

    /// <summary>The next plan takes the account.</summary>
    public bool IsIncluded
    {
        get => CanInclude && _included;
        set
        {
            if (!CanInclude || _included == value)
            {
                return;
            }

            _included = value;
            OnPropertyChanged();
            _includedChanged(this);
        }
    }

    [ObservableProperty]
    public partial string TypeText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string NotedOnText { get; private set; } = string.Empty;

    /// <summary>The date of <see cref="LastLogon"/>, or "never".</summary>
    [ObservableProperty]
    public partial string LastLogonText { get; private set; } = string.Empty;

    /// <summary>Empty until the domain controllers were read, then the moment or "never".</summary>
    [ObservableProperty]
    public partial string ExactLastLogonText { get; private set; } = string.Empty;

    /// <summary>"Computer: 1, BitLocker Recovery Information: 2"; empty without child objects.</summary>
    [ObservableProperty]
    public partial string ChildrenText { get; private set; } = string.Empty;

    /// <summary>Why there is no box, why it is not checked by <em>Select all eligible</em>, or that the account is gone.</summary>
    [ObservableProperty]
    public partial string ReasonsText { get; private set; } = string.Empty;

    /// <summary><em>Also delete child objects</em> was switched: a row with child objects gets or loses its box (unchecked).</summary>
    internal void AllowChildren(bool allowed, ILocalizer localizer)
    {
        _childrenAllowed = allowed;
        if (ChildCount == 0)
        {
            return;
        }

        _included = false;
        RefreshTexts(localizer);
        NotifyIncluded();
    }

    /// <summary>
    /// A second read found the account as listed: its values (the exact last logon among them) are shown; the box stays.
    /// </summary>
    internal void Refresh(QuarantineDeleteCandidate fresh, ILocalizer localizer)
    {
        Apply(fresh);
        RefreshTexts(localizer);
        NotifyIncluded();
        NotifyValues();
    }

    /// <summary>
    /// A second read found something else (design note 5): the row shows it and the box is cleared. A gone account has no box.
    /// </summary>
    internal void Update(QuarantineDeleteCandidate? fresh, ILocalizer localizer)
    {
        if (fresh is null)
        {
            IsGone = true;
            OnPropertyChanged(nameof(IsGone));
        }
        else
        {
            Apply(fresh);
        }

        _included = false;
        RefreshTexts(localizer);
        NotifyIncluded();
        NotifyValues();
    }

    internal void SetChoice(bool included)
    {
        _included = included && CanInclude;
        OnPropertyChanged(nameof(IsIncluded));
    }

    internal void RefreshTexts(ILocalizer localizer)
    {
        var culture = localizer.Culture;
        TypeText = localizer.ObjectKindName(Kind);
        NotedOnText = NotedOn.ToString("d", culture);
        LastLogonText = LastLogon is { } logon ? Local(logon).ToString("d", culture) : localizer[L.Quarantine.LogonNever];
        ExactLastLogonText = !Candidate.Account.HasExactLastLogon
            ? string.Empty
            : QuarantineLogonText.Exact(localizer, ExactLastLogon is { } exact ? Local(exact) : null, ExactLastLogonOnlyServer);
        ChildrenText = string.Join(", ", Candidate.Children
            .GroupBy(c => c.Kind)
            .OrderBy(g => g.Key)
            .Select(g => $"{localizer.ObjectKindName(g.Key)}: {g.Count().ToString(culture)}"));
        ReasonsText = string.Join("; ", Reasons(localizer));
    }

    private IEnumerable<string> Reasons(ILocalizer localizer)
    {
        if (IsGone)
        {
            yield return localizer[L.Quarantine.Delete.Gone];
            yield break;
        }

        foreach (var block in Enum.GetValues<QuarantineDeleteBlocks>())
        {
            if (block != QuarantineDeleteBlocks.None && Blocks.HasFlag(block))
            {
                yield return localizer[L.Quarantine.Delete.BlockKey(block)];
            }
        }

        if (Blocks != QuarantineDeleteBlocks.None)
        {
            yield break;
        }

        if (IsServiceAccount)
        {
            yield return localizer[L.Quarantine.Delete.RemarkServiceAccount];
        }

        if (ChildCount > 0)
        {
            yield return localizer[_childrenAllowed ? L.Quarantine.Delete.RemarkChildren : L.Quarantine.Delete.RemarkChildrenSwitch];
        }
    }

    private void Apply(QuarantineDeleteCandidate fresh)
    {
        // The exact logon read for the listed account counts for the fresh read too.
        Candidate = Candidate.Account.HasExactLastLogon && !fresh.Account.HasExactLastLogon
            ? fresh.WithExactLastLogon(Candidate.Account.ExactLastLogon)
            : fresh;
        Blocks = QuarantineDeleteRules.BlocksOf(Candidate);
    }

    private void NotifyIncluded()
    {
        OnPropertyChanged(nameof(CanInclude));
        OnPropertyChanged(nameof(IsEligible));
        OnPropertyChanged(nameof(IsIncluded));
    }

    private void NotifyValues()
    {
        OnPropertyChanged(nameof(Blocks));
        OnPropertyChanged(nameof(LastLogon));
        OnPropertyChanged(nameof(ExactLastLogon));
        OnPropertyChanged(nameof(NotedOn));
        OnPropertyChanged(nameof(ChildCount));
    }

    private DateTime Local(DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, _timeZone).DateTime;

    /// <summary>The reasons and flags; no name, DN or logon name.</summary>
    public override string ToString() =>
        $"Quarantined account row (blocks={Blocks}, included={IsIncluded}, children={ChildCount}, gone={IsGone})";
}
