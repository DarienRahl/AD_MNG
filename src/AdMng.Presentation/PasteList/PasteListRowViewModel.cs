using AdMng.Core.PasteList;
using AdMng.Core.Schema;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Presentation.PasteList;

/// <summary>What became of one row of a pasted list (docs/dev/p3-paste-list.md 1 and 7).</summary>
public enum PasteListRowState
{
    /// <summary>Not looked up (yet): no result, the lookup was stopped, or nothing could be searched.</summary>
    NotChecked,

    Found,

    /// <summary>Several objects: the operator chooses; nothing is chosen for them.</summary>
    Ambiguous,

    NotFound,

    NotValid,

    OtherDomain,
}

/// <summary>Texts of one object that the rows of the list and of the basket show.</summary>
internal static class PasteListText
{
    /// <summary>The canonical path of the container of an object ("contoso.test/Firma/IT"); empty when unknown.</summary>
    public static string Location(string distinguishedName) =>
        Dn.TryParse(distinguishedName, out var dn) && dn.Parent is { IsRoot: false } parent
            ? AddressResolver.ToDisplayPath(parent.ToString())
            : string.Empty;
}

/// <summary>
/// One object that matched an entry, with a check box for the operator (none checked: nothing is chosen for them). Holds
/// values, so <see cref="ToString"/> names the kind only.
/// </summary>
public sealed partial class PasteListCandidateViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly ISchemaCatalog? _schema;
    private readonly Action? _checkedChanged;

    internal PasteListCandidateViewModel(ListMatch match, ILocalizer localizer, ISchemaCatalog? schema, Action? checkedChanged)
    {
        Item = match.Item;
        MatchedAttributes = match.Attributes;
        _localizer = localizer;
        _schema = schema;
        _checkedChanged = checkedChanged;
    }

    public BasketItem Item { get; }

    /// <summary>The picture of the object (the lock state is not read, and a group counts as a security group).</summary>
    public ObjectIcon Icon => ObjectIcons.For(Item.Kind, Item.IsDisabled, locked: false);

    /// <summary>The LDAP names of the attributes that matched the entry.</summary>
    public IReadOnlyList<string> MatchedAttributes { get; }

    /// <summary>The operator chose this candidate (only an ambiguous row has a choice).</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    /// <summary>The row number that found this object first, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SameObjectText))]
    public partial int? SameAsRow { get; internal set; }

    public string Name => Item.Name;

    public string TypeText => _localizer.ObjectKindName(Item.Kind);

    public string LogonName => Item.LogonName ?? string.Empty;

    public string Upn => Item.Upn ?? string.Empty;

    public string Mail => Item.Mail ?? string.Empty;

    public string Department => Item.Department ?? string.Empty;

    public string EmployeeId => Item.EmployeeId ?? string.Empty;

    public bool IsDisabled => Item.IsDisabled;

    /// <summary>Where the object lies (the canonical path of its container).</summary>
    public string Location => PasteListText.Location(Item.DistinguishedName);

    /// <summary>"Matched by: User logon name" – which attributes of the object the entry matched.</summary>
    public string MatchedByText => _localizer.Format(
        L.PasteList.MatchedBy, string.Join(", ", MatchedAttributes.Select(a => _localizer.AttributeName(a, _schema))));

    public string SameObjectText => SameAsRow is { } row ? _localizer.Format(L.PasteList.SameAsRow, row) : string.Empty;

    /// <summary>
    /// What a screen reader says for the check box of the candidate: what tells namesakes apart – the name, the type, the
    /// logon name (else the UPN or the address), a disabled account and the location.
    /// </summary>
    public string AccessibleName => string.Join(", ", new[]
    {
        Name,
        TypeText,
        LogonName.Length > 0 ? LogonName : Upn.Length > 0 ? Upn : Mail,
        IsDisabled ? _localizer[L.PasteList.DisabledAccount] : string.Empty,
        Location,
    }.Where(text => text.Length > 0));

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(MatchedByText));
        OnPropertyChanged(nameof(SameObjectText));
        OnPropertyChanged(nameof(AccessibleName));
    }

    partial void OnIsCheckedChanged(bool value) => _checkedChanged?.Invoke();

    public override string ToString() => $"PasteListCandidate({Item.Kind})";
}

