using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.DnsZones;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.DnsZones;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.DnsZones;

/// <summary>
/// DNS zones and records (Track N, stages N1 and N2) in the main window over the sample zones of the in-memory directory:
/// Narzędzia → Strefy DNS opens one tab; the zone list, its partition note, filter and search form; a zone opened by a double
/// click and a search as records tabs (the zone column only for the search); filters, Ctrl+F and F5; a record added, changed
/// and deleted through the editor and the change plan preview; binding-error free.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class DnsUiTests
{
    [Fact]
    public Task Dns_FromTheToolsMenu_ListsTheZones_OpensRecords_AndSearches() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        context.Directory.AddSampleDns();
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        // Narzędzia offers it, the palette has it.
        var item = LogicalTreeHelper.GetChildren(main.MainMenu).OfType<MenuItem>()
            .SelectMany(m => m.Items.OfType<MenuItem>())
            .Single(i => CommandMenu.GetId(i) == "tools.dns");
        Assert.Same(shell.ShowDnsZonesCommand, item.Command);
        Assert.True(item.IsEnabled);
        Assert.Equal("Strefy DNS…", item.Header);
        Assert.Contains(shell.CommandPalette.Commands, c => c.Id == "tools.dns");

        item.Command.Execute(item.CommandParameter);
        var zones = Assert.IsType<DnsZonesDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !zones.IsLoading && zones.Rows.Count == 7, "the zone list");
        await ShownAsync(main);
        var view = Assert.Single(UiWait.Descendants<DnsZonesView>(main));
        Assert.Equal("Strefy DNS", view.TitleText.Text);
        Assert.Equal(TextTrimming.CharacterEllipsis, view.TitleText.TextTrimming);
        Assert.Equal(7, view.ZonesList.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.ZonesList));
        await StatusAsync(view.PageStatus, PageStatusKind.Idle, "Strefy: 7, niewczytane partycje: 1");
        Assert.False(view.RefreshButton.IsRunning);
        Assert.True(view.RefreshButton.IsEnabled);
        Assert.True(view.ExportCsvButton.IsEnabled);
        AssertHeadersAreNotTrimmed((GridView)view.ZonesList.View);

        // The partition this domain controller does not hold is said under the status line.
        Assert.Single(view.PartitionNotesList.Items.OfType<DnsPartitionNote>());
        Assert.Contains(UiWait.Descendants<TextBlock>(view.PartitionNotesList), t => t.Text.Contains("oddzial", StringComparison.Ordinal));

        // A forwarder has no records; a zone does (the button, the context menu).
        var forwarder = zones.Rows.Single(r => r.Name == "partner.test");
        view.ZonesList.SelectedItem = forwarder;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(forwarder, zones.SelectedRow);
        Assert.False(view.OpenZoneButton.IsEnabled);
        var forward = zones.Rows.Single(r => r.Name == "contoso.test");
        view.ZonesList.SelectedItem = forward;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.OpenZoneButton.IsEnabled);
        var menu = view.ZonesList.ContextMenu!;
        menu.PlacementTarget = view.ZonesList;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var open = Assert.Single(menu.Items.OfType<MenuItem>());
        Assert.Same(zones.OpenZoneCommand, open.Command);
        Assert.True(open.IsEnabled);
        menu.IsOpen = false;

        // The filter, the empty state and Ctrl+F.
        await shell.FindCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(view.SearchBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.SearchBox)));
        zones.SearchText = "partner";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Single(view.ZonesList.Items.OfType<DnsZoneRowViewModel>());
        Assert.Equal(Visibility.Visible, view.FilterText.Visibility);
        Assert.False(view.EmptyList.HasMessage);
        zones.SearchText = "nie-ma-takiej";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(view.EmptyList.HasMessage);
        Assert.True(view.EmptyList.HasAction);
        zones.ClearFiltersCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(7, view.ZonesList.Items.Count);
        Assert.False(view.EmptyList.HasMessage);
        Assert.Equal(Visibility.Collapsed, view.FilterText.Visibility);

        // The search form: a hint until there is something to look for.
        Assert.False(view.SearchRecordsButton.IsEnabled);
        Assert.Equal(Visibility.Visible, view.SearchHintText.Visibility);
        Assert.Contains(view.RecordTypeBox.Items.OfType<DnsRecordTypeOption>(), o => o.Type == DnsRecordType.CNAME);
        view.RecordAddressBox.Text = "192.0";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("Podaj pełny adres IPv4 lub IPv6.", view.SearchHintText.Text);
        view.RecordAddressBox.Text = string.Empty;
        view.RecordNameBox.Text = "waw-pc001";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("waw-pc001", zones.RecordNameText);
        Assert.True(view.SearchRecordsButton.IsEnabled);
        Assert.Equal(Visibility.Collapsed, view.SearchHintText.Visibility);
        view.RecordNameBox.Text = string.Empty;

        // A double click on a zone opens its records; a forwarder stays where it is.
        DoubleClick(view.ZonesList, forwarder);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(zones, shell.SelectedTab);
        DoubleClick(view.ZonesList, forward);
        var records = Assert.IsType<DnsRecordsDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !records.IsLoading && records.Rows.Count == 14, "the records of the zone");
        await ShownAsync(main);
        var zoneView = RecordsViewOf(main, records);
        Assert.Equal("Rekordy DNS strefy contoso.test", zoneView.TitleText.Text);
        Assert.Equal(14, zoneView.RecordsList.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(zoneView.RecordsList));
        Assert.DoesNotContain(zoneView.ZoneColumn, zoneView.RecordsGrid.Columns);
        Assert.Equal(10, zoneView.TypeBox.Items.Count);
        Assert.Contains("Rekordy: 14", records.LoadedText, StringComparison.Ordinal);
        // One name of the zone has no records: the line says so while the tab is shown.
        await StatusAsync(zoneView.PageStatus, PageStatusKind.Attention, "Nazwy bez rekordów do odczytania: 1");
        Assert.True(zoneView.ExportCsvButton.IsEnabled);
        AssertHeadersAreNotTrimmed(zoneView.RecordsGrid);

        // Filters narrow what was read; Ctrl+F reaches the filter box; Clear shows everything again.
        zoneView.DeletedOnlyBox.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(records.DeletedOnly);
        Assert.Equal("stary-serwer", Assert.Single(zoneView.RecordsList.Items.OfType<DnsRecordRowViewModel>()).Name);
        zoneView.DeletedOnlyBox.IsChecked = false;
        zoneView.StaleOnlyBox.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Contains(zoneView.RecordsList.Items.OfType<DnsRecordRowViewModel>(), r => r.Name == "waw-pc001");
        Assert.All(zoneView.RecordsList.Items.OfType<DnsRecordRowViewModel>(), r => Assert.True(r.IsStale));
        zoneView.StaleOnlyBox.IsChecked = false;
        zoneView.TypeBox.SelectedItem = records.TypeOptions.Single(o => o.Type == DnsRecordType.CNAME);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal("drukarka-łódź", Assert.Single(zoneView.RecordsList.Items.OfType<DnsRecordRowViewModel>()).Name);
        zoneView.AddressBox.Text = "192.0.2.10";
        await UiWait.UntilAsync(() => records.AddressText == "192.0.2.10", "the address filter");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Empty(zoneView.RecordsList.Items.OfType<DnsRecordRowViewModel>());
        Assert.True(zoneView.EmptyList.HasMessage);
        zoneView.ClearFiltersButton.Command.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(14, zoneView.RecordsList.Items.Count);
        Assert.False(zoneView.EmptyList.HasMessage);
        await shell.FindCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(zoneView.SearchBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(zoneView.SearchBox)));

        // F5 reads the zone again.
        await shell.RefreshCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !records.IsLoading && records.Rows.Count == 14, "the second read");

        // The search opens a tab with the zone column; the next search takes the same tab, the zone tab stays one.
        shell.SelectedTab = zones;
        await ShownAsync(main);
        view.RecordAddressBox.Text = "192.0.2.10";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        view.SearchRecordsButton.Command.Execute(null);
        var search = Assert.IsType<DnsRecordsDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !search.IsLoading && search.Rows.Count == 4, "the search");
        await ShownAsync(main);
        var searchView = RecordsViewOf(main, search);
        Assert.Equal("Wyszukiwanie rekordów DNS", searchView.TitleText.Text);
        Assert.Equal(0, searchView.RecordsGrid.Columns.IndexOf(searchView.ZoneColumn));
        await StatusAsync(searchView.PageStatus, PageStatusKind.Attention, "nie udostępnił: 1");
        AssertHeadersAreNotTrimmed(searchView.RecordsGrid);

        shell.SelectedTab = zones;
        await ShownAsync(main);
        view.RecordAddressBox.Text = string.Empty;
        view.RecordTypeBox.SelectedItem = zones.RecordTypeOptions.Single(o => o.Type == DnsRecordType.CNAME);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        view.SearchRecordsButton.Command.Execute(null);
        Assert.Same(search, shell.SelectedTab);
        await UiWait.UntilAsync(() => !search.IsLoading && search.Rows.Count == 1, "the second search");
        DoubleClickOpensTheSameTab(shell, zones, view, forward, records);
        item.Command.Execute(item.CommandParameter);
        Assert.Same(zones, shell.SelectedTab);
        Assert.Single(shell.Documents.OfType<DnsZonesDocumentViewModel>());
        Assert.Equal(2, shell.Documents.OfType<DnsRecordsDocumentViewModel>().Count());
        context.AssertHealthy();
    });

    [Fact]
    public Task DnsRecords_AreAddedChangedAndDeleted_ThroughTheEditorAndThePreview() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        var sample = context.Directory.AddSampleDns();
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();
        var records = shell.OpenDnsRecords(DnsRecordsRequest.ForZone(sample.ForwardZone, "contoso.test"));
        Assert.NotNull(records);
        await UiWait.UntilAsync(() => !records.IsLoading && records.Rows.Count == 14, "the records of the zone");
        await UiWait.UntilAsync(
            () => UiWait.Descendants<DnsRecordsView>(main).Any(v => ReferenceEquals(v.DataContext, records)), "the records view");
        await ShownAsync(main);
        var view = RecordsViewOf(main, records);

        // Nothing selected: a new record can be added; change and delete say why they are off.
        Assert.Equal("Dodaj rekord…", view.AddRecordButton.Content);
        Assert.Equal("Zmień…", view.ChangeRecordButton.Content);
        Assert.Equal("Usuń…", view.DeleteRecordButton.Content);
        Assert.True(view.AddRecordButton.IsEnabled);
        Assert.False(view.ChangeRecordButton.IsEnabled);
        Assert.False(view.DeleteRecordButton.IsEnabled);
        Assert.Equal("Zaznacz rekord.", view.ChangeRecordButton.ToolTip);
        Assert.True(ToolTipService.GetShowOnDisabled(view.ChangeRecordButton));
        var keys = view.RecordsList.InputBindings.OfType<KeyBinding>().ToDictionary(b => b.Key, b => b.Command);
        Assert.Same(records.ChangeRecordCommand, keys[Key.Return]);
        Assert.Same(records.DeleteRecordCommand, keys[Key.Delete]);

        // A record selected: the buttons and the context menu (same commands) are on; a deleted name turns two off.
        view.RecordsList.SelectedItem = records.Rows.Single(r => r.Name == "poczta" && r.Type == DnsRecordType.A);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(view.ChangeRecordButton.IsEnabled);
        Assert.True(view.DeleteRecordButton.IsEnabled);
        Assert.Null(view.ChangeRecordButton.ToolTip);
        var menu = view.RecordsList.ContextMenu!;
        menu.PlacementTarget = view.RecordsList;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var items = menu.Items.OfType<MenuItem>().ToList();
        Assert.Equal([view.AddRecordMenuItem, view.ChangeRecordMenuItem, view.DeleteRecordMenuItem], items);
        Assert.Equal(["Dodaj rekord…", "Zmień…", "Usuń…"], items.Select(i => (string)i.Header));
        Assert.Same(records.AddRecordCommand, view.AddRecordMenuItem.Command);
        Assert.Same(records.ChangeRecordCommand, view.ChangeRecordMenuItem.Command);
        Assert.Same(records.DeleteRecordCommand, view.DeleteRecordMenuItem.Command);
        Assert.All(items, i => Assert.True(i.IsEnabled));
        menu.IsOpen = false;

        view.RecordsList.SelectedItem = records.Rows.Single(r => r.Name == "stary-serwer");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(view.AddRecordMenuItem.IsEnabled);
        Assert.False(view.ChangeRecordMenuItem.IsEnabled);
        Assert.False(view.DeleteRecordMenuItem.IsEnabled);
        Assert.Equal("Ten rekord jest usunięty.", view.DeleteRecordMenuItem.ToolTip);
        menu.IsOpen = false;

        // Add: the editor follows the type and checks while typed; its request is planned and previewed, then executed.
        var editing = UiWait.DriveModalAsync<DnsRecordEditorWindow>(async window =>
        {
            Assert.StartsWith("Dodaj rekord DNS – contoso.test", window.Title, StringComparison.Ordinal);
            Assert.False(window.OkButton.IsEnabled);
            Assert.False(window.NameBox.IsReadOnly);
            Assert.True(window.TypeBox.IsEnabled);
            Assert.Equal(7, window.TypeBox.Items.Count);
            Assert.Equal("3600", window.TtlBox.Text);
            Assert.True(window.AddressPanel.IsVisible);
            Assert.False(window.TargetPanel.IsVisible);
            Assert.False(window.SrvPanel.IsVisible);
            Assert.False(window.PreferencePanel.IsVisible);
            Assert.False(window.StringsPanel.IsVisible);
            Assert.False(window.SessionEndedNote.IsVisible);

            window.TypeBox.SelectedItem = DnsRecordType.SRV;
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(window.SrvPanel.IsVisible);
            Assert.True(window.TargetPanel.IsVisible);
            Assert.False(window.AddressPanel.IsVisible);
            Assert.True(window.PortErrorText.IsVisible);
            window.TypeBox.SelectedItem = DnsRecordType.TXT;
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(window.StringsPanel.IsVisible);
            Assert.True(window.StringsErrorText.IsVisible);
            window.TypeBox.SelectedItem = DnsRecordType.A;

            window.NameBox.Text = "sklep";
            window.AddressBox.Text = "192.0.2";
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(window.AddressErrorText.IsVisible);
            Assert.False(window.OkButton.IsEnabled);
            window.AddressBox.Text = "192.0.2.60";
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.False(window.AddressErrorText.IsVisible);
            Assert.False(window.NameErrorText.IsVisible);
            Assert.Equal("sklep.contoso.test", window.FullNameText.Text);
            Assert.True(window.OkButton.IsEnabled);
            ControlHost.Press(window.OkButton);
            await UiWait.UntilAsync(() => !window.IsVisible, "the editor closed");
        });
        var adding = UiWait.DriveModalAsync<ChangePlanPreviewWindow>(async window =>
        {
            await UiWait.UntilAsync(() => window.RowsList.Items.Count == 2, "the rows of the new record");
            Assert.Equal(3, window.NotesList.Items.Count);
            window.PreviewTabs.SelectedItem = window.PowerShellTab;
            await UiTestSupport.WaitForIdleAsync();
            Assert.Contains("Add-DnsServerResourceRecordA", window.PowerShellBox.Text, StringComparison.Ordinal);
            ControlHost.Press(window.ExecuteButton);
            await UiWait.UntilAsync(() => window.ViewModel.IsResultsStep, "the record added");
            ControlHost.Press(window.CloseButton);
            await UiWait.UntilAsync(() => !window.IsVisible, "the preview closed");
        });
        ControlHost.Press(view.AddRecordButton);
        await editing;
        await adding;
        await UiWait.UntilAsync(() => !records.IsChanging && !records.IsLoading && records.Rows.Count == 15, "the zone read again");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var added = records.Rows.Single(r => r.Name == "sklep");
        Assert.Equal("192.0.2.60", added.DataText);
        Assert.Same(added, records.SelectedRow);
        Assert.Same(added, view.RecordsList.SelectedItem);

        // A double click opens the editor to change (name and type fixed); Cancel changes nothing.
        var cancelling = UiWait.DriveModalAsync<DnsRecordEditorWindow>(async window =>
        {
            Assert.StartsWith("Zmień rekord DNS – contoso.test", window.Title, StringComparison.Ordinal);
            Assert.True(window.NameBox.IsReadOnly);
            Assert.False(window.TypeBox.IsEnabled);
            Assert.Equal("sklep", window.NameBox.Text);
            Assert.Equal("192.0.2.60", window.AddressBox.Text);
            Assert.True(window.OkButton.IsEnabled);
            ControlHost.Press(window.CancelButton);
            await UiWait.UntilAsync(() => !window.IsVisible, "the editor closed");
        });
        view.RecordsList.ScrollIntoView(added);
        DoubleClick(view.RecordsList, added);
        await cancelling;
        await UiWait.UntilAsync(() => !records.IsChanging, "the change was cancelled");
        Assert.Equal("192.0.2.60", records.Rows.Single(r => r.Name == "sklep").DataText);

        // Delete (the header button): the preview asks for the full name before it executes.
        view.RecordsList.SelectedItem = records.Rows.Single(r => r.Name == "sklep");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var deleting = UiWait.DriveModalAsync<ChangePlanPreviewWindow>(async window =>
        {
            await UiWait.UntilAsync(() => window.RowsList.Items.Count > 0, "the rows of the deletion");
            var confirming = UiWait.DriveModalAsync<MessageDialogWindow>(async dialog =>
            {
                Assert.Contains("sklep.contoso.test", dialog.MessageText.Text, StringComparison.Ordinal);
                Assert.False(dialog.ConfirmButton.IsEnabled);
                dialog.TypedInput.Text = "sklep.contoso.test";
                await UiTestSupport.WaitForIdleAsync(rounds: 2);
                Assert.True(dialog.ConfirmButton.IsEnabled);
                ControlHost.Press(dialog.ConfirmButton);
                await UiWait.UntilAsync(() => !dialog.IsVisible, "confirmed");
            });
            ControlHost.Press(window.ExecuteButton);
            await confirming;
            await UiWait.UntilAsync(() => window.ViewModel.IsResultsStep, "the record deleted");
            ControlHost.Press(window.CloseButton);
            await UiWait.UntilAsync(() => !window.IsVisible, "the preview closed");
        });
        ControlHost.Press(view.DeleteRecordButton);
        await deleting;
        await UiWait.UntilAsync(
            () => !records.IsChanging && !records.IsLoading && records.Rows.Any(r => r.Name == "sklep" && r.IsDeleted), "the deletion read");
        context.AssertHealthy();
    });

    /// <summary>The status line shows the state (after a read that was slow enough to be shown, not at once).</summary>
    private static Task StatusAsync(StatusLine line, PageStatusKind kind, string text) => UiWait.UntilAsync(
        () => line.Kind == kind && line.Message.Contains(text, StringComparison.Ordinal), $"the status line says \"{text}\"");

    private static async Task ShownAsync(MainWindow main)
    {
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
    }

    private static DnsRecordsView RecordsViewOf(MainWindow main, DnsRecordsDocumentViewModel document) =>
        UiWait.Descendants<DnsRecordsView>(main).Single(v => ReferenceEquals(v.DataContext, document));

    private static void DoubleClickOpensTheSameTab(
        ShellViewModel shell, DnsZonesDocumentViewModel zones, DnsZonesView view, DnsZoneRowViewModel forward, DnsRecordsDocumentViewModel records)
    {
        shell.SelectedTab = zones;
        view.UpdateLayout();
        DoubleClick(view.ZonesList, forward);
        Assert.Same(records, shell.SelectedTab);
    }

    private static void DoubleClick(ListView list, object row)
    {
        list.UpdateLayout();
        var container = Assert.IsType<ListViewItem>(list.ItemContainerGenerator.ContainerFromItem(row));
        container.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent });
    }

    private static void AssertHeadersAreNotTrimmed(GridView view)
    {
        foreach (var column in view.Columns)
        {
            var text = Assert.IsType<string>(column.Header);
            var header = new TextBlock { Text = text };
            header.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(column.Width > header.DesiredSize.Width + 16, text);
        }
    }
}
