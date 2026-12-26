using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Helpdesk;
using AdMng.Presentation.Services;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Helpdesk;

/// <summary>The LAPS page: passwords on demand and masked, "Expire now" through the change plan (p5-helpdesk.md 4 and 5).</summary>
public class LapsPageTests
{
    private static async Task<(HelpdeskHarness Harness, LapsPageViewModel Page)> OpenAsync(string culture = "en-US")
    {
        var harness = await HelpdeskHarness.CreateAsync(culture);
        var page = await harness.LoadAsync(new LapsPageViewModel(harness.Context()), harness.Computer);
        await page.ActivateAsync();
        return (harness, page);
    }

    private static LapsEntryViewModel Entry(LapsPageViewModel page, LapsSource source) => Assert.Single(page.Entries, e => e.Source == source);

    [Fact]
    public async Task Activate_ReadsTheExpiryTimes_AndNoPassword()
    {
        var (harness, page) = await OpenAsync();

        Assert.Equal(["Windows LAPS", "Microsoft LAPS (legacy)"], page.Entries.Select(e => e.Title));
        var windows = Entry(page, LapsSource.WindowsLaps);
        Assert.StartsWith("Expires:", windows.ExpirationText, StringComparison.Ordinal);
        Assert.False(windows.IsExpired);
        Assert.StartsWith("Expired:", Entry(page, LapsSource.LegacyLaps).ExpirationText, StringComparison.Ordinal);
        Assert.True(Entry(page, LapsSource.LegacyLaps).IsExpired);
        Assert.All(page.Entries, e => Assert.False(e.Password.IsRevealed));
        Assert.All(page.Entries, e => Assert.Equal("••••••••", e.Password.Text));
        Assert.Empty(page.ReadAttributes);
        harness.AssertNoSecretAttributeWasRequested();
        Assert.False(page.HasChanges);
    }

    [Fact]
    public async Task Show_RevealsThePassword_AndHideMasksItAgain()
    {
        var (harness, page) = await OpenAsync();
        var entry = Entry(page, LapsSource.WindowsLaps);

        await entry.Password.ShowCommand.ExecuteAsync(null);

        Assert.True(entry.Password.IsRevealed);
        Assert.Equal(HelpdeskHarness.LapsPassword, entry.Password.Text);
        Assert.Equal("Administrator", entry.Account);
        Assert.StartsWith("Set on:", entry.UpdatedText, StringComparison.Ordinal);
        Assert.Null(entry.Note);
        Assert.False(Entry(page, LapsSource.LegacyLaps).Password.IsRevealed);
        harness.AssertNoSecretShown(entry, entry.Password, page, page.Status.Current.Message);

        entry.Password.HideCommand.Execute(null);

        Assert.False(entry.Password.IsRevealed);
        Assert.Equal("••••••••", entry.Password.Text);
    }

    [Fact]
    public async Task Copy_UsesTheSecretClipboard_AndKeepsTheValueMasked()
    {
        var (harness, page) = await OpenAsync();
        var entry = Entry(page, LapsSource.LegacyLaps);

        await entry.Password.CopyCommand.ExecuteAsync(null);

        Assert.Equal(HelpdeskHarness.LegacyPassword, harness.B2.Clipboard.Text);
        Assert.True(harness.B2.Clipboard.IsSecret);
        Assert.False(entry.Password.IsRevealed);
        Assert.Contains(harness.B2.Notifications.Items, i => i.Message.StartsWith("The password was copied", StringComparison.Ordinal));
        harness.AssertNoSecretShown(entry, entry.Password, page.Status.Current.Message);
    }

    [Fact]
    public async Task RefreshAndClose_DropTheShownPasswords()
    {
        var (_, page) = await OpenAsync();
        var first = Entry(page, LapsSource.WindowsLaps);
        await first.Password.ShowCommand.ExecuteAsync(null);

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.False(first.Password.IsRevealed);
        var second = Entry(page, LapsSource.WindowsLaps);
        await second.Password.ShowCommand.ExecuteAsync(null);
        Assert.True(second.Password.IsRevealed);

        page.EndOperations();

        Assert.False(second.Password.IsRevealed);
    }