/// <summary>
/// One entry of the list: its state and the objects it matched. Holds what the operator typed and directory values, so
/// <see cref="ToString"/> names the row number and the state only.
/// </summary>
public sealed partial class PasteListRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly Action _choiceChanged;

    internal PasteListRowViewModel(int number, ListEntry entry, ILocalizer localizer, Action choiceChanged)
    {
        Number = number;
        Entry = entry;
        _localizer = localizer;
        _choiceChanged = choiceChanged;
    }

    /// <summary>1-based position in the list (the row the "same object as row n" note names).</summary>
    public int Number { get; }

    public ListEntry Entry { get; }

    /// <summary>The entry as typed.</summary>
    public string EntryText => Entry.Text;

    /// <summary>"3 times" when the list holds the entry more than once, else empty.</summary>
    public string RepeatText => Entry.Count > 1 ? _localizer.Format(L.PasteList.Repeat, Entry.Count) : string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(IsFound), nameof(IsAmbiguous), nameof(Match), nameof(CandidatesNote))]
    public partial PasteListRowState State { get; private set; }

    public string StatusText => _localizer[StateKey(State)];

    public bool IsFound => State == PasteListRowState.Found;

    public bool IsAmbiguous => State == PasteListRowState.Ambiguous;

    /// <summary>The objects that matched: one for a found row, several (at most 50) for an ambiguous one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Match), nameof(CandidatesNote))]
    public partial IReadOnlyList<PasteListCandidateViewModel> Candidates { get; private set; } = [];

    /// <summary>The object of a found row, else null.</summary>
    public PasteListCandidateViewModel? Match => State == PasteListRowState.Found && Candidates.Count > 0 ? Candidates[0] : null;

    /// <summary>All objects that matched, also those beyond the candidates.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CandidatesNote))]
    public partial int TotalCount { get; private set; }

    /// <summary>Says when not all matches are listed.</summary>
    public string CandidatesNote =>
        TotalCount > Candidates.Count ? _localizer.Format(L.PasteList.CandidatesShown, Candidates.Count, TotalCount) : string.Empty;

    /// <summary>The row that found the same object first (a found row only).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SameObjectText))]
    public partial int? SameAsRow { get; internal set; }

    public string SameObjectText => SameAsRow is { } row ? _localizer.Format(L.PasteList.SameAsRow, row) : string.Empty;

    /// <summary>A found row, or an ambiguous one with a checked candidate.</summary>
    public bool HasChosen => State == PasteListRowState.Found
        || (State == PasteListRowState.Ambiguous && Candidates.Any(c => c.IsChecked));

    /// <summary>What "Add to basket" takes from this row.</summary>
    internal IEnumerable<BasketItem> ChosenItems => State switch
    {
        PasteListRowState.Found => Candidates.Take(1).Select(c => c.Item),
        PasteListRowState.Ambiguous => Candidates.Where(c => c.IsChecked).Select(c => c.Item),
        _ => [],
    };

    internal void Apply(ListLookupResult result, ISchemaCatalog? schema)
    {
        Candidates = [.. result.Matches.Select(m => new PasteListCandidateViewModel(m, _localizer, schema, _choiceChanged))];
        TotalCount = result.TotalCount;
        SameAsRow = null;
        State = result.Status switch
        {
            ListLookupStatus.Found => PasteListRowState.Found,
            ListLookupStatus.Ambiguous => PasteListRowState.Ambiguous,
            ListLookupStatus.NotValid => PasteListRowState.NotValid,
            ListLookupStatus.OtherDomain => PasteListRowState.OtherDomain,
            _ => PasteListRowState.NotFound,
        };
    }

    /// <summary>Back to <em>not checked</em>: the result of an earlier lookup goes.</summary>
    internal void Reset()
    {
        if (State == PasteListRowState.NotChecked)
        {
            return;
        }

        // The state first: a found row without candidates would have nothing to show.
        State = PasteListRowState.NotChecked;
        Candidates = [];
        TotalCount = 0;
        SameAsRow = null;
    }

    internal void RefreshTexts()
    {
        OnPropertyChanged(nameof(RepeatText));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(CandidatesNote));
        OnPropertyChanged(nameof(SameObjectText));
        foreach (var candidate in Candidates)
        {
            candidate.RefreshTexts();
        }
    }

    internal static string StateKey(PasteListRowState state) => state switch
    {
        PasteListRowState.Found => L.PasteList.StateFound,
        PasteListRowState.Ambiguous => L.PasteList.StateAmbiguous,
        PasteListRowState.NotFound => L.PasteList.StateNotFound,
        PasteListRowState.NotValid => L.PasteList.StateNotValid,
        PasteListRowState.OtherDomain => L.PasteList.StateOtherDomain,
        _ => L.PasteList.StateNotChecked,
    };

    public override string ToString() => $"PasteListRow({Number}, {State})";
}
