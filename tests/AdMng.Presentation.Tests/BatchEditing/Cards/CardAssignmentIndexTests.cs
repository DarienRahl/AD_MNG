using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.GroupPolicy;
using AdMng.Presentation.Tests.Infrastructure;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The cards already assigned in the domain (design note docs/dev/phase3-card-assignment.md D12) as the walk reads and uses
/// them: In use with the stored value and the reading, Checking… turning In use with the late-conflict note and the
/// attention tone, a failed or stopped read giving Not checked and Retry, the read of the people with Stop and Retry, and the
/// photo of the current and the next person.
/// </summary>
public sealed class CardAssignmentIndexTests
{
    private const string CardA = "04A1B2C3";
    private const string CardB = "0BB2C3D4";

    private static bool IsIndexRead(FakeOperation operation) =>
        operation.Kind == FakeOperationKind.Search && operation.Search!.Filter.Contains("objectCategory", StringComparison.OrdinalIgnoreCase);

    private static bool IsPeopleRead(FakeOperation operation) =>
        operation.Kind == FakeOperationKind.Search && operation.Search!.Filter.Contains("distinguishedName", StringComparison.OrdinalIgnoreCase);

    // Paweł (not a person of the walk) holds 04A1B2C3 as the reversed decimal many access systems print on the card.
    private static void PawelHoldsCardA(B2Harness harness) =>
        CardWalkHarness.Cards(harness, harness.Company.PawelLewandowski, "3283263748");

