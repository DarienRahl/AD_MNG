using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Localization;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The card attribute of the walk and the card settings of <em>Find card owner</em> (design note
/// docs/dev/phase3-card-lookup.md unit 2): no silent fallback (T6), an attribute outside the static class chains read
/// provisionally with each person's classes deciding (T5), a Numeric String attribute listed with every output and setting
/// decimal output (T4), the kind of the attribute in the check scan (T7), and the <em>Find card owner</em> section of the
/// settings pane – <em>Also look in</em> and <em>Show photos</em> (T8, section 5).
/// </summary>
public sealed class CardWalkAttributeTests
{
    private const string CardA = "04A1B2C3";

    // ---- T6: no silent fallback ----------------------------------------------------------------------------

    [Theory]
    [InlineData("numerKarty", "numerKarty cannot be used here: it is not in the schema of contoso.test. serialNumber is used instead – choose another attribute in Settings")]
    [InlineData(FakeSchema.CsnSecret, "admngTestCsnSecret cannot be used here: it is secret or confidential. serialNumber is used instead – choose another attribute in Settings")]
    [InlineData(Attr.ThumbnailPhoto, "thumbnailPhoto cannot be used here: it holds binary data. serialNumber is used instead – choose another attribute in Settings")]
    [InlineData(FakeSchema.CsnReadOnly, "admngTestCsnReadOnly cannot be used here: a card number cannot be written to it. serialNumber is used instead – choose another attribute in Settings")]
    public async Task ARememberedAttributeThatCannotBeUsed_IsNamedWithTheReason_AndSerialNumberIsUsed(string remembered, string note)
    {
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = remembered, cardAttributes: true);

        Assert.Equal(Attr.SerialNumber, w.Walk.Attribute);
        Assert.Equal(note, w.Walk.AttributeWarning);
        Assert.Equal("Assign cards (serialNumber)", w.Walk.ChangeTitle);

        // The setting is not changed behind the operator's back: only an Apply chooses another attribute.
        Assert.Equal(remembered, w.Settings.Attribute);
    }

    [Theory]
    [InlineData("numerKarty", "nie ma go w schemacie domeny contoso.test")]
    [InlineData(FakeSchema.CsnSecret, "jest tajny lub poufny")]
    [InlineData(Attr.ThumbnailPhoto, "przechowuje dane binarne")]
    [InlineData(FakeSchema.CsnReadOnly, "nie można w nim zapisać numeru karty")]
    public async Task TheFallbackNote_NamesEachReasonInPolish(string remembered, string reason)
    {
        using var w = await CardWalkHarness.CreateAsync(
            culture: CultureInfo.GetCultureInfo("pl-PL"), settings: s => s.Attribute = remembered, cardAttributes: true);

        Assert.Equal(Attr.SerialNumber, w.Walk.Attribute);
        Assert.Equal(
            $"Nie można tu użyć atrybutu {remembered}: {reason}. Zamiast niego używany jest atrybut serialNumber – wybierz inny atrybut w ustawieniach",
            w.Walk.AttributeWarning);
    }

    [Fact]
    public async Task AUsableRememberedAttribute_IsUsed_WithNoNote()
    {
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = FakeSchema.ULLegPracCsn, cardAttributes: true);

        Assert.Equal(FakeSchema.ULLegPracCsn, w.Walk.Attribute);
        Assert.Null(w.Walk.AttributeWarning);
        Assert.All(w.Walk.Rows, r => Assert.NotEqual(CardRowState.Skipped, r.State));
    }

    [Fact]
    public async Task TheFallbackNote_IsSaidAgainInANewLanguage_AndGoesWithTheNextApply()
    {
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = "numerKarty", cardAttributes: true);
        Assert.NotNull(w.Walk.AttributeWarning);

        w.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal(
            "Nie można tu użyć atrybutu numerKarty: nie ma go w schemacie domeny contoso.test. Zamiast niego używany jest atrybut serialNumber – wybierz inny atrybut w ustawieniach",
            w.Walk.AttributeWarning);

        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.Null(w.Walk.AttributeWarning);
        Assert.Equal(FakeSchema.ULLegPracCsn, w.Settings.Attribute);
    }

    [Fact]
    public async Task WithoutASession_TheRememberedAttributeStays_WithNoNote()
    {
        // Without a schema nothing can be judged: the walk keeps the remembered attribute and says nothing (D9).
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = "numerKarty", cardAttributes: true, initialize: false);
        await w.Harness.Sessions.DisconnectAsync();
        using var walk = new CardAssignmentViewModel(w.Harness.Services, new CardAssignmentRequest([w.Company.JanKowalski]));

        Assert.Equal("numerKarty", walk.Attribute);
        Assert.Null(walk.AttributeWarning);
    }

    // ---- T5: an attribute outside the static class chains --------------------------------------------------

    [Fact]
    public async Task AnAttributeOutsideTheClassChains_IsReadProvisionally_AndAPersonWhoseClassesDoNotAllowIt_IsSkipped()
    {
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.Attribute = FakeSchema.BadgeNumber,
            cardAttributes: true,
            seed: h => GiveDynamicClass(h.Session, h.Company.LukaszWisniewski, "0A0B0C0D"));

        Assert.Equal(FakeSchema.BadgeNumber, w.Walk.Attribute);
        Assert.Null(w.Walk.AttributeWarning);
        Assert.Equal(CardRowState.HasCard, w.Lukasz.State);
        Assert.Equal(["0A0B0C0D"], w.Lukasz.CurrentValues);
        foreach (var row in new[] { w.Jan, w.Malgorzata, w.Grazyna })
        {
            Assert.Equal(CardRowState.Skipped, row.State);
            Assert.True(row.IsNotAllowed);
            Assert.Equal("Skipped", row.StateText);
            w.Walk.SelectedRow = row;
            Assert.Equal("The classes of this account do not allow admngTestBadgeNumber", w.Walk.Details?.Text);
            Assert.False(w.Walk.MakeCurrentCommand.CanExecute(row));
        }

        // Nobody waits: Łukasz has a card and the others are left out; with "Also people who already have a card" he is current.
        Assert.Null(w.Walk.CurrentRow);
        w.Walk.OpenSettingsCommand.Execute(null);
        w.Walk.SettingsPane!.IncludePeopleWithCard = true;
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        Assert.Same(w.Lukasz, w.Walk.CurrentRow);
        w.Scan(CardA);

        Assert.Equal(CardA, w.Lukasz.Scan?.Value);
        var request = w.Walk.BuildAssignmentRequest();
        Assert.Equal(FakeSchema.BadgeNumber, request.Attribute);
        Assert.Equal([w.GuidOf(w.Company.LukaszWisniewski)], request.Assignments.Select(a => a.ObjectGuid));
        Assert.Equal(1, w.Walk.ScannedCount);
        Assert.Equal(new[] { w.Lukasz }, w.Walk.CardsToWrite);
    }

    [Fact]
    public async Task AnotherAttributeInTheChains_TakesBackThePeopleItLeftOut()
    {
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = FakeSchema.BadgeNumber, cardAttributes: true);
        Assert.True(w.Jan.IsNotAllowed);

        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.All(w.Walk.Rows, r => Assert.False(r.IsNotAllowed));
        Assert.Equal(CardRowState.Waiting, w.Jan.State);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
    }

    [Fact]
    public async Task ARememberedAttributeOutsideTheChains_WithNoCardWord_IsKeptAndListed()
    {
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.Attribute = FakeSchema.StaffCode,
            cardAttributes: true,
            seed: h => GiveDynamicClass(h.Session, h.Company.JanKowalski));

        Assert.Equal(FakeSchema.StaffCode, w.Walk.Attribute);
        Assert.Null(w.Walk.AttributeWarning);
        var staff = w.Walk.AttributeChoices.Single(c => c.LdapName == FakeSchema.StaffCode);
        Assert.False(staff.InClassChains);
        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.True(w.Lukasz.IsNotAllowed);
        w.Walk.OpenSettingsCommand.Execute(null);
        Assert.Equal(FakeSchema.StaffCode, w.Walk.SettingsPane!.Attribute?.LdapName);
    }

    [Fact]
    public async Task TheRightsNote_IsNotSaid_ForAnAttributeTheFirstPersonsClassesDoNotAllow()
    {
        // A DC computes allowedAttributesEffective from the object's own classes, so it never lists an attribute those classes
        // do not allow: for Jan it says nothing about rights on admngTestBadgeNumber. His classes decide (T5), the preview checks
        // the rights.
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.Attribute = FakeSchema.BadgeNumber,
            cardAttributes: true,
            seed: h =>
            {
                GiveDynamicClass(h.Session, h.Company.LukaszWisniewski);
                h.Session.SetPermissions(h.Company.JanKowalski, Writable(Attr.SerialNumber, Attr.Department));
            });

        Assert.True(w.Jan.IsNotAllowed);
        Assert.Empty(w.Walk.AttributeNotes);
        w.Walk.SelectedRow = w.Jan;
        Assert.Equal("The classes of this account do not allow admngTestBadgeNumber", w.Walk.Details?.Text);
    }

    [Fact]
    public async Task TheRightsNote_NamesTheFirstPerson_WhenTheirClassesAllowTheAttribute()
    {
        using var w = await CardWalkHarness.CreateAsync(
            settings: s => s.Attribute = FakeSchema.BadgeNumber,
            cardAttributes: true,
            seed: h =>
            {
                GiveDynamicClass(h.Session, h.Company.JanKowalski);
                h.Session.SetPermissions(h.Company.JanKowalski, Writable(Attr.SerialNumber, Attr.Department));
            });

        Assert.False(w.Jan.IsNotAllowed);
        Assert.Equal(["Your account may not write it on Jan Kowalski – the preview checks everyone"], w.Walk.AttributeNotes);
    }

    [Fact]
    public async Task ThePanesRightsNote_JudgesTheDraftAttributeByTheFirstPersonsClasses()
    {
        using var w = await CardWalkHarness.CreateAsync(
            cardAttributes: true,
            seed: h => h.Session.SetPermissions(h.Company.JanKowalski, Writable(Attr.SerialNumber, Attr.Department)));
        Assert.Empty(w.Walk.AttributeNotes);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == FakeSchema.BadgeNumber);
        Assert.Empty(pane.AttributeNotes);

        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
        Assert.Equal(["Your account may not write it on Jan Kowalski – the preview checks everyone"], pane.AttributeNotes);
    }

    [Fact]
    public async Task AnApplyOfAnAttributeTheClassesDoNotAllow_KeepsTheScan_WhichWaitsForAnotherAttribute()
    {
        // The card is not dropped: the person is Skipped while the attribute is theirs to lack, and is counted again once an
        // attribute their classes allow is applied.
        using var w = await CardWalkHarness.CreateAsync(cardAttributes: true);
        w.Scan(CardA);
        Assert.Equal(1, w.Walk.ScannedCount);

        await ApplyAttributeAsync(w, FakeSchema.BadgeNumber);

        Assert.True(w.Jan.IsNotAllowed);
        Assert.Equal(CardRowState.Skipped, w.Jan.State);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal(0, w.Walk.ScannedCount);
        Assert.Empty(w.Walk.CardsToWrite);

        await ApplyAttributeAsync(w, FakeSchema.ULLegPracCsn);

        Assert.False(w.Jan.IsNotAllowed);
        Assert.Equal(CardA, w.Jan.Scan?.Value);
        Assert.Equal(1, w.Walk.ScannedCount);
        Assert.Equal(new[] { w.Jan }, w.Walk.CardsToWrite);
    }

    // ---- T4: a Numeric String attribute -------------------------------------------------------------------

    [Fact]
    public async Task ADigitsAttribute_IsListedWithHexOutput_ChoosingItSetsDecimal_AndHexIsRefusedUntilChangedBack()
    {
        using var w = await CardWalkHarness.CreateAsync(cardAttributes: true);
        Assert.Equal(CardOutputEncoding.HexUpper, w.Settings.Format.OutputEncoding);
        Assert.Contains(w.Walk.AttributeChoices, c => c.LdapName == FakeSchema.CsnDigits);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.ByteOrder = CardByteOrder.Reversed;
        var choices = pane.AttributeChoices;

        pane.Attribute = choices.Single(c => c.LdapName == FakeSchema.CsnDigits);

        Assert.Equal(CardOutputEncoding.Decimal, pane.OutputEncoding);
        Assert.Equal(CardByteOrder.Reversed, pane.ByteOrder);
        Assert.Null(pane.Error);

        pane.OutputEncoding = CardOutputEncoding.HexUpper;

        Assert.Same(choices, pane.AttributeChoices);
        Assert.Equal(FakeSchema.CsnDigits, pane.Attribute?.LdapName);
        Assert.Equal("admngTestCsnDigits takes digits only – choose the decimal format", pane.Error);
        Assert.False(w.Walk.ApplySettingsCommand.CanExecute(null));

        pane.OutputEncoding = CardOutputEncoding.Decimal;
        Assert.Null(pane.Error);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();

        Assert.Equal(FakeSchema.CsnDigits, w.Settings.Attribute);
        Assert.Equal(CardOutputEncoding.Decimal, w.Settings.Format.OutputEncoding);
        w.Scan(CardA);
        Assert.Equal("3283263748", w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task AStoredHexFormat_ForADigitsAttribute_IsReadAsDecimal_AndConfirmedByACheckScan()
    {
        // T4: a stored format the attribute's kind does not take goes through CardFormatRules – never a hex card into digits.
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.Attribute = FakeSchema.CsnDigits, cardAttributes: true);
        Assert.Equal(CardOutputEncoding.HexUpper, w.Settings.Format.OutputEncoding);

        Assert.Equal(FakeSchema.CsnDigits, w.Walk.Attribute);
        Assert.NotNull(w.Walk.CheckScan);
        w.Walk.KeepMySettingsCommand.Execute(null);
        await w.Walk.ConfirmCheckCommand.ExecuteAsync(null);

        Assert.Equal(CardOutputEncoding.Decimal, w.Settings.Format.OutputEncoding);
        Assert.False(w.Settings.NeedsCheck());
        w.Scan(CardA);
        Assert.Equal("77705923", w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task AHexOutputSavedByAnotherWindowForADigitsAttribute_IsReadAsDecimal_ByTheNextWalk()
    {
        // T4 as built: window B (serialNumber, hex) was open when window A applied a Numeric String attribute; B's input offer
        // saves B's whole format, hex output included, beside A's attribute.
        using var b = await CardWalkHarness.CreateAsync(cardAttributes: true);
        using (var a = new CardAssignmentViewModel(b.Harness.Services, new CardAssignmentRequest([b.Company.PawelLewandowski])))
        {
            await a.InitializeAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
            a.OpenSettingsCommand.Execute(null);
            a.SettingsPane!.Attribute = a.SettingsPane.AttributeChoices.Single(c => c.LdapName == FakeSchema.CsnDigits);
            await a.ApplySettingsCommand.ExecuteAsync(null);
        }

        Assert.Equal(CardOutputEncoding.Decimal, b.Settings.Format.OutputEncoding);
        await b.Walk.ReadAsDecimalCommand.ExecuteAsync(null);
        Assert.Equal(FakeSchema.CsnDigits, b.Settings.Attribute);
        Assert.Equal(CardOutputEncoding.HexUpper, b.Settings.Format.OutputEncoding);

        using var c = new CardAssignmentViewModel(b.Harness.Services, new CardAssignmentRequest([b.Company.JanKowalski]));
        await c.InitializeAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);

        Assert.Equal(FakeSchema.CsnDigits, c.Attribute);
        Assert.NotNull(c.CheckScan);
        c.KeepMySettingsCommand.Execute(null);
        await c.ConfirmCheckCommand.ExecuteAsync(null);
        Assert.Equal(CardOutputEncoding.Decimal, b.Settings.Format.OutputEncoding);
        Assert.Equal(CardInputEncoding.Decimal, b.Settings.Format.InputEncoding);
    }

    [Fact]
    public async Task TheCheckScanOfADigitsAttribute_OffersDecimalReadingsOnly()
    {
        // T7 (unit 1 as built): the kind of the walk's attribute decides which outputs the check scan offers.
        using var w = await CardWalkHarness.CreateAsync(
            settings: s =>
            {
                s.Attribute = FakeSchema.CsnDigits;
                s.Format.OutputEncoding = CardOutputEncoding.Decimal;
            },
            confirmed: false,
            cardAttributes: true);
        var check = w.Walk.CheckScan!;

        w.Scan(CardA);
        w.Scan(CardA);

        Assert.NotEmpty(check.Readings);
        Assert.All(check.Readings, r => Assert.Equal(CardOutputEncoding.Decimal, r.Output.Encoding));
    }

    [Fact]
    public void CompareWithAStoredCard_ReproducesWithTheOutputsTheKindTakes()
    {
        var english = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));
        string[] stored = [CardA, "77705923"];

        var text = CardCheckScanViewModel.Reproducing(english, CardA, string.Empty, string.Empty, false, stored);
        var digits = CardCheckScanViewModel.Reproducing(english, CardA, string.Empty, string.Empty, false, stored, CardAttributeKind.Digits);

        Assert.Contains(text, r => r.Output.Encoding == CardOutputEncoding.HexUpper);
        Assert.Contains(text, r => r.Output.Encoding == CardOutputEncoding.AsSent);
        Assert.NotEmpty(digits);
        Assert.All(digits, r => Assert.Equal(CardOutputEncoding.Decimal, r.Output.Encoding));
        Assert.All(digits, r => Assert.Equal("77705923", r.Value));
    }

    // ---- T8 and section 5: the Find card owner section of the pane -----------------------------------------

    [Fact]
    public async Task ThePane_ShowsTheFindCardOwnerSection_WithTheSavedValues()
    {
        using var w = await CardWalkHarness.CreateAsync(
            settings: s =>
            {
                s.LookupAttributes = [FakeSchema.ULLegPracCsn, FakeSchema.CsnReadOnly];
                s.ShowPhotos = false;
            },
            cardAttributes: true);

        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        Assert.Equal(FakeSchema.ULLegPracCsn, pane.LookupAttribute1?.LdapName);
        Assert.Equal(FakeSchema.CsnReadOnly, pane.LookupAttribute2?.LdapName);
        Assert.False(pane.ShowPhotos);
        Assert.Equal([FakeSchema.ULLegPracCsn, FakeSchema.CsnReadOnly], pane.LookupAttributes());

        // Also look in offers what Find card owner may search: read-only attributes too, never a secret; None first.
        Assert.True(pane.LookupChoices[0].IsNone);
        Assert.Equal("None", pane.LookupChoices[0].Text);
        Assert.Contains(pane.LookupChoices, c => c.LdapName == FakeSchema.CsnReadOnly);
        Assert.DoesNotContain(pane.LookupChoices, c => c.LdapName == FakeSchema.CsnSecret);
        Assert.DoesNotContain(pane.AttributeChoices, c => c.LdapName == FakeSchema.CsnReadOnly);
    }

    [Fact]
    public async Task Apply_SavesAlsoLookInAndShowPhotos_WithoutAskingForACheckScan()
    {
        using var w = await CardWalkHarness.CreateAsync(cardAttributes: true);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        Assert.True(pane.LookupAttribute1?.IsNone);
        Assert.True(pane.ShowPhotos);

        pane.LookupAttribute1 = pane.LookupChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
        pane.LookupAttribute2 = pane.LookupChoices.Single(c => c.LdapName == FakeSchema.CsnReadOnly);
        pane.LookupAttribute2 = pane.LookupChoices[0];
        pane.ShowPhotos = false;
        Assert.Equal("Apply", pane.ApplyText);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.Equal([FakeSchema.ULLegPracCsn], w.Settings.LookupAttributes);
        Assert.False(w.Settings.ShowPhotos);
        Assert.False(w.Settings.NeedsCheck());
        Assert.Equal(Attr.SerialNumber, w.Settings.Attribute);
    }

    [Fact]
    public async Task ARememberedLookupAttributeTheSchemaLacks_IsKeptByApply()
    {
        // One setting for every domain (question 3): an attribute of another domain's schema is not dropped silently.
        using var w = await CardWalkHarness.CreateAsync(settings: s => s.LookupAttributes = ["numerKarty"], cardAttributes: true);
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;

        Assert.Null(pane.LookupAttribute1);

        // A null selection from the list (when its items are built again) is not a choice: the name chosen before stays.
        pane.LookupAttribute2 = pane.LookupChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
        pane.LookupAttribute2 = null;
        Assert.Equal(["numerKarty", FakeSchema.ULLegPracCsn], pane.LookupAttributes());
        pane.Sounds = false;
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.Equal(["numerKarty", FakeSchema.ULLegPracCsn], w.Settings.LookupAttributes);
        Assert.False(w.Settings.Sounds);
    }

    [Fact]
    public async Task TheWalksOwnCopy_HasTheLookupChoices_AndAnotherWindowsApplyDoesNotChangeThem()
    {
        // T8: the walk's Snapshot copies LookupAttributes and ShowPhotos like every other card setting.
        using var w = await CardWalkHarness.CreateAsync(
            settings: s =>
            {
                s.LookupAttributes = [FakeSchema.ULLegPracCsn];
                s.ShowPhotos = true;
            },
            cardAttributes: true);
        using var other = new CardAssignmentViewModel(w.Harness.Services, new CardAssignmentRequest([w.Company.PawelLewandowski]));
        other.OpenSettingsCommand.Execute(null);
        other.SettingsPane!.LookupAttribute1 = other.SettingsPane.LookupChoices[0];
        other.SettingsPane.ShowPhotos = false;
        await other.ApplySettingsCommand.ExecuteAsync(null);
        Assert.Empty(w.Settings.LookupAttributes);
        Assert.False(w.Settings.ShowPhotos);

        w.Walk.OpenSettingsCommand.Execute(null);

        Assert.Equal(FakeSchema.ULLegPracCsn, w.Walk.SettingsPane!.LookupAttribute1?.LdapName);
        Assert.True(w.Walk.SettingsPane.ShowPhotos);
    }

    /// <summary>Known effective rights: the bound account may write <paramref name="attributes"/> only.</summary>
    private static EffectivePermissions Writable(params string[] attributes) => new()
    {
        IsKnown = true,
        WritableAttributes = new HashSet<string>(attributes, StringComparer.OrdinalIgnoreCase),
    };

    /// <summary>Applies another card attribute in the settings pane and waits for the read of the cards assigned to it.</summary>
    private static async Task ApplyAttributeAsync(CardWalkHarness w, string attribute)
    {
        w.Walk.OpenSettingsCommand.Execute(null);
        var pane = w.Walk.SettingsPane!;
        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == attribute);
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        await w.IndexReadAsync();
    }

    /// <summary>Gives a person the dynamic auxiliary class of the fake (and, optionally, a value of its card attribute).</summary>
    private static void GiveDynamicClass(FakeDirectorySession session, string dn, string? badge = null)
    {
        session.SetValues(dn, Attr.ObjectClass, [.. session.GetValues(dn, Attr.ObjectClass), FakeSchema.DynamicCardHolderClass]);
        if (badge is not null)
        {
            session.SetValues(dn, FakeSchema.BadgeNumber, badge);
        }
    }
}
