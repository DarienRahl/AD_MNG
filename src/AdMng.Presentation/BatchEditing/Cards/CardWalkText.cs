using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Core.Schema;
using AdMng.Presentation.Correspondence;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>The counts the summary of the walk says (design note docs/dev/phase3-card-assignment.md D15).</summary>
/// <param name="People">The people of the walk.</param>
/// <param name="Scanned">Rows with a card of this walk.</param>
/// <param name="Attention">Rows that need attention (<em>In use</em>, <em>Not checked</em>).</param>
/// <param name="Left">Rows still waiting for a card.</param>
public sealed record CardWalkCounts(int People, int Scanned, int Attention, int Left)
{
    /// <summary>Rows left out by <em>Skip</em> (or not found).</summary>
    public int Skipped { get; init; }

    /// <summary>Scans of this walk that replaced another one (<em>Replace</em>).</summary>
    public int Replaced { get; init; }

    /// <summary>Selected objects of other kinds, left out of the walk (D1).</summary>
    public int LeftOut { get; init; }
}

/// <summary>
/// The texts of the card walk that are built rather than looked up (design note docs/dev/phase3-card-assignment.md section 4):
/// the key families of the states, markers, readings, rejections, line checks and format names, the plural forms of the
/// counts, and the notes that take several parts. Keys and counts only go to a status log; the texts built here may hold a
/// card value or a name and are shown, never logged (rule 1).
/// </summary>
public static class CardWalkText
{
    private const string PartSeparator = ", ";
    private const string NoteSeparator = " · ";

    /// <summary>The reading tokens of Core (<see cref="CardValueReadings.TokenOf"/>, <see cref="CardUidKeyer.TextReading"/>,
    /// <see cref="ExactValueKeyer.Reading"/>) and the key part of their names.</summary>
    private static readonly Dictionary<string, string> Readings = new(StringComparer.Ordinal)
    {
        [CardValueReadings.TokenOf(CardReadingKind.Hex)] = "Hex",
        [CardValueReadings.TokenOf(CardReadingKind.HexReversed)] = "HexReversed",
        [CardValueReadings.TokenOf(CardReadingKind.Decimal)] = "Decimal",
        [CardValueReadings.TokenOf(CardReadingKind.DecimalReversed)] = "DecimalReversed",
        [CardUidKeyer.TextReading] = "Text",
        [ExactValueKeyer.Reading] = "Exact",
    };

    public static string StateKey(CardRowState state) => "Cards.State." + state;

    /// <summary>The key of a marker; <see cref="CardMarkerKind.Cards"/> has plural forms instead (<see cref="MarkerText"/>).</summary>
    public static string MarkerKey(CardMarkerKind kind) => "Cards.Marker." + kind;

    public static string ParseErrorKey(CardParseError error) => "Cards.Parse." + error;

    public static string ValueRuleKey(ValueRuleError error) => "Cards.ValueRule." + error;

    public static string LineIssueKey(CardLineIssue issue) => "Cards.Line." + issue;

    public static string InputKey(CardInputEncoding encoding) => "Cards.Input." + encoding;

    public static string OutputKey(CardOutputEncoding encoding) => "Cards.Output." + encoding;

    public static string ByteOrderKey(CardByteOrder order) => "Cards.ByteOrder." + order;

    public static string SeparatorKey(CardHexSeparator separator) => "Cards.Separator." + separator;

    public static string PaddingKey(CardDecimalPadding padding) => "Cards.Padding." + padding;

    /// <summary>The word of an attribute's kind in the picker (<em>text</em>, <em>digits</em>; docs/dev/phase3-card-lookup.md T5).</summary>
    public static string KindKey(CardAttributeKind kind) => "Cards.Kind." + kind;

    /// <summary>The key of a reading's name, or null for a token this version does not know.</summary>
    public static string? ReadingKey(string token) =>
        token is not null && Readings.TryGetValue(token, out var part) ? "Cards.Reading." + part : null;

    /// <summary>Every key of the families above (localization tests).</summary>
    public static IEnumerable<string> AllDynamicKeys() =>
        Enum.GetValues<CardRowState>().Select(StateKey)
            .Concat(Enum.GetValues<CardMarkerKind>().Where(k => k != CardMarkerKind.Cards).Select(MarkerKey))
            .Concat(Enum.GetValues<CardParseError>().Where(e => e != CardParseError.None).Select(ParseErrorKey))
            .Concat(Enum.GetValues<ValueRuleError>().Where(e => e != ValueRuleError.None).Select(ValueRuleKey))
            .Concat(Enum.GetValues<CardLineIssue>().Select(LineIssueKey))
            .Concat(Enum.GetValues<CardInputEncoding>().Select(InputKey))
            .Concat(Enum.GetValues<CardOutputEncoding>().Select(OutputKey))
            .Concat(Enum.GetValues<CardByteOrder>().Select(ByteOrderKey))
            .Concat(Enum.GetValues<CardHexSeparator>().Select(SeparatorKey))
            .Concat(Enum.GetValues<CardDecimalPadding>().Select(PaddingKey))
            .Concat(Enum.GetValues<CardAttributeKind>().Where(k => k != CardAttributeKind.Unsupported).Select(KindKey))
            .Concat(Readings.Keys.Select(t => ReadingKey(t)!));

