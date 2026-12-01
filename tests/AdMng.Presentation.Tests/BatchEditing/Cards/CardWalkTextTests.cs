using System.Collections;
using System.Globalization;
using System.Resources;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Core.Schema;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The texts of the card walk (design note docs/dev/phase3-card-assignment.md section 4): every key of <c>L.Cards</c> and of
/// the dynamic families exists in both languages, the Polish plural forms, the readings in the preview's issue texts, and the
/// <c>serialNumber</c> fallback name (D9).
/// </summary>
public sealed class CardWalkTextTests
{
    private static readonly ILocalizer English = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));
    private static readonly ILocalizer Polish = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));
    private static readonly ResourceManager Resources = new(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

    [Fact]
    public void EveryDynamicKey_ExistsInBothLanguages_AndIsTranslated()
    {
        var keys = CardWalkText.AllDynamicKeys().ToList();
        var en = Load(CultureInfo.InvariantCulture);
        var pl = Load(CultureInfo.GetCultureInfo("pl"));

        Assert.True(keys.Count >= 40, $"{keys.Count} keys");
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal([], keys.Where(k => !en.ContainsKey(k)));
        Assert.Equal([], keys.Where(k => !pl.ContainsKey(k)));
        Assert.All(keys, k => Assert.NotEqual(en[k], pl[k]));
    }

    [Fact]
    public void TheCardStrings_AreAComplete_PolishTranslation()
    {
        // Every L.Cards key is checked by LocalizationTests.EveryKeyOfL_ExistsInBothLanguages; here: the Polish texts are
        // not English left in place (the symbols-only texts excepted).
        var en = Load(CultureInfo.InvariantCulture);
        var pl = Load(CultureInfo.GetCultureInfo("pl"));
        var sameInBoth = new HashSet<string>(StringComparer.Ordinal) { L.Cards.ValueChange, L.Cards.ShortcutHint, L.Cards.AttributeEntry, L.Cards.Summary };
        var cardKeys = en.Keys.Where(k => k.StartsWith("Cards.", StringComparison.Ordinal)).ToList();

        Assert.True(cardKeys.Count >= 180, $"{cardKeys.Count} keys");
        Assert.Equal([], cardKeys.Where(k => !sameInBoth.Contains(k) && en[k] == pl[k]));
        Assert.Contains(cardKeys, k => pl[k].IndexOfAny(['ą', 'ć', 'ę', 'ł', 'ń', 'ó', 'ś', 'ź', 'ż']) >= 0);
    }

    [Fact]
    public void TheNotesWords_AreUsed()
    {
        // Section 4: Przypisz karty…, Przypisywanie kart – 12 osób, Gotowy – zeskanuj kartę: Jan Kowalski.
        Assert.Equal("Przypisz karty…", Polish[L.Cards.Command]);
        Assert.Equal("Assign cards…", English[L.Cards.Command]);
        Assert.Equal("Przypisywanie kart – 12 osób", CardWalkText.WindowTitle(Polish, 12));
        Assert.Equal("Przypisywanie kart – 1 osoba", CardWalkText.WindowTitle(Polish, 1));
        Assert.Equal("Przypisywanie kart – 3 osoby", CardWalkText.WindowTitle(Polish, 3));
        Assert.Equal("Assign cards – 12 people", CardWalkText.WindowTitle(English, 12));
        Assert.Equal("Assign cards – 1 person", CardWalkText.WindowTitle(English, 1));
        Assert.Equal("Gotowy – zeskanuj kartę: Jan Kowalski", Polish.Format(L.Cards.Ready, "Jan Kowalski"));
        Assert.Equal("Ready – scan the card of Jan Kowalski", English.Format(L.Cards.Ready, "Jan Kowalski"));
        Assert.Equal("Assign cards (serialNumber)", English.Format(L.Cards.ChangeTitle, "serialNumber"));
        Assert.Equal("Last: 04A1B2C3 → Jan Kowalski (3 of 50)", English.Format(L.Cards.LastLine, "04A1B2C3", "Jan Kowalski", 3, 50));
        Assert.Equal("Select one or more user accounts", English[L.Cards.CommandDisabled]);
    }

    [Theory]
    [InlineData(CardRowState.Waiting, StatusPillKind.Unknown)]
    [InlineData(CardRowState.HasCard, StatusPillKind.Info)]
    [InlineData(CardRowState.Scanned, StatusPillKind.Ok)]
    [InlineData(CardRowState.Checking, StatusPillKind.Unknown)]
    [InlineData(CardRowState.InUse, StatusPillKind.Error)]
    [InlineData(CardRowState.AlreadyHolds, StatusPillKind.Info)]
    [InlineData(CardRowState.NotChecked, StatusPillKind.Attention)]
    [InlineData(CardRowState.Skipped, StatusPillKind.Unknown)]
    public void EveryState_HasAPillAndAWord(CardRowState state, StatusPillKind pill)
    {
        Assert.Equal(pill, CardWalkText.PillKind(state));
        Assert.False(string.IsNullOrWhiteSpace(English[CardWalkText.StateKey(state)]));
        Assert.False(string.IsNullOrWhiteSpace(Polish[CardWalkText.StateKey(state)]));
    }

    [Theory]
    [InlineData("hex", "hex", "szesnastkowo")]
    [InlineData("hex-reversed", "hex, reversed", "szesnastkowo, odwrócona kolejność bajtów")]
    [InlineData("decimal", "decimal", "dziesiętnie")]
    [InlineData("decimal-reversed", "decimal, reversed", "dziesiętnie, odwrócona kolejność bajtów")]
    [InlineData("text", "as text", "jako tekst")]
    [InlineData("exact", "exact", "dokładnie")]
    [InlineData("future-reading", "future-reading", "future-reading")]
    public void TheReadings_AreNamed(string token, string english, string polish)
    {
        Assert.Equal(english, CardWalkText.ReadingName(English, token));
        Assert.Equal(polish, CardWalkText.ReadingName(Polish, token));
    }

    [Fact]
    public void EveryReadingToken_OfCore_HasAName()
    {
        var tokens = Enum.GetValues<CardReadingKind>().Select(CardValueReadings.TokenOf)
            .Append(CardUidKeyer.TextReading).Append(ExactValueKeyer.Reading);

        Assert.All(tokens, t => Assert.NotEqual(t, CardWalkText.ReadingName(Polish, t)));
    }

    [Fact]
    public void TheInUseIssue_OfThePreview_NamesTheReadingInTheLanguage()
    {
        // D12/D13: the planner's InUseOtherFormat carries the reading as a token; the preview text names it.
        var issue = new ValidationIssue(IssueSeverity.Error, IssueCodes.InUseOtherFormat, "detail", Attr.SerialNumber)
        {
            Arguments = ["Anna Nowak", "CN=Anna Nowak,OU=Pracownicy,DC=contoso,DC=test", "3283263748", "decimal-reversed"],
        };

        Assert.Equal(
            "Ta wartość pasuje do obiektu Anna Nowak (CN=Anna Nowak,OU=Pracownicy,DC=contoso,DC=test) w innym formacie: zapisana jako 3283263748 (dziesiętnie, odwrócona kolejność bajtów).",
            Polish.IssueText(issue));
        Assert.EndsWith("stored as 3283263748 (decimal, reversed).", English.IssueText(issue), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWalksInUseNote_GivesHolderAttributeStoredValueAndReading()
    {
        var match = new CardHolderMatch(
            new CardHolder(Guid.NewGuid(), "CN=Anna Nowak,OU=Pracownicy,DC=contoso,DC=test", "Anna Nowak", ["3283263748"]),
            "3283263748",
            "decimal-reversed");

        Assert.Equal(
            "This card is assigned to Anna Nowak (serialNumber, stored as 3283263748 – decimal, reversed)",
            CardWalkText.InUse(English, "serialNumber", match));
        Assert.Equal(
            "Ta karta jest przypisana do: Anna Nowak (serialNumber, zapisana jako 3283263748 – dziesiętnie, odwrócona kolejność bajtów)",
            CardWalkText.InUse(Polish, "serialNumber", match));
    }

    [Fact]
    public void ACardsMarker_WithoutItsCount_DoesNotThrow()
    {
        // The record's default argument is empty: the marker reads "0 cards" rather than failing in the view's binding.
        Assert.Equal("0 cards", CardWalkText.MarkerText(English, new CardMarker(CardMarkerKind.Cards)));
        Assert.Equal("3 cards", CardWalkText.MarkerText(English, new CardMarker(CardMarkerKind.Cards, "3")));
    }

    [Fact]
    public void SerialNumber_HasAFallbackName()
    {
        // The lab has no display specifier for serialNumber (D9).
        Assert.Contains(Attr.SerialNumber, DisplayNames.CommonAttributes);
        Assert.Equal("Serial number", English.AttributeName(Attr.SerialNumber, null));
        Assert.Equal("Numer seryjny", Polish.AttributeName(Attr.SerialNumber, null));
    }

    [Theory]
    [InlineData(12, 7, 1, 4, 0, 0, 0, "12 osób: 7 zeskanowanych kart, 1 wymaga uwagi, 4 pozostały")]
    [InlineData(1, 1, 0, 0, 0, 0, 0, "1 osoba: 1 zeskanowana karta, 0 pozostało")]
    [InlineData(23, 22, 0, 1, 0, 2, 3, "23 osoby: 22 zeskanowane karty, 2 zastąpione, 1 pozostała · 3 zaznaczone obiekty nie są użytkownikami")]
    [InlineData(30, 0, 5, 25, 2, 0, 1, "30 osób: 0 zeskanowanych kart, 5 wymaga uwagi, 2 pominięte, 25 pozostało · 1 zaznaczony obiekt nie jest użytkownikiem")]
    public void TheSummary_InPolishPluralForms(int people, int scanned, int attention, int left, int skipped, int replaced, int leftOut, string expected)
    {
        var counts = new CardWalkCounts(people, scanned, attention, left) { Skipped = skipped, Replaced = replaced, LeftOut = leftOut };

        Assert.Equal(expected, CardWalkText.Summary(Polish, counts));
    }

    [Fact]
    public void TheSummary_InEnglish()
    {
        Assert.Equal(
            "12 people: 7 cards scanned, 1 needs attention, 4 left · 3 selected objects are not users",
            CardWalkText.Summary(English, new CardWalkCounts(12, 7, 1, 4) { LeftOut = 3 }));
        Assert.Equal("1 person: 0 cards scanned, 2 need attention, 1 left", CardWalkText.Summary(English, new CardWalkCounts(1, 0, 2, 1)));
        Assert.Equal("CardWalkCounts { People = 12, Scanned = 7, Attention = 1, Left = 4, Skipped = 0, Replaced = 0, LeftOut = 3 }",
            (new CardWalkCounts(12, 7, 1, 4) { LeftOut = 3 }).ToString());
    }

    [Theory]
    [InlineData(1, false, "Zastosuj – 1 zeskanowana karta zostanie pokazana w nowym formacie")]
    [InlineData(4, false, "Zastosuj – 4 zeskanowane karty zostaną pokazane w nowym formacie")]
    [InlineData(30, false, "Zastosuj – 30 zeskanowanych kart zostanie pokazanych w nowym formacie")]
    [InlineData(30, true, "Zastosuj – bieżące wartości zostaną odczytane ponownie, a 30 zeskanowanych kart sprawdzonych ponownie")]
    [InlineData(2, true, "Zastosuj – bieżące wartości zostaną odczytane ponownie, a 2 zeskanowane karty sprawdzone ponownie")]
    public void TheApplyText_SaysWhatItWillDo(int scanned, bool readAgain, string expected) =>
        Assert.Equal(expected, CardWalkText.ApplyText(Polish, scanned, readAgain));

    [Fact]
    public void TheApplyText_InEnglish_AndWithoutScans()
    {
        Assert.Equal("Apply – 30 scanned cards will be shown in the new format", CardWalkText.ApplyText(English, 30, readAgain: false));
        Assert.Equal("Apply – the current values are read again and 30 scanned cards are checked again", CardWalkText.ApplyText(English, 30, readAgain: true));
        Assert.Equal("Apply", CardWalkText.ApplyText(English, 0, readAgain: true));
        Assert.Equal("Zastosuj", CardWalkText.ApplyText(Polish, 0, readAgain: false));
    }

    [Theory]
    [InlineData(1, "Odrzucić 1 zeskanowaną kartę, która nie została zapisana?")]
    [InlineData(3, "Odrzucić 3 zeskanowane karty, które nie zostały zapisane?")]
    [InlineData(7, "Odrzucić 7 zeskanowanych kart, które nie zostały zapisane?")]
    public void TheCloseQuestion_InPolishPluralForms(int count, string expected)
    {
        Assert.Equal(expected, CardWalkText.DiscardQuestion(Polish, count));
        Assert.Equal(count == 1 ? "Discard 1 scanned card that was not written?" : $"Discard {count} scanned cards that were not written?",
            CardWalkText.DiscardQuestion(English, count));
    }

    [Theory]
    [InlineData(1, "Karta osoby Jan Kowalski (wiersz 3), odczytana dziesiętnie, została usunięta. Liczba cyfr: 10 – stała szerokość to 9")]
    [InlineData(2, "2 karty odczytane dziesiętnie zostały usunięte – pierwsza to karta osoby Jan Kowalski (wiersz 3). Liczba cyfr: 10 – stała szerokość to 9")]
    [InlineData(5, "5 kart odczytanych dziesiętnie zostało usuniętych – pierwsza to karta osoby Jan Kowalski (wiersz 3). Liczba cyfr: 10 – stała szerokość to 9")]
    public void TheCardsThatItSendsDecimalRemoved_AreNamed_InPolishPluralForms(int count, string expected)
    {
        Assert.Equal(expected, CardWalkText.DecimalRemoved(Polish, count, "Jan Kowalski", 3, "Liczba cyfr: 10 – stała szerokość to 9"));
        Assert.Equal(
            count == 1
                ? "The card of Jan Kowalski (row 3), read as decimal, was removed. 10 digits – the fixed width is 9"
                : $"{count} cards, read as decimal, were removed – the first is the card of Jan Kowalski (row 3). 10 digits – the fixed width is 9",
            CardWalkText.DecimalRemoved(English, count, "Jan Kowalski", 3, "10 digits – the fixed width is 9"));
    }

    [Fact]
    public void AParseRejection_SaysWhy_WithTheNumbersOfTheNote()
    {
        // D7: "5 bytes – not a MIFARE UID length…", "10 digits – this looks like a decimal number".
        var hex = CardInputFormat.Default;

        Assert.Equal("5 bytes – not a MIFARE UID length; check the reader's output settings",
            CardWalkText.Rejection(English, CardUidParser.Parse("04A1B2C3D4", hex), hex));
        Assert.Equal("10 digits – this looks like a decimal number",
            CardWalkText.Rejection(English, CardUidParser.Parse("3283263748", hex), hex));
        Assert.Equal("The line does not start with “x” (the prefix to remove)",
            CardWalkText.Rejection(English, CardUidParser.Parse("04A1B2C3", hex with { Prefix = "x" }), hex with { Prefix = "x" }));
        Assert.Equal("Wiersz nie kończy się na „;” (przyrostek do usunięcia)",
            CardWalkText.Rejection(Polish, CardUidParser.Parse("04A1B2C3", hex with { Suffix = ";" }), hex with { Suffix = ";" }));
        Assert.Equal(string.Empty, CardWalkText.Rejection(English, CardUidParser.Parse("04A1B2C3", hex), hex));
        Assert.All(Enum.GetValues<CardParseError>().Where(e => e != CardParseError.None),
            e => Assert.False(string.IsNullOrWhiteSpace(CardWalkText.Rejection(Polish, new CardParseResult { Error = e, DigitCount = 9, ByteCount = 5 }, hex))));
    }

    [Fact]
    public void AValueRuleRejection_NamesTheLengthAndTheBound()
    {
        // D11: "17 characters – employeeID takes at most 16; choose hex or another attribute".
        Assert.Equal("17 characters – employeeID takes at most 16; choose hex or another attribute",
            CardWalkText.Rejection(English, new ValueRuleResult(ValueRuleError.TooLong, 17, 16), "employeeID"));
        Assert.Equal("Liczba znaków: 17 – atrybut employeeID przyjmuje najwyżej 16; wybierz zapis szesnastkowy albo inny atrybut",
            CardWalkText.Rejection(Polish, new ValueRuleResult(ValueRuleError.TooLong, 17, 16), "employeeID"));
        Assert.Equal("Character 3 is not allowed in serialNumber",
            CardWalkText.Rejection(English, new ValueRuleResult(ValueRuleError.InvalidCharacter, 8, 0, 2), "serialNumber"));
        Assert.Equal(string.Empty, CardWalkText.Rejection(English, new ValueRuleResult(ValueRuleError.None, 8), "serialNumber"));
        Assert.All(Enum.GetValues<ValueRuleError>().Where(e => e != ValueRuleError.None),
            e => Assert.False(string.IsNullOrWhiteSpace(CardWalkText.Rejection(Polish, new ValueRuleResult(e, 3, 2, 0), "serialNumber"))));
    }

    [Fact]
    public void TheFormatNames_InBothLanguages()
    {
        Assert.Equal("As sent", English[CardWalkText.OutputKey(CardOutputEncoding.AsSent)]);
        Assert.Equal("Tak jak wysłano", Polish[CardWalkText.OutputKey(CardOutputEncoding.AsSent)]);
        Assert.Equal("Odwrócona", Polish[CardWalkText.ByteOrderKey(CardByteOrder.Reversed)]);
        Assert.Equal("Dziesiętnie", Polish[CardWalkText.InputKey(CardInputEncoding.Decimal)]);
        Assert.Equal("Stała szerokość", Polish[CardWalkText.PaddingKey(CardDecimalPadding.Fixed)]);
        Assert.Equal("Dwukropek (:)", Polish[CardWalkText.SeparatorKey(CardHexSeparator.Colon)]);
        Assert.Equal("Every scan starts with “x” – remove it in the reader's settings, or set Remove prefix",
            English.Format(CardWalkText.LineIssueKey(CardLineIssue.RepeatedPrefix), "x"));
    }

    [Fact]
    public void TheLeftOutNote_InPluralForms()
    {
        Assert.Equal("3 selected objects are not users", CardWalkText.LeftOut(English, 3));
        Assert.Equal("1 selected object is not a user", CardWalkText.LeftOut(English, 1));
        Assert.Equal("5 zaznaczonych obiektów nie jest użytkownikami", CardWalkText.LeftOut(Polish, 5));
        Assert.Equal("2 zaznaczone obiekty nie są użytkownikami", CardWalkText.LeftOut(Polish, 2));
    }

    private static Dictionary<string, string> Load(CultureInfo culture)
    {
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!, StringComparer.Ordinal);
    }
}
