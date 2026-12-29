using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Core.Model;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// One person of the card walk (design note docs/dev/phase3-card-assignment.md D3, D10, D12, D13): who it is, the current
/// values of the card attribute, the card this walk assigned and the walk's choices for it. The state, its pill, the markers
/// and the card text follow from them, and <see cref="ToAssignment"/> is what the row asks the planner for.
/// </summary>
/// <remarks>
/// <para>"The same card" is the planner's rule (D13): two values are the same card when they share a key of
/// <see cref="CardUidKeyer"/> (any format, separator, case or padding). So the row is <em>Already holds</em> exactly when the
/// planner would make it a no-op, and the preview cannot contradict the walk. The duplicate check against other objects is
/// <see cref="Check"/>, set by the walk from its in-memory index (holders other than this person, by objectGUID).</para>
/// <para>Everything here is directory data held in memory while the window is open (rule 1): <see cref="ToString"/> names
/// the row number and the state only.</para>
/// </remarks>
public sealed partial class CardPersonRowViewModel : ObservableObject
{
    private const string MarkerSeparator = " · ";

    private static readonly string[] DerivedProperties =
    [
        nameof(State), nameof(StateText), nameof(PillKind), nameof(CardText), nameof(Markers), nameof(MarkerTexts),
        nameof(MarkersText), nameof(NeedsAttention), nameof(StoredAs), nameof(OtherValues), nameof(CanKeepOldCard),
        nameof(CanStoreInChosenFormat), nameof(HasScan), nameof(KeepOldCard), nameof(StoreInChosenFormat), nameof(Skipped),
        nameof(Replaced), nameof(MovedFrom), nameof(IsMissing), nameof(IsNotAllowed), nameof(IsLeftOut),
    ];

    private readonly ILocalizer _localizer;

    // The operator's choices; each takes effect only while it applies (KeepOldCard, StoreInChosenFormat).
    private bool _keepOldCard;
    private bool _storeInChosenFormat;

    /// <param name="localizer">The texts of the window.</param>
    /// <param name="index">The person's position in the walk (0-based, list order).</param>
    /// <param name="distinguishedName">The DN of the selection; the name shown until the person is read is its RDN value.</param>
    public CardPersonRowViewModel(ILocalizer localizer, int index, string distinguishedName)
    {
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        Index = index;
        DistinguishedName = distinguishedName;
        Name = Core.Ldap.DistinguishedName.TryParse(distinguishedName, out var dn) && !dn.IsRoot ? dn.Name : distinguishedName;
    }

    /// <summary>The position in the walk (0-based, list order).</summary>
    public int Index { get; }

    /// <summary>
    /// The position shown (1-based): "3 of 50", "row 5", and the plan's <c>SourceRow</c>, which is 1-based like
    /// <see cref="ObjectPlan.SourceRow"/> of the bulk planner and the CSV import (the preview shows <c>#N</c>).
    /// </summary>
    public int Number => Index + 1;

    public string DistinguishedName { get; private set; }

    /// <summary>Set when the person was read; the plan resolves the person by it (D13).</summary>
    public Guid? ObjectGuid { get; private set; }

    public ObjectKind Kind { get; private set; } = ObjectKind.Unknown;

    public string Name { get; private set; }

    public string Login { get; private set; } = string.Empty;

