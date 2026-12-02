using System.Reflection;
using System.Text.Json;
using AdMng.Core.Cards;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// What the card walk remembers (design note docs/dev/phase3-card-assignment.md D16): choices and a timing only – never a
/// scan, a UID, a preview, a DN-to-card pair, a photo or a window title (rule 1).
/// </summary>
public sealed class CardAssignmentSettingsTests
{
    [Fact]
    public void Defaults_AreTheRecommendedAnswers()
    {
        // Section 7 of the note: serialNumber; hex upper, card order, no separator; people with a card skipped; sounds on.
        var settings = new AppSettings().CardAssignment;

        Assert.Equal("serialNumber", settings.Attribute);
        Assert.False(settings.IncludePeopleWithCard);
        Assert.Equal(CardInputFormat.Default, settings.Format.ToInputFormat());
        Assert.Equal(CardOutputFormat.Default, settings.Format.ToOutputFormat());
        Assert.False(settings.Format.EndLinesAfterPause);
        Assert.Equal(CardInputEncoding.Decimal, settings.TypedEncoding);
        Assert.Equal(CardByteOrder.AsRead, settings.TypedByteOrder);
        Assert.True(settings.Sounds);
        Assert.Equal(KeyboardLineClassifier.DefaultScanGap, settings.ScanGap);
        Assert.Null(settings.Confirmed);
        Assert.True(settings.NeedsCheck());

        // docs/dev/phase3-card-lookup.md T8: Find card owner searches the card attribute only, and shows photos.
        Assert.Empty(settings.LookupAttributes);
        Assert.True(settings.ShowPhotos);
    }

    [Fact]
    public void Confirm_KeepsACopyOfTheChoices_AndAChangeAfterItAsksForTheCheckAgain()
    {
        var settings = new CardAssignmentSettings();

        settings.Confirm();
        Assert.False(settings.NeedsCheck());

        settings.Format.Prefix = "x";
        Assert.True(settings.NeedsCheck());
        Assert.Equal(string.Empty, settings.Confirmed!.Prefix);

        settings.Confirm();
        settings.Format.OutputEncoding = CardOutputEncoding.Decimal;
        Assert.True(settings.NeedsCheck());
        settings.Format.OutputEncoding = CardOutputEncoding.HexUpper;
        Assert.False(settings.NeedsCheck());

        settings.Format.EndLinesAfterPause = true;
        Assert.True(settings.NeedsCheck());
    }

    [Fact]
    public void AFixedWidth_AsksForTheCheck_OnlyWhileTheFixedPaddingIsChosen()
    {
        // The width is used only by the fixed padding (CardUidFormatter): changing it elsewhere changes no value.
        var settings = new CardAssignmentSettings();
        settings.Format.OutputEncoding = CardOutputEncoding.Decimal;
        settings.Confirm();

        settings.Format.FixedWidth = 12;
        Assert.False(settings.NeedsCheck());

        settings.Format.Padding = CardDecimalPadding.Fixed;
        settings.Confirm();
        settings.Format.FixedWidth = 14;
        Assert.True(settings.NeedsCheck());
    }

    [Fact]
    public void ChoicesOutsideTheFormat_DoNotAskForTheCheck()
    {
        var settings = new CardAssignmentSettings();
        settings.Confirm();

        settings.Attribute = "employeeNumber";
        settings.IncludePeopleWithCard = true;
        settings.Sounds = false;
        settings.ScanGap = 80;
        settings.TypedEncoding = CardInputEncoding.Hex;
        settings.TypedByteOrder = CardByteOrder.Reversed;
        settings.LookupAttributes = ["uLLegPracCSN"];
        settings.ShowPhotos = false;

        Assert.False(settings.NeedsCheck());
    }

    [Fact]
    public void TheFormats_MapToTheCoreRecords()
    {
        var format = new CardFormatSettings
        {
            InputEncoding = CardInputEncoding.Decimal,
            Prefix = "ID",
            Suffix = ";",
            AcceptOtherLengths = true,
            OutputEncoding = CardOutputEncoding.Decimal,
            ByteOrder = CardByteOrder.Reversed,
            Separator = CardHexSeparator.Colon,
            Padding = CardDecimalPadding.Fixed,
            FixedWidth = 12,
        };

        Assert.Equal(
            new CardInputFormat { Encoding = CardInputEncoding.Decimal, Prefix = "ID", Suffix = ";", AcceptOtherLengths = true },
            format.ToInputFormat());
        Assert.Equal(
            new CardOutputFormat
            {
                Encoding = CardOutputEncoding.Decimal, ByteOrder = CardByteOrder.Reversed, Separator = CardHexSeparator.Colon,
                Padding = CardDecimalPadding.Fixed, FixedWidth = 12,
            },
            format.ToOutputFormat());
        Assert.Equal(format.ToInputFormat(), CardFormatSettings.From(format.ToInputFormat(), format.ToOutputFormat(), false).ToInputFormat());
        Assert.Equal(format.ToOutputFormat(), CardFormatSettings.From(format.ToInputFormat(), format.ToOutputFormat(), false).ToOutputFormat());
    }