    /// <summary>The picture of a state's pill (the word is <see cref="StateKey"/>).</summary>
    public static StatusPillKind PillKind(CardRowState state) => state switch
    {
        CardRowState.Scanned => StatusPillKind.Ok,
        CardRowState.HasCard or CardRowState.AlreadyHolds => StatusPillKind.Info,
        CardRowState.NotChecked => StatusPillKind.Attention,
        CardRowState.InUse => StatusPillKind.Error,
        _ => StatusPillKind.Unknown,
    };

    /// <summary>The name of a reading ("decimal, reversed"); an unknown token as it is.</summary>
    public static string ReadingName(ILocalizer localizer, string token)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return ReadingKey(token) is { } key ? localizer[key] : token ?? string.Empty;
    }

    /// <summary>A marker as a word ("Replaces 0A0B0C0D", "2 cards").</summary>
    public static string MarkerText(ILocalizer localizer, CardMarker marker)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(marker);
        return marker.Kind switch
        {
            CardMarkerKind.Cards => Count(localizer,
                int.TryParse(marker.Argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cards) ? cards : 0,
                L.Cards.MarkerCardsOne, L.Cards.MarkerCardsFew, L.Cards.MarkerCardsMany),
            CardMarkerKind.Replaces or CardMarkerKind.MovedFrom => localizer.Format(MarkerKey(marker.Kind), marker.Argument),
            _ => localizer[MarkerKey(marker.Kind)],
        };
    }

    /// <summary>"Assign cards – 12 people" / "Przypisywanie kart – 12 osób" (D2).</summary>
    public static string WindowTitle(ILocalizer localizer, int people) =>
        Count(localizer, people, L.Cards.WindowTitleOne, L.Cards.WindowTitleFew, L.Cards.WindowTitleMany);

    /// <summary>"3 selected objects are not users" (D1, D15).</summary>
    public static string LeftOut(ILocalizer localizer, int count) =>
        Count(localizer, count, L.Cards.LeftOutOne, L.Cards.LeftOutFew, L.Cards.LeftOutMany);

    /// <summary>
    /// The summary at rest (D15): "12 people: 7 cards scanned, 1 needs attention, 4 left", with replaced and skipped rows
    /// when there are any, and "· 3 selected objects are not users" when that applies.
    /// </summary>
    public static string Summary(ILocalizer localizer, CardWalkCounts counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        var parts = new List<string>
        {
            Count(localizer, counts.Scanned, L.Cards.SummaryScannedOne, L.Cards.SummaryScannedFew, L.Cards.SummaryScannedMany),
        };
        if (counts.Attention > 0)
        {
            parts.Add(Count(localizer, counts.Attention, L.Cards.SummaryAttentionOne, L.Cards.SummaryAttentionFew, L.Cards.SummaryAttentionMany));
        }

        if (counts.Replaced > 0)
        {
            parts.Add(Count(localizer, counts.Replaced, L.Cards.SummaryReplacedOne, L.Cards.SummaryReplacedFew, L.Cards.SummaryReplacedMany));
        }

        if (counts.Skipped > 0)
        {
            parts.Add(Count(localizer, counts.Skipped, L.Cards.SummarySkippedOne, L.Cards.SummarySkippedFew, L.Cards.SummarySkippedMany));
        }

        parts.Add(Count(localizer, counts.Left, L.Cards.SummaryLeftOne, L.Cards.SummaryLeftFew, L.Cards.SummaryLeftMany));
        var people = Count(localizer, counts.People, L.Cards.SummaryPeopleOne, L.Cards.SummaryPeopleFew, L.Cards.SummaryPeopleMany);
        var summary = localizer.Format(L.Cards.Summary, people, string.Join(PartSeparator, parts));
        return counts.LeftOut > 0 ? summary + NoteSeparator + LeftOut(localizer, counts.LeftOut) : summary;
    }

    /// <summary>
    /// The Apply button of the settings pane (D8): "Apply – 30 scanned cards will be shown in the new format", or with
    /// <paramref name="readAgain"/> (another attribute) "Apply – the current values are read again and …"; plain "Apply"
    /// before anything is scanned.
    /// </summary>
    public static string ApplyText(ILocalizer localizer, int scanned, bool readAgain)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        if (scanned <= 0)
        {
            return localizer[L.Common.Apply];
        }

        return readAgain
            ? Count(localizer, scanned, L.Cards.ApplyReadAgainOne, L.Cards.ApplyReadAgainFew, L.Cards.ApplyReadAgainMany)
            : Count(localizer, scanned, L.Cards.ApplyFormatOne, L.Cards.ApplyFormatFew, L.Cards.ApplyFormatMany);
    }

    /// <summary>The close question (D14): "Discard 7 scanned cards that were not written?".</summary>
    public static string DiscardQuestion(ILocalizer localizer, int count) =>
        Count(localizer, count, L.Cards.DiscardOne, L.Cards.DiscardFew, L.Cards.DiscardMany);

    /// <summary>The key of <see cref="DecimalRemoved"/> for <paramref name="count"/> cards (its plural form).</summary>
    public static string DecimalRemovedKey(int count) =>
        CorrespondenceText.PluralKey(count, L.Cards.DecimalRemovedOne, L.Cards.DecimalRemovedFew, L.Cards.DecimalRemovedMany);

    /// <summary>
    /// The cards <em>It sends decimal</em> removed because, read as decimal, they no longer fit (D6, D8): "The card of Jan
    /// Kowalski (row 1), read as decimal, was removed. 10 digits – the fixed width is 9", or "2 cards, read as decimal, were
    /// removed – the first is the card of …"; <paramref name="name"/>, <paramref name="number"/> and <paramref name="reason"/>
    /// are those of the first.
    /// </summary>
    public static string DecimalRemoved(ILocalizer localizer, int count, string name, int number, string reason)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer.Format(DecimalRemovedKey(count), count, name, number, reason);
    }

    /// <summary>The key of <see cref="UndoRemoved"/> for <paramref name="count"/> cards (its plural form).</summary>
    public static string UndoRemovedKey(int count) =>
        CorrespondenceText.PluralKey(count, L.Cards.UndoRemovedOne, L.Cards.UndoRemovedFew, L.Cards.UndoRemovedMany);

    /// <summary>
    /// The cards <em>Undo last scan</em> brought back and removed because they no longer fit the current format (D3, D8): "The
    /// card of Jan Kowalski (row 1), brought back by Undo, was removed. 10 digits – the fixed width is 9", or "2 cards brought
    /// back by Undo were removed – the first is the card of …"; <paramref name="name"/>, <paramref name="number"/> and
    /// <paramref name="reason"/> are those of the first.
    /// </summary>
    public static string UndoRemoved(ILocalizer localizer, int count, string name, int number, string reason)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        return localizer.Format(UndoRemovedKey(count), count, name, number, reason);
    }

    /// <summary>
    /// The <em>In use</em> note (D12): "This card is assigned to Anna Nowak (serialNumber, stored as 3283263748 – decimal,
    /// reversed)".
    /// </summary>
    public static string InUse(ILocalizer localizer, string attribute, CardHolderMatch match)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(match);
        return localizer.Format(L.Cards.InUseNote, match.Holder.Name, attribute, match.StoredValue, ReadingName(localizer, match.Reading));
    }

    /// <summary>Why a line was rejected by the parser (D7), with its numbers; empty for an accepted line.</summary>
    public static string Rejection(ILocalizer localizer, CardParseResult result, CardInputFormat format)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(format);
        var key = ParseErrorKey(result.Error);
        return result.Error switch
        {
            CardParseError.None => string.Empty,
            CardParseError.MissingPrefix => localizer.Format(key, format.Prefix),
            CardParseError.MissingSuffix => localizer.Format(key, format.Suffix),
            CardParseError.LooksDecimal => localizer.Format(key, result.DigitCount),
            CardParseError.UnsupportedLength => localizer.Format(key, result.ByteCount),
            _ => localizer[key],
        };
    }

    /// <summary>
    /// Why a value does not fit the attribute (D11): "17 characters – employeeID takes at most 16; choose hex or another
    /// attribute"; the position of a character not allowed is 1-based. Empty for a valid value.
    /// </summary>
    public static string Rejection(ILocalizer localizer, ValueRuleResult result, string attribute)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        var key = ValueRuleKey(result.Error);
        return result.Error switch
        {
            ValueRuleError.None => string.Empty,
            ValueRuleError.InvalidCharacter => localizer.Format(key, result.CharacterIndex + 1, attribute),
            ValueRuleError.TooLong or ValueRuleError.TooShort => localizer.Format(key, result.Length, attribute, result.Limit),
            _ => localizer[key],
        };
    }

    private static string Count(ILocalizer localizer, int count, string one, string few, string many) =>
        PageStatusText.Count(localizer, count, one, few, many);
}
