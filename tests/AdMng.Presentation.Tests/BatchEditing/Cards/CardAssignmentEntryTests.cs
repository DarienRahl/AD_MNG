using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.GroupPolicy;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The other ways in and out of the card walk (design note docs/dev/phase3-card-assignment.md D4, D5, D10, D15): the typed
/// entry with its own format, a scan-speed line into it, the stray-scan report, the reader that sends no line end, what a
/// card does to the values of people who already have one, the status line and its value-free log, Sounds, and the end of
/// the session.
/// </summary>
public sealed class CardAssignmentEntryTests
{
    private const string CardA = "04A1B2C3";
    private const string CardB = "0BB2C3D4";

    [Fact]
    public async Task TheTypedEntry_OffersItsFormats_InTheLanguageOfTheWindow()
    {
        using var w = await CardWalkHarness.CreateAsync(culture: CultureInfo.GetCultureInfo("pl-PL"));

        // The entry's own format (D4): the encodings and byte orders of the entry's two lists, worded as in the settings pane.
        Assert.Equal([(CardInputEncoding.Hex, "Szesnastkowo"), (CardInputEncoding.Decimal, "Dziesiętnie")], w.Walk.TypedEncodingOptions.Select(o => (o.Value, o.Text)));
        Assert.Equal([(CardByteOrder.AsRead, "Tak jak odczytano"), (CardByteOrder.Reversed, "Odwrócona")], w.Walk.TypedByteOrderOptions.Select(o => (o.Value, o.Text)));

        var told = new List<string?>();
        w.Walk.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        w.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Contains(nameof(CardAssignmentViewModel.TypedEncodingOptions), told);
        Assert.Contains(nameof(CardAssignmentViewModel.TypedByteOrderOptions), told);
        Assert.Equal(["Hex", "Decimal"], w.Walk.TypedEncodingOptions.Select(o => o.Text));
        Assert.Equal(["As read", "Reversed"], w.Walk.TypedByteOrderOptions.Select(o => o.Text));
    }

    [Fact]
    public async Task TheTypedEntry_ReadsWithItsOwnFormat_AndMarksTheCardTypedByHand()
    {
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.TypedByteOrder = CardByteOrder.Reversed);

        w.Walk.OpenTypedEntryCommand.Execute(null);

