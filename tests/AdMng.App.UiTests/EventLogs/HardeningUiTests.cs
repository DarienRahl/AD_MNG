using System.Globalization;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.EventLogs;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.EventLogs;
using AdMng.Core.Ldap;
using AdMng.Presentation.EventLogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Testing.EventLogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.EventLogs;

/// <summary>
/// "Gotowość na utwardzenie" (track E3, docs/dev/e3-hardening-readiness.md 7) in the main window, over the in-memory reader of
/// two DCs and the sample company that is not ready (<see cref="EventLogSamples.HardeningScenario"/>): the menu place, the tabs
/// with their tables, the fix text of the selected row of the table on screen, the search, a language switch, and the window
/// that cannot read event logs. Binding-error free.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class HardeningUiTests
{
    private const string Zofia = EventLogSamples.ZofiaZak;
    private const string Sql = EventLogSamples.SqlService;
    private const string AppServer = EventLogSamples.SrvApp01;

    private static readonly DateTimeOffset AesSince = new(2012, 5, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public Task FromTheToolsMenu_ShowsTheTickets_TheAccounts_NtlmLdapAndTheDomainControllers() => WpfTestHost.RunAsync(async () =>
    {
        var connector = EventLogUiSupport.CreateConnector();
        await using var context = await UiTestContext.CreateAsync(language: "pl", EventLogUiSupport.Use(connector));
        await EventLogUiSupport.AddDomainControllersAsync(context);
        await AddAccountsAsync(context);
        connector.Add(EventLogUiSupport.MovedTo(EventLogSamples.HardeningScenario(), DateTimeOffset.UtcNow.AddMinutes(-5)));
        Cover(connector);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        // Narzędzia: right after "Nieudane logowania…".
        var tools = main.MainMenu.Items.OfType<MenuItem>()
            .Select(m => m.Items.OfType<MenuItem>().ToList())
            .Single(items => items.Any(i => CommandMenu.GetId(i) == "events.hardening"));
        var ids = tools.Select(CommandMenu.GetId).ToList();
        Assert.Equal(ids.IndexOf("events.failedLogons") + 1, ids.IndexOf("events.hardening"));
        Assert.Equal("Gotowość na utwardzenie…", tools.Single(i => CommandMenu.GetId(i) == "events.hardening").Header);
        Assert.Contains(shell.CommandPalette.Commands, c => c.Id == "events.hardening");

        // The tab does not run by itself.
        Assert.True(shell.OpenHardeningCommand.CanExecute(null));
        shell.OpenHardeningCommand.Execute(null);
        var document = Assert.IsType<HardeningDocumentViewModel>(shell.SelectedTab);
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var view = Assert.Single(UiWait.Descendants<HardeningView>(main));
        Assert.Same(document, view.DataContext);
        Assert.Equal("Gotowość na utwardzenie", view.TitleText.Text);
        Assert.Equal(PageStatusKind.Idle, view.PageStatus.Kind);
        Assert.Equal(document.LoadedText, view.PageStatus.Message);
        Assert.Equal("Jeszcze nie sprawdzono.", view.TicketsNoteText.Text);
        Assert.True(view.TicketsNoteText.IsVisible);
        Assert.False(view.ExportCsvButton.IsEnabled);
        Assert.False(view.FixPanel.IsVisible);
        Assert.True(view.RunButton.IsEnabled);
        Assert.Equal(true, view.KerberosBox.IsChecked);
        Assert.Equal(true, view.NtlmBox.IsChecked);
        Assert.Equal(true, view.LdapBox.IsChecked);

        await document.RunCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !document.IsLoading && document.HasResult && !document.IsResolvingNames, "the check");
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Null(document.Error);
        Assert.Equal(PageStatusKind.Idle, view.PageStatus.Kind);
        Assert.Equal(document.LoadedText, view.PageStatus.Message);
        Assert.True(view.WindowText.IsVisible);
        Assert.False(view.ResolvingText.IsVisible);
        Assert.True(view.NotesExpander.IsVisible);
        Assert.Equal(document.Notes.Count, view.NotesList.Items.Count);
        Assert.True(view.ExportCsvButton.IsEnabled);

        // Kerberos: the tickets, then the accounts.
        Assert.Same(view.KerberosTab, view.SectionTabs.SelectedItem);
        Assert.Equal(4, view.TicketsList.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.TicketsList));
        Assert.False(view.TicketsNoteText.IsVisible);
        Assert.False(view.TicketAccountButton.IsEnabled);
        view.TicketsList.SelectedItem = document.Tickets.Single(t => t.ServiceText == Sql && t.AccountText == EventLogSamples.JanKowalski);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(view.FixPanel.IsVisible);
        Assert.StartsWith(Sql + ": ", view.FixTextBlock.Text, StringComparison.Ordinal);
        Assert.True(view.TicketAccountButton.IsEnabled);
        Assert.True(view.TicketServiceButton.IsEnabled);

        view.KerberosTabs.SelectedItem = view.AccountsTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(1, document.SelectedKerberosTableIndex);
        Assert.False(view.FixPanel.IsVisible);
        Assert.Equal(6, view.AccountsList.Items.Count);
        view.AccountsList.SelectedItem = document.Accounts.Single(a => a.AccountText == Zofia);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Null(document.SelectedTicket);
        Assert.StartsWith("Zmień hasło", view.FixTextBlock.Text, StringComparison.Ordinal);
        Assert.True(view.AccountButton.IsEnabled);

        // NTLM with its two caveats.
        view.SectionTabs.SelectedItem = view.NtlmTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(1, document.SelectedSectionIndex);
        Assert.False(view.FixPanel.IsVisible);
        Assert.Equal(3, view.NtlmList.Items.Count);
        Assert.Equal(document.NtlmCaveat, view.NtlmCaveatText.Text);
        Assert.Equal(document.AnonymousCaveat, view.AnonymousCaveatText.Text);
        view.NtlmList.SelectedItem = document.NtlmRows[0];
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.StartsWith("Znajdź klienta", view.FixTextBlock.Text, StringComparison.Ordinal);

        // LDAP: the clients and the DCs.
        view.SectionTabs.SelectedItem = view.LdapTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(document.LdapCaveat, view.LdapCaveatText.Text);
        Assert.Equal(2, view.LdapClientsList.Items.Count);
        view.LdapTabs.SelectedItem = view.LdapControllersTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(1, document.SelectedLdapTableIndex);
        Assert.Equal(2, view.LdapControllersList.Items.Count);
        Assert.False(view.LdapControllersNoteText.IsVisible);

        // Domain controllers: one row per DC and log, and what they prove to log.
        view.SectionTabs.SelectedItem = view.ControllersTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(4, view.HostsList.Items.Count);
        Assert.NotEmpty(document.AuditRows);
        Assert.Equal(document.AuditRows.Count, view.AuditList.Items.Count);
        Assert.False(view.ControllersNoteText.IsVisible);

        // Ctrl+F narrows the tables and says when nothing matches.
        view.SectionTabs.SelectedItem = view.KerberosTab;
        view.KerberosTabs.SelectedItem = view.TicketsTab;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        await shell.FindCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(view.SearchBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.SearchBox)));
        view.SearchBox.Text = "brak-takiej-wartości";
        await UiWait.UntilAsync(() => document.Tickets.Count == 0, "the search (applied after its delay)");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(view.TicketsNoteText.IsVisible);
        Assert.Equal("Żaden wiersz nie pasuje do wyszukiwania.", view.TicketsNoteText.Text);
        view.SearchBox.Text = string.Empty;
        await UiWait.UntilAsync(() => document.Tickets.Count == 4, "the tickets again");

        // A language switch keeps what was chosen in the combo box and rewrites the rows.
        view.RangeBox.SelectedItem = document.TimePresetOptions.Single(o => o.Value == EventLogTimePreset.Last7Days);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiWait.UntilAsync(() => document.Tickets.Any(t => t.WhereText == "ticket"), "the English texts");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(EventLogTimePreset.Last7Days, document.SelectedTimePreset.Value);
        Assert.Equal(document.SelectedTimePreset, view.RangeBox.SelectedItem);
        Assert.Equal("Hardening readiness", view.TitleText.Text);
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync(rounds: 3);

        // The tab is opened once.
        shell.OpenHardeningCommand.Execute(null);
        Assert.Same(document, shell.SelectedTab);
        Assert.Single(shell.EventLogDocuments.OfType<HardeningDocumentViewModel>());
        context.AssertHealthy();
    });

    [Fact]
    public Task AWindowThatCannotReadEventLogs_SaysSoInTheLine_AndDisablesTheCheck() => WpfTestHost.RunAsync(async () =>
    {
        var connector = EventLogUiSupport.CreateConnector();
        connector.IsSupported = false;
        await using var context = await UiTestContext.CreateAsync(language: "en", EventLogUiSupport.Use(connector));
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        shell.OpenHardeningCommand.Execute(null);
        var document = Assert.IsType<HardeningDocumentViewModel>(shell.SelectedTab);
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var view = Assert.Single(UiWait.Descendants<HardeningView>(main));
        Assert.Same(view.PageStatus, Assert.Single(UiWait.Descendants<StatusLine>(view)));
        Assert.Equal(PageStatusKind.Attention, view.PageStatus.Kind);
        Assert.Equal(document.NotSupportedText, view.PageStatus.Message);
        Assert.False(view.RunButton.IsEnabled);
        context.AssertHealthy();
    });

    /// <summary>Both logs of both DCs reach ten days back.</summary>
    private static void Cover(FakeEventLogConnector connector)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var host in new[] { EventLogUiSupport.Dc01, EventLogUiSupport.Dc02 })
        {
            foreach (var channel in new[] { EventLogSamples.SecurityChannel, EventLogSamples.DirectoryServiceChannel })
            {
                connector.SetCoverage(host, channel, new EventLogCoverage
                {
                    Host = host,
                    Channel = channel,
                    Oldest = now.AddDays(-10),
                    Newest = now,
                    RecordCount = 100,
                    Mode = EventLogMode.Circular,
                });
            }
        }
    }

    /// <summary>
    /// The accounts the tickets name: a service account without AES, an account with a password older than the AES keys (the
    /// samples' Zofia Żak), an application server, and the Read-only Domain Controllers group that dates the AES keys.
    /// </summary>
    private static async Task AddAccountsAsync(UiTestContext context)
    {
        var builder = context.Directory;
        builder.AddGroup("Read-only Domain Controllers", attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = Sid(521),
            [Attr.WhenCreated] = AdConvert.ToGeneralizedTime(AesSince),
        });

        // The SID the samples log for Zofia: taken from whoever has it.
        var session = builder.Session;
        var search = new DirectorySearch
        {
            BaseDn = session.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.Equal(Attr.ObjectSid, EventLogSamples.Sid(Zofia)),
            Attributes = [Attr.Name],
        };
        var holders = new List<string>();
        await foreach (var holder in session.SearchAsync(search, CancellationToken.None))
        {
            holders.Add(holder.DistinguishedName);
        }

        foreach (var holder in holders)
        {
            session.SetValues(holder, Attr.ObjectSid, builder.NextSid());
        }

        builder.AddUser("Usługa", "SQL", attributes: new Dictionary<string, object?>
        {
            [Attr.SamAccountName] = Sql,
            [Attr.ObjectSid] = Sid(1601),
            [Attr.SupportedEncryptionTypes] = 0x4,
            [Attr.ServicePrincipalName] = "MSSQLSvc/db.contoso.test:1433",
        });
        builder.AddUser("Zofia", "Żak", attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = EventLogSamples.Sid(Zofia),
            [Attr.PwdLastSet] = AesSince.AddYears(-1),
        });
        builder.AddUser("Józef", "Żak");
        builder.AddComputer(AppServer.TrimEnd('$'), attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = Sid(1602) });
    }

    private static string Sid(int rid) => string.Create(CultureInfo.InvariantCulture, $"{EventLogSamples.DomainSid}-{rid}");
}