    [Fact]
    public async Task ACardOfAnotherPerson_IsInUse_WithTheStoredValueAndTheReading()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA);

        w.Scan(CardA);

        Assert.Equal(CardRowState.InUse, w.Jan.State);
        Assert.Equal(CardCheckKind.InUse, w.Jan.Check.Kind);
        Assert.Equal("Paweł Lewandowski", w.Jan.Check.Holder!.Holder.Name);
        Assert.Equal("This card is assigned to Paweł Lewandowski (serialNumber, stored as 3283263748 – decimal, reversed)", w.Walk.Note?.Text);
        Assert.Equal(CardNoteKind.Error, w.Walk.Note?.Kind);
        Assert.Equal([ScanTone.Attention], w.Feedback.Tones);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.True(w.Walk.CanPreview);
        Assert.Equal("4 people: 1 card scanned, 1 needs attention, 3 left", w.Walk.Status.Current.Message);

        w.Walk.SelectedRow = w.Jan;
        var details = w.Walk.Details!;
        Assert.Equal("Paweł Lewandowski", details.Holder);
        Assert.Equal(w.Company.PawelLewandowski, details.HolderDn);
        Assert.Equal("3283263748", details.StoredValue);
        Assert.Equal("decimal, reversed", details.Reading);
        Assert.True(w.Walk.OpenHolderCommand.CanExecute(null));
        await w.Walk.OpenHolderCommand.ExecuteAsync(null);
        Assert.Contains(w.Company.PawelLewandowski, w.Harness.Dialogs.PropertiesShown);
    }

    [Fact]
    public async Task ACardStoredInLowerCaseWithDashes_IsFoundToo_EvenWhereTheDirectoryMatchesCaseExactly()
    {
        using var w = await CardWalkHarness.CreateAsync(
            seed: h => CardWalkHarness.Cards(h, h.Company.PawelLewandowski, "04-a1-b2-c3"), caseExactSerialNumber: true);

        w.Scan(CardA);

        Assert.Equal(CardRowState.InUse, w.Jan.State);
        Assert.Equal("04-a1-b2-c3", w.Jan.Check.Holder!.StoredValue);
        Assert.Equal("hex", w.Jan.Check.Holder.Reading);
    }

    [Fact]
    public async Task ThePersonsOwnCard_IsNoConflict()
    {
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.IncludePeopleWithCard = true, seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "3283263748"));

        w.Scan(CardA);

        Assert.Equal(CardRowState.AlreadyHolds, w.Jan.State);
        Assert.Equal(CardCheckKind.Free, w.Jan.Check.Kind);
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);
    }

    [Fact]
    public async Task ACardScannedWhileTheIndexIsRead_IsChecking_ThenALateConflict()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA, initialize: false);
        using var held = new HeldDirectoryCall(w.Session, IsIndexRead);
        await w.Walk.InitializeAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        w.Scan(CardA);

        Assert.Equal(CardIndexState.Reading, w.Walk.IndexState);
        Assert.Equal(CardRowState.Checking, w.Jan.State);
        Assert.Equal("Checking…", w.Jan.StateText);
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);
        Assert.True(w.Walk.CanPreview);
        Assert.Empty(w.Walk.LateConflicts);

        held.Release();
        await w.IndexReadAsync();

        Assert.Equal(CardRowState.InUse, w.Jan.State);
        var conflict = Assert.Single(w.Walk.LateConflicts);
        Assert.Same(w.Jan, conflict.Row);
        Assert.Equal("The card of Jan Kowalski (row 1) is already assigned to Paweł Lewandowski", conflict.Text);
        Assert.Equal([ScanTone.Accepted, ScanTone.Attention], w.Feedback.Tones);
        Assert.Contains("1 needs attention", w.Walk.Status.Current.Message, StringComparison.Ordinal);

        w.Walk.GoToRowCommand.Execute(conflict);
        Assert.Same(w.Jan, w.Walk.SelectedRow);
        Assert.Single(w.Walk.LateConflicts);
        w.Walk.DismissConflictCommand.Execute(conflict);
        Assert.Empty(w.Walk.LateConflicts);
        Assert.Equal(CardRowState.InUse, w.Jan.State);
    }

    [Fact]
    public async Task ALateConflict_AndTheInUseNote_FollowTheLanguage()
    {
        // Paweł holds card A, Żaneta card B: A is a late conflict of Jan, B the In use note of Łukasz.
        using var w = await CardWalkHarness.CreateAsync(
            seed: h =>
            {
                PawelHoldsCardA(h);
                CardWalkHarness.Cards(h, h.Company.ZanetaSzymanska, CardB);
            },
            initialize: false);
        using (var held = new HeldDirectoryCall(w.Session, IsIndexRead))
        {
            await w.Walk.InitializeAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
            await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
            w.Scan(CardA);
            held.Release();
            await w.IndexReadAsync();
        }

        w.Scan(CardB);
        Assert.Equal(CardRowState.InUse, w.Lukasz.State);
        Assert.Equal(L.Cards.InUseNote, w.Walk.Note?.Key);
        var conflict = Assert.Single(w.Walk.LateConflicts);

        w.Harness.Localizer.SetCulture(System.Globalization.CultureInfo.GetCultureInfo("pl-PL"));

        // The conflict is the same one (Go to row, Dismiss), in the new language.
        var rebuilt = Assert.Single(w.Walk.LateConflicts);
        Assert.Same(conflict.Row, rebuilt.Row);
        Assert.Equal("Karta osoby Jan Kowalski (wiersz 1) jest już przypisana do: Paweł Lewandowski", rebuilt.Text);
        Assert.StartsWith("Ta karta jest przypisana do: Żaneta Szymańska (serialNumber, zapisana jako 0BB2C3D4 – ", w.Walk.Note?.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedIndexRead_GivesNotChecked_AndRetryChecksAgain()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA, initialize: false);
        var fail = true;
        w.Session.BeforeOperation = op =>
        {
            if (fail && IsIndexRead(op))
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The server is down.");
            }
        };
        await w.InitializeAsync();

        Assert.Equal(CardIndexState.Failed, w.Walk.IndexState);
        w.Scan(CardA);
        Assert.Equal(CardRowState.NotChecked, w.Jan.State);
        Assert.Equal("Not checked", w.Jan.StateText);
        var status = w.Walk.Status.Current;
        Assert.Equal(PageStatusKind.Error, status.Kind);
        Assert.StartsWith("Could not read the cards already assigned", status.Message, StringComparison.Ordinal);
        Assert.Equal("Retry", status.Action?.Label);
        Assert.Same(w.Walk.RetryReadCommand, status.Action?.Command);
        Assert.True(w.Walk.CanPreview);

        fail = false;
        await w.Walk.RetryReadCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.Equal(CardIndexState.Ready, w.Walk.IndexState);
        Assert.Equal(CardRowState.InUse, w.Jan.State);
        Assert.Equal(PageStatusKind.Idle, w.Walk.Status.Current.Kind);
    }

    [Fact]
    public async Task AFailedReadOfThePeople_FollowsTheLanguage_WithItsRetry()
    {
        // The lasting failure of a read is built again in a new UI language, its error and Retry included (D15).
        using var w = await CardWalkHarness.CreateAsync(initialize: false);
        w.Session.BeforeOperation = op =>
        {
            if (IsPeopleRead(op))
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The server is down.");
            }
        };
        await w.InitializeAsync();
        Assert.Equal(PageStatusKind.Error, w.Walk.Status.Current.Kind);
        Assert.StartsWith("Could not read the people", w.Walk.Status.Current.Message, StringComparison.Ordinal);

        w.Harness.Localizer.SetCulture(System.Globalization.CultureInfo.GetCultureInfo("pl-PL"));

        var status = w.Walk.Status.Current;
        Assert.Equal(PageStatusKind.Error, status.Kind);
        Assert.StartsWith("Nie udało się odczytać osób", status.Message, StringComparison.Ordinal);
        Assert.Contains("Wybierz Ponów, aby spróbować ponownie.", status.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Press Retry", status.Message, StringComparison.Ordinal);
        Assert.Equal("Ponów", status.Action?.Label);
        Assert.Same(w.Walk.RetryReadCommand, status.Action?.Command);
    }

    [Fact]
    public async Task StoppingTheIndexRead_GivesNotChecked_AndRetry()
    {
        using var w = await CardWalkHarness.CreateAsync(initialize: false);
        using var held = new HeldDirectoryCall(w.Session, IsIndexRead);
        await w.Walk.InitializeAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        w.Scan(CardA);
        var seen = new StatusRecorder(w.Walk.Status);

        w.Walk.Status.CancelCommand.Execute(null);
        await w.IndexReadAsync();

        Assert.Equal(CardIndexState.Failed, w.Walk.IndexState);
        Assert.Equal(CardRowState.NotChecked, w.Jan.State);
        Assert.Equal(
            [(PageStatusKind.Working, "Stopping…"), (PageStatusKind.Attention, "Reading the cards already assigned was stopped – the scans are not checked")],
            seen.Plain);
        Assert.Same(w.Walk.RetryReadCommand, w.Walk.Status.Current.Action?.Command);
        held.Release();
    }

    [Fact]
    public async Task WhenTheSessionEnds_TheIndexIsDropped_AndTheCheckedRowsKeepTheirCheck()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA);
        w.Scan(CardA);
        w.Scan(CardB);
        Assert.True(w.Walk.HasIndex);

        w.Walk.EndSession();

        Assert.False(w.Walk.HasIndex);
        Assert.Equal(CardIndexState.Ready, w.Walk.IndexState);
        Assert.Equal(CardRowState.InUse, w.Jan.State);
        Assert.Equal("Paweł Lewandowski", w.Jan.Check.Holder!.Holder.Name);
        Assert.Equal(CardRowState.Scanned, w.Lukasz.State);
    }

    [Theory]
    [InlineData("apply")]
    [InlineData("offer")]
    [InlineData("confirm")]
    public async Task WhenTheSessionEndsWhileTheSettingsAreSaved_TheCheckedRowsKeepTheirCheck(string save)
    {
        // The store raises Changed inside the save: the session ends while Apply, a format offer or Confirm and start awaits
        // it, and nothing after the save may check the rows against the dropped index (D14).
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA);
        w.Scan(CardA);
        w.Scan(CardB);
        var ended = false;
        w.Harness.Settings.Changed += (_, _) =>
        {
            if (!ended)
            {
                ended = true;
                w.Walk.EndSession();
            }
        };

        switch (save)
        {
            case "apply":
                w.Walk.OpenSettingsCommand.Execute(null);
                w.Walk.SettingsPane!.OutputEncoding = CardOutputEncoding.Decimal;
                await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
                break;
            case "offer":
                await w.Walk.EndLinesAfterPauseCommand.ExecuteAsync(null);
                break;
            default:
                w.Walk.CheckReaderCommand.Execute(null);
                w.Walk.KeepMySettingsCommand.Execute(null);
                await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);
                break;
        }

        Assert.True(ended);
        Assert.True(w.Walk.IsSessionEnded);
        Assert.Equal(CardRowState.InUse, w.Jan.State);
        Assert.Equal("Paweł Lewandowski", w.Jan.Check.Holder!.Holder.Name);
        Assert.Equal(CardRowState.Scanned, w.Lukasz.State);
    }

    [Fact]
    public async Task WhenTheSessionEndsAfterAFailedRead_ItsRetryIsNoLongerOffered()
    {
        using var w = await CardWalkHarness.CreateAsync(initialize: false);
        w.Session.BeforeOperation = op =>
        {
            if (IsIndexRead(op))
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The server is down.");
            }
        };
        await w.InitializeAsync();
        Assert.Same(w.Walk.RetryReadCommand, w.Walk.Status.Current.Action?.Command);

        w.Walk.EndSession();

        Assert.Null(w.Walk.Status.Current.Action);
        Assert.NotEqual(PageStatusKind.Error, w.Walk.Status.Current.Kind);
    }

    [Fact]
    public async Task WhenTheSessionEndsBeforeAFailedReadOfThePeopleResumes_ItWritesNothing()
    {
        // The usual order when the DC dies: the read fails on a pool thread while the end of the session already waits on the
        // UI thread, so the failure resumes after EndSession. It must not put back an error with a Retry that cannot run (D14).
        using var w = await CardWalkHarness.CreateAsync(initialize: false);
        using var failing = new ManualResetEventSlim();
        w.Session.BeforeOperation = op =>
        {
            if (IsPeopleRead(op))
            {
                failing.Wait(CardWalkHarness.Limit);
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The server is down.");
            }
        };
        using var ui = new QueuedSynchronizationContext();
        var initializing = ui.Start(w.Walk.InitializeAsync);
        failing.Set();
        Assert.True(ui.WaitForCallback(CardWalkHarness.Limit));

        w.Walk.EndSession();
        Assert.Null(w.Walk.Status.Current.Action);
        ui.RunUntil(initializing, CardWalkHarness.Limit);

        Assert.True(w.Walk.IsSessionEnded);
        Assert.Null(w.Walk.Status.Current.Action);
        Assert.NotEqual(PageStatusKind.Error, w.Walk.Status.Current.Kind);
        Assert.Equal(CardIndexState.Failed, w.Walk.IndexState);
        Assert.Equal(L.Cards.SessionEndedNote, w.Walk.Note?.Key);
    }

    [Fact]
    public async Task WhenTheSessionEndsWhileTheIndexIsRead_TheScannedRowsAreNotChecked()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA, initialize: false);
        using var held = new HeldDirectoryCall(w.Session, IsIndexRead);
        await w.Walk.InitializeAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        w.Scan(CardA);
        Assert.Equal(CardRowState.Checking, w.Jan.State);

        w.Walk.EndSession();
        await w.IndexReadAsync();

        Assert.False(w.Walk.HasIndex);
        Assert.Equal(CardIndexState.Failed, w.Walk.IndexState);
        Assert.Equal(CardRowState.NotChecked, w.Jan.State);
        Assert.Empty(w.Walk.LateConflicts);
        held.Release();
        Assert.Equal(CardRowState.NotChecked, w.Jan.State);
    }

    [Fact]
    public async Task TheReadOfThePeople_CanBeStopped_AndRetried()
    {
        using var w = await CardWalkHarness.CreateAsync(initialize: false);
        using var held = new HeldDirectoryCall(w.Session);
        var initializing = w.Walk.InitializeAsync();
        await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        Assert.Equal(PageStatusKind.Working, w.Walk.Status.Current.Kind);
        Assert.Equal("Reading the people: 0 of 4", w.Walk.Status.Current.Message);
        Assert.Equal("Cards.ReadingPeople (0, 4)", w.Walk.Status.Current.Log.ToString());

        w.Walk.Status.CancelCommand.Execute(null);
        await initializing.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        Assert.False(w.Walk.ArePeopleRead);
        Assert.False(w.Walk.IsReadingPeople);
        Assert.Equal(PageStatusKind.Attention, w.Walk.Status.Current.Kind);
        Assert.Equal("Reading the people was stopped", w.Walk.Status.Current.Message);
        w.Scan(CardA);
        Assert.Equal(L.Cards.RejectReading, w.Walk.Note?.Key);

        held.Release();
        await w.Walk.RetryReadCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.True(w.Walk.ArePeopleRead);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.Equal("4 people: 0 cards scanned, 4 left", w.Walk.Status.Current.Message);
    }

    [Fact]
    public async Task WhileTheValuesOfAnotherAttributeAreRead_TheScannedCardsAreChecking()
    {
        // Paweł holds the card in serialNumber, not in employeeNumber: the old check must not name the new attribute (D12).
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA);
        w.Scan(CardA);
        Assert.Equal(CardRowState.InUse, w.Jan.State);
        await w.Walk.PhotoRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        using var held = new HeldDirectoryCall(w.Session, IsPeopleRead);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeNumber);

        var applying = w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        Assert.Equal(CardRowState.Checking, w.Jan.State);
        w.Walk.SelectedRow = w.Jan;
        Assert.Equal("The cards already assigned are still being read", w.Walk.Details?.Text);
        Assert.Null(w.Walk.Details?.Holder);
        held.Release();
        await applying.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await w.IndexReadAsync();
        Assert.Equal(CardRowState.Scanned, w.Jan.State);
    }

    [Fact]
    public async Task AFailedReadOfTheValuesOfAnotherAttribute_LeavesTheScannedCardsNotChecked()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA);
        w.Scan(CardA);
        var fail = true;
        w.Session.BeforeOperation = op =>
        {
            if (fail && IsPeopleRead(op))
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The server is down.");
            }
        };
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeNumber);

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.False(w.Walk.ArePeopleRead);
        Assert.StartsWith("Could not read the people", w.Walk.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(CardRowState.NotChecked, w.Jan.State);
        w.Walk.SelectedRow = w.Jan;
        Assert.Null(w.Walk.Details?.Holder);

        fail = false;
        await w.Walk.RetryReadCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.True(w.Walk.ArePeopleRead);
        Assert.Equal(CardRowState.Scanned, w.Jan.State);
    }

    [Fact]
    public async Task AStoppedReadOfTheValues_LeavesTheScannedCardsNotChecked()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA);
        w.Scan(CardA);
        await w.Walk.PhotoRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        using var held = new HeldDirectoryCall(w.Session, IsPeopleRead);
        var reading = w.Walk.ReadAgainAsync();
        await held.Reached.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        Assert.Equal(CardRowState.Checking, w.Jan.State);

        w.Walk.Status.CancelCommand.Execute(null);
        await reading.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        Assert.Equal(CardRowState.NotChecked, w.Jan.State);
        Assert.Equal("Reading the people was stopped", w.Walk.Status.Current.Message);
        held.Release();
    }

    [Fact]
    public async Task ValuesReadAgain_AfterTheEnd_MakeAPersonWhoNowWaitsCurrent()
    {
        using var w = await CardWalkHarness.CreateAsync(
            people: c => [c.JanKowalski, c.LukaszWisniewski],
            seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));
        w.Scan(CardA);
        Assert.Null(w.Walk.CurrentRow);
        w.Session.SetValues(w.Company.JanKowalski, Attr.SerialNumber);

        await w.Walk.ReadAgainAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await w.IndexReadAsync();

        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.Equal("Ready – scan the card of Jan Kowalski", w.Walk.ReadyText);
    }

    [Fact]
    public async Task TheIndexRead_SaysHowManyCardsItRead_AndItsLogHoldsNoValue()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: PawelHoldsCardA, initialize: false);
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

        Assert.Contains((PageStatusKind.Working, "Reading the cards already assigned (serialNumber) – 0 read"), seen.Plain);
        Assert.Contains((PageStatusKind.Working, "Reading the cards already assigned (serialNumber) – 1 read"), seen.Plain);
        Assert.Equal((PageStatusKind.Idle, "4 people: 0 cards scanned, 4 left"), seen.Plain[^1]);
        Assert.Contains("Cards.ReadingCards (1)", logs);
        Assert.DoesNotContain(logs, l => l.Contains("3283263748", StringComparison.Ordinal) || l.Contains("Paweł", StringComparison.Ordinal)
            || l.Contains("Jan", StringComparison.Ordinal) || l.Contains(Attr.SerialNumber, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ThePhoto_IsReadForTheCurrentAndTheNextPersonOnly()
    {
        byte[] janPhoto = [0xFF, 0xD8, 0x01];
        byte[] lukaszPhoto = [0xFF, 0xD8, 0x02];
        using var w = await CardWalkHarness.CreateAsync(initialize: false, seed: h =>
        {
            h.Session.SetValues(h.Company.JanKowalski, Attr.ThumbnailPhoto, janPhoto);
            h.Session.SetValues(h.Company.LukaszWisniewski, Attr.ThumbnailPhoto, lukaszPhoto);
        });
        await w.InitializeAsync();
        await w.Walk.PhotoRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        Assert.Equal(janPhoto, w.Walk.CurrentPhoto);
        Assert.Equal(
            [w.Company.JanKowalski, w.Company.LukaszWisniewski],
            PhotoReads(w.Session));

        w.Scan(CardA);
        await w.Walk.PhotoRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        Assert.Equal(lukaszPhoto, w.Walk.CurrentPhoto);
        Assert.Equal(
            [w.Company.JanKowalski, w.Company.LukaszWisniewski, w.Company.MalgorzataWojcik],
            PhotoReads(w.Session));

        w.Scan(CardB);
        await w.Walk.PhotoRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        Assert.Null(w.Walk.CurrentPhoto);
    }

    private static List<string> PhotoReads(FakeDirectorySession session) =>
        [.. session.Operations.Where(o => o.Kind == FakeOperationKind.Get && o.Attributes.Contains(Attr.ThumbnailPhoto)).Select(o => o.DistinguishedName)];
}
