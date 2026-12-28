using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.EventLogs;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.EventLogs;
using AdMng.Presentation.EventLogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Testing.EventLogs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.EventLogs;

/// <summary>
/// "Historia z dzienników DC" (track E2, docs/dev/e2-dc-history.md 7) in the main window, over the in-memory reader of two
/// DCs: the menu places, the changes of Jan Kowalski with his logons and their sources, the domain controllers, the
/// filters, a language switch, and a group's history without the logons. Binding-error free.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class DcHistoryUiTests
{
    private const string Jan = EventLogSamples.JanKowalski;

    private static DateTimeOffset At(int minutes) => EventLogSamples.Morning.AddMinutes(minutes);

    [Fact]
    public Task AUser_FromTheContextMenu_ShowsChangesLogonsSourcesAndDomainControllers() => WpfTestHost.RunAsync(async () =>
    {
        var connector = EventLogUiSupport.CreateConnector();
        EventLogUiSupport.GiveTheDomainControllersACoverage(connector);
        var lookup = new NameLookup();
        lookup.Names[EventLogSamples.WawPc001Ip] = "waw-pc001.contoso.test";
        await using var context = await UiTestContext.CreateAsync(language: "pl", Use(connector, lookup));
        await EventLogUiSupport.AddDomainControllersAsync(context);
        connector.Add(EventLogUiSupport.MovedTo(await UserRecordsAsync(context), DateTimeOffset.UtcNow.AddMinutes(-2)));
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var list = shell.SelectedDocument!;
        list.SelectedItem = list.Items.Single(r => r.Dn == context.Company.JanKowalski);

        // Akcja and the context menu of the list: after "Skąd blokada konta…".
        var action = main.MainMenu.Items.OfType<MenuItem>()
            .Single(m => m.Items.OfType<MenuItem>().Any(i => CommandMenu.GetId(i) == "events.lockout"));
        var actionIds = action.Items.OfType<MenuItem>().Select(CommandMenu.GetId).ToList();
        Assert.Equal(actionIds.IndexOf("events.lockout") + 1, actionIds.IndexOf("events.history"));
        var listControl = main.SelectedListView!.ListControl;
        var menu = listControl.ContextMenu!;
        menu.PlacementTarget = listControl;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var contextIds = menu.Items.OfType<MenuItem>().Select(CommandMenu.GetId).ToList();
        Assert.Equal(contextIds.IndexOf("events.lockout") + 1, contextIds.IndexOf("events.history"));
        var item = menu.Items.OfType<MenuItem>().Single(i => CommandMenu.GetId(i) == "events.history");
        Assert.Equal("Historia z dzienników DC…", item.Header);
        Assert.True(item.IsEnabled);
        menu.IsOpen = false;

        item.Command.Execute(item.CommandParameter);
        await UiWait.UntilAsync(() => shell.SelectedTab is DcHistoryDocumentViewModel { IsLoading: false, HasResult: true }, "the history");
        var document = (DcHistoryDocumentViewModel)shell.SelectedTab!;
        await UiWait.UntilAsync(
            () => !document.IsResolvingNames && document.Logons.Any(l => l.HostName is not null), "the DNS names of the addresses");
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        Assert.Null(document.Error);
        var view = Assert.Single(UiWait.Descendants<DcHistoryView>(main));
        Assert.Same(document, view.DataContext);
        Assert.Equal("Historia z dzienników DC – Jan Kowalski", view.TitleText.Text);
        Assert.Equal(TextTrimming.CharacterEllipsis, view.TitleText.TextTrimming);
        Assert.Equal(PageStatusKind.Idle, view.PageStatus.Kind);
        Assert.Equal("Zmiany: 3, logowania: 3 (nieudane: 1), odczytane kontrolery domeny: 2 z 2", view.PageStatus.Message);
        Assert.True(view.WindowText.IsVisible);
        Assert.True(view.NotesExpander.IsVisible);
        Assert.Equal(document.Notes.Count, view.NotesList.Items.Count);
        Assert.True(view.ServiceTicketsBox.IsVisible);
        Assert.True(view.ResultFilter.IsVisible);
        Assert.True(view.ExportLogonsButton.IsVisible);
        Assert.True(view.ExportChangesButton.IsEnabled);

        // Changes: the newest first; a failed reset is shown; the membership row opens the group.
        Assert.Same(view.ChangesTab, view.HistoryTabs.SelectedItem);
        Assert.Equal(3, view.ChangesList.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.ChangesList));
        Assert.False(view.ChangesNoteText.IsVisible);
        Assert.Equal("Właściwości grupy…", view.OpenMemberButton.Content);
        Assert.False(view.OpenMemberButton.IsEnabled);
        view.ChangesList.SelectedItem = document.Changes[0];
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(document.Changes[0], document.SelectedChange);
        Assert.True(view.OpenMemberButton.IsEnabled);

        // Logons with the sources and their DNS names.
        view.HistoryTabs.SelectedItem = view.LogonsTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(3, view.LogonsList.Items.Count);
        Assert.Equal(document.Sources.Count, view.SourcesList.Items.Count);
        Assert.False(view.ResolvingText.IsVisible);
        Assert.False(view.LogonsNoteText.IsVisible);
        Assert.Contains(document.Sources, s => s.HostName == "waw-pc001.contoso.test");

        // The domain controllers: the evidence of both kinds and the coverage.
        view.HistoryTabs.SelectedItem = view.DomainControllersTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(document.ChangeAuditRows.Count, view.ChangeAuditList.Items.Count);
        Assert.Equal(document.LogonAuditRows.Count, view.LogonAuditList.Items.Count);
        Assert.NotEmpty(document.ChangeAuditRows);
        Assert.NotEmpty(document.LogonAuditRows);
        Assert.Equal(2, view.HostsList.Items.Count);
        Assert.True(view.LogonAudit.IsVisible);

        // The result filter narrows the logons; Ctrl+F narrows every list and says when nothing matches.
        view.ResultBox.SelectedItem = document.ResultOptions.Single(o => o.Value == HistoryResultFilter.Failure);
        await UiWait.UntilAsync(() => document.Logons.Count == 1, "only the failed logon");
        view.HistoryTabs.SelectedItem = view.ChangesTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        await shell.FindCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(view.SearchBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.SearchBox)));
        view.SearchBox.Text = "brak-takiej-wartości";
        await UiWait.UntilAsync(() => document.Changes.Count == 0, "the search (applied after its delay)");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.ChangesNoteText.IsVisible);
        Assert.Equal("Żaden wiersz nie pasuje do filtrów.", view.ChangesNoteText.Text);
        view.SearchBox.Text = string.Empty;
        await UiWait.UntilAsync(() => document.Changes.Count == 3, "the changes again");

        // A language switch keeps what was chosen in the combo boxes.
        view.RangeBox.SelectedItem = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Last7Days);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiWait.UntilAsync(() => document.Changes.Any(c => c.KindText == "Account created"), "the English texts");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(EventLogTimePreset.Last7Days, document.SelectedTimePreset.Value);
        Assert.Equal(document.SelectedTimePreset, view.RangeBox.SelectedItem);
        Assert.Equal(HistoryResultFilter.Failure, document.SelectedResult.Value);
        Assert.Equal(document.SelectedResult, view.ResultBox.SelectedItem);
        Assert.Equal("DC log history – Jan Kowalski", view.TitleText.Text);
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        context.AssertHealthy();
    });

    [Fact]
    public Task AGroup_ShowsOnlyTheMembershipChanges_WithoutTheLogons() => WpfTestHost.RunAsync(async () =>
    {
        var connector = EventLogUiSupport.CreateConnector();
        EventLogUiSupport.GiveTheDomainControllersACoverage(connector);
        await using var context = await UiTestContext.CreateAsync(language: "en", Use(connector, new NameLookup()));
        await EventLogUiSupport.AddDomainControllersAsync(context);
        var groupSid = await SidOfAsync(context, context.Company.GroupIt);
        connector.Add(EventLogUiSupport.MovedTo(
            [EventLogSamples.GroupMemberChanged(EventLogSamples.Dc02, 4728, 1, At(1), "GG_IT", groupSid, context.Company.JanKowalski, EventLogSamples.Sid(Jan))],
            DateTimeOffset.UtcNow.AddMinutes(-5)));
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        await shell.OpenHistoryCommand.ExecuteAsync(context.Company.GroupIt);
        var document = Assert.IsType<DcHistoryDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !document.IsLoading && document.HasResult, "the history");
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        var view = Assert.Single(UiWait.Descendants<DcHistoryView>(main));
        Assert.True(document.IsGroup);
        Assert.Equal("DC log history – GG_IT", view.TitleText.Text);
        Assert.Equal(Visibility.Collapsed, view.LogonsTab.Visibility);
        Assert.False(view.ServiceTicketsBox.IsVisible);
        Assert.False(view.ResultFilter.IsVisible);
        Assert.False(view.ExportLogonsButton.IsVisible);
        Assert.Same(view.ChangesTab, view.HistoryTabs.SelectedItem);
        Assert.Single(view.ChangesList.Items);
        Assert.Equal("Properties of the member…", view.OpenMemberButton.Content);
        view.ChangesList.SelectedItem = document.Changes[0];
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.OpenMemberButton.IsEnabled);

        view.HistoryTabs.SelectedItem = view.DomainControllersTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(document.ChangeAuditRows.Count, view.ChangeAuditList.Items.Count);
        Assert.False(view.LogonAudit.IsVisible);

        // The same group again selects the open tab.
        await shell.OpenHistoryCommand.ExecuteAsync(context.Company.GroupIt);
        Assert.Same(document, shell.SelectedTab);
        Assert.Single(shell.EventLogDocuments.OfType<DcHistoryDocumentViewModel>());
        context.AssertHealthy();
    });

    private static Action<IServiceCollection> Use(FakeEventLogConnector connector, IHostNameLookup lookup) => services =>
    {
        EventLogUiSupport.Use(connector)(services);
        services.Replace(ServiceDescriptor.Singleton(lookup));
    };

    private static async Task<string> SidOfAsync(UiTestContext context, string dn)
    {
        var obj = await context.Directory.Session.GetAsync(dn, [Attr.ObjectSid], CancellationToken.None);
        return Assert.IsType<string>(obj!.ObjectSid);
    }

    /// <summary>
    /// Three changes of Jan (created, a failed password reset, added to GG_IT) and three logons (a logon and a ticket from
    /// WAW-PC001, a failed logon from WAW-PC002).
    /// </summary>
    private static async Task<IReadOnlyList<EventLogRecord>> UserRecordsAsync(UiTestContext context)
    {
        var groupSid = await SidOfAsync(context, context.Company.GroupIt);
        return
        [
            EventLogSamples.UserCreated(EventLogSamples.Dc01, 101, At(1), Jan),
            EventLogSamples.PasswordReset(EventLogSamples.Dc02, 102, At(10), Jan, success: false),
            EventLogSamples.GroupMemberChanged(EventLogSamples.Dc02, 4728, 103, At(20), "GG_IT", groupSid, context.Company.JanKowalski, EventLogSamples.Sid(Jan)),
            EventLogSamples.LogonSucceeded(EventLogSamples.Dc01, 201, At(30), Jan, EventLogSamples.WawPc001Ip, EventLogSamples.WawPc001),
            EventLogSamples.TicketGranted(EventLogSamples.Dc02, 202, At(31), Jan, EventLogSamples.WawPc001Ip),
            EventLogSamples.LogonFailed(EventLogSamples.Dc01, 203, At(32), Jan, EventLogSamples.WawPc002Ip, EventLogSamples.WawPc002),
        ];
    }

    /// <summary>Reverse DNS without a network: the names a test gives.</summary>
    private sealed class NameLookup : IHostNameLookup
    {
        public ConcurrentDictionary<string, string> Names { get; } = new(StringComparer.Ordinal);

        public Task<string?> LookupAsync(IPAddress address, CancellationToken cancellationToken) =>
            Task.FromResult(Names.TryGetValue(address.ToString(), out var name) ? name : null);
    }
}