        Assert.True(w.Walk.IsTypedEntryOpen);
        Assert.False(w.Walk.IsScanning);
        Assert.Equal("Paused – close the entry to scan", w.Walk.ReadyText);
        Assert.Equal(CardInputEncoding.Decimal, w.Walk.TypedEncoding);
        Assert.Equal(CardByteOrder.Reversed, w.Walk.TypedByteOrder);
        w.Walk.TypedText = "3283263748";
        w.Walk.AssignTypedCommand.Execute(null);

        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.True(w.Jan.Scan!.IsTyped);
        Assert.Contains("Typed by hand", w.Jan.MarkerTexts);
        Assert.False(w.Walk.IsTypedEntryOpen);
        Assert.Equal(string.Empty, w.Walk.TypedText);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);
    }

    [Fact]
    public async Task ANumberTypedAsHex_IsNotDigitsOnly_AndItSendsDecimalLeavesItAsTyped()
    {
        // "It sends decimal" is a question about the reader: a number typed with the entry's own format keeps it (D4, D6).
        using var w = await CardWalkHarness.CreateAsync();
        w.Walk.OpenTypedEntryCommand.Execute(null);
        w.Walk.TypedEncoding = CardInputEncoding.Hex;
        w.Walk.TypedText = "11223344";
        w.Walk.AssignTypedCommand.Execute(null);
        Assert.Equal("11223344", w.Jan.Scan?.Value);
        Assert.Contains("Typed by hand", w.Jan.MarkerTexts);
        Assert.DoesNotContain("Digits only", w.Jan.MarkerTexts);

        w.Scan("12345678");
        w.Scan("23456789");
        Assert.NotNull(w.Walk.Question);
        await w.Walk.SendsDecimalCommand.ExecuteAsync(null);

        Assert.Equal("11223344", w.Jan.Scan?.Value);
        Assert.Equal("00BC614E", w.Lukasz.Scan?.Value);
        Assert.Equal(["11223344", "00BC614E", "0165EC15"], w.Walk.BuildAssignmentRequest().Assignments.Select(a => a.Value));
    }

    [Fact]
    public async Task ANumberTypedAsHex_ThatUndoBringsBack_KeepsItsValue_AfterItSendsDecimal()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Walk.OpenTypedEntryCommand.Execute(null);
        w.Walk.TypedEncoding = CardInputEncoding.Hex;
        w.Walk.TypedText = "11223344";
        w.Walk.AssignTypedCommand.Execute(null);
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Scan("12345678");
        w.Walk.ReplaceCommand.Execute(null);
        w.Scan("23456789");
        Assert.NotNull(w.Walk.Question);

        await w.Walk.SendsDecimalCommand.ExecuteAsync(null);
        w.Walk.UndoLastScanCommand.Execute(null);
        w.Walk.UndoLastScanCommand.Execute(null);

        Assert.Equal("11223344", w.Jan.Scan?.Value);
        Assert.True(w.Jan.Scan!.IsTyped);
        Assert.False(w.Lukasz.HasScan);
    }

    [Fact]
    public async Task UnderAsSent_ATypedNumberKeepsItsBytes_SoAnotherOutputShowsItsCard()
    {
        // The entry reads 77705923 as decimal (04 A1 B2 C3): the reader's hex input must never read that text again (D4, D8).
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Format.OutputEncoding = CardOutputEncoding.AsSent);
        w.Walk.OpenTypedEntryCommand.Execute(null);
        w.Walk.TypedText = "K-17";
        w.Walk.AssignTypedCommand.Execute(null);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.True(w.Walk.IsTypedEntryOpen);
        Assert.False(w.Jan.HasScan);
        w.Walk.TypedText = "77705923";
        w.Walk.AssignTypedCommand.Execute(null);
        Assert.Equal("77705923", w.Jan.Scan?.Value);
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Scan(CardB);
        w.Walk.ReplaceCommand.Execute(null);

        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.OutputEncoding = CardOutputEncoding.HexUpper;
        Assert.Null(w.Walk.SettingsPane.Error);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.Equal(CardB, w.Jan.Scan?.Value);
        w.Walk.UndoLastScanCommand.Execute(null);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal([CardA], w.Walk.BuildAssignmentRequest().Assignments.Select(a => a.Value));
    }

    [Fact]
    public async Task UnderAsSentWithAReaderPrefix_ATypedNumberHeldForReplace_IsAssigned()
    {
        // The reader's prefix is no part of a typed number: the held number is shown again with the entry's own format.
        using var w = await CardWalkHarness.CreateAsync(settings: s =>
        {
            s.Format.OutputEncoding = CardOutputEncoding.AsSent;
            s.Format.Prefix = "x";
        });
        w.Scan("x" + CardA);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Walk.OpenTypedEntryCommand.Execute(null);
        w.Walk.TypedText = "196264916";
        w.Walk.AssignTypedCommand.Execute(null);
        Assert.NotNull(w.Walk.Question);

        w.Walk.ReplaceCommand.Execute(null);

        Assert.Equal("196264916", w.Jan.Scan?.Value);
        Assert.True(w.Jan.Replaced);
        Assert.Null(w.Walk.Note);
    }

    [Fact]
    public async Task ALineAtScanSpeed_IntoTheTypedEntry_IsRejected()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Walk.OpenTypedEntryCommand.Execute(null);

        w.Walk.SubmitTypedLine("3283263748", CardWalkHarness.ScanTiming("3283263748"));

        Assert.Equal(L.Cards.TypedFromReader, w.Walk.Note?.Key);
        Assert.Equal("This came from the reader – close the entry to scan", w.Walk.Note?.Text);
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones);
        Assert.False(w.Jan.HasScan);
        Assert.True(w.Walk.IsTypedEntryOpen);
    }

    [Fact]
    public async Task ARejectedTypedNumber_KeepsTheEntryOpen()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Walk.OpenTypedEntryCommand.Execute(null);

        w.Walk.SubmitTypedLine("12AB", CardWalkHarness.TypedTiming("12AB"));

        Assert.Equal("Hex digits while the input is decimal", w.Walk.Note?.Text);
        Assert.True(w.Walk.IsTypedEntryOpen);
        w.Walk.CloseTypedEntryCommand.Execute(null);
        Assert.False(w.Walk.IsTypedEntryOpen);
        Assert.True(w.Walk.IsScanning);
    }

    [Theory]
    [InlineData(null, CardStrayOutcome.NotRestored, "A card was read while the window was not ready – it was not used")]
    [InlineData("Properties – Jan Kowalski", CardStrayOutcome.Restored, "A card was read into “Properties – Jan Kowalski” and was not used. The field was restored")]
    [InlineData("Find", CardStrayOutcome.NotRestored, "A card was read into “Find” and was not used. Check that window")]
    [InlineData("Reset password", CardStrayOutcome.PasswordField, "A card was read into “Reset password” and was not used. Check that window – a password field is never read, so it was not restored")]
    [InlineData("AD Manager", CardStrayOutcome.ListSelection, "A card was read into “AD Manager” and was not used. Check that window – the selection of a list is not restored")]
    public async Task AStrayScan_GivesTheNoteAndTheTone_AndChangesNoRow(string? window, CardStrayOutcome outcome, string expected)
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);

        w.Walk.ReportStrayScan(window, outcome);

        Assert.Equal(expected, w.Walk.Note?.Text);
        Assert.Equal(CardNoteKind.Attention, w.Walk.Note?.Kind);
        Assert.Equal([ScanTone.Accepted, ScanTone.Attention], w.Feedback.Tones);
        Assert.Equal([CardA, null, null, null], w.Walk.Rows.Select(r => r.Scan?.Value));
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task AStrayScanOnThePreview_SaysGoBack()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Walk.IsShown = false;

        w.Walk.ReportStrayScan();

        Assert.Equal("A card was read while the window was not ready – it was not used. Go Back to assign more cards", w.Walk.Note?.Text);
        Assert.Equal("Paused – go Back to assign more cards", w.Walk.ReadyText);
    }

    [Fact]
    public async Task ARepeatedReadOnThePreview_IsAStrayScan()
    {
        // A reader that resends the last card while the Preview is shown gets the stray note and the attention tone, not
        // "Same card again" (D4).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.IsShown = false;

        w.Scan(CardA);

        Assert.Equal(L.Cards.StrayOnPreview, w.Walk.Note?.Key);
        Assert.Equal([ScanTone.Accepted, ScanTone.Attention], w.Feedback.Tones);
        Assert.Equal([CardA, null, null, null], w.Walk.Rows.Select(r => r.Scan?.Value));
    }

    [Fact]
    public async Task ALineWithAQuestionPending_OnThePreview_IsAStrayScan()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.PreviousCommand.Execute(null);
        w.Scan(CardB);
        Assert.NotNull(w.Walk.Question);
        w.Walk.IsShown = false;

        w.Scan("0CC3D4E5");

        Assert.Equal(L.Cards.StrayOnPreview, w.Walk.Note?.Key);
        Assert.Equal(ScanTone.Attention, w.Feedback.Tones[^1]);
        Assert.NotNull(w.Walk.Question);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
    }

    /// <summary>
    /// A note belongs to the step it was given on (D4, unit 4b): the card step shows the walk's note, the batch editor shows it
    /// on the other steps, so a rejection of the Edit step does not follow the operator to the Preview, and the stray note of the
    /// Preview (<em>… go Back to assign more cards</em>) does not come Back with them. The question and the late conflicts are
    /// the walk's state, not a note: they stay.
    /// </summary>
    [Fact]
    public async Task ANote_StaysOnItsStep_TheQuestionStaysWithTheWalk()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("4294967295");
        Assert.NotNull(w.Walk.Note);

        w.Walk.IsShown = false;
        Assert.Null(w.Walk.Note);
        w.Scan(CardA);
        Assert.Equal(L.Cards.StrayOnPreview, w.Walk.Note?.Key);

        w.Walk.IsShown = true;
        Assert.Null(w.Walk.Note);

        // A Replace question is held across the steps; its note is not dropped with the step's note.
        w.Scan(CardA);
        w.Walk.PreviousCommand.Execute(null);
        w.Scan(CardB);
        var question = Assert.IsType<CardWalkNote>(w.Walk.Question);
        w.Walk.IsShown = false;
        w.Walk.IsShown = true;
        Assert.Same(question, w.Walk.Question);
        Assert.Null(w.Walk.Note);
    }

    [Fact]
    public async Task ARepeatedReadWhileTheSettingsAreOpen_IsAStrayScan()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.OpenSettingsCommand.Execute(null);

        w.Scan(CardA);

        Assert.Equal(L.Cards.StrayNotReady, w.Walk.Note?.Key);
        Assert.Equal([ScanTone.Accepted, ScanTone.Attention], w.Feedback.Tones);
    }

    [Fact]
    public async Task AReaderWithoutLineEnd_IsReported_WithTheOfferToEndLinesAfterAPause()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Walk.ReportNoLineEnd();

        Assert.Equal("The reader sends no line end", w.Walk.Note?.Text);
        var offer = Assert.Single(w.Walk.Note!.Actions);
        Assert.Equal("End lines after a pause", offer.Label);
        offer.Command.Execute(offer.Parameter);
        Assert.True(w.Settings.Format.EndLinesAfterPause);
        Assert.True(w.Walk.EndLinesAfterPause);
        Assert.Null(w.Walk.Note);
    }

    [Fact]
    public async Task PeopleWithACard_AreSkippedByDefault()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));

        Assert.Equal(CardRowState.HasCard, w.Jan.State);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.Equal("4 people: 0 cards scanned, 3 left", w.Walk.Status.Current.Message);
    }

    [Fact]
    public async Task PeopleWithACard_WhenIncluded_GetTheCardInPlaceOfTheOldOne_OrKeepItToo()
    {
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.IncludePeopleWithCard = true, seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));
        Assert.Same(w.Jan, w.Walk.CurrentRow);

        w.Scan(CardA);

        Assert.Contains("Replaces 0A0B0C0D", w.Jan.MarkerTexts);
        Assert.Equal(ValueAssignmentKind.Replace, w.Walk.BuildAssignmentRequest().Assignments[0].Kind);
        Assert.True(w.Walk.KeepOldCardCommand.CanExecute(w.Jan));
        Assert.False(w.Walk.StoreInChosenFormatCommand.CanExecute(w.Jan));

        w.Walk.KeepOldCardCommand.Execute(w.Jan);

        Assert.True(w.Jan.KeepOldCard);
        Assert.Contains("2 cards", w.Jan.MarkerTexts);
        Assert.Equal(ValueAssignmentKind.Add, w.Walk.BuildAssignmentRequest().Assignments[0].Kind);
        w.Walk.KeepOldCardCommand.Execute(w.Jan);
        Assert.False(w.Jan.KeepOldCard);
    }

    [Fact]
    public async Task APersonsOwnCardInAnotherFormat_AlreadyHolds_OrIsStoredInTheChosenFormat()
    {
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.IncludePeopleWithCard = true, seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "3283263748"));

        w.Scan(CardA);

        Assert.Equal(CardRowState.AlreadyHolds, w.Jan.State);
        Assert.Equal("3283263748", w.Jan.CardText);
        Assert.True(w.Walk.StoreInChosenFormatCommand.CanExecute(w.Jan));
        Assert.False(w.Walk.CanPreview);
        w.Walk.SelectedRow = w.Jan;
        Assert.Equal("Jan Kowalski already holds this card, stored as 3283263748", w.Walk.Details?.Text);

        w.Walk.StoreInChosenFormatCommand.Execute(w.Jan);

        Assert.Equal(CardRowState.Scanned, w.Jan.State);
        Assert.Equal("3283263748 → 04A1B2C3", w.Jan.CardText);
        var assignment = Assert.Single(w.Walk.BuildAssignmentRequest().Assignments);
        Assert.Equal(ValueAssignmentKind.Rewrite, assignment.Kind);
        Assert.Equal("3283263748", assignment.RewriteOf);
        Assert.True(w.Walk.CanPreview);
    }

    [Fact]
    public async Task TheSummary_CountsTheRows_AndNamesTheLeftOutObjects()
    {
        using var w = await CardWalkHarness.CreateAsync(leftOut: 2);

        Assert.Equal("4 people: 0 cards scanned, 4 left · 2 selected objects are not users", w.Walk.Status.Current.Message);
        w.Scan(CardA);
        w.Walk.SkipCommand.Execute(null);

        Assert.Equal("4 people: 1 card scanned, 1 skipped, 2 left · 2 selected objects are not users", w.Walk.Status.Current.Message);
        Assert.Equal(PageStatusKind.Idle, w.Walk.Status.Current.Kind);
        Assert.Same(PageStatusLog.None, w.Walk.Status.Current.Log);
    }

    [Fact]
    public async Task TheSummary_IsPolish_WithPluralForms()
    {
        using var w = await CardWalkHarness.CreateAsync(culture: CultureInfo.GetCultureInfo("pl-PL"));
        w.Scan(CardA);
        w.Scan(CardB);

        Assert.Equal("Przypisywanie kart – 4 osoby", w.Walk.WindowTitle);
        Assert.Equal("Gotowy – zeskanuj kartę: Małgorzata Wójcik", w.Walk.ReadyText);
        Assert.StartsWith("4 osoby: ", w.Walk.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingTheStatusLineLogs_HoldsACardValue_AName_OrAWindowTitle()
    {
        using var w = await CardWalkHarness.CreateAsync(initialize: false, seed: h => CardWalkHarness.Cards(h, h.Company.PawelLewandowski, "3283263748"));
        var logs = new List<string>();
        w.Walk.Status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PageStatusHolder.Current))
            {
                logs.Add(w.Walk.Status.Current.Log.ToString());
            }
        };
        var seen = new StatusRecorder(w.Walk.Status);
        await w.InitializeAsync();
        w.Scan(CardA);
        w.Type(CardB);
        w.Walk.ReportStrayScan("Properties – Jan Kowalski", CardStrayOutcome.Restored);
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.OutputEncoding = CardOutputEncoding.Decimal;
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.Walk.RetryReadCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.NotEmpty(seen.Plain);
        foreach (var value in new[] { CardA, CardB, "3283263748", "77705923", "Jan", "Kowalski", "Paweł", "Łukasz", "Properties" })
        {
            Assert.DoesNotContain(logs, l => l.Contains(value, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public async Task WithSoundsOff_NoToneIsPlayed_ButTheFlashIsStillGiven()
    {
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Sounds = false);
        var flashes = new List<ScanTone>();
        w.Walk.FeedbackGiven += (_, tone) => flashes.Add(tone);

        w.Scan(CardA);
        w.Scan("bad");

        Assert.Empty(w.Feedback.Tones);
        Assert.Equal([ScanTone.Accepted, ScanTone.Rejected], flashes);
    }

    [Fact]
    public async Task WhenTheSessionEnds_TheRowsStay_AndScanningStops()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);

        w.Walk.EndSession();
        w.Scan(CardB);

        Assert.True(w.Walk.IsSessionEnded);
        Assert.False(w.Walk.IsScanning);
        Assert.Equal("Paused – the session of this window ended", w.Walk.ReadyText);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.False(w.Lukasz.HasScan);
        Assert.Equal(1, w.Walk.ScannedCount);
        Assert.Equal("Discard 1 scanned card that was not written?", CardWalkText.DiscardQuestion(w.Harness.Localizer, w.Walk.ScannedCount));
    }

    [Fact]
    public async Task ReadAgain_AfterTheSessionEnded_ReadsNothing_AndLeavesTheRowsAsTheyWere()
    {
        // Back from the results calls ReadAgainAsync (D14): once the session ended, it returns at once – no row Checking…, no
        // directory call, no index held again (D12), no working status line.
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.EndSession();
        var operations = w.Session.Operations.Count;

        await w.Walk.ReadAgainAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await w.IndexReadAsync();

        Assert.Equal(operations, w.Session.Operations.Count);
        Assert.Equal(CardRowState.Scanned, w.Jan.State);
        Assert.DoesNotContain(w.Walk.Rows, r => r.State == CardRowState.Checking);
        Assert.True(w.Walk.ArePeopleRead);
        Assert.False(w.Walk.IsReadingPeople);
        Assert.False(w.Walk.HasIndex);
        Assert.Equal(CardIndexState.Ready, w.Walk.IndexState);
        Assert.False(w.Walk.Status.IsWorking);
        Assert.Equal(L.Cards.SessionEndedNote, w.Walk.Note?.Key);
    }

    [Fact]
    public async Task ReadAgain_AfterDispose_ReadsNothing()
    {
        var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Dispose();
        var operations = w.Session.Operations.Count;

        await w.Walk.ReadAgainAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await w.IndexReadAsync();

        Assert.Equal(operations, w.Session.Operations.Count);
        Assert.False(w.Walk.HasIndex);
        Assert.False(w.Walk.Status.IsWorking);
    }

    [Fact]
    public async Task TheWalk_FollowsTheLanguage()
    {
        // As the bulk creation wizard (D15): the rows, the notes and questions the walk can build again, the late conflicts,
        // the status line's summary, the titles and the ready note follow a change of the UI language.
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardA);
        Assert.Equal("Same card again – ignored", w.Walk.Note?.Text);
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Scan(CardB);
        Assert.Equal(["Replace", "Keep"], w.Walk.Question!.Actions.Select(a => a.Label));
        var rowRaised = new List<string?>();
        w.Jan.PropertyChanged += (_, e) => rowRaised.Add(e.PropertyName);
        var raised = new List<string?>();
        w.Walk.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        w.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Contains(nameof(CardPersonRowViewModel.StateText), rowRaised);
        Assert.Contains(nameof(CardPersonRowViewModel.MarkerTexts), rowRaised);
        Assert.Equal("Zeskanowano", w.Jan.StateText);
        Assert.Equal(L.Cards.ReplaceQuestion, w.Walk.Question!.Key);
        Assert.Equal(w.Harness.Localizer.Format(L.Cards.ReplaceQuestion, "Jan Kowalski", CardA, CardB), w.Walk.Question.Text);
        Assert.Equal(["Zastąp", "Zostaw"], w.Walk.Question.Actions.Select(a => a.Label));
        Assert.Same(w.Walk.ReplaceCommand, w.Walk.Question.Actions[0].Command);
        Assert.StartsWith("4 osoby: ", w.Walk.Status.Current.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(CardAssignmentViewModel.ReadyText), raised);
        Assert.Contains(nameof(CardAssignmentViewModel.LastText), raised);
        Assert.Contains(nameof(CardAssignmentViewModel.WindowTitle), raised);
        Assert.Contains(nameof(CardAssignmentViewModel.ChangeTitle), raised);
        Assert.Equal("Przypisywanie kart – 4 osoby", w.Walk.WindowTitle);

        // Keep, then a repeated read: the quiet note is the walk's own, in the new language.
        w.Walk.KeepCommand.Execute(null);
        w.Scan(CardA);
        Assert.Equal("Ta sama karta ponownie – pominięto", w.Walk.Note?.Text);
        w.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal("Same card again – ignored", w.Walk.Note?.Text);
        Assert.Equal("Scanned", w.Jan.StateText);
    }

    [Fact]
    public async Task AfterTheSessionEnded_ANewLanguage_KeepsTheAttributeChoices()
    {
        // Without a session the schema is empty: the attributes the walk offered stay, rather than an empty list (D9, D15).
        using var w = await CardWalkHarness.CreateAsync();
        var choices = w.Walk.AttributeChoices.Select(c => c.LdapName).ToList();
        Assert.Contains(Attr.SerialNumber, choices);
        await w.Harness.Sessions.DisconnectAsync();
        w.Walk.EndSession();

        w.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal(choices, w.Walk.AttributeChoices.Select(c => c.LdapName));
        Assert.Equal("Wstrzymano – sesja tego okna została zakończona", w.Walk.ReadyText);
    }

    [Fact]
    public async Task TheWalk_LetsGoOfTheLanguageWhenDisposed()
    {
        // The localizer is application-wide: the walk (inside a scoped window) unsubscribes in Dispose (CLAUDE.md, scoped DI).
        using var w = await CardWalkHarness.CreateAsync(initialize: false);
        var h = w.Harness;
        var localizer = new SubscriberCountingLocalizer(h.Localizer);
        var services = new DialogServices(
            h.Sessions, localizer, h.Dispatcher, h.Settings, h.Errors, h.Changes, h.Time, h.Dialogs, h.Files, h.Clipboard, h.Notifications,
            h.Coordinator, h.Activities, h.Lists, h.Regional);
        var walk = new CardAssignmentViewModel(services, new CardAssignmentRequest([h.Company.JanKowalski]));
        Assert.Equal(1, localizer.Subscribers);

        walk.Dispose();

        Assert.Equal(0, localizer.Subscribers);
    }

    [Fact]
    public async Task Dispose_DropsTheRowsAndTheirValues()
    {
        var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);

        w.Dispose();

        Assert.Empty(w.Walk.Rows);
        Assert.Null(w.Walk.CurrentRow);
        Assert.Null(w.Walk.LastText);
        Assert.Null(w.Walk.CurrentPhoto);
        w.Scan(CardB);
        Assert.Empty(w.Walk.Rows);
    }

    [Fact]
    public async Task TheWindowWithoutTheKeyboard_IsPaused()
    {
        using var w = await CardWalkHarness.CreateAsync();
        var raised = new List<string?>();
        w.Walk.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        w.Walk.HasKeyboard = false;

        Assert.Contains(nameof(CardAssignmentViewModel.ReadyText), raised);
        Assert.Contains(nameof(CardAssignmentViewModel.IsScanning), raised);
        Assert.False(w.Walk.IsScanning);
        Assert.Equal("Paused – this window does not have the keyboard", w.Walk.ReadyText);
        w.Walk.HasKeyboard = true;
        Assert.True(w.Walk.IsScanning);
    }

    [Fact]
    public async Task ToString_NamesNoValue()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: h => CardWalkHarness.Cards(h, h.Company.PawelLewandowski, "3283263748"));
        w.Scan(CardA);

        var texts = new[] { w.Walk.ToString(), w.Walk.Note!.ToString(), w.Walk.BuildAssignmentRequest().ToString() };

        Assert.All(texts, t => Assert.DoesNotContain(CardA, t, StringComparison.Ordinal));
        Assert.All(texts, t => Assert.DoesNotContain("Paweł", t, StringComparison.Ordinal));
        Assert.All(texts, t => Assert.DoesNotContain("3283263748", t, StringComparison.Ordinal));
    }

    /// <summary>A localizer that counts the handlers of <see cref="ILocalizer.CultureChanged"/> (subscribe and unsubscribe).</summary>
    private sealed class SubscriberCountingLocalizer(ILocalizer inner) : ILocalizer
    {
        public int Subscribers { get; private set; }

        public CultureInfo Culture => inner.Culture;

        public string this[string key] => inner[key];

        public event EventHandler? CultureChanged
        {
            add
            {
                Subscribers++;
                inner.CultureChanged += value;
            }

            remove
            {
                Subscribers--;
                inner.CultureChanged -= value;
            }
        }

        public string Format(string key, params object?[] args) => inner.Format(key, args);

        public bool Contains(string key) => inner.Contains(key);

        public void SetCulture(CultureInfo culture) => inner.SetCulture(culture);
    }
}
