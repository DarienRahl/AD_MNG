using System.Globalization;
using AdMng.Core.Cards;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// The <em>Cards</em> category of the settings window (design note docs/dev/v5-settings.md D14 as the owner decided it, unit 4):
/// the card attribute and <em>Also look in</em> are chosen here with the pickers of the card lookup (T5, the window's schema;
/// disabled without a session), the summary names the attribute's syntax and whose schema it read, the reader's format with the
/// pill of the check scan, and a change of the card attribute - by the picker, its card's restore, Restore all defaults or an
/// import - marks the format not confirmed, so the next card walk starts with a check scan.
/// </summary>
public sealed class CardSettingsSummaryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CardsSummary_ShowsSyntaxAndSchemaDomain()
    {
        var h = await B2Harness.CreateAsync(cardsSchema: true, cardAttributes: true);
        await h.Settings.UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = FakeSchema.ULLegPracCsn;
            s.CardAssignment.LookupAttributes = ["employeeNumber"];
        }, Ct);
        using (var settings = h.Factory.CreateSettings(SettingsCatalog.CardsCategory))
        {
            var cards = settings.CardSettings;
            Assert.True(cards.HasSchema);
            Assert.Null(cards.ConnectNote);
            Assert.Equal("uLLegPracCSN · Unicode String · schema of contoso.test", cards.AttributeSummary);

            // The pickers of the card lookup (T5): the card attribute among what Assign cards may write, Also look in with None.
            Assert.Equal(FakeSchema.ULLegPracCsn, cards.Draft.Attribute!.LdapName);
            Assert.Contains(cards.Draft.AttributeChoices, c => c.LdapName == "serialNumber");
            Assert.DoesNotContain(cards.Draft.AttributeChoices, c => c.LdapName == FakeSchema.CsnReadOnly);
            Assert.Equal("employeeNumber", cards.Draft.LookupAttribute1!.LdapName);
            Assert.True(cards.Draft.LookupAttribute2!.IsNone);
            Assert.Null(cards.LookupSummary);

            // The reader's side, changed where the reader is.
            Assert.Equal("Hex", cards.ReaderInputText);
            Assert.Equal("Hex, upper case, As read", cards.StoredOutputText);
            Assert.Equal(0, settings.UnsavedCount);

            // Another attribute: its syntax.
            cards.Draft.Attribute = cards.Draft.AttributeChoices.Single(c => c.LdapName == "serialNumber");
            Assert.Equal("serialNumber · Printable String · schema of contoso.test", cards.AttributeSummary);
            Assert.Equal(1, settings.UnsavedCount);
            Assert.True(settings.Cards["cards.attribute"].HasUnsavedChange);
        }

        // In Polish.
        h.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        using (var settings = h.Factory.CreateSettings())
        {
            Assert.Equal("uLLegPracCSN · Ciąg Unicode · schemat domeny contoso.test", settings.CardSettings.AttributeSummary);
            Assert.Equal("Szesnastkowo", settings.CardSettings.ReaderInputText);
        }

        h.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        // An attribute of another domain's schema: kept by its name, the summary says so, nothing is changed by opening.
        await h.Settings.UpdateAsync(s => s.CardAssignment.Attribute = "fabrikamCardNumber", Ct);
        using (var settings = h.Factory.CreateSettings())
        {
            Assert.Equal("fabrikamCardNumber · not in the schema of contoso.test", settings.CardSettings.AttributeSummary);
            Assert.Null(settings.CardSettings.Draft.Attribute);
            Assert.Equal(0, settings.UnsavedCount);
        }

        // Without a session: the name only, the pickers disabled and the names of Also look in as a line.
        await h.Sessions.DisconnectAsync();
        using (var offline = h.Factory.CreateSettings())
        {
            var cards = offline.CardSettings;
            Assert.False(cards.HasSchema);
            Assert.Equal("fabrikamCardNumber", cards.AttributeSummary);
            Assert.Equal("Connect to choose the card attribute and see its type.", cards.ConnectNote);
            Assert.Equal("Also searched: employeeNumber", cards.LookupSummary);
            Assert.Empty(cards.Draft.AttributeChoices);
            Assert.Equal(0, offline.UnsavedCount);
            await offline.SaveCommand.ExecuteAsync(null);
        }

        Assert.Equal("fabrikamCardNumber", h.Settings.Current.CardAssignment.Attribute);
        Assert.Equal(["employeeNumber"], h.Settings.Current.CardAssignment.LookupAttributes);
    }

    [Fact]
    public async Task CardsSummary_PillFollowsNeedsCheck()
    {
        var h = await B2Harness.CreateAsync(cardsSchema: true, cardAttributes: true);
        await h.Settings.UpdateAsync(s => s.CardAssignment.Attribute = FakeSchema.ULLegPracCsn, Ct);

        // Never confirmed: the next walk starts with a check scan.
        using (var settings = h.Factory.CreateSettings())
        {
            Assert.False(settings.CardSettings.IsConfirmed);
            Assert.Equal("Not confirmed – the next card walk starts with a check scan", settings.CardSettings.ConfirmationText);
            Assert.Equal(Presentation.Feedback.StatusPillKind.Attention, settings.CardSettings.ConfirmationKind);
        }

        await h.Settings.UpdateAsync(s => s.CardAssignment.Confirm(), Ct);
        using (var settings = h.Factory.CreateSettings())
        {
            var cards = settings.CardSettings;
            Assert.True(cards.IsConfirmed);
            Assert.Equal("Confirmed with a check scan", cards.ConfirmationText);
            Assert.Equal(Presentation.Feedback.StatusPillKind.Ok, cards.ConfirmationKind);

            // Another attribute in the picker: not confirmed (D14), back to the saved one: confirmed again.
            cards.Draft.Attribute = cards.Draft.AttributeChoices.Single(c => c.LdapName == "serialNumber");
            Assert.False(cards.IsConfirmed);
            cards.Draft.Attribute = cards.Draft.AttributeChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
            Assert.True(cards.IsConfirmed);
            Assert.Equal(0, settings.UnsavedCount);
        }

        // The format changed since the check scan (another window's walk): not confirmed.
        await h.Settings.UpdateAsync(s => s.CardAssignment.Format.OutputEncoding = CardOutputEncoding.Decimal, Ct);
        using (var settings = h.Factory.CreateSettings())
        {
            Assert.False(settings.CardSettings.IsConfirmed);
            Assert.Equal("Decimal, As read, without leading zeros", settings.CardSettings.StoredOutputText);
        }
    }

    [Fact]
    public async Task CardsSummary_Pill_ComparesWithTheSavedSettings()
    {
        var h = await B2Harness.CreateAsync(cardsSchema: true, cardAttributes: true);
        await h.Settings.UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = FakeSchema.ULLegPracCsn;
            s.CardAssignment.Confirm();
        }, Ct);

        using (var settings = h.Factory.CreateSettings())
        {
            var cards = settings.CardSettings;

            // The card's restore builds a new draft whose attribute dropped the confirmation...
            settings.RestoreDefaultCommand.Execute("cards.attribute");
            Assert.Equal("serialNumber", cards.Draft.AttributeName);
            Assert.False(cards.IsConfirmed);

            // ...and the saved attribute picked back is no change: Save writes neither it nor the confirmation, so the pill
            // says what stays saved - confirmed.
            cards.Draft.Attribute = cards.Draft.AttributeChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
            Assert.Equal(0, settings.UnsavedCount);
            Assert.True(cards.IsConfirmed);
            Assert.Equal("Confirmed with a check scan", cards.ConfirmationText);
            await settings.SaveCommand.ExecuteAsync(null);
        }

        Assert.False(h.Settings.Current.CardAssignment.NeedsCheck());
    }

    [Fact]
    public async Task CardsSummary_StoredAs_IsWhatTheWalkStoresForTheAttribute()
    {
        var h = await B2Harness.CreateAsync(cardsSchema: true, cardAttributes: true);
        await h.Settings.UpdateAsync(s => s.CardAssignment.Attribute = FakeSchema.CsnDigits, Ct);

        using (var settings = h.Factory.CreateSettings())
        {
            var cards = settings.CardSettings;

            // The saved output is hex; a Numeric String takes digits only, so the walk stores decimal in the same byte order
            // (card note T4) - and the line says what is stored.
            Assert.Equal(CardOutputEncoding.HexUpper, h.Settings.Current.CardAssignment.Format.OutputEncoding);
            Assert.Equal("Decimal, As read, without leading zeros", cards.StoredOutputText);

            // A text attribute takes the saved output as it is; the line follows the picker.
            cards.Draft.Attribute = cards.Draft.AttributeChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
            Assert.Equal("Hex, upper case, As read", cards.StoredOutputText);
            cards.Draft.Attribute = cards.Draft.AttributeChoices.Single(c => c.LdapName == FakeSchema.CsnDigits);
            Assert.Equal("Decimal, As read, without leading zeros", cards.StoredOutputText);
            Assert.Equal(0, settings.UnsavedCount);
        }

        // Nothing of the format is changed by it.
        Assert.Equal(CardOutputEncoding.HexUpper, h.Settings.Current.CardAssignment.Format.OutputEncoding);

        // Without a session the attribute's type is not known: the saved output as it is.
        await h.Sessions.DisconnectAsync();
        using var offline = h.Factory.CreateSettings();
        Assert.Equal("Hex, upper case, As read", offline.CardSettings.StoredOutputText);
    }

    [Fact]
    public async Task CardsPicker_SavesTheAttributeAndAlsoLookIn_AndTheFormatIsNotConfirmedAfterwards()
    {
        var h = await B2Harness.CreateAsync(cardsSchema: true, cardAttributes: true);
        await h.Settings.UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = "serialNumber";
            s.CardAssignment.Confirm();
        }, Ct);
        var confirmed = h.Settings.Current.CardAssignment.Confirmed;
        Assert.NotNull(confirmed);

        using (var settings = h.Factory.CreateSettings())
        {
            var cards = settings.CardSettings;
            cards.Draft.Attribute = cards.Draft.AttributeChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
            cards.Draft.LookupAttribute1 = cards.Draft.LookupChoices.Single(c => c.LdapName == "employeeNumber");
            cards.Draft.ShowPhotos = false;
            cards.Draft.Sounds = false;
            Assert.Equal(4, settings.UnsavedCount);
            Assert.Equal(4, settings.Categories.Single(c => c.Id == SettingsCatalog.CardsCategory).UnsavedCount);

            // Nothing before Save.
            Assert.Equal("serialNumber", h.Settings.Current.CardAssignment.Attribute);
            await settings.SaveCommand.ExecuteAsync(null);
        }

        var saved = h.Settings.Current.CardAssignment;
        Assert.Equal(FakeSchema.ULLegPracCsn, saved.Attribute);
        Assert.Equal(["employeeNumber"], saved.LookupAttributes);
        Assert.False(saved.ShowPhotos);
        Assert.False(saved.Sounds);
        Assert.Null(saved.Confirmed);
        Assert.True(saved.NeedsCheck());

        // The same attribute in another case is the same attribute: the confirmation stays.
        await h.Settings.UpdateAsync(s => s.CardAssignment.Confirm(), Ct);
        var settingsAgain = new AppSettings();
        settingsAgain.CardAssignment.Attribute = FakeSchema.ULLegPracCsn;
        settingsAgain.CardAssignment.Confirm();
        SettingsCatalog.Descriptor<string>("cards.attribute").Set(settingsAgain, "ullegpraccsn");
        Assert.NotNull(settingsAgain.CardAssignment.Confirmed);
    }

    [Fact]
    public async Task CardAttributeReset_ByItsCardOrRestoreAll_MarksTheFormatNotConfirmed()
    {
        var h = await B2Harness.CreateAsync(cardsSchema: true, cardAttributes: true);
        await h.Settings.UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = FakeSchema.ULLegPracCsn;
            s.CardAssignment.Confirm();
        }, Ct);

        // The card's restore: serialNumber again - and the pill says the next walk checks the reader first.
        using (var settings = h.Factory.CreateSettings())
        {
            Assert.True(settings.CardSettings.IsConfirmed);
            Assert.True(settings.Cards["cards.attribute"].CanRestore);
            settings.RestoreDefaultCommand.Execute("cards.attribute");
            Assert.Equal("serialNumber", settings.CardSettings.Draft.AttributeName);
            Assert.False(settings.CardSettings.IsConfirmed);
            await settings.SaveCommand.ExecuteAsync(null);
        }

        Assert.Equal("serialNumber", h.Settings.Current.CardAssignment.Attribute);
        Assert.Null(h.Settings.Current.CardAssignment.Confirmed);

        // Restore all defaults with the configuration ticked: the same.
        await h.Settings.UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = FakeSchema.ULLegPracCsn;
            s.CardAssignment.Confirm();
        }, Ct);
        using (var settings = h.Factory.CreateSettings())
        {
            settings.IncludeConfigurationInReset = true;
            h.Dialogs.ConfirmAnswers.Enqueue(true);
            await settings.ResetAllCommand.ExecuteAsync(null);
            Assert.Equal("serialNumber", settings.CardSettings.Draft.AttributeName);
            Assert.False(settings.CardSettings.IsConfirmed);
            await settings.SaveCommand.ExecuteAsync(null);
        }

        Assert.Equal("serialNumber", h.Settings.Current.CardAssignment.Attribute);
        Assert.Null(h.Settings.Current.CardAssignment.Confirmed);

        // Restore all defaults without the box keeps the configuration, and so the confirmation.
        await h.Settings.UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = FakeSchema.ULLegPracCsn;
            s.CardAssignment.ShowPhotos = false;
            s.CardAssignment.Confirm();
        }, Ct);
        using (var settings = h.Factory.CreateSettings())
        {
            h.Dialogs.ConfirmAnswers.Enqueue(true);
            await settings.ResetAllCommand.ExecuteAsync(null);
            Assert.Equal(FakeSchema.ULLegPracCsn, settings.CardSettings.Draft.AttributeName);
            Assert.True(settings.CardSettings.Draft.ShowPhotos);
            Assert.True(settings.CardSettings.IsConfirmed);
            await settings.SaveCommand.ExecuteAsync(null);
        }

        Assert.NotNull(h.Settings.Current.CardAssignment.Confirmed);
        Assert.True(h.Settings.Current.CardAssignment.ShowPhotos);

        // An import of another attribute: the same (the descriptor marks it, whoever sets it).
        var draft = SettingsDraft.Clone(h.Settings.Current);
        var file = SettingsTransfer.Parse("""{ "format": "AdMng.Settings", "version": 1, "settings": { "cardAssignment": { "attribute": "employeeNumber" } } }""");
        SettingsTransfer.Apply(file, draft);
        Assert.Equal("employeeNumber", draft.CardAssignment.Attribute);
        Assert.Null(draft.CardAssignment.Confirmed);
    }
}
