using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Presentation.BatchEditing.Cards;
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
    public async Task Apply_OfAFormat_ChecksTheCardsAgainstTheIndexInMemory()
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
        Assert.Equal("Serial number (serialNumber) · multi-valued · up to 64 characters", serial.Text);
        Assert.Equal("Suggested", serial.GroupText);
        var employeeId = choices.Single(c => c.LdapName == Attr.EmployeeId);
        Assert.True(employeeId.IsSingleValued);
        Assert.Equal(16, employeeId.MaxLength);
        Assert.Equal("Other text attributes", choices.First(c => !c.IsSuggested).GroupText);
        var others = choices.Where(c => !c.IsSuggested).Select(c => c.DisplayName).ToList();
        Assert.Equal(others.Order(StringComparer.Create(w.Harness.Localizer.Culture, ignoreCase: true)), others);
    }

    [Fact]
    public async Task TheDefaultAttribute_IsTheRememberedOne_ElseSerialNumber()
    {
        using var remembered = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = Attr.EmployeeNumber);
        using var gone = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = "extensionAttribute7");

        Assert.Equal(Attr.EmployeeNumber, remembered.Walk.Attribute);
        Assert.Equal(Attr.SerialNumber, gone.Walk.Attribute);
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
}
