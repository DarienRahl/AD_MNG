using System.Windows;
using System.Windows.Automation;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

[Collection(UiTestCollection.Name)]
public sealed class DialogWindowTests
{
    [Fact]
    public Task MessageDialogs_RenderEveryKind_AndReportTheResult() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var windows = context.Services.GetRequiredService<IWindowService>();

        var info = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.Information("Informacja", "Zażółć gęślą jaźń.", localizer));
        var error = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.Error("Błąd", "Nie można połączyć.", localizer));
        var confirm = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.Confirmation("Usuń", "Czy usunąć obiekt?", destructive: true, localizer));
        var typed = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.TypedConfirmation("Usuń", "Wpisz 120.", "120", localizer));
        foreach (var window in new[] { info, error, confirm, typed })
        {
            UiTestSupport.ShowOffScreen(window);
        }

        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("Tak", confirm.ViewModel.ConfirmText);
        Assert.True(confirm.CancelButton.IsDefault);

        // The typed confirmation enables "Confirm" only for the exact text.
        Assert.False(typed.ViewModel.ConfirmCommand.CanExecute(null));
        typed.TypedInput.Text = "12";
        Assert.False(typed.ViewModel.ConfirmCommand.CanExecute(null));
        typed.TypedInput.Text = "120";
        Assert.True(typed.ViewModel.ConfirmCommand.CanExecute(null));
        typed.ViewModel.ConfirmCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(typed.Result);
        Assert.False(typed.IsVisible);

        confirm.ViewModel.CancelCommand.Execute(null);
        Assert.False(confirm.Result);
        context.AssertHealthy();
    });

    /// <summary>
    /// The close question of a window that executes changes (the owner's decision D-A): labelled buttons - "Stop and close"
    /// (destructive), "Close and continue in the background" when the execution may go on without the window, and "Don't
    /// close", which is Enter and Esc - in both languages, with automation names, and the answer each button gives.
    /// </summary>
    [Theory]
    [InlineData("en", "Stop and close", "Close and continue in the background", "Don't close")]
    [InlineData("pl", "Zatrzymaj i zamknij", "Zamknij i kontynuuj w tle", "Nie zamykaj")]
    public Task TheCloseQuestion_HasThreeButtons_OrTwo_EnterAndEscKeepTheWindow(string language, string stop, string continueText, string keep) =>
        WpfTestHost.RunAsync(async () =>
        {
            await using var context = await UiTestContext.CreateAsync(language: language);
            var localizer = context.Services.GetRequiredService<ILocalizer>();
            var windows = context.Services.GetRequiredService<IWindowService>();
            var three = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.CloseQuestion("Batch", "Executing…", canContinue: true, localizer));
            var two = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.CloseQuestion("Batch", "Executing…", canContinue: false, localizer));
            UiTestSupport.ShowOffScreen(three);
            UiTestSupport.ShowOffScreen(two);
            await UiTestSupport.WaitForIdleAsync();

            foreach (var window in new[] { three, two })
            {
                Assert.Equal(stop, window.ConfirmButton.Content);
                Assert.Equal(stop, AutomationProperties.GetName(window.ConfirmButton));
                Assert.Equal(keep, window.CancelButton.Content);
                Assert.Equal(keep, AutomationProperties.GetName(window.CancelButton));
                Assert.Same(window.FindResource("Ad.DangerDialogButton"), window.ConfirmButton.Style);

                // Enter and Esc both mean "Don't close".
                Assert.True(window.CancelButton.IsDefault);
                Assert.True(window.CancelButton.IsCancel);
                Assert.False(window.ConfirmButton.IsDefault);
                Assert.False(window.ContinueButton.IsDefault);
                Assert.False(window.ContinueButton.IsCancel);
            }

            Assert.Equal(Visibility.Visible, three.ContinueButton.Visibility);
            Assert.Equal(continueText, three.ContinueButton.Content);
            Assert.Equal(continueText, AutomationProperties.GetName(three.ContinueButton));
            Assert.Equal(Visibility.Collapsed, two.ContinueButton.Visibility);

            // The answers.
            ControlHost.Press(three.ContinueButton);
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(three.Result);
            Assert.Equal(CloseAnswer.CloseAndContinue, three.ViewModel.Answer);
            ControlHost.Press(two.CancelButton);
            await UiTestSupport.WaitForIdleAsync();
            Assert.False(two.Result);
            Assert.Equal(CloseAnswer.KeepOpen, two.ViewModel.Answer);
            var again = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.CloseQuestion("Batch", "Executing…", canContinue: false, localizer));
            UiTestSupport.ShowOffScreen(again);
            await UiTestSupport.WaitForIdleAsync();
            ControlHost.Press(again.ConfirmButton);
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(again.Result);
            Assert.Equal(CloseAnswer.StopAndClose, again.ViewModel.Answer);
            context.AssertHealthy();
        });

    /// <summary>
    /// A destructive Yes/No with a third, labelled button between them (the card window's close question, design note
    /// docs/dev/phase3-card-assignment.md D14: "Export the list first"): Enter and Esc are the No button (default and cancel),
    /// and each way of closing the dialog gives the answer <see cref="DialogService.ConfirmWithAlternativeAsync"/> returns –
    /// the third button <see cref="ConfirmAnswer.Alternative"/>, Yes <see cref="ConfirmAnswer.Yes"/>, No and the title bar's
    /// close <see cref="ConfirmAnswer.No"/>.
    /// </summary>
    [Fact]
    public Task TheConfirmationWithAnAlternative_HasThreeButtons_EnterAndEscDecline() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var windows = context.Services.GetRequiredService<IWindowService>();
        async Task<MessageDialogWindow> OpenAsync()
        {
            var window = (MessageDialogWindow)windows.CreateWindow(MessageDialogViewModel.ConfirmationWithAlternative(
                "Przypisywanie kart", "Odrzucić 2 zeskanowane karty, które nie zostały zapisane?", "Najpierw wyeksportuj listę", destructive: true, localizer));
            UiTestSupport.ShowOffScreen(window);
            await UiTestSupport.WaitForIdleAsync();
            return window;
        }

        ConfirmAnswer AnswerOf(MessageDialogWindow window) => DialogService.ConfirmAnswerOf(window.Result == true, window.ViewModel.Answer);

        var first = await OpenAsync();
        Assert.Equal("Tak", first.ConfirmButton.Content);
        Assert.Equal("Najpierw wyeksportuj listę", first.ContinueButton.Content);
        Assert.Equal("Najpierw wyeksportuj listę", AutomationProperties.GetName(first.ContinueButton));
        Assert.Equal(Visibility.Visible, first.ContinueButton.Visibility);
        Assert.Equal("Nie", first.CancelButton.Content);
        Assert.Same(first.FindResource("Ad.DangerDialogButton"), first.ConfirmButton.Style);

        // Enter and Esc press "Nie": it is the default and the cancel button, and no other button is either.
        Assert.True(first.CancelButton.IsDefault);
        Assert.True(first.CancelButton.IsCancel);
        Assert.False(first.ContinueButton.IsDefault);
        Assert.False(first.ContinueButton.IsCancel);
        Assert.False(first.ConfirmButton.IsDefault);
        Assert.False(first.ConfirmButton.IsCancel);

        ControlHost.Press(first.ContinueButton);
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(first.Result);
        Assert.Equal(ConfirmAnswer.Alternative, AnswerOf(first));

        var second = await OpenAsync();
        ControlHost.Press(second.ConfirmButton);
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(second.Result);
        Assert.Equal(ConfirmAnswer.Yes, AnswerOf(second));

        var third = await OpenAsync();
        ControlHost.Press(third.CancelButton);
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(third.Result);
        Assert.False(third.IsVisible);
        Assert.Equal(ConfirmAnswer.No, AnswerOf(third));

        // The title bar's close button: no result at all, which is No.
        var fourth = await OpenAsync();
        fourth.Close();
        await UiTestSupport.WaitForIdleAsync();
        Assert.Null(fourth.Result);
        Assert.Equal(ConfirmAnswer.No, AnswerOf(fourth));
        context.AssertHealthy();
    });

    [Fact]
    public Task SavedViewEditor_ValidatesTestsAndSaves() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var editor = context.Services.GetRequiredService<SavedViewEditorViewModel>();
        var window = (SavedViewEditorWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(editor);
        UiTestSupport.ShowOffScreen(window);
        await UiTestSupport.WaitForIdleAsync();

        editor.Name = "Księgowość – wyłączone";
        editor.Filter = "(&(objectCategory=person)(department=Księgowość)";
        await UiTestSupport.WaitForIdleAsync();
        Assert.NotNull(editor.FilterError);
        Assert.False(editor.SaveCommand.CanExecute(null));

        editor.Filter = "(&(objectCategory=person)(department=Księgowość))";
        await editor.TestCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Null(editor.FilterError);
        Assert.False(string.IsNullOrEmpty(editor.TestResult));

        editor.SaveCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.Result);
        Assert.NotNull(editor.Result);
        context.AssertHealthy();
    });

    [Fact]
    public Task ColumnChooser_AddsAndReordersColumns() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();
        var list = context.Services.GetRequiredService<ObjectListViewModel>();
        await list.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        var chooser = list.CreateColumnChooser();
        var window = (ColumnChooserWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(chooser);
        UiTestSupport.ShowOffScreen(window);
        await UiTestSupport.WaitForIdleAsync();

        Assert.NotEmpty(chooser.Available);
        chooser.FilterText = "zzz-no-such-attribute";
        await UiTestSupport.WaitForIdleAsync();
        Assert.Empty(chooser.Available);
        chooser.FilterText = string.Empty;
        await UiTestSupport.WaitForIdleAsync();
        chooser.SelectedAvailable = chooser.Available.FirstOrDefault(c => c.Attribute == "department") ?? chooser.Available[0];
        chooser.AddCommand.Execute(null);
        chooser.SelectedColumn = chooser.Selected[^1];
        chooser.MoveUpCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(4, chooser.Result.Count);

        window.OkButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(window.Result);
        list.Dispose();
        context.AssertHealthy();
    });
}
