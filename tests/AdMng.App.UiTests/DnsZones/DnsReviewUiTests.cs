using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.DnsZones;
using AdMng.App.Infrastructure;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.DnsZones.Review;
using AdMng.Core.Pki;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Pki;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.DnsZones;

/// <summary>
/// The DNS security review (Track N, stage N1b) in the main window over the weak sample of the in-memory directory:
/// Narzędzia → Przegląd bezpieczeństwa DNS opens one tab that checks at once; the chips, the zone filter, the search, the
/// list and the details with their actions, the context menu, Ctrl+F, Show records and F5; binding-error free.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class DnsReviewUiTests
{
    [Fact]
    public Task DnsReview_FromTheToolsMenu_ShowsTheFindings_TheDetails_TheFilters_AndOpensRecords() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl");
        var sample = context.Directory.AddSampleDnsReview();
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        // Narzędzia offers it right under the zone list, the palette has it.
        var tools = LogicalTreeHelper.GetChildren(main.MainMenu).OfType<MenuItem>()
            .Select(m => m.Items.OfType<MenuItem>().ToList())
            .Single(items => items.Any(i => CommandMenu.GetId(i) == "tools.dnsReview"));
        var item = tools.Single(i => CommandMenu.GetId(i) == "tools.dnsReview");
        Assert.Equal(tools.FindIndex(i => CommandMenu.GetId(i) == "tools.dns") + 1, tools.IndexOf(item));
        Assert.Same(shell.ShowDnsReviewCommand, item.Command);
        Assert.True(item.IsEnabled);
        Assert.Equal("Przegląd bezpieczeństwa DNS…", item.Header);
        Assert.Contains(shell.CommandPalette.Commands, c => c.Id == "tools.dnsReview");

        item.Command.Execute(item.CommandParameter);
        var review = Assert.IsType<DnsReviewDocumentViewModel>(shell.SelectedTab);
        await UiWait.UntilAsync(() => !review.IsLoading && review.Rows.Count > 0, "the findings");
        await ShownAsync(main);
        var view = Assert.Single(UiWait.Descendants<DnsReviewView>(main));
        Assert.Equal("Przegląd bezpieczeństwa DNS", view.TitleText.Text);
        Assert.Equal(TextTrimming.CharacterEllipsis, view.TitleText.TextTrimming);
        Assert.Equal(review.Rows.Count, view.FindingsList.Items.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.FindingsList));
        Assert.Equal(5, view.ChipsList.Items.Count);
        Assert.Equal(review.ScopeNote, view.ScopeNoteText.Text);
        Assert.True(view.NotesBar.IsVisible);
        Assert.True(view.ReadNotesBar.IsVisible);
        Assert.Equal(review.Notes.Count, view.NotesList.Items.Count);
        Assert.False(view.CheckAgainButton.IsRunning);
        Assert.Same(review.StopCommand, view.CheckAgainButton.CancelCommand);
        Assert.True(view.ExportCsvButton.IsEnabled);
        Assert.False(view.ClearFiltersButton.IsVisible);
        Assert.False(view.EmptyList.HasMessage);
        await UiWait.UntilAsync(
            () => view.PageStatus.Kind == PageStatusKind.Idle && view.PageStatus.Message.Contains("Uwagi: ", StringComparison.Ordinal),
            "the summary on the status line");

        // Headers wider than their texts (nothing trimmed).
        foreach (var column in ((GridView)view.FindingsList.View).Columns)
        {
            var text = Assert.IsType<string>(column.Header);
            var header = new TextBlock { Text = text };
            header.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(column.Width > header.DesiredSize.Width + 16, text);
        }

        // Nothing selected: the details say so, nothing to open or copy.
        Assert.True(view.DetailsEmptyText.IsVisible);
        Assert.False(view.DetailsScroll.IsVisible);
        Assert.False(view.ShowRecordsButton.IsEnabled);
        Assert.False(view.OpenAccountButton.IsEnabled);
        Assert.False(view.CopyButton.IsEnabled);
        Assert.Equal("Otwórz konto", view.OpenAccountButton.Content);

        // A finding about a zone: its details; Authenticated Users is nothing to open.
        var writable = review.Rows.Single(r => r.Code == DnsFindingCodes.ZoneWritableByBroad && r.ZoneText == "stara-firma.test");
        view.FindingsList.SelectedItem = writable;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(writable, review.SelectedRow);
        Assert.False(view.DetailsEmptyText.IsVisible);
        Assert.True(view.DetailsScroll.IsVisible);
        Assert.Equal((writable.Title, writable.ObjectText, writable.Message), (view.DetailsTitle.Text, view.DetailsObject.Text, view.DetailsMessage.Text));
        Assert.Equal((writable.Explanation, writable.Recommendation), (view.DetailsExplanation.Text, view.DetailsRecommendation.Text));
        Assert.True(view.PrincipalsSection.IsVisible);
        Assert.Single(view.PrincipalsList.Items.Cast<object>());
        Assert.False(view.MembersSection.IsVisible);
        Assert.Equal(writable.NoteLines.Count, view.FindingNotesList.Items.Count);
        Assert.True(view.ShowRecordsButton.IsEnabled);
        Assert.False(view.OpenAccountButton.IsEnabled);
        Assert.True(view.CopyButton.IsEnabled);
        Assert.All(UiWait.Descendants<Button>(view.PrincipalsList), b => Assert.Equal(Visibility.Collapsed, b.Visibility));

        // A group finding: the group opens, every member has its own "Otwórz".
        var admins = review.Rows.Single(r => r.Code == DnsFindingCodes.DnsAdminsMembers);
        view.FindingsList.SelectedItem = admins;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal("Otwórz grupę", view.OpenAccountButton.Content);
        Assert.True(view.OpenAccountButton.IsEnabled);
        Assert.False(view.ShowRecordsButton.IsEnabled);
        Assert.True(view.MembersSection.IsVisible);
        Assert.False(view.PrincipalsSection.IsVisible);
        Assert.Equal(admins.Members.Count, view.MembersList.Items.Count);
        var henryk = UiWait.Descendants<Button>(view.MembersList)
            .Single(b => b.CommandParameter is DnsReviewAccountLine line && line.Dn == sample.HenrykZulawski);
        Assert.Same(review.OpenAccountCommand, henryk.Command);
        Assert.True(henryk.IsVisible);
        Assert.True(henryk.IsEnabled);
        Assert.Equal("Otwórz", henryk.Content);

        // Records that accounts may change: examples of their names.
        var records = review.Rows.Single(r => r.Code == DnsFindingCodes.RecordsWritableByBroad);
        view.FindingsList.SelectedItem = records;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(view.ExamplesSection.IsVisible);
        Assert.Equal(records.Examples.Count, view.ExamplesList.Items.Count);
        Assert.False(view.MoreExamplesText.IsVisible);

        // The context menu of the list has the actions of the details.
        var menu = view.FindingsList.ContextMenu!;
        menu.PlacementTarget = view.FindingsList;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(review.ShowRecordsCommand, view.ShowRecordsMenuItem.Command);
        Assert.True(view.ShowRecordsMenuItem.IsEnabled);
        Assert.Equal("Otwórz konto", view.OpenAccountMenuItem.Header);
        Assert.Same(review.CopyCommand, view.CopyMenuItem.Command);
        menu.IsOpen = false;

        // A chip narrows to one severity, "Wyczyść filtry" shows everything again.
        var high = Assert.Single(
            UiWait.Descendants<ToggleButton>(view.ChipsList), b => ((PkiSeverityChipViewModel)b.DataContext).Severity == PkiFindingSeverity.High);
        high.IsChecked = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(PkiFindingSeverity.High, review.SeverityFilter);
        Assert.Equal(review.Rows.Count, view.FindingsList.Items.Count);
        Assert.All(view.FindingsList.Items.OfType<DnsReviewRowViewModel>(), r => Assert.Equal(PkiFindingSeverity.High, r.Severity));
        Assert.True(view.ClearFiltersButton.IsVisible);
        Assert.Equal(Visibility.Visible, view.FilterText.Visibility);
        view.ClearFiltersButton.Command.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(review.TotalCount, view.FindingsList.Items.Count);
        Assert.False(high.IsChecked);

        // The zone filter, the empty state, Ctrl+F.
        view.ZoneBox.SelectedItem = review.ZoneOptions.Single(o => o.Text == "contoso.test");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.All(view.FindingsList.Items.OfType<DnsReviewRowViewModel>(), r => Assert.Equal("contoso.test", r.ZoneText));
        Assert.True(view.ClearFiltersButton.IsVisible);
        await shell.FindCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(view.SearchBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.SearchBox)));
        review.SearchText = "nie-ma-takiej";
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Empty(view.FindingsList.Items.Cast<object>());
        Assert.True(view.EmptyList.HasMessage);
        Assert.True(view.EmptyList.HasAction);
        Assert.False(view.ExportCsvButton.IsEnabled);
        review.ClearFiltersCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(review.TotalCount, view.FindingsList.Items.Count);
        Assert.False(view.EmptyList.HasMessage);

        // "Pokaż rekordy" opens the records tab of the zone; the command selects the one review tab again.
        view.FindingsList.SelectedItem = review.Rows.Single(r => r.Code == DnsFindingCodes.RecordsWritableByBroad);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        view.ShowRecordsButton.Command.Execute(null);
        await UiWait.UntilAsync(() => shell.SelectedTab is DnsRecordsDocumentViewModel { IsLoading: false }, "the records of the zone");
        item.Command.Execute(item.CommandParameter);
        Assert.Same(review, shell.SelectedTab);
        Assert.Single(shell.Documents.OfType<DnsReviewDocumentViewModel>());

        // F5 checks again; the details of nothing are shown until a finding is picked.
        await shell.RefreshCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !review.IsLoading && review.Rows.Count > 0, "the second check");
        await ShownAsync(main);
        context.AssertHealthy();
    });

    private static async Task ShownAsync(MainWindow main)
    {
        main.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
    }
}
