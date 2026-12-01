using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.GroupPolicy;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The card walk (design note docs/dev/phase3-card-assignment.md D3): the people in list order, the current person, a good
/// scan with the Last line and the accepted tone, repeated reads, Undo last scan as a stack, the end of the walk, inspecting
/// versus making current, Previous, Skip, Remove card, the Replace question and Move it here.
/// </summary>
public sealed class CardAssignmentViewModelTests
{
    private const string CardA = "04A1B2C3";
    private const string CardB = "0BB2C3D4";
    private const string CardC = "0CC3D4E5";
    private const string CardD = "0DD4E5F6";

    private static bool IsPeopleRead(FakeOperation operation) =>
        operation.Kind == FakeOperationKind.Search
        && operation.Search!.Filter.Contains("distinguishedName", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public async Task ThePeople_AreWalkedInListOrder_AndTheFirstOneIsCurrent()
    {
        using var w = await CardWalkHarness.CreateAsync(people: c => [c.PawelLewandowski, c.JanKowalski, c.MalgorzataWojcik]);

        Assert.Equal(["Paweł Lewandowski", "Jan Kowalski", "Małgorzata Wójcik"], w.Walk.Rows.Select(r => r.Name));
        Assert.Equal([1, 2, 3], w.Walk.Rows.Select(r => r.Number));
        Assert.True(w.Walk.ArePeopleRead);
        Assert.Same(w.Walk.Rows[0], w.Walk.CurrentRow);
        Assert.True(w.Walk.Rows[0].IsCurrent);
        Assert.Equal("pawel.lewandowski", w.Walk.Rows[0].Login);
        Assert.Equal("Sprzedaż", w.Walk.Rows[0].Department);
        Assert.Equal("Dyrektor sprzedaży", w.Walk.Rows[0].Title);
        Assert.Equal(CardIndexState.Ready, w.Walk.IndexState);
        Assert.Equal("Ready – scan the card of Paweł Lewandowski", w.Walk.ReadyText);
        Assert.Equal("Assign cards – 3 people", w.Walk.WindowTitle);
        Assert.Equal("Assign cards (serialNumber)", w.Walk.ChangeTitle);
    }

    [Fact]
    public async Task AScanWhileThePeopleAreRead_IsRejected()
    {
        using var w = await CardWalkHarness.CreateAsync(initialize: false);
        using var held = new HeldDirectoryCall(w.Session);
        var initializing = w.Walk.InitializeAsync();
        await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        w.Scan(CardA);

        Assert.True(w.Walk.IsReadingPeople);
        Assert.Equal(L.Cards.RejectReading, w.Walk.Note?.Key);
        Assert.Equal("Wait – the people are still being read", w.Walk.Note?.Text);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones);
        Assert.Equal("Paused – the people are being read", w.Walk.ReadyText);
        Assert.All(w.Walk.Rows, r => Assert.False(r.HasScan));
        held.Release();
        await initializing.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        Assert.True(w.Walk.ArePeopleRead);
    }

