using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The card settings pane of <em>Find card owner</em> (design note docs/dev/phase3-card-lookup.md section 5): the walk's own
/// draft over the window's session, opened with the saved settings, applied to the shared settings – a format changed here
/// makes the next walk start with a check scan – and while it is open the window takes no lines.
/// </summary>
public class CardOwnerLookupSettingsTests
{
    private const string Card = "04A1B2C3";

    [Fact]
    public async Task TheGear_OpensTheWalksDraft_WithTheSavedValues_AndTheWindowTakesNoLines()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(settings: s =>
        {
            s.LookupAttributes = [FakeSchema.ULLegPracCsn];
            s.ShowPhotos = false;
            s.Format.OutputEncoding = CardOutputEncoding.Decimal;
        });

        Assert.True(w.Lookup.OpenSettingsCommand.CanExecute(null));
        w.Lookup.OpenSettingsCommand.Execute(null);

        var pane = w.Lookup.SettingsPane!;
        Assert.True(w.Lookup.IsSettingsOpen);
        Assert.Equal(Attr.SerialNumber, pane.AttributeName);
        Assert.Equal(CardOutputEncoding.Decimal, pane.OutputEncoding);
        Assert.Equal([FakeSchema.ULLegPracCsn], pane.LookupAttributes());
        Assert.False(pane.ShowPhotos);
        Assert.Contains(pane.LookupChoices, c => c.LdapName == FakeSchema.ULLegPracCsn);
        Assert.Contains(pane.AttributeChoices, c => c.LdapName == FakeSchema.ULLegPracCsn);
        Assert.Equal("Example: 77705923", pane.Example);
        Assert.Null(pane.Error);
        Assert.False(w.Lookup.TakesLines);
        Assert.Equal("Paused – close the settings to scan", w.Lookup.ReadyText);
        Assert.False(w.Lookup.OpenSettingsCommand.CanExecute(null));

        await w.ScanAsync(Card);
        Assert.Empty(w.Searches);
        Assert.Empty(w.Lookup.History);