    public string Department { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    /// <summary>The person was read (<see cref="SetPerson"/>).</summary>
    public bool IsRead { get; private set; }

    /// <summary>The person could not be read (deleted, no access): left out, shown as <em>Not found</em>.</summary>
    public bool IsMissing { get; private set; }

    /// <summary>
    /// The classes of this account do not allow the card attribute (an attribute outside the static class chains, read
    /// provisionally; docs/dev/phase3-card-lookup.md T5): left out, shown as <em>Skipped</em> with the reason.
    /// </summary>
    public bool IsNotAllowed { get; private set; }

    /// <summary>The walk leaves the person out whatever the operator does: not found, or the attribute not allowed.</summary>
    public bool IsLeftOut => IsMissing || IsNotAllowed;

    /// <summary>The current values of the card attribute (read with the person; read again after an attribute change).</summary>
    public IReadOnlyList<string> CurrentValues { get; private set; } = [];

    /// <summary>The card attribute is single-valued: a card replaces the value (<em>current → new</em>), never adds one.</summary>
    public bool IsSingleValued { get; private set; }

    /// <summary>The card this walk assigned, or null.</summary>
    public CardScan? Scan { get; private set; }

    public bool HasScan => Scan is not null;

    /// <summary>The duplicate check of <see cref="Scan"/> (D12).</summary>
    public CardCheck Check { get; private set; } = CardCheck.Pending;

    /// <summary><em>Skip</em> left the person out.</summary>
    public bool Skipped { get; private set; }

    /// <summary>The scan replaced another scan of this walk (<em>Replaced</em>, counted by the summary).</summary>
    public bool Replaced { get; private set; }

    /// <summary>The name of the person of this walk the card was moved from (<em>Move it here</em>), or null.</summary>
    public string? MovedFrom { get; private set; }

    /// <summary>
    /// <em>Keep the old card too</em> (D10): the card is added to the other values. True only while it applies
    /// (<see cref="CanKeepOldCard"/>: a multi-valued attribute with other values); the choice is kept and counts again once it
    /// applies again (the values read again).
    /// </summary>
    public bool KeepOldCard => _keepOldCard && CanKeepOldCard;

    /// <summary>
    /// <em>Store in the chosen format</em> (D10): the person's own card is rewritten in the walk's format. True only while it
    /// applies (<see cref="CanStoreInChosenFormat"/>): after an <em>Apply</em> that renders the card as the stored text, or a
    /// read that finds the new text stored, the row already holds the card and asks for no rewrite of a value into itself (a
    /// no-op for the planner, D13). The choice is kept and counts again once the stored text differs from the value.
    /// </summary>
    public bool StoreInChosenFormat => _storeInChosenFormat && CanStoreInChosenFormat;

    /// <summary>The person the next scan is for (the walk keeps one current row at most).</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>Briefly true after the Last line named this row.</summary>
    [ObservableProperty]
    public partial bool IsHighlighted { get; set; }

    /// <summary>
    /// The stored value that is the scanned card in another (or the same) format, or null (D10). A copy that already is the
    /// value comes first: rewriting another copy of the same card would store the value twice.
    /// </summary>
    public string? StoredAs => Scan is { } scan
        ? CurrentValues.FirstOrDefault(v => string.Equals(v, scan.Value, StringComparison.Ordinal))
            ?? CurrentValues.FirstOrDefault(v => SameCard(v, scan.Value))
        : null;

    /// <summary>The current values that are not the scanned card: replaced by default, kept by <em>Keep the old card too</em>.</summary>
    public IReadOnlyList<string> OtherValues => Scan is { } scan ? [.. CurrentValues.Where(v => !SameCard(v, scan.Value))] : CurrentValues;

    public CardRowState State
    {
        get
        {
            if (Skipped || IsLeftOut)
            {
                return CardRowState.Skipped;
            }

            if (Scan is null)
            {
                return CurrentValues.Count > 0 ? CardRowState.HasCard : CardRowState.Waiting;
            }

            if (StoredAs is not null && !StoreInChosenFormat)
            {
                return CardRowState.AlreadyHolds;
            }

            return Check.Kind switch
            {
                CardCheckKind.Pending => CardRowState.Checking,
                CardCheckKind.InUse => CardRowState.InUse,
                CardCheckKind.Failed => CardRowState.NotChecked,
                _ => CardRowState.Scanned,
            };
        }
    }

    /// <summary>The word of the pill (<em>Not found</em> for a person that could not be read).</summary>
    public string StateText => IsMissing ? _localizer[L.Cards.StateNotFound] : _localizer[CardWalkText.StateKey(State)];

    /// <summary>The picture of the pill: the state is never told by colour alone.</summary>
    public StatusPillKind PillKind => CardWalkText.PillKind(State);

    /// <summary><em>In use</em> or <em>Not checked</em>: counted as "needs attention" by the summary (D15).</summary>
    public bool NeedsAttention => State is CardRowState.InUse or CardRowState.NotChecked;

    /// <summary>
    /// The card column: the value to store; <em>current → new</em> when it replaces the one value of a single-valued
    /// attribute or rewrites the person's own card; the stored value for <em>Already holds</em> (no change, D10); the current
    /// values for <em>Has a card</em>.
    /// </summary>
    public string CardText
    {
        get
        {
            if (Scan is not { } scan)
            {
                return string.Join(", ", CurrentValues);
            }

            if (StoredAs is { } stored)
            {
                return StoreInChosenFormat ? _localizer.Format(L.Cards.ValueChange, stored, scan.Value) : stored;
            }

            return IsSingleValued && OtherValues is [var current, ..]
                ? _localizer.Format(L.Cards.ValueChange, current, scan.Value)
                : scan.Value;
        }
    }

    /// <summary>The markers in the note's order: typed, replaced, replaces or the card count, moved from, digits only, unusual length.</summary>
    public IReadOnlyList<CardMarker> Markers
    {
        get
        {
            if (Scan is not { } scan)
            {
                return [];
            }

            var markers = new List<CardMarker>();
            if (scan.IsTyped)
            {
                markers.Add(new CardMarker(CardMarkerKind.TypedByHand));
            }

            if (Replaced)
            {
                markers.Add(new CardMarker(CardMarkerKind.Replaced));
            }

            if (!IsSingleValued && StoredAs is null && OtherValues is { Count: > 0 } others)
            {
                markers.Add(KeepOldCard
                    ? new CardMarker(CardMarkerKind.Cards, (others.Count + 1).ToString(CultureInfo.InvariantCulture))
                    : new CardMarker(CardMarkerKind.Replaces, string.Join(", ", others)));
            }

            if (MovedFrom is { } movedFrom)
            {
                markers.Add(new CardMarker(CardMarkerKind.MovedFrom, movedFrom));
            }

            if (scan.DigitsOnly)
            {
                markers.Add(new CardMarker(CardMarkerKind.DigitsOnly));
            }

            if (scan.UnusualLength)
            {
                markers.Add(new CardMarker(CardMarkerKind.UnusualLength));
            }

            return markers;
        }
    }

    /// <summary>The markers as words.</summary>
    public IReadOnlyList<string> MarkerTexts => [.. Markers.Select(m => CardWalkText.MarkerText(_localizer, m))];

    /// <summary>The markers in one line ("Typed by hand · Replaces 0A0B0C0D").</summary>
    public string MarkersText => string.Join(MarkerSeparator, MarkerTexts);

    /// <summary><em>Keep the old card too</em> applies: a card that replaces other values of a multi-valued attribute.</summary>
    public bool CanKeepOldCard => Scan is not null && !IsSingleValued && StoredAs is null && OtherValues.Count > 0;

    /// <summary><em>Store in the chosen format</em> applies: the person holds this card in another format.</summary>
    public bool CanStoreInChosenFormat =>
        Scan is { } scan && StoredAs is { } stored && !string.Equals(stored, scan.Value, StringComparison.Ordinal);

    /// <summary>The walk visits the row: it waits for a card, or has one and <em>Also people who already have a card</em> is on.</summary>
    public bool AwaitsCard(bool includePeopleWithCard) =>
        State == CardRowState.Waiting || (includePeopleWithCard && State == CardRowState.HasCard);

    /// <summary>The person as read (the DN may differ from the selection's after a rename).</summary>
    public void SetPerson(CardPersonInfo person)
    {
        ArgumentNullException.ThrowIfNull(person);
        ObjectGuid = person.ObjectGuid;
        Kind = person.Kind;
        DistinguishedName = person.DistinguishedName;
        Name = person.Name;
        Login = person.Login;
        Department = person.Department;
        Title = person.Title;
        IsRead = true;
        IsMissing = false;
        OnPropertyChanged(string.Empty);
    }

    /// <summary>
    /// The person could not be read: left out of the walk and of the plan. Whether their classes allowed the attribute was a
    /// fact of an earlier read, so it goes too.
    /// </summary>
    public void MarkNotFound()
    {
        IsMissing = true;
        IsNotAllowed = false;
        Changed();
    }

    /// <summary>Whether the classes of this account allow the card attribute (after the read; T5).</summary>
    public void SetAllowed(bool allowed)
    {
        IsNotAllowed = !allowed;
        Changed();
    }

    /// <summary>The current values of the card attribute and whether it is single-valued (after the read, D3, D9, D14).</summary>
    public void SetCurrentValues(IReadOnlyList<string> values, bool singleValued)
    {
        ArgumentNullException.ThrowIfNull(values);
        CurrentValues = [.. values];
        IsSingleValued = singleValued;
        OnPropertyChanged(nameof(CurrentValues));
        OnPropertyChanged(nameof(IsSingleValued));
        Changed();
    }

    /// <summary>
    /// Assigns a card of this walk (a good scan, a confirmed <em>Replace</em> or <em>Move it here</em>). The row actions of an
    /// earlier card (<em>Keep the old card too</em>, <em>Store in the chosen format</em>) start again from the default, and
    /// a <see cref="Skip"/> is undone.
    /// </summary>
    public void Assign(CardScan scan, CardCheck check, bool replaced = false, string? movedFrom = null)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(check);
        Scan = scan;
        Check = check;
        Replaced = replaced;
        MovedFrom = movedFrom;
        _keepOldCard = false;
        _storeInChosenFormat = false;
        Skipped = false;
        Changed();
    }