    [Fact]
    public async Task AGoodScan_AssignsTheCard_MovesOn_ShowsTheLastLine_AndPlaysTheAcceptedTone()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Scan(CardA);

        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal(CardRowState.Scanned, w.Jan.State);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.False(w.Jan.IsCurrent);
        Assert.True(w.Lukasz.IsCurrent);
        Assert.Equal("Last: 04A1B2C3 → Jan Kowalski (1 of 4)", w.Walk.LastText);
        Assert.Same(w.Jan, w.Walk.LastRow);
        Assert.True(w.Jan.IsHighlighted);
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);
        Assert.Null(w.Walk.Note);
        Assert.True(w.Walk.CanPreview);
        Assert.Equal("Ready – scan the card of Łukasz Wiśniewski", w.Walk.ReadyText);
    }

    [Fact]
    public async Task TheInputIgnoresCase_AndTheSeparators()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Scan("04 a1 b2 c3");

        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal("04 a1 b2 c3", w.Jan.Scan?.RawText);
    }

    [Fact]
    public async Task ARepeatedRead_IsIgnoredSilently()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);

        w.Scan(CardA);
        w.Scan("04a1b2c3");

        Assert.Equal(L.Cards.RepeatedRead, w.Walk.Note?.Key);
        Assert.Equal("Same card again – ignored", w.Walk.Note?.Text);
        Assert.Equal(CardNoteKind.Info, w.Walk.Note?.Kind);
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);
        Assert.False(w.Lukasz.HasScan);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task TheSameCardAfterAnotherCard_IsNoRepeatedRead_ButScannedForAnotherPerson()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);

        w.Scan(CardA);

        Assert.Equal(L.Cards.AlreadyScannedFor, w.Walk.Note?.Key);
        Assert.Equal("Already scanned for Jan Kowalski", w.Walk.Note?.Text);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.Equal([ScanTone.Accepted, ScanTone.Accepted, ScanTone.Rejected], w.Feedback.Tones);
        Assert.False(w.Malgorzata.HasScan);
        var move = Assert.Single(w.Walk.Note!.Actions);
        Assert.Equal("Move it here", move.Label);
        Assert.Same(w.Walk.MoveItHereCommand, move.Command);
    }

    [Fact]
    public async Task TheSameCardAfterUndo_IsNoRepeatedRead()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.UndoLastScanCommand.Execute(null);

        w.Scan(CardA);

        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal([ScanTone.Accepted, ScanTone.Accepted], w.Feedback.Tones);
    }

    [Fact]
    public async Task UndoLastScan_IsAStack_AndMakesThePersonCurrentAgain()
    {
        using var w = await CardWalkHarness.CreateAsync();
        Assert.False(w.Walk.UndoLastScanCommand.CanExecute(null));
        w.Scan(CardA);
        w.Scan(CardB);

        w.Walk.UndoLastScanCommand.Execute(null);

        Assert.False(w.Lukasz.HasScan);
        Assert.Equal(CardRowState.Waiting, w.Lukasz.State);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal("Last: 04A1B2C3 → Jan Kowalski (1 of 4)", w.Walk.LastText);

        w.Walk.UndoLastScanCommand.Execute(null);

        Assert.False(w.Jan.HasScan);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.Null(w.Walk.LastText);
        Assert.False(w.Walk.UndoLastScanCommand.CanExecute(null));
        Assert.False(w.Walk.CanPreview);
    }

    [Fact]
    public async Task TheLastLine_NamesNoCardThatWasRemoved()
    {
        // Remove card is no step of Undo last scan (D3): the step stays, its person holds no card – the line says so and never
        // names the removed card's value.
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        Assert.Equal("Last: 04A1B2C3 → Jan Kowalski (1 of 4)", w.Walk.LastText);
        var raised = new List<string?>();
        w.Walk.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        w.Walk.RemoveCardCommand.Execute(w.Jan);

        Assert.Contains(nameof(CardAssignmentViewModel.LastText), raised);
        Assert.Equal("Last: the card of Jan Kowalski (1 of 4) was removed", w.Walk.LastText);
        Assert.DoesNotContain(CardA, w.Walk.LastText, StringComparison.Ordinal);
        Assert.Same(w.Jan, w.Walk.LastRow);
        Assert.True(w.Walk.UndoLastScanCommand.CanExecute(null));

        // A new card for Jan is the newest step, and the line names it.
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Scan(CardB);
        Assert.Equal("Last: 0BB2C3D4 → Jan Kowalski (1 of 4)", w.Walk.LastText);
    }

    [Fact]
    public async Task UndoLastScan_ACardThatNoLongerFitsTheFormat_IsRemoved_AndTheNoteSaysWhichAndWhy()
    {
        // Apply checks the cards on the rows (D8), not the one Replace took off Jan: FFFFFFFF is 4294967295, 10 digits, so the
        // fixed width of 9 does not hold it when Undo brings it back. It is removed – never silently: the note names it and the
        // reason, with the rejection tone, as It sends decimal does (D6).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("FFFFFFFF");
        w.Walk.PreviousCommand.Execute(null);
        w.Scan(CardA);
        w.Walk.ReplaceCommand.Execute(null);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.Padding = CardDecimalPadding.Fixed;
        pane.FixedWidth = 9;
        Assert.Null(pane.Error);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        Assert.Equal("077705923", w.Jan.Scan?.Value);

        w.Walk.UndoLastScanCommand.Execute(null);

        Assert.False(w.Jan.HasScan);
        Assert.Equal(CardRowState.Waiting, w.Jan.State);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.Equal(L.Cards.UndoRemovedOne, w.Walk.Note?.Key);
        Assert.Equal("The card of Jan Kowalski (row 1), brought back by Undo, was removed. 10 digits – the fixed width is 9", w.Walk.Note?.Text);
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
        Assert.Equal("Last: the card of Jan Kowalski (1 of 4) was removed", w.Walk.LastText);
        Assert.Empty(w.Walk.BuildAssignmentRequest().Assignments);
    }

    [Fact]
    public async Task UndoLastScan_RestoresAReplacedScan()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.PreviousCommand.Execute(null);
        w.Scan(CardB);
        w.Walk.ReplaceCommand.Execute(null);
        Assert.Equal(CardB, w.Jan.Scan?.Value);
        Assert.True(w.Jan.Replaced);

        w.Walk.UndoLastScanCommand.Execute(null);

        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.False(w.Jan.Replaced);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task AfterTheEnd_NobodyIsCurrent_AndAScanIsRejected()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);
        w.Scan(CardC);
        w.Scan(CardD);

        Assert.Null(w.Walk.CurrentRow);
        Assert.All(w.Walk.Rows, r => Assert.False(r.IsCurrent));
        Assert.Equal("Nobody is waiting – press Preview, or make a person current", w.Walk.ReadyText);

        w.Scan("0EE5F607");

        Assert.Equal(L.Cards.RejectNobodyWaiting, w.Walk.Note?.Key);
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
        Assert.Equal(4, w.Walk.Rows.Count(r => r.HasScan));
    }

    [Fact]
    public async Task AfterTheLastPerson_TheWalkGoesBackToTheFirstOneWaiting()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Walk.MakeCurrentCommand.Execute(w.Malgorzata);

        w.Scan(CardA);
        w.Scan(CardB);

        Assert.Equal(CardA, w.Malgorzata.Scan?.Value);
        Assert.Equal(CardB, w.Grazyna.Scan?.Value);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task AClick_SelectsWithoutMakingCurrent_MakeCurrentDoes()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Walk.SelectedRow = w.Malgorzata;

        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.Same(w.Malgorzata, w.Walk.SelectedRow);
        Assert.NotNull(w.Walk.Details);

        w.Walk.MakeCurrentCommand.Execute(w.Malgorzata);
        Assert.Same(w.Malgorzata, w.Walk.CurrentRow);
        Assert.False(w.Jan.IsCurrent);
        w.Scan(CardA);

        Assert.Equal(CardA, w.Malgorzata.Scan?.Value);
        Assert.False(w.Jan.HasScan);
    }

    [Fact]
    public async Task Previous_MakesThePreviousRowCurrent()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);

        w.Walk.PreviousCommand.Execute(null);

        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        w.Walk.PreviousCommand.Execute(null);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task Previous_AfterTheEnd_MakesTheLastRowCurrent()
    {
        using var w = await CardWalkHarness.CreateAsync(people: c => [c.JanKowalski, c.LukaszWisniewski]);
        w.Scan(CardA);
        w.Scan(CardB);
        Assert.Null(w.Walk.CurrentRow);

        w.Walk.PreviousCommand.Execute(null);

        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task Skip_MarksTheCurrentRowSkipped_AndMovesOn()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Walk.SkipCommand.Execute(null);

        Assert.Equal(CardRowState.Skipped, w.Jan.State);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        Assert.False(w.Jan.Skipped);
        Assert.Equal(CardRowState.Waiting, w.Jan.State);
    }

    [Fact]
    public async Task RemoveCard_DropsTheScanOfARow()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);

        w.Walk.RemoveCardCommand.Execute(w.Jan);

        Assert.False(w.Jan.HasScan);
        Assert.Equal(CardRowState.Waiting, w.Jan.State);
        Assert.Same(w.Malgorzata, w.Walk.CurrentRow);
        Assert.Equal(CardB, w.Lukasz.Scan?.Value);
    }

    [Fact]
    public async Task AScanForAPersonWithACardOfThisWalk_IsHeldUntilReplaceOrKeep()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.PreviousCommand.Execute(null);

        w.Scan(CardB);

        var question = w.Walk.Question;
        Assert.NotNull(question);
        Assert.Equal(L.Cards.ReplaceQuestion, question.Key);
        Assert.Equal("Jan Kowalski already has 04A1B2C3 from this walk – replace it with 0BB2C3D4?", question.Text);
        Assert.Equal(["Replace", "Keep"], question.Actions.Select(a => a.Label));
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal("Paused – answer the question to scan", w.Walk.ReadyText);
        Assert.False(w.Walk.IsScanning);

        w.Scan(CardC);

        Assert.Equal(L.Cards.RejectQuestionPending, w.Walk.Note?.Key);
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
        Assert.False(w.Lukasz.HasScan);

        w.Walk.KeepCommand.Execute(null);

        Assert.Null(w.Walk.Question);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.False(w.Jan.Replaced);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task Replace_MarksTheRowReplaced_AndTheSummaryCountsIt()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.PreviousCommand.Execute(null);
        w.Scan(CardB);

        w.Walk.ReplaceCommand.Execute(null);

        Assert.Null(w.Walk.Question);
        Assert.Equal(CardB, w.Jan.Scan?.Value);
        Assert.True(w.Jan.Replaced);
        Assert.Contains("Replaced", w.Jan.MarkerTexts);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.Equal(ScanTone.Accepted, w.Feedback.Tones[^1]);
        Assert.Equal("4 people: 1 card scanned, 1 replaced, 3 left", w.Walk.Status.Current.Message);
        var assignment = Assert.Single(w.Walk.BuildAssignmentRequest().Assignments);
        Assert.Contains(CardIssueCodes.Replaced, assignment.WarningCodes);
    }

    [Fact]
    public async Task MoveItHere_TakesTheCardOffTheOtherPerson()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);
        w.Scan(CardA);

        w.Walk.MoveItHereCommand.Execute(null);

        Assert.False(w.Jan.HasScan);
        Assert.Equal(CardRowState.Waiting, w.Jan.State);
        Assert.Equal(CardA, w.Malgorzata.Scan?.Value);
        Assert.Equal("Jan Kowalski", w.Malgorzata.MovedFrom);
        Assert.Contains("Moved from Jan Kowalski", w.Malgorzata.MarkerTexts);
        Assert.Same(w.Grazyna, w.Walk.CurrentRow);
        Assert.Null(w.Walk.Note);
        Assert.Equal(ScanTone.Accepted, w.Feedback.Tones[^1]);

        w.Walk.UndoLastScanCommand.Execute(null);

        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.False(w.Malgorzata.HasScan);
        Assert.Same(w.Malgorzata, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task MoveItHere_IsOnlyOfferedUntilTheNextLine()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);
        w.Scan(CardA);
        Assert.True(w.Walk.MoveItHereCommand.CanExecute(null));

        w.Scan(CardC);

        Assert.False(w.Walk.MoveItHereCommand.CanExecute(null));
        Assert.Equal(CardC, w.Malgorzata.Scan?.Value);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task MoveItHere_EndsWithAnotherCurrentPerson_OrWithTheHoldersCard()
    {
        // The offer is for the person current when it was made, and moves the card the holder has then.
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);
        w.Scan(CardA);

        w.Walk.MakeCurrentCommand.Execute(w.Grazyna);

        Assert.False(w.Walk.MoveItHereCommand.CanExecute(null));
        Assert.Null(w.Walk.Note);
        w.Walk.MakeCurrentCommand.Execute(w.Malgorzata);
        w.Scan(CardA);
        Assert.True(w.Walk.MoveItHereCommand.CanExecute(null));

        w.Walk.RemoveCardCommand.Execute(w.Jan);

        Assert.False(w.Walk.MoveItHereCommand.CanExecute(null));
        w.Walk.MoveItHereCommand.Execute(null);
        Assert.False(w.Malgorzata.HasScan);
        Assert.False(w.Jan.HasScan);
    }

    [Fact]
    public async Task TheCurrentPersonsOwnCardReadAgain_DropsTheOfferToMoveACard()
    {
        // The offer lives with its note (D3): the quiet note of a repeated read replaces it.
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);
        w.Scan(CardC);
        w.Walk.PreviousCommand.Execute(null);
        Assert.Same(w.Malgorzata, w.Walk.CurrentRow);
        w.Scan(CardA);
        Assert.Equal(L.Cards.AlreadyScannedFor, w.Walk.Note?.Key);

        w.Scan(CardC);

        Assert.Equal(L.Cards.RepeatedRead, w.Walk.Note?.Key);
        Assert.False(w.Walk.MoveItHereCommand.CanExecute(null));
        w.Walk.MoveItHereCommand.Execute(null);
        Assert.Equal(CardC, w.Malgorzata.Scan?.Value);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.False(w.Malgorzata.Replaced);
    }

    [Fact]
    public async Task WhileThePeopleAreReadAgain_AResendIsIgnored_AndAnotherCardClearsTheRepeatedReadMemory()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        await w.Walk.PhotoRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        using var held = new HeldDirectoryCall(w.Session, IsPeopleRead);
        var reading = w.Walk.ReadAgainAsync();
        await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        var tones = w.Feedback.Tones.Count;

        w.Scan(CardA);
        Assert.Equal(L.Cards.RepeatedRead, w.Walk.Note?.Key);
        Assert.Equal(tones, w.Feedback.Tones.Count);
        w.Scan(CardB);
        Assert.Equal(L.Cards.RejectReading, w.Walk.Note?.Key);
        held.Release();
        await reading.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await w.IndexReadAsync();

        w.Scan(CardA);

        Assert.Equal(L.Cards.AlreadyScannedFor, w.Walk.Note?.Key);
        Assert.True(w.Walk.MoveItHereCommand.CanExecute(null));
    }

    [Fact]
    public async Task AReadOfAnotherCardInACheckScan_ClearsTheRepeatedReadMemory()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.CheckReaderCommand.Execute(null);
        w.Scan(CardB);
        w.Scan(CardB);
        w.Walk.KeepMySettingsCommand.Execute(null);
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        w.Scan(CardA);

        Assert.Equal(L.Cards.AlreadyScannedFor, w.Walk.Note?.Key);
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
    }

    [Fact]
    public async Task ALineAtTypingSpeed_IsAccepted_AndMarkedTypedByHand()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Type(CardA);
        w.Scan(CardB);

        Assert.True(w.Jan.Scan!.IsTyped);
        Assert.Contains("Typed by hand", w.Jan.MarkerTexts);
        Assert.False(w.Lukasz.Scan!.IsTyped);
        var codes = w.Walk.BuildAssignmentRequest().Assignments.Select(a => a.WarningCodes).ToList();
        Assert.Equal([CardIssueCodes.TypedByHand], codes[0]);
        Assert.Empty(codes[1]);
    }

    [Fact]
    public async Task TheScanGapOfTheSettings_DecidesScanOrTyped()
    {
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.ScanGap = 80);
        Assert.Equal(80, w.Walk.Classifier.ScanGap);

        w.Scan(CardA, gap: 70);
        w.Scan(CardB, gap: 90);

        Assert.False(w.Jan.Scan!.IsTyped);
        Assert.True(w.Lukasz.Scan!.IsTyped);
    }

    [Fact]
    public async Task AValueTooLongForTheAttribute_IsRejected()
    {
        // D11: a 7-byte UID in decimal at full width has 17 digits; employeeID takes at most 16.
        using var w = await CardWalkHarness.CreateAsync(settings: s =>
        {
            s.Attribute = Attr.EmployeeId;
            s.Format.OutputEncoding = CardOutputEncoding.Decimal;
            s.Format.Padding = CardDecimalPadding.FullWidth;
        });
        Assert.Equal(Attr.EmployeeId, w.Walk.Attribute);

        w.Scan("04526F1A2B3C80");

        Assert.Equal("17 characters – employeeID takes at most 16; choose hex or another attribute", w.Walk.Note?.Text);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones);
        Assert.False(w.Jan.HasScan);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task ALineThatDoesNotParse_IsRejectedWithItsReason()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Scan("04A1B2C3D4");

        Assert.Equal("5 bytes – not a MIFARE UID length; check the reader's output settings", w.Walk.Note?.Text);
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones);
        Assert.False(w.Jan.HasScan);
    }

    [Fact]
    public async Task ADecimalReaderInHexMode_IsRejected_WithTheOfferToReadDecimal()
    {
        using var w = await CardWalkHarness.CreateAsync();

        w.Scan("3283263748");

        Assert.Equal("10 digits – this looks like a decimal number", w.Walk.Note?.Text);
        var offer = Assert.Single(w.Walk.Note!.Actions);
        Assert.Equal("Read input as decimal", offer.Label);
        offer.Command.Execute(offer.Parameter);
        Assert.Equal(CardInputEncoding.Decimal, w.Settings.Format.InputEncoding);

        w.Scan("3283263748");

        Assert.Equal("C3B2A104", w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task TheMarkersOfTheRows_ReachTheWarningCodesOfThePlan()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Type(CardA);
        w.Scan(CardB);
        w.Scan(CardA);
        w.Walk.MoveItHereCommand.Execute(null);

        var request = w.Walk.BuildAssignmentRequest();

        Assert.Equal(Attr.SerialNumber, request.Attribute);
        Assert.Equal("Assign cards (serialNumber)", request.Title);
        Assert.Same(CardUidKeyer.Instance, request.Uniqueness);
        Assert.Equal(
            [(w.GuidOf(w.Company.LukaszWisniewski), CardB, 2, ValueAssignmentKind.Replace), (w.GuidOf(w.Company.MalgorzataWojcik), CardA, 3, ValueAssignmentKind.Replace)],
            request.Assignments.Select(a => (a.ObjectGuid, a.Value, a.SourceRow, a.Kind)));
        Assert.Equal([CardIssueCodes.Moved], request.Assignments[1].WarningCodes);
    }

    [Fact]
    public async Task APersonWhoCannotBeRead_IsLeftOut()
    {
        using var w = await CardWalkHarness.CreateAsync(people: c => [c.JanKowalski, $"CN=Usunięty Użytkownik,{c.ItOu}", c.LukaszWisniewski]);

        var missing = w.Walk.Rows[1];
        Assert.True(missing.IsMissing);
        Assert.Equal("Not found", missing.StateText);
        w.Scan(CardA);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.False(w.Walk.MakeCurrentCommand.CanExecute(missing));
    }
}
