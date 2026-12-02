using System.ComponentModel;
using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Core.Model;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// One person of the card walk (design note docs/dev/phase3-card-assignment.md D3, D10, D12, D13): the state pill with its
/// text, the markers, the card value, what the row asks the planner for, and the snapshot Undo last scan restores.
/// </summary>
public sealed class CardPersonRowViewModelTests
{
    private const string JanDn = "CN=Jan Kowalski,OU=Pracownicy,DC=contoso,DC=test";
    private static readonly Guid JanGuid = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff");
    private static readonly ILocalizer English = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));
    private static readonly ILocalizer Polish = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));

    private static CardPersonRowViewModel Jan(IReadOnlyList<string>? values = null, bool singleValued = false, ILocalizer? localizer = null)
    {
        var row = new CardPersonRowViewModel(localizer ?? English, 2, JanDn);
        row.SetPerson(new CardPersonInfo(JanGuid, ObjectKind.User, JanDn, "Jan Kowalski")
        {
            Login = "jan.kowalski",
            Department = "Księgowość",
            Title = "Główny księgowy",
        });
        row.SetCurrentValues(values ?? [], singleValued);
        return row;
    }

    private static CardScan Scan(string value, CardReadOrigin origin = CardReadOrigin.KeyboardScan) =>
        new(value, new CardUid(Convert.FromHexString(value.Length % 2 == 0 && value.All(char.IsAsciiHexDigit) ? value : "04A1B2C3")), value, origin);

    private static CardHolderMatch AnnaHolds(string stored, string reading) =>
        new(new CardHolder(Guid.NewGuid(), "CN=Anna Nowak,OU=Pracownicy,DC=contoso,DC=test", "Anna Nowak", [stored]), stored, reading);

    [Fact]
    public void BeforeTheRead_TheRowShowsTheDnsName_AndWaits()
    {
        var row = new CardPersonRowViewModel(English, 0, JanDn);

        Assert.Equal("Jan Kowalski", row.Name);
        Assert.Equal(1, row.Number);
        Assert.Equal(0, row.Index);
        Assert.False(row.IsRead);
        Assert.Null(row.ObjectGuid);
        Assert.Equal(CardRowState.Waiting, row.State);
        Assert.Null(row.ToAssignment());
    }

    [Fact]
    public void AfterTheRead_ThePersonIsShown()
    {
        var row = Jan();

        Assert.True(row.IsRead);
        Assert.Equal(JanGuid, row.ObjectGuid);
        Assert.Equal(ObjectKind.User, row.Kind);
        Assert.Equal("Jan Kowalski", row.Name);
        Assert.Equal("jan.kowalski", row.Login);
        Assert.Equal("Księgowość", row.Department);
        Assert.Equal("Główny księgowy", row.Title);
        Assert.Equal(3, row.Number);
    }

    [Fact]
    public void ThePerson_IsReadFromWhatTheWalkReads()
    {
        // D3: displayName (else cn), sAMAccountName, department, title, objectGUID and the kind.
        var found = new DirectoryObject(JanDn,
        [
            new AttributeValues(Core.ActiveDirectory.Attr.ObjectGuid, [JanGuid.ToByteArray()]),
            new AttributeValues(Core.ActiveDirectory.Attr.ObjectClass, ["top", "person", "organizationalPerson", "user"]),
            new AttributeValues(Core.ActiveDirectory.Attr.Cn, ["Jan Kowalski"]),
            new AttributeValues(Core.ActiveDirectory.Attr.DisplayName, ["Kowalski Jan (Księgowość)"]),
            new AttributeValues(Core.ActiveDirectory.Attr.SamAccountName, ["jan.kowalski"]),
            new AttributeValues(Core.ActiveDirectory.Attr.Department, ["Księgowość"]),
        ]);
        var withoutDisplayName = new DirectoryObject(JanDn,
        [
            new AttributeValues(Core.ActiveDirectory.Attr.ObjectGuid, [JanGuid.ToByteArray()]),
            new AttributeValues(Core.ActiveDirectory.Attr.Cn, ["Jan Kowalski"]),
        ]);

        var person = CardPersonInfo.From(found)!;

        Assert.Equal(JanGuid, person.ObjectGuid);
        Assert.Equal(ObjectKind.User, person.Kind);
        Assert.Equal("Kowalski Jan (Księgowość)", person.Name);
        Assert.Equal("jan.kowalski", person.Login);
        Assert.Equal("Księgowość", person.Department);
        Assert.Equal(string.Empty, person.Title);
        Assert.Equal("Jan Kowalski", CardPersonInfo.From(withoutDisplayName)!.Name);
        Assert.Null(CardPersonInfo.From(new DirectoryObject(JanDn, [])));
        Assert.Contains(Core.ActiveDirectory.Attr.ObjectGuid, CardPersonInfo.Attributes);
        Assert.Contains(Core.ActiveDirectory.Attr.SamAccountName, CardPersonInfo.Attributes);
    }

    [Fact]
    public void Waiting_AndHasACard()
    {
        var waiting = Jan();
        var hasCard = Jan(["0A0B0C0D", "0B0B0C0D"]);

        Assert.Equal(CardRowState.Waiting, waiting.State);
        Assert.Equal("Waiting", waiting.StateText);
        Assert.Equal(StatusPillKind.Unknown, waiting.PillKind);
        Assert.Equal(string.Empty, waiting.CardText);
        Assert.Equal(CardRowState.HasCard, hasCard.State);
        Assert.Equal("Has a card", hasCard.StateText);
        Assert.Equal(StatusPillKind.Info, hasCard.PillKind);
        Assert.Equal("0A0B0C0D, 0B0B0C0D", hasCard.CardText);
    }

    [Fact]
    public void PeopleWithACard_AwaitACard_OnlyWhenIncluded()
    {
        var waiting = Jan();
        var hasCard = Jan(["0A0B0C0D"]);
        var scanned = Jan();
        scanned.Assign(Scan("04A1B2C3"), CardCheck.Free);

        Assert.True(waiting.AwaitsCard(includePeopleWithCard: false));
        Assert.False(hasCard.AwaitsCard(includePeopleWithCard: false));
        Assert.True(hasCard.AwaitsCard(includePeopleWithCard: true));
        Assert.False(scanned.AwaitsCard(includePeopleWithCard: true));
    }

    [Fact]
    public void AScanThatIsFree_IsScanned_AndPlannedAsAReplace()
    {
        var row = Jan();

        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        var assignment = row.ToAssignment()!;

        Assert.Equal(CardRowState.Scanned, row.State);
        Assert.Equal("Scanned", row.StateText);
        Assert.Equal(StatusPillKind.Ok, row.PillKind);
        Assert.Equal("04A1B2C3", row.CardText);
        Assert.Empty(row.Markers);
        Assert.False(row.NeedsAttention);
        Assert.Equal(JanGuid, assignment.ObjectGuid);
        Assert.Equal(JanDn, assignment.DistinguishedName);
        Assert.Equal("04A1B2C3", assignment.Value);
        Assert.Equal(3, assignment.SourceRow);
        Assert.Equal(ValueAssignmentKind.Replace, assignment.Kind);
        Assert.Empty(assignment.WarningCodes);
    }

    [Fact]
    public void TheSourceRow_IsTheNumberTheWalkShows_CountedFromOne()
    {
        // ObjectPlan.SourceRow is 1-based (the bulk planner, CSV import), and the preview hides #0.
        var first = new CardPersonRowViewModel(English, 0, JanDn);
        first.SetPerson(new CardPersonInfo(JanGuid, ObjectKind.User, JanDn, "Jan Kowalski"));
        first.SetCurrentValues([], singleValued: false);

        first.Assign(Scan("04A1B2C3"), CardCheck.Free);

        Assert.Equal(1, first.Number);
        Assert.Equal(1, first.ToAssignment()!.SourceRow);
    }

    [Fact]
    public void TheCheck_GivesCheckingInUseAndNotChecked()
    {
        var row = Jan();
        var anna = AnnaHolds("3283263748", "decimal-reversed");

        row.Assign(Scan("04A1B2C3"), CardCheck.Pending);
        Assert.Equal(CardRowState.Checking, row.State);
        Assert.Equal("Checking…", row.StateText);
        Assert.Equal(StatusPillKind.Unknown, row.PillKind);

        row.SetCheck(CardCheck.InUse(anna));
        Assert.Equal(CardRowState.InUse, row.State);
        Assert.Equal("In use", row.StateText);
        Assert.Equal(StatusPillKind.Error, row.PillKind);
        Assert.True(row.NeedsAttention);
        Assert.Same(anna, row.Check.Holder);
        Assert.NotNull(row.ToAssignment());

        row.SetCheck(CardCheck.Failed);
        Assert.Equal(CardRowState.NotChecked, row.State);
        Assert.Equal("Not checked", row.StateText);
        Assert.Equal(StatusPillKind.Attention, row.PillKind);
        Assert.True(row.NeedsAttention);
        Assert.Null(row.Check.Holder);
    }

    [Fact]
    public void TheSameCardInAnotherFormat_AlreadyHolds_AndCanBeStoredInTheChosenFormat()
    {
        // D10: the person holds 04 A1 B2 C3 as reversed decimal; the walk writes hex upper.
        var row = Jan(["3283263748"]);

        row.Assign(Scan("04A1B2C3"), CardCheck.Free);

        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        Assert.Equal("Already holds", row.StateText);
        Assert.Equal(StatusPillKind.Info, row.PillKind);
        Assert.Equal("3283263748", row.StoredAs);
        Assert.Equal("3283263748", row.CardText);
        Assert.True(row.CanStoreInChosenFormat);
        Assert.False(row.CanKeepOldCard);
        Assert.Empty(row.Markers);
        Assert.Equal(ValueAssignmentKind.Replace, row.ToAssignment()!.Kind);

        row.SetStoreInChosenFormat(true);
        var rewrite = row.ToAssignment()!;

        Assert.Equal(CardRowState.Scanned, row.State);
        Assert.Equal("3283263748 → 04A1B2C3", row.CardText);
        Assert.Equal(ValueAssignmentKind.Rewrite, rewrite.Kind);
        Assert.Equal("3283263748", rewrite.RewriteOf);
        Assert.Equal("04A1B2C3", rewrite.Value);
    }

    [Fact]
    public void TheSameCardTwice_OneCopyInTheChosenFormat_HasNothingToRewrite()
    {
        // StoredAs prefers the copy that already is the value: a rewrite of the other copy would store the value twice.
        var row = Jan(["04a1b2c3", "04A1B2C3"]);

        row.Assign(Scan("04A1B2C3"), CardCheck.Free);

        Assert.Equal("04A1B2C3", row.StoredAs);
        Assert.False(row.CanStoreInChosenFormat);
        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        row.SetStoreInChosenFormat(true);
        Assert.NotEqual(ValueAssignmentKind.Rewrite, row.ToAssignment()!.Kind);
    }

    [Fact]
    public void TheSameCardInTheChosenFormat_HasNothingToRewrite()
    {
        var row = Jan(["04A1B2C3"]);

        row.Assign(Scan("04A1B2C3"), CardCheck.Free);

        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        Assert.False(row.CanStoreInChosenFormat);
    }

    [Fact]
    public void AlreadyHolds_ComesBeforeTheCheck()
    {
        // The planner's first rule (D13): a card the person holds is a no-op, whoever else holds it too.
        var row = Jan(["04a1b2c3"]);

        row.Assign(Scan("04A1B2C3"), CardCheck.InUse(AnnaHolds("04-A1-B2-C3", "hex")));

        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        Assert.False(row.NeedsAttention);
    }

    [Fact]
    public void AMultiValuedAttribute_ReplacesTheOldCardByDefault_OrKeepsIt()
    {
        var row = Jan(["0A0B0C0D"]);

        row.Assign(Scan("04A1B2C3"), CardCheck.Free);

        Assert.Equal(CardRowState.Scanned, row.State);
        Assert.Equal(["0A0B0C0D"], row.OtherValues);
        Assert.True(row.CanKeepOldCard);
        Assert.Equal("Replaces 0A0B0C0D", Assert.Single(row.MarkerTexts));
        Assert.Equal("04A1B2C3", row.CardText);
        Assert.Equal(ValueAssignmentKind.Replace, row.ToAssignment()!.Kind);

        row.SetKeepOldCard(true);

        Assert.Equal("2 cards", Assert.Single(row.MarkerTexts));
        Assert.Equal(ValueAssignmentKind.Add, row.ToAssignment()!.Kind);
        Assert.Empty(row.ToAssignment()!.WarningCodes);
    }

    [Fact]
    public void ASingleValuedAttribute_ShowsCurrentToNew_AndCannotKeepTheOldCard()
    {
        var row = Jan(["0A0B0C0D"], singleValued: true);

        row.Assign(Scan("04A1B2C3"), CardCheck.Free);

        Assert.True(row.IsSingleValued);
        Assert.Equal("0A0B0C0D → 04A1B2C3", row.CardText);
        Assert.Empty(row.Markers);
        Assert.False(row.CanKeepOldCard);
        row.SetKeepOldCard(true);
        Assert.False(row.KeepOldCard);
        Assert.Equal(ValueAssignmentKind.Replace, row.ToAssignment()!.Kind);
    }

    [Fact]
    public void KeepTheOldCard_IsIgnored_WhereItDoesNotApply()
    {
        // D10: the toggle shows only where the card replaces other values. A call anyway must not turn into an Add once a
        // value appears before planning (the planner would keep that value with SecondValue instead of replacing it).
        var row = Jan();
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        Assert.False(row.CanKeepOldCard);

        row.SetKeepOldCard(true);
        Assert.False(row.KeepOldCard);

        row.SetCurrentValues(["0A0B0C0D"], singleValued: false);

        Assert.True(row.CanKeepOldCard);
        Assert.False(row.KeepOldCard);
        Assert.Equal("Replaces 0A0B0C0D", Assert.Single(row.MarkerTexts));
        Assert.Equal(ValueAssignmentKind.Replace, row.ToAssignment()!.Kind);
    }

    [Fact]
    public void KeepTheOldCard_CountsOnlyWhileItApplies_AndTheChoiceStays()
    {
        var row = Jan(["0A0B0C0D"]);
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        row.SetKeepOldCard(true);

        // The old card was removed meanwhile: nothing to keep, a plain Replace.
        row.SetCurrentValues([], singleValued: false);
        Assert.False(row.KeepOldCard);
        Assert.Equal(ValueAssignmentKind.Replace, row.ToAssignment()!.Kind);

        row.SetCurrentValues(["0A0B0C0D"], singleValued: false);
        Assert.True(row.KeepOldCard);
        Assert.Equal(ValueAssignmentKind.Add, row.ToAssignment()!.Kind);
    }

    [Fact]
    public void TheMarkers_InTheNotesOrder_AndTheirWarningCodes()
    {
        var row = Jan(["0A0B0C0D"]);
        var scan = Scan("04A1B2C3", CardReadOrigin.KeyboardTyped) with { DigitsOnly = true, UnusualLength = true };

        row.Assign(scan, CardCheck.Free, replaced: true, movedFrom: "Anna Nowak");

        Assert.Equal(
            ["Typed by hand", "Replaced", "Replaces 0A0B0C0D", "Moved from Anna Nowak", "Digits only", "Unusual length"],
            row.MarkerTexts);
        Assert.Equal("Typed by hand · Replaced · Replaces 0A0B0C0D · Moved from Anna Nowak · Digits only · Unusual length", row.MarkersText);
        Assert.Equal(
            [CardIssueCodes.TypedByHand, CardIssueCodes.Replaced, CardIssueCodes.Moved, CardIssueCodes.DigitsOnly, CardIssueCodes.UnusualLength],
            row.ToAssignment()!.WarningCodes);
        Assert.True(row.Scan!.IsTyped);
    }

    [Fact]
    public void TheMarkersAndPills_InPolish()
    {
        var row = Jan(["0A0B0C0D", "0B0B0C0D", "0C0B0C0D", "0D0B0C0D"], localizer: Polish);

        row.Assign(Scan("04A1B2C3", CardReadOrigin.KeyboardTyped), CardCheck.Pending, movedFrom: "Łucja Żak");
        row.SetKeepOldCard(true);

        Assert.Equal("Sprawdzanie…", row.StateText);
        Assert.Equal(["Wpisano ręcznie", "5 kart", "Przeniesiono od: Łucja Żak"], row.MarkerTexts);
        row.SetKeepOldCard(false);
        Assert.Equal("Zastępuje 0A0B0C0D, 0B0B0C0D, 0C0B0C0D, 0D0B0C0D", row.MarkerTexts[1]);
        row.Skip();
        Assert.Equal("Pominięto", row.StateText);
    }

    [Fact]
    public void Skip_LeavesThePersonOut_AndUnskipBringsThemBack()
    {
        var row = Jan();
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);

        row.Skip();

        Assert.Equal(CardRowState.Skipped, row.State);
        Assert.Equal("Skipped", row.StateText);
        Assert.Equal(StatusPillKind.Unknown, row.PillKind);
        Assert.Null(row.ToAssignment());
        Assert.False(row.AwaitsCard(includePeopleWithCard: true));

        row.Unskip();

        Assert.Equal(CardRowState.Scanned, row.State);
    }

    [Fact]
    public void APersonThatCannotBeRead_IsLeftOut()
    {
        var row = new CardPersonRowViewModel(English, 4, JanDn);

        row.MarkNotFound();

        Assert.True(row.IsMissing);
        Assert.Equal(CardRowState.Skipped, row.State);
        Assert.Equal("Not found", row.StateText);
        Assert.False(row.AwaitsCard(includePeopleWithCard: true));
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        Assert.Null(row.ToAssignment());
    }

    [Fact]
    public void APersonNotFoundOnALaterRead_IsMissing_AndNoLongerNotAllowed()
    {
        // docs/dev/phase3-card-lookup.md T5: whether the classes allow the attribute was a fact of the earlier read only.
        var row = Jan();
        row.SetAllowed(false);
        Assert.True(row.IsNotAllowed);

        row.MarkNotFound();

        Assert.True(row.IsMissing);
        Assert.False(row.IsNotAllowed);
        Assert.True(row.IsLeftOut);
        Assert.Equal("Not found", row.StateText);
    }

    [Fact]
    public void RemoveCard_GoesBackToWaiting_OrHasACard()
    {
        var waiting = Jan();
        var hasCard = Jan(["0A0B0C0D"]);
        waiting.Assign(Scan("04A1B2C3", CardReadOrigin.KeyboardTyped), CardCheck.InUse(AnnaHolds("04A1B2C3", "hex")), replaced: true);
        hasCard.Assign(Scan("04A1B2C3"), CardCheck.Free);
        hasCard.SetKeepOldCard(true);

        waiting.RemoveCard();
        hasCard.RemoveCard();

        Assert.Equal(CardRowState.Waiting, waiting.State);
        Assert.Null(waiting.Scan);
        Assert.Empty(waiting.Markers);
        Assert.Equal(CardCheckKind.Pending, waiting.Check.Kind);
        Assert.False(waiting.Replaced);
        Assert.Equal(CardRowState.HasCard, hasCard.State);
        Assert.False(hasCard.KeepOldCard);
        Assert.Null(hasCard.ToAssignment());
    }

    [Fact]
    public void ASnapshot_RestoresTheRowAsItWas()
    {
        // Undo last scan (D3): the walk keeps a stack of snapshots and restores the row's earlier state, a replaced scan included.
        var row = Jan();
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        var before = row.Capture();

        row.Assign(Scan("0BB2C3D4"), CardCheck.Pending, replaced: true);
        Assert.True(row.Replaced);
        row.Restore(before);

        Assert.Equal("04A1B2C3", row.Scan!.Value);
        Assert.False(row.Replaced);
        Assert.Equal(CardRowState.Scanned, row.State);

        var empty = Jan();
        var waiting = empty.Capture();
        empty.Assign(Scan("04A1B2C3"), CardCheck.Free, movedFrom: "Anna Nowak");
        empty.Skip();
        empty.Restore(waiting);
        Assert.Equal(CardRowState.Waiting, empty.State);
        Assert.Null(empty.MovedFrom);
    }

    [Fact]
    public void Rerender_ShowsTheScanInTheNewFormat_AndDecidesAgainWhatThePersonHolds()
    {
        // After Apply (D8) a row keeps its bytes and raw text; only the value to store changes.
        var row = Jan(["3283263748"]);
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        Assert.True(row.CanStoreInChosenFormat);

        row.Rerender("3283263748");

        Assert.Equal("3283263748", row.Scan!.Value);
        Assert.Equal("04A1B2C3", row.Scan.RawText);
        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        Assert.False(row.CanStoreInChosenFormat);
    }

    [Fact]
    public void StoreInTheChosenFormat_NoLongerApplies_WhenApplyRendersTheStoredText()
    {
        // D10, D13: the stored text is now the value to store, so there is nothing to rewrite - the row already holds the card
        // and asks for no rewrite of a value into itself (which the planner would make a no-op behind a Scanned row).
        var row = Jan(["3283263748"]);
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        row.SetStoreInChosenFormat(true);
        Assert.Equal(CardRowState.Scanned, row.State);

        row.Rerender("3283263748");

        Assert.False(row.CanStoreInChosenFormat);
        Assert.False(row.StoreInChosenFormat);
        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        Assert.Equal("3283263748", row.CardText);
        var assignment = row.ToAssignment()!;
        Assert.NotEqual(ValueAssignmentKind.Rewrite, assignment.Kind);
        Assert.Null(assignment.RewriteOf);

        // The operator's choice stays: a format that renders the card differently again makes the row a rewrite again.
        row.Rerender("04A1B2C3");

        Assert.True(row.StoreInChosenFormat);
        Assert.Equal(CardRowState.Scanned, row.State);
        Assert.Equal(ValueAssignmentKind.Rewrite, row.ToAssignment()!.Kind);
    }

    [Fact]
    public void StoreInTheChosenFormat_NoLongerApplies_WhenTheValuesReadAgainHoldTheNewText()
    {
        var row = Jan(["3283263748"]);
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        row.SetStoreInChosenFormat(true);

        row.SetCurrentValues(["04A1B2C3"], singleValued: false);

        Assert.False(row.StoreInChosenFormat);
        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        Assert.NotEqual(ValueAssignmentKind.Rewrite, row.ToAssignment()!.Kind);
    }

    [Fact]
    public void StoreInTheChosenFormat_IsIgnored_WhereItDoesNotApply()
    {
        // The toggle is hidden there; a call anyway must not come back as a rewrite after a later Apply.
        var row = Jan(["04A1B2C3"]);
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);

        row.SetStoreInChosenFormat(true);

        Assert.False(row.StoreInChosenFormat);
        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        Assert.Equal(ValueAssignmentKind.Replace, row.ToAssignment()!.Kind);

        row.Rerender("3283263748");

        Assert.True(row.CanStoreInChosenFormat);
        Assert.False(row.StoreInChosenFormat);
        Assert.Equal(CardRowState.AlreadyHolds, row.State);
    }

    [Fact]
    public async Task TheRow_AndThePlanner_AgreeOnStoreInTheChosenFormat_AcrossApply()
    {
        // D13: the preview cannot contradict the walk - the row is a change exactly when the planner plans one.
        var builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(cards: true));
        var company = builder.AddSampleCompany();
        builder.Session.SetValues(company.JanKowalski, Core.ActiveDirectory.Attr.SerialNumber, "3283263748");
        var guid = Guid.Parse(Assert.Single(builder.Session.GetValues(company.JanKowalski, Core.ActiveDirectory.Attr.ObjectGuid)));
        var row = new CardPersonRowViewModel(English, 0, company.JanKowalski);
        row.SetPerson(new CardPersonInfo(guid, ObjectKind.User, company.JanKowalski, "Jan Kowalski"));
        row.SetCurrentValues(["3283263748"], singleValued: false);
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        row.SetStoreInChosenFormat(true);
        var planner = new ValueAssignmentPlanner(TimeProvider.System);
        Task<ChangePlan> PlanAsync() => planner.PlanAsync(builder.Session,
            new ValueAssignmentRequest(Core.ActiveDirectory.Attr.SerialNumber, [row.ToAssignment()!]) { Uniqueness = CardUidKeyer.Instance },
            null, null, TestContext.Current.CancellationToken);

        var rewrite = await PlanAsync();
        Assert.Equal(CardRowState.Scanned, row.State);
        Assert.Equal(1, rewrite.ExecutableCount);

        row.Rerender("3283263748");
        var noOp = await PlanAsync();

        Assert.Equal(CardRowState.AlreadyHolds, row.State);
        Assert.Equal(0, noOp.ExecutableCount);
        Assert.Contains(noOp.Objects.SelectMany(o => o.Issues.Concat(o.Changes.SelectMany(c => c.Issues))), i => i.Code == IssueCodes.AlreadyHolds);
    }

    [Fact]
    public void NewCurrentValues_DecideTheStateAgain()
    {
        // After Back from the results (D14) the values are read again: the executed card is then held.
        var row = Jan();
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);

        row.SetCurrentValues(["04A1B2C3"], singleValued: false);

        Assert.Equal(CardRowState.AlreadyHolds, row.State);
    }

    [Fact]
    public void AChange_RaisesTheDerivedTexts_AndALanguageChangeRaisesThemToo()
    {
        var row = Jan();
        var raised = new List<string?>();
        ((INotifyPropertyChanged)row).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        Assert.Contains(nameof(CardPersonRowViewModel.State), raised);
        Assert.Contains(nameof(CardPersonRowViewModel.StateText), raised);
        Assert.Contains(nameof(CardPersonRowViewModel.PillKind), raised);
        Assert.Contains(nameof(CardPersonRowViewModel.CardText), raised);
        Assert.Contains(nameof(CardPersonRowViewModel.MarkersText), raised);

        raised.Clear();
        row.RefreshTexts();
        Assert.Contains(nameof(CardPersonRowViewModel.StateText), raised);
        Assert.Contains(nameof(CardPersonRowViewModel.MarkersText), raised);
    }

    [Fact]
    public void TheRowsChoices_AreObservable()
    {
        // D10: a view bound to Keep the old card too, Store in the chosen format and the markers must follow Undo last scan,
        // a new scan, Skip and Remove card.
        var row = Jan(["0A0B0C0D"]);
        var raised = new List<string?>();
        ((INotifyPropertyChanged)row).PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        row.Assign(Scan("04A1B2C3"), CardCheck.Free);
        var before = row.Capture();
        row.SetKeepOldCard(true);
        Assert.Contains(nameof(CardPersonRowViewModel.KeepOldCard), raised);

        raised.Clear();
        row.Restore(before);
        Assert.False(row.KeepOldCard);
        Assert.Contains(nameof(CardPersonRowViewModel.KeepOldCard), raised);
        Assert.Contains(nameof(CardPersonRowViewModel.StoreInChosenFormat), raised);
        Assert.Contains(nameof(CardPersonRowViewModel.Replaced), raised);
        Assert.Contains(nameof(CardPersonRowViewModel.MovedFrom), raised);

        raised.Clear();
        row.Skip();
        Assert.Contains(nameof(CardPersonRowViewModel.Skipped), raised);

        raised.Clear();
        row.MarkNotFound();
        Assert.Contains(nameof(CardPersonRowViewModel.IsMissing), raised);

        var holds = Jan(["3283263748"]);
        holds.Assign(Scan("04A1B2C3"), CardCheck.Free);
        raised.Clear();
        ((INotifyPropertyChanged)holds).PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        holds.SetStoreInChosenFormat(true);
        Assert.Contains(nameof(CardPersonRowViewModel.StoreInChosenFormat), raised);
    }

    [Fact]
    public void CurrentAndHighlighted_AreObservable()
    {
        var row = Jan();
        var raised = new List<string?>();
        ((INotifyPropertyChanged)row).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        row.IsCurrent = true;
        row.IsHighlighted = true;

        Assert.Equal([nameof(CardPersonRowViewModel.IsCurrent), nameof(CardPersonRowViewModel.IsHighlighted)], raised);
    }

    [Fact]
    public void ToString_HoldsNoNameDnOrCardValue()
    {
        var row = Jan(["0A0B0C0D"]);
        row.Assign(Scan("04A1B2C3"), CardCheck.InUse(AnnaHolds("04A1B2C3", "hex")), movedFrom: "Anna Nowak");
        var texts = new[]
        {
            row.ToString(), row.Scan!.ToString(), row.Check.ToString(), row.Capture().ToString(), row.Markers[0].ToString(),
            new CardPersonInfo(JanGuid, ObjectKind.User, JanDn, "Jan Kowalski") { Login = "jan.kowalski" }.ToString(),
        };

        foreach (var text in texts)
        {
            Assert.DoesNotContain("Kowalski", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Nowak", text, StringComparison.Ordinal);
            Assert.DoesNotContain("04A1B2C3", text, StringComparison.Ordinal);
            Assert.DoesNotContain("0A0B0C0D", text, StringComparison.Ordinal);
            Assert.DoesNotContain("DC=contoso", text, StringComparison.Ordinal);
        }

        Assert.Equal("Card row 3 { State = InUse }", row.ToString());
    }
}
