using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.GroupPolicy;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The batch editor in Cards mode (design note docs/dev/phase3-card-assignment.md D2, D13, D14): the card walk is its first step,
/// and everything after it is the batch editor's own – the preview with its Warnings filter, execution, results, Retry failed by
/// <c>SourceRow</c>, Undo, Back to the walk (the written cards are then <em>Has a card</em>), the close question of the cards
/// not written with <em>Export the list first</em>, the end of the session with <em>Export the list…</em>, and the close
/// question of a running execution with three answers (D-A).
/// </summary>
public sealed class CardBatchEditorTests
{
    private const string CardA = "04A1B2C3";
    private const string CardB = "0BB2C3D4";
    private const string CardC = "0CC3D4E5";
    private const string CardD = "0DD4E5F6";

    /// <summary>CardA stored as the number many access systems print on the card: decimal, reversed (D8).</summary>
    private const string CardAReversedDecimal = "3283263748";

    private static bool IsPeopleRead(FakeOperation operation) =>
        operation.Kind == FakeOperationKind.Search
        && operation.Search!.Filter.Contains("distinguishedName", StringComparison.OrdinalIgnoreCase);

    private static bool IsPlanLookup(FakeOperation operation) =>
        operation.Kind == FakeOperationKind.Search
        && operation.Search!.Filter.Contains("objectGUID", StringComparison.OrdinalIgnoreCase);

    /// <summary>The planner's uniqueness search: the people holding the attribute (D13).</summary>
    private static bool IsUniquenessSearch(FakeOperation operation) =>
        operation.Kind == FakeOperationKind.Search
        && operation.Search!.Filter.Contains("(serialNumber=*)", StringComparison.OrdinalIgnoreCase);

    // ---- The mode ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheCardsMode_HostsTheWalk_AsItsFirstStep()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;

        Assert.Equal(BatchSourceMode.Cards, editor.Mode);
        Assert.True(editor.IsCardsMode);
        Assert.False(editor.IsObjectsMode);
        Assert.False(editor.IsCsvMode);
        Assert.False(editor.IsCreateMode);
        Assert.NotNull(editor.Cards);
        Assert.Equal("Assign cards – 4 people", editor.WindowTitle);
        Assert.Equal("Assign cards (serialNumber)", editor.ChangeTitle);
        Assert.True(c.Walk.ArePeopleRead);
        Assert.Equal(CardIndexState.Ready, c.Walk.IndexState);
        Assert.True(c.Walk.IsShown);

        // The walk says what it does in the window's one line while its step is shown (D15).
        Assert.Same(c.Walk.Status, editor.SourceStatus);
        Assert.Same(c.Walk.Status, editor.Status.Front);
        Assert.Equal(c.Walk.Status.Current.Message, editor.Status.Current.Message);