    [Fact]
    public void TheTypedEntry_HasItsOwnEncodingAndByteOrder_AndNoPrefixOrSuffix()
    {
        var settings = new CardAssignmentSettings { TypedEncoding = CardInputEncoding.Decimal, TypedByteOrder = CardByteOrder.Reversed };
        settings.Format.Prefix = "x";
        settings.Format.AcceptOtherLengths = true;

        var typed = settings.TypedInputFormat();

        Assert.Equal(
            new CardInputFormat { Encoding = CardInputEncoding.Decimal, ByteOrder = CardByteOrder.Reversed, AcceptOtherLengths = true },
            typed);
    }

    [Fact]
    public void Normalize_RepairsAHandEditedFile()
    {
        var settings = new AppSettings
        {
            CardAssignment = new CardAssignmentSettings
            {
                Attribute = " (serialNumber=*) ",
                Format = null!,
                TypedEncoding = (CardInputEncoding)42,
                TypedByteOrder = (CardByteOrder)42,
                ScanGap = 5,
                Confirmed = new CardFormatSettings
                {
                    Prefix = new string('x', 40),
                    Suffix = "\r\n",
                    InputEncoding = (CardInputEncoding)9,
                    OutputEncoding = (CardOutputEncoding)9,
                    ByteOrder = (CardByteOrder)9,
                    Separator = (CardHexSeparator)9,
                    Padding = (CardDecimalPadding)9,
                    FixedWidth = 500,
                },
            },
        };

        settings.Normalize();
        var cards = settings.CardAssignment;

        Assert.Equal("serialNumber", cards.Attribute);
        Assert.NotNull(cards.Format);
        Assert.Equal(CardInputEncoding.Decimal, cards.TypedEncoding);
        Assert.Equal(CardByteOrder.AsRead, cards.TypedByteOrder);
        Assert.Equal(KeyboardLineClassifier.MinScanGap, cards.ScanGap);
        var confirmed = cards.Confirmed!;
        Assert.Equal(CardFormatSettings.MaxAffixLength, confirmed.Prefix.Length);
        Assert.Equal(string.Empty, confirmed.Suffix);
        Assert.Equal(CardInputEncoding.Hex, confirmed.InputEncoding);
        Assert.Equal(CardOutputEncoding.HexUpper, confirmed.OutputEncoding);
        Assert.Equal(CardByteOrder.AsRead, confirmed.ByteOrder);
        Assert.Equal(CardHexSeparator.None, confirmed.Separator);
        Assert.Equal(CardDecimalPadding.None, confirmed.Padding);
        Assert.Equal(CardOutputFormat.MaxFixedWidth, confirmed.FixedWidth);

        settings.CardAssignment = null!;
        settings.Normalize();
        Assert.NotNull(settings.CardAssignment);
    }

    [Theory]
    [InlineData("employeeNumber", "employeeNumber")]
    [InlineData(" extensionAttribute7 ", "extensionAttribute7")]
    [InlineData("msDS-cloudExtensionAttribute3", "msDS-cloudExtensionAttribute3")]
    [InlineData("", "serialNumber")]
    [InlineData(null, "serialNumber")]
    [InlineData("1.2.840.113556", "serialNumber")]
    [InlineData("serial number", "serialNumber")]
    [InlineData("numer_karty", "serialNumber")]
    public void Normalize_KeepsAnLdapDisplayNameOnly(string? attribute, string expected)
    {
        var settings = new CardAssignmentSettings { Attribute = attribute! };

        settings.Normalize();

        Assert.Equal(expected, settings.Attribute);
    }

    [Fact]
    public void Normalize_KeepsAtMostTwoLookupAttributes_WithoutDuplicatesTheCardAttributeOrBadNames()
    {
        // T8: "Also look in" holds at most two attributes besides the card attribute, normalized like it.
        var settings = new CardAssignmentSettings
        {
            Attribute = "serialNumber",
            LookupAttributes = [" uLLegPracCSN ", "SERIALNUMBER", "ullegpraccsn", "(cn=*)", "", null!, "employeeID", "extensionAttribute1"],
        };

        settings.Normalize();

        Assert.Equal(["uLLegPracCSN", "employeeID"], settings.LookupAttributes);

        settings.LookupAttributes = null!;
        settings.Normalize();
        Assert.Empty(settings.LookupAttributes);
    }

