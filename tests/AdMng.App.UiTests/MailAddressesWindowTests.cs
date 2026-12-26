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
using AdMng.Presentation.MailAddresses;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// "Mail addresses" (docs/dev/p3-mail-addresses.md 9) through the real window over the fake directory: the recipients and
/// the fields of each action, the change plan executed and undone in the window, a source without recipients and the entry
/// points. The binding-error listener of the host is part of every assertion; the logic is covered by the view model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class MailAddressesWindowTests
{
    private const string JanPrimary = "jan.kowalski@contoso.test";

    [Fact]
    public Task TheWindow_ShowsTheRecipients_TheirAddresses_AndTheFieldsOfTheAction() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync("pl");
        var window = await OpenAsync(context, MailAddressesStart.ForContainer(context.Company.ItOu));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // One status line over the status of the window; the Details step is shown and the preview is not.
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Same(viewModel.Status.CloseCommand, line.CloseCommand);
        Assert.Equal("Adresy e-mail – contoso.test", window.Title);
        Assert.True(window.DetailsPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);
        Assert.Same(viewModel.NextCommand, window.NextButton.Command);
        Assert.Same(viewModel.Status.CancelCommand, window.NextButton.CancelCommand);
        Assert.True(window.NextButton.IsDefault);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.BackButton.IsVisible);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.CloseButton.IsCancel);
        Assert.Equal("Anuluj", window.CloseButton.Content);
        Assert.False(window.ReadingRing.IsVisible);
        Assert.False(window.NoRecipients.IsVisible);

        // The recipients with their addresses, each with a box that leaves it out of the plan.
        Assert.Equal(2, viewModel.Rows.Count);
        Assert.Equal(viewModel.Rows.Count, window.RecipientsList.Items.Count);
        var boxes = UiWait.Descendants<CheckBox>(window.RecipientsList).ToList();
        Assert.Equal(viewModel.Rows.Count, boxes.Count);
        Assert.All(boxes, box => Assert.True(box.IsChecked));
        Assert.All(boxes, box => Assert.True(box.IsEnabled));
        Assert.Contains(UiWait.Descendants<TextBlock>(window.RecipientsList), t => t.Text == JanPrimary);
        boxes[0].IsChecked = false;
        Assert.False(viewModel.Rows[0].IsIncluded);
        Assert.Equal(1, viewModel.IncludedCount);
        await UiWait.UntilAsync(() => line.Status?.Message.Contains("Odznaczone: 1.", StringComparison.Ordinal) == true, "the totals follow");

        // The fields follow the action.
        Assert.Equal(viewModel.Actions.Count, window.ActionBox.Items.Count);
        Assert.Equal(MailAction.AddAlias, window.ActionBox.SelectedValue);
        Assert.True(window.DomainPanel.IsVisible);
        Assert.True(window.LocalPartPanel.IsVisible);
        Assert.False(window.KeepOldBox.IsVisible);
        Assert.Contains("{givenName|nodiacritics|lower}", window.LocalPartHint.Text, StringComparison.Ordinal);
        window.ActionBox.SelectedValue = MailAction.SetPrimary;
        Assert.Equal(MailAction.SetPrimary, viewModel.Action);
        Assert.True(window.KeepOldBox.IsVisible);
        Assert.True(window.KeepOldBox.IsChecked);
        window.ActionBox.SelectedValue = MailAction.RemoveDomain;
        Assert.True(window.DomainPanel.IsVisible);
        Assert.False(window.LocalPartPanel.IsVisible);
        Assert.False(window.KeepOldBox.IsVisible);
        window.ActionBox.SelectedValue = MailAction.AlignMail;
        Assert.False(window.DomainPanel.IsVisible);
        Assert.True(window.ExchangeNote.IsVisible);
        Assert.False(window.ScopeNote.IsVisible);
        window.ActionBox.SelectedValue = MailAction.AddAlias;
        Assert.True(window.ScopeNote.IsVisible);

        // Next without a domain says what is missing, in a note.
        Assert.False(window.ErrorNote.IsVisible);
        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => window.ErrorNote.IsVisible, "the missing domain is said");
        Assert.Equal("Wpisz lub wybierz domenę.", window.ErrorText.Text);
        Assert.True(viewModel.IsDetailsStep);

        // A typed domain goes to the view model; a picked one is the domain, not the text of the list.
        window.DomainBox.Text = "nowa.example";
        Assert.Equal("nowa.example", viewModel.Domain);
        Assert.False(window.ErrorNote.IsVisible);
        Assert.Equal(viewModel.DomainChoices.Count, window.DomainBox.Items.Count);
        window.DomainBox.SelectedItem = viewModel.DomainChoices[0];
        Assert.Equal(viewModel.DomainChoices[0].Domain, window.DomainBox.Text);
        Assert.Equal(viewModel.DomainChoices[0].Domain, viewModel.Domain);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task Next_ShowsThePlanInTheWindow_ExecuteWritesIt_UndoPutsItBack() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var window = await OpenAsync(context, MailAddressesStart.ForContainer(context.Company.ItOu));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;
        var jan = context.Company.JanKowalski;
        var before = context.Directory.Session.GetValues(jan, Attr.ProxyAddresses).ToArray();
        window.DomainBox.Text = "contoso.example";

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
        Assert.Equal(preview.Notes.Count, window.PreviewBody.NotesList.Items.Count);
        Assert.False(window.NextButton.IsVisible);
        Assert.True(window.BackButton.IsVisible);
        Assert.True(window.ExecuteButton.IsVisible);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.NextButton.IsDefault);
        Assert.Same(preview.ExecuteCommand, window.ExecuteButton.Command);
        Assert.Same(preview.Status.CancelCommand, window.ExecuteButton.CancelCommand);
        Assert.False(window.UndoButton.IsVisible);
        Assert.Equal("Close", window.CloseButton.Content);

        // Back keeps the fields and the recipients; Next plans again.
        ControlHost.Press(window.BackButton);
        await UiWait.UntilAsync(() => viewModel.IsDetailsStep && window.DetailsPanel.IsVisible, "the fields again");
        Assert.Equal("contoso.example", window.DomainBox.Text);
        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan again");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        window.PreviewBody.PreviewTabs.SelectedItem = window.PreviewBody.PowerShellTab;
        await UiTestSupport.WaitForIdleAsync();
        Assert.Contains("proxyAddresses", window.PreviewBody.PowerShellBox.Text, StringComparison.OrdinalIgnoreCase);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep, "the aliases were added");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Contains("smtp:jan.kowalski@contoso.example", context.Directory.Session.GetValues(jan, Attr.ProxyAddresses));
        Assert.Same(window.PreviewBody.ResultsTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.NotEmpty(window.PreviewBody.ResultsList.Items);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.UndoButton.IsVisible);
        Assert.False(window.BackButton.IsEnabled);
        Assert.Equal(PageStatusKind.Done, line.Kind);

        ControlHost.Press(window.UndoButton);
        await UiWait.UntilAsync(() => preview.IsRollbackPreview && preview.IsPreviewStep, "the undo plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.PreviewBody.RollbackNote.IsVisible);
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && window.BackButton.IsEnabled, "the aliases were removed again");
        Assert.Equal(before, context.Directory.Session.GetValues(jan, Attr.ProxyAddresses).ToArray());

        var closed = false;
        window.Closed += (_, _) => closed = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => closed, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task ASourceWithoutRecipients_IsSaid_AndNothingCanBePlanned() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var window = await OpenAsync(context, MailAddressesStart.ForContainer(context.Company.ComputersOu));

        Assert.Empty(window.ViewModel.Rows);
        Assert.True(window.NoRecipients.IsVisible);
        Assert.Equal("There are no users, groups or contacts here.", window.NoRecipients.Message);
        Assert.False(window.NextButton.IsEnabled);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheCommands_AreInTheMenusAndTheTree_AndOpenTheWindowOverTheChoice() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var shell = main.Shell;
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == context.Company.JanKowalski);

        // The context menu of the list and the Action menu have both commands; for a user only the first can run.
        var list = main.SelectedListView!.ListControl;
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.mailAddresses");
        var members = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.memberMailAddresses");
        Assert.Same(shell.ShowMailAddressesCommand, item.Command);
        Assert.Same(shell.ShowMemberMailAddressesCommand, members.Command);
        Assert.Equal("E-mail addresses...", item.Header);
        Assert.Equal("E-mail addresses of members...", members.Header);
        Assert.True(item.IsEnabled);
        Assert.False(members.IsEnabled);
        menu.IsOpen = false;
        Assert.Contains(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.mailAddresses");
        Assert.Contains(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.memberMailAddresses");

        // The tree: a container of the tree is its own source.
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var dialogs = context.Services.GetRequiredService<IDialogService>();
        var tree = TreeMenu.Create(shell.Tree.DomainNode!, shell, views, dialogs).OfType<MenuItem>()
            .Single(i => ReferenceEquals(i.Command, shell.ShowMailAddressesCommand));
        Assert.Equal(shell.Tree.DomainNode!.Dn, tree.CommandParameter);
        Assert.True(tree.Command.CanExecute(tree.CommandParameter));

        var opened = false;
        var drive = UiWait.DriveModalAsync<MailAddressesWindow>(async window =>
        {
            opened = true;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Equal(["Jan Kowalski"], window.ViewModel.Rows.Select(r => r.Name));
            window.Close();
        });
        await shell.ShowMailAddressesCommand.ExecuteAsync(null);
        await drive;
        Assert.True(opened);
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>
    /// The sample company over the schema with the mail attributes, a forest of one domain, and Jan Kowalski and Łukasz
    /// Wiśniewski of OU IT with addresses. Connects the default window.
    /// </summary>
    private static async Task<UiTestContext> CreateAsync(string language = "en")
    {
        var context = await UiTestContext.CreateAsync(language, schema: FakeSchema.CreateForMail());
        var builder = context.Directory;
        var configuration = builder.Session.Info.ConfigurationNamingContext;
        builder.AddContainer("Configuration", builder.DomainDn);
        builder.AddContainer("Partitions", configuration, new Dictionary<string, object?> { ["uPNSuffixes"] = new[] { "firma.example" } });
        builder.Session.Seed($"CN=CONTOSO,CN=Partitions,{configuration}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "crossRef" },
            ["systemFlags"] = 3,
            ["dnsRoot"] = "contoso.test",
            ["nCName"] = builder.DomainDn,
        });
        SetMail(builder, context.Company.JanKowalski, JanPrimary, "SMTP:" + JanPrimary, "smtp:jkowalski@contoso.test");
        SetMail(builder, context.Company.LukaszWisniewski, "lukasz.wisniewski@contoso.test", "SMTP:lukasz.wisniewski@contoso.test");
        await context.ConnectAsync();
        return context;
    }

    private static void SetMail(FakeDirectoryBuilder builder, string dn, string mail, params string[] proxy)
    {
        builder.Session.SetValues(dn, Attr.Mail, mail);
        builder.Session.SetValues(dn, Attr.ProxyAddresses, proxy);
    }

    private static async Task<MailAddressesWindow> OpenAsync(UiTestContext context, MailAddressesStart start)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateMailAddresses(start);
        var window = (MailAddressesWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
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
