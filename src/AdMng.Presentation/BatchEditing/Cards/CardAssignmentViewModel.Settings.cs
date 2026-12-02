using System.ComponentModel;
using AdMng.Core.Cards;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// The settings pane, the check scan, the format offers and the typed entry of the walk (design note
/// docs/dev/phase3-card-assignment.md D4, D6, D8, D9, D16).
/// </summary>
public sealed partial class CardAssignmentViewModel
{
    // ---- The settings pane (D8, D9) ----------------------------------------------------------------------

    /// <summary>
    /// <em>Settings…</em> (Alt+O): the pane over the step with a draft of the choices; the walk is paused. Not while a question
    /// is pending: the Replace question holds a card in the walk's format.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanOpenSettings))]
    private void OpenSettings()
    {
        if (!CanOpenSettings())
        {
            return;
        }

        var pane = new CardSettingsDraftViewModel(
            _localizer, CardSettings, Attribute, (purpose, kept) => CardAttributeChoices.Build(Schema, _localizer, purpose, kept));
        pane.PropertyChanged += OnPaneChanged;
        SettingsPane = pane;
        UpdatePane();
        Refresh();
    }

    private bool CanOpenSettings() =>
        !_disposed && !IsSessionEnded && !IsSettingsOpen && CheckScan is null && !IsTypedEntryOpen && Question is null;

    /// <summary>
    /// <em>Apply</em>: the choices are saved, every scanned card is shown in the new format and checked again in memory; another
    /// attribute reads the values and the cards already assigned again (D8, D9). Not while a scanned card does not fit.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanApplySettings))]
    private async Task ApplySettingsAsync()
    {
        if (SettingsPane is not { Error: null } pane)
        {
            return;
        }

        var format = pane.Format();
        var attribute = pane.AttributeName;
        var attributeChanged = !string.Equals(attribute, Attribute, StringComparison.OrdinalIgnoreCase);
        var include = pane.IncludePeopleWithCard;
        var includeChanged = include != IncludePeopleWithCard;
        var typedEncoding = pane.TypedEncoding;
        var typedOrder = pane.TypedByteOrder;
        var sounds = pane.Sounds;
        var lookupAttributes = pane.LookupAttributes();
        var showPhotos = pane.ShowPhotos;

        // The pane's error was computed when a choice changed: every scanned card must still fit now, or Apply would leave
        // the cards it cannot render in the old format (D8: no card is dropped or left behind by an Apply).
        if (RenderAll(format, Schema.FindAttribute(attribute), attribute, apply: false) is { } error)
        {
            pane.Error = error;
            ApplySettingsCommand.NotifyCanExecuteChanged();
            Play(ScanTone.Rejected);
            return;
        }

        // The rows and the attribute change before the save is awaited: a line scanned while it runs is taken in the new
        // choices, so no card is left in the old format next to the others. Another attribute starts the read of its values
        // and cards here too: its synchronous start drops the old attribute's ones, so such a line is rejected while the
        // values are read (D3) and is Checking… while the cards are, never checked against the cards of the old attribute.
        CloseSettingsPane();
        DropMoveOffer();
        RenderAll(format, Schema.FindAttribute(attribute), attribute, apply: true);
        Task? reading = null;
        if (attributeChanged)
        {
            Attribute = attribute;
            reading = ReadAllAsync();
        }

        // The operator chose the attribute now (T6): the note about the remembered one goes.
        SetAttributeWarning(null);

        await SaveSettingsAsync(settings =>
        {
            settings.Attribute = attribute;

            // A window of Assign a new card… turned the option on for itself only: it is saved only when the operator changed it.
            if (includeChanged || !Request.Reissue)
            {
                settings.IncludePeopleWithCard = include;
            }

            settings.Format = format.Clone();
            settings.TypedEncoding = typedEncoding;
            settings.TypedByteOrder = typedOrder;
            settings.Sounds = sounds;
            settings.LookupAttributes = [.. lookupAttributes];
            settings.ShowPhotos = showPhotos;
        }).ConfigureAwait(true);
        if (_disposed || IsSessionEnded)
        {
            return;
        }

        _source.Classifier = CardSettings.Classifier();
        TypedEncoding = typedEncoding;
        TypedByteOrder = typedOrder;
        AttributeChoices = BuildChoices(attribute);
        if (reading is not null)
        {
            await reading.ConfigureAwait(true);
        }
        else
        {
            RecheckAll();
            if (CurrentRow is null)
            {
                SetCurrent(NextAwaiting(null));
            }
            else if (includeChanged)
            {
                MoveOnFromCurrentWithCard();
            }
        }

        Refresh();
    }