    [Fact]
    public void Normalize_DropsTheCardAttributeFromTheLookupAttributes_AfterItWasRepaired()
    {
        // A bad card attribute becomes serialNumber first; "Also look in" then never repeats it.
        var settings = new CardAssignmentSettings { Attribute = " ", LookupAttributes = ["serialNumber", "employeeNumber"] };

        settings.Normalize();

        Assert.Equal("serialNumber", settings.Attribute);
        Assert.Equal(["employeeNumber"], settings.LookupAttributes);
    }

    [Fact]
    public void Normalize_ClampsTheGapAndTheWidth_AndDropsControlCharactersOfThePrefix()
    {
        var settings = new CardAssignmentSettings { ScanGap = 1_000 };
        settings.Format.FixedWidth = 0;
        settings.Format.Prefix = "\u0002x";
        settings.Format.Suffix = null!;

        settings.Normalize();

        Assert.Equal(KeyboardLineClassifier.MaxScanGap, settings.ScanGap);
        Assert.Equal(CardOutputFormat.MinFixedWidth, settings.Format.FixedWidth);
        Assert.Equal("x", settings.Format.Prefix);
        Assert.Equal(string.Empty, settings.Format.Suffix);
    }

    [Fact]
    public void TheSettings_RoundTripThroughTheSettingsFile()
    {
        var settings = new AppSettings();
        var cards = settings.CardAssignment;
        cards.Attribute = "employeeID";
        cards.IncludePeopleWithCard = true;
        cards.Format.InputEncoding = CardInputEncoding.Decimal;
        cards.Format.OutputEncoding = CardOutputEncoding.Decimal;
        cards.Format.ByteOrder = CardByteOrder.Reversed;
        cards.Format.Padding = CardDecimalPadding.FullWidth;
        cards.Format.EndLinesAfterPause = true;
        cards.Sounds = false;
        cards.ScanGap = 72;
        cards.LookupAttributes = ["uLLegPracCSN", "employeeNumber"];
        cards.ShowPhotos = false;
        cards.Confirm();

        var json = JsonSettingsStore.Serialize(settings);
        var read = JsonSerializer.Deserialize<AppSettings>(json, JsonSettingsStore.SerializerOptions)!.CardAssignment;

        Assert.Contains("\"lookupAttributes\"", json, StringComparison.Ordinal);
        Assert.Contains("\"showPhotos\": false", json, StringComparison.Ordinal);
        Assert.Equal(["uLLegPracCSN", "employeeNumber"], read.LookupAttributes);
        Assert.False(read.ShowPhotos);

        Assert.Equal("employeeID", read.Attribute);
        Assert.True(read.IncludePeopleWithCard);
        Assert.Equal(cards.Format.ToInputFormat(), read.Format.ToInputFormat());
        Assert.Equal(cards.Format.ToOutputFormat(), read.Format.ToOutputFormat());
        Assert.True(read.Format.EndLinesAfterPause);
        Assert.False(read.Sounds);
        Assert.Equal(72, read.ScanGap);
        Assert.Equal(72, read.Classifier().ScanGap);
        Assert.False(read.NeedsCheck());
    }

    [Fact]
    public void AnUnknownChoiceInTheFile_ReadsAsTheDefault_AndDoesNotSpoilTheOtherSettings()
    {
        // A later version may add an output encoding: an older one must not treat the whole file as corrupt.
        const string json = """
            {
              "language": "pl",
              "cardAssignment": {
                "attribute": "employeeNumber",
                "format": { "outputEncoding": "Wiegand26", "separator": "Pipe", "inputEncoding": "Octal" },
                "typedByteOrder": "Middle",
                "sounds": false
              }
            }
            """;

        var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonSettingsStore.SerializerOptions)!;
        settings.Normalize();

