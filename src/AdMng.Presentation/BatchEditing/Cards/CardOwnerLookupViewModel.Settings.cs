using System.ComponentModel;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// The card settings pane of <em>Find card owner</em> (design note docs/dev/phase3-card-lookup.md section 5): ⚙ opens the walk's
/// own draft (<see cref="CardSettingsDraftViewModel"/>) over the schema of the window's session – one view and one picker for
/// both windows – and <em>Apply</em> saves it to the shared settings. A format changed here makes the next walk start with a
/// check scan (<see cref="CardAssignmentSettings.NeedsCheck"/>), as in the walk. While the pane is open the window takes no
/// lines (L3).
/// </summary>
public sealed partial class CardOwnerLookupViewModel
{
    /// <summary>The card the pane shows its example with (D8): <c>04 A1 B2 C3</c>.</summary>
    private static readonly CardUid ExampleCard = new([0x04, 0xA1, 0xB2, 0xC3]);

    /// <summary>The settings pane, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSettingsOpen), nameof(TakesLines), nameof(ReadyText))]
    public partial CardSettingsDraftViewModel? SettingsPane { get; private set; }

    public bool IsSettingsOpen => SettingsPane is not null;

    /// <summary>⚙: the pane with the saved settings and the choices of the window's session (T5).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenSettings))]
    private void OpenSettings()
    {
        if (!CanOpenSettings() || Services.Sessions.Current is not { } session)
        {
            return;
        }

        var settings = CurrentSettings;
        var schema = session.Schema;
        var pane = new CardSettingsDraftViewModel(
            Localizer, settings, settings.Attribute, (purpose, kept) => CardAttributeChoices.Build(schema, Localizer, purpose, kept));
        pane.PropertyChanged += OnPaneChanged;
        SettingsPane = pane;
        UpdatePane();
        RefreshCommands();
    }

    private bool CanOpenSettings() => !IsDisposed && !IsSettingsOpen && Services.Sessions.Current is not null;

    /// <summary><em>Apply</em>: the draft is saved to the shared card settings, which every card window reads.</summary>
    [RelayCommand(CanExecute = nameof(CanApplySettings))]
    private async Task ApplySettingsAsync()
    {
        if (SettingsPane is not { Error: null } pane || IsDisposed)
        {
            return;
        }

        var format = pane.Format();
        var attribute = pane.AttributeName;
        var include = pane.IncludePeopleWithCard;
        var typedEncoding = pane.TypedEncoding;
        var typedOrder = pane.TypedByteOrder;
        var sounds = pane.Sounds;
        var lookupAttributes = pane.LookupAttributes();
        var showPhotos = pane.ShowPhotos;
        CloseSettingsPane();
        RefreshCommands();
        await Services.Settings.UpdateAsync(s =>
        {
            var cards = s.CardAssignment;
            cards.Attribute = attribute;
            cards.IncludePeopleWithCard = include;
            cards.Format = format.Clone();
            cards.TypedEncoding = typedEncoding;
            cards.TypedByteOrder = typedOrder;
            cards.Sounds = sounds;
            cards.LookupAttributes = [.. lookupAttributes];
            cards.ShowPhotos = showPhotos;
        }).ConfigureAwait(true);
    }

    private bool CanApplySettings() => SettingsPane is { Error: null } && !IsDisposed;

    /// <summary><em>Cancel</em>: the draft is dropped.</summary>
    [RelayCommand]
    private void CancelSettings()
    {
        CloseSettingsPane();
        RefreshCommands();
    }

    private void CloseSettingsPane()
    {
        if (SettingsPane is { } pane)
        {
            pane.PropertyChanged -= OnPaneChanged;
            SettingsPane = null;
        }
    }

    private void OnPaneChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The texts the window sets itself are no choices.
        if (e.PropertyName is not (nameof(CardSettingsDraftViewModel.ApplyText) or nameof(CardSettingsDraftViewModel.Error)
            or nameof(CardSettingsDraftViewModel.AttributeNotes) or nameof(CardSettingsDraftViewModel.Example)
            or nameof(CardSettingsDraftViewModel.LivePreview)))
        {
            UpdatePane();
        }
    }

    /// <summary>
    /// Why Apply cannot be pressed (a Numeric String takes decimal values only, T4), the notes of the draft's attribute, the
    /// example and the live preview of the last line read. The lookup holds no scanned cards, so Apply says just <em>Apply</em>.
    /// </summary>
    private void UpdatePane()
    {
        if (SettingsPane is not { } pane)
        {
            return;
        }

        var attribute = pane.AttributeName;
        var format = pane.Format();
        var definition = Services.Sessions.Current?.Schema.FindAttribute(attribute);
        pane.ApplyText = Localizer[L.Common.Apply];
        pane.Error = definition is not null
            && CardAttributeKinds.Of(definition) == CardAttributeKind.Digits
            && !CardFormatRules.Allows(CardAttributeKind.Digits, format.ToOutputFormat())
                ? Localizer.Format(L.Cards.OutputDigitsOnly, attribute)
                : null;
        pane.AttributeNotes = string.Equals(attribute, Attr.EmployeeId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(attribute, Attr.EmployeeNumber, StringComparison.OrdinalIgnoreCase)
                ? [Localizer[L.Cards.HrNumberNote]]
                : [];
        pane.Example = CardUidFormatter.TryFormat(ExampleCard, ExampleCard.ToHex(), format.ToOutputFormat(), out var example)
            ? Localizer.Format(L.Cards.FormatExample, example)
            : string.Empty;
        pane.LivePreview = LivePreviewOf(format, definition);
        ApplySettingsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// The live preview of the draft (D8): the last line read before the pane opened, its invisible characters made visible, its
    /// bytes, the value in the draft's format (null when it does not fit the attribute), its largest gap and the other formats.
    /// </summary>
    private CardLivePreview? LivePreviewOf(CardFormatSettings format, AttributeDefinition? definition)
    {
        if (_previewLine is not { } line)
        {
            return null;
        }

        var input = format.ToInputFormat();
        var output = format.ToOutputFormat();
        var body = CardUidParser.TryStripAffixes(line.RawText, input, out var stripped, out _) ? stripped : line.RawText;
        var parsed = CardUidParser.Parse(body, input with { Prefix = string.Empty, Suffix = string.Empty });
        var value = CardUidFormatter.TryFormat(parsed.Uid, body, output, out var formatted)
            && (definition is null || CardFormatRules.Fits(definition, parsed.Uid, body, output).IsFit)
                ? formatted
                : null;
        var others = CardCheckScanViewModel.ReadingsOf(Localizer, body, input.Prefix, input.Suffix, input.AcceptOtherLengths);
        return new CardLivePreview(CardCheckScanViewModel.Visible(line.RawText), parsed.Uid?.Length, value, line.LargestGap, others);
    }
}
