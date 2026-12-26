using AdMng.Core.Directory;
using AdMng.Presentation.Helpdesk;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Helpdesk;

/// <summary>The BitLocker page and the search by key ID: passwords on demand and masked (p5-helpdesk.md 4 and 5).</summary>
public class BitLockerViewModelTests
{
    private static async Task<(HelpdeskHarness Harness, BitLockerPageViewModel Page)> OpenPageAsync()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        var page = await harness.LoadAsync(new BitLockerPageViewModel(harness.Context()), harness.Computer);
        await page.ActivateAsync();
        return (harness, page);
    }

    [Fact]
    public async Task ThePage_ListsTheKeys_WithoutReadingAPassword()
    {
        var (harness, page) = await OpenPageAsync();

        Assert.Equal(["9F8E7D6C", "4A1B2C3D"], page.Keys.Select(k => k.ShortKeyId));
        Assert.All(page.Keys, k => Assert.Equal("••••••••", k.Password.Text));
        Assert.Null(page.Note);
        Assert.Equal("Recovery keys: 2", page.Status.Current.Message);
        Assert.Empty(page.ReadAttributes);
        harness.AssertNoSecretAttributeWasRequested();
    }

    [Fact]
    public async Task Show_And_Copy_ReadThePassword_AndLeakItNowhere()
    {
        var (harness, page) = await OpenPageAsync();
        var newest = page.Keys[0];
        var older = page.Keys[1];

        await newest.Password.ShowCommand.ExecuteAsync(null);
        await older.Password.CopyCommand.ExecuteAsync(null);

        Assert.Equal(HelpdeskHarness.SecondRecoveryPassword, newest.Password.Text);
        Assert.Equal(HelpdeskHarness.RecoveryPassword, harness.B2.Clipboard.Text);
        Assert.True(harness.B2.Clipboard.IsSecret);
        Assert.False(older.Password.IsRevealed);
        harness.AssertNoSecretShown(newest, newest.Password, older, page.Status.Current.Message);

        newest.CopyKeyIdCommand.Execute(null);

        Assert.Equal("9F8E7D6C-1111-2222-3333-444455556666", harness.B2.Clipboard.Text);
        Assert.False(harness.B2.Clipboard.IsSecret);
    }

    [Fact]
    public async Task RefreshCloseAndSessionEnd_DropThePasswords()
    {
        var (_, page) = await OpenPageAsync();
        var first = page.Keys[0];
        await first.Password.ShowCommand.ExecuteAsync(null);

        await page.RefreshCommand.ExecuteAsync(null);
        Assert.False(first.Password.IsRevealed);

        var second = page.Keys[0];
        await second.Password.ShowCommand.ExecuteAsync(null);
        page.EndOperations();
        Assert.False(second.Password.IsRevealed);

        await second.Password.ShowCommand.ExecuteAsync(null);
        page.EndSession();

        Assert.False(second.Password.IsRevealed);
        Assert.False(second.Password.ShowCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheSheetsRefresh_ThatFails_DropsTheShownRecoveryPassword()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        using var sheet = harness.B2.Factory.CreatePropertySheet(harness.Computer);
        await sheet.InitializeAsync();
        var page = await harness.LoadAsync(new BitLockerPageViewModel(harness.Context()), harness.Computer);
        sheet.Pages.Add(page);
        await page.ActivateAsync();
        var row = page.Keys[0];
        await row.Password.ShowCommand.ExecuteAsync(null);
        Assert.True(row.Password.IsRevealed);
        harness.Session.FailNext(FakeOperationKind.Get, harness.Computer, DirectoryErrorKind.ServerUnavailable);

        await sheet.RefreshCommand.ExecuteAsync(null);

        Assert.NotNull(sheet.LoadError);
        Assert.False(row.Password.IsRevealed);
    }

    [Fact]
    public async Task APasswordThatDoesNotComeBack_IsSaidToBeNotReadable()
    {
        var (harness, page) = await OpenPageAsync();
        var row = page.Keys[0];
        harness.Session.HideAttributes(row.DistinguishedName, "msFVE-RecoveryPassword");

        await row.Password.ShowCommand.ExecuteAsync(null);

        Assert.False(row.Password.IsRevealed);
        Assert.Equal("This account may not read the recovery password.", row.Note);
    }

    [Fact]
    public async Task AComputerWithoutKeys_SaysSo()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        var page = await harness.LoadAsync(new BitLockerPageViewModel(harness.Context()), harness.B2.Company.Computer2);

        await page.ActivateAsync();

        Assert.Empty(page.Keys);
        Assert.StartsWith("No recovery keys", page.Note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", false, false)]
    [InlineData("4a1b", false, true)]
    [InlineData("zzzzzzzz", false, true)]
    [InlineData("4A1B2C3D", true, false)]
    [InlineData("4a1b2c3d-1111-2222-3333-444455556666", true, false)]
    public async Task Search_NeedsAKeyId(string input, bool canSearch, bool error)
    {
        var harness = await HelpdeskHarness.CreateAsync();
        using var window = new BitLockerSearchViewModel(harness.B2.Services) { KeyIdText = input };

        Assert.Equal(canSearch, window.SearchCommand.CanExecute(null));
        Assert.Equal(error, window.InputError is not null);
    }

    [Fact]
    public async Task Search_FindsTheKeyByItsFirstCharacters_AndShowsTheComputer()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        using var window = new BitLockerSearchViewModel(harness.B2.Services) { KeyIdText = "4a1b2c3d" };

        await window.SearchCommand.ExecuteAsync(null);

        var row = Assert.Single(window.Results);
        Assert.Equal("4A1B2C3D-1111-2222-3333-444455556666", row.KeyId);
        Assert.Equal(harness.Computer, row.ComputerDn, ignoreCase: true);
        Assert.Equal("Keys found: 1", window.Status.Current.Message);
        harness.AssertNoSecretAttributeWasRequested();

        await row.Password.ShowCommand.ExecuteAsync(null);

        Assert.Equal(HelpdeskHarness.RecoveryPassword, row.Password.Text);
        harness.AssertNoSecretShown(row, row.Password, window.Status.Current.Message, window);

        await window.OpenComputerCommand.ExecuteAsync(row);

        Assert.Equal([row.ComputerDn], harness.B2.Dialogs.PropertiesShown);
    }

    [Fact]
    public async Task Search_WithNoMatch_SaysSo_AndANewSearchDropsOldPasswords()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        using var window = new BitLockerSearchViewModel(harness.B2.Services) { KeyIdText = "4a1b2c3d" };
        await window.SearchCommand.ExecuteAsync(null);
        var row = Assert.Single(window.Results);
        await row.Password.ShowCommand.ExecuteAsync(null);

        window.KeyIdText = "00000000";
        await window.SearchCommand.ExecuteAsync(null);

        Assert.Empty(window.Results);
        Assert.False(row.Password.IsRevealed);
        Assert.StartsWith("No recovery key with this ID", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Search_AFailure_IsAnError()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        harness.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.ServerUnavailable);
        using var window = new BitLockerSearchViewModel(harness.B2.Services) { KeyIdText = "4a1b2c3d" };

        await window.SearchCommand.ExecuteAsync(null);

        Assert.Empty(window.Results);
        Assert.StartsWith("Could not search for the recovery key", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClosingTheWindow_DropsThePasswords()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        var window = new BitLockerSearchViewModel(harness.B2.Services) { KeyIdText = "4a1b2c3d" };
        await window.SearchCommand.ExecuteAsync(null);
        var row = Assert.Single(window.Results);
        await row.Password.ShowCommand.ExecuteAsync(null);
        Assert.True(row.Password.IsRevealed);

        window.Dispose();

        Assert.False(row.Password.IsRevealed);
    }

    [Fact]
    public async Task EndingTheSession_DropsThePasswordsOfTheWindow()
    {
        var harness = await HelpdeskHarness.CreateAsync();
        var window = new BitLockerSearchViewModel(harness.B2.Services) { KeyIdText = "4a1b2c3d" };
        await window.SearchCommand.ExecuteAsync(null);
        var row = Assert.Single(window.Results);
        await row.Password.ShowCommand.ExecuteAsync(null);

        await harness.B2.Sessions.DisconnectAsync();

        Assert.False(row.Password.IsRevealed);
        Assert.False(row.Password.ShowCommand.CanExecute(null));
        Assert.False(window.SearchCommand.CanExecute(null));
        window.Dispose();
    }
}
