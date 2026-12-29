using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using AdMng.App.Behaviors;
using AdMng.App.Infrastructure;
using AdMng.App.Pki;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.App.Views.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Pki;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Views;
using AdMng.Testing;
using AdMng.Testing.Pki;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.Pki;

/// <summary>
/// The <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4) over the key-file sample with the fake CA, key-file store
/// and agent store and the real issuers: every page renders in both languages without a binding error, the wizard runs to its
/// results with a masked password and the QR code, <i>Wystaw certyfikat…</i> sends a request file and a new server key through the
/// preview and shows the result, the revocation panel of the CA database, the page list and the window's
/// navigation; the main window's entry points (palette, menus, tree), the tree's PKI node with the mouse and the keys, and the
/// connection window's question before it closes. No test touches a CA, a certificate store or a file of the machine.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class CertificatesWindowUiTests
{
    /// <summary>The kinds with a view (the .sig page has none).</summary>
    private static readonly PkiPageKind[] Pages =
    [
        PkiPageKind.Start, PkiPageKind.Overview, PkiPageKind.Templates, PkiPageKind.SecurityReview, PkiPageKind.Readiness,
        PkiPageKind.InDirectory, PkiPageKind.InFolder, PkiPageKind.CaDatabase, PkiPageKind.Issue, PkiPageKind.Request,
        PkiPageKind.Checks,
    ];

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task EveryPage_Renders_WithoutABindingError(string language) => WpfTestHost.RunAsync(async () =>
    {
        var fakes = new Fakes();
        await using var context = await UiTestContext.CreateAsync(language, fakes.Register);
        var sample = context.Directory.AddKeyFileSample(context.Company);
        fakes.Seed(context, sample);
        await context.ConnectAsync();
        await UseSampleRootAsync(context);
        var window = await ShowAsync(context);
        var viewModel = window.ViewModel;

        foreach (var kind in Pages)
        {
            await viewModel.NavigateAsync(new PkiPageRequest(kind));
            window.UpdateLayout();
            await UiTestSupport.WaitForIdleAsync(rounds: 3);
            Assert.Equal(kind, viewModel.CurrentKind);
            AssertOneVisibleView(window, ViewTypeOf(kind));
            Assert.Equal(
                kind is PkiPageKind.Overview or PkiPageKind.Templates or PkiPageKind.SecurityReview or PkiPageKind.Readiness,
                window.DocumentDescription.IsVisible);
        }

        // What the sample puts into each source is on its page.
        await viewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.Start));
        var start = Assert.Single(UiWait.Descendants<CertificatesStartView>(window));
        Assert.True(start.AuthoritiesList.Items.Count > 0);
        Assert.True(start.AgentsList.Items.Count > 0);
        Assert.True(start.RequestCertificateButton.IsVisible);

        await viewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.InDirectory));
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        var directory = Assert.Single(UiWait.Descendants<CertificatesDirectoryView>(window));
        Assert.True(directory.RowsList.Items.Count > 0);
        Assert.True(directory.TotalsList.Items.Count > 0);

        await viewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.InFolder));
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        var folder = Assert.Single(UiWait.Descendants<CertificatesFolderView>(window));
        Assert.True(folder.RowsList.Items.Count > 0);

        await viewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.Checks));
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        var checks = Assert.Single(UiWait.Descendants<CertificatesChecksView>(window));
        Assert.Equal(Assert.IsType<CertificatesChecksPageViewModel>(viewModel.CurrentPage).Rows.Count, checks.RowsList.Items.Count);

        // A language switch with the lists on screen: their combo boxes write null back while the choices are rebuilt.
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        localizer.SetCulture(CultureInfo.GetCultureInfo(language == "pl" ? "en-US" : "pl-PL"));
        await LayoutAsync(window);
        Assert.Equal(localizer[L.CertificatesWindow.PageKey(PkiPageKind.Checks)], checks.TitleText.Text);
        Assert.NotNull(checks.SeverityBox.SelectedItem);
        Assert.NotNull(directory.StateBox.SelectedItem);
        Assert.NotNull(folder.StateBox.SelectedItem);

        // The request page's choices keep their selection over the switch.
        var request = Assert.Single(UiWait.Descendants<CertificatesRequestView>(window));
        Assert.NotNull(request.AuthorityBox.SelectedItem);
        Assert.NotNull(request.EncryptionBox.SelectedItem);

        context.AssertHealthy();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheCaDatabase_ShowsItsRows_TheirCertificate_AndTheRevocationPanel() => WpfTestHost.RunAsync(async () =>
    {
        var fakes = new Fakes();
        await using var context = await UiTestContext.CreateAsync("pl", fakes.Register);
        var sample = context.Directory.AddKeyFileSample(context.Company);
        fakes.Seed(context, sample);
        await context.ConnectAsync();
        var window = await ShowAsync(context);

        // The issuing CA by its DN: without one the page opens on the first CA of the directory, the root.
        await window.ViewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.CaDatabase) { View = CaView.Issued, CaDn = sample.Pki.IssuingCa });
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        var page = Assert.IsType<CertificatesCaDatabasePageViewModel>(window.ViewModel.CurrentPage);
        var view = Assert.Single(UiWait.Descendants<CertificatesCaDatabaseView>(window));
        Assert.Equal(page.Rows.Count, view.RowsList.Items.Count);
        var row = Assert.Single(page.Rows);
        Assert.False(view.RevocationPanel.IsVisible);
        Assert.Equal(Visibility.Collapsed, view.DetailsPane.Visibility);
        Assert.False(string.IsNullOrEmpty(view.ApproveButton.ToolTip as string), "a disabled action says why");

        // A click of a header sorts the rows read; a third one restores the CA's order.
        var sorted = CollectionViewSource.GetDefaultView(view.RowsList.ItemsSource);
        view.Sort(view.SubmittedColumn);
        Assert.Equal(ListSortDirection.Ascending, Assert.Single(sorted.SortDescriptions).Direction);
        Assert.NotNull(view.SubmittedColumn.HeaderTemplate);
        view.Sort(view.SubmittedColumn);
        Assert.Equal(ListSortDirection.Descending, Assert.Single(sorted.SortDescriptions).Direction);
        view.Sort(view.SubmittedColumn);
        Assert.Empty(sorted.SortDescriptions);
        Assert.Null(view.SubmittedColumn.HeaderTemplate);
        await LayoutAsync(window);

        // A selected row enables the revocation; its panel opens over the rows and nothing is sent to the CA.
        view.RowsList.SelectedItem = row;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(row, page.SelectedRow);
        Assert.True(view.RevokeButton.IsEnabled);
        Assert.True(view.SaveCertificateButton.IsEnabled, "an issued certificate can be saved");
        await page.ShowCertificateCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.DetailsPane.IsVisible);
        Assert.True(view.CertificateDetailLines.Items.Count > 3);

        page.RevokeCommand.Execute(null);
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(view.RevocationPanel.IsVisible);
        Assert.True(view.ReasonBox.Items.Count > 3);
        page.Revocation!.IsEffectiveNow = false;
        await UiTestSupport.WaitForIdleAsync();
        Assert.True(view.EffectiveDatePicker.IsEnabled);
        page.CancelRevocationCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.False(view.RevocationPanel.IsVisible);

        // The pending view: approve and deny are offered for the selected request.
        await window.ViewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.CaDatabase) { View = CaView.Pending });
        await UiWait.UntilAsync(() => !page.IsLoading && page.Rows.Count == 1, "the pending request");
        view.RowsList.SelectedItem = page.Rows[0];
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.ApproveButton.IsEnabled);
        Assert.True(view.DenyButton.IsEnabled);
        Assert.DoesNotContain(fakes.Ca.Calls, c => c.Operation is "Approve" or "Deny" or "Revoke");

        context.AssertHealthy();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheWizard_RunsToItsResults_WithAMaskedPassword_AndTheQrCode() => WpfTestHost.RunAsync(async () =>
    {
        var fakes = new Fakes();
        await using var context = await UiTestContext.CreateAsync("pl", fakes.Register);
        var sample = context.Directory.AddKeyFileSample(context.Company);
        await context.ConnectAsync();
        await UseSampleRootAsync(context);
        var window = await ShowAsync(context);

        // Jan has no earlier certificate: nothing is revoked, so the run asks nothing.
        await window.ViewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.Issue) { People = [sample.Jan] });
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var page = Assert.IsType<CertificatesIssuePageViewModel>(window.ViewModel.CurrentPage);
        var view = Assert.Single(UiWait.Descendants<CertificatesIssueView>(window));
        Assert.Single(view.PeopleStep.PeopleList.Items);
        Assert.Equal(6, view.StepsList.Items.Count);

        await page.NextCommand.ExecuteAsync(null);
        await LayoutAsync(window);
        Assert.True(view.TemplateStep.IsVisible);
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        Assert.NotNull(page.SelectedAuthority);
        await LayoutAsync(window);
        await page.NextCommand.ExecuteAsync(null);
        await LayoutAsync(window);
        Assert.True(view.AgentStep.IsVisible);
        page.SelectedAgent ??= page.Agents.First(a => a.IsUsable);
        await page.NextCommand.ExecuteAsync(null);
        await LayoutAsync(window);
        Assert.True(view.FilesStep.IsVisible);
        Assert.True(view.FilesStep.LayoutList.Items.Count > 0);
        Assert.NotNull(page.PasswordInput);
        await page.NextCommand.ExecuteAsync(null);
        await LayoutAsync(window);
        Assert.Equal(IssueStep.Preview, page.Step);
        Assert.Single(view.PreviewStep.PlanList.Items);
        Assert.True(view.RunButton.IsVisible);
        Assert.True(view.RunButton.IsEnabled);

        await page.RunCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Step == IssueStep.Results && page.Results.Count == 1, "the results");
        await LayoutAsync(window);
        var results = view.ResultsStep;
        Assert.True(results.IsVisible);
        Assert.Single(results.ResultsList.Items);
        var row = page.Results[0];
        Assert.Equal(IssuanceStatus.Issued, row.Status);
        Assert.False(results.SmsPanel.IsVisible);
        Assert.Contains(UiWait.Descendants<TextBlock>(results.ResultsList), t => t.Text == KeyFilePassword.Mask);

        // Show hands the password out; the QR code is drawn from a number typed now, in memory.
        row.ShowPasswordCommand.Execute(null);
        await LayoutAsync(window);
        Assert.NotEqual(KeyFilePassword.Mask, row.PasswordText);
        row.ShowSmsCommand.Execute(null);
        page.SmsNumber = "+48 600 100 200";
        await LayoutAsync(window);
        Assert.True(results.SmsPanel.IsVisible);
        var image = Assert.IsAssignableFrom<BitmapSource>(results.QrImage.Source);
        Assert.True(image.IsFrozen);
        Assert.True(image.PixelWidth > 100);
        page.HideSmsCommand.Execute(null);
        await LayoutAsync(window);
        Assert.False(results.SmsPanel.IsVisible);
        page.ClearPasswordsCommand.Execute(null);

        context.AssertHealthy();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task ThePageList_SkipsTheSigPage_AndTheNavigatorUsesTheOpenWindow() => WpfTestHost.RunAsync(async () =>
    {
        var fakes = new Fakes();
        await using var context = await UiTestContext.CreateAsync("en", fakes.Register);
        context.Directory.AddKeyFileSample(context.Company);
        await context.ConnectAsync();
        var services = context.Services;
        Assert.Same(services.GetRequiredService<DialogService>(), services.GetRequiredService<ICertificateDialogs>());
        Assert.False(services.GetRequiredService<ICertificateDialogs>().ShowInFolder("relative.pfx"));

        var tools = services.GetRequiredService<ToolWindows>();
        var window = Assert.IsType<CertificatesWindow>(tools.ShowCertificates());
        await UiWait.InitializedAsync(window.Initialization);
        Assert.Equal(PkiPageKind.Start, window.ViewModel.CurrentKind);
        await LayoutAsync(window);

        // The connection's identity above the pages; the title names the domain once.
        Assert.Contains(UiWait.Descendants<Border>(window.IdentityHost), b => Equals(b.Tag, "ConnectionHeader"));
        Assert.Equal("Certificates – contoso.test", window.Title);

        // The .sig page has no view: its entry is not shown (when the list still has it), and Ctrl+Tab goes past it.
        if (window.ViewModel.Pages.FirstOrDefault(p => p.Kind == PkiPageKind.SigFromPfx) is { } hidden)
        {
            var container = Assert.IsType<ListBoxItem>(window.PageList.ItemContainerGenerator.ContainerFromItem(hidden));
            Assert.Equal(Visibility.Collapsed, container.Visibility);
        }

        await window.ViewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.Issue));
        window.MovePage(forward: true);
        Assert.Equal(PkiPageKind.Request, window.ViewModel.CurrentKind);
        window.MovePage(forward: true);
        Assert.Equal(PkiPageKind.Checks, window.ViewModel.CurrentKind);
        window.MovePage(forward: false);
        window.MovePage(forward: false);
        Assert.Equal(PkiPageKind.Issue, window.ViewModel.CurrentKind);

        // Asking again for a page activates the window that is open and navigates it.
        var again = tools.ShowCertificates(new PkiPageRequest(PkiPageKind.CaDatabase) { View = CaView.Pending });
        Assert.Same(window, again);
        Assert.Equal(PkiPageKind.CaDatabase, window.ViewModel.CurrentKind);
        await LayoutAsync(window);
        Assert.Single(Application.Current.Windows.OfType<CertificatesWindow>());

        context.AssertHealthy();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheEntryPointsOfTheMainWindow_OpenTheWindowOnTheirPages() => WpfTestHost.RunAsync(async () =>
    {
        var fakes = new Fakes();
        await using var context = await UiTestContext.CreateAsync("pl", fakes.Register);
        var sample = context.Directory.AddKeyFileSample(context.Company);
        await context.ConnectAsync();
        await UseSampleRootAsync(context);
        var main = await ShowMainAsync(context);
        var shell = main.Shell;
        Assert.IsType<PkiNavigator>(context.Services.GetRequiredService<IPkiNavigator>());
        Assert.True(shell.CanOpenCertificatesWindow);

        // The palette's commands open the one window of the connection on their pages.
        Command(shell, PkiPageIds.Window).Execute(null);
        var window = OpenWindow(context);
        await UiWait.InitializedAsync(window.Initialization);
        Assert.Equal(PkiPageKind.Start, window.ViewModel.CurrentKind);
        foreach (var (id, kind) in ((string, PkiPageKind)[])
            [
                (PkiPageIds.InDirectory, PkiPageKind.InDirectory), (PkiPageIds.InFolder, PkiPageKind.InFolder),
                (PkiPageIds.CaDatabase, PkiPageKind.CaDatabase), (PkiPageIds.Checks, PkiPageKind.Checks),
                (PkiPageIds.Readiness, PkiPageKind.Readiness), (PkiPageIds.Issue, PkiPageKind.Issue),
                (PkiPageIds.Request, PkiPageKind.Request),
            ])
        {
            Command(shell, id).Execute(null);
            Assert.Same(window, OpenWindow(context));
            Assert.Equal(kind, window.ViewModel.CurrentKind);
            await LayoutAsync(window);
        }

        Assert.DoesNotContain(shell.Documents, d => d is PkiDocumentBase);

        // "Wystaw certyfikaty…" is in the Action menu, in the list's context menu and in the menu of an OU of the tree.
        Assert.Contains(MenuItems(main.MainMenu), m => CommandMenu.GetId(m) == PkiPageIds.IssueForObjects);
        var list = main.SelectedListView!;
        Assert.Contains(list.ListControl.ContextMenu.Items.OfType<MenuItem>(), m => CommandMenu.GetId(m) == PkiPageIds.IssueForObjects);
        var node = Assert.IsType<ContainerNodeViewModel>(await shell.Tree.ExpandToAsync(sample.Ou));
        var views = context.Services.GetRequiredService<ViewLibrary>();
        var menu = TreeMenu.Create(node, shell, views, context.Services.GetRequiredService<IDialogService>());
        var issue = Assert.Single(menu.OfType<MenuItem>(), m => ReferenceEquals(m.Command, shell.IssueCertificatesCommand));
        issue.Command.Execute(issue.CommandParameter);
        var page = Assert.IsType<CertificatesIssuePageViewModel>(window.ViewModel.CurrentPage);
        await UiWait.UntilAsync(() => page.People.Any(p => p.DistinguishedName == sample.Jan), "the people of the OU");

        // ... and of the selection of the list, which starts the wizard anew with it.
        await shell.NavigateAsync(ListLocation.ForContainer(sample.Ou));
        await UiTestSupport.WaitForIdleAsync();
        list = main.SelectedListView!;
        var document = shell.SelectedDocument!;
        var lucja = document.Items.Single(r => r.Dn == sample.Lucja);
        list.ListControl.SelectedItem = lucja;
        await UiTestSupport.WaitForIdleAsync();
        var command = Command(shell, PkiPageIds.IssueForObjects);
        Assert.True(command.CanExecute(null));
        command.Execute(null);
        await UiWait.UntilAsync(() => page.People.Count == 1 && page.People[0].DistinguishedName == sample.Lucja, "the selected user");
        Assert.Equal(PkiPageKind.Issue, window.ViewModel.CurrentKind);

        context.AssertHealthy();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task ThePkiNode_IsSelectedWithoutOpeningTheWindow_ByARightClickAndTheArrowKeys() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("en");
        context.Directory.AddPublicKeySample(context.Company);
        await context.ConnectAsync();
        var main = await ShowMainAsync(context);
        var shell = main.Shell;
        var node = shell.Tree.PkiNode!;
        var item = Assert.Single(UiWait.Descendants<TreeViewItem>(main), i => ReferenceEquals(i.DataContext, node));

        // A right-click selects the node; "Open" of its menu opens the window.
        item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Right) { RoutedEvent = Mouse.PreviewMouseDownEvent });
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(node, shell.Tree.SelectedNode);
        Assert.Empty(Application.Current.Windows.OfType<CertificatesWindow>());
        var menu = TreeMenu.Create(node, shell, context.Services.GetRequiredService<ViewLibrary>(), context.Services.GetRequiredService<IDialogService>());
        var open = Assert.IsType<MenuItem>(menu[0]);
        Assert.True(open.IsEnabled);
        open.Command.Execute(null);
        var window = OpenWindow(context);
        await UiWait.InitializedAsync(window.Initialization);
        Assert.Equal(PkiPageKind.Overview, window.ViewModel.CurrentKind);
        window.Close();
        await UiWait.UntilAsync(() => !Application.Current.Windows.OfType<CertificatesWindow>().Any(), "the window closed");

        // While an arrow key is down a PKI node is selected without opening the window; Enter opens it.
        RaiseTreeKey(main, Key.Down, Keyboard.PreviewKeyDownEvent);
        Assert.True(shell.Tree.IsBrowsingByKeyboard);
        node.Children[0].IsSelected = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(node.Children[0], shell.Tree.SelectedNode);
        Assert.Empty(Application.Current.Windows.OfType<CertificatesWindow>());
        RaiseTreeKey(main, Key.Down, Keyboard.PreviewKeyUpEvent);
        Assert.False(shell.Tree.IsBrowsingByKeyboard);
        RaiseTreeKey(main, Key.Enter, Keyboard.PreviewKeyDownEvent);
        window = OpenWindow(context);
        await UiWait.InitializedAsync(window.Initialization);
        Assert.Equal(PkiPageKind.Templates, window.ViewModel.CurrentKind);
        Assert.DoesNotContain(shell.Documents, d => d is PkiDocumentBase);

        context.AssertHealthy();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task AClickOnAPkiNode_OpensTheWindow_WhichKeepsTheKeyboard() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync("en");
        context.Directory.AddPublicKeySample(context.Company);
        await context.ConnectAsync();
        var main = await ShowMainAsync(context);
        var shell = main.Shell;
        var node = shell.Tree.PkiNode!;
        var item = Assert.Single(UiWait.Descendants<TreeViewItem>(main), i => ReferenceEquals(i.DataContext, node));

        // The first click selects the node and opens the window; a click on the node that is selected then brings the window
        // back. Both times the tree takes neither the keyboard nor the selection back.
        for (var round = 0; round < 2; round++)
        {
            main.Activate();
            await UiWait.UntilAsync(() => main.IsActive, "the main window to be active");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            ClickTreeItem(item);
            await UiWait.UntilAsync(() => Application.Current.Windows.OfType<CertificatesWindow>().Any(w => w.IsActive), "the window with the keyboard");
            await UiTestSupport.WaitForIdleAsync(rounds: 3);
            var window = OpenWindow(context);
            Assert.True(window.IsActive);
            Assert.False(main.NavigationTree.IsKeyboardFocusWithin);
            Assert.Same(node, shell.Tree.SelectedNode);
            Assert.Equal(PkiPageKind.Overview, window.ViewModel.CurrentKind);
        }

        context.AssertHealthy();
        OpenWindow(context).Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheConnectionWindow_AsksBeforeItCloses_WhileAGeneratedPasswordWasNotHandedOut() => WpfTestHost.RunAsync(async () =>
    {
        var dialogs = new ScriptedDialogService();
        await using var context = await UiTestContext.CreateAsync("en", services => services.Replace(ServiceDescriptor.Scoped<IDialogService>(_ => dialogs)));
        await context.ConnectAsync();
        var main = await ShowMainAsync(context);
        var session = context.Services.GetRequiredService<IIssuanceSession>();
        var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength);
        Assert.NotNull(session.Hold(password, Path.Combine(KeyFileSamples.Root, "lzolc", "lzolc.sig")));
        Assert.True(session.NeedsCloseConfirmation);

        // "No" keeps the window open with everything.
        dialogs.ConfirmAnswer = false;
        Assert.False(await main.TryCloseAsync());
        Assert.True(main.IsVisible);
        Assert.False(password.IsCleared);
        Assert.Single(dialogs.Confirmations);

        // "Yes" closes it and drops the password.
        dialogs.ConfirmAnswer = true;
        Assert.True(await main.TryCloseAsync());
        Assert.True(password.IsCleared);
        Assert.False(session.NeedsCloseConfirmation);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheConnectionWindow_AsksBeforeItCloses_WhileAServerPfxWasNotWritten() => WpfTestHost.RunAsync(async () =>
    {
        const string password = "Kontoso!Serwer#2026";
        var fakes = new Fakes();
        var dialogs = new ScriptedDialogService();
        await using var context = await UiTestContext.CreateAsync("en", services =>
        {
            fakes.Register(services);
            services.Replace(ServiceDescriptor.Scoped<ICertificateDialogs>(_ => new RunningDialogs()));
            services.Replace(ServiceDescriptor.Scoped<IDialogService>(_ => dialogs));
        });
        var (window, page, view) = await ShowRequestPageAsync(context);
        var main = await ShowMainAsync(context);
        window.Owner = main; // as the window service shows it
        var pfx = Path.Combine(KeyFileSamples.Root, "www.pfx");
        fakes.Files.AddFolder(KeyFileSamples.Root);
        fakes.Files.FailChange = operation =>
            operation.StartsWith("Move ", StringComparison.Ordinal) && operation.EndsWith(" -> " + pfx, StringComparison.Ordinal)
                ? KeyFileErrorKind.Locked
                : null;

        view.ServerRadio.IsChecked = true;
        await LayoutAsync(window);
        view.NameInputBox.Text = "www.contoso.test";
        page.AddNameCommand.Execute(null);
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == CertificateRequestTemplates.Server);
        view.FirstPasswordBox.Password = password;
        view.RepeatPasswordBox.Password = password;
        view.PfxPathBox.Text = pfx;
        await LayoutAsync(window);
        await page.PreviewCommand.ExecuteAsync(null);
        Assert.True(page.HasUnwrittenPfx);

        // "No" keeps both windows and the key.
        dialogs.ConfirmAnswer = false;
        Assert.False(await main.TryCloseAsync());
        Assert.True(main.IsVisible);
        Assert.True(window.IsVisible);
        Assert.True(page.HasUnwrittenPfx);
        Assert.Single(dialogs.Confirmations);

        // "Yes" closes them.
        dialogs.ConfirmAnswer = true;
        Assert.True(await main.TryCloseAsync());
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task TheQrConverter_DrawsATextInMemory_AndNothingElse() => WpfTestHost.RunAsync(() =>
    {
        var converter = new QrCodeImageConverter();
        var image = Assert.IsAssignableFrom<BitmapSource>(converter.Convert("SMSTO:+48600100200:test", typeof(object), null, CultureInfo.InvariantCulture));
        Assert.True(image.IsFrozen);
        Assert.Equal(image.PixelWidth, image.PixelHeight);
        Assert.Equal(0, image.PixelWidth % QrCodeImageConverter.ModulePixels);
        Assert.Null(converter.Convert(null, typeof(object), null, CultureInfo.InvariantCulture));
        Assert.Null(converter.Convert(string.Empty, typeof(object), null, CultureInfo.InvariantCulture));
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheRequestPage_SendsARequestFile_AndOffersToSaveItsCertificate() => WpfTestHost.RunAsync(async () =>
    {
        var fakes = new Fakes();
        var dialogs = new RunningDialogs();
        await using var context = await UiTestContext.CreateAsync("pl", services =>
        {
            fakes.Register(services);
            services.Replace(ServiceDescriptor.Scoped<ICertificateDialogs>(_ => dialogs));
        });
        var (window, page, view) = await ShowRequestPageAsync(context);
        var path = Path.Combine(KeyFileSamples.Root, "www.req");
        fakes.Files.AddFile(path, RequestSamples.Web("www.contoso.test", "intranet.contoso.test"));
        Assert.True(view.FileSection.IsVisible);
        Assert.False(view.ServerSection.IsVisible);
        Assert.False(view.PfxSection.IsVisible);
        Assert.False(view.ResultPanel.IsVisible);
        Assert.False(view.PreviewButton.IsEnabled);
        Assert.NotEmpty(view.PreviewReasonText.Text);
        Assert.Equal(page.PreviewDisabledReason, view.PreviewButton.ToolTip);

        view.RequestFileBox.Text = path;
        await page.ReadRequestCommand.ExecuteAsync(null);
        await LayoutAsync(window);
        Assert.True(view.RequestList.Items.Count >= 3);
        Assert.False(view.RefusalNote.IsVisible);
        Assert.Equal(page.Templates.Count, view.TemplatesList.Items.Count);

        // A template that cannot take the request is listed, disabled, with its reasons.
        var blocked = page.Templates.First(t => !t.IsSelectable);
        view.TemplatesList.ScrollIntoView(blocked);
        await LayoutAsync(window);
        var item = Assert.IsType<ListBoxItem>(view.TemplatesList.ItemContainerGenerator.ContainerFromItem(blocked));
        Assert.False(item.IsEnabled);
        Assert.Contains(UiWait.Descendants<TextBlock>(item), t => t.IsVisible && t.Text == blocked.BlockerText);

        page.SelectedTemplate = page.Templates.Single(t => t.Cn == CertificateRequestTemplates.Server);
        await LayoutAsync(window);
        Assert.True(view.RequirementsList.HasItems);
        Assert.True(view.PreviewButton.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.PreviewReasonText.Visibility);

        await page.PreviewCommand.ExecuteAsync(null);
        await LayoutAsync(window);
        Assert.False(Assert.Single(dialogs.ExecuteByEnter), "Enter never sends the request");
        Assert.True(view.ResultPanel.IsVisible);
        Assert.Equal(page.Result!.StatusText, view.ResultStatusText.Text);
        Assert.True(view.SaveCertificateButton.IsVisible);
        Assert.False(view.SavePfxAgainButton.IsVisible);
        Assert.True(view.OpenInCaButton.IsVisible);
        Assert.False(view.ShowFolderButton.IsVisible);

        // Another kind, and a new request: the form and the result are empty again.
        page.NewRequestCommand.Execute(null);
        await LayoutAsync(window);
        Assert.False(view.ResultPanel.IsVisible);
        Assert.Empty(view.RequestFileBox.Text);
        Assert.Empty(view.RequestList.Items);

        context.AssertHealthy();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheRequestPage_MakesAServerKey_WritesThePfx_AndClearsThePasswordBoxes() => WpfTestHost.RunAsync(async () =>
    {
        const string password = "Kontoso!Serwer#2026";
        var fakes = new Fakes();
        var dialogs = new RunningDialogs();
        await using var context = await UiTestContext.CreateAsync("en", services =>
        {
            fakes.Register(services);
            services.Replace(ServiceDescriptor.Scoped<ICertificateDialogs>(_ => dialogs));
        });
        var (window, page, view) = await ShowRequestPageAsync(context);
        fakes.Files.AddFolder(KeyFileSamples.Root);

        view.ServerRadio.IsChecked = true;
        await LayoutAsync(window);
        Assert.True(page.IsServerKey);
        Assert.True(view.ServerSection.IsVisible);
        Assert.True(view.PfxSection.IsVisible);
        Assert.False(view.FileSection.IsVisible);

        view.NameInputBox.Text = "www.contoso.test 10.0.0.5 www..contoso";
        page.AddNameCommand.Execute(null);
        await LayoutAsync(window);
        Assert.Equal(3, view.NamesList.Items.Count);
        Assert.Contains(UiWait.Descendants<TextBlock>(view.NamesList), t => t.IsVisible && t.Text == page.Names[2].ProblemText);
        page.RemoveNameCommand.Execute(page.Names[2]);
        view.CountryBox.Text = "PL";
        view.OrganizationBox.Text = "Contoso";
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == CertificateRequestTemplates.Server);
        view.FirstPasswordBox.Password = password;
        view.RepeatPasswordBox.Password = password;
        view.PfxPathBox.Text = Path.Combine(KeyFileSamples.Root, "www.pfx");
        await LayoutAsync(window);
        Assert.Equal(2, view.NamesList.Items.Count);
        Assert.True(view.PreviewButton.IsEnabled, page.PreviewDisabledReason);

        await page.PreviewCommand.ExecuteAsync(null);
        await LayoutAsync(window);
        Assert.Contains(fakes.Files.Files, f => f.EndsWith("www.pfx", StringComparison.OrdinalIgnoreCase));
        Assert.True(view.ResultPanel.IsVisible);
        Assert.True(view.ShowFolderButton.IsVisible);
        Assert.Empty(view.FirstPasswordBox.Password);
        Assert.Empty(view.RepeatPasswordBox.Password);
        Assert.DoesNotContain(UiWait.Descendants<TextBlock>(window), t => t.Text.Contains(password, StringComparison.Ordinal));

        context.AssertHealthy();
        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    private static Type ViewTypeOf(PkiPageKind kind) => kind switch
    {
        PkiPageKind.Start => typeof(CertificatesStartView),
        PkiPageKind.Overview => typeof(PkiOverviewView),
        PkiPageKind.Templates => typeof(PkiTemplatesView),
        PkiPageKind.SecurityReview => typeof(PkiSecurityReviewView),
        PkiPageKind.Readiness => typeof(PkiReadinessView),
        PkiPageKind.InDirectory => typeof(CertificatesDirectoryView),
        PkiPageKind.InFolder => typeof(CertificatesFolderView),
        PkiPageKind.CaDatabase => typeof(CertificatesCaDatabaseView),
        PkiPageKind.Issue => typeof(CertificatesIssueView),
        PkiPageKind.Request => typeof(CertificatesRequestView),
        PkiPageKind.Checks => typeof(CertificatesChecksView),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>The page shown has one view of <paramref name="type"/>, visible.</summary>
    private static void AssertOneVisibleView(CertificatesWindow window, Type type)
    {
        var views = UiWait.Descendants<UserControl>(window).Where(v => v.GetType() == type && v.IsVisible).ToList();
        Assert.True(views.Count == 1, $"{views.Count} visible views of {type.Name}");
    }

    private static async Task<MainWindow> ShowMainAsync(UiTestContext context)
    {
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        return main;
    }

    private static ICommand Command(ShellViewModel shell, string id) => shell.CommandDescriptors.Single(d => d.Id == id).Command;

    private static CertificatesWindow OpenWindow(UiTestContext context) =>
        Assert.IsType<CertificatesWindow>(context.Services.GetRequiredService<IWindowService>().FindOpen(ToolWindows.CertificatesKey));

    private static IEnumerable<MenuItem> MenuItems(ItemsControl menu) =>
        menu.Items.OfType<MenuItem>().SelectMany(item => MenuItems(item).Prepend(item));

    /// <summary>
    /// A left click on a tree node as the input manager raises it: the preview, then the button down with the same arguments,
    /// which the items of the tree and the tree itself react to.
    /// </summary>
    private static void ClickTreeItem(TreeViewItem item)
    {
        var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
        item.RaiseEvent(args);
        args.RoutedEvent = Mouse.MouseDownEvent;
        item.RaiseEvent(args);
    }

    /// <summary>A key event of the navigation tree's own preview handlers (no input manager: nothing else reacts to it).</summary>
    private static void RaiseTreeKey(MainWindow main, Key key, RoutedEvent routedEvent) =>
        main.NavigationTree.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main)!, 0, key) { RoutedEvent = routedEvent });

    private static async Task LayoutAsync(Window window)
    {
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
    }

    private static Task UseSampleRootAsync(UiTestContext context) =>
        context.Services.GetRequiredService<ISettingsStore>().UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root);

    /// <summary>A window of the connection, shown off-screen on <i>Start</i>.</summary>
    private static async Task<CertificatesWindow> ShowAsync(UiTestContext context)
    {
        var viewModel = context.Services.GetRequiredService<CertificatesServices>().CreateWindow();
        var window = Assert.IsType<CertificatesWindow>(context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel));
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await LayoutAsync(window);
        return window;
    }

    /// <summary>The window on <i>Wystaw certyfikat…</i> of a connected session with the server templates of the samples.</summary>
    private static async Task<(CertificatesWindow Window, CertificatesRequestPageViewModel Page, CertificatesRequestView View)> ShowRequestPageAsync(
        UiTestContext context)
    {
        var sample = context.Directory.AddKeyFileSample(context.Company);
        context.Directory.AddCertificateRequestSample(context.Company, sample.Pki);
        await context.ConnectAsync();
        var window = await ShowAsync(context);
        await window.ViewModel.NavigateAsync(new PkiPageRequest(PkiPageKind.Request));
        await LayoutAsync(window);
        var page = Assert.IsType<CertificatesRequestPageViewModel>(window.ViewModel.CurrentPage);
        return (window, page, Assert.Single(UiWait.Descendants<CertificatesRequestView>(window)));
    }

    /// <summary>The window's dialogs for a run: a plan preview is executed at once, the pickers are cancelled.</summary>
    private sealed class RunningDialogs : ICertificateDialogs
    {
        /// <summary>Whether Enter would have run each preview shown.</summary>
        public List<bool> ExecuteByEnter { get; } = [];

        public Task<string?> PickFolderAsync(string title, string? initialFolder) => Task.FromResult<string?>(null);

        public Task<string?> PickPfxAsync(string title, string? initialFolder) => Task.FromResult<string?>(null);

        public bool ShowInFolder(string filePath) => false;

        public async Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview)
        {
            ExecuteByEnter.Add(preview.IsExecuteDefault);
            await preview.ExecuteCommand.ExecuteAsync(null);
            return preview.ChangedDirectory;
        }
    }

    /// <summary>The fake CA, key-file store and agent store of one test, on a clock at the sample's time that runs on.</summary>
    private sealed class Fakes
    {
        private readonly SampleClock _clock = new();

        public Fakes()
        {
            Ca = new FakeCertificateAuthority(_clock);
            Ca.Add(KeyFileSamples.IssuingCa, PkiSamples.IssuingCa);
            Files = new FakeKeyFileStore(_clock);
        }

        public FakeCertificateAuthority Ca { get; }

        public FakeKeyFileStore Files { get; }

        public void Register(IServiceCollection services)
        {
            var writer = new KeyFileWriter(Files);
            var agents = new FakeEnrollmentAgentStore();
            services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_clock));
            services.Replace(ServiceDescriptor.Singleton<ICertificateAuthorityClient>(Ca));
            services.Replace(ServiceDescriptor.Singleton<IKeyFileStore>(Files));
            services.Replace(ServiceDescriptor.Singleton<IKeyFileWriter>(writer));
            services.Replace(ServiceDescriptor.Singleton<IEnrollmentAgentStore>(agents));
            services.Replace(ServiceDescriptor.Singleton<ICertificateIssuer>(new CertificateIssuer(agents, writer, _clock)));
        }

        /// <summary>
        /// Łucja's signing certificate in her <c>userCertificate</c>, in her folder and on the CA (issued), and a pending request of
        /// Jan.
        /// </summary>
        public void Seed(UiTestContext context, KeyFileSample sample)
        {
            var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6C01);
            using (key)
            using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
            {
                context.Directory.Session.SetValues(sample.Lucja, "userCertificate", certificate);
                var layout = KeyFileNames.Layout(KeyFileSamples.Lucja);
                var sig = Path.Combine(KeyFileSamples.Root, layout.FolderName, layout.SigFileName);
                Files.AddFile(sig, SigContainer.Write(certificate, key.Pkcs8, password, forcePasswordChange: false));
                Files.AddFile(Path.ChangeExtension(sig, KeyFileNames.PfxExtension), [1]);
            }

            var state = Ca[KeyFileSamples.IssuingCa];
            state.AddIssued(certificate, KeyFileSamples.Lucja.RequesterName, KeyFileTemplates.Signing, PkiSamples.Now.AddDays(-30));
            state.AddPending([1, 2, 3], KeyFileSamples.Jan.RequesterName, KeyFileTemplates.Signing, PkiSamples.Now.AddDays(-2));
        }
    }

    /// <summary>The sample's time, running on, so that the sample certificates are valid whenever the tests run.</summary>
    private sealed class SampleClock : TimeProvider
    {
        private readonly long _start = Stopwatch.GetTimestamp();

        public override DateTimeOffset GetUtcNow() => PkiSamples.Now + Stopwatch.GetElapsedTime(_start);
    }
}
