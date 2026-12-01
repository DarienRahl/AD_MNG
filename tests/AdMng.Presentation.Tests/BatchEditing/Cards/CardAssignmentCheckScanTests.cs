using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The check scan and the checks across scans (design note docs/dev/phase3-card-assignment.md D6): the walk starts with a
/// check while the format was never confirmed, two different reads mean a random ID, the readings of a read, Use this
/// format, Compare with a stored card, the prefix offer, the learned scan gap, the confirmed choices saved, and the
/// digits-only question.
/// </summary>
public sealed class CardAssignmentCheckScanTests
{
    private const string CardA = "04A1B2C3";

    [Fact]
    public async Task AWalkWithUnconfirmedSettings_StartsWithACheck_ThatAssignsNothing()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);

        var check = w.Walk.CheckScan;
        Assert.NotNull(check);
        Assert.Equal(CardCheckStage.First, check.Stage);
        Assert.Equal("Scan any card", w.Walk.ReadyText);
        Assert.True(w.Walk.IsScanning);

        w.Scan(CardA);

        Assert.Equal(CardCheckStage.Second, check.Stage);
        Assert.Equal("Scan the same card again", w.Walk.ReadyText);
        Assert.Equal(CardA, check.RawText);
        Assert.Equal(4, check.ByteCount);
        Assert.Equal(10, check.LargestGap);
        Assert.All(w.Walk.Rows, r => Assert.False(r.HasScan));
        Assert.DoesNotContain(ScanTone.Rejected, w.Feedback.Tones);
    }

    [Fact]
    public async Task TheReadings_ShowEveryInputAndOrder_WithAndWithoutLeadingZeros()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);

        w.Scan("04 A1\tB2");

        Assert.Equal("04·A1⇥B2", w.Walk.CheckScan!.RawText);
        w.Walk.CheckReaderCommand.Execute(null);
        w.Scan("0077705923");
        var readings = w.Walk.CheckScan!.Readings;

        Assert.Contains(readings, r => r.Input.Encoding == CardInputEncoding.Decimal && r.Output.Encoding == CardOutputEncoding.HexUpper
            && r.Output.ByteOrder == CardByteOrder.AsRead && r.Value == CardA);
        Assert.Contains(readings, r => r.Input.Encoding == CardInputEncoding.Decimal && r.Output.Encoding == CardOutputEncoding.Decimal
            && r.Output.Padding == CardDecimalPadding.None && r.Value == "77705923");
        Assert.Contains(readings, r => r.Input.Encoding == CardInputEncoding.Decimal && r.Output.Encoding == CardOutputEncoding.Decimal
            && r.Output.Padding == CardDecimalPadding.FullWidth && r.Value == "0077705923");
        Assert.Contains(readings, r => r.Input.Encoding == CardInputEncoding.Decimal && r.Output.Encoding == CardOutputEncoding.Decimal
            && r.Output.ByteOrder == CardByteOrder.Reversed && r.Value == "3283263748");
        Assert.DoesNotContain(readings, r => r.Input.Encoding == CardInputEncoding.Hex);
        Assert.Equal(readings.Count, readings.Select(r => (r.Input.Encoding, r.Value)).Distinct().Count());
        Assert.Contains(readings, r => r.Text == "Decimal, Hex, upper case, As read");
        Assert.Contains(readings, r => r.Text == "Decimal, Decimal, Reversed, with leading zeros"
            || r.Text == "Decimal, Decimal, Reversed, without leading zeros");
    }

    [Fact]
    public async Task TwoDifferentReads_MeanARandomId()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);

        w.Scan("08A1B2C3");
        w.Scan("08F4E5D6");

        var check = w.Walk.CheckScan!;
        Assert.Equal(
            "This card gives a different number on every read (a random ID – phones, some DESFire cards) – it cannot be used",
            check.Problem);
        Assert.Equal(CardCheckStage.First, check.Stage);
        Assert.False(w.Walk.ConfirmCheckCommand.CanExecute(null));
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
    }

    [Fact]
    public async Task KeepMySettings_ThenADifferentSecondRead_CannotBeConfirmed()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);
        w.Scan("08A1B2C3");
        w.Walk.KeepMySettingsCommand.Execute(null);
        Assert.True(w.Walk.ConfirmCheckCommand.CanExecute(null));

        w.Scan("08F4E5D6");

        Assert.NotNull(w.Walk.CheckScan!.Problem);
        Assert.False(w.Walk.CheckScan.KeepsSettings);
        Assert.False(w.Walk.ConfirmCheckCommand.CanExecute(null));
    }

    [Fact]
    public async Task TwoReadsOfDifferentLength_MeanAnUnstableReader()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);

        w.Scan(CardA);
        w.Scan("04A1B2C3D4E5F6");

        Assert.Equal("The two reads differ – the reader may be unstable; scan again", w.Walk.CheckScan!.Problem);
    }

    [Fact]
    public async Task UseThisFormat_AndConfirm_SetTheFormatAndTheLearnedGap_AndStartTheWalk()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);
        w.Scan(CardA, gap: 40);
        w.Scan(CardA, gap: 40);
        var check = w.Walk.CheckScan!;
        Assert.Equal(CardCheckStage.Answer, check.Stage);
        Assert.Null(check.Problem);
        var printed = check.Readings.Single(r => r.Input.Encoding == CardInputEncoding.Hex && r.Output.Encoding == CardOutputEncoding.Decimal
            && r.Output.ByteOrder == CardByteOrder.Reversed && r.Output.Padding == CardDecimalPadding.None);
        Assert.Equal("3283263748", printed.Value);

        w.Walk.UseThisFormatCommand.Execute(printed);
        Assert.Same(printed, check.Chosen);
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        Assert.Null(w.Walk.CheckScan);
        Assert.Equal(CardOutputEncoding.Decimal, w.Settings.Format.OutputEncoding);
        Assert.Equal(CardByteOrder.Reversed, w.Settings.Format.ByteOrder);
        Assert.Equal(CardInputEncoding.Hex, w.Settings.Format.InputEncoding);
        Assert.False(w.Settings.NeedsCheck());
        Assert.Equal(60, w.Settings.ScanGap);

        // The behaviour of the window and the process-wide guard tell a scan by the walk's classifier (D4, D5): the learned gap.
        Assert.Equal(60, w.Walk.Classifier.ScanGap);
        Assert.Equal("Ready – scan the card of Jan Kowalski", w.Walk.ReadyText);

        w.Scan(CardA, gap: 55);

        Assert.Equal("3283263748", w.Jan.Scan?.Value);
        Assert.False(w.Jan.Scan!.IsTyped);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EndLinesAfterAPause_TurnedOnDuringTheCheck_SurvivesConfirmAndStart(bool useThisFormat)
    {
        // A reader without a line end is found by the check of the first use: its offer is saved, and the check's choice
        // must not write the choices it does not set back as they were when the check opened (D4, D6).
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);
        w.Walk.ReportNoLineEnd();
        var offer = Assert.Single(w.Walk.Note!.Actions);
        Assert.Same(w.Walk.EndLinesAfterPauseCommand, offer.Command);
        await w.Walk.EndLinesAfterPauseCommand.ExecuteAsync(null);
        Assert.True(w.Walk.EndLinesAfterPause);
        w.Scan(CardA);
        w.Scan(CardA);
        if (useThisFormat)
        {
            w.Walk.UseThisFormatCommand.Execute(w.Walk.CheckScan!.Readings[0]);
        }
        else
        {
            w.Walk.KeepMySettingsCommand.Execute(null);
        }

        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        Assert.Null(w.Walk.CheckScan);
        Assert.True(w.Walk.EndLinesAfterPause);
        Assert.True(w.Settings.Format.EndLinesAfterPause);
        Assert.False(w.Settings.NeedsCheck());
    }

    [Fact]
    public async Task ConfirmAndStart_RefusesAFormatThatAScannedCardDoesNotFit()
    {
        // employeeID takes 16 characters: the 7-byte card at decimal full width has 17 (D6, D8, D11).
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = Attr.EmployeeId);
        w.Scan("04526F1A2B3C80");
        var row = w.Walk.Rows.Single(r => r.HasScan);
        w.Walk.CheckReaderCommand.Execute(null);
        w.Scan("04526F1A2B3C80");
        w.Scan("04526F1A2B3C80");
        var wide = w.Walk.CheckScan!.Readings.First(r => r.Input.Encoding == CardInputEncoding.Hex && r.Value == "01216537040731264");
        w.Walk.UseThisFormatCommand.Execute(wide);

        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        Assert.NotNull(w.Walk.CheckScan);
        Assert.Equal("17 characters – employeeID takes at most 16; choose hex or another attribute", w.Walk.Note?.Text);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
        Assert.Equal("04526F1A2B3C80", row.Scan?.Value);
        Assert.Equal(CardOutputEncoding.HexUpper, w.Settings.Format.OutputEncoding);
    }

    [Fact]
    public async Task TheConfirmedChoices_AreSaved_AndTheNextWalkStartsWithoutACheck()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);
        w.Scan(CardA);
        w.Scan(CardA);
        w.Walk.KeepMySettingsCommand.Execute(null);
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);
        Assert.False(w.Settings.NeedsCheck());

        using var next = new CardAssignmentViewModel(w.Harness.Services, new CardAssignmentRequest([w.Company.JanKowalski]));

        Assert.Null(next.CheckScan);
    }

    [Fact]
    public async Task CheckTheReader_StartsACheckAtAnyTime_AndKeepMySettingsEndsIt()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);

        w.Walk.CheckReaderCommand.Execute(null);
        Assert.NotNull(w.Walk.CheckScan);
        w.Scan("0BB2C3D4");
        Assert.False(w.Lukasz.HasScan);
        w.Walk.KeepMySettingsCommand.Execute(null);
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        Assert.Null(w.Walk.CheckScan);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task ACheckStarted_WhileConfirmAndStartIsSaved_StaysOpen()
    {
        // The store raises Changed inside the save of Confirm and start: the check the operator starts meanwhile is a new one,
        // and the confirm closes only the check it confirmed (D6).
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);
        w.Scan(CardA);
        w.Scan(CardA);
        w.Walk.KeepMySettingsCommand.Execute(null);
        var confirmed = w.Walk.CheckScan;
        CardCheckScanViewModel? started = null;
        w.Harness.Settings.Changed += (_, _) =>
        {
            if (started is null)
            {
                w.Walk.CheckReaderCommand.Execute(null);
                started = w.Walk.CheckScan;
            }
        };

        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        Assert.NotNull(started);
        Assert.NotSame(confirmed, started);
        Assert.Same(started, w.Walk.CheckScan);
        Assert.False(w.Settings.NeedsCheck());
        w.Scan("0BB2C3D4");
        Assert.All(w.Walk.Rows, r => Assert.False(r.HasScan));
        Assert.Equal("0BB2C3D4", started.RawText);
    }

    [Fact]
    public async Task CompareWithAStoredCard_OffersTheSettingsThatReproduceIt()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false, seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "c3:b2:a1:04"));
        Assert.Equal(CardRowState.HasCard, w.Jan.State);
        Assert.Contains(w.Jan, w.Walk.CheckScan!.CompareCandidates);
        Assert.DoesNotContain(w.Lukasz, w.Walk.CheckScan.CompareCandidates);

        w.Walk.CompareStoredCommand.Execute(w.Jan);
        Assert.Equal(CardCheckStage.Compare, w.Walk.CheckScan.Stage);
        Assert.Equal("Ready – scan the card of Jan Kowalski", w.Walk.ReadyText);
        w.Scan(CardA);

        var check = w.Walk.CheckScan;
        var found = Assert.Single(check.CompareResults);
        Assert.Equal("These settings reproduce a stored value of Jan Kowalski:", check.CompareText);
        Assert.Equal(CardOutputEncoding.HexLower, found.Output.Encoding);
        Assert.Equal(CardByteOrder.Reversed, found.Output.ByteOrder);
        Assert.Equal(CardHexSeparator.Colon, found.Output.Separator);
        Assert.Equal("c3:b2:a1:04", found.Value);
        w.Walk.UseThisFormatCommand.Execute(found);
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        Assert.Equal(CardOutputEncoding.HexLower, w.Settings.Format.OutputEncoding);
        Assert.Equal(CardHexSeparator.Colon, w.Settings.Format.Separator);
        Assert.Equal(CardByteOrder.Reversed, w.Settings.Format.ByteOrder);
        Assert.False(w.Settings.NeedsCheck());
    }

    [Fact]
    public async Task CompareWithAStoredCard_SaysWhenNothingReproducesIt()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false, seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "K-17"));
        w.Walk.CompareStoredCommand.Execute(w.Jan);

        w.Scan(CardA);

        Assert.Empty(w.Walk.CheckScan!.CompareResults);
        Assert.Equal("No setting reproduces a stored value of Jan Kowalski – check that it is their card, or use As sent", w.Walk.CheckScan.CompareText);
    }

    [Fact]
    public async Task AConstantPrefix_IsOfferedForRemoval()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);

        w.Scan("ID:" + CardA);
        w.Scan("ID:" + CardA);

        var check = w.Walk.CheckScan!;
        Assert.Equal("ID:", check.Prefix);
        Assert.Equal("Remove prefix “ID:”", check.PrefixOffer);
        Assert.Null(check.SuffixOffer);
        var reading = check.Readings.First(r => r.Input.Encoding == CardInputEncoding.Hex && r.Value == CardA);
        Assert.Equal("ID:", reading.Input.Prefix);
        w.Walk.UseThisFormatCommand.Execute(reading);
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        Assert.Equal("ID:", w.Settings.Format.Prefix);
        w.Scan("ID:" + CardA);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task TheSettingsFile_AfterAWalkAndACheckScan_HoldsNoScannedText()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);
        w.Scan("ID:" + CardA);
        w.Scan("ID:" + CardA);
        w.Walk.UseThisFormatCommand.Execute(w.Walk.CheckScan!.Readings.First(r => r.Value == CardA));
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);
        w.Scan("ID:0BB2C3D4");
        w.Type("ID:0CC3D4E5");

        var json = JsonSettingsStore.Serialize(w.Harness.Settings.Current);

        foreach (var value in new[] { "04A1B2C3", "A1B2C3", "0BB2C3D4", "0CC3D4E5", "3283263748", "Jan Kowalski", "Kowalski" })
        {
            Assert.DoesNotContain(value, json, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("\"prefix\": \"ID:\"", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TwoDigitsOnlyLinesInARow_AskWhetherTheReaderSendsDecimal()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Scan("12345678");
        Assert.Contains("Digits only", w.Jan.MarkerTexts);
        Assert.Null(w.Walk.Question);
        Assert.Equal(CardNoteKind.Attention, w.Walk.Note?.Kind);
        w.Scan("23456789");

        var question = w.Walk.Question;
        Assert.NotNull(question);
        Assert.Equal(CardWalkText.LineIssueKey(CardLineIssue.DigitsOnlyQuestion), question.Key);
        Assert.Equal("Every scan so far is digits only – is the reader sending decimal?", question.Text);
        Assert.Equal(["It sends decimal", "It sends hex"], question.Actions.Select(a => a.Label));
        Assert.Equal(ScanTone.Attention, w.Feedback.Tones[^1]);
        w.Scan("0CC3D4E5");
        Assert.Equal(L.Cards.RejectQuestionPending, w.Walk.Note?.Key);
        Assert.False(w.Malgorzata.HasScan);

        w.Walk.SendsDecimalCommand.Execute(null);

        Assert.Null(w.Walk.Question);
        Assert.Equal(CardInputEncoding.Decimal, w.Settings.Format.InputEncoding);
        Assert.Equal("00BC614E", w.Jan.Scan?.Value);
        Assert.Equal("0165EC15", w.Lukasz.Scan?.Value);
        Assert.DoesNotContain("Digits only", w.Jan.MarkerTexts);
    }

    [Fact]
    public async Task TwoDigitsOnlyLinesThatDoNotFit_AreRejected_WithoutAQuestionNobodyCanAnswer()
    {
        // The question comes with its two answers after an assignment only, never as text inside a rejection (D6).
        using var w = await CardWalkHarness.CreateAsync(settings: s =>
        {
            s.Format.OutputEncoding = CardOutputEncoding.Decimal;
            s.Format.Padding = CardDecimalPadding.Fixed;
            s.Format.FixedWidth = 5;
        });

        w.Scan("12345678");
        w.Scan("23456789");

        Assert.False(w.Jan.HasScan);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.DoesNotContain("is the reader sending decimal?", w.Walk.Note?.Text, StringComparison.Ordinal);
        Assert.Null(w.Walk.Question);
    }

    [Fact]
    public async Task ItSendsDecimal_AlsoReadsAgainTheDigitsOnlyCardsThatUndoBringsBack_AfterMoveItHere()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("12345678");
        w.Scan("0BB2C3D4");
        w.Scan("12345678");
        w.Walk.MoveItHereCommand.Execute(null);
        Assert.Equal("12345678", w.Malgorzata.Scan?.Value);
        w.Scan("23456789");
        Assert.NotNull(w.Walk.Question);

        w.Walk.SendsDecimalCommand.Execute(null);

        Assert.Equal("00BC614E", w.Malgorzata.Scan?.Value);
        w.Walk.UndoLastScanCommand.Execute(null);
        w.Walk.UndoLastScanCommand.Execute(null);
        Assert.Equal("00BC614E", w.Jan.Scan?.Value);
        Assert.DoesNotContain("Digits only", w.Jan.MarkerTexts);
        Assert.False(w.Malgorzata.HasScan);
        Assert.Equal(["00BC614E", "0BB2C3D4"], w.Walk.BuildAssignmentRequest().Assignments.Select(a => a.Value));
    }

    [Fact]
    public async Task ItSendsDecimal_AlsoReadsAgainTheDigitsOnlyCardsThatUndoBringsBack_AfterReplace()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("12345678");
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Scan("0BB2C3D4");
        w.Walk.ReplaceCommand.Execute(null);
        w.Scan("23456789");
        w.Scan("34567890");
        Assert.NotNull(w.Walk.Question);

        w.Walk.SendsDecimalCommand.Execute(null);

        Assert.Equal("0165EC15", w.Lukasz.Scan?.Value);
        w.Walk.UndoLastScanCommand.Execute(null);
        w.Walk.UndoLastScanCommand.Execute(null);
        w.Walk.UndoLastScanCommand.Execute(null);
        Assert.Equal("00BC614E", w.Jan.Scan?.Value);
        Assert.DoesNotContain("Digits only", w.Jan.MarkerTexts);
        Assert.Equal("Last: 00BC614E → Jan Kowalski (1 of 4)", w.Walk.LastText);
    }

    [Theory]
    [InlineData(2, "2 cards, read as decimal, were removed – the first is the card of Jan Kowalski (row 1). 10 digits – the fixed width is 9")]
    [InlineData(1, "The card of Łukasz Wiśniewski (row 2), read as decimal, was removed. 10 digits – the fixed width is 9")]
    public async Task ItSendsDecimal_SaysWhichCardNoLongerFits_AndTheFirstPersonWaitingIsCurrent(int dropped, string note)
    {
        // Decimal output, reversed, at a fixed width of 9: 10000000 and 10000001 read as hex fit (10 00 00 00 reversed is 16),
        // read as decimal they do not (00 98 96 80 reversed is 2157352960 – 10 digits); 00000512 fits both ways (read as hex,
        // the bytes 00 00 05 12 reversed are 12 05 00 00 = 302317568; read as decimal, 00 00 02 00 reversed is 131072). A card
        // that goes is never unseen, nor named by the Last line, and nobody is current only while nobody waits (D3, D6, D8).
        using var w = await CardWalkHarness.CreateAsync(people: c => [c.JanKowalski, c.LukaszWisniewski], settings: s =>
        {
            s.Format.OutputEncoding = CardOutputEncoding.Decimal;
            s.Format.ByteOrder = CardByteOrder.Reversed;
            s.Format.Padding = CardDecimalPadding.Fixed;
            s.Format.FixedWidth = 9;
        });
        w.Scan(dropped == 2 ? "10000000" : "00000512");
        w.Scan("10000001");
        Assert.NotNull(w.Walk.Question);
        Assert.Null(w.Walk.CurrentRow);

        await w.Walk.SendsDecimalCommand.ExecuteAsync(null);

        Assert.Equal(dropped == 2, !w.Jan.HasScan);
        Assert.False(w.Lukasz.HasScan);
        Assert.Equal(CardRowState.Waiting, w.Lukasz.State);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.Equal(note, w.Walk.Note?.Text);
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
        Assert.Same(dropped == 2 ? w.Jan : w.Lukasz, w.Walk.CurrentRow);
        Assert.Equal(CardInputEncoding.Decimal, w.Settings.Format.InputEncoding);

        // The Last line named Łukasz's card: it names the person now, never the card that went.
        Assert.Equal("Last: the card of Łukasz Wiśniewski (2 of 2) was removed", w.Walk.LastText);
        Assert.Same(w.Lukasz, w.Walk.LastRow);
    }

    [Fact]
    public async Task ItSendsDecimal_ThenUndo_ACardOfAStepThatNoLongerFits_IsNamed()
    {
        // Decimal output, reversed, at a fixed width of 9 (see above): Replace took 10000000 off Jan, so only the step Undo
        // keeps holds it. It sends decimal reads it again as 2157352960 – 10 digits – but no row holds it, so nothing is said
        // yet; when Undo brings it back it is removed, and the note names it and the reason with the rejection tone (D3, D6).
        using var w = await CardWalkHarness.CreateAsync(settings: s =>
        {
            s.Format.OutputEncoding = CardOutputEncoding.Decimal;
            s.Format.ByteOrder = CardByteOrder.Reversed;
            s.Format.Padding = CardDecimalPadding.Fixed;
            s.Format.FixedWidth = 9;
        });
        w.Scan("10000000");
        Assert.Equal("000000016", w.Jan.Scan?.Value);
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Scan("0BB2C300");
        w.Walk.ReplaceCommand.Execute(null);
        w.Scan("00000512");
        w.Scan("00000513");
        Assert.NotNull(w.Walk.Question);

        await w.Walk.SendsDecimalCommand.ExecuteAsync(null);
        w.Walk.UndoLastScanCommand.Execute(null);
        w.Walk.UndoLastScanCommand.Execute(null);
        Assert.Equal("012825099", w.Jan.Scan?.Value);

        w.Walk.UndoLastScanCommand.Execute(null);

        Assert.False(w.Jan.HasScan);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.Equal(L.Cards.UndoRemovedOne, w.Walk.Note?.Key);
        Assert.Equal("The card of Jan Kowalski (row 1), brought back by Undo, was removed. 10 digits – the fixed width is 9", w.Walk.Note?.Text);
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
        Assert.Equal("Last: the card of Jan Kowalski (1 of 4) was removed", w.Walk.LastText);
        Assert.Empty(w.Walk.BuildAssignmentRequest().Assignments);
    }

    [Fact]
    public async Task ItSendsDecimal_ThenUndo_ACardOfAStepReadAgainByUndo_KeepsTheBytesItRead()
    {
        // As above, but a fixed width of 10 lets Undo bring 10000000 back, read as decimal (2157352960). It keeps the bytes Undo
        // read, so an input change back to hex leaves it as it is, as it does every other card (D8) – never the hex reading of
        // its raw text (0000000016), which is another card.
        using var w = await ReadAsDecimalThenUndoAsync("10000000", acceptOtherLengths: false, pane => pane.FixedWidth = 10);

        Assert.Equal("2157352960", w.Jan.Scan?.Value);
        Assert.NotNull(w.Jan.Scan?.Uid);
        Assert.Null(w.Walk.Note);

        await ApplyAsync(w, pane => pane.InputEncoding = CardInputEncoding.Hex);

        Assert.Equal("2157352960", w.Jan.Scan?.Value);
        Assert.Equal(["2157352960"], w.Walk.BuildAssignmentRequest().Assignments.Select(a => a.Value));
    }

    [Fact]
    public async Task ItSendsDecimal_ThenUndo_ACardOfAStepReadAgainByUndo_HasTheMarkersOfThatReading()
    {
        // With other lengths accepted, 100000 read as hex is 3 bytes (Unusual length, Digits only); read as decimal it is
        // 4 bytes, 00 01 86 A0 reversed = 2693136640 – 10 digits, too wide for 9. Undo reads it at a width of 10 as decimal:
        // neither marker is left of the hex reading.
        using var w = await ReadAsDecimalThenUndoAsync("100000", acceptOtherLengths: true, pane => pane.FixedWidth = 10);

        Assert.Equal("2693136640", w.Jan.Scan?.Value);
        Assert.Equal(4, w.Jan.Scan?.Uid?.Length);
        Assert.False(w.Jan.Scan?.DigitsOnly);
        Assert.False(w.Jan.Scan?.UnusualLength);
        Assert.DoesNotContain("Unusual length", w.Jan.MarkerTexts);
        Assert.DoesNotContain("Digits only", w.Jan.MarkerTexts);
    }

    [Fact]
    public async Task ItSendsDecimal_ThenTheInputBackToHex_ThenUndo_ReadsTheCardAsHex_WithItsMarkers()
    {
        // The input is hex again when Undo brings 100000 back: it is read in the input of that moment, as hex (10 00 00 reversed
        // is 16), with Digits only and Unusual length as for a scan, and it keeps those bytes through a later input change (D8).
        using var w = await ReadAsDecimalThenUndoAsync("100000", acceptOtherLengths: true, pane =>
        {
            pane.FixedWidth = 10;
            pane.InputEncoding = CardInputEncoding.Hex;
        });

        Assert.Equal("0000000016", w.Jan.Scan?.Value);
        Assert.True(w.Jan.Scan?.DigitsOnly);
        Assert.True(w.Jan.Scan?.UnusualLength);
        Assert.Contains("Digits only", w.Jan.MarkerTexts);
        Assert.Contains("Unusual length", w.Jan.MarkerTexts);

        await ApplyAsync(w, pane => pane.InputEncoding = CardInputEncoding.Decimal);

        Assert.Equal("0000000016", w.Jan.Scan?.Value);
    }

    /// <summary>
    /// Decimal output, reversed, at a fixed width of 9: <paramref name="first"/> for Jan, replaced by 0BB2C300 (so only the step
    /// Undo keeps holds it), two digits-only cards, <em>It sends decimal</em> – too wide for 9 read as decimal, the step keeps
    /// the card without bytes – then <paramref name="change"/> applied in the settings pane and Undo three times.
    /// </summary>
    private static async Task<CardWalkHarness> ReadAsDecimalThenUndoAsync(string first, bool acceptOtherLengths, Action<CardSettingsDraftViewModel> change)
    {
        var w = await CardWalkHarness.CreateAsync(settings: s =>
        {
            s.Format.OutputEncoding = CardOutputEncoding.Decimal;
            s.Format.ByteOrder = CardByteOrder.Reversed;
            s.Format.Padding = CardDecimalPadding.Fixed;
            s.Format.FixedWidth = 9;
            s.Format.AcceptOtherLengths = acceptOtherLengths;
        });
        try
        {
            w.Scan(first);
            Assert.Equal("000000016", w.Jan.Scan?.Value);
            w.Walk.MakeCurrentCommand.Execute(w.Jan);
            w.Scan("0BB2C300");
            w.Walk.ReplaceCommand.Execute(null);
            w.Scan("00000512");
            w.Scan("00000513");
            Assert.NotNull(w.Walk.Question);
            await w.Walk.SendsDecimalCommand.ExecuteAsync(null);
            await ApplyAsync(w, change);

            w.Walk.UndoLastScanCommand.Execute(null);
            w.Walk.UndoLastScanCommand.Execute(null);
            w.Walk.UndoLastScanCommand.Execute(null);

            Assert.Same(w.Jan, w.Walk.CurrentRow);
            Assert.True(w.Jan.HasScan);
            return w;
        }
        catch
        {
            w.Dispose();
            throw;
        }
    }

    private static async Task ApplyAsync(CardWalkHarness w, Action<CardSettingsDraftViewModel> change)
    {
        w.Walk.OpenSettingsCommand.Execute(null);
        change(w.Walk.SettingsPane!);
        Assert.Null(w.Walk.SettingsPane!.Error);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        Assert.Null(w.Walk.SettingsPane);
    }

    [Fact]
    public async Task ItSendsDecimal_ChangesTheRows_BeforeTheSaveIsAwaited()
    {
        // The store holds the save as a slow disk would: the rows must already be read as decimal while it is awaited, so a
        // line scanned meanwhile is taken next to cards of one format only (D6, as every format change, D8).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("12345678");
        w.Scan("23456789");
        Assert.NotNull(w.Walk.Question);
        var save = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        w.Harness.Settings.HeldSave = save;

        var answering = w.Walk.SendsDecimalCommand.ExecuteAsync(null);

        Assert.False(answering.IsCompleted);
        Assert.Equal("00BC614E", w.Jan.Scan?.Value);
        Assert.Equal("0165EC15", w.Lukasz.Scan?.Value);
        Assert.Null(w.Walk.Question);
        Assert.Equal(CardInputEncoding.Decimal, w.Settings.Format.InputEncoding);
        w.Harness.Settings.HeldSave = null;
        save.SetResult();
        await answering.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        Assert.Equal("00BC614E", w.Jan.Scan?.Value);
        Assert.Equal("0165EC15", w.Lukasz.Scan?.Value);
    }

    [Fact]
    public async Task ItSendsHex_KeepsTheScans_AndIsNotAskedAgain()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("12345678");
        w.Scan("23456789");

        w.Walk.SendsHexCommand.Execute(null);
        w.Scan("34567890");
        w.Scan("45678901");

        Assert.Null(w.Walk.Question);
        Assert.Equal(["12345678", "23456789", "34567890", "45678901"], w.Walk.Rows.Select(r => r.Scan?.Value));
        Assert.Equal(CardInputEncoding.Hex, w.Settings.Format.InputEncoding);
    }

    [Fact]
    public async Task TheQuestion_IsNotAsked_AfterACheckScanConfirmedHex()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);
        w.Scan(CardA);
        w.Scan(CardA);
        w.Walk.UseThisFormatCommand.Execute(w.Walk.CheckScan!.Readings.First(r => r.Input.Encoding == CardInputEncoding.Hex && r.Value == CardA));
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        w.Scan("12345678");
        w.Scan("23456789");

        Assert.Null(w.Walk.Question);
        Assert.Equal("23456789", w.Lukasz.Scan?.Value);
    }

    [Fact]
    public async Task ARepeatedForeignPrefix_IsReported_WithTheOfferToRemoveIt()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Scan("x" + CardA);
        w.Scan("x0BB2C3D4");

        Assert.Contains("Every scan starts with “x” – remove it in the reader's settings, or set Remove prefix", w.Walk.Note?.Text, StringComparison.Ordinal);
        var offer = Assert.Single(w.Walk.Note!.Actions);
        Assert.Equal("Remove prefix “x”", offer.Label);
        offer.Command.Execute(offer.Parameter);
        Assert.Equal("x", w.Settings.Format.Prefix);
        w.Scan("x" + CardA);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task AReaderPrefixWithHexCharacters_IsOfferedWhole()
    {
        // "ID:" before every UID: only "I" is foreign to hex input, but the offer is the reader's whole prefix (D6).
        using var w = await CardWalkHarness.CreateAsync();

        w.Scan("ID:" + CardA);
        w.Scan("ID:0BB2C3D4");

        Assert.Contains("Every scan starts with “ID:” – remove it in the reader's settings, or set Remove prefix", w.Walk.Note?.Text, StringComparison.Ordinal);
        var offer = Assert.Single(w.Walk.Note!.Actions);
        Assert.Equal("Remove prefix “ID:”", offer.Label);
        offer.Command.Execute(offer.Parameter);
        Assert.Equal("ID:", w.Settings.Format.Prefix);
        w.Scan("ID:" + CardA);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task AReaderPrefixWithHexCharacters_IsOfferedWhole_AlsoWhenOtherLengthsAreAccepted()
    {
        // With Accept other lengths on, "D:04A1B2C3" reads as 5 bytes: the prefix must still be "ID:", not "I" (D6).
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Format.AcceptOtherLengths = true);

        w.Scan("ID:" + CardA);
        w.Scan("ID:0BB2C3D4");

        var offer = Assert.Single(w.Walk.Note!.Actions);
        Assert.Equal("Remove prefix “ID:”", offer.Label);
        offer.Command.Execute(offer.Parameter);
        Assert.Equal("ID:", w.Settings.Format.Prefix);
        w.Scan("ID:" + CardA);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.DoesNotContain("Unusual length", w.Jan.MarkerTexts);
    }

    [Fact]
    public async Task TheCheckScan_FindsTheWholeReaderPrefix_AlsoWhenOtherLengthsAreAccepted()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false, settings: s => s.Format.AcceptOtherLengths = true);

        w.Scan("ID:" + CardA);
        w.Scan("ID:" + CardA);

        var check = w.Walk.CheckScan!;
        Assert.Equal("ID:", check.Prefix);
        Assert.Equal("Remove prefix “ID:”", check.PrefixOffer);
        Assert.Contains(check.Readings, r => r.Input.Encoding == CardInputEncoding.Hex && r.Value == CardA);
        Assert.Equal(4, check.ByteCount);
    }

    [Fact]
    public void FindAffixes_KeepsAPrefixBeforeAnUnusualLength_WhenOtherLengthsAreAccepted()
    {
        // No cut leaves 4, 7 or 10 bytes: the option's lengths are the fallback, so a 5-byte body still loses its prefix.
        var (prefix, suffix) = CardCheckScanViewModel.FindAffixes("x0A0B0C0D0E", new CardFormatSettings { AcceptOtherLengths = true });

        Assert.Equal("x", prefix);
        Assert.Equal(string.Empty, suffix);
        Assert.Equal((string.Empty, string.Empty), CardCheckScanViewModel.FindAffixes("x0A0B0C0D0E", new CardFormatSettings()));
    }

    [Theory]
    [InlineData("x0A:1B:2C:3D:4E", "x", "", "", "")]
    [InlineData("x0A:1B:2C:3D:EF", "x", "", "", "")]
    [InlineData("xAB:1B:2C:3D:4E", "x", "", "", "")]
    [InlineData("X:AB:CD:EF:12:34", "X:", "", "", "")]
    [InlineData("ID:04A1B2C3", "ID:", "", "ID:", "")]
    public void FindAffixes_NeverCutsAByteOfTheCardIntoAPrefixOrSuffix(
        string line, string prefixWithOtherLengths, string suffixWithOtherLengths, string prefix, string suffix)
    {
        // A 5-byte EM4102 badge after a prefix: ":4E", ":EF" or "xAB:" would leave a 4-byte card and put a byte – digits or
        // the letters A–F – into the settings. One hex letter before a separator ("D" of "ID:") may still be cut.
        Assert.Equal(
            (prefixWithOtherLengths, suffixWithOtherLengths),
            CardCheckScanViewModel.FindAffixes(line, new CardFormatSettings { AcceptOtherLengths = true }));
        Assert.Equal((prefix, suffix), CardCheckScanViewModel.FindAffixes(line, new CardFormatSettings()));
    }

    [Fact]
    public async Task TheCheckScan_OfABadgeWhoseLastByteIsLetters_KeepsTheByte_AndStoresItWithUnusualLength()
    {
        // The EM4102 case of Accept other lengths (D6): ":EF" is the last byte of the badge, never a suffix to remove.
        using var w = await CardWalkHarness.CreateAsync(confirmed: false, settings: s => s.Format.AcceptOtherLengths = true);

        w.Scan("x0A:1B:2C:3D:EF");
        w.Scan("x0A:1B:2C:3D:EF");

        var check = w.Walk.CheckScan!;
        Assert.Equal("x", check.Prefix);
        Assert.Equal(string.Empty, check.Suffix);
        Assert.Null(check.SuffixOffer);
        Assert.Equal(5, check.ByteCount);
        Assert.Equal("0A1B2C3DEF", check.Readings[0].Value);

        w.Walk.UseThisFormatCommand.Execute(check.Readings[0]);
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);
        Assert.Equal("x", w.Settings.Format.Prefix);
        Assert.Equal(string.Empty, w.Settings.Format.Suffix);

        w.Scan("x0A:1B:2C:3D:EF");
        w.Scan("x11:22:33:44:55");

        Assert.Equal("0A1B2C3DEF", w.Jan.Scan?.Value);
        Assert.Contains("Unusual length", w.Jan.MarkerTexts);
        Assert.Equal("1122334455", w.Lukasz.Scan?.Value);
    }

    [Fact]
    public async Task AForeignPrefixWhoseRemovalLeavesNoCard_IsNotOffered()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Scan("ID" + CardA);
        w.Scan("ID0BB2C3D4");

        Assert.Contains("Every scan starts with", w.Walk.Note?.Text, StringComparison.Ordinal);
        Assert.Empty(w.Walk.Note!.Actions);
        Assert.Equal(string.Empty, w.Settings.Format.Prefix);
    }

    [Fact]
    public async Task CardsOfTwoLengths_GiveAnAttentionNote_AndAJoinedLineIsNamed()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);

        w.Scan("04526F1A2B3C80");

        Assert.Equal("04526F1A2B3C80", w.Lukasz.Scan?.Value);
        Assert.Equal(CardNoteKind.Attention, w.Walk.Note?.Kind);
        Assert.Equal("Cards of 4 and 7 bytes in one walk – check the reader's output (a fixed 32-bit output cuts 7-byte UIDs)", w.Walk.Note?.Text);

        w.Scan("0BB2C3D40CC3D4E5");

        Assert.Equal(
            "8 bytes – not a MIFARE UID length; check the reader's output settings · This looks like two cards joined – does the reader send a line end?",
            w.Walk.Note?.Text);
        Assert.False(w.Malgorzata.HasScan);
    }

    [Fact]
    public async Task OnceTheReadsAgree_TheReaderResendingTheCard_ChangesNothing()
    {
        using var w = await CardWalkHarness.CreateAsync(confirmed: false);
        w.Scan(CardA);
        w.Scan(CardA);
        var check = w.Walk.CheckScan!;
        var reading = check.Readings[0];
        w.Walk.UseThisFormatCommand.Execute(reading);
        var tones = w.Feedback.Tones.Count;

        w.Scan(CardA);
        w.Scan(CardA);

        Assert.Equal(CardCheckStage.Answer, check.Stage);
        Assert.Same(reading, check.Chosen);
        Assert.Equal(tones, w.Feedback.Tones.Count);
        Assert.True(w.Walk.ConfirmCheckCommand.CanExecute(null));
    }
    [Fact]
    public async Task TheCheckScan_IsToldOfThePeopleToCompareWith_OnceThePeopleAreRead()
    {
        // The check opens with the window, before the people are read: the view's list of the people to compare with must
        // follow the read (unit 4, the check scan view binds CompareCandidates).
        using var w = await CardWalkHarness.CreateAsync(
            confirmed: false, initialize: false, seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "c3:b2:a1:04"));
        var check = w.Walk.CheckScan!;
        Assert.Empty(check.CompareCandidates);
        var told = 0;
        check.PropertyChanged += (_, e) => told += e.PropertyName == nameof(CardCheckScanViewModel.CompareCandidates) ? 1 : 0;

        await w.InitializeAsync();

        Assert.True(told > 0);
        Assert.Equal([w.Jan], check.CompareCandidates);
    }
}
