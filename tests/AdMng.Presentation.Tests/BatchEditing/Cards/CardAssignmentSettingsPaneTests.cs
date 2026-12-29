using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.GroupPolicy;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The settings pane of the card walk (design note docs/dev/phase3-card-assignment.md D8, D9): the choices are a draft with
/// Apply and Cancel, Apply says what it will do, a format change re-renders the scanned cards with no directory call, another
/// attribute reads the values and the assigned cards again, and the attribute picker lists what fits.
/// </summary>
public sealed class CardAssignmentSettingsPaneTests
{
    private const string CardA = "04A1B2C3";
    private const string CardB = "0BB2C3D4";

    [Fact]
    public async Task ThePane_IsADraft_CancelChangesNothing()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);

        w.Walk.OpenSettingsCommand.Execute(null);

        var pane = w.Walk.SettingsPane;
        Assert.NotNull(pane);
        Assert.True(w.Walk.IsSettingsOpen);
        Assert.False(w.Walk.IsScanning);
        Assert.Equal("Paused – close the settings to scan", w.Walk.ReadyText);
        Assert.Equal(CardOutputEncoding.HexUpper, pane.OutputEncoding);
        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.ByteOrder = CardByteOrder.Reversed;
        Assert.Equal(CardA, w.Jan.Scan?.Value);

        w.Walk.CancelSettingsCommand.Execute(null);

        Assert.Null(w.Walk.SettingsPane);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal(CardOutputEncoding.HexUpper, w.Settings.Format.OutputEncoding);
        Assert.True(w.Walk.IsScanning);
    }

    [Fact]
    public async Task Apply_OfAFormat_SaysHowManyCards_AndReRendersThemWithNoDirectoryCall()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        Assert.Equal("Apply", pane.ApplyText);

        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.ByteOrder = CardByteOrder.Reversed;

        Assert.Equal("Apply – 2 scanned cards will be shown in the new format", pane.ApplyText);
        await w.Walk.PhotoRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        using var held = new HeldDirectoryCall(w.Session);
        var before = w.Session.Operations.Count;
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.Null(w.Walk.SettingsPane);
        Assert.Equal("3283263748", w.Jan.Scan?.Value);
        Assert.Equal(CardA, w.Jan.Scan?.RawText);
        Assert.False(held.Reached.IsCompleted);
        Assert.Equal(before, w.Session.Operations.Count);
        Assert.Equal(CardOutputEncoding.Decimal, w.Settings.Format.OutputEncoding);
        Assert.Equal(CardByteOrder.Reversed, w.Settings.Format.ByteOrder);
        Assert.Equal("3283263748", w.Walk.BuildAssignmentRequest().Assignments[0].Value);
    }

    [Fact]
    public async Task TheLivePreview_ShowsTheLastScanInTheDraftsFormat_AndTheOtherFormats()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("04 A1 B2 C3", gap: 12);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        var preview = pane.LivePreview;
        Assert.NotNull(preview);
        Assert.Equal("04·A1·B2·C3", preview.RawText);
        Assert.Equal(4, preview.ByteCount);
        Assert.Equal(CardA, preview.Value);
        Assert.Equal(12, preview.LargestGap);
        Assert.Contains(preview.OtherFormats, f => f.Value == "3283263748");
        Assert.Equal("Example: 04A1B2C3", pane.Example);

        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.ByteOrder = CardByteOrder.Reversed;

        Assert.Equal("3283263748", pane.LivePreview?.Value);
        Assert.Equal("Example: 3283263748", pane.Example);
        Assert.DoesNotContain("3283263748", pane.LivePreview!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheApplyOfAnotherCardWindow_DoesNotChangeTheFormatOfThisWalk()
    {
        // The settings are shared by every window; a walk keeps the choices it opened with (or applied) until it applies new
        // ones, so its cards never change format under the operator's hands.
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        using var other = new CardAssignmentViewModel(w.Harness.Services, new CardAssignmentRequest([w.Company.PawelLewandowski]));
        other.OpenSettingsCommand.Execute(null);
        other.SettingsPane!.OutputEncoding = CardOutputEncoding.Decimal;
        other.SettingsPane.IncludePeopleWithCard = true;
        await other.ApplySettingsCommand.ExecuteAsync(null);
        Assert.Equal(CardOutputEncoding.Decimal, w.Settings.Format.OutputEncoding);

        w.Scan(CardB);

        Assert.Equal(CardB, w.Lukasz.Scan?.Value);
        w.Walk.OpenSettingsCommand.Execute(null);
        Assert.Equal(CardOutputEncoding.HexUpper, w.Walk.SettingsPane!.OutputEncoding);
        Assert.False(w.Walk.SettingsPane.IncludePeopleWithCard);
    }

    [Fact]
    public async Task Apply_OfAFormat_ChecksTheCardsScannedBefore_AgainstTheIndexInMemory()
    {
        // "x04A1B2C3" as sent is a text no one holds; with the prefix removed it is the card Paweł holds.
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.Format.OutputEncoding = CardOutputEncoding.AsSent,
            seed: h => CardWalkHarness.Cards(h, h.Company.PawelLewandowski, CardA));
        w.Scan("x" + CardA);
        Assert.Equal(CardRowState.Scanned, w.Jan.State);
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.Prefix = "x";

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal(CardRowState.InUse, w.Jan.State);
        Assert.Equal("Paweł Lewandowski", w.Jan.Check.Holder!.Holder.Name);
    }

    [Fact]
    public async Task AScanAfterApplyOfAPrefix_IsCheckedAgainstTheIndexInMemory()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: h => CardWalkHarness.Cards(h, h.Company.PawelLewandowski, "3283263748"));
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.Prefix = "x";
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        w.Scan("x" + CardA);

        Assert.Equal(CardRowState.InUse, w.Jan.State);
    }

    [Fact]
    public async Task Apply_OfAnotherAttribute_ReadsTheValuesAndTheCardsAgain()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: h =>
        {
            h.Session.SetValues(h.Company.JanKowalski, Attr.EmployeeNumber, "E-100");
            h.Session.SetValues(h.Company.PawelLewandowski, Attr.EmployeeNumber, "0BB2C3D4");
        });
        w.Scan(CardA);
        w.Scan(CardB);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeNumber);

        Assert.Equal("Apply – the current values are read again and 2 scanned cards are checked again", pane.ApplyText);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.Equal(Attr.EmployeeNumber, w.Walk.Attribute);
        Assert.Equal(Attr.EmployeeNumber, w.Settings.Attribute);
        Assert.Equal("Assign cards (employeeNumber)", w.Walk.ChangeTitle);
        Assert.Equal(["E-100"], w.Jan.CurrentValues);
        Assert.Equal(CardRowState.InUse, w.Lukasz.State);
        Assert.Equal("Paweł Lewandowski", w.Lukasz.Check.Holder!.Holder.Name);
        Assert.Contains(w.Session.Operations, o => o.Kind == FakeOperationKind.Search
            && o.Search!.Filter.Contains("employeeNumber=*", StringComparison.Ordinal));
        Assert.Equal(Attr.EmployeeNumber, w.Walk.BuildAssignmentRequest().Attribute);
    }

    [Fact]
    public async Task ACardThatDoesNotFitTheDraft_BlocksApply_WithTheReason()
    {
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("04526F1A2B3C80");
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeId);
        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.Padding = CardDecimalPadding.FullWidth;

        Assert.Equal("17 characters – employeeID takes at most 16; choose hex or another attribute", pane.Error);
        Assert.False(w.Walk.ApplySettingsCommand.CanExecute(null));
        pane.Padding = CardDecimalPadding.None;
        Assert.Null(pane.Error);
        Assert.True(w.Walk.ApplySettingsCommand.CanExecute(null));
    }

    [Fact]
    public async Task WhileACardDoesNotFitTheDraft_TheDisabledApplyCountsNoCard()
    {
        // The cards before the one that does not fit are no count of what Apply would do: it cannot run (D8).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan("04526F1A2B3C80");
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.Padding = CardDecimalPadding.Fixed;
        pane.FixedWidth = 10;

        Assert.NotNull(pane.Error);
        Assert.Equal("Apply", pane.ApplyText);
        pane.FixedWidth = 17;
        Assert.Null(pane.Error);
        Assert.Equal("Apply – 2 scanned cards will be shown in the new format", pane.ApplyText);

        // Another attribute that the 7-byte card does not fit (17 digits at full width, employeeID takes 16): the read-again
        // count is no count of what Apply would do either.
        pane.Padding = CardDecimalPadding.FullWidth;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeId);
        Assert.Equal("17 characters – employeeID takes at most 16; choose hex or another attribute", pane.Error);
        Assert.False(w.Walk.ApplySettingsCommand.CanExecute(null));
        Assert.Equal("Apply", pane.ApplyText);
    }

    [Fact]
    public async Task ALineScannedWhileAFormatOfferIsSaved_KeepsItsNote()
    {
        // The store raises Changed inside the save of the offer: the line's rejection must not be wiped after it (D3, D8).
        using var w = await CardWalkHarness.CreateAsync();
        CardWalkNote? noteAtScan = null;
        w.Harness.Settings.Changed += (_, _) =>
        {
            if (noteAtScan is null)
            {
                w.Scan("zz-not-a-card");
                noteAtScan = w.Walk.Note;
            }
        };

        await w.Walk.EndLinesAfterPauseCommand.ExecuteAsync(null);

        Assert.NotNull(noteAtScan);
        Assert.Equal(CardNoteKind.Error, noteAtScan.Kind);
        Assert.Same(noteAtScan, w.Walk.Note);
        Assert.True(w.Walk.EndLinesAfterPause);
    }

    [Fact]
    public async Task ThePicker_ListsTheSuggestedAttributesFirst_AndLeavesOutIdentitiesAndSecrets()
    {
        using var w = await CardWalkHarness.CreateAsync();

        var choices = w.Walk.AttributeChoices;

        Assert.Equal([Attr.SerialNumber, Attr.EmployeeNumber, Attr.EmployeeId], choices.Where(c => c.IsSuggested).Select(c => c.LdapName));
        Assert.Contains(choices, c => !c.IsSuggested && c.LdapName == Attr.Department);
        foreach (var dropped in new[] { Attr.SamAccountName, Attr.UserPrincipalName, Attr.Mail, Attr.ProxyAddresses, Attr.DisplayName, Attr.Description,
            Attr.Cn, Attr.ThumbnailPhoto, Attr.Manager, "unicodePwd", Attr.ObjectGuid, Attr.WhenCreated })
        {
            Assert.DoesNotContain(choices, c => string.Equals(c.LdapName, dropped, StringComparison.OrdinalIgnoreCase));
        }

        var serial = choices[0];
        Assert.Equal("Serial number (serialNumber) · text · multi-valued · up to 64 characters", serial.Text);
        Assert.Equal("Suggested", serial.GroupText);
        var employeeId = choices.Single(c => c.LdapName == Attr.EmployeeId);
        Assert.True(employeeId.IsSingleValued);
        Assert.Equal(16, employeeId.MaxLength);
        Assert.Equal("Other attributes", choices.First(c => !c.IsSuggested).GroupText);
        var others = choices.Where(c => !c.IsSuggested).Select(c => c.DisplayName).ToList();
        Assert.Equal(others.Order(StringComparer.Create(w.Harness.Localizer.Culture, ignoreCase: true)), others);
    }

    [Fact]
    public async Task TheDefaultAttribute_IsTheRememberedOne_ElseSerialNumber()
    {
        using var remembered = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = Attr.EmployeeNumber);
        using var gone = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = "extensionAttribute7");

        Assert.Equal(Attr.EmployeeNumber, remembered.Walk.Attribute);
        Assert.Null(remembered.Walk.AttributeWarning);
        Assert.Equal(Attr.SerialNumber, gone.Walk.Attribute);

        // docs/dev/phase3-card-lookup.md T6: never a silent fallback.
        Assert.Equal(
            "extensionAttribute7 cannot be used here: it is not in the schema of contoso.test. serialNumber is used instead – choose another attribute in Settings",
            gone.Walk.AttributeWarning);
    }

    [Fact]
    public async Task TheNotesUnderThePicker_NameTheHrNumber_AndAMissingRight()
    {
        using var w = await CardWalkHarness.CreateAsync(initialize: false, seed: h => h.Session.SetPermissions(h.Company.JanKowalski, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Attr.EmployeeId, Attr.Department },
        }));
        await w.InitializeAsync();

        Assert.Equal(["Your account may not write it on Jan Kowalski – the preview checks everyone"], w.Walk.AttributeNotes);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeId);

        Assert.Equal(
            ["Also used as an HR number: CSV import key, match attribute of the bulk creation wizard; the Watchdog reports its changes"],
            pane.AttributeNotes);
    }

    [Fact]
    public async Task IncludingPeopleWithACard_InThePane_MakesThemPartOfTheWalk()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));
        Assert.Equal(CardRowState.HasCard, w.Jan.State);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.IncludePeopleWithCard = true;
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.True(w.Settings.IncludePeopleWithCard);
        Assert.Equal("4 people: 0 cards scanned, 4 left", w.Walk.Status.Current.Message);
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Scan(CardA);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task Apply_DropsTheOfferToMoveACard_ThatWasReadInTheOldFormat()
    {
        // The card held for "Move it here" has the value of the old format: after Apply the offer and its note are gone, so
        // the plan never holds two formats (D8, D16).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan(CardB);
        w.Scan(CardA);
        Assert.Equal(L.Cards.AlreadyScannedFor, w.Walk.Note?.Key);
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.OutputEncoding = CardOutputEncoding.Decimal;

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.Null(w.Walk.Note);
        Assert.False(w.Walk.MoveItHereCommand.CanExecute(null));
        w.Walk.MoveItHereCommand.Execute(null);
        Assert.Equal(["77705923", "196264916"], w.Walk.BuildAssignmentRequest().Assignments.Select(a => a.Value));
        Assert.False(w.Malgorzata.HasScan);
    }

    [Fact]
    public async Task TheSettingsTheCheckAndTheTypedEntry_DoNotOpen_WhileAQuestionHoldsACard()
    {
        // The Replace question holds a card in the walk's format: it is answered before the format can change (D4, D8).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.PreviousCommand.Execute(null);
        w.Scan(CardB);
        Assert.NotNull(w.Walk.Question);

        Assert.False(w.Walk.OpenSettingsCommand.CanExecute(null));
        Assert.False(w.Walk.CheckReaderCommand.CanExecute(null));
        Assert.False(w.Walk.OpenTypedEntryCommand.CanExecute(null));
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.CheckReaderCommand.Execute(null);
        w.Walk.OpenTypedEntryCommand.Execute(null);
        Assert.Null(w.Walk.SettingsPane);
        Assert.Null(w.Walk.CheckScan);
        Assert.False(w.Walk.IsTypedEntryOpen);

        w.Walk.ReplaceCommand.Execute(null);

        Assert.Equal(CardB, w.Jan.Scan?.Value);
        Assert.True(w.Walk.OpenSettingsCommand.CanExecute(null));
        Assert.True(w.Walk.CheckReaderCommand.CanExecute(null));
        Assert.True(w.Walk.OpenTypedEntryCommand.CanExecute(null));
    }

    [Fact]
    public async Task Apply_OfAnotherAttribute_MovesOnFromACurrentPersonWhoNowHasACard()
    {
        using var w = await CardWalkHarness.CreateAsync(seed: h => h.Session.SetValues(h.Company.JanKowalski, Attr.EmployeeNumber, "E-100"));
        Assert.Same(w.Jan, w.Walk.CurrentRow);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeNumber);

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.Equal(CardRowState.HasCard, w.Jan.State);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.False(w.Jan.IsCurrent);
        Assert.Equal("Ready – scan the card of Łukasz Wiśniewski", w.Walk.ReadyText);
        w.Scan(CardA);
        Assert.Equal(CardA, w.Lukasz.Scan?.Value);
        Assert.False(w.Jan.HasScan);
    }

    [Fact]
    public async Task Apply_ThatLeavesOutPeopleWithACardAgain_MovesOnFromTheCurrentOne()
    {
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.IncludePeopleWithCard = true,
            seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));
        Assert.Same(w.Jan, w.Walk.CurrentRow);
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.IncludePeopleWithCard = false;

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        Assert.Equal("4 people: 0 cards scanned, 3 left", w.Walk.Status.Current.Message);
        w.Scan(CardA);
        Assert.Equal(CardA, w.Lukasz.Scan?.Value);
        Assert.Equal(["0A0B0C0D"], w.Jan.CurrentValues);
        Assert.False(w.Jan.HasScan);
    }

    [Fact]
    public async Task Apply_OfAnotherAttribute_AfterTheEnd_MakesAPersonWhoNowWaitsCurrent()
    {
        // Nobody is current only while nobody waits (D3): Jan has a serialNumber but no employeeNumber.
        using var w = await CardWalkHarness.CreateAsync(
            people: c => [c.JanKowalski, c.LukaszWisniewski, c.MalgorzataWojcik],
            seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));
        w.Scan(CardA);
        w.Scan(CardB);
        Assert.Null(w.Walk.CurrentRow);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeNumber);

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.Equal(CardRowState.Waiting, w.Jan.State);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.True(w.Jan.IsCurrent);
        Assert.Equal("Ready – scan the card of Jan Kowalski", w.Walk.ReadyText);
        w.Scan("0CC3D4E5");
        Assert.Equal("0CC3D4E5", w.Jan.Scan?.Value);
        Assert.Null(w.Walk.CurrentRow);
    }

    [Fact]
    public async Task WhileThePaneIsOpen_TheWalkIsPaused_SoNoCardComesBackThatDoesNotFitTheDraft()
    {
        // The draft fits the cards when it is made; Undo, Remove card and Move it here would change them under it (D8).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("04526F1A2B3C80");
        w.Walk.PreviousCommand.Execute(null);
        w.Scan(CardA);
        w.Walk.ReplaceCommand.Execute(null);
        w.Scan(CardB);
        w.Scan(CardA);
        Assert.Equal(L.Cards.AlreadyScannedFor, w.Walk.Note?.Key);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeId);
        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.Padding = CardDecimalPadding.FullWidth;
        Assert.Null(pane.Error);

        Assert.False(w.Walk.UndoLastScanCommand.CanExecute(null));
        Assert.False(w.Walk.RemoveCardCommand.CanExecute(w.Jan));
        Assert.False(w.Walk.MoveItHereCommand.CanExecute(null));
        w.Walk.UndoLastScanCommand.Execute(null);
        w.Walk.UndoLastScanCommand.Execute(null);
        w.Walk.RemoveCardCommand.Execute(w.Lukasz);
        w.Walk.MoveItHereCommand.Execute(null);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal(CardB, w.Lukasz.Scan?.Value);
        Assert.False(w.Malgorzata.HasScan);
        Assert.True(w.Walk.ApplySettingsCommand.CanExecute(null));

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.Equal(["0077705923", "0196264916"], w.Walk.BuildAssignmentRequest().Assignments.Select(a => a.Value));
        Assert.True(w.Walk.UndoLastScanCommand.CanExecute(null));
        Assert.True(w.Walk.RemoveCardCommand.CanExecute(w.Jan));
    }

    [Fact]
    public async Task AScanWhileApplySavesTheSettings_IsTakenInTheNewChoices_AndLeavesNoCardInTheOldFormat()
    {
        // The store raises Changed inside the save: a line scanned there lands while Apply awaits it (D8).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.Padding = CardDecimalPadding.FullWidth;
        Assert.Null(pane.Error);
        var scanned = false;
        w.Harness.Settings.Changed += (_, _) =>
        {
            if (!scanned)
            {
                scanned = true;
                w.Scan("04526F1A2B3C80");
            }
        };

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.True(scanned);
        Assert.Equal("0077705923", w.Jan.Scan?.Value);
        Assert.Equal("01216537040731264", w.Lukasz.Scan?.Value);
        Assert.Equal(CardRowState.Scanned, w.Lukasz.State);
    }

    [Fact]
    public async Task AScanWhileApplyOfAnotherAttributeSaves_IsRejected_AndNamesNoCardOfTheOldAttribute()
    {
        // Paweł holds card A only as serialNumber: checked against the old attribute's cards, the line would be In use under
        // employeeID (D3: no scan while the values of another attribute are read; D9).
        using var w = await CardWalkHarness.CreateAsync(seed: h => CardWalkHarness.Cards(h, h.Company.PawelLewandowski, "3283263748"));
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeId);
        var tones = w.Feedback.Tones.Count;
        var scanned = false;
        w.Harness.Settings.Changed += (_, _) =>
        {
            if (!scanned)
            {
                scanned = true;
                w.Scan(CardA);
                Assert.Equal(L.Cards.RejectReading, w.Walk.Note?.Key);
                Assert.False(w.Jan.HasScan);
            }
        };

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.True(scanned);
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones.Skip(tones));
        Assert.Equal(Attr.EmployeeId, w.Walk.Attribute);
        w.Scan(CardA);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal(CardRowState.Scanned, w.Jan.State);
        Assert.Equal(ScanTone.Accepted, w.Feedback.Tones[^1]);
    }

    [Fact]
    public async Task AScanWhileApplyOfAnotherAttributeSaves_IsRejected_AndTheCardsOfTheNewAttributeCheckTheNextScan()
    {
        // Paweł holds card B only in employeeID: accepted against the old attribute's cards, the line would turn In use after
        // the read without a late conflict (D3).
        using var w = await CardWalkHarness.CreateAsync(seed: h => h.Session.SetValues(h.Company.PawelLewandowski, Attr.EmployeeId, CardB));
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == Attr.EmployeeId);
        var tones = w.Feedback.Tones.Count;
        var scanned = false;
        w.Harness.Settings.Changed += (_, _) =>
        {
            if (!scanned)
            {
                scanned = true;
                w.Scan(CardB);
            }
        };

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.True(scanned);
        Assert.Equal([ScanTone.Rejected], w.Feedback.Tones.Skip(tones));
        Assert.False(w.Jan.HasScan);
        w.Scan(CardB);
        Assert.Equal(CardRowState.InUse, w.Jan.State);
        Assert.Equal("Paweł Lewandowski", w.Jan.Check.Holder!.Holder.Name);
        Assert.Equal(L.Cards.InUseNote, w.Walk.Note?.Key);
        Assert.Equal(ScanTone.Attention, w.Feedback.Tones[^1]);
    }

    [Fact]
    public async Task TheDraftsFormat_IsNormalizedAsTheSavedOneIs()
    {
        // The rows are rendered with the draft's format and the walk keeps the saved one: both must cut the same prefix.
        using var w = await CardWalkHarness.CreateAsync();
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        pane.Prefix = "\u0002" + new string('x', 20);
        pane.Suffix = "y\u0003";

        Assert.Equal(new string('x', 16), pane.Format().Prefix);
        Assert.Equal("y", pane.Format().Suffix);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        Assert.Equal(new string('x', 16), w.Settings.Format.Prefix);
    }

    [Fact]
    public async Task TheApplyText_CountsOnlyTheCardsWhoseValueChanges()
    {
        // End lines after a pause and Accept other lengths change no value the cards show (D8).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan(CardA);
        w.Scan("04526F1A2B3C80");
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        pane.EndLinesAfterPause = true;
        pane.AcceptOtherLengths = true;
        Assert.Equal("Apply", pane.ApplyText);

        pane.OutputEncoding = CardOutputEncoding.Decimal;
        Assert.Equal("Apply – 2 scanned cards will be shown in the new format", pane.ApplyText);

        pane.OutputEncoding = CardOutputEncoding.HexUpper;
        pane.Separator = CardHexSeparator.Colon;
        Assert.Equal("Apply – 2 scanned cards will be shown in the new format", pane.ApplyText);
        pane.Separator = CardHexSeparator.None;
        Assert.Equal("Apply", pane.ApplyText);
    }

    [Fact]
    public async Task WhileThePaneIsOpen_TheFormatOffersOfANote_DoNotRun()
    {
        // The pane's Apply would write its older input back over the offer (D8).
        using var w = await CardWalkHarness.CreateAsync();
        w.Scan("3283263748");
        var offer = Assert.Single(w.Walk.Note!.Actions);
        Assert.True(offer.Command.CanExecute(offer.Parameter));
        w.Walk.OpenSettingsCommand.Execute(null);

        Assert.False(offer.Command.CanExecute(offer.Parameter));
        offer.Command.Execute(offer.Parameter);
        Assert.Equal(CardInputEncoding.Hex, w.Settings.Format.InputEncoding);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        Assert.Equal(CardInputEncoding.Hex, w.Settings.Format.InputEncoding);

        Assert.True(offer.Command.CanExecute(offer.Parameter));
        offer.Command.Execute(offer.Parameter);
        Assert.Equal(CardInputEncoding.Decimal, w.Settings.Format.InputEncoding);
    }

    [Fact]
    public async Task Apply_OfAFormat_LeavesADeliberatelyCurrentPersonWithACardCurrent()
    {
        // Only a change of "Also people who already have a card" moves on: Make current of a person with a card stays.
        using var w = await CardWalkHarness.CreateAsync(seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));
        w.Walk.MakeCurrentCommand.Execute(w.Jan);
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.OutputEncoding = CardOutputEncoding.HexLower;

        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.Same(w.Jan, w.Walk.CurrentRow);
    }
}
