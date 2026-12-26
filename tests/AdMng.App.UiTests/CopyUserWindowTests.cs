using System.Windows;
using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Services;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// "Copy user" (docs/dev/p3-copy-user.md 7) through the real window over the fake directory: the template and what is copied,
/// the change plan executed in the window, the generated password, and the entry point that selects the new account. The
/// binding-error listener of the host is part of every assertion; the logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class CopyUserWindowTests
{
    private const string Typed = "Nowe!Haslo2026";
    private const string Mask = "••••••••";

    [Fact]
    public Task TheWindow_ShowsTheTemplate_WhatIsCopied_AndTheNamesOfTheNewPerson() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync("pl");
        var template = await PrepareTemplateAsync(context);
        var window = await OpenAsync(context, template);
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // One status line over the status of the window; the Details step is shown and the preview is not.
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Same(viewModel.Status.CloseCommand, line.CloseCommand);
        Assert.Contains("Jan Kowalski", window.Title, StringComparison.Ordinal);
        Assert.True(window.DetailsPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);
        Assert.Equal("Jan Kowalski", window.TemplateNameText.Text);
        Assert.Equal("jan.kowalski", window.TemplateLogonText.Text);
        Assert.Equal(viewModel.ContainerPath, window.ContainerText.Text);
        Assert.Same(viewModel.PickContainerCommand, window.ChangeContainerButton.Command);
        Assert.Same(viewModel.NextCommand, window.NextButton.Command);
        Assert.Same(viewModel.Status.CancelCommand, window.NextButton.CancelCommand);
        Assert.True(window.NextButton.IsDefault);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.BackButton.IsVisible);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.CloseButton.IsCancel);
        Assert.Equal("Anuluj", window.CloseButton.Content);

        // The names follow the rules as the first and last name are typed.
        window.GivenNameBox.Text = "Zofia";
        window.SurnameBox.Text = "Żak";
        await UiWait.UntilAsync(() => window.SamBox.Text == "zofia.zak", "the logon name follows the rules");
        Assert.Equal("Zofia Żak", window.FullNameBox.Text);
        Assert.Equal("Zofia Żak", window.DisplayNameBox.Text);
        Assert.Equal("zofia.zak", window.UpnPrefixBox.Text);
        Assert.Equal("contoso.test", window.UpnSuffixBox.SelectedItem);
        Assert.True(window.MustChangeBox.IsChecked);

        // The copied attributes, the groups and what is not copied, each tab drawn.
        window.CopiedTabs.SelectedItem = window.GroupsTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(viewModel.Groups.Count, window.GroupsList.Items.Count);
        var primary = viewModel.Groups.Single(g => g.IsPrimary);
        var privileged = viewModel.Groups.Single(g => g.Name == "GG_Admini_Serwerów");
        Assert.False(privileged.IsSelected);
        var rows = UiWait.Descendants<CheckBox>(window.GroupsList).ToList();
        Assert.Equal(viewModel.Groups.Count, rows.Count);
        Assert.False(rows[viewModel.Groups.IndexOf(primary)].IsEnabled);
        Assert.False(rows[viewModel.Groups.IndexOf(privileged)].IsChecked);

        window.CopiedTabs.SelectedItem = window.NotCopiedTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(viewModel.Skipped.Count, window.SkippedList.Items.Count);
        Assert.NotEmpty(viewModel.Skipped);

        window.CopiedTabs.SelectedItem = window.AttributesTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(viewModel.Attributes.Count, window.AttributesList.Items.Count);
        var department = viewModel.Attributes.Single(a => a.Attribute == Attr.Department);
        var check = UiWait.Descendants<CheckBox>(window.AttributesList).ElementAt(viewModel.Attributes.IndexOf(department));
        Assert.True(check.IsChecked);
        check.IsChecked = false;
        Assert.False(department.IsSelected);

        // A folder that stays the template's is said in the findings, which are notes in the style of their severity.
        await UiWait.UntilAsync(() => viewModel.Messages.Count > 0, "a finding");
        Assert.True(window.MessagesScroll.IsVisible);
        Assert.Equal(viewModel.Messages.Count, window.MessagesList.Items.Count);
        var warning = UiWait.Descendants<ContentControl>(window.MessagesList)
            .First(c => c.Style == (Style)Application.Current.FindResource("Ad.Note.Attention"));
        Assert.True(warning.IsVisible);
        context.AssertHealthy();
    });

    [Fact]
    public Task Next_ShowsThePlanInTheWindow_ExecuteCreatesTheAccount_AndUndoDeletesIt() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var template = await PrepareTemplateAsync(context);
        var window = await OpenAsync(context, template);
        var viewModel = window.ViewModel;
        var line = window.PageStatus;
        await EnterNameAsync(window);
        window.PasswordBox.Password = Typed;
        window.ConfirmPasswordBox.Password = Typed;

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        // The window's one line is the preview's, and the body of the preview shows the plan of the view model.
        Assert.False(window.DetailsPanel.IsVisible);
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(preview.Status.Current, line.Status);
        Assert.Equal(preview.ChangeTitle, window.ChangeTitleText.Text);
        Assert.Equal(preview.Rows.Count, window.PreviewBody.RowsList.Items.Count);
        Assert.Same(window.PreviewBody.ChangesTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.False(window.NextButton.IsVisible);
        Assert.True(window.BackButton.IsVisible);
        Assert.True(window.ExecuteButton.IsVisible);
        Assert.True(window.ExecuteButton.IsDefault);
        Assert.False(window.NextButton.IsDefault);
        Assert.Same(preview.ExecuteCommand, window.ExecuteButton.Command);
        Assert.Same(preview.Status.CancelCommand, window.ExecuteButton.CancelCommand);
        Assert.False(window.UndoButton.IsVisible);
        Assert.Equal("Close", window.CloseButton.Content);

        window.PreviewBody.PreviewTabs.SelectedItem = window.PreviewBody.PowerShellTab;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Contains("New-ADObject", window.PreviewBody.PowerShellBox.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(Typed, window.PreviewBody.PowerShellBox.Text, StringComparison.Ordinal);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && viewModel.CreatedDn is not null, "the account was created");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        var created = viewModel.CreatedDn!;
        Assert.True(context.Directory.Session.Exists(created));
        Assert.Same(window.PreviewBody.ResultsTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.NotEmpty(window.PreviewBody.ResultsList.Items);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.UndoButton.IsVisible);
        Assert.False(window.BackButton.IsEnabled);
        Assert.Empty(window.PasswordBox.Password);
        Assert.Empty(window.ConfirmPasswordBox.Password);
        Assert.Equal(PageStatusKind.Done, line.Kind);

        ControlHost.Press(window.UndoButton);
        await UiWait.UntilAsync(() => preview.IsRollbackPreview && preview.IsPreviewStep, "the undo plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(window.PreviewBody.ChangesTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.True(window.PreviewBody.RollbackNote.IsVisible);
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && viewModel.CreatedDn is null, "the account was deleted");
        Assert.False(context.Directory.Session.Exists(created));
        context.AssertHealthy();
    });

    [Fact]
    public Task TheGeneratedPassword_IsMaskedUntilShown_AndTypingTakesItsPlace() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var template = await PrepareTemplateAsync(context);
        var window = await OpenAsync(context, template);
        var viewModel = window.ViewModel;
        await EnterNameAsync(window);
        Assert.False(window.GeneratedPanel.IsVisible);
        window.PasswordBox.Password = "wpisane";

        ControlHost.Press(window.GenerateButton);
        await UiWait.UntilAsync(() => window.GeneratedPanel.IsVisible, "the generated password");

        Assert.Empty(window.PasswordBox.Password);
        var shown = window.GeneratedPassword;
        Assert.Equal(Mask, shown.PasswordText.Text);
        shown.RevealButton.IsChecked = true;
        Assert.True(viewModel.IsPasswordRevealed);
        Assert.NotEqual(Mask, shown.PasswordText.Text);
        Assert.True(shown.PasswordText.Text.Length >= 16);

        window.PasswordBox.Password = "x";
        Assert.False(viewModel.HasGeneratedPassword);
        await UiTestSupport.WaitForIdleAsync();
        Assert.False(window.GeneratedPanel.IsVisible);

        // Nothing was created: Esc and the button close without a question.
        var closed = false;
        window.Closed += (_, _) => closed = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => closed, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task TheGeneratedPassword_StaysAtHand_WhileThePlanRuns_AndAfterTheAccountExists() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        await using var context = await CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)));
        var template = await PrepareTemplateAsync(context);
        var window = await OpenAsync(context, template);
        var viewModel = window.ViewModel;
        await EnterNameAsync(window);

        ControlHost.Press(window.GenerateButton);
        await UiWait.UntilAsync(() => window.GeneratedPanel.IsVisible, "the generated password");
        Assert.False(window.PreviewPasswordCard.IsVisible);

        // Neither shown nor copied on the first step: Next and Execute all the same.
        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);
        Assert.True(window.PreviewPasswordCard.IsVisible);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && viewModel.CreatedDn is not null, "the account was created");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        // The account exists and there is no way back to the fields: the password is here, masked.
        Assert.False(window.BackButton.IsEnabled);
        Assert.False(window.DetailsPanel.IsVisible);
        var panel = window.PreviewPassword;
        Assert.True(panel.IsVisible);
        Assert.True(panel.PasswordText.IsVisible);
        Assert.Equal(Mask, panel.PasswordText.Text);
        Assert.True(panel.RevealButton.IsVisible);
        Assert.True(panel.CopyPasswordButton.IsVisible);
        Assert.True(panel.CopyPasswordButton.IsEnabled);

        // Copy goes through the secure clipboard only; Show reveals what was copied.
        ControlHost.Press(panel.CopyPasswordButton);
        await UiWait.UntilAsync(() => clipboard.Secret is not null, "the password on the clipboard");
        Assert.Null(clipboard.Text);
        panel.RevealButton.IsChecked = true;
        Assert.Equal(clipboard.Secret, panel.PasswordText.Text);
        context.AssertHealthy();
    });

    [Fact]
    public Task ATemplateThatCannotBeCopied_IsSaid_AndNothingCanBeChanged() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        await context.ConnectAsync();
        var window = await OpenAsync(context, context.Company.GroupIt);

        Assert.Equal(PageStatusKind.Error, window.PageStatus.Kind);
        Assert.False(window.Fields.IsEnabled);
        Assert.False(window.CopiedTabs.IsEnabled);
        Assert.False(window.NextButton.IsEnabled);
        Assert.True(window.CloseButton.IsEnabled);
        Assert.True(window.MessagesScroll.IsVisible);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheCommand_IsInTheMenus_AndTheNewAccountIsSelectedAfterTheWindow() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var template = await PrepareTemplateAsync(context);
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var shell = main.Shell;
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == template);

        // The context menu of the list and the Action menu say "Copy…" and run the shell's command.
        var list = main.SelectedListView!.ListControl;
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.copyUser");
        Assert.Same(shell.CopyUserCommand, item.Command);
        Assert.Equal("Copy...", item.Header);
        Assert.True(item.IsEnabled);
        menu.IsOpen = false;
        Assert.Contains(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.copyUser");

        var drive = UiWait.DriveModalAsync<CopyUserWindow>(async window =>
        {
            await UiWait.InitializedAsync(window.Initialization);
            await EnterNameAsync(window);
            window.PasswordBox.Password = Typed;
            window.ConfirmPasswordBox.Password = Typed;
            await window.ViewModel.NextCommand.ExecuteAsync(null);
            await window.ViewModel.Preview!.ExecuteCommand.ExecuteAsync(null);
        });
        await shell.CopyUserCommand.ExecuteAsync(null);
        await drive;

        await UiWait.UntilAsync(
            () => shell.SelectedDocument?.SelectedItem?.Name == "Zofia Żak", "the new account is selected in its container");
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static Task<UiTestContext> CreateAsync(string language = "en", Action<IServiceCollection>? configure = null) =>
        UiTestContext.CreateAsync(language, configure, FakeSchema.CreateForCopyUser());

    /// <summary>
    /// Jan Kowalski as a template with a home folder of its own, a shared profile folder and a privileged group, over AD's
    /// primary group rules. Connects the default window.
    /// </summary>
    private static async Task<string> PrepareTemplateAsync(UiTestContext context)
    {
        var company = context.Company;
        var builder = context.Directory;
        var protectedGroup = builder.AddGroup("GG_Admini_Serwerów", company.GroupsOu, attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        builder.AddMembers(protectedGroup, company.JanKowalski);
        builder.Session.SetValues(company.JanKowalski, Attr.HomeDirectory, @"\\fs01\home$\jan.kowalski");
        builder.Session.SetValues(company.JanKowalski, Attr.ProfilePath, @"\\fs01\profiles$\wspolny");
        builder.Session.SetValues(company.JanKowalski, Attr.Manager, company.PawelLewandowski);

        // Marked as copied, but one person's own: listed under "Not copied".
        builder.Session.SetValues(company.JanKowalski, "msRADIUSFramedIPAddress", "167772161");
        builder.Session.PrimaryGroupRules = true;
        await context.ConnectAsync();
        return company.JanKowalski;
    }

    private static async Task<CopyUserWindow> OpenAsync(UiTestContext context, string template)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateCopyUser(template);
        viewModel.ComputeDelay = TimeSpan.Zero;
        var window = (CopyUserWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    private static async Task EnterNameAsync(CopyUserWindow window)
    {
        window.GivenNameBox.Text = "Zofia";
        window.SurnameBox.Text = "Żak";
        await UiWait.UntilAsync(() => window.SamBox.Text == "zofia.zak", "the logon name follows the rules");
    }

    private sealed class RecordingClipboard : IClipboardService
    {
        public string? Text { get; private set; }

        public string? Secret { get; private set; }

        public bool SetText(string text)
        {
            Text = text;
            return true;
        }

        public bool SetSecret(string secret)
        {
            Secret = secret;
            return true;
        }
    }

    private static IEnumerable<MenuItem> AllMenuItems(ItemsControl root)
    {
        foreach (var item in root.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in AllMenuItems(item))
            {
                yield return child;
            }
        }
    }
}
