using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// The small additions for daily work (docs/dev/p3-daily-small.md) through the real windows over the fake directory: the
/// bad password attempts of every DC in the account review and the hand-over of accounts from its lists to the inactive
/// accounts wizard. The binding-error listener of the host is part of every assertion; the logic is covered by the view
/// model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class DailyWorkUiTests
{
    [Fact]
    public Task TheButtons_AreShownOnTheirListsOnly() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var (window, review) = await OpenReviewAsync(context);

        foreach (var tile in review.Tiles)
        {
            window.TilesList.SelectedItem = tile;
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(tile.Check, review.SelectedCheck);
            Assert.Equal(tile.Check == AccountCheck.Locked ? Visibility.Visible : Visibility.Collapsed, window.BadPasswordsButton.Visibility);
            var handsOver = tile.Check is AccountCheck.Inactive or AccountCheck.NeverLoggedOn or AccountCheck.Disabled;
            Assert.Equal(handsOver ? Visibility.Visible : Visibility.Collapsed, window.InactiveWizardButton.Visibility);
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task TheLockedList_ShowsTheBadPasswordsOfEveryDomainController() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var session = context.Directory.Session;
        session.SeedDomainController("dc01.contoso.test", Guid.NewGuid(), isPdc: true);
        session.SeedDomainController("dc02.contoso.test", Guid.NewGuid(), isPdc: false);
        var zaneta = context.Company.ZanetaSzymanska;
        session.SetValues(zaneta, Attr.BadPwdCount, "3");
        session.SetValues(zaneta, Attr.BadPasswordTime, FileTime(DateTimeOffset.UtcNow.AddMinutes(-5)));
        await context.ConnectAsync();
        var (window, review) = await OpenReviewAsync(context);
        window.TilesList.SelectedItem = review.Tiles.Single(t => t.Check == AccountCheck.Locked);
        await UiTestSupport.WaitForIdleAsync();

        // The two columns are empty until the button is pressed; the other read is not offered on this list.
        Assert.Equal(review.Columns.Count, window.ItemsGrid.Columns.Count);
        var header = window.ItemsGrid.Columns.Single(c => (string)((GridViewColumnHeader)c.Header).Content == "Bad passwords (per DC)");
        Assert.Equal(280, header.Width);
        Assert.Equal(string.Empty, Assert.Single(review.Items)[AccountReviewColumns.BadPasswords]);
        Assert.Equal(Visibility.Collapsed, window.ExactLastLogonButton.Visibility);
        Assert.Same(review.ReadBadPasswordsCommand, window.BadPasswordsButton.Command);
        Assert.Same(review.AccountsStatus.CancelCommand, window.BadPasswordsButton.CancelCommand);
        Assert.Equal(ActionButtonState.Idle, window.BadPasswordsButton.State);
        Assert.True(window.BadPasswordsButton.IsEnabled);

        // The other DC waits for the test: while one read runs, only the button that started it runs.
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Connector.ServerGate = release;
        try
        {
            ControlHost.Press(window.BadPasswordsButton);
            await UiWait.UntilAsync(
                () => review.IsReadingDomainControllers && window.BadPasswordsButton.State == ActionButtonState.Running,
                "the counters are being read");
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(review.AccountsStatus.IsWorking);
            Assert.Equal(ActionButtonState.Idle, window.ExactLastLogonButton.State);
        }
        finally
        {
            release.TrySetResult();
        }

        await UiWait.UntilAsync(
            () => !review.IsReadingDomainControllers && review.Items[0][AccountReviewColumns.BadPasswords].Length > 0,
            "the counters were read");
        await UiTestSupport.WaitForIdleAsync();

        var row = Assert.Single(review.Items);
        Assert.Equal("dc01.contoso.test: 3; dc02.contoso.test: 3", row[AccountReviewColumns.BadPasswords]);
        Assert.Contains("dc01.contoso.test", row[AccountReviewColumns.LastBadPassword], StringComparison.Ordinal);
        Assert.Contains(UiWait.Descendants<TextBlock>(window.ItemsList), t => t.Text == row[AccountReviewColumns.BadPasswords]);
        Assert.Contains(UiWait.Descendants<TextBlock>(window.ItemsList), t => t.Text == row[AccountReviewColumns.LastBadPassword]);
        Assert.Equal(PageStatusKind.Done, window.PageStatus.Kind);
        Assert.Equal(ActionButtonState.Idle, window.BadPasswordsButton.State);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheInactiveList_HandsTheSelectionToTheWizard_WhichSaysSo_AndSearchesAllOnRequest() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var session = context.Directory.Session;
        var pawel = context.Company.PawelLewandowski;
        var now = DateTimeOffset.UtcNow;
        session.SetValues(pawel, Attr.WhenCreated, AdConvert.ToGeneralizedTime(now.AddDays(-800)));
        session.SetValues(pawel, Attr.LastLogonTimestamp, FileTime(now.AddDays(-200)));
        await context.ConnectAsync();
        var (window, review) = await OpenReviewAsync(context);
        window.TilesList.SelectedItem = review.Tiles.Single(t => t.Check == AccountCheck.Inactive);
        await UiTestSupport.WaitForIdleAsync();
        window.ItemsList.SelectedItem = review.Items.Single(r => r.Name == "Paweł Lewandowski");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Same(review.HandToInactiveWizardCommand, window.InactiveWizardButton.Command);
        Assert.True(window.InactiveWizardButton.IsEnabled);

        var opened = false;
        var drive = UiWait.DriveModalAsync<InactiveAccountsWindow>(async wizard =>
        {
            opened = true;
            await UiWait.InitializedAsync(wizard.Initialization);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            var viewModel = wizard.ViewModel;

            // The note and its button stand above the fields; computers are not searched.
            Assert.True(viewModel.IsHandedOver);
            Assert.True(wizard.HandOverPanel.IsVisible);
            Assert.Equal("Accounts from the account review: 1.", wizard.HandOverText.Text);
            Assert.True(wizard.SearchAllButton.IsEnabled);
            Assert.Same(viewModel.SearchAllCommand, wizard.SearchAllButton.Command);
            Assert.False(wizard.ComputersBox.IsChecked);

            ControlHost.Press(wizard.FindButton);
            await UiWait.UntilAsync(() => viewModel.IsComplete && wizard.AccountsList.Items.Count == 1, "the handed account is listed");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.Equal("Paweł Lewandowski", Assert.Single(viewModel.Rows).Name);
            Assert.Equal("Accounts from the account review: 1.", wizard.HandOverText.Text);

            ControlHost.Press(wizard.SearchAllButton);
            await UiWait.UntilAsync(() => !viewModel.IsHandedOver, "the search is no longer limited");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.False(wizard.HandOverPanel.IsVisible);
            Assert.Empty(wizard.AccountsList.Items);
            Assert.True(wizard.FindButton.IsDefault);
            wizard.Close();
        });
        ControlHost.Press(window.InactiveWizardButton);
        await drive;
        Assert.True(opened, "the button opened no wizard");
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>The account review window of the connected sample company, checked over the whole domain.</summary>
    private static async Task<(AccountReviewWindow Window, AccountReviewViewModel Review)> OpenReviewAsync(UiTestContext context)
    {
        var windows = context.Services.GetRequiredService<IWindowService>();
        var factory = context.Services.GetRequiredService<IDialogViewModelFactory>();
        var window = (AccountReviewWindow)windows.CreateWindow(factory.CreateAccountReview());
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await window.ViewModel.RunCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        return (window, window.ViewModel);
    }

    private static string FileTime(DateTimeOffset value) => AdConvert.ToFileTime(value).ToString(CultureInfo.InvariantCulture);
}