    [Fact]
    public async Task APasswordAskedForDuringARefresh_DoesNotCancelTheRefresh()
    {
        var (harness, page) = await OpenAsync();
        var old = Entry(page, LapsSource.WindowsLaps);
        var gate = new TaskCompletionSource();
        harness.Session.BeforeOperationAsync = _ => gate.Task;
        var refresh = page.RefreshCommand.ExecuteAsync(null);
        harness.Session.ClearOperations();

        await old.Password.ShowCommand.ExecuteAsync(null);
        gate.SetResult();
        await refresh;

        Assert.False(old.Password.IsRevealed);
        Assert.NotSame(old, Entry(page, LapsSource.WindowsLaps));
        Assert.False(page.IsLoading);
        harness.AssertNoSecretAttributeWasRequested();
    }

    [Fact]
    public async Task EndSession_DropsThePasswords_AndTurnsOffReadingAndExpiring()
    {
        var (harness, page) = await OpenAsync();
        var entry = Entry(page, LapsSource.WindowsLaps);
        await entry.Password.ShowCommand.ExecuteAsync(null);

        page.EndSession();

        Assert.False(entry.Password.IsRevealed);
        Assert.False(entry.Password.ShowCommand.CanExecute(null));
        Assert.False(entry.Password.CopyCommand.CanExecute(null));
        Assert.False(page.ExpireNowCommand.CanExecute(null));
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task TheSheet_EndsItsPagesWithTheSession()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        using var sheet = harness.B2.Factory.CreatePropertySheet(harness.Computer);
        await sheet.InitializeAsync();
        var page = await harness.LoadAsync(new LapsPageViewModel(harness.Context()), harness.Computer);
        sheet.Pages.Add(page);
        await page.ActivateAsync();
        var entry = Entry(page, LapsSource.WindowsLaps);
        await entry.Password.ShowCommand.ExecuteAsync(null);

        await harness.B2.Sessions.DisconnectAsync();

        Assert.False(entry.Password.IsRevealed);
        Assert.False(entry.Password.ShowCommand.CanExecute(null));
    }

