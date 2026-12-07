using System.ComponentModel;
using AdMng.Core.Cards;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings.Catalog;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Settings;

/// <summary>
/// The <em>Cards</em> category of the settings window (design note docs/dev/v5-settings.md D14 as the owner decided it on
/// 2 December 2026): the card attribute - the one the card walk writes and <em>Find card owner</em> always searches - and
/// <em>Also look in</em> are chosen here with the pickers of the card lookup (docs/dev/phase3-card-lookup.md T5, the walk's own
/// <see cref="CardSettingsDraftViewModel"/> over the schema of the window's session; without a session the pickers are empty and
/// the remembered names stay), next to a summary: the attribute with its syntax and whose schema it is, what the reader sends and
/// how a number is stored, and whether the check scan confirmed that format. <em>Show photos</em> and <em>Sounds</em> are
/// switches. Only the reader's formats stay where a reader is (Find card owner ⚙, Assign cards → Settings…).
/// </summary>
/// <remarks>
/// A section of the settings window like <em>Computers</em>: it reads the draft (<see cref="Load"/>, which builds the pickers
/// again - the window itself is never replaced) and hands its values back (<see cref="Apply"/>). Another card attribute marks the
/// format not confirmed (the catalog's descriptor of <c>cards.attribute</c> drops the confirmation), so the next card walk starts
/// with a check scan (card note D6). Choices only, never a card value or a directory value (rule 1).
/// </remarks>
public sealed partial class CardSettingsSummaryViewModel : ObservableObject
{
    private const string AttributeCardId = "cards.attribute";

    private readonly ILocalizer _localizer;
    private readonly ISessionManager _sessions;
    private readonly ISettingsStore _settings;
    private CardAssignmentSettings _source = new();

    internal CardSettingsSummaryViewModel(DialogServices services, AppSettings source)
    {
        ArgumentNullException.ThrowIfNull(services);
        _localizer = services.Localizer;
        _sessions = services.Sessions;
        _settings = services.Settings;
        Load(source);
    }

    /// <summary>
    /// The pickers (the card lookup's T5): the card attribute (<c>Attribute</c>, purpose Assign) and <em>Also look in</em>
    /// (<c>LookupAttribute1</c>, <c>LookupAttribute2</c>, purpose Lookup, <em>None</em> first), <em>Show photos</em> and
    /// <em>Sounds</em>. Built again by <see cref="Load"/>.
    /// </summary>
    [ObservableProperty]
    public partial CardSettingsDraftViewModel Draft { get; private set; }

    /// <summary>The window's session has a schema: the pickers list its attributes. Without one they are disabled.</summary>
    [ObservableProperty]
    public partial bool HasSchema { get; private set; }

    /// <summary><em>Connect to choose the card attribute and see its type.</em> while there is no session, else null.</summary>
    public string? ConnectNote => HasSchema ? null : _localizer[L.Settings.Cards.ConnectToChoose];

    /// <summary>
    /// <em>uLLegPracCSN · Unicode String · schema of contoso.test</em>; <em>… · not in the schema of contoso.test</em>; without a
    /// session the name only.
    /// </summary>
    [ObservableProperty]
    public partial string AttributeSummary { get; private set; } = string.Empty;

    /// <summary><em>Also searched: employeeNumber</em> without a session (the pickers cannot show the names), else null.</summary>
    [ObservableProperty]
    public partial string? LookupSummary { get; private set; }

    /// <summary>What the reader sends: <em>Hex</em> or <em>Decimal</em>.</summary>
    [ObservableProperty]
    public partial string ReaderInputText { get; private set; } = string.Empty;

    /// <summary>How a number is stored: <em>Decimal, Reversed, without leading zeros</em>.</summary>
    [ObservableProperty]
    public partial string StoredOutputText { get; private set; } = string.Empty;

    /// <summary>
    /// The saved check scan confirmed the draft's reader format and the card attribute is the saved one, so Save keeps the
    /// confirmation; false: the next card walk starts with a check scan (<see cref="CardAssignmentSettings.NeedsCheck"/>).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmationText), nameof(ConfirmationKind))]
    public partial bool IsConfirmed { get; private set; }

