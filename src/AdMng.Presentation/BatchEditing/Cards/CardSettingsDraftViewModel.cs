using AdMng.Core.Cards;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// The settings pane of the card walk (design note docs/dev/phase3-card-assignment.md D8, D9, D16): a draft of the choices –
/// the attribute, <em>Also people who already have a card</em>, the input, the output, the typed entry's format and
/// <em>Sounds</em> – that the walk applies with <em>Apply</em> or drops with <em>Cancel</em>. While it is open the walk is
/// paused. What Apply will do (<see cref="ApplyText"/>) and why it cannot (<see cref="Error"/>) are set by the walk, which
/// knows the scanned cards.
/// </summary>
public sealed partial class CardSettingsDraftViewModel : ObservableObject
{
    private readonly Func<bool, IReadOnlyList<CardAttributeChoice>> _choices;

    internal CardSettingsDraftViewModel(
        ILocalizer localizer,
        CardAssignmentSettings settings,
        string attribute,
        Func<bool, IReadOnlyList<CardAttributeChoice>> choices)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        _choices = choices ?? throw new ArgumentNullException(nameof(choices));
        ArgumentNullException.ThrowIfNull(settings);
        AttributeName = attribute ?? throw new ArgumentNullException(nameof(attribute));
        var format = settings.Format ?? new CardFormatSettings();
        IncludePeopleWithCard = settings.IncludePeopleWithCard;
        InputEncoding = format.InputEncoding;
        Prefix = format.Prefix;
        Suffix = format.Suffix;
        AcceptOtherLengths = format.AcceptOtherLengths;
        EndLinesAfterPause = format.EndLinesAfterPause;
        OutputEncoding = format.OutputEncoding;
        ByteOrder = format.ByteOrder;
        Separator = format.Separator;
        Padding = format.Padding;
        FixedWidth = format.FixedWidth;
        TypedEncoding = settings.TypedEncoding;
        TypedByteOrder = settings.TypedByteOrder;
        Sounds = settings.Sounds;
        InputOptions = [.. Enum.GetValues<CardInputEncoding>().Select(e => new Option<CardInputEncoding>(e, localizer[CardWalkText.InputKey(e)]))];
        OutputOptions = [.. Enum.GetValues<CardOutputEncoding>().Select(e => new Option<CardOutputEncoding>(e, localizer[CardWalkText.OutputKey(e)]))];
        ByteOrderOptions = [.. Enum.GetValues<CardByteOrder>().Select(e => new Option<CardByteOrder>(e, localizer[CardWalkText.ByteOrderKey(e)]))];
        SeparatorOptions = [.. Enum.GetValues<CardHexSeparator>().Select(e => new Option<CardHexSeparator>(e, localizer[CardWalkText.SeparatorKey(e)]))];
        PaddingOptions = [.. Enum.GetValues<CardDecimalPadding>().Select(e => new Option<CardDecimalPadding>(e, localizer[CardWalkText.PaddingKey(e)]))];
        AttributeChoices = choices(OutputEncoding == CardOutputEncoding.Decimal);
        Attribute = AttributeChoices.FirstOrDefault(c => string.Equals(c.LdapName, attribute, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The attributes a card can go to (NumericString ones only while the output is decimal).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CardAttributeChoice> AttributeChoices { get; private set; }

    /// <summary>The chosen attribute (null without a schema: the walk's attribute stays).</summary>
    [ObservableProperty]
    public partial CardAttributeChoice? Attribute { get; set; }

    /// <summary>The LDAP name of the chosen attribute.</summary>
    public string AttributeName { get; private set; }

    [ObservableProperty]
    public partial bool IncludePeopleWithCard { get; set; }

    [ObservableProperty]
    public partial CardInputEncoding InputEncoding { get; set; }

    [ObservableProperty]
    public partial string Prefix { get; set; }

    [ObservableProperty]
    public partial string Suffix { get; set; }

    [ObservableProperty]
    public partial bool AcceptOtherLengths { get; set; }

    [ObservableProperty]
    public partial bool EndLinesAfterPause { get; set; }

    [ObservableProperty]
    public partial CardOutputEncoding OutputEncoding { get; set; }

    [ObservableProperty]
    public partial CardByteOrder ByteOrder { get; set; }

    [ObservableProperty]
    public partial CardHexSeparator Separator { get; set; }

    [ObservableProperty]
    public partial CardDecimalPadding Padding { get; set; }

    [ObservableProperty]
    public partial int FixedWidth { get; set; }

    [ObservableProperty]
    public partial CardInputEncoding TypedEncoding { get; set; }

    [ObservableProperty]
    public partial CardByteOrder TypedByteOrder { get; set; }

    [ObservableProperty]
    public partial bool Sounds { get; set; }

    public IReadOnlyList<Option<CardInputEncoding>> InputOptions { get; }

    public IReadOnlyList<Option<CardOutputEncoding>> OutputOptions { get; }

    public IReadOnlyList<Option<CardByteOrder>> ByteOrderOptions { get; }

    public IReadOnlyList<Option<CardHexSeparator>> SeparatorOptions { get; }

    public IReadOnlyList<Option<CardDecimalPadding>> PaddingOptions { get; }

    /// <summary>
    /// "Apply", or "Apply – 30 scanned cards will be shown in the new format", or "Apply – the current values are read again
    /// and 30 scanned cards are checked again" (D8).
    /// </summary>
    [ObservableProperty]
    public partial string ApplyText { get; internal set; } = string.Empty;

    /// <summary>Why Apply cannot be pressed: the first scanned card that does not fit the draft (D11), or null.</summary>
    [ObservableProperty]
    public partial string? Error { get; internal set; }

    /// <summary>The notes under the picker for the chosen attribute (D9).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> AttributeNotes { get; internal set; } = [];

    /// <summary>"Example: 04A1B2C3" – the sample card in the draft's output.</summary>
    [ObservableProperty]
    public partial string Example { get; internal set; } = string.Empty;

    /// <summary>The last scan in the draft's format, with its bytes, largest gap and the other formats (D8), or null.</summary>
    [ObservableProperty]
    public partial CardLivePreview? LivePreview { get; internal set; }

    /// <summary>The input and output of the draft, normalized as the saved settings are (the rows are rendered with it).</summary>
    public CardFormatSettings Format()
    {
        var format = new CardFormatSettings
        {
            InputEncoding = InputEncoding,
            Prefix = Prefix ?? string.Empty,
            Suffix = Suffix ?? string.Empty,
            AcceptOtherLengths = AcceptOtherLengths,
            EndLinesAfterPause = EndLinesAfterPause,
            OutputEncoding = OutputEncoding,
            ByteOrder = ByteOrder,
            Separator = Separator,
            Padding = Padding,
            FixedWidth = FixedWidth,
        };
        format.Normalize();
        return format;
    }

    partial void OnAttributeChanged(CardAttributeChoice? value)
    {
        if (value is not null)
        {
            AttributeName = value.LdapName;
        }
    }

    partial void OnOutputEncodingChanged(CardOutputEncoding value)
    {
        // NumericString attributes take decimal values only (D9): the list follows the output.
        var name = AttributeName;
        AttributeChoices = _choices(value == CardOutputEncoding.Decimal);
        Attribute = AttributeChoices.FirstOrDefault(c => string.Equals(c.LdapName, name, StringComparison.OrdinalIgnoreCase))
            ?? AttributeChoices.FirstOrDefault();
    }

    /// <summary>The choices only.</summary>
    public override string ToString() => $"CardSettingsDraft {{ Attribute = {AttributeName}, Output = {OutputEncoding} }}";
}
