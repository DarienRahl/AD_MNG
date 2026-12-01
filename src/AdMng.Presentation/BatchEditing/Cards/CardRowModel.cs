using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Model;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>The state of one person of the card walk, shown as a pill with a word (design note docs/dev/phase3-card-assignment.md D3).</summary>
public enum CardRowState
{
    /// <summary>No card yet: the walk can assign one.</summary>
    Waiting,

    /// <summary>The attribute already has a value (skipped unless <em>Also people who already have a card</em>).</summary>
    HasCard,

    /// <summary>A card of this walk, free in the domain.</summary>
    Scanned,

    /// <summary>A card of this walk while the cards already assigned are still being read (D12).</summary>
    Checking,

    /// <summary>The card is on another object (D12).</summary>
    InUse,

    /// <summary>The scanned card is this person's own, in any format (D10).</summary>
    AlreadyHolds,

    /// <summary>Reading the cards already assigned failed: the preview checks again (D12).</summary>
    NotChecked,

    /// <summary>Left out by <em>Skip</em> (or not found when the people were read).</summary>
    Skipped,
}

/// <summary>A marker shown next to the state (D3); each one but the value counts also goes to the plan as a warning (D13).</summary>
public enum CardMarkerKind
{
    /// <summary><em>Typed by hand</em>: the line came at typing speed or from <em>Type a number…</em>.</summary>
    TypedByHand,

    /// <summary><em>Replaced</em>: a scan of this walk was replaced by this one.</summary>
    Replaced,

    /// <summary><em>Replaces 0A0B0C0D</em>: the card replaces the person's other values (multi-valued attribute, D10).</summary>
    Replaces,

    /// <summary><em>2 cards</em>: <em>Keep the old card too</em> (D10; the planner's own <c>SecondValue</c> warning).</summary>
    Cards,

    /// <summary><em>Moved from Anna Nowak</em>: the card was moved here from another person of this walk.</summary>
    MovedFrom,

    /// <summary><em>Digits only</em>: hex input with digits only (D6).</summary>
    DigitsOnly,

    /// <summary><em>Unusual length</em>: a length other than 4, 7 or 10 bytes (D7).</summary>
    UnusualLength,
}

/// <summary>One marker of a row.</summary>
/// <param name="Kind">Which marker.</param>
/// <param name="Argument">The replaced values, the number of cards or the name the card was moved from; empty otherwise.</param>
public sealed record CardMarker(CardMarkerKind Kind, string Argument = "")
{
    /// <summary>The kind only: the argument is a card value or a name (rule 1).</summary>
    public override string ToString() => $"CardMarker {{ Kind = {Kind} }}";
}

/// <summary>How the duplicate check of a scanned card stands (D12).</summary>
public enum CardCheckKind
{
    /// <summary>The cards already assigned are still being read (<em>Checking…</em>).</summary>
    Pending,

    /// <summary>No other object holds the card.</summary>
    Free,

    /// <summary>Another object holds it (<see cref="CardCheck.Holder"/>).</summary>
    InUse,

    /// <summary>Reading the cards already assigned failed (<em>Not checked</em>).</summary>
    Failed,
}

/// <summary>The duplicate check of a row's card: an in-memory lookup of the assigned-card index (D12), never a filter.</summary>
/// <param name="Kind">How it stands.</param>
/// <param name="Holder">For <see cref="CardCheckKind.InUse"/>: the other object, its stored value and the reading that matched.</param>
public sealed record CardCheck(CardCheckKind Kind, CardHolderMatch? Holder = null)
{
    public static CardCheck Pending { get; } = new(CardCheckKind.Pending);

    public static CardCheck Free { get; } = new(CardCheckKind.Free);

    public static CardCheck Failed { get; } = new(CardCheckKind.Failed);

    /// <summary>Another object holds the card (the walk passes holders other than the person, by objectGUID).</summary>
    public static CardCheck InUse(CardHolderMatch holder) => new(CardCheckKind.InUse, holder ?? throw new ArgumentNullException(nameof(holder)));

    /// <summary>The kind only (rule 1).</summary>
    public override string ToString() => $"CardCheck {{ Kind = {Kind} }}";
}