    private bool CanApplySettings() => SettingsPane is { Error: null } && !_disposed && !IsSessionEnded;

    /// <summary><em>Cancel</em>: the draft is dropped.</summary>
    [RelayCommand]
    private void CancelSettings()
    {
        CloseSettingsPane();
        Refresh();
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
        // The texts the walk sets itself are no choices (setting them must not compute them again).
        if (e.PropertyName is not (nameof(CardSettingsDraftViewModel.ApplyText) or nameof(CardSettingsDraftViewModel.Error)
            or nameof(CardSettingsDraftViewModel.AttributeNotes) or nameof(CardSettingsDraftViewModel.Example)
            or nameof(CardSettingsDraftViewModel.LivePreview)))
        {
            UpdatePane();
        }
    }

    /// <summary>What Apply will do, why it cannot, the notes of the draft's attribute and the example (D8, D9, D11).</summary>
    private void UpdatePane()
    {
        if (SettingsPane is not { } pane)
        {
            return;
        }

        var attribute = pane.AttributeName;
        var format = pane.Format();
        var readAgain = !string.Equals(attribute, Attribute, StringComparison.OrdinalIgnoreCase);

        // "Apply" alone while the draft changes no value the scanned cards show, and while a card does not fit it: the disabled
        // Apply cannot run, so it counts nothing it would do, with another attribute too (D8).
        var (error, values) = RenderedValues(format, Schema.FindAttribute(attribute), attribute);
        var shown = error is not null ? 0
            : readAgain ? Rows.Count(r => r.HasScan)
            : values.Count(v => !string.Equals(v.Value, v.Row.Scan?.Value, StringComparison.Ordinal));
        pane.ApplyText = CardWalkText.ApplyText(_localizer, shown, readAgain);
        pane.Error = KindError(attribute, format) ?? error;
        pane.AttributeNotes = NotesFor(attribute);
        pane.Example = CardUidFormatter.TryFormat(ExampleCard, ExampleCard.ToHex(), format.ToOutputFormat(), out var example)
            ? _localizer.Format(L.Cards.FormatExample, example)
            : string.Empty;
        pane.LivePreview = LivePreviewOf(format, attribute);
        ApplySettingsCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Why the draft's output does not fit the kind of its attribute (docs/dev/phase3-card-lookup.md T4: <em>Apply</em> goes
    /// through <see cref="CardFormatRules"/>), or null: a Numeric String takes decimal values only.
    /// </summary>
    private string? KindError(string attribute, CardFormatSettings format) =>
        Schema.FindAttribute(attribute) is { } definition
        && CardAttributeKinds.Of(definition) == CardAttributeKind.Digits
        && !CardFormatRules.Allows(CardAttributeKind.Digits, format.ToOutputFormat())
            ? _localizer.Format(L.Cards.OutputDigitsOnly, attribute)
            : null;

    /// <summary>
    /// The live preview of the draft (D8): the last line of the reader with its invisible characters made visible, its bytes,
    /// the value in the draft's format (null when it does not fit), its largest gap and the other formats. Memory only.
    /// </summary>
    private CardLivePreview? LivePreviewOf(CardFormatSettings format, string attribute)
    {
        if (_lastLine is not { } line)
        {
            return null;
        }

        var input = format.ToInputFormat();
        var body = CardUidParser.TryStripAffixes(line.RawText, input, out var stripped, out _) ? stripped : line.RawText;
        var parsed = CardUidParser.Parse(body, input with { Prefix = string.Empty, Suffix = string.Empty });
        var rendered = Render(line.RawText, null, input, format.ToOutputFormat(), Schema.FindAttribute(attribute), attribute, offers: false);
        var others = CardCheckScanViewModel.ReadingsOf(_localizer, body, input.Prefix, input.Suffix, input.AcceptOtherLengths);
        return new CardLivePreview(CardCheckScanViewModel.Visible(line.RawText), parsed.Uid?.Length, rendered.Value, line.LargestGap, others);
    }

    /// <summary>
    /// Renders every scanned card in <paramref name="format"/> for <paramref name="attribute"/> (from its bytes, else from its
    /// raw text, D8; a typed number with the entry's own input, D4): the reason of the first card that does not fit, or null;
    /// with <paramref name="apply"/> and no failure the rows show the new values.
    /// </summary>
    private string? RenderAll(CardFormatSettings format, AttributeDefinition? definition, string attribute, bool apply)
    {
        var (error, values) = RenderedValues(format, definition, attribute);
        if (error is null && apply)
        {
            foreach (var (row, value) in values)
            {
                row.Rerender(value);
            }
        }

        return error;
    }

    /// <summary>The scanned cards rendered as <see cref="RenderAll"/> does: the values, or the reason of the first that does not fit.</summary>
    private (string? Error, List<(CardPersonRowViewModel Row, string Value)> Values) RenderedValues(
        CardFormatSettings format, AttributeDefinition? definition, string attribute)
    {
        var input = format.ToInputFormat();
        var output = format.ToOutputFormat();
        var values = new List<(CardPersonRowViewModel Row, string Value)>();
        foreach (var row in Rows)
        {
            if (row.Scan is not { } scan)
            {
                continue;
            }

            var rendered = Render(scan.RawText, scan.Uid, scan.EntryInput ?? input, output, definition, attribute, offers: false);
            if (rendered.Value is not { } value)
            {
                return (rendered.Rejection?.Text, values);
            }

            values.Add((row, value));
        }

        return (null, values);
    }

    /// <summary>
    /// Changes the input of the format without the pane (the offers of a note: <em>Read input as decimal</em>, <em>Remove
    /// prefix</em>, <em>End lines after a pause</em>): saved, the cards keep their bytes (D8). False when a card would not fit,
    /// and while the settings pane is open (its Apply would write the draft's older input back). <paramref name="rendered"/>
    /// changes the rows further in the new format before the save is awaited (<em>It sends decimal</em>).
    /// </summary>
    private async Task<bool> ChangeFormatAsync(Action<CardFormatSettings> change, Action<CardFormatSettings>? rendered = null)
    {
        if (!CanChangeFormat())
        {
            return false;
        }

        var format = CardSettings.Format.Clone();
        change(format);
        if (RenderAll(format, AttributeDefinition, Attribute, apply: false) is { } error)
        {
            Reject(new CardWalkNote(CardNoteKind.Error, L.Cards.SettingsTitle, error));
            return false;
        }

        // The rows and the note change before the save is awaited: a line scanned while it runs is taken in the new format
        // and keeps its own note.
        _pendingMove = null;
        RenderAll(format, AttributeDefinition, Attribute, apply: true);
        Note = null;
        rendered?.Invoke(format);
        await SaveSettingsAsync(settings => settings.Format = format.Clone()).ConfigureAwait(true);
        if (_disposed || IsSessionEnded)
        {
            return false;
        }

        RecheckAll();
        Refresh();
        return true;
    }

    private bool CanChangeFormat() => !_disposed && !IsSessionEnded && !IsSettingsOpen;

    /// <summary><em>Read input as decimal</em>: the offer of a decimal number read in Hex mode (D7).</summary>
    [RelayCommand(CanExecute = nameof(CanChangeFormat))]
    private Task ReadAsDecimalAsync() => ChangeFormatAsync(f => f.InputEncoding = CardInputEncoding.Decimal);

    /// <summary><em>Read input as hex</em>: the offer of hex digits read in Decimal mode (D7).</summary>
    [RelayCommand(CanExecute = nameof(CanChangeFormat))]
    private Task ReadAsHexAsync() => ChangeFormatAsync(f => f.InputEncoding = CardInputEncoding.Hex);

    /// <summary><em>Remove prefix "x"</em>: the offer of a repeated foreign prefix (D6).</summary>
    [RelayCommand(CanExecute = nameof(CanChangeFormat))]
    private Task RemovePrefixAsync(string? prefix) => string.IsNullOrEmpty(prefix) ? Task.CompletedTask : ChangeFormatAsync(f => f.Prefix = prefix);

    /// <summary><em>Remove suffix "x"</em>: the offer of a repeated foreign suffix (D6).</summary>
    [RelayCommand(CanExecute = nameof(CanChangeFormat))]
    private Task RemoveSuffixAsync(string? suffix) => string.IsNullOrEmpty(suffix) ? Task.CompletedTask : ChangeFormatAsync(f => f.Suffix = suffix);

    /// <summary><em>End lines after a pause</em>: the offer of a reader that sends no line end (D4).</summary>
    [RelayCommand(CanExecute = nameof(CanChangeFormat))]
    private Task EndLinesAfterPauseAsync() => ChangeFormatAsync(f => f.EndLinesAfterPause = true);

    // ---- The digits-only question (D6) -------------------------------------------------------------------

    /// <summary>
    /// <em>It sends decimal</em>: the input becomes decimal, and the digits-only cards of the walk – read as hex – are read
    /// again from their raw text as decimal: those on the rows, those <em>Undo last scan</em> keeps to bring back, and the
    /// last card of the repeated-read memory. A typed number is never <em>Digits only</em> (it has the entry's own format),
    /// so it stays as typed. A card on a row that no longer fits (a fixed width; D8: rejected, never cut) is removed and its
    /// row waits again: the note names the first such card and why, with the rejection tone, and when nobody was current the
    /// first person waiting is current (D3). The rows change before the save is awaited, as every format change does.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAnswerDigits))]
    private async Task SendsDecimalAsync()
    {
        _digitsQuestion = false;
        Question = null;
        await ChangeFormatAsync(f => f.InputEncoding = CardInputEncoding.Decimal, ReadDigitsOnlyAsDecimal).ConfigureAwait(true);
        Refresh();
    }

    /// <summary>The digits-only cards of the walk read again in <paramref name="format"/> (decimal input), see <see cref="SendsDecimalAsync"/>.</summary>
    private void ReadDigitsOnlyAsDecimal(CardFormatSettings format)
    {
        var removed = new List<(CardPersonRowViewModel Row, string Reason)>();
        foreach (var row in Rows)
        {
            if (row.Scan is not { DigitsOnly: true } scan)
            {
                continue;
            }

            if (ReadAsDecimal(scan, format, out var rejection) is { } again)
            {
                row.Rescan(again);
                row.SetCheck(CheckOf(row, again.Value));
            }
            else
            {
                row.RemoveCard();
                _lateCandidates.Remove(row);
                removed.Add((row, rejection ?? string.Empty));
            }
        }

        for (var i = 0; i < _undo.Count; i++)
        {
            var entry = _undo[i];
            _undo[i] = entry with { Rows = [.. entry.Rows.Select(r => (r.Row, ReadAsDecimal(r.Before, format)))] };
        }

        if (_lastAccepted is { DigitsOnly: true } last)
        {
            _lastAccepted = ReadAsDecimal(last, format, out _);
        }

        if (CurrentRow is null)
        {
            SetCurrent(NextAwaiting(null));
        }

        if (removed is [var (first, reason), ..])
        {
            Reject(new CardWalkNote(
                CardNoteKind.Error,
                CardWalkText.DecimalRemovedKey(removed.Count),
                CardWalkText.DecimalRemoved(_localizer, removed.Count, first.Name, first.Number, reason)));
        }
    }

    /// <summary>
    /// A digits-only card read again from its raw text in <paramref name="format"/> (decimal input), or null with the reason
    /// when it no longer fits.
    /// </summary>
    private CardScan? ReadAsDecimal(CardScan scan, CardFormatSettings format, out string? rejection)
    {
        var rendered = Render(scan.RawText, null, format.ToInputFormat(), format.ToOutputFormat(), AttributeDefinition, Attribute, offers: false);
        rejection = rendered.Rejection?.Text;
        return rendered.Value is { } value
            ? scan with { Uid = rendered.Uid, Value = value, DigitsOnly = false, UnusualLength = rendered.Parsed?.UnusualLength == true }
            : null;
    }

    /// <summary>
    /// A snapshot of <em>Undo last scan</em> with its digits-only card read again. One that no longer fits is kept as a
    /// digits-only line without its hex bytes (no row holds it, so there is nothing to say yet): <em>Undo last scan</em> reads
    /// its raw text in the input of that moment and keeps the bytes and the markers of that reading, or, when it does not fit,
    /// removes it and names it with the reason and the rejection tone (D3). Only such a card is digits-only without bytes.
    /// </summary>
    private CardRowSnapshot ReadAsDecimal(CardRowSnapshot before, CardFormatSettings format) =>
        before.Scan is not { DigitsOnly: true } scan ? before
        : ReadAsDecimal(scan, format, out _) is { } again ? before with { Scan = again }
        : before with { Scan = scan with { Uid = null } };

    /// <summary><em>It sends hex</em>: the scans stay, and the question is not asked again in this window.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswerDigits))]
    private void SendsHex()
    {
        _digitsQuestion = false;
        _hexConfirmed = true;
        Question = null;
        Refresh();
    }

    private bool CanAnswerDigits() => _digitsQuestion && !_disposed;

    // ---- The check scan (D6) -----------------------------------------------------------------------------

    private CardCheckScanViewModel NewCheck() =>
        new(_localizer, CardSettings.Format, () => [.. Rows.Where(r => r.IsRead && !r.IsLeftOut && r.CurrentValues.Count > 0)],
            AttributeKind);

    /// <summary><em>Check the reader…</em>: a check scan that assigns nothing, at any time but while a question is pending.</summary>
    [RelayCommand(CanExecute = nameof(CanCheckReader))]
    private void CheckReader()
    {
        if (!CanCheckReader())
        {
            return;
        }

        _pendingMove = null;
        CheckScan = NewCheck();
        Note = null;
        Refresh();
    }

    private bool CanCheckReader() => !_disposed && !IsSessionEnded && !IsSettingsOpen && !IsTypedEntryOpen && Question is null;

    /// <summary><em>Use this format</em> on a reading (or a setting that reproduces a stored card).</summary>
    [RelayCommand]
    private void UseThisFormat(CardCheckReading? reading)
    {
        if (reading is not null && CheckScan is { } check)
        {
            check.Choose(reading);
            Refresh();
        }
    }

    /// <summary><em>Keep my settings</em>.</summary>
    [RelayCommand]
    private void KeepMySettings()
    {
        CheckScan?.KeepSettings();
        Refresh();
    }

    /// <summary><em>Compare with a stored card</em>: the next read is the card of a person whose row has a value.</summary>
    [RelayCommand(CanExecute = nameof(CanCompareStored))]
    private void CompareStored(CardPersonRowViewModel? row)
    {
        if (row is not null && CanCompareStored(row))
        {
            CheckScan!.StartCompare(row);
            Refresh();
        }
    }

    private bool CanCompareStored(CardPersonRowViewModel? row) =>
        CheckScan is not null && ArePeopleRead && row is { IsRead: true, IsLeftOut: false } && row.CurrentValues.Count > 0;

    /// <summary>
    /// <em>Confirm and start</em>: the chosen format and the learned scan gap are saved with the copy of the confirmed choices
    /// (D6, D16), the scanned cards are shown in it, and the walk starts.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanConfirmCheck))]
    private async Task ConfirmCheckAsync()
    {
        // The choices the check does not set come from the walk's format now: an offer taken while the check was open (End
        // lines after a pause) is kept.
        if (CheckScan is not { } check || check.ChosenFormat(CardSettings.Format) is not { } format)
        {
            return;
        }

        if (RenderAll(format, AttributeDefinition, Attribute, apply: false) is { } error)
        {
            Reject(new CardWalkNote(CardNoteKind.Error, L.Cards.CheckTitle, error));
            return;
        }

        // The rows show the chosen format before the save is awaited (lines go to the check until it closes), so they match
        // the saved settings also when the session ends meanwhile.
        var gap = check.LearnedGap;
        var hexConfirmed = check.HasReads && format.InputEncoding == CardInputEncoding.Hex;
        RenderAll(format, AttributeDefinition, Attribute, apply: true);
        await SaveSettingsAsync(settings =>
        {
            settings.Format = format.Clone();
            settings.Confirm();
            if (gap is { } learned)
            {
                settings.ScanGap = learned;
            }
        }).ConfigureAwait(true);
        if (_disposed || IsSessionEnded)
        {
            return;
        }

        // A check the operator started while the save was awaited is a new one: it stays open.
        _source.Classifier = CardSettings.Classifier();
        _hexConfirmed |= hexConfirmed;
        _pendingMove = null;
        if (ReferenceEquals(CheckScan, check))
        {
            CheckScan = null;
        }

        RecheckAll();
        if (ArePeopleRead && CurrentRow is null && !Rows.Any(r => r.HasScan))
        {
            SetCurrent(NextAwaiting(null));
        }

        Note = null;
        Refresh();
    }

    private bool CanConfirmCheck() => CheckScan is { HasChoice: true } && !_disposed;

    // ---- The typed entry (D4) ----------------------------------------------------------------------------

    /// <summary><em>Type a number…</em> (Alt+T): the entry with its own input format (decimal by default).</summary>
    [RelayCommand(CanExecute = nameof(CanOpenTypedEntry))]
    private void OpenTypedEntry()
    {
        if (!CanOpenTypedEntry())
        {
            return;
        }

        TypedEncoding = CardSettings.TypedEncoding;
        TypedByteOrder = CardSettings.TypedByteOrder;
        TypedText = string.Empty;
        IsTypedEntryOpen = true;
        Refresh();
    }

    private bool CanOpenTypedEntry() =>
        !_disposed && !IsSessionEnded && !IsTypedEntryOpen && !IsSettingsOpen && CheckScan is null && ArePeopleRead && Question is null;

    /// <summary>Closes the entry: the walk scans again.</summary>
    [RelayCommand]
    private void CloseTypedEntry()
    {
        IsTypedEntryOpen = false;
        TypedText = string.Empty;
        Refresh();
    }

    /// <summary><em>Assign</em> of the entry: the typed number (no key timing, so never a scan).</summary>
    [RelayCommand]
    private void AssignTyped() => SubmitTypedLine(TypedText ?? string.Empty, KeyTiming.None);
}
