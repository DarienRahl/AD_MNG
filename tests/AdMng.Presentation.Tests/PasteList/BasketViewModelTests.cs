using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Extraction;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Shell;

namespace AdMng.Presentation.Tests.PasteList;

public sealed class BasketViewModelTests
{
    private static CancellationToken Token => PasteListTestBed.Token;

    private static IEnumerable<string> Names(BasketViewModel window) => window.Items.Select(i => i.Name);

    /// <summary>A user, a contact, a computer and a group in the basket.</summary>
    private static async Task<(PasteListTestBed Bed, string Contact)> MixedAsync()
    {
        var bed = await PasteListTestBed.CreateAsync();
        var contact = bed.Harness.Builder.AddContact("Anna", "Zielińska", bed.Company.ItOu, new Dictionary<string, object?> { [Attr.Mail] = "anna.zielinska@example.com" });
        await bed.AddToBasketAsync(bed.Jan, contact, bed.Company.Computer1, bed.Company.GroupIt);
        return (bed, contact);
    }

    private static async Task<IReadOnlyList<string>> BatchDnsAsync(PasteListTestBed bed, BasketViewModel window)
    {
        await window.EditInBatchCommand.ExecuteAsync(null);
        return Assert.Single(bed.Harness.Dialogs.BatchEditorRequests).TargetDns;
    }

    [Fact]
    public async Task ItShowsTheObjects_AndTheirKinds()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;

        using var window = bed.CreateBasket();