    /// <summary>The duplicate check of the card (the index arrived, failed, or was read again).</summary>
    public void SetCheck(CardCheck check)
    {
        Check = check ?? throw new ArgumentNullException(nameof(check));
        Changed();
    }

    /// <summary>The card in a new output format (after <em>Apply</em>, D8): the bytes and the raw text stay.</summary>
    public void Rerender(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (Scan is { } scan)
        {
            Scan = scan with { Value = value };
            Changed();
        }
    }

    /// <summary>
    /// The card of this walk read again in another input format (D6: <em>It sends decimal</em>, and <em>Undo last scan</em> for
    /// a card that step kept without bytes): the bytes and the value change; the walk's choices and the check stay (the walk
    /// checks the new value).
    /// </summary>
    public void Rescan(CardScan scan)
    {
        Scan = scan ?? throw new ArgumentNullException(nameof(scan));
        Changed();
    }

    /// <summary><em>Remove card</em>: the walk's card and its choices are dropped (back to <em>Waiting</em> or <em>Has a card</em>).</summary>
    public void RemoveCard()
    {
        Scan = null;
        Check = CardCheck.Pending;
        Replaced = false;
        MovedFrom = null;
        _keepOldCard = false;
        _storeInChosenFormat = false;
        Changed();
    }

    /// <summary><em>Skip</em>: the person is left out (the card, if any, stays for <see cref="Unskip"/>).</summary>
    public void Skip()
    {
        Skipped = true;
        Changed();
    }

