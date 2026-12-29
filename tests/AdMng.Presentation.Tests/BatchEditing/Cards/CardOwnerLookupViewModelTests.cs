using System.Globalization;
using System.Text.Json;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.GroupPolicy;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// <em>Find card owner</em> (design note docs/dev/phase3-card-lookup.md L2–L14, section 8): a scanned or typed line is looked
/// up on the window's current session, and the window shows the owners with their account state, the empty state with the
/// thorough read, its history and its tones. Nothing of it reaches the settings or the status log.
/// </summary>
public class CardOwnerLookupViewModelTests
{
    private const string Card = "04A1B2C3";

    // The decimal of C3 B2 A1 04 – the number many access systems print on the card (04 A1 B2 C3 reversed).
    private const string PrintedNumber = "3283263748";

    [Fact]
    public async Task OneOwner_IsShown_WithTheReading_ThePills_AndTheAcceptedTone()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, PrintedNumber));

        await w.ScanAsync(Card);

        var jan = Assert.Single(w.Lookup.Results);
        Assert.Same(jan, w.Lookup.SelectedResult);
        Assert.Equal("Jan Kowalski", jan.Name);
        Assert.Equal("jan.kowalski", jan.Login);
        Assert.Equal("jan.kowalski@contoso.test", jan.Upn);
        Assert.Equal("IT", jan.Department);
        Assert.Equal("Administrator systemów", jan.Title);
        Assert.Equal("Contoso Sp. z o.o.", jan.Company);
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", jan.Path);
        Assert.Equal("serialNumber = 3283263748 (decimal, reversed)", jan.CardLine);
        Assert.Equal("Stored as Decimal, Reversed, without leading zeros", jan.StoredAsText);
        Assert.Null(jan.OtherReadingNote);
        Assert.False(jan.IsContact);
        Assert.Equal([(StatusPillKind.Ok, "Enabled")], jan.Pills.Select(p => (p.Kind, p.Text)));
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);
        Assert.Equal((PageStatusKind.Done, "Owner found"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));
        Assert.Equal("Jan Kowalski – Enabled", w.Lookup.Announcement);
        Assert.False(w.Lookup.IsEmpty);
        Assert.Null(w.Lookup.SeveralOwnersNote);

        var entry = Assert.Single(w.Lookup.History);
        Assert.Equal((Card, "Jan Kowalski", false), (entry.Number, entry.OutcomeText, entry.IsTyped));
    }

    [Fact]
    public async Task TheLookup_IsOneSearchOfPersons_OnTheCurrentSession_WithTheWalksAttributeAndTheLookupAttributes()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(settings: s => s.LookupAttributes = [FakeSchema.ULLegPracCsn]);

        await w.ScanAsync(Card);

        var search = Assert.Single(w.Searches).Search!;
        Assert.StartsWith("(&(objectCategory=person)(|", search.Filter, StringComparison.Ordinal);
        Assert.Contains($"({Attr.SerialNumber}={Card})", search.Filter, StringComparison.Ordinal);
        Assert.Contains($"({FakeSchema.ULLegPracCsn}={Card})", search.Filter, StringComparison.Ordinal);
        Assert.Equal(CardOwnerSearch.DefaultSizeLimit, search.SizeLimit);
        Assert.DoesNotContain(Attr.ThumbnailPhoto, search.Attributes);
        Assert.DoesNotContain(w.Session.Operations, o => o.IsWrite);
        Assert.Equal("Attributes searched: serialNumber, uLLegPracCSN", w.Lookup.SearchedInText);
    }

    [Fact]
    public async Task SeveralOwners_AreShownSortedByName_UnderTheAttentionNote()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            CardOwnerLookupHarness.Cards(h, h.Company.LukaszWisniewski, Attr.SerialNumber, "04:a1:b2:c3");
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card);
        });

        await w.ScanAsync(Card);

        Assert.Equal(["Jan Kowalski", "Łukasz Wiśniewski"], w.Lookup.Results.Select(r => r.Name));
        Assert.Same(w.Lookup.Results[0], w.Lookup.SelectedResult);
        Assert.Equal("This card is assigned to 2 people – a card should have one owner. Check which of them holds it", w.Lookup.SeveralOwnersNote);
        Assert.Equal((PageStatusKind.Attention, "Number of owners found: 2"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));
        Assert.Equal([ScanTone.Attention], w.Feedback.Tones);
        Assert.Equal("Owners: 2", Assert.Single(w.Lookup.History).OutcomeText);
    }

    [Fact]
    public async Task NoOwner_ShowsTheEmptyState_WhatWasSearched_AndTheThoroughReadFindsAWidthTheQuickSearchLacks()
    {
        // 12 digits: a fixed width the quick search does not try (the card settings' output is hex).
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
            CardOwnerLookupHarness.Cards(h, h.Company.MalgorzataWojcik, Attr.SerialNumber, "000077705923"));

        await w.ScanAsync("77705923");

        Assert.Empty(w.Lookup.Results);
        Assert.True(w.Lookup.IsEmpty);
        Assert.Equal("No one in contoso.test has this card in serialNumber", w.Lookup.EmptyText);
        Assert.Equal("77 70 59 23 read as hex, 04 A1 B2 C3 read as decimal", w.Lookup.SearchedNumbersText);
        Assert.StartsWith("Attributes searched: serialNumber", w.Lookup.SearchedInText, StringComparison.Ordinal);
        Assert.Matches("^[0-9]+ forms: hex with and without separators", w.Lookup.SearchedFormsText);
        Assert.Equal((PageStatusKind.Done, "No owner"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones);
        Assert.Equal("No owner", Assert.Single(w.Lookup.History).OutcomeText);

        var seen = new StatusRecorder(w.Lookup.Status);
        Assert.True(w.Lookup.SearchEveryValueCommand.CanExecute(null));
        await w.Lookup.SearchEveryValueCommand.ExecuteAsync(null);
        await w.WaitAsync();

        Assert.Contains(seen.Plain, s => s.Kind == PageStatusKind.Working && s.Message.StartsWith("Reading the stored cards (serialNumber) – ", StringComparison.Ordinal));
        var malgorzata = Assert.Single(w.Lookup.Results);
        Assert.Equal("Małgorzata Wójcik", malgorzata.Name);
        Assert.Equal("Found in a format the quick search does not try – stored as 000077705923", malgorzata.ThoroughNote);
        Assert.False(w.Lookup.IsEmpty);
        Assert.Equal((PageStatusKind.Done, "Owner found"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));
    }

    [Fact]
    public async Task AnAttributeTheSchemaLacks_IsSaid_AndNothingFallsBack()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(settings: s => s.Attribute = "badgeOfAnotherDomain");

        await w.ScanAsync(Card);

        Assert.Empty(w.Searches);
        Assert.True(w.Lookup.IsEmpty);
        Assert.Equal(["badgeOfAnotherDomain is not in the schema of contoso.test – choose the card attribute in Settings"], w.Lookup.AttributeNotes);
        Assert.False(w.Lookup.SearchEveryValueCommand.CanExecute(null));
    }

    [Fact]
    public async Task ALineThatIsNoCardNumber_IsRejected_WithoutASearch()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync();

        await w.ScanAsync("JAN-KOWALSKI");

        Assert.Empty(w.Searches);
        Assert.Equal("This is not a card number – it has characters other than digits, A–F and separators", w.Lookup.Note!.Text);
        Assert.Equal(CardNoteKind.Error, w.Lookup.Note.Kind);
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones);
        Assert.Equal("Not a card number", Assert.Single(w.Lookup.History).OutcomeText);
        Assert.Empty(w.Lookup.Results);
        Assert.False(w.Lookup.IsEmpty);
    }

    [Fact]
    public async Task TheLatestLineWins_AnOlderLookupThatEndsLaterShowsNothing()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card);
            CardOwnerLookupHarness.Cards(h, h.Company.LukaszWisniewski, Attr.SerialNumber, "0A0B0C0D");
        });
        using var held = new HeldDirectoryCall(w.Session, o => o.Kind == FakeOperationKind.Search);

        w.Lookup.SubmitLine(Card, CardWalkHarness.ScanTiming(Card));
        var first = w.Lookup.Lookup;
        await held.Reached.WaitAsync(CardOwnerLookupHarness.Limit, TestContext.Current.CancellationToken);
        await w.ScanAsync("0A0B0C0D");
        held.Release();
        await first.WaitAsync(CardOwnerLookupHarness.Limit, TestContext.Current.CancellationToken);

        Assert.Equal("Łukasz Wiśniewski", Assert.Single(w.Lookup.Results).Name);
        Assert.Equal("0A0B0C0D", Assert.Single(w.Lookup.History).Number);
        Assert.Equal((PageStatusKind.Done, "Owner found"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));
    }

    [Fact]
    public async Task ALineThatIsNoNumber_StopsTheRunningLookup_AndItsLineIsLookedUpWhenItComesAgain()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        using (var held = new HeldDirectoryCall(w.Session, o => o.Kind == FakeOperationKind.Search))
        {
            w.Lookup.SubmitLine(Card, CardWalkHarness.ScanTiming(Card));
            var first = w.Lookup.Lookup;
            await held.Reached.WaitAsync(CardOwnerLookupHarness.Limit, TestContext.Current.CancellationToken);
            await w.ScanAsync("KARTA-X");
            held.Release();
            await first.WaitAsync(CardOwnerLookupHarness.Limit, TestContext.Current.CancellationToken);
        }

        Assert.Empty(w.Lookup.Results);
        Assert.Equal("Not a card number", Assert.Single(w.Lookup.History).OutcomeText);

        w.Harness.Time.Advance(TimeSpan.FromSeconds(2));
        await w.ScanAsync(Card);

        Assert.Equal("Jan Kowalski", Assert.Single(w.Lookup.Results).Name);
        Assert.Equal(2, w.Lookup.History.Count);
    }

    [Fact]
    public async Task AFailedLookup_SaysWhyWithRetry_AndRetryLooksTheLineUpAgain()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        w.Session.FailNext(FakeOperationKind.Search, null, Core.Directory.DirectoryErrorKind.Busy);

        await w.ScanAsync(Card);

        var status = w.Lookup.Status.Current;
        Assert.Equal(PageStatusKind.Error, status.Kind);
        Assert.StartsWith("The card could not be looked up: ", status.Message, StringComparison.Ordinal);
        Assert.Equal("CardOwner.Failed", status.Log.Key);
        Assert.Equal("Failed", Assert.Single(w.Lookup.History).OutcomeText);
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones);
        Assert.Empty(w.Lookup.Results);

        // Retry is bound to the line that failed (its history entry), never to whatever line came last.
        Assert.Same(w.Lookup.History[0], status.Action!.Parameter);
        status.Action.Command.Execute(status.Action.Parameter);
        await w.WaitAsync();

        Assert.Equal("Jan Kowalski", Assert.Single(w.Lookup.Results).Name);
        Assert.Equal(2, w.Lookup.History.Count);
        Assert.Equal((PageStatusKind.Done, "Owner found"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));
    }

    [Fact]
    public async Task ARejectedLine_AfterAnOwnerWasFound_ClosesThatAnswerOnTheStatusLine()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);
        Assert.Equal((PageStatusKind.Done, "Owner found"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));

        w.Harness.Time.Advance(TimeSpan.FromSeconds(2));
        await w.ScanAsync("JAN-X");

        Assert.Empty(w.Lookup.Results);
        Assert.Equal((PageStatusKind.Idle, "Looking up cards in serialNumber (contoso.test)"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));
        Assert.Equal("This is not a card number – it has characters other than digits, A–F and separators", w.Lookup.Note!.Text);
    }

    [Fact]
    public async Task ARejectedLine_AfterAFailure_TakesTheErrorAndItsRetryAway()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        w.Session.FailNext(FakeOperationKind.Search, null, Core.Directory.DirectoryErrorKind.Busy);
        await w.ScanAsync(Card);
        Assert.NotNull(w.Lookup.Status.Current.Action);

        w.Harness.Time.Advance(TimeSpan.FromSeconds(2));
        await w.ScanAsync("JAN-X");

        Assert.Equal(PageStatusKind.Idle, w.Lookup.Status.Current.Kind);
        Assert.Null(w.Lookup.Status.Current.Action);
        Assert.Equal(["Not a card number", "Failed"], w.Lookup.History.Select(e => e.OutcomeText));
    }

    [Fact]
    public async Task AFailedThoroughRead_KeepsTheQuickAnswerInTheHistory_AndItsRetryReadsEveryValueAgain()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
            CardOwnerLookupHarness.Cards(h, h.Company.MalgorzataWojcik, Attr.SerialNumber, "000077705923"));
        await w.ScanAsync("77705923");
        w.Session.FailNext(FakeOperationKind.Search, null, Core.Directory.DirectoryErrorKind.Busy);

        await w.Lookup.SearchEveryValueCommand.ExecuteAsync(null);

        var status = w.Lookup.Status.Current;
        Assert.Equal(PageStatusKind.Error, status.Kind);
        Assert.Equal("No owner", Assert.Single(w.Lookup.History).OutcomeText);
        Assert.True(w.Lookup.IsEmpty);

        status.Action!.Command.Execute(status.Action.Parameter);
        await w.WaitAsync();

        Assert.Equal("Małgorzata Wójcik", Assert.Single(w.Lookup.Results).Name);
        Assert.Equal("Małgorzata Wójcik", Assert.Single(w.Lookup.History).OutcomeText);
    }

    [Theory]
    [InlineData("initials", Card)]
    [InlineData(Attr.EmployeeId, "FFEEDDCCBBAA99887766")]
    public async Task AnAttributeNoFormOfTheNumberFits_SaysTheEmptySentence_AndOffersTheThoroughRead(string attribute, string line)
    {
        // initials holds 1–6 characters, employeeID 0–16: no form of the number fits, so nothing is sent (CardSearchState.NoForm).
        using var w = await CardOwnerLookupHarness.CreateAsync(settings: s => s.Attribute = attribute);

        await w.ScanAsync(line);

        Assert.Empty(w.Searches);
        Assert.True(w.Lookup.IsEmpty);
        Assert.Empty(w.Lookup.AttributeNotes);
        Assert.Equal($"No one in contoso.test has this card in {attribute}", w.Lookup.EmptyText);
        Assert.Equal(w.Lookup.EmptyText, w.Lookup.Announcement);
        Assert.True(w.Lookup.SearchEveryValueCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheSameLineAgain_WhileItsLookupStillRuns_IsDropped_AlsoAfterThe1Point5Seconds()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        using (var held = new HeldDirectoryCall(w.Session, o => o.Kind == FakeOperationKind.Search))
        {
            w.Lookup.SubmitLine(Card, CardWalkHarness.ScanTiming(Card));
            var first = w.Lookup.Lookup;
            await held.Reached.WaitAsync(CardOwnerLookupHarness.Limit, TestContext.Current.CancellationToken);
            w.Harness.Time.Advance(TimeSpan.FromSeconds(3));
            w.Lookup.SubmitLine(Card, CardWalkHarness.ScanTiming(Card));

            Assert.Same(first, w.Lookup.Lookup);
            held.Release();
            await first.WaitAsync(CardOwnerLookupHarness.Limit, TestContext.Current.CancellationToken);
        }

        Assert.Single(w.Searches);
        Assert.Equal("Jan Kowalski", Assert.Single(w.Lookup.Results).Name);
        Assert.Single(w.Lookup.History);
    }

    [Fact]
    public async Task ALineOfSeparatorsOnly_IsDroppedQuietly_AlsoWithoutASession_AndIsNotTheLatestLine()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);

        // The resend 1 s after the card still repeats it: the line of separators between them does not count.
        w.Harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await w.ScanAsync("::");
        w.Harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await w.ScanAsync(Card);

        Assert.Single(w.Searches);
        Assert.Single(w.Lookup.History);
        Assert.Null(w.Lookup.Note);

        await w.Harness.Sessions.DisconnectAsync();
        await w.ScanAsync("::");

        Assert.Null(w.Lookup.Note);
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);
    }

    [Fact]
    public async Task TheLookupsOfOneSession_ShareOneReader_AndAnotherSessionDetachesIt()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card);
            CardOwnerLookupHarness.Cards(h, h.Company.LukaszWisniewski, Attr.SerialNumber, "0A0B0C0D");
        });
        await w.ScanAsync(Card);
        var reader = Assert.Single(w.Lookup.Results).Context.Reader;
        await w.ScanAsync("0A0B0C0D");

        Assert.Same(reader, Assert.Single(w.Lookup.Results).Context.Reader);
        Assert.False(reader.IsDetached);

        // A desk window open all day keeps no reader – and so no session – of an earlier connection.
        await w.Harness.ReconnectAsync(new FakeDomainControllerSession(w.Session, "dc02.contoso.test"));
        await B2Harness.WaitUntilAsync(() => reader.IsDetached);
    }

    [Fact]
    public async Task TheSameLineAgain_Within1Point5Seconds_IsDroppedQuietly_AndLaterLookedUpAgain()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);

        w.Harness.Time.Advance(TimeSpan.FromMilliseconds(1_000));
        await w.ScanAsync(Card);
        w.Harness.Time.Advance(TimeSpan.FromMilliseconds(1_000));
        await w.ScanAsync(Card);

        Assert.Single(w.Searches);
        Assert.Single(w.Lookup.History);
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);

        w.Harness.Time.Advance(TimeSpan.FromMilliseconds(1_600));
        await w.ScanAsync(Card);

        Assert.Equal(2, w.Searches.Count);
        Assert.Equal(2, w.Lookup.History.Count);
    }

    [Fact]
    public async Task ATypedLine_IsLookedUpTheSameWay_AndMarkedTypedByHand()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));

        await w.TypeAsync(PrintedNumber);

        Assert.Equal("Jan Kowalski", Assert.Single(w.Lookup.Results).Name);
        var entry = Assert.Single(w.Lookup.History);
        Assert.True(entry.IsTyped);
        Assert.Equal("Typed by hand", entry.TypedText);
        Assert.Equal([ScanTone.Accepted], w.Feedback.Tones);
    }

    [Fact]
    public async Task FindWithTheBoxText_IsATypedLine()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));

        Assert.True(w.Lookup.FindCommand.CanExecute(Card));
        w.Lookup.FindCommand.Execute(Card);
        await w.WaitAsync();

        Assert.True(Assert.Single(w.Lookup.History).IsTyped);
        Assert.Equal("Jan Kowalski", Assert.Single(w.Lookup.Results).Name);
    }

    [Fact]
    public async Task AfterTheSessionEnded_TheResultsStay_ReadingActionsAreOff_AndANewLineIsPaused()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);
        var jan = Assert.Single(w.Lookup.Results);

        await w.Harness.Sessions.DisconnectAsync();
        w.Session.ClearOperations();
        await w.ScanAsync("0A0B0C0D");

        Assert.Same(jan, Assert.Single(w.Lookup.Results));
        Assert.Empty(w.Session.Operations);
        Assert.Equal("Paused – the session of this window ended", w.Lookup.Note!.Text);
        Assert.Equal("Paused – the session of this window ended", w.Lookup.ReadyText);
        Assert.Equal(ScanTone.Rejected, w.Feedback.Tones[^1]);
        Assert.False(w.Lookup.OpenPropertiesCommand.CanExecute(jan));
        Assert.False(w.Lookup.ShowInTreeCommand.CanExecute(jan));
        Assert.False(w.Lookup.AssignNewCardCommand.CanExecute(jan));
        Assert.False(w.Lookup.LookUpAgainCommand.CanExecute(null));
        Assert.True(w.Lookup.CopyNameCommand.CanExecute(jan));
    }

    [Fact]
    public async Task TheHistory_KeepsTheLast20_NewestFirst_ClearEmptiesIt_AndLookUpAgainIsFresh()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        for (var i = 0; i < 21; i++)
        {
            await w.ScanAsync((0x0A000000 + i).ToString("X8", CultureInfo.InvariantCulture));
        }

        Assert.Equal(20, w.Lookup.History.Count);
        Assert.Equal("0A000014", w.Lookup.History[0].Number);
        Assert.Equal("0A000001", w.Lookup.History[^1].Number);

        await w.ScanAsync(Card);
        var before = w.Searches.Count;
        w.Lookup.LookUpAgainCommand.Execute(w.Lookup.History[0]);
        await w.WaitAsync();

        Assert.Equal(before + 1, w.Searches.Count);
        Assert.Equal("Jan Kowalski", w.Lookup.History[0].OutcomeText);
        Assert.Equal(Card, w.Lookup.History[1].Number);

        w.Lookup.ClearHistoryCommand.Execute(null);
        Assert.Empty(w.Lookup.History);
    }

    [Fact]
    public async Task Photos_AreReadPerHitAfterTheSearch_OnlyWithShowPhotos()
    {
        var photo = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3 };
        void Seed(B2Harness h)
        {
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card);
            h.Session.SetValues(h.Company.JanKowalski, Attr.ThumbnailPhoto, photo);
        }

        using (var w = await CardOwnerLookupHarness.CreateAsync(seed: Seed))
        {
            await w.ScanAsync(Card);

            Assert.Equal(photo, Assert.Single(w.Lookup.Results).Photo);
            Assert.Contains(w.Session.Operations, o => o.Kind == FakeOperationKind.Get && o.Attributes.Contains(Attr.ThumbnailPhoto));
        }

        using (var w = await CardOwnerLookupHarness.CreateAsync(seed: Seed, settings: s => s.ShowPhotos = false))
        {
            await w.ScanAsync(Card);

            Assert.Null(Assert.Single(w.Lookup.Results).Photo);
            Assert.DoesNotContain(w.Session.Operations, o => o.Attributes.Contains(Attr.ThumbnailPhoto));
        }
    }

    [Fact]
    public async Task ShowInTheTree_AsksTheLocatorOfTheConnection()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        var requested = new List<string>();
        w.Locator.Requested += (_, dn) => requested.Add(dn);
        await w.ScanAsync(Card);

        Assert.True(w.Lookup.ShowInTreeCommand.CanExecute(null));
        w.Lookup.ShowInTreeCommand.Execute(null);

        Assert.Equal([w.Company.JanKowalski], requested);
    }

    [Fact]
    public async Task OpenProperties_ActsOnTheSelectedResult_TheFirstAfterALookup()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card);
            CardOwnerLookupHarness.Cards(h, h.Company.LukaszWisniewski, Attr.SerialNumber, Card);
        });
        await w.ScanAsync(Card);

        await w.Lookup.OpenPropertiesCommand.ExecuteAsync(null);
        w.Lookup.SelectedResult = w.Lookup.Results[1];
        await w.Lookup.OpenPropertiesCommand.ExecuteAsync(null);
        await w.Lookup.OpenPropertiesCommand.ExecuteAsync(w.Lookup.Results[0]);

        Assert.Equal([w.Company.JanKowalski, w.Company.LukaszWisniewski, w.Company.JanKowalski], w.Harness.Dialogs.PropertiesShown);
    }

    [Fact]
    public async Task Copy_PutsTheNameTheLoginTheDnOrTheStoredValueOnTheClipboard()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, PrintedNumber));
        await w.ScanAsync(Card);

        w.Lookup.CopyNameCommand.Execute(null);
        Assert.Equal("Jan Kowalski", w.Harness.Clipboard.Text);
        w.Lookup.CopyLoginCommand.Execute(null);
        Assert.Equal("jan.kowalski", w.Harness.Clipboard.Text);
        w.Lookup.CopyDnCommand.Execute(null);
        Assert.Equal(w.Company.JanKowalski, w.Harness.Clipboard.Text);
        w.Lookup.CopyCardValueCommand.Execute(null);
        Assert.Equal(PrintedNumber, w.Harness.Clipboard.Text);
    }

    [Fact]
    public async Task AContact_IsFound_WithItsPill_AndCannotGetACard()
    {
        string? contact = null;
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            contact = h.Builder.AddContact("Zofia", "Kontaktowa", h.Company.ItOu);
            CardOwnerLookupHarness.Cards(h, contact, Attr.SerialNumber, Card);
        });

        await w.ScanAsync(Card);

        var zofia = Assert.Single(w.Lookup.Results);
        Assert.Equal(contact, zofia.DistinguishedName);
        Assert.True(zofia.IsContact);
        Assert.Equal([(StatusPillKind.Info, "Contact – no account")], zofia.Pills.Select(p => (p.Kind, p.Text)));
        Assert.False(w.Lookup.AssignNewCardCommand.CanExecute(zofia));
        Assert.Equal("Cards are assigned to user accounts only", zofia.ReissueDisabledReason);
        Assert.Equal([ScanTone.Attention], w.Feedback.Tones);
    }

    [Fact]
    public async Task ADisabledOwner_GetsTheAttentionTone_AndItsPill()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.ZbigniewKazmierczak, Attr.SerialNumber, Card));

        await w.ScanAsync(Card);

        var zbigniew = Assert.Single(w.Lookup.Results);
        Assert.Contains((StatusPillKind.Error, "Disabled"), zbigniew.Pills.Select(p => (p.Kind, p.Text)));
        Assert.DoesNotContain(zbigniew.Pills, p => p.Text == "Enabled");
        Assert.Equal([ScanTone.Attention], w.Feedback.Tones);
        Assert.Equal("Zbigniew Kaźmierczak – Disabled", w.Lookup.Announcement);
    }

    [Fact]
    public async Task AResultCard_HasTheKindIcon_TheIdentityLine_AndTheWorkLine_OfTheWindow()
    {
        string? contact = null;
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card);
            h.Session.SetValues(h.Company.JanKowalski, Attr.Office, "Budynek A, pok. 12");
            CardOwnerLookupHarness.Cards(h, h.Company.ZbigniewKazmierczak, Attr.SerialNumber, Card);
            contact = h.Builder.AddContact("Zofia", "Kontaktowa", h.Company.ItOu);
            CardOwnerLookupHarness.Cards(h, contact, Attr.SerialNumber, Card);
        });

        await w.ScanAsync(Card);

        // The picture shown without a photo (L8): the kind of the object with its state, as the tree draws it.
        var jan = w.Result(w.Company.JanKowalski);
        Assert.Equal(ObjectIcon.User, jan.Icon);
        Assert.Equal(ObjectIcon.UserDisabled, w.Result(w.Company.ZbigniewKazmierczak).Icon);
        var zofia = w.Result(contact!);
        Assert.Equal(ObjectIcon.Contact, zofia.Icon);

        // Login · UPN, and department · title · company · office – the parts a person has, in that order.
        Assert.Equal("jan.kowalski · jan.kowalski@contoso.test", jan.IdentityLine);
        Assert.Equal("IT · Administrator systemów · Contoso Sp. z o.o. · Budynek A, pok. 12", jan.WorkLine);
        Assert.Equal(string.Empty, zofia.IdentityLine);
        Assert.Equal(string.Empty, zofia.WorkLine);
    }

    [Fact]
    public async Task WhatWasSearched_NamesTheAttributesOfTheAnswerShown_NotThoseOfTheSettingsOfThisMoment()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(settings: s => s.LookupAttributes = [FakeSchema.ULLegPracCsn]);
        Assert.Null(w.Lookup.SearchedAttributesText);

        await w.ScanAsync(Card);

        Assert.True(w.Lookup.IsEmpty);
        Assert.Equal("Attributes searched: serialNumber, uLLegPracCSN", w.Lookup.SearchedAttributesText);

        // Another window takes uLLegPracCSN out of "Also look in": the answer shown keeps what it searched.
        var changed = new List<string?>();
        w.Lookup.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        await w.Harness.Settings.UpdateAsync(s => s.CardAssignment.LookupAttributes = [], TestContext.Current.CancellationToken);
        Assert.Equal("Attributes searched: serialNumber", w.Lookup.SearchedInText);
        Assert.Equal("Attributes searched: serialNumber, uLLegPracCSN", w.Lookup.SearchedAttributesText);

        // A line that is no number clears the answer, and with it what was searched.
        w.Lookup.SubmitLine("Łódź", CardWalkHarness.TypedTiming("Łódź"));
        Assert.Null(w.Lookup.SearchedAttributesText);
        Assert.Contains(nameof(CardOwnerLookupViewModel.SearchedAttributesText), changed);
    }

    [Fact]
    public async Task AnAccountThatExpiresWithin30Days_GetsTheExpiresPill()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card);
            var expires = h.Time.GetUtcNow().AddDays(10);
            h.Session.SetValues(h.Company.JanKowalski, Attr.AccountExpires, AdConvert.ToFileTime(expires).ToString(CultureInfo.InvariantCulture));
        });

        await w.ScanAsync(Card);

        var pills = Assert.Single(w.Lookup.Results).Pills;
        Assert.Contains(pills, p => p.Kind == StatusPillKind.Attention && p.Text.StartsWith("Account expires ", StringComparison.Ordinal));
        Assert.Contains(pills, p => p.Kind == StatusPillKind.Ok && p.Text == "Enabled");
    }

    [Fact]
    public async Task TheExpiresPill_FollowsTheExpiringDaysSetting()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card);
            var expires = h.Time.GetUtcNow().AddDays(10);
            h.Session.SetValues(h.Company.JanKowalski, Attr.AccountExpires, AdConvert.ToFileTime(expires).ToString(CultureInfo.InvariantCulture));
        });
        await w.Harness.Settings.UpdateAsync(s => s.ExpiringDays = 7, TestContext.Current.CancellationToken);

        await w.ScanAsync(Card);
        Assert.DoesNotContain(Assert.Single(w.Lookup.Results).Pills, p => p.Text.StartsWith("Account expires ", StringComparison.Ordinal));

        await w.Harness.Settings.UpdateAsync(s => s.ExpiringDays = 14, TestContext.Current.CancellationToken);
        w.Harness.Time.Advance(TimeSpan.FromSeconds(2));
        await w.ScanAsync(Card);
        Assert.Contains(Assert.Single(w.Lookup.Results).Pills, p => p.Kind == StatusPillKind.Attention && p.Text.StartsWith("Account expires ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AssignANewCard_IsOnForAHitInTheWalksAttribute_AndAsksForAReissueWindow()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);
        var jan = Assert.Single(w.Lookup.Results);

        Assert.True(w.Lookup.AssignNewCardCommand.CanExecute(jan));
        Assert.Null(jan.ReissueDisabledReason);
        await w.Lookup.AssignNewCardCommand.ExecuteAsync(jan);

        var request = Assert.Single(w.Harness.Dialogs.BatchEditorRequests);
        var cards = Assert.IsType<CardAssignmentRequest>(request.Cards);
        Assert.Equal([w.Company.JanKowalski], cards.DistinguishedNames);
        Assert.True(cards.Reissue);
        Assert.False(w.Settings.IncludePeopleWithCard);
    }

    [Fact]
    public async Task AssignANewCard_IsOffForAHitInAnAlsoLookInAttribute_WithTheReason()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(
            settings: s => s.LookupAttributes = [FakeSchema.ULLegPracCsn],
            seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, FakeSchema.ULLegPracCsn, Card));
        await w.ScanAsync(Card);
        var jan = Assert.Single(w.Lookup.Results);

        Assert.False(w.Lookup.AssignNewCardCommand.CanExecute(jan));
        Assert.Equal(
            "The card was found in uLLegPracCSN; Assign cards writes serialNumber – the old card would stay in uLLegPracCSN",
            jan.ReissueDisabledReason);
        await w.Lookup.AssignNewCardCommand.ExecuteAsync(jan);
        Assert.Empty(w.Harness.Dialogs.BatchEditorRequests);

        // The owner makes uLLegPracCSN the walk's attribute in another window: the hit is now in the attribute it writes.
        await w.Harness.Settings.UpdateAsync(s => s.CardAssignment.Attribute = FakeSchema.ULLegPracCsn, TestContext.Current.CancellationToken);
        Assert.True(w.Lookup.AssignNewCardCommand.CanExecute(jan));
        Assert.Null(jan.ReissueDisabledReason);
    }

    [Fact]
    public async Task UseThisFormat_FromAScanMatchedInTheReadersEncoding_SavesTheOutputAndTheConfirmedCopy()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, PrintedNumber));
        await w.ScanAsync(Card);
        var jan = Assert.Single(w.Lookup.Results);

        Assert.True(jan.CanUseFormat);
        Assert.True(w.Lookup.UseThisFormatCommand.CanExecute(jan));
        await w.Lookup.UseThisFormatCommand.ExecuteAsync(jan);

        Assert.Equal((CardOutputEncoding.Decimal, CardByteOrder.Reversed, CardDecimalPadding.None),
            (w.Settings.Format.OutputEncoding, w.Settings.Format.ByteOrder, w.Settings.Format.Padding));
        Assert.False(w.Settings.NeedsCheck());
        Assert.Null(w.Lookup.FormatNote);
        Assert.False(jan.CanUseFormat);
    }

    [Fact]
    public async Task UseThisFormat_FromATypedLine_SavesTheOutputOnly_SoTheNextWalkChecksTheReader()
    {
        // The owner types 3283263748, printed on the card: the decimal of C3 B2 A1 04, stored as such.
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, PrintedNumber));
        await w.TypeAsync(PrintedNumber);
        var jan = Assert.Single(w.Lookup.Results);
        Assert.Equal("Stored as Decimal, As read, without leading zeros", jan.StoredAsText);

        await w.Lookup.UseThisFormatCommand.ExecuteAsync(jan);

        Assert.Equal((CardOutputEncoding.Decimal, CardByteOrder.AsRead), (w.Settings.Format.OutputEncoding, w.Settings.Format.ByteOrder));
        Assert.True(w.Settings.NeedsCheck());
        Assert.Equal(CardOutputEncoding.HexUpper, w.Settings.Confirmed!.OutputEncoding);
        Assert.Equal("This number was typed – the next card walk starts with a check scan to confirm the reader", w.Lookup.FormatNote);
    }

    [Fact]
    public async Task AHitOnlyThroughTheOtherReading_OffersNoFormat_AndGetsTheAttentionTone()
    {
        // The reader is set to hex and sends 77705923 – the decimal of 04 A1 B2 C3, which Jan holds.
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));

        await w.ScanAsync("77705923");

        var jan = Assert.Single(w.Lookup.Results);
        Assert.Equal("Matches only if the number is read as decimal – check the reader settings", jan.OtherReadingNote);
        Assert.False(jan.CanUseFormat);
        Assert.False(w.Lookup.UseThisFormatCommand.CanExecute(jan));
        Assert.Equal([ScanTone.Attention], w.Feedback.Tones);
    }

    [Fact]
    public async Task AHitNoReadingConfirms_IsNotCertain_SoItWouldNotGetTheAcceptedTone()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);
        var jan = Assert.Single(w.Lookup.Results);
        Assert.True(jan.IsCertain);

        // A DC matching rule the readings do not model returned the entry (CardOwnerSearch.ExactReading, no number).
        var unconfirmed = new CardOwnerResultViewModel(
            w.Harness.Services.Localizer,
            () => w.Settings,
            jan.Hit with { Matches = [new CardOwnerMatch(Attr.SerialNumber, "０４Ａ１Ｂ２Ｃ３", CardOwnerSearch.ExactReading, null)] },
            jan.Context);

        Assert.True(unconfirmed.HasUsableAccount);
        Assert.False(unconfirmed.MatchesOnlyThroughOtherReading);
        Assert.False(unconfirmed.IsCertain);
    }

    [Fact]
    public async Task UseThisFormat_AfterTheReaderSettingsChanged_SavesTheOutputOnly_AndSaysWhy()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, PrintedNumber));
        await w.ScanAsync(Card);
        var jan = Assert.Single(w.Lookup.Results);

        // Another window sets the reader to decimal: this scan no longer confirms the input of the settings.
        await w.Harness.Settings.UpdateAsync(s => s.CardAssignment.Format.InputEncoding = CardInputEncoding.Decimal, TestContext.Current.CancellationToken);
        await w.Lookup.UseThisFormatCommand.ExecuteAsync(jan);

        Assert.Equal((CardOutputEncoding.Decimal, CardByteOrder.Reversed), (w.Settings.Format.OutputEncoding, w.Settings.Format.ByteOrder));
        Assert.True(w.Settings.NeedsCheck());
        Assert.Equal(
            "The reader settings changed after this lookup – the next card walk starts with a check scan to confirm the reader",
            w.Lookup.FormatNote);
    }

    [Fact]
    public async Task UseThisFormat_IsNotOffered_WhenAsSentAlreadyWritesTheStoredValue()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(
            settings: s => s.Format.OutputEncoding = CardOutputEncoding.AsSent,
            seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));

        await w.ScanAsync(Card);

        var jan = Assert.Single(w.Lookup.Results);
        Assert.NotNull(jan.StoredAsText);
        Assert.False(jan.CanUseFormat);
    }

    [Fact]
    public async Task UseThisFormat_IsNotOfferedForAHitInAnotherAttribute()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(
            settings: s => s.LookupAttributes = [FakeSchema.ULLegPracCsn],
            seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, FakeSchema.ULLegPracCsn, PrintedNumber));

        await w.ScanAsync(Card);

        var jan = Assert.Single(w.Lookup.Results);
        Assert.Equal("Stored as Decimal, Reversed, without leading zeros", jan.StoredAsText);
        Assert.False(jan.CanUseFormat);
    }

    [Theory]
    [InlineData(CardDecimalPadding.FullWidth, "Stored as Decimal, Reversed, with leading zeros")]
    [InlineData(CardDecimalPadding.Fixed, "Stored as Decimal, Reversed, Fixed width 10")]
    public async Task UseThisFormat_IsNotOffered_WhenTheSettingsOwnOutputIsAmongThoseThatWriteTheStoredValue(CardDecimalPadding padding, string storedAs)
    {
        // Without, with full width and with a fixed width of 10, 3283263748 is written alike: the settings already write it, so
        // moving the walk to "without leading zeros" would only drop the zeros of every shorter card.
        using var w = await CardOwnerLookupHarness.CreateAsync(
            settings: s =>
            {
                s.Format.OutputEncoding = CardOutputEncoding.Decimal;
                s.Format.ByteOrder = CardByteOrder.Reversed;
                s.Format.Padding = padding;
                s.Format.FixedWidth = 10;
            },
            seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, PrintedNumber));

        await w.ScanAsync(Card);

        var jan = Assert.Single(w.Lookup.Results);
        Assert.Equal(storedAs, jan.StoredAsText);
        Assert.False(jan.CanUseFormat);
        Assert.False(w.Lookup.UseThisFormatCommand.CanExecute(jan));
        await w.Lookup.UseThisFormatCommand.ExecuteAsync(jan);
        Assert.Equal((CardOutputEncoding.Decimal, CardByteOrder.Reversed, padding),
            (w.Settings.Format.OutputEncoding, w.Settings.Format.ByteOrder, w.Settings.Format.Padding));
        Assert.False(w.Settings.NeedsCheck());
    }

    [Fact]
    public async Task UseThisFormat_IsNotOffered_WhenTheSettingsCaseWritesAnAllDigitHexValue()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(
            settings: s => s.Format.OutputEncoding = CardOutputEncoding.HexLower,
            seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, "12345678"));

        await w.ScanAsync("12345678");

        var jan = Assert.Single(w.Lookup.Results);
        Assert.Equal("Stored as Hex, lower case, As read", jan.StoredAsText);
        Assert.False(jan.CanUseFormat);
        Assert.False(w.Lookup.UseThisFormatCommand.CanExecute(jan));
    }

    [Theory]
    [InlineData(CardInputEncoding.Decimal, "Stored as Decimal, As read, without leading zeros", "serialNumber = 12345678 (decimal)", CardOutputEncoding.Decimal)]
    [InlineData(CardInputEncoding.Hex, "Stored as Hex, upper case, As read", "serialNumber = 12345678 (hex)", CardOutputEncoding.HexUpper)]
    public async Task ATypedLine_IsReadFirstWithTheEncodingOfTypedNumbers(
        CardInputEncoding typedEncoding, string storedAs, string cardLine, CardOutputEncoding offered)
    {
        // 12345678 typed as stored: in hex it is 12 34 56 78, in decimal 00 BC 61 4E – the walk reads a typed number with the
        // encoding of typed numbers, so that reading names the format and is the one offered.
        using var w = await CardOwnerLookupHarness.CreateAsync(
            settings: s =>
            {
                s.TypedEncoding = typedEncoding;
                s.Format.OutputEncoding = CardOutputEncoding.Decimal;
                s.Format.ByteOrder = CardByteOrder.Reversed;
            },
            seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, "12345678"));

        await w.TypeAsync("12345678");

        var jan = Assert.Single(w.Lookup.Results);
        Assert.Equal(storedAs, jan.StoredAsText);
        Assert.Equal(cardLine, jan.CardLine);
        Assert.True(jan.CanUseFormat);
        await w.Lookup.UseThisFormatCommand.ExecuteAsync(jan);
        Assert.Equal((offered, CardByteOrder.AsRead), (w.Settings.Format.OutputEncoding, w.Settings.Format.ByteOrder));
    }

    [Theory]
    [InlineData("prefix")]
    [InlineData("suffix")]
    [InlineData("otherLengths")]
    [InlineData("endLinesAfterPause")]
    public async Task UseThisFormat_AfterAnotherInputSettingChanged_SavesTheOutputOnly_AndSaysWhy(string change)
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, PrintedNumber));
        await w.ScanAsync(Card);
        var jan = Assert.Single(w.Lookup.Results);

        // Another window changes a reader setting this scan was not read with: it confirms nothing of the new input.
        await w.Harness.Settings.UpdateAsync(s =>
        {
            var format = s.CardAssignment.Format;
            switch (change)
            {
                case "prefix": format.Prefix = "x"; break;
                case "suffix": format.Suffix = "#"; break;
                case "otherLengths": format.AcceptOtherLengths = true; break;
                default: format.EndLinesAfterPause = true; break;
            }
        }, TestContext.Current.CancellationToken);
        await w.Lookup.UseThisFormatCommand.ExecuteAsync(jan);

        Assert.Equal((CardOutputEncoding.Decimal, CardByteOrder.Reversed), (w.Settings.Format.OutputEncoding, w.Settings.Format.ByteOrder));
        Assert.True(w.Settings.NeedsCheck());
        Assert.Equal(
            "The reader settings changed after this lookup – the next card walk starts with a check scan to confirm the reader",
            w.Lookup.FormatNote);
    }

    [Fact]
    public async Task TheEmptySentence_NamesOnlyTheAttributesThatWereSearched()
    {
        // One global setting: an "Also look in" attribute of another domain is not in this domain's schema.
        using var w = await CardOwnerLookupHarness.CreateAsync(settings: s => s.LookupAttributes = ["badgeOfAnotherDomain"]);

        await w.ScanAsync(Card);

        Assert.Single(w.Searches);
        Assert.Equal("No one in contoso.test has this card in serialNumber", w.Lookup.EmptyText);
        Assert.Equal(["badgeOfAnotherDomain is not in the schema of contoso.test – choose the card attribute in Settings"], w.Lookup.AttributeNotes);
    }

    [Fact]
    public async Task TheEmptySentence_NamesAnAttributeNoFormFits_NotTheReasonOfAMissingOne_AndTheThoroughReadIsOffered()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(settings: s =>
        {
            s.Attribute = "initials";
            s.LookupAttributes = ["badgeOfAnotherDomain"];
        });

        await w.ScanAsync(Card);

        Assert.Empty(w.Searches);
        Assert.Equal("No one in contoso.test has this card in initials", w.Lookup.EmptyText);
        Assert.Single(w.Lookup.AttributeNotes);
        Assert.True(w.Lookup.SearchEveryValueCommand.CanExecute(null));
    }

    [Fact]
    public async Task TwentyOwners_ReachTheSizeLimit_AndTheNoteSaysTheAttributeMayNotHoldCardNumbers()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            for (var i = 0; i < CardOwnerSearch.DefaultSizeLimit + 2; i++)
            {
                h.Builder.AddUser("Osoba", $"Testowa{i:D2}", attributes: new Dictionary<string, object?> { [Attr.SerialNumber] = Card });
            }
        });

        await w.ScanAsync(Card);

        Assert.Equal(CardOwnerSearch.DefaultSizeLimit, w.Lookup.Results.Count);
        Assert.Equal("At least 20 people have this value – check that serialNumber holds card numbers", w.Lookup.TooManyNote);
        Assert.Equal((PageStatusKind.Attention, "Number of owners found: 20"), (w.Lookup.Status.Current.Kind, w.Lookup.Status.Current.Message));
        Assert.Equal([ScanTone.Attention], w.Feedback.Tones);
    }

    [Fact]
    public async Task TheSameAnswerAgain_IsAnnouncedAgain()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        var announced = new List<string?>();
        w.Lookup.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CardOwnerLookupViewModel.Announcement) && w.Lookup.Announcement is { } text)
            {
                announced.Add(text);
            }
        };

        await w.ScanAsync(Card);
        w.Harness.Time.Advance(TimeSpan.FromSeconds(2));
        await w.ScanAsync(Card);

        Assert.Equal(["Jan Kowalski – Enabled", "Jan Kowalski – Enabled"], announced);
    }

    [Fact]
    public async Task TheThoroughRead_IsTheLookupThatRuns_AsAWhole()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
            CardOwnerLookupHarness.Cards(h, h.Company.MalgorzataWojcik, Attr.SerialNumber, "000077705923"));
        await w.ScanAsync("77705923");

        await w.Lookup.SearchEveryValueCommand.ExecuteAsync(null);

        Assert.Same(w.Lookup.SearchEveryValueCommand.ExecutionTask, w.Lookup.Lookup);
    }

    [Fact]
    public async Task ASettingsChangeOfAnotherWindow_IsUsedByTheNextLookup_AndRebuildsTheIdleStatus()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, FakeSchema.ULLegPracCsn, Card));
        Assert.Equal("Looking up cards in serialNumber (contoso.test)", w.Lookup.Status.Current.Message);
        Assert.Equal(KeyboardLineClassifier.DefaultScanGap, w.Lookup.Classifier.ScanGap);

        await w.Harness.Settings.UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = FakeSchema.ULLegPracCsn;
            s.CardAssignment.LookupAttributes = [Attr.EmployeeNumber];
            s.CardAssignment.Format.Prefix = "x";
            s.CardAssignment.ScanGap = 80;
        }, TestContext.Current.CancellationToken);

        Assert.Equal("Looking up cards in uLLegPracCSN, employeeNumber (contoso.test)", w.Lookup.Status.Current.Message);
        Assert.Equal(80, w.Lookup.Classifier.ScanGap);
        await w.ScanAsync("x" + Card);

        Assert.Equal("Jan Kowalski", Assert.Single(w.Lookup.Results).Name);
        Assert.Equal(Card, Assert.Single(w.Lookup.History).Number);
    }

    [Fact]
    public async Task TheTexts_ArePolish_InAPolishWindow()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"), seed: h =>
            CardOwnerLookupHarness.Cards(h, h.Company.ZbigniewKazmierczak, Attr.SerialNumber, Card));
        Assert.Equal("Wyszukiwanie właściciela karty", w.Lookup.WindowTitle);
        Assert.Equal("Karty są wyszukiwane w atrybucie serialNumber (domena contoso.test)", w.Lookup.Status.Current.Message);
        Assert.Equal("Gotowy – zeskanuj kartę", w.Lookup.ReadyText);

        await w.TypeAsync(Card);

        var zbigniew = Assert.Single(w.Lookup.Results);
        Assert.Equal("serialNumber = 04A1B2C3 (szesnastkowo)", zbigniew.CardLine);
        Assert.Contains((StatusPillKind.Error, "Wyłączone"), zbigniew.Pills.Select(p => (p.Kind, p.Text)));
        Assert.Equal("Wpisano ręcznie", Assert.Single(w.Lookup.History).TypedText);

        await w.TypeAsync("0A0B0C0D");
        Assert.Equal("Nikt w domenie contoso.test nie ma tej karty w atrybucie serialNumber", w.Lookup.EmptyText);
        Assert.Equal("Brak właściciela", w.Lookup.History[0].OutcomeText);

        // 77705923 is the decimal of 04 A1 B2 C3: Zbigniew matches only through the other reading.
        await w.ScanAsync("77705923");
        Assert.Equal("77 70 59 23 odczytany szesnastkowo, 04 A1 B2 C3 odczytany dziesiętnie", w.Lookup.SearchedNumbersText);
        Assert.Equal("Pasuje tylko, jeśli numer jest odczytany dziesiętnie – sprawdź ustawienia czytnika", Assert.Single(w.Lookup.Results).OtherReadingNote);
    }

    [Fact]
    public async Task AStrayScanAndAMissingLineEnd_AreSaidInTheNote_WithTheAttentionTone()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync();

        w.Lookup.ReportStrayScan("Properties – Jan Kowalski", CardStrayOutcome.Restored);
        Assert.Equal("A card was read into “Properties – Jan Kowalski” and was not used. The field was restored", w.Lookup.Note!.Text);

        w.Lookup.ReportNoLineEnd();
        Assert.Equal("The reader sends no line end", w.Lookup.Note!.Text);
        var action = Assert.Single(w.Lookup.Note.Actions);
        action.Command.Execute(action.Parameter);
        await B2Harness.WaitUntilAsync(() => w.Settings.Format.EndLinesAfterPause);
        Assert.True(w.Lookup.EndLinesAfterPause);
        Assert.Equal([ScanTone.Attention, ScanTone.Attention], w.Feedback.Tones);
    }

    [Fact]
    public async Task TheReadyNote_FollowsTheKeyboardAndCarriesTheGuardNote()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync();

        Assert.True(w.Lookup.TakesLines);
        Assert.Equal("Ready – scan a card", w.Lookup.ReadyText);
        Assert.Equal(
            "While this window is open, very fast typing ending with Enter in other windows of the program is stopped",
            w.Lookup.GuardNote);
        w.Lookup.HasKeyboard = false;
        Assert.Equal("Paused – this window does not have the keyboard", w.Lookup.ReadyText);
        Assert.Null(((ICardScanTarget)w.Lookup).UndoCommand);
    }

    [Fact]
    public async Task NothingOfALookup_ReachesTheSettingsOrTheStatusLog()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h =>
        {
            CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, PrintedNumber);
            CardOwnerLookupHarness.Cards(h, h.Company.LukaszWisniewski, Attr.SerialNumber, "0A0B0C0D");
            CardOwnerLookupHarness.Cards(h, h.Company.MalgorzataWojcik, Attr.SerialNumber, "0A:0B:0C:0D");
        });
        var logs = new List<string>();
        w.Lookup.Status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PageStatusHolder.Current))
            {
                logs.Add(w.Lookup.Status.Current.Log.ToString());
            }
        };

        await w.ScanAsync(Card);
        await w.Lookup.UseThisFormatCommand.ExecuteAsync(null);
        await w.TypeAsync("0A0B0C0D");
        await w.ScanAsync("1122334455");
        await w.Lookup.SearchEveryValueCommand.ExecuteAsync(null);
        await w.ScanAsync("ZZZ");

        Assert.NotEmpty(logs);
        var settings = JsonSerializer.Serialize(w.Harness.Settings.Current);
        foreach (var value in new[] { Card, PrintedNumber, "0A0B0C0D", "1122334455", "ZZZ", "Jan", "Kowalski", "Łukasz", "Małgorzata", "contoso" })
        {
            Assert.DoesNotContain(logs, l => l.Contains(value, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(value, settings, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ToString_NamesCountsOnly()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);

        var texts = new[]
        {
            w.Lookup.ToString(),
            w.Lookup.Results[0].ToString(),
            w.Lookup.Results[0].Pills[0].ToString(),
            w.Lookup.History[0].ToString(),
            w.Lookup.Results[0].Context.ToString(),
            new CardOwnerLookupQuerySummary(CardLookupQuery.Parse(Card, new CardInputFormat())).ToString(),
            new CardOwnerLookupViewModel.RecentLine(Card, w.Harness.Time.GetUtcNow()).ToString(),
            new CardOwnerLookupViewModel.PreviewLine(Card, 10).ToString(),
        };

        Assert.Equal("CardOwnerLookupViewModel { Results = 1, History = 1 }", texts[0]);
        Assert.Equal("CardOwnerLookupContext { Attributes = 1, Typed = False, Thorough = False }", texts[4]);
        Assert.Equal("CardOwnerLookupQuerySummary { Numbers = 1 }", texts[5]);
        Assert.Equal("RecentLine { Length = 8 }", texts[6]);
        Assert.Equal("PreviewLine { Length = 8 }", texts[7]);
        foreach (var text in texts)
        {
            Assert.DoesNotContain(Card, text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Kowalski", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Enabled", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Dispose_DropsTheResultsAndTheHistory()
    {
        var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);
        var reader = w.Lookup.Results[0].Context.Reader;

        w.Dispose();

        Assert.True(reader.IsDetached);
        Assert.Empty(w.Lookup.Results);
        Assert.Empty(w.Lookup.History);
        Assert.Null(w.Lookup.SelectedResult);
        Assert.False(w.Lookup.TakesLines);
        w.Lookup.SubmitLine(Card, CardWalkHarness.ScanTiming(Card));
        Assert.Single(w.Searches);
    }

    [Fact]
    public async Task TheFactory_CreatesTheLookup()
    {
        var harness = await B2Harness.CreateAsync(cardsSchema: true);

        using var lookup = harness.Factory.CreateCardOwnerLookup();

        Assert.Equal("Find card owner", lookup.WindowTitle);
        Assert.True(lookup.TakesLines);
    }
}