        Assert.Equal("Basket", window.WindowTitle);
        Assert.Equal(["Jan Kowalski", "Anna Zielińska", "WAW-PC001", "GG_IT"], Names(window));
        Assert.Equal("Objects in the basket: 4. Users: 1, Computers: 1, Groups: 1, Contacts: 1.", window.Summary);
        Assert.Equal(window.Summary, window.Status.Current.Message);
        var jan = window.Items[0];
        Assert.Equal(("User", "jan.kowalski", "jan.kowalski@contoso.test", "IT", "contoso.test/Firma/Pracownicy/IT"), (jan.TypeText, jan.LogonName, jan.Mail, jan.Department, jan.Location));
        Assert.True(window.IsMessagingAvailable);
        Assert.True(window.IsCorrespondenceAvailable);
    }

    [Fact]
    public async Task AnEmptyBasket_OffersNothing()
    {
        using var bed = await PasteListTestBed.CreateAsync();

        using var window = bed.CreateBasket();

        Assert.Equal("The basket is empty.", window.Summary);
        Assert.False(window.EditInBatchCommand.CanExecute(null));
        Assert.False(window.ExtractValuesCommand.CanExecute(null));
        Assert.False(window.SendMessageCommand.CanExecute(null));
        Assert.False(window.ShowCorrespondenceCommand.CanExecute(null));
        Assert.False(window.CopyCommand.CanExecute(CopyFormat.Name));
        Assert.False(window.CopyTableCommand.CanExecute(null));
        Assert.False(window.ClearCommand.CanExecute(null));
        Assert.False(window.RemoveSelectedCommand.CanExecute(null));
        Assert.False(window.CanOpenMailAddresses);
        Assert.Null(await window.PrepareMailAddressesAsync());
    }

    [Fact]
    public async Task WhatIsAdded_ShowsAtOnce()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        using var window = bed.CreateBasket();

        await bed.AddToBasketAsync(bed.Jan);

        Assert.Equal(["Jan Kowalski"], Names(window));
        Assert.True(window.EditInBatchCommand.CanExecute(null));
    }

    [Fact]
    public async Task RemoveSelected_AndClearAfterAQuestion()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();

        window.SelectedItems = window.Items.Skip(1).Take(2).ToList();
        Assert.True(window.RemoveSelectedCommand.CanExecute(null));
        window.RemoveSelectedCommand.Execute(null);
        Assert.Equal(["Jan Kowalski", "GG_IT"], Names(window));
        Assert.False(window.RemoveSelectedCommand.CanExecute(null));

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await window.ClearCommand.ExecuteAsync(null);
        Assert.Equal(2, window.Items.Count);

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(true);
        await window.ClearCommand.ExecuteAsync(null);
        Assert.Empty(window.Items);
        Assert.Contains(bed.Harness.Dialogs.Shown, s => s == "confirm:Remove all objects from the basket? Objects: 2. Nothing changes in the directory.");
    }

    [Fact]
    public async Task TheBatchEditor_GetsEveryObject_ReadAgain()
    {
        var (bed, contact) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();
        var moved = await bed.Session.MoveAsync(bed.Jan, bed.Company.SalesOu, null, Token);
        await bed.Session.DeleteAsync(bed.Company.Computer1, subtree: false, Token);

        var dns = await BatchDnsAsync(bed, window);

        Assert.Equal([moved, contact, bed.Company.GroupIt], dns);
        Assert.Equal(3, window.Items.Count);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Equal("Passed on: 3. Removed from the basket, no longer found: 1.", window.Status.Current.Message);
        Assert.False(window.IsBusy);
    }

    [Fact]
    public async Task ExtractValues_GetsEveryObjectAsItsSelection()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();

        await window.ExtractValuesCommand.ExecuteAsync(null);

        var start = Assert.Single(bed.Harness.Dialogs.ExtractionStarts);
        Assert.Equal(ExtractionSourceKind.Selection, start.Kind);
        Assert.Equal(4, start.Selection.Count);
        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
        Assert.Equal("Passed on: 4.", window.Status.Current.Message);
    }

    [Fact]
    public async Task MailAddresses_TakesUsersGroupsAndContacts()
    {
        var (bed, contact) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();
        Assert.True(window.CanOpenMailAddresses);

        var start = await window.PrepareMailAddressesAsync();

        var source = Assert.IsType<ExtractionSource.Objects>(start!.Source);
        Assert.Equal([bed.Jan, contact, bed.Company.GroupIt], source.DistinguishedNames);
        Assert.Equal("Passed on: 3. Left out, this takes other object types: 1.", window.Status.Current.Message);

        // The window's button opens the mail addresses window with the same objects.
        Assert.True(window.ShowMailAddressesCommand.CanExecute(null));
        await window.ShowMailAddressesCommand.ExecuteAsync(null);
        var opened = Assert.IsType<ExtractionSource.Objects>(Assert.Single(bed.Harness.Dialogs.MailStarts).Source);
        Assert.Equal([bed.Jan, contact, bed.Company.GroupIt], opened.DistinguishedNames);
    }

    [Fact]
    public async Task Messages_GoToUsers_AndCorrespondenceToUsersAndContacts()
    {
        var (bed, contact) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();

        await window.SendMessageCommand.ExecuteAsync(null);
        await window.ShowCorrespondenceCommand.ExecuteAsync(null);

        var message = Assert.Single(bed.Messages.Requests);
        Assert.Equal([bed.Jan], message.Dns);
        Assert.Null(message.Reason);
        Assert.Equal([bed.Jan, contact], Assert.Single(bed.Correspondence.Requests).DistinguishedNames);
        Assert.Equal("Passed on: 2. Left out, this takes other object types: 2.", window.Status.Current.Message);
    }

    [Fact]
    public async Task WithoutHostLaunchers_TheirCommandsAreOff()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;

        using var window = bed.CreateBasket(launchers: false);

        Assert.False(window.IsMessagingAvailable);
        Assert.False(window.IsCorrespondenceAvailable);
        Assert.False(window.SendMessageCommand.CanExecute(null));
        Assert.False(window.ShowCorrespondenceCommand.CanExecute(null));
        Assert.True(window.EditInBatchCommand.CanExecute(null));
    }

    [Fact]
    public async Task AKindThatIsNotThere_IsNotOffered()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.AddToBasketAsync(bed.Company.Computer1);

        using var window = bed.CreateBasket();

        Assert.False(window.SendMessageCommand.CanExecute(null));
        Assert.False(window.ShowCorrespondenceCommand.CanExecute(null));
        Assert.False(window.CanOpenMailAddresses);
        Assert.True(window.ExtractValuesCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(CopyFormat.Name, "Jan Kowalski|Anna Zielińska|WAW-PC001|GG_IT")]
    [InlineData(CopyFormat.SamAccountName, "jan.kowalski|WAW-PC001$|GG_IT")]
    [InlineData(CopyFormat.UserPrincipalName, "jan.kowalski@contoso.test")]
    public async Task Copy_GivesOneValuePerObject(CopyFormat format, string expected)
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();
        Assert.True(window.CopyCommand.CanExecute(format));

        await window.CopyCommand.ExecuteAsync(format);

        Assert.Equal(expected.Replace("|", Environment.NewLine, StringComparison.Ordinal), bed.Harness.Clipboard.Text);
    }

    [Fact]
    public async Task Copy_OfMailAndDn_UsesTheReadAgainValues()
    {
        var (bed, contact) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();
        var moved = await bed.Session.MoveAsync(bed.Jan, bed.Company.SalesOu, null, Token);

        await window.CopyCommand.ExecuteAsync(CopyFormat.Mail);
        Assert.Equal("jan.kowalski@contoso.test; anna.zielinska@example.com", bed.Harness.Clipboard.Text);

        await window.CopyCommand.ExecuteAsync(CopyFormat.DistinguishedName);
        Assert.Equal(
            string.Join(Environment.NewLine, moved, contact, bed.Company.Computer1, bed.Company.GroupIt),
            bed.Harness.Clipboard.Text);
        Assert.False(window.CopyCommand.CanExecute(CopyFormat.ObjectSid));
    }

    [Fact]
    public async Task CopyTable_HasHeadersAndOneRowPerObject()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();

        await window.CopyTableCommand.ExecuteAsync(null);

        var lines = bed.Harness.Clipboard.Text!.Split(Environment.NewLine);
        Assert.Equal(5, lines.Length);
        Assert.Equal(9, lines[0].Split('\t').Length);
        var jan = lines[1].Split('\t');
        Assert.Equal(("Jan Kowalski", "User", "jan.kowalski", "No", bed.Jan), (jan[0], jan[1], jan[2], jan[7], jan[8]));
        Assert.Equal("Computer", lines[3].Split('\t')[1]);
        Assert.Contains("Copied rows: 4.", Assert.Single(bed.Harness.Notifications.Items).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CopyTable_WithEveryObjectGone_LeavesTheClipboard()
    {
        using var bed = await PasteListTestBed.CreateAsync();
        await bed.AddToBasketAsync(bed.Company.Computer1);
        using var window = bed.CreateBasket();
        await bed.Session.DeleteAsync(bed.Company.Computer1, subtree: false, Token);
        bed.Harness.Clipboard.SetText("kept");

        await window.CopyTableCommand.ExecuteAsync(null);

        Assert.Equal("kept", bed.Harness.Clipboard.Text);
        Assert.Empty(bed.Harness.Notifications.Items);
        Assert.Equal("Removed from the basket, no longer found: 1.", window.Status.Current.Message);
        Assert.Empty(window.Items);
    }

    [Fact]
    public async Task Stop_PassesNothingOn()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.HoldSearch(1, reached, release);

        var edit = window.EditInBatchCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(Token);
        Assert.True(window.IsBusy);
        Assert.False(window.ClearCommand.CanExecute(null));
        Assert.False(window.CopyTableCommand.CanExecute(null));
        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await edit;

        Assert.Empty(bed.Harness.Dialogs.BatchEditorRequests);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Equal("Stopped. Nothing was passed on.", window.Status.Current.Message);
        Assert.False(window.IsBusy);
    }

    [Fact]
    public async Task AFailedRead_PassesNothingOn()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();
        bed.FailSearches();

        await window.ExtractValuesCommand.ExecuteAsync(null);

        Assert.Empty(bed.Harness.Dialogs.ExtractionStarts);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("Could not read the basket objects again: ", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(4, window.Items.Count);
    }

    [Fact]
    public async Task Deleted_InTheWindow_LeavesTheList()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();

        bed.Harness.Changes.Publish([new(DirectoryChangeKind.Deleted, bed.Jan)]);

        Assert.Equal(["Anna Zielińska", "WAW-PC001", "GG_IT"], Names(window));
    }

    [Fact]
    public async Task TheEndOfTheSession_EmptiesTheWindow()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.Empty(window.Items);
        Assert.False(window.EditInBatchCommand.CanExecute(null));
        Assert.False(window.ClearCommand.CanExecute(null));
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);
    }

    [Fact]
    public async Task ADifferentLanguage_ChangesTheTexts()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        using var window = bed.CreateBasket();

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Koszyk", window.WindowTitle);
        Assert.Equal("Użytkownik", window.Items[0].TypeText);
        Assert.Equal("Obiekty w koszyku: 4. Użytkownicy: 1, Komputery: 1, Grupy: 1, Kontakty: 1.", window.Summary);
    }

    [Fact]
    public async Task Closing_Unsubscribes_AndToStringShowsNoValue()
    {
        var (bed, _) = await MixedAsync();
        using var _bed = bed;
        var window = bed.CreateBasket();
        Assert.All(new[] { window.ToString(), window.Items[0].ToString() }, t => Assert.DoesNotContain("Kowalski", t, StringComparison.OrdinalIgnoreCase));

        window.Dispose();
        bed.Basket.Clear();

        Assert.Empty(window.Items);
    }
}