        w.Lookup.CancelSettingsCommand.Execute(null);
        Assert.False(w.Lookup.IsSettingsOpen);
        Assert.True(w.Lookup.TakesLines);
    }

    [Fact]
    public async Task Apply_SavesTheAttributeTheFormatTheLookupAttributesAndShowPhotos_AndAChangedFormatNeedsACheck()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync();
        Assert.False(w.Settings.NeedsCheck());
        w.Lookup.OpenSettingsCommand.Execute(null);
        var pane = w.Lookup.SettingsPane!;

        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn);
        pane.OutputEncoding = CardOutputEncoding.Decimal;
        pane.ByteOrder = CardByteOrder.Reversed;
        pane.LookupAttribute1 = pane.LookupChoices.Single(c => c.LdapName == Attr.SerialNumber);
        pane.ShowPhotos = false;
        pane.Sounds = false;
        Assert.True(w.Lookup.ApplySettingsCommand.CanExecute(null));
        await w.Lookup.ApplySettingsCommand.ExecuteAsync(null);

        Assert.False(w.Lookup.IsSettingsOpen);
        Assert.Equal(FakeSchema.ULLegPracCsn, w.Settings.Attribute);
        Assert.Equal((CardOutputEncoding.Decimal, CardByteOrder.Reversed), (w.Settings.Format.OutputEncoding, w.Settings.Format.ByteOrder));
        Assert.Equal([Attr.SerialNumber], w.Settings.LookupAttributes);
        Assert.False(w.Settings.ShowPhotos);
        Assert.False(w.Settings.Sounds);
        Assert.True(w.Settings.NeedsCheck());
        Assert.Equal("Looking up cards in uLLegPracCSN, serialNumber (contoso.test)", w.Lookup.Status.Current.Message);
    }

    [Fact]
    public async Task Apply_IsRefused_WhileTheDraftsOutputDoesNotFitItsAttribute()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync();
        w.Lookup.OpenSettingsCommand.Execute(null);
        var pane = w.Lookup.SettingsPane!;

        pane.Attribute = pane.AttributeChoices.Single(c => c.LdapName == FakeSchema.CsnDigits);
        Assert.Equal(CardOutputEncoding.Decimal, pane.OutputEncoding);
        pane.OutputEncoding = CardOutputEncoding.HexUpper;

        Assert.Equal("admngTestCsnDigits takes digits only – choose the decimal format", pane.Error);
        Assert.False(w.Lookup.ApplySettingsCommand.CanExecute(null));
        await w.Lookup.ApplySettingsCommand.ExecuteAsync(null);
        Assert.True(w.Lookup.IsSettingsOpen);
        Assert.Equal(Attr.SerialNumber, w.Settings.Attribute);
    }

    [Fact]
    public async Task TheLivePreview_ShowsTheLastLineReadBeforeThePaneOpened()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync();
        await w.ScanAsync(Card);

        w.Lookup.OpenSettingsCommand.Execute(null);
        var pane = w.Lookup.SettingsPane!;

        Assert.NotNull(pane.LivePreview);
        Assert.Equal(Card, pane.LivePreview!.Value);
        Assert.Equal(4, pane.LivePreview.ByteCount);
        pane.OutputEncoding = CardOutputEncoding.Decimal;
        Assert.Equal("77705923", pane.LivePreview!.Value);
    }

    [Fact]
    public async Task ALineOfSeparatorsOnly_IsNotTheLivePreview()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync();
        await w.ScanAsync(Card);
        w.Harness.Time.Advance(TimeSpan.FromSeconds(2));
        await w.ScanAsync("::");

        w.Lookup.OpenSettingsCommand.Execute(null);

        Assert.Equal(Card, w.Lookup.SettingsPane!.LivePreview!.RawText);
    }

    /// <summary>
    /// While the pane is open the actions of a result card are off: the window's Alt+Enter is a key binding of the whole window,
    /// which the disabled lookup panel under the pane does not stop - it must not open the property sheet of a card behind the pane.
    /// </summary>
    [Fact]
    public async Task TheActionsOfAResultCard_AreOff_WhileThePaneIsOpen()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync(seed: h => CardOwnerLookupHarness.Cards(h, h.Company.JanKowalski, Attr.SerialNumber, Card));
        await w.ScanAsync(Card);
        var jan = Assert.Single(w.Lookup.Results);
        Assert.True(w.Lookup.OpenPropertiesCommand.CanExecute(null));
        Assert.True(w.Lookup.ShowInTreeCommand.CanExecute(jan));
        Assert.True(w.Lookup.CopyNameCommand.CanExecute(jan));
        Assert.True(w.Lookup.AssignNewCardCommand.CanExecute(jan));

        w.Lookup.OpenSettingsCommand.Execute(null);

        Assert.False(w.Lookup.OpenPropertiesCommand.CanExecute(null));
        Assert.False(w.Lookup.OpenPropertiesCommand.CanExecute(jan));
        Assert.False(w.Lookup.ShowInTreeCommand.CanExecute(jan));
        Assert.False(w.Lookup.CopyNameCommand.CanExecute(jan));
        Assert.False(w.Lookup.CopyLoginCommand.CanExecute(jan));
        Assert.False(w.Lookup.CopyDnCommand.CanExecute(jan));
        Assert.False(w.Lookup.CopyCardValueCommand.CanExecute(jan));
        Assert.False(w.Lookup.AssignNewCardCommand.CanExecute(jan));
        Assert.False(w.Lookup.UseThisFormatCommand.CanExecute(jan));
        await w.Lookup.OpenPropertiesCommand.ExecuteAsync(null);
        Assert.Empty(w.Harness.Dialogs.PropertiesShown);

        w.Lookup.CancelSettingsCommand.Execute(null);

        Assert.True(w.Lookup.OpenPropertiesCommand.CanExecute(null));
        await w.Lookup.OpenPropertiesCommand.ExecuteAsync(null);
        Assert.Equal([w.Company.JanKowalski], w.Harness.Dialogs.PropertiesShown);
    }

    [Fact]
    public async Task TheSettingsCannotBeOpened_WithoutASession()
    {
        using var w = await CardOwnerLookupHarness.CreateAsync();
        await w.Harness.Sessions.DisconnectAsync();

        Assert.False(w.Lookup.OpenSettingsCommand.CanExecute(null));
    }
}