        Assert.Equal("pl", settings.Language);
        Assert.Equal("employeeNumber", settings.CardAssignment.Attribute);
        Assert.Equal(CardOutputEncoding.HexUpper, settings.CardAssignment.Format.OutputEncoding);
        Assert.Equal(CardHexSeparator.None, settings.CardAssignment.Format.Separator);
        Assert.Equal(CardInputEncoding.Hex, settings.CardAssignment.Format.InputEncoding);
        Assert.Equal(CardByteOrder.AsRead, settings.CardAssignment.TypedByteOrder);
        Assert.False(settings.CardAssignment.Sounds);
    }

    [Theory]
    [InlineData("\"Octal\"")]
    [InlineData("null")]
    [InlineData("7")]
    [InlineData("true")]
    public void AnUnknownTypedEncoding_ReadsAsDecimal_ItsDefault(string value)
    {
        // D4: the typed entry is decimal by default (the number printed on a card), not the enum's first member (hex).
        var json = $$"""{ "cardAssignment": { "typedEncoding": {{value}} } }""";

        var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonSettingsStore.SerializerOptions)!;
        settings.Normalize();

        Assert.Equal(CardInputEncoding.Decimal, settings.CardAssignment.TypedEncoding);
    }

    [Fact]
    public void TheTypedEncoding_IsWrittenByName_AndReadBack()
    {
        var settings = new AppSettings();
        settings.CardAssignment.TypedEncoding = CardInputEncoding.Hex;

        var json = JsonSettingsStore.Serialize(settings);
        var read = JsonSerializer.Deserialize<AppSettings>(json, JsonSettingsStore.SerializerOptions)!;

        Assert.Contains("\"typedEncoding\": \"Hex\"", json, StringComparison.Ordinal);
        Assert.Equal(CardInputEncoding.Hex, read.CardAssignment.TypedEncoding);
    }

    [Fact]
    public void TheSettings_HaveChoicesOnly()
    {
        // D16: a new property must be a choice or a timing; this list is the review point for anything added later. Every
        // public property is listed - the serializer writes read-only ones too.
        Assert.Equal(
            ["Attribute", "Confirmed", "Format", "IncludePeopleWithCard", "LookupAttributes", "ScanGap", "ShowPhotos", "Sounds", "TypedByteOrder", "TypedEncoding"],
            PersistedNames(typeof(CardAssignmentSettings)));
        Assert.Equal(
            ["AcceptOtherLengths", "ByteOrder", "EndLinesAfterPause", "FixedWidth", "InputEncoding", "OutputEncoding", "Padding", "Prefix", "Separator", "Suffix"],
            PersistedNames(typeof(CardFormatSettings)));
    }

    [Fact]
    public void AFileOfAnOlderVersion_WithoutTheLookupChoices_ReadsAsTheDefaults()
    {
        const string json = """{ "cardAssignment": { "attribute": "employeeNumber" } }""";

        var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonSettingsStore.SerializerOptions)!;
        settings.Normalize();

        Assert.Empty(settings.CardAssignment.LookupAttributes);
        Assert.True(settings.CardAssignment.ShowPhotos);
    }

    [Fact]
    public void ToString_CountsTheLookupAttributes_WithoutNamingThem()
    {
        var settings = new CardAssignmentSettings { LookupAttributes = ["uLLegPracCSN"] };

        Assert.DoesNotContain("uLLegPracCSN", settings.ToString(), StringComparison.Ordinal);
        Assert.Contains("LookupAttributes = 1", settings.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSettingsFile_HoldsNoScannedText()
    {
        // A walk's settings after a check scan: the reads go through the keyboard source, the gap is learned from them,
        // the format is confirmed and saved – the file then holds the choices and the gap, never what the reader sent.
        const string scanned = "04A1B2C3";
        var token = TestContext.Current.CancellationToken;
        var store = new TestDoubles.InMemorySettingsStore();
        await using var source = new KeyboardCardSource();
        var timing = new KeyTiming([0, 9, 18, 30, 39, 48, 60, 69]);
        source.Submit(scanned, timing);
        source.Submit(scanned, timing);
        var reads = new List<CardRead>();
        await foreach (var read in source.ReadAsync(token))
        {
            reads.Add(read);
            if (reads.Count == 2)
            {
                break;
            }
        }

        var learned = KeyboardLineClassifier.Default.Learn([timing, timing]);
        await store.UpdateAsync(s =>
        {
            s.CardAssignment.ScanGap = learned.ScanGap;
            s.CardAssignment.Format.Prefix = string.Empty;
            s.CardAssignment.Confirm();
        }, token);
        var json = JsonSettingsStore.Serialize(store.Current);

        Assert.All(reads, r => Assert.Equal(scanned, r.RawText));
        Assert.DoesNotContain(scanned, json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("04:A1", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("77705923", json, StringComparison.Ordinal);
        Assert.DoesNotContain("3283263748", json, StringComparison.Ordinal);
        Assert.Contains("\"scanGap\": 30", json, StringComparison.Ordinal);
        Assert.Contains("\"cardAssignment\"", json, StringComparison.Ordinal);
    }

    private static List<string> PersistedNames(Type type) =>
        [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetCustomAttribute<System.Text.Json.Serialization.JsonIgnoreAttribute>() is null)
            .Select(p => p.Name)
            .Order(StringComparer.Ordinal)];
}
