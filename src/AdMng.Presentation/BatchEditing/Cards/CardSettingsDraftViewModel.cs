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
/// <remarks>
/// The section <em>Find card owner</em> (docs/dev/phase3-card-lookup.md section 5, T8) holds <em>Also look in</em> – up to two
/// attributes the lookup searches besides the card attribute (<see cref="LookupAttribute1"/>, <see cref="LookupAttribute2"/>
/// from <see cref="LookupChoices"/>) – and <em>Show photos</em>. The attribute lists do not depend on the output any more: a
/// Numeric String attribute is always listed, and choosing it sets the decimal output (T4).
/// </remarks>
public sealed partial class CardSettingsDraftViewModel : ObservableObject
{
    // The names of Also look in as the draft holds them: the remembered ones until a picker changes ("" = None).
    private readonly string[] _lookupNames = [string.Empty, string.Empty];

    internal CardSettingsDraftViewModel(
        ILocalizer localizer,
        CardAssignmentSettings settings,
        string attribute,
        Func<CardAttributePurpose, IEnumerable<string>, IReadOnlyList<CardAttributeChoice>> choices)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(choices);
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
        ShowPhotos = settings.ShowPhotos;
        InputOptions = [.. Enum.GetValues<CardInputEncoding>().Select(e => new Option<CardInputEncoding>(e, localizer[CardWalkText.InputKey(e)]))];
        OutputOptions = [.. Enum.GetValues<CardOutputEncoding>().Select(e => new Option<CardOutputEncoding>(e, localizer[CardWalkText.OutputKey(e)]))];
        ByteOrderOptions = [.. Enum.GetValues<CardByteOrder>().Select(e => new Option<CardByteOrder>(e, localizer[CardWalkText.ByteOrderKey(e)]))];
        SeparatorOptions = [.. Enum.GetValues<CardHexSeparator>().Select(e => new Option<CardHexSeparator>(e, localizer[CardWalkText.SeparatorKey(e)]))];
        PaddingOptions = [.. Enum.GetValues<CardDecimalPadding>().Select(e => new Option<CardDecimalPadding>(e, localizer[CardWalkText.PaddingKey(e)]))];
        AttributeChoices = choices(CardAttributePurpose.Assign, [attribute]);
        Attribute = AttributeChoices.FirstOrDefault(c => string.Equals(c.LdapName, attribute, StringComparison.OrdinalIgnoreCase));

        // Also look in: None first, then what the lookup may search. A remembered name the list lacks (another domain's schema)
        // is kept by its name until the operator picks another entry – the draft never drops it silently (T6).
        var remembered = settings.LookupAttributes ?? [];
        var none = CardAttributeChoices.None(localizer);
        LookupChoices = [none, .. choices(CardAttributePurpose.Lookup, remembered)];
        _lookupNames[0] = remembered.ElementAtOrDefault(0) ?? string.Empty;
        _lookupNames[1] = remembered.ElementAtOrDefault(1) ?? string.Empty;
        LookupAttribute1 = LookupChoiceOf(_lookupNames[0]);
        LookupAttribute2 = LookupChoiceOf(_lookupNames[1]);
    }

    /// <summary>The attributes a card can go to (T5, purpose <em>Assign</em>).</summary>
    public IReadOnlyList<CardAttributeChoice> AttributeChoices { get; }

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

    /// <summary><em>Show photos</em> of <em>Find card owner</em> (T8).</summary>
    [ObservableProperty]
    public partial bool ShowPhotos { get; set; }

    /// <summary>
    /// <em>None</em>, then the attributes <em>Find card owner</em> may search besides the card attribute (T5, purpose
    /// <em>Lookup</em>).
    /// </summary>
    public IReadOnlyList<CardAttributeChoice> LookupChoices { get; }

    /// <summary>
    /// The first <em>Also look in</em> attribute (<see cref="CardAttributeChoice.IsNone"/> for none; null while a remembered
    /// name is not listed).
    /// </summary>
    [ObservableProperty]
    public partial CardAttributeChoice? LookupAttribute1 { get; set; }

    /// <summary>The second <em>Also look in</em> attribute.</summary>
    [ObservableProperty]
    public partial CardAttributeChoice? LookupAttribute2 { get; set; }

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

    /// <summary>
    /// The <em>Also look in</em> names of the draft, as the settings keep them (<see cref="CardAssignmentSettings.Normalize"/>
    /// drops a repeat and the card attribute when they are saved).
    /// </summary>
    public IReadOnlyList<string> LookupAttributes() => [.. _lookupNames.Where(n => n.Length > 0)];

    partial void OnAttributeChanged(CardAttributeChoice? value)
    {
        if (value is null)
        {
            return;
        }

        AttributeName = value.LdapName;

        // A Numeric String takes decimal values only (T4): choosing it sets the nearest format it takes.
        if (CardFormatRules.Fit(value.Kind, Format().ToOutputFormat()) is { } fit && fit.Encoding != OutputEncoding)
        {
            OutputEncoding = fit.Encoding;
        }
    }

    // A null selection is the list's (a remembered name it lacks), never the operator's: the name stays. None clears it.
    partial void OnLookupAttribute1Changed(CardAttributeChoice? value)
    {
        if (value is not null)
        {
            _lookupNames[0] = value.LdapName;
        }
    }

    partial void OnLookupAttribute2Changed(CardAttributeChoice? value)
    {
        if (value is not null)
        {
            _lookupNames[1] = value.LdapName;
        }
    }

    private CardAttributeChoice? LookupChoiceOf(string name) =>
        LookupChoices.FirstOrDefault(c => string.Equals(c.LdapName, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The choices only.</summary>
    public override string ToString() =>
        $"CardSettingsDraft {{ Attribute = {AttributeName}, Output = {OutputEncoding}, LookupAttributes = {LookupAttributes().Count} }}";
}