    /// <summary>The person takes part again (made current deliberately).</summary>
    public void Unskip()
    {
        Skipped = false;
        Changed();
    }

    /// <summary><em>Keep the old card too</em> (only where <see cref="CanKeepOldCard"/>; elsewhere ignored, also for single-valued attributes).</summary>
    public void SetKeepOldCard(bool keep)
    {
        _keepOldCard = keep && CanKeepOldCard;
        Changed();
    }

    /// <summary><em>Store in the chosen format</em> (only where <see cref="CanStoreInChosenFormat"/>; elsewhere ignored).</summary>
    public void SetStoreInChosenFormat(bool store)
    {
        _storeInChosenFormat = store && CanStoreInChosenFormat;
        Changed();
    }

    /// <summary>What <em>Undo last scan</em> needs to put the row back (D3).</summary>
    public CardRowSnapshot Capture() => new(Scan, Check, Skipped, Replaced, MovedFrom, _keepOldCard, _storeInChosenFormat);

    /// <summary>Puts the row back as it was when <paramref name="snapshot"/> was taken (the values read stay).</summary>
    public void Restore(CardRowSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Scan = snapshot.Scan;
        Check = snapshot.Check;
        Skipped = snapshot.Skipped;
        Replaced = snapshot.Replaced;
        MovedFrom = snapshot.MovedFrom;
        _keepOldCard = snapshot.KeepOldCard;
        _storeInChosenFormat = snapshot.StoreInChosenFormat;
        Changed();
    }

    /// <summary>
    /// The row's request to the planner (D13), or null when there is nothing to plan: no card of this walk, skipped, the person
    /// not read, or its classes not allowing the attribute. <em>Already holds</em> rows go too (the planner makes them a no-op
    /// with its own note), and so do <em>In use</em> ones (the preview shows them as errors, D12). The markers go as warning
    /// codes; <em>2 cards</em> is the planner's own warning, and <em>Replaces</em> shows in the preview's before → after.
    /// </summary>
    public ValueAssignment? ToAssignment()
    {
        if (Scan is not { } scan || ObjectGuid is not { } guid || Skipped || IsLeftOut)
        {
            return null;
        }

        var codes = new List<string>();
        if (scan.IsTyped)
        {
            codes.Add(CardIssueCodes.TypedByHand);
        }

        if (Replaced)
        {
            codes.Add(CardIssueCodes.Replaced);
        }

        if (MovedFrom is not null)
        {
            codes.Add(CardIssueCodes.Moved);
        }

        if (scan.DigitsOnly)
        {
            codes.Add(CardIssueCodes.DigitsOnly);
        }

        if (scan.UnusualLength)
        {
            codes.Add(CardIssueCodes.UnusualLength);
        }

        var assignment = new ValueAssignment(guid, DistinguishedName, scan.Value, Number) { WarningCodes = codes };
        if (StoreInChosenFormat && StoredAs is { } stored)
        {
            return assignment with { Kind = ValueAssignmentKind.Rewrite, RewriteOf = stored };
        }

        return KeepOldCard ? assignment with { Kind = ValueAssignmentKind.Add } : assignment;
    }

    /// <summary>The texts again, in the window's language (after a language change).</summary>
    public void RefreshTexts() => Changed();

    /// <summary>The row number and the state only (rule 1).</summary>
    public override string ToString() => $"Card row {Number} {{ State = {State} }}";

    private static bool SameCard(string stored, string value)
    {
        var keys = CardUidKeyer.Instance.KeysOf(value).Select(k => k.Key).ToHashSet(StringComparer.Ordinal);
        return CardUidKeyer.Instance.KeysOf(stored).Any(k => keys.Contains(k.Key));
    }

    private void Changed()
    {
        foreach (var property in DerivedProperties)
        {
            OnPropertyChanged(property);
        }

        OnPropertyChanged(nameof(Scan));
        OnPropertyChanged(nameof(Check));
    }
}