    /// <summary>A real property sheet with the LAPS page on it and the Windows LAPS password shown.</summary>
    private static async Task<(HelpdeskHarness Harness, PropertySheets.PropertySheetViewModel Sheet, LapsEntryViewModel Entry)> ShownInASheetAsync()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        var sheet = harness.B2.Factory.CreatePropertySheet(harness.Computer);
        await sheet.InitializeAsync();
        var page = await harness.LoadAsync(new LapsPageViewModel(harness.Context()), harness.Computer);
        sheet.Pages.Add(page);
        await page.ActivateAsync();
        var entry = Entry(page, LapsSource.WindowsLaps);
        await entry.Password.ShowCommand.ExecuteAsync(null);
        Assert.True(entry.Password.IsRevealed);
        return (harness, sheet, entry);
    }

    [Fact]
    public async Task TheSheetsRefresh_ThatFails_DropsTheShownPassword()
    {
        var (harness, sheet, entry) = await ShownInASheetAsync();
        using var _ = sheet;
        harness.Session.FailNext(FakeOperationKind.Get, harness.Computer, DirectoryErrorKind.ServerUnavailable);

        await sheet.RefreshCommand.ExecuteAsync(null);

        Assert.NotNull(sheet.LoadError);
        Assert.False(entry.Password.IsRevealed);
    }

    [Fact]
    public async Task TheSheetsRefresh_OfADeletedComputer_DropsTheShownPassword()
    {
        var (harness, sheet, entry) = await ShownInASheetAsync();
        using var _ = sheet;
        await harness.Session.DeleteAsync(harness.Computer, subtree: true, TestContext.Current.CancellationToken);

        await sheet.RefreshCommand.ExecuteAsync(null);

        Assert.True(sheet.IsDeleted);
        Assert.False(entry.Password.IsRevealed);
    }

    [Fact]
    public async Task ADeletionElsewhereInTheProgram_DropsTheShownPassword()
    {
        var (harness, sheet, entry) = await ShownInASheetAsync();
        using var _ = sheet;

        harness.B2.Changes.Publish([new DirectoryChange(DirectoryChangeKind.Deleted, harness.Computer)]);

        Assert.True(sheet.IsDeleted);
        Assert.False(entry.Password.IsRevealed);
    }

    [Fact]
    public async Task APasswordShownWhileTheSheetReads_IsDroppedWhenThatReadFails()
    {
        var (harness, sheet, entry) = await ShownInASheetAsync();
        using var _ = sheet;
        entry.Password.HideCommand.Execute(null);
        var gate = new TaskCompletionSource();
        harness.Session.BeforeOperationAsync = o => o.Attributes.Contains("objectClass") ? gate.Task : Task.CompletedTask;
        var refresh = sheet.RefreshCommand.ExecuteAsync(null);

        await entry.Password.ShowCommand.ExecuteAsync(null);
        Assert.True(entry.Password.IsRevealed);
        gate.SetException(new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The server is not operational."));
        await refresh;

        Assert.NotNull(sheet.LoadError);
        Assert.False(entry.Password.IsRevealed);
    }

    [Fact]
    public async Task AnEncryptedPassword_IsSaidToBeEncrypted_AndNotShown()
    {
        var (harness, page) = await OpenAsync();
        var time = harness.B2.Time.GetUtcNow();
        harness.Session.SetValues(harness.Computer, LapsAttributes.WindowsPassword);
        harness.Session.SetValues(
            harness.Computer,
            LapsAttributes.WindowsEncryptedPassword,
            FakeDirectoryBuilder.LapsEncryptedValue(time, FakeDirectoryBuilder.LapsProtectedData("Administrator", "Tajne#1", time)));
        var entry = Entry(page, LapsSource.WindowsLaps);

        await entry.Password.ShowCommand.ExecuteAsync(null);

        Assert.False(entry.Password.IsRevealed);
        Assert.Contains("encrypted", entry.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFailedRead_IsAnError_WithoutTheValue()
    {
        var (harness, page) = await OpenAsync();
        harness.Session.FailNext(FakeOperationKind.Get, harness.Computer, DirectoryErrorKind.ServerUnavailable);
        var entry = Entry(page, LapsSource.WindowsLaps);

        await entry.Password.ShowCommand.ExecuteAsync(null);

        Assert.False(entry.Password.IsRevealed);
        Assert.NotNull(page.Error);
        harness.AssertNoSecretShown(page.Status.Current.Message, page.Error);
    }

    [Fact]
    public async Task ExpireNow_WritesOnlyTheExpiryTimes_AfterAConfirmation()
    {
        var (harness, page) = await OpenAsync();
        Assert.True(page.ExpireNowCommand.CanExecute(null));
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        harness.Session.ClearOperations();

        await page.ExpireNowCommand.ExecuteAsync(null);

        var written = harness.Session.Writes.SelectMany(o => o.Modifications).Select(m => m.Attribute).Distinct().Order().ToArray();
        Assert.Equal([LapsAttributes.LegacyExpiration, LapsAttributes.WindowsExpiration], written.Order().ToArray());
        Assert.All(harness.Session.Writes, o => Assert.Equal(harness.Computer, o.DistinguishedName));
        Assert.True(Assert.Single(harness.B2.Dialogs.ConfirmDestructive));
        Assert.Contains(harness.B2.Dialogs.Shown, s => s.StartsWith("confirm:", StringComparison.Ordinal) && s.Contains("contoso.test", StringComparison.Ordinal));
        var now = HelpdeskHarness.FileTime(harness.B2.Time.GetUtcNow());
        Assert.Equal(now, Assert.Single(harness.Session.GetValues(harness.Computer, LapsAttributes.WindowsExpiration)).ToString());
        Assert.Empty(harness.B2.Dialogs.Errors);
        harness.AssertNoSecretShown(page.Status.Current.Message);
    }

    [Fact]
    public async Task ExpireNow_Declined_WritesNothing()
    {
        var (harness, page) = await OpenAsync();
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(false);

        await page.ExpireNowCommand.ExecuteAsync(null);

        Assert.Empty(harness.Session.Writes);
        Assert.True(page.ExpireNowCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExpireNow_AfterTheSessionChangedDuringTheQuestion_WritesNothing(bool replaced)
    {
        // A disconnect alone would be refused by the coordinator too; a session that replaced the page's one would not.
        var harness = await HelpdeskHarness.CreateAsync(onDomainController: true);
        var page = await harness.LoadAsync(new LapsPageViewModel(harness.Context()), harness.Computer);
        await page.ActivateAsync();
        harness.B2.Dialogs.BeforeConfirmAnswer = () => replaced ? harness.ReplaceSessionAsync() : harness.B2.Sessions.DisconnectAsync();
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(true);

        await page.ExpireNowCommand.ExecuteAsync(null);

        Assert.Empty(harness.Session.Writes);
        Assert.Contains(harness.B2.Notifications.Items, i => i.Severity == NotificationSeverity.Warning);
    }

    [Fact]
    public async Task WithoutPermission_ExpireNowIsOff_AndSaysWhy()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        var context = harness.Context();
        context.Permissions = new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>(["description"], StringComparer.OrdinalIgnoreCase),
        };
        var page = await harness.LoadAsync(new LapsPageViewModel(context), harness.Computer);
        await page.ActivateAsync();

        Assert.False(page.ExpireNowCommand.CanExecute(null));
        Assert.Equal("You do not have permission to change this value.", page.ExpireUnavailableReason);
    }

    /// <summary>A page whose account may write only <paramref name="writable"/>.</summary>
    private static async Task<(HelpdeskHarness Harness, LapsPageViewModel Page)> OpenWithRightsAsync(string culture, params string[] writable)
    {
        var harness = await HelpdeskHarness.CreateAsync(culture);
        var context = harness.Context();
        context.Permissions = new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>(writable, StringComparer.OrdinalIgnoreCase),
        };
        var page = await harness.LoadAsync(new LapsPageViewModel(context), harness.Computer);
        await page.ActivateAsync();
        return (harness, page);
    }

    [Theory]
    [InlineData(LapsAttributes.WindowsExpiration, "Microsoft LAPS (legacy): the expiry time is not changed")]
    [InlineData(LapsAttributes.LegacyExpiration, "Windows LAPS: the expiry time is not changed")]
    public async Task ExpireNow_WithTheRightForOneLapsOnly_WritesThatOne_AndSaysWhichIsLeftOut(string writable, string note)
    {
        var (harness, page) = await OpenWithRightsAsync("en-US", writable);

        Assert.True(page.ExpireNowCommand.CanExecute(null));
        Assert.Null(page.ExpireUnavailableReason);
        Assert.StartsWith(note, page.ExpireLeftOutNote, StringComparison.Ordinal);
        harness.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        harness.Session.ClearOperations();

        await page.ExpireNowCommand.ExecuteAsync(null);

        var written = harness.Session.Writes.SelectMany(o => o.Modifications!).Select(m => m.Attribute).Distinct();
        Assert.Equal([writable], written);
        Assert.Contains(harness.B2.Dialogs.Shown, s => s.StartsWith("confirm:", StringComparison.Ordinal) && s.Contains(note, StringComparison.Ordinal));
        Assert.Empty(harness.B2.Dialogs.Errors);
    }

    [Fact]
    public async Task ExpireNow_WithBothRights_LeavesNothingOut()
    {
        var (_, page) = await OpenAsync();

        Assert.Null(page.ExpireLeftOutNote);
    }

    [Fact]
    public async Task WithoutAnExpiry_ThereIsNothingToExpire()
    {
        var harness = await HelpdeskHarness.CreateAsync("pl-PL");
        harness.Session.SetValues(harness.Computer, LapsAttributes.WindowsExpiration);
        harness.Session.SetValues(harness.Computer, LapsAttributes.LegacyExpiration);
        var page = await harness.LoadAsync(new LapsPageViewModel(harness.Context()), harness.Computer);

        await page.ActivateAsync();

        Assert.False(page.ExpireNowCommand.CanExecute(null));
        Assert.Equal("Nie zapisano czasu wygaśnięcia, więc nie ma czego wygaszać.", page.ExpireUnavailableReason);
        Assert.All(page.Entries, e => Assert.Equal("Nie zapisano czasu wygaśnięcia.", e.ExpirationText));
    }

    [Fact]
    public void ASecretValueViewModel_NeverPrintsItsValue()
    {
        var secret = new SecretValueViewModel(_ => Task.FromResult<string?>(HelpdeskHarness.LapsPassword), _ => true);

        secret.ShowCommand.Execute(null);

        Assert.True(secret.IsRevealed);
        Assert.DoesNotContain(HelpdeskHarness.LapsPassword, secret.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASecretValueViewModel_DiscardsAReadThatEndsAfterItWasCleared()
    {
        var read = new TaskCompletionSource<string?>();
        var copied = new List<string>();
        var secret = new SecretValueViewModel(_ => read.Task, value => { copied.Add(value); return true; });
        var show = secret.ShowCommand.ExecuteAsync(null);
        var copy = secret.CopyCommand.ExecuteAsync(null);

        secret.Clear();
        read.SetResult(HelpdeskHarness.LapsPassword);
        await show;
        await copy;

        Assert.False(secret.IsRevealed);
        Assert.Empty(copied);
    }
}