    /// <summary>The kind of the pill: Ok when confirmed, Attention when the next walk checks the reader first.</summary>
    public Feedback.StatusPillKind ConfirmationKind => IsConfirmed ? Feedback.StatusPillKind.Ok : Feedback.StatusPillKind.Attention;

    /// <summary>The pill: <em>Confirmed with a check scan</em> or <em>Not confirmed – the next card walk starts with a check scan</em>.</summary>
    public string ConfirmationText => _localizer[IsConfirmed ? L.Settings.Cards.Confirmed : L.Settings.Cards.NotConfirmed];

    /// <summary>Reads the card settings of <paramref name="source"/> (the draft) and builds the pickers on the window's schema.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(Draft))]
    public void Load(AppSettings source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source.CardAssignment ?? new CardAssignmentSettings();
        var schema = _sessions.Current?.Schema;
        Func<CardAttributePurpose, IEnumerable<string>, IReadOnlyList<CardAttributeChoice>> choices = schema is null
            ? (_, _) => []
            : (purpose, kept) => CardAttributeChoices.Build(schema, _localizer, purpose, kept);
        if (Draft is { } old)
        {
            old.PropertyChanged -= OnDraftChanged;
        }

        var draft = new CardSettingsDraftViewModel(_localizer, _source, _source.Attribute, choices);
        draft.PropertyChanged += OnDraftChanged;
        HasSchema = schema is not null;
        Draft = draft;
        OnPropertyChanged(nameof(ConnectNote));
        ReaderInputText = _localizer[CardWalkText.InputKey(Format.InputEncoding)];
        Refresh();
    }

    /// <summary>Hands the choices back to <paramref name="target"/> (the draft): the attribute through its descriptor (D14).</summary>
    public void Apply(AppSettings target)
    {
        ArgumentNullException.ThrowIfNull(target);
        SettingsCatalog.Descriptor<string>(AttributeCardId).Set(target, Draft.AttributeName);
        var cards = target.CardAssignment ??= new CardAssignmentSettings();
        cards.LookupAttributes = [.. Draft.LookupAttributes()];
        cards.ShowPhotos = Draft.ShowPhotos;
        cards.Sounds = Draft.Sounds;
    }

    /// <summary>The choices only.</summary>
    public override string ToString() => $"CardSettingsSummary {{ Attribute = {Draft.AttributeName}, HasSchema = {HasSchema} }}";

    private void OnDraftChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, Draft))
        {
            Refresh();

            // The window counts its draft again (Draft is the name it hears from a section).
            OnPropertyChanged(nameof(Draft));
        }
    }

    /// <summary>The reader's format of the draft (changed where a reader is, or by an import).</summary>
    private CardFormatSettings Format => _source.Format ?? new CardFormatSettings();

    private void Refresh()
    {
        var name = Draft.AttributeName;
        var session = _sessions.Current;
        var definition = session?.Schema?.FindAttribute(name);
        AttributeSummary = session?.Schema is null
            ? name
            : definition is not null
                ? _localizer.Format(L.Settings.Cards.AttributeInSchema, definition.LdapName, _localizer[DisplayNames.SyntaxKey(definition.Syntax)], session.Info.DomainDnsName)
                : _localizer.Format(L.Settings.Cards.AttributeNotInSchema, name, session.Info.DomainDnsName);
        var lookups = Draft.LookupAttributes();
        LookupSummary = HasSchema || lookups.Count == 0 ? null : _localizer.Format(L.Settings.Cards.AlsoSearched, string.Join(", ", lookups));

        // What the walk stores: an attribute of digits only takes the saved output as the nearest one it takes (decimal in the
        // same byte order, card note T4), as the walk reads it at opening; without the schema the saved output as it is.
        var output = Format.ToOutputFormat();
        StoredOutputText = CardCheckScanViewModel.OutputName(_localizer,
            definition is not null && CardFormatRules.Fit(CardAttributeKinds.Of(definition), output) is { } fit ? fit : output);

        // The pill says what stays saved after Save: the window never writes the confirmation, and only another card attribute
        // drops it, so it is the saved settings' confirmation for the draft's format and the saved attribute.
        var saved = _settings.Current.CardAssignment ?? new CardAssignmentSettings();
        IsConfirmed = Format.SameChoicesAs(saved.Confirmed) && string.Equals(name, saved.Attribute, StringComparison.OrdinalIgnoreCase);
    }
}