/// <summary>
/// A card the walk assigned to a person (D3): the line as the reader sent it, its bytes, and the value to store in the
/// chosen format. After <em>Apply</em> (D8) only <see cref="Value"/> changes; the bytes and the raw text stay.
/// </summary>
/// <param name="RawText">The line (the line end removed).</param>
/// <param name="Uid">The bytes; null for a reader's line under the output <em>As sent</em>, which does not parse, and for a
/// <see cref="DigitsOnly"/> card that <em>It sends decimal</em> could not read again in a step of <em>Undo last scan</em> (Undo
/// reads it, D6).</param>
/// <param name="Value">The value to store.</param>
/// <param name="Origin">How the line arrived.</param>
/// <remarks>A card value lives in memory only and is dropped with the window (rule 1): <see cref="ToString"/> names lengths only.</remarks>
public sealed record CardScan(string RawText, CardUid? Uid, string Value, CardReadOrigin Origin)
{
    /// <summary>
    /// The input format of <em>Type a number…</em> (D4) for a number typed there, which always keeps its bytes; null for a
    /// line of the scan box, which the reader's input reads. Rendering the card again never reads a typed number with the
    /// reader's input.
    /// </summary>
    public CardInputFormat? EntryInput { get; init; }

    /// <summary>Hex input with digits only (<em>Digits only</em>).</summary>
    public bool DigitsOnly { get; init; }

    /// <summary>A length other than 4, 7 or 10 bytes (<em>Unusual length</em>).</summary>
    public bool UnusualLength { get; init; }

    /// <summary>Typed: at typing speed or through <em>Type a number…</em> (<em>Typed by hand</em>).</summary>
    public bool IsTyped => Origin == CardReadOrigin.KeyboardTyped;

    /// <summary>Lengths and the origin only (rule 1).</summary>
    public override string ToString() => $"CardScan {{ Origin = {Origin}, Bytes = {Uid?.Length ?? 0}, Length = {Value.Length} }}";
}

/// <summary>One person as the walk reads them (D3): the identity, the names shown and the kind.</summary>
/// <param name="ObjectGuid">The plan resolves the person by it (a rename or move does not matter, D13).</param>
/// <param name="Kind">User or inetOrgPerson.</param>
/// <param name="DistinguishedName">The DN when read.</param>
/// <param name="Name">displayName, else cn, else the RDN value.</param>
public sealed record CardPersonInfo(Guid ObjectGuid, ObjectKind Kind, string DistinguishedName, string Name)
{
    /// <summary>sAMAccountName.</summary>
    public string Login { get; init; } = string.Empty;

    public string Department { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    /// <summary>What the walk reads of each person besides the card attribute (D3; the photo is read on its own).</summary>
    public static IReadOnlyList<string> Attributes { get; } =
        [Attr.ObjectGuid, Attr.ObjectClass, Attr.DisplayName, Attr.Cn, Attr.SamAccountName, Attr.Department, Attr.Title];

    /// <summary>The person of a read object; null without an objectGUID (the plan could not resolve it).</summary>
    public static CardPersonInfo? From(DirectoryObject found)
    {
        ArgumentNullException.ThrowIfNull(found);
        if (found.ObjectGuid is not { } guid)
        {
            return null;
        }

        var name = found.GetString(Attr.DisplayName) is { Length: > 0 } displayName ? displayName
            : found.GetString(Attr.Cn) is { Length: > 0 } cn ? cn
            : found.Name;
        return new CardPersonInfo(guid, found.Kind, found.DistinguishedName, name)
        {
            Login = found.GetString(Attr.SamAccountName) ?? string.Empty,
            Department = found.GetString(Attr.Department) ?? string.Empty,
            Title = found.GetString(Attr.Title) ?? string.Empty,
        };
    }

    /// <summary>The kind only: names and the DN are directory data (rule 1).</summary>
    public override string ToString() => $"CardPersonInfo {{ Kind = {Kind} }}";
}

/// <summary>What <em>Undo last scan</em> restores of a row (D3): its scan and the walk's choices, never the values read.</summary>
public sealed record CardRowSnapshot(
    CardScan? Scan,
    CardCheck Check,
    bool Skipped,
    bool Replaced,
    string? MovedFrom,
    bool KeepOldCard,
    bool StoreInChosenFormat)
{
    /// <summary>The flags only (rule 1).</summary>
    public override string ToString() => $"CardRowSnapshot {{ HasScan = {Scan is not null}, Check = {Check.Kind}, Skipped = {Skipped} }}";
}