        // Preview needs a scanned card (D3); the tones are those of the factory's CardServices (D2).
        Assert.False(editor.PreviewCommand.CanExecute(null));
        c.Scan(CardA);
        Assert.True(editor.PreviewCommand.CanExecute(null));
        Assert.Equal([ScanTone.Accepted], c.Feedback.Tones);
    }

    [Fact]
    public async Task AFactoryWithoutCardServices_OpensASilentWalk()
    {
        var harness = await B2Harness.CreateAsync(cardsSchema: true);
        await harness.Settings.UpdateAsync(s => s.CardAssignment.Confirm(), TestContext.Current.CancellationToken);
        using var editor = harness.Factory.CreateBatchEditor(
            new BatchEditorRequest([harness.Company.JanKowalski]) { Cards = new CardAssignmentRequest([harness.Company.LukaszWisniewski]) });
        await editor.InitializeAsync();

        // The request's people, not its targets; the tones go nowhere (D2: no CardServices until unit 4 registers them).
        Assert.Equal(BatchSourceMode.Cards, editor.Mode);
        Assert.Same(SilentScanFeedback.Instance, editor.Cards!.Feedback);
        Assert.Equal(["Łukasz Wiśniewski"], editor.Cards.Rows.Select(r => r.Name));
        editor.Cards.SubmitLine(CardA, CardWalkHarness.ScanTiming(CardA));
        Assert.Equal(CardA, editor.Cards.Rows[0].Scan?.Value);
    }

    // ---- Preview, execute, results, retry, undo (D13, D14) ---------------------------------------------------------------

    [Fact]
    public async Task Preview_ExecutesTheScannedCards_AndUndoTakesThemBack()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Type(CardB);

        await editor.PreviewCommand.ExecuteAsync(null);

        // The plan of the walk's rows: one value per person, the markers as warnings (the Warnings filter, D13).
        Assert.Equal(BatchEditorStep.Preview, editor.Step);
        Assert.False(c.Walk.IsShown);
        Assert.Equal(2, editor.ObjectCount);
        Assert.Equal(2, editor.ChangeCount);
        Assert.Equal(1, editor.WarningCount);
        Assert.Equal(0, editor.ErrorCount);
        Assert.Equal([1, 2], editor.PreviewObjects.Select(o => o.Plan.SourceRow));
        editor.PreviewFilter = PreviewFilter.Warnings;
        Assert.NotEmpty(editor.PreviewRows);
        Assert.All(editor.PreviewRows, r => Assert.Equal(c.Company.LukaszWisniewski, r.Object.Plan.DistinguishedName, ignoreCase: true));

        // A line from the reader on the Preview step changes nothing: the walk reports it (D4).
        c.Scan(CardC);
        Assert.Equal(L.Cards.StrayOnPreview, c.Walk.Note?.Key);
        Assert.False(c.Malgorzata.HasScan);

        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(BatchEditorStep.Results, editor.Step);
        Assert.Equal(2, editor.Result!.SucceededCount);
        Assert.Equal("Assign cards (serialNumber)", editor.Result.Plan.Title);
        Assert.Equal([CardA], c.Harness.Values(c.Company.JanKowalski, Attr.SerialNumber));
        Assert.Equal([CardB], c.Harness.Values(c.Company.LukaszWisniewski, Attr.SerialNumber));
        Assert.Equal(PageStatusKind.Done, editor.Status.Current.Kind);

        // Another operator adds a card to Jan meanwhile.
        c.Session.SetValues(c.Company.JanKowalski, Attr.SerialNumber, CardA, CardD);

        // Undo: the rollback plan is previewed and executed like any plan; a first card goes as a Clear of exactly the card
        // (D14), so the value added meanwhile survives.
        editor.UndoCommand.Execute(null);
        Assert.True(editor.IsRollbackPreview);
        Assert.Equal(2, editor.ObjectCount);
        var undoJan = editor.PreviewObjects.Single(o => o.Plan.SourceRow == 1).Plan;
        var clear = Assert.Single(Assert.Single(undoJan.Changes).Attributes);
        Assert.Equal(Attr.SerialNumber, clear.Attribute, ignoreCase: true);
        Assert.Equal(AttributeChangeKind.Clear, clear.Kind);
        Assert.Equal([CardA], clear.OldValues);
        Assert.Empty(clear.NewValues);
        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(2, editor.Result!.SucceededCount);
        Assert.Equal([CardD], c.Harness.Values(c.Company.JanKowalski, Attr.SerialNumber));
        Assert.Empty(c.Harness.Values(c.Company.LukaszWisniewski, Attr.SerialNumber));

        // The undone cards are not written any more: the close question counts them again.
        Assert.Equal("Discard 2 scanned cards that were not written?", await c.DiscardQuestionAsync());
    }

    [Fact]
    public async Task UndoOfTheUndo_PutsTheCardBack_AndItCountsAsWrittenAgain()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        await editor.PreviewCommand.ExecuteAsync(null);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Null(await c.DiscardQuestionAsync());

        // The undo takes the card out: it is a card not written again.
        editor.UndoCommand.Execute(null);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Empty(c.Harness.Values(c.Company.JanKowalski, Attr.SerialNumber));
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());
        Assert.True(editor.ExportCardListCommand.CanExecute(null));

        // The undo of that undo writes it again (the rollback keeps the row): it is written, so nothing is asked or exported.
        editor.UndoCommand.Execute(null);
        Assert.True(editor.IsRollbackPreview);
        Assert.Equal(1, Assert.Single(editor.PreviewObjects).Plan.SourceRow);
        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(1, editor.Result!.SucceededCount);
        Assert.Equal([CardA], c.Harness.Values(c.Company.JanKowalski, Attr.SerialNumber));
        Assert.Null(await c.DiscardQuestionAsync());
        Assert.False(editor.ExportCardListCommand.CanExecute(null));

        // Back drops the written scan: Jan has the card (D14).
        editor.BackToEditCommand.Execute(null);
        await c.ReadAgainAsync();
        Assert.False(c.Jan.HasScan);
        Assert.Equal(CardRowState.HasCard, c.Jan.State);
        Assert.Equal([CardA], c.Jan.CurrentValues);
    }

    [Fact]
    public async Task RetryFailed_PlansOnlyTheFailedRows_BySourceRow()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        c.Scan(CardC);
        await editor.PreviewCommand.ExecuteAsync(null);
        c.Session.FailNext(FakeOperationKind.Modify, c.Company.LukaszWisniewski, DirectoryErrorKind.AccessDenied);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(1, editor.Result!.FailedCount);
        Assert.Same(editor.RetryFailedCommand, editor.Status.Current.Action?.Command);

        // The retry checks the one failed row again – fresh values, the uniqueness search again – and says so in the line.
        var uniquenessSearches = c.Session.Operations.Count(IsUniquenessSearch);
        Task retry;
        using (var held = new HeldDirectoryCall(c.Session, IsPlanLookup))
        {
            retry = editor.RetryFailedCommand.ExecuteAsync(null);
            await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
            Assert.True(editor.Status.IsWorking);
            Assert.Equal("Batch.Status.Checking (0, 1)", editor.Status.Current.Log.ToString());
            held.Release();
            await retry.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        }

        Assert.Equal(uniquenessSearches + 1, c.Session.Operations.Count(IsUniquenessSearch));
        Assert.Equal(BatchEditorStep.Preview, editor.Step);
        var only = Assert.Single(editor.PreviewObjects);
        Assert.Equal(2, only.Plan.SourceRow);
        Assert.Equal(c.Company.LukaszWisniewski, only.Plan.DistinguishedName, ignoreCase: true);
        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(1, editor.Result!.SucceededCount);
        Assert.Equal([CardB], c.Harness.Values(c.Company.LukaszWisniewski, Attr.SerialNumber));
        Assert.Null(await c.DiscardQuestionAsync());
    }

    [Fact]
    public async Task RetryFailed_ThenUndo_TakesBackOnlyTheCardOfTheRetry()
    {
        // The chain of D14: execute with one person failing, Retry failed, execute, Undo – the undo is that of the last
        // results, so only the retried card goes, and it is a card not written again.
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        c.Scan(CardC);
        await editor.PreviewCommand.ExecuteAsync(null);
        c.Session.FailNext(FakeOperationKind.Modify, c.Company.LukaszWisniewski, DirectoryErrorKind.AccessDenied);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(2, editor.Result!.SucceededCount);
        Assert.Equal(1, editor.Result.FailedCount);

        await editor.RetryFailedCommand.ExecuteAsync(null);
        Assert.Equal(2, Assert.Single(editor.PreviewObjects).Plan.SourceRow);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(1, editor.Result!.SucceededCount);
        Assert.Equal([CardB], c.Harness.Values(c.Company.LukaszWisniewski, Attr.SerialNumber));
        Assert.Null(await c.DiscardQuestionAsync());

        editor.UndoCommand.Execute(null);
        Assert.True(editor.IsRollbackPreview);
        Assert.Equal(2, Assert.Single(editor.PreviewObjects).Plan.SourceRow);
        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(1, editor.Result!.SucceededCount);
        Assert.Equal([CardA], c.Harness.Values(c.Company.JanKowalski, Attr.SerialNumber));
        Assert.Empty(c.Harness.Values(c.Company.LukaszWisniewski, Attr.SerialNumber));
        Assert.Equal([CardC], c.Harness.Values(c.Company.MalgorzataWojcik, Attr.SerialNumber));
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());
    }

    [Fact]
    public async Task ACardThePlanFindsInTheDirectory_IsNoCardNotWritten_UntilALaterPlanSaysOtherwise()
    {
        // Another operator writes Jan's card while the walk runs: the walk does not know it (Scanned), the plan does – a no-op,
        // Already holds (D13). Nothing is lost when the window closes, so the question does not count it; the last plan decides.
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        c.Session.SetValues(c.Company.JanKowalski, Attr.SerialNumber, CardAReversedDecimal);
        Assert.Equal(CardRowState.Scanned, c.Jan.State);
        Assert.Equal("Discard 2 scanned cards that were not written?", await c.DiscardQuestionAsync());

        await editor.PreviewCommand.ExecuteAsync(null);
        Assert.True(editor.PreviewObjects.Single(o => o.Plan.SourceRow == 1).Plan.IsNoOp);
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());

        // The card is gone from the directory again: the next plan writes it, so it counts again.
        editor.BackToEditCommand.Execute(null);
        c.Session.SetValues(c.Company.JanKowalski, Attr.SerialNumber);
        await editor.PreviewCommand.ExecuteAsync(null);
        Assert.False(editor.PreviewObjects.Single(o => o.Plan.SourceRow == 1).Plan.IsNoOp);
        Assert.Equal("Discard 2 scanned cards that were not written?", await c.DiscardQuestionAsync());

        // Back in the directory, planned as a no-op and executed with Łukasz's card: nothing is left to ask about or export.
        editor.BackToEditCommand.Execute(null);
        c.Session.SetValues(c.Company.JanKowalski, Attr.SerialNumber, CardAReversedDecimal);
        await editor.PreviewCommand.ExecuteAsync(null);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(1, editor.Result!.SucceededCount);
        Assert.Null(await c.DiscardQuestionAsync());
        Assert.False(editor.ExportCardListCommand.CanExecute(null));

        // Another operator removes Jan's card after that plan: Back reads the people again, and the newer read decides – the
        // row is Scanned and counts again, the answer of the older plan does not outlive it.
        c.Session.SetValues(c.Company.JanKowalski, Attr.SerialNumber);
        editor.BackToEditCommand.Execute(null);
        await c.ReadAgainAsync();
        Assert.Equal(CardRowState.Scanned, c.Jan.State);
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());
        Assert.True(editor.ExportCardListCommand.CanExecute(null));
    }

    [Fact]
    public async Task ExportTheList_AfterAnExecution_LeavesOutTheWrittenCards()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        c.Scan(CardC);
        await editor.PreviewCommand.ExecuteAsync(null);
        c.Session.FailNext(FakeOperationKind.Modify, c.Company.LukaszWisniewski, DirectoryErrorKind.AccessDenied);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(1, editor.Result!.FailedCount);

        // The walk still has the three cards (Back has not dropped them); the export takes the one that was not written.
        Assert.Equal(3, c.Walk.CardsToWrite.Count);
        var path = Path.Combine(Path.GetTempPath(), $"admng-test-{Guid.NewGuid():N}.csv");
        try
        {
            c.Harness.Files.NextSavePath = path;
            await editor.ExportCardListCommand.ExecuteAsync(null);

            Assert.Equal(
                ["Person,Logon name,Card (serialNumber)", $"Łukasz Wiśniewski,{c.Lukasz.Login},{CardB}"],
                await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task BackAfterTheSessionEnded_ChangesNoRow()
    {
        // D14: after the session ended, Back changes no row – the written cards are not dropped (the values cannot be read
        // again to show them as Has a card), and they stay out of the question and the export.
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        await editor.PreviewCommand.ExecuteAsync(null);
        c.Session.FailNext(FakeOperationKind.Modify, c.Company.LukaszWisniewski, DirectoryErrorKind.AccessDenied);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(1, editor.Result!.FailedCount);
        await c.Harness.Sessions.DisconnectAsync();
        var operations = c.Session.Operations.Count;
        var read = editor.SourceRead;

        editor.BackToEditCommand.Execute(null);

        Assert.Equal(BatchEditorStep.Edit, editor.Step);
        Assert.Same(read, editor.SourceRead);
        Assert.Equal(operations, c.Session.Operations.Count);
        Assert.Equal(CardA, c.Jan.Scan?.Value);
        Assert.Equal(CardRowState.Scanned, c.Jan.State);
        Assert.Equal(CardB, c.Lukasz.Scan?.Value);
        Assert.Equal(CardRowState.Scanned, c.Lukasz.State);
        Assert.Equal("Last: 0BB2C3D4 → Łukasz Wiśniewski (2 of 4)", c.Walk.LastText);
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());
    }

    [Fact]
    public async Task ExportTheList_AnnouncesItsState_DuringAndAfterAPartlyFailedExecution()
    {
        // A bound button follows CanExecuteChanged only: the state it was last told must be the command's state.
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        var export = editor.ExportCardListCommand;
        await c.Harness.Settings.UpdateAsync(s => s.BatchMaxParallelism = 1, TestContext.Current.CancellationToken);
        c.Scan(CardA);
        c.Scan(CardB);
        await editor.PreviewCommand.ExecuteAsync(null);
        var announced = export.CanExecute(null);
        export.CanExecuteChanged += (_, _) => announced = export.CanExecute(null);
        Assert.True(announced);
        c.Session.FailNext(FakeOperationKind.Modify, c.Company.LukaszWisniewski, DirectoryErrorKind.AccessDenied);
        using var held = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        var hold = 1;
        c.Session.BeforeOperation = operation =>
        {
            if (operation.IsWrite && Interlocked.Exchange(ref hold, 0) == 1)
            {
                held.Release();
                release.Wait(TestContext.Current.CancellationToken);
            }
        };
        Task execution;
        try
        {
            execution = editor.ExecuteCommand.ExecuteAsync(null);
            Assert.True(await held.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

            // Both cards are being written: nothing to export, and the button was told so.
            Assert.False(export.CanExecute(null));
            Assert.False(announced);
        }
        finally
        {
            release.Set();
        }

        await execution.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        c.Session.BeforeOperation = null;

        // Łukasz's card failed: it can be exported, and the button was told so after the run.
        Assert.Equal(1, editor.Result!.FailedCount);
        Assert.True(export.CanExecute(null));
        Assert.True(announced);
    }

    [Fact]
    public async Task BackAfterTheResults_DropsTheWrittenCards_AndTheWalkReadsTheValuesAgain()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        c.Scan(CardC);
        await editor.PreviewCommand.ExecuteAsync(null);
        c.Session.FailNext(FakeOperationKind.Modify, c.Company.LukaszWisniewski, DirectoryErrorKind.AccessDenied);
        await editor.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());

        editor.BackToEditCommand.Execute(null);
        await c.ReadAgainAsync();

        // Executed cards are Has a card (D14); the failed one keeps its scan, and Undo last scan reaches only it.
        Assert.Equal(BatchEditorStep.Edit, editor.Step);
        Assert.True(c.Walk.IsShown);
        Assert.False(c.Jan.HasScan);
        Assert.Equal(CardRowState.HasCard, c.Jan.State);
        Assert.Equal([CardA], c.Jan.CurrentValues);
        Assert.False(c.Malgorzata.HasScan);
        Assert.Equal(CardRowState.HasCard, c.Malgorzata.State);
        Assert.Equal(CardB, c.Lukasz.Scan?.Value);
        Assert.Equal(CardRowState.Scanned, c.Lukasz.State);
        Assert.Equal("Last: 0BB2C3D4 → Łukasz Wiśniewski (2 of 4)", c.Walk.LastText);
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());

        // Preview again plans the card that was not written only.
        await editor.PreviewCommand.ExecuteAsync(null);
        var only = Assert.Single(editor.PreviewObjects);
        Assert.Equal(2, only.Plan.SourceRow);

        editor.BackToEditCommand.Execute(null);
        c.Walk.UndoLastScanCommand.Execute(null);
        Assert.False(c.Lukasz.HasScan);
        Assert.Null(c.Walk.LastText);
        Assert.False(c.Walk.UndoLastScanCommand.CanExecute(null));
    }

    [Fact]
    public async Task BackFromAPreviewWithoutAnExecution_DoesNotReadAgain()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        await editor.PreviewCommand.ExecuteAsync(null);
        var reads = c.Session.Operations.Count(IsPeopleRead);
        var read = editor.SourceRead;

        editor.BackToEditCommand.Execute(null);

        // A read of the people would start at once (its values are unknown until it ends) and reach the directory only on
        // another thread: the walk still trusts its values, and the window's source read is the one before.
        Assert.True(c.Walk.ArePeopleRead);
        Assert.Same(read, editor.SourceRead);
        Assert.Equal(reads, c.Session.Operations.Count(IsPeopleRead));
        Assert.Equal(CardA, c.Jan.Scan?.Value);
        Assert.Equal("Last: 04A1B2C3 → Jan Kowalski (1 of 4)", c.Walk.LastText);
    }

    // ---- The close question of the cards not written (D14) ---------------------------------------------------------------

    [Fact]
    public async Task Closing_WithoutScannedCards_AsksNothing()
    {
        using var c = await CardEditorHarness.CreateAsync();

        Assert.Null(await c.DiscardQuestionAsync());
        Assert.Empty(c.Dialogs.Shown);
    }

    [Fact]
    public async Task Closing_WithCardsNotWritten_AsksToDiscardThem_AndOffersTheExport()
    {
        using var c = await CardEditorHarness.CreateAsync();
        c.Scan(CardA);
        c.Scan(CardB);
        var window = new TestWindowHost(c.Editor);

        // No: the window stays.
        c.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.No);
        Assert.False(await window.CloseByTitleBarAsync());
        var (title, message, alternative, destructive) = Assert.Single(c.Dialogs.AlternativeQuestions);
        Assert.Equal("Assign cards – 4 people", title);
        Assert.Equal("Discard 2 scanned cards that were not written?", message);
        Assert.Equal("Export the list first", alternative);
        Assert.True(destructive);

        // Export the list first, and the save is cancelled: nothing is written, the window stays.
        c.Harness.Files.NextSavePath = null;
        c.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.Alternative);
        Assert.False(await window.CloseByTitleBarAsync());
        Assert.False(window.IsClosed);

        // Yes: the window closes, and the walk with its cards is dropped.
        c.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.Yes);
        Assert.True(await window.CloseByTitleBarAsync());
        Assert.True(c.Editor.IsDisposed);
        Assert.Empty(c.Walk.Rows);
    }

    [Fact]
    public async Task ExportTheListFirst_WritesTheCardsNotWritten_ThenTheWindowCloses()
    {
        using var c = await CardEditorHarness.CreateAsync();
        c.Scan(CardA);
        c.Scan(CardB);
        var window = new TestWindowHost(c.Editor);
        var (jan, lukasz) = (c.Jan.Login, c.Lukasz.Login);
        var path = Path.Combine(Path.GetTempPath(), $"admng-test-{Guid.NewGuid():N}.csv");
        try
        {
            c.Harness.Files.NextSavePath = path;
            c.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.Alternative);

            Assert.True(await window.CloseByTitleBarAsync());

            Assert.Equal(
                ["Person,Logon name,Card (serialNumber)", $"Jan Kowalski,{jan},{CardA}", $"Łukasz Wiśniewski,{lukasz},{CardB}"],
                await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken));
            Assert.StartsWith("cards-", c.Harness.Files.LastDefaultFileName, StringComparison.Ordinal);
            var saved = Assert.Single(c.Harness.Notifications.Items);
            Assert.Equal(
                $"Saved {Path.GetFileName(path)}. The file holds card values. Keep it as safe as the data of the badge system.", saved.Message);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ACardThePersonAlreadyHolds_IsNotACardToWrite()
    {
        using var c = await CardEditorHarness.CreateAsync(
            settings: s => s.IncludePeopleWithCard = true,
            seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, CardAReversedDecimal));
        c.Scan(CardA);
        Assert.Equal(CardRowState.AlreadyHolds, c.Jan.State);

        Assert.Null(await c.DiscardQuestionAsync());
        Assert.False(c.Editor.ExportCardListCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheCardOfASkippedPerson_IsNotACardToWrite()
    {
        // Skip keeps the card for Unskip (D3), but it is not planned, so there is nothing to lose by closing.
        using var c = await CardEditorHarness.CreateAsync();
        c.Scan(CardA);
        c.Walk.MakeCurrentCommand.Execute(c.Jan);
        c.Walk.SkipCommand.Execute(null);
        Assert.Equal(CardA, c.Jan.Scan?.Value);
        Assert.Equal(CardRowState.Skipped, c.Jan.State);

        Assert.Null(await c.DiscardQuestionAsync());
        Assert.False(c.Editor.ExportCardListCommand.CanExecute(null));
        Assert.False(c.Editor.PreviewCommand.CanExecute(null));
    }

    // ---- The end of the session (D14) ------------------------------------------------------------------------------------

    [Fact]
    public async Task WhenTheSessionEnds_TheRowsStay_ScanningStops_AndTheListCanBeExported()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        Assert.True(editor.ExportCardListCommand.CanExecute(null));

        await c.Harness.Sessions.DisconnectAsync();

        Assert.True(editor.IsSessionEnded);
        Assert.True(c.Walk.IsSessionEnded);
        Assert.Equal(L.Cards.SessionEndedNote, c.Walk.Note?.Key);
        Assert.Equal(CardA, c.Jan.Scan?.Value);
        Assert.Equal(CardB, c.Lukasz.Scan?.Value);
        Assert.False(editor.PreviewCommand.CanExecute(null));
        c.Scan(CardC);
        Assert.False(c.Malgorzata.HasScan);
        Assert.True(editor.ExportCardListCommand.CanExecute(null));

        var path = Path.Combine(Path.GetTempPath(), $"admng-test-{Guid.NewGuid():N}.csv");
        try
        {
            c.Harness.Files.NextSavePath = path;
            await editor.ExportCardListCommand.ExecuteAsync(null);

            var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
            Assert.Equal(["Person,Logon name,Card (serialNumber)", $"Jan Kowalski,{c.Jan.Login},{CardA}", $"Łukasz Wiśniewski,{c.Lukasz.Login},{CardB}"], lines);
            Assert.False(string.IsNullOrEmpty(c.Jan.Login));
        }
        finally
        {
            File.Delete(path);
        }

        // The export rescues the cards, it does not write them: closing still asks.
        Assert.Equal("Discard 2 scanned cards that were not written?", await c.DiscardQuestionAsync());
    }

    [Fact]
    public async Task ASessionThatEndsWhileApplyOfAnotherAttributeReadsItsValues_CountsAndExportsTheCardsForThatAttribute()
    {
        // Jan holds card A in serialNumber (reversed decimal): Already holds, nothing to write. Under employeeNumber that is not
        // known – the rows keep the old attribute's values when the session ends during the read of the new one's (D14).
        using var c = await CardEditorHarness.CreateAsync(
            settings: s => s.IncludePeopleWithCard = true,
            seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, CardAReversedDecimal));
        c.Scan(CardA);
        c.Scan(CardB);
        Assert.Equal(CardRowState.AlreadyHolds, c.Jan.State);
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());

        c.Walk.OpenSettingsCommand.Execute(null);
        var pane = c.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(a => a.LdapName == Attr.EmployeeNumber);
        Task apply;
        using (var held = new HeldDirectoryCall(c.Session, IsPeopleRead))
        {
            apply = c.Walk.ApplySettingsCommand.ExecuteAsync(null);
            await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
            await c.Harness.Sessions.DisconnectAsync();
            held.Release();
            await apply.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        }

        Assert.True(c.Walk.IsSessionEnded);
        Assert.Equal(Attr.EmployeeNumber, c.Walk.Attribute);
        Assert.False(c.Walk.ArePeopleRead);
        Assert.Equal([CardAReversedDecimal], c.Jan.CurrentValues);
        Assert.Equal(CardRowState.AlreadyHolds, c.Jan.State);

        // Both cards are cards to write into employeeNumber: the question counts both, and the export names that attribute.
        Assert.Equal("Discard 2 scanned cards that were not written?", await c.DiscardQuestionAsync());
        var path = Path.Combine(Path.GetTempPath(), $"admng-test-{Guid.NewGuid():N}.csv");
        try
        {
            c.Harness.Files.NextSavePath = path;
            await c.Editor.ExportCardListCommand.ExecuteAsync(null);

            Assert.Equal(
                ["Person,Logon name,Card (employeeNumber)", $"Jan Kowalski,{c.Jan.Login},{CardA}", $"Łukasz Wiśniewski,{c.Lukasz.Login},{CardB}"],
                await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // ---- Closing during an execution: three answers (D-A, D14) ---------------------------------------------------------------

    [Fact]
    public async Task ClosingDuringAnExecution_ContinueInTheBackground_AsksOnlyAboutTheCardsOutsideThePlan_AndTheCardsAreWritten()
    {
        // Łukasz's card is In use (Paweł holds it): an error of the plan, so it is not executed.
        using var c = await CardEditorHarness.CreateAsync(seed: h => CardWalkHarness.Cards(h, h.Company.PawelLewandowski, CardB));
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        Assert.Equal(CardRowState.InUse, c.Lukasz.State);
        await editor.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(1, editor.ErrorCount);
        var window = new TestWindowHost(editor);
        c.Dialogs.CloseAnswers.Enqueue(CloseAnswer.CloseAndContinue);
        c.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.Yes);
        using var held = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        c.Session.BeforeOperation = operation =>
        {
            if (operation.IsWrite)
            {
                held.Release();
                release.Wait(TestContext.Current.CancellationToken);
            }
        };
        Task execution;
        try
        {
            execution = editor.ExecuteCommand.ExecuteAsync(null);
            Assert.True(await held.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

            Assert.True(await window.CloseByTitleBarAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
            var question = Assert.Single(c.Dialogs.CloseQuestions);
            Assert.True(question.CanContinue);
            // Łukasz's object was skipped already (an error of the plan); Jan's card is on its way.
            Assert.Equal(
                c.Harness.Localizer.Format(L.CloseWork.Changes, "Executing “Assign cards (serialNumber)” in contoso.test: 1 of 2…"),
                question.Message);

            // The card being written is not asked about; the one the plan could not take is.
            Assert.Equal("Discard 1 scanned card that was not written?", Assert.Single(c.Dialogs.AlternativeQuestions).Message);
            Assert.True(editor.IsDisposed);
        }
        finally
        {
            release.Set();
        }

        await execution.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        c.Session.BeforeOperation = null;
        Assert.Equal([CardA], c.Harness.Values(c.Company.JanKowalski, Attr.SerialNumber));
        Assert.Empty(c.Harness.Values(c.Company.LukaszWisniewski, Attr.SerialNumber));
        Assert.Null(editor.Result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ClosingDuringAnExecution_ContinueInTheBackground_ThenNoAtTheCardsQuestion_KeepsTheWindowAndItsRun(bool exportCancelled)
    {
        // D-A: the window's own question comes before the run leaves the window. No – or Export the list first with the save
        // cancelled – keeps the window, and the run with it: its results come back to the window.
        using var c = await CardEditorHarness.CreateAsync(seed: h => CardWalkHarness.Cards(h, h.Company.PawelLewandowski, CardB));
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        await editor.PreviewCommand.ExecuteAsync(null);
        var window = new TestWindowHost(editor);
        c.Dialogs.CloseAnswers.Enqueue(CloseAnswer.CloseAndContinue);
        if (exportCancelled)
        {
            c.Harness.Files.NextSavePath = null;
            c.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.Alternative);
        }
        else
        {
            c.Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.No);
        }

        using var held = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        c.Session.BeforeOperation = operation =>
        {
            if (operation.IsWrite)
            {
                held.Release();
                release.Wait(TestContext.Current.CancellationToken);
            }
        };
        Task execution;
        ActivityViewModel activity;
        try
        {
            execution = editor.ExecuteCommand.ExecuteAsync(null);
            Assert.True(await held.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
            activity = editor.CurrentActivity!;

            Assert.False(await window.CloseByTitleBarAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

            Assert.True(Assert.Single(c.Dialogs.CloseQuestions).CanContinue);
            Assert.Equal("Discard 1 scanned card that was not written?", Assert.Single(c.Dialogs.AlternativeQuestions).Message);
            Assert.False(window.IsClosed);
            Assert.False(editor.IsDisposed);
            Assert.True(activity.IsRunning);
            Assert.False(activity.IsCancelling);
            Assert.False(activity.HasLeftWindow);
        }
        finally
        {
            release.Set();
        }

        await execution.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        c.Session.BeforeOperation = null;

        // The results are the window's: Jan's card is written, Łukasz's (In use) is still a card not written.
        Assert.False(activity.HasLeftWindow);
        Assert.Equal(BatchEditorStep.Results, editor.Step);
        Assert.Equal(1, editor.Result!.SucceededCount);
        Assert.Equal([CardA], c.Harness.Values(c.Company.JanKowalski, Attr.SerialNumber));
        Assert.Equal("Discard 1 scanned card that was not written?", await c.DiscardQuestionAsync());
    }

    [Fact]
    public async Task StopAndClose_FinishesTheCardInProgress_AndClosesAfterTheEnd()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        await c.Harness.Settings.UpdateAsync(s => s.BatchMaxParallelism = 1, TestContext.Current.CancellationToken);
        c.Scan(CardA);
        c.Scan(CardB);
        c.Scan(CardC);
        await editor.PreviewCommand.ExecuteAsync(null);
        var window = new TestWindowHost(editor);
        c.Dialogs.CloseAnswers.Enqueue(CloseAnswer.StopAndClose);
        using var held = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        var hold = 1;
        c.Session.BeforeOperation = operation =>
        {
            if (operation.IsWrite && Interlocked.Exchange(ref hold, 0) == 1)
            {
                held.Release();
                release.Wait(TestContext.Current.CancellationToken);
            }
        };
        Task execution;
        Task<bool> closing;
        try
        {
            execution = editor.ExecuteCommand.ExecuteAsync(null);
            Assert.True(await held.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
            closing = window.CloseByTitleBarAsync();
            Assert.True(Assert.Single(c.Dialogs.CloseQuestions).CanContinue);
            Assert.Equal("Stopping…", editor.Status.Current.Message);
            Assert.False(window.IsClosed);
        }
        finally
        {
            release.Set();
        }

        Assert.True(await closing.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
        await execution.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        c.Session.BeforeOperation = null;

        // Every card was in the plan being executed: no question about cards not written; the Stop is the operator's answer.
        Assert.True(window.IsClosed);
        Assert.Empty(c.Dialogs.AlternativeQuestions);
        Assert.Equal([CardA], c.Harness.Values(c.Company.JanKowalski, Attr.SerialNumber));
        Assert.Empty(c.Harness.Values(c.Company.LukaszWisniewski, Attr.SerialNumber));
    }

    [Fact]
    public async Task DontClose_DuringAnExecution_KeepsTheWindow_AndItsResults()
    {
        using var c = await CardEditorHarness.CreateAsync();
        var editor = c.Editor;
        c.Scan(CardA);
        c.Scan(CardB);
        await editor.PreviewCommand.ExecuteAsync(null);
        var window = new TestWindowHost(editor);
        c.Dialogs.CloseAnswers.Enqueue(CloseAnswer.KeepOpen);
        using var held = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        var hold = 1;
        c.Session.BeforeOperation = operation =>
        {
            if (operation.IsWrite && Interlocked.Exchange(ref hold, 0) == 1)
            {
                held.Release();
                release.Wait(TestContext.Current.CancellationToken);
            }
        };
        Task execution;
        try
        {
            execution = editor.ExecuteCommand.ExecuteAsync(null);
            Assert.True(await held.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
            Assert.False(await window.CloseByTitleBarAsync().WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
            Assert.True(Assert.Single(c.Dialogs.CloseQuestions).CanContinue);
        }
        finally
        {
            release.Set();
        }

        await execution.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        c.Session.BeforeOperation = null;
        Assert.False(window.IsClosed);
        Assert.Empty(c.Dialogs.AlternativeQuestions);
        Assert.Equal(BatchEditorStep.Results, editor.Step);
        Assert.Equal(2, editor.Result!.SucceededCount);

        // Every card was written: the window closes without the question.
        Assert.True(await window.CloseByTitleBarAsync());
        Assert.Empty(c.Dialogs.AlternativeQuestions);
    }

    // ---- Dispose ---------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Dispose_DropsTheWalkAndItsCards()
    {
        var c = await CardEditorHarness.CreateAsync();
        c.Scan(CardA);

        c.Editor.Dispose();

        Assert.Empty(c.Walk.Rows);
        Assert.Null(c.Walk.LastText);
        Assert.False(c.Editor.ExportCardListCommand.CanExecute(null));
    }
}
