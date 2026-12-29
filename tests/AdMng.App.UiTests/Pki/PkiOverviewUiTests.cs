using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Pki;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Pki.Tls;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Settings;
using AdMng.Testing;
using AdMng.Testing.Pki;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.Pki;

/// <summary>
/// AD CS (P1, docs/dev/p-certificate-services.md 2.10) over the PKI sample: the tree node and the menus of the main window and, as
/// pages of the <i>Certyfikaty</i> window (P2a, 3.4), <i>Usługi kluczy publicznych</i> with every tab (the LDAPS tab through the
/// host's fake probe), <i>Szablony certyfikatów</i> with the details and the compare pane, and the <i>Certyfikaty</i> section of the
/// settings – without a binding error.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class PkiOverviewUiTests
{
    [Fact]
    public Task TheNode_TheMenus_AndEveryOverviewTab_Render() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        context.Directory.AddPublicKeySample(context.Company);
        var probe = Assert.IsType<FakeDomainControllerTlsProbe>(context.Services.GetRequiredService<IDomainControllerTlsProbe>());
        probe.Set(PkiSamples.DcHost, 636, TlsProbeOutcome.Ok, PkiSamples.DcLdapsDer(), PkiSamples.IssuingCaDer);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        // Narzędzia → Usługi certyfikatów (AD CS) and Widok → Usługi kluczy publicznych w drzewie.
        Assert.Equal(["pki.overview", "pki.templates", "pki.security", "pki.readiness"], main.PkiMenu.Items.OfType<MenuItem>().Select(CommandMenu.GetId));
        Assert.Equal("view.pkiNodes", CommandMenu.GetId(main.PkiNodesMenuItem));
        Assert.True(main.PkiNodesMenuItem.IsChecked);
        Assert.Same(shell.OpenPkiOverviewCommand, main.PkiMenu.Items.OfType<MenuItem>().First().Command);

        // The node under the domain, rendered by its own template.
        var node = Assert.IsType<PublicKeyServicesNodeViewModel>(shell.Tree.PkiNode);
        Assert.Contains(UiWait.Descendants<TreeViewItem>(main), i => ReferenceEquals(i.DataContext, node));
        node.IsSelected = true;
        var window = PkiSecurityUiSupport.Window(context);
        var document = Assert.IsType<PkiOverviewDocumentViewModel>(window.ViewModel.CurrentPage);
        Assert.DoesNotContain(shell.Documents, d => d is PkiDocumentBase);
        await UiWait.UntilAsync(() => !document.IsLoading && document.Snapshot is not null, "the PKI overview");
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        var view = Assert.Single(UiWait.Descendants<PkiOverviewView>(window));
        Assert.Equal("Usługi kluczy publicznych", view.TitleText.Text);
        Assert.Equal(2, view.AuthoritiesList.Items.Count);
        Assert.StartsWith(document.SummaryText, view.PageStatus.Message, StringComparison.Ordinal);
        Assert.True(view.OpenComputerButton.IsEnabled);
        Assert.NotEmpty(view.PublishedTemplatesList.Items.Cast<object>());

        foreach (var tab in Enum.GetValues<PkiOverviewTab>())
        {
            document.SelectedTab = tab;
            window.UpdateLayout();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.Equal((int)tab, view.OverviewTabs.SelectedIndex);
        }

        // The LDAPS tab probed on its first activation (the host's fake), the KDC column from the DC object.
        await UiWait.UntilAsync(() => document.HasLdapsRows && !document.IsProbingLdaps, "the DC LDAPS checks");
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.NotEmpty(probe.Calls);
        Assert.True(view.LdapsList.Items.Count >= 1);
        Assert.True(view.ProbeLdapsButton.IsEnabled);

        // The health tab: the rows, then the HTTP check on the button only.
        document.SelectedTab = PkiOverviewTab.Health;
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.HealthList.Items.Count > 0);
        var http = Assert.IsType<FakePkiHealthProbe>(context.Services.GetRequiredService<IPkiHealthProbe>());
        Assert.Empty(http.Calls);
        await document.CheckHttpCommand.ExecuteAsync(null);
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Single(http.Calls);
        Assert.True(view.HttpResultsExpander.IsVisible);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheTemplates_ShowTheFlagsTheRightsAndTheComparePane() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        context.Directory.AddPublicKeySample(context.Company);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        var document = Assert.IsType<PkiTemplatesDocumentViewModel>(
            PkiSecurityUiSupport.Open(context, new PkiDocumentRequest(PkiDocumentKind.Templates) { TemplateCn = PublicKeyTemplates.Esc1 }));
        var window = PkiSecurityUiSupport.Window(context);
        await UiWait.UntilAsync(() => !document.IsLoading && document.IsExpanded, "the templates and their account counts");
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        var view = Assert.Single(UiWait.Descendants<PkiTemplatesView>(window));
        Assert.Equal("Szablony certyfikatów", view.TitleText.Text);
        Assert.Equal(PublicKeyTemplates.All.Count, view.TemplatesList.Items.Count);
        Assert.Equal(PublicKeyTemplates.Esc1, document.SelectedRow?.Cn);
        Assert.Equal(4, view.FlagGroupsList.Items.Count);
        Assert.True(view.EnrollTrusteesList.Items.Count > 0);
        Assert.True(view.ExportCsvButton.IsEnabled);
        Assert.False(view.ComparePane.IsVisible);

        // Two selected rows compare with each other.
        view.TemplatesList.SelectedItems.Clear();
        view.TemplatesList.SelectedItems.Add(document.Rows.Single(r => r.Cn == PublicKeyTemplates.Esc1));
        view.TemplatesList.SelectedItems.Add(document.Rows.Single(r => r.Cn == PublicKeyTemplates.Esc1Safe));
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, document.SelectedRows.Count);
        view.CompareButton.Command.Execute(null);
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.ComparePane.IsVisible);
        Assert.True(view.CompareList.Items.Count > 0);

        // The search box filters (Ctrl+F reaches it through the window).
        view.SearchBox.Text = "bezpieczn";
        await UiWait.UntilAsync(() => document.Rows.Count == PublicKeyTemplates.Safe.Count, "the search");
        context.AssertHealthy();
    });

    [Fact]
    public Task TheTemplates_SayWhenTheFiltersHideEveryTemplate_AndOfferToClearThem() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        context.Directory.AddPublicKeySample(context.Company);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        var document = Assert.IsType<PkiTemplatesDocumentViewModel>(PkiSecurityUiSupport.Open(context, PkiDocumentKind.Templates));
        var window = PkiSecurityUiSupport.Window(context);
        await UiWait.UntilAsync(() => !document.IsLoading && document.IsExpanded && document.Rows.Count == PublicKeyTemplates.All.Count, "the templates and their account counts");
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var view = Assert.Single(UiWait.Descendants<PkiTemplatesView>(window));
        var state = view.EmptyList;

        // Templates are listed: the empty state has nothing to say and takes no room.
        Assert.False(state.HasMessage);
        Assert.False(state.IsVisible);

        // Filters that no template passes: the list says so - once, in the place of the rows - and offers to clear the filters.
        document.SearchText = "zzz-no-such-template";
        await UiWait.UntilAsync(() => view.TemplatesList.Items.Count == 0 && state.IsVisible, "the empty state of the filters");

        // (A control that was collapsed has no template until it is laid out once: the parts are looked up after that.)
        view.UpdateLayout();
        var action = ControlHost.Part<Button>(state, EmptyState.ActionPartName);
        Assert.Equal("Żaden szablon nie pasuje do filtrów.", state.Message);
        Assert.Equal("Wyczyść filtry", action.Content);
        Assert.Same(document.ClearFiltersCommand, action.Command);
        Assert.Single(UiWait.Descendants<TextBlock>(view), text => text.IsVisible && text.Text == state.Message);
        Assert.True(state.TranslatePoint(new System.Windows.Point(state.ActualWidth / 2, 0), view.TemplatesList).X <= view.TemplatesList.ActualWidth, "the empty state is not over the list");
        Assert.Same(view.TemplatesList, state.FocusTarget);

        // The action, with the window's (logical) focus on it - the keyboard path is EmptyStateUiTests': the filters are gone, the
        // templates are back, and the empty state with them - the focus is in the list, not on the window.
        var scope = System.Windows.Input.FocusManager.GetFocusScope(action);
        System.Windows.Input.FocusManager.SetFocusedElement(scope, action);
        ControlHost.Press(action);
        await UiWait.UntilAsync(() => document.SearchText.Length == 0 && view.TemplatesList.Items.Count == PublicKeyTemplates.All.Count, "the filters are cleared");
        await UiWait.UntilAsync(() => !state.IsVisible, "the empty state is gone");
        Assert.Equal(string.Empty, view.SearchBox.Text);
        Assert.Same(view.TemplatesList, System.Windows.Input.FocusManager.GetFocusedElement(scope));
        context.AssertHealthy();
    });

    [Fact]
    public Task TheSettings_HaveTheCertificatesSection() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        var settings = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSettings();
        var window = (SettingsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(settings);
        UiTestSupport.ShowOffScreen(window);
        await window.Initialization;
        settings.SelectedCategoryId = AdMng.Presentation.Settings.Catalog.SettingsCatalog.GroupPolicyCategory;
        await UiTestSupport.WaitForIdleAsync();

        Assert.Same(settings.Pki, window.PkiSection.DataContext);
        Assert.True(window.CertificateExpiryBox.IsVisible);
        Assert.Equal("30", window.CertificateExpiryBox.Text);
        Assert.Equal("180", window.CaCertificateExpiryBox.Text);

        window.CaCertificateExpiryBox.Text = "0";
        await UiTestSupport.WaitForIdleAsync();
        Assert.NotNull(settings.Error);
        Assert.False(settings.SaveCommand.CanExecute(null));

        window.CaCertificateExpiryBox.Text = "365";
        await UiTestSupport.WaitForIdleAsync();
        await settings.SaveCommand.ExecuteAsync(null);
        Assert.Equal(365, context.Services.GetRequiredService<ISettingsStore>().Current.Pki.CaCertificateExpiryWarningDays);
        context.AssertHealthy();
    });
}
