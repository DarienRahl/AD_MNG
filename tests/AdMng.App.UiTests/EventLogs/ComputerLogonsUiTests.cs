using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Computers;
using AdMng.App.EventLogs;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Computers;
using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Presentation.EventLogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Testing.EventLogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.EventLogs;

/// <summary>
/// "Logowania na komputerze" (track E2, docs/dev/e2-computer-logons.md 8) in the main window, over the in-memory reader of
/// WAW-PC001's Security and Remote Desktop logs: the menu places, the sessions with their filters and Ctrl+F, the audit
/// evidence and coverage, a language switch, one tab per computer and the context menu of the computer review.
/// Binding-error free.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class ComputerLogonsUiTests
{
    private const string Host = "waw-pc001.contoso.test";
    private const string Rdp = ComputerLogons.RemoteDesktopChannel;

    [Fact]
    public Task AComputer_FromTheSubmenu_ShowsTheSessionsWithTheirAuditAndCoverage() => WpfTestHost.RunAsync(async () =>
    {
        var connector = EventLogUiSupport.CreateConnector();
        AddTheLogsOfWawPc001(connector);
        await using var context = await UiTestContext.CreateAsync(language: "pl", EventLogUiSupport.Use(connector));
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.ComputersOu));
        await UiWait.UntilAsync(() => shell.SelectedDocument?.IsFullyLoaded == true, "the computers of the sample company");
        await UiTestSupport.WaitForIdleAsync();
        var list = shell.SelectedDocument!;
        list.SelectedItem = list.Items.Single(r => r.Dn == context.Company.Computer1);
        await UiWait.UntilAsync(() => shell.IsComputerSelection, "the selected computer");

        // "Akcja → Komputer" and the context menu of the list: after "Dziennik zdarzeń tego komputera".
        var submenu = main.ComputerMenuItem.Items.OfType<MenuItem>().ToList();
        var ids = submenu.Select(CommandMenu.GetId).ToList();
        Assert.Equal(ids.IndexOf("events.computer") + 1, ids.IndexOf("events.computerLogons"));
        var listIds = main.SelectedListView!.ComputerContextMenuItem.Items.OfType<MenuItem>().Select(CommandMenu.GetId).ToList();
        Assert.Equal(listIds.IndexOf("events.computer") + 1, listIds.IndexOf("events.computerLogons"));
        var item = submenu.Single(i => CommandMenu.GetId(i) == "events.computerLogons");
        Assert.Equal("Logowania na tym komputerze…", item.Header);
        Assert.NotNull(item.Command);
        Assert.True(item.Command.CanExecute(item.CommandParameter));

        item.Command.Execute(item.CommandParameter);
        await UiWait.UntilAsync(() => shell.SelectedTab is ComputerLogonsDocumentViewModel { IsLoading: false, HasResult: true }, "the logons");
        var document = (ComputerLogonsDocumentViewModel)shell.SelectedTab!;
        main.UpdateLayout();
        await UiWait.UntilAsync(() => UiWait.Descendants<ComputerLogonsView>(main).Any(), "the view of the logons");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.Null(document.Error);
        var view = Assert.Single(UiWait.Descendants<ComputerLogonsView>(main));
        Assert.Same(document, view.DataContext);
        Assert.Equal("Logowania na komputerze WAW-PC001", view.TitleText.Text);
        Assert.Equal(TextTrimming.CharacterEllipsis, view.TitleText.TextTrimming);
        Assert.Equal(PageStatusKind.Idle, view.PageStatus.Kind);
        Assert.Equal("Sesje: 6, bez zapisanego wylogowania: 1, odczytane dzienniki: 2 z 2", view.PageStatus.Message);
        Assert.True(view.RunButton.IsEnabled);
        Assert.True(view.ComputerLogButton.IsEnabled);
        Assert.Equal("Dziennik zdarzeń tego komputera", view.ComputerLogButton.Content);
        Assert.True(view.RemoteActionsButton.IsVisible);
        Assert.True(view.RemoteActionsButton.IsEnabled);
        Assert.True(view.ExportButton.IsEnabled);
        Assert.True(view.WindowText.IsVisible);
        Assert.True(view.NotesExpander.IsVisible);
        Assert.Equal(document.Notes.Count, view.NotesList.Items.Count);

        // The sessions, newest first; the account's properties of the selected one.
        Assert.Same(view.SessionsTab, view.SessionTabs.SelectedItem);
        Assert.Equal(6, view.SessionsList.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.SessionsList));
        Assert.False(view.SessionsNoteText.IsVisible);
        Assert.Equal("Właściwości konta", view.AccountButton.Content);
        Assert.Same(document.OpenAccountCommand, view.AccountButton.Command);
        Assert.False(view.AccountButton.IsEnabled);
        view.SessionsList.SelectedItem = document.Sessions[1];
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(document.Sessions[1], document.SelectedSession);
        Assert.True(view.AccountButton.IsEnabled);

        // Coverage and audit: both logs, the evidence of logons and logoffs and of the rare events.
        view.SessionTabs.SelectedItem = view.CoverageTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(2, view.AuditList.Items.Count);
        Assert.True(view.RareAudit.IsVisible);
        Assert.Single(view.RareList.Items);
        Assert.Equal(2, view.HostsList.Items.Count);
        Assert.False(view.CoverageExpander.IsExpanded);
        view.CoverageExpander.IsExpanded = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        // The check box and Ctrl+F narrow the sessions, and a list with nothing in it says why.
        view.SessionTabs.SelectedItem = view.SessionsTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        view.WithoutLogoffBox.IsChecked = true;
        await UiWait.UntilAsync(() => document.Sessions.Count == 1, "the session without a logoff");
        view.WithoutLogoffBox.IsChecked = false;
        await UiWait.UntilAsync(() => document.Sessions.Count == 6, "all sessions again");
        await shell.FindCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(view.SearchBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.SearchBox)));
        view.SearchBox.Text = "krk-lt001";
        await UiWait.UntilAsync(() => document.Sessions.Count == 1, "the search (applied after its delay)");
        view.SearchBox.Text = "brak-takiej-wartości";
        await UiWait.UntilAsync(() => document.Sessions.Count == 0, "nothing matches");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.SessionsNoteText.IsVisible);
        Assert.Equal("Żadna sesja nie pasuje do filtrów.", view.SessionsNoteText.Text);
        view.SearchBox.Text = string.Empty;
        await UiWait.UntilAsync(() => document.Sessions.Count == 6, "the sessions again");

        // The own range shows the two dates.
        view.RangeBox.SelectedItem = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Custom);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.CustomRange.IsVisible);
        view.RangeBox.SelectedItem = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Last24Hours);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.False(view.CustomRange.IsVisible);

        // A language switch keeps what was chosen in the combo box.
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiWait.UntilAsync(() => document.Sessions.Count == 6 && document.Sessions[0].KindText == "at the console", "the English texts");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(EventLogTimePreset.Last24Hours, document.SelectedTimePreset.Value);
        Assert.Equal(document.SelectedTimePreset, view.RangeBox.SelectedItem);
        Assert.Equal("Logons on WAW-PC001", view.TitleText.Text);
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        // The same computer again selects the open tab (named: with a document tab selected nothing is selected in a list,
        // and the command would ask for a computer in a dialog).
        shell.SelectedTab = list;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        await shell.OpenComputerLogonsCommand.ExecuteAsync(context.Company.Computer1);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(document, shell.SelectedTab);
        Assert.Same(document, Assert.Single(shell.EventLogDocuments.OfType<ComputerLogonsDocumentViewModel>()));
        context.AssertHealthy();
    });

    [Fact]
    public Task ComputerReview_OffersTheLogonsInItsContextMenu() => WpfTestHost.RunAsync(async () =>
    {
        var connector = EventLogUiSupport.CreateConnector();
        await using var context = await UiTestContext.CreateAsync(language: "pl", EventLogUiSupport.Use(connector));
        context.Directory.AddComputerInventorySample(context.Company);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await shell.ShowComputerReviewCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();
        var window = Assert.Single(Application.Current.Windows.OfType<ComputerReviewWindow>());
        await UiWait.InitializedAsync(window.Initialization);
        var review = window.ViewModel;
        await review.RunCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !review.IsBusy, "the review");
        window.TilesList.SelectedItem = review.Tiles.Single(t => t.Report == ComputerReport.EndOfSupport);
        await UiWait.UntilAsync(() => review.Items.Any(r => r.Name == "LOD-PC107"), "the end of support list");
        await UiTestSupport.WaitForIdleAsync();
        window.ItemsList.SelectedItem = review.Items.Single(r => r.Name == "LOD-PC107");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        var menu = window.ItemsList.ContextMenu!;
        menu.PlacementTarget = window.ItemsList;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var items = menu.Items.OfType<MenuItem>().ToList();
        var logons = items.Single(i => Equals(i.Header, "Logowania na tym komputerze…"));
        Assert.Equal(items.FindIndex(i => Equals(i.Header, "Ping")) + 1, items.IndexOf(logons));
        Assert.Equal(Visibility.Visible, logons.Visibility);
        Assert.True(logons.IsEnabled);
        Assert.Same(review.ShowLogonsCommand, logons.Command);
        menu.IsOpen = false;

        logons.Command.Execute(logons.CommandParameter);
        await UiWait.UntilAsync(() => shell.SelectedTab is ComputerLogonsDocumentViewModel { IsLoading: false }, "the logons of LOD-PC107");
        Assert.Equal("Logowania na komputerze LOD-PC107", shell.SelectedTab!.Title);
        context.AssertHealthy();
    });

    /// <summary>
    /// The samples' day on WAW-PC001 moved to end three minutes ago, in both of its logs, which reach ten days back (so the
    /// default week is covered and nothing is warned about).
    /// </summary>
    private static void AddTheLogsOfWawPc001(FakeEventLogConnector connector)
    {
        var scenario = EventLogSamples.ComputerLogonScenario();
        var now = DateTimeOffset.UtcNow;
        connector.AddHost(Host, EventLogSamples.SecurityChannel, Rdp)
            .Add(EventLogUiSupport.MovedTo([.. scenario.Security, .. scenario.RemoteDesktop], now.AddMinutes(-3)));
        foreach (var channel in new[] { EventLogSamples.SecurityChannel, Rdp })
        {
            connector.SetCoverage(Host, channel, new EventLogCoverage
            {
                Host = Host,
                Channel = channel,
                Oldest = now.AddDays(-10),
                Newest = now,
                RecordCount = 100,
                Mode = EventLogMode.Circular,
            });
        }
    }
}
