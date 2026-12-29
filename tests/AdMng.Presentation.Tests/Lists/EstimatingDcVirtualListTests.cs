using System.Collections.Specialized;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Formatting;
using AdMng.Core.Model;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Session;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;
using static AdMng.Presentation.Tests.TestDoubles.TestDirectory;

namespace AdMng.Presentation.Tests.Lists;

/// <summary>
/// The virtual list (VLV) of a very large container on a domain controller whose VLV numbers are estimates - Active
/// Directory documents the target position and the content count as "the server's estimate" (MS-ADTS 3.1.1.3.4.1.17,
/// ADS_VLV) - or that drops its server contexts (<see cref="VirtualListDcModel"/>), shown by a WPF-like view
/// (<see cref="ListViewEmulator"/>: item 0 and the shown rows are read again after every Reset). The owner's report on
/// 1.0.0: the rows flipped between names and "Ładowanie…" and the person picked from the quick search's suggestions was
/// never selected. Every scenario also runs on an exact DC (Samba, "exact").
/// </summary>
public class EstimatingDcVirtualListTests
{
    private const string Masowe = "OU=Masowe,DC=contoso,DC=test";
    private const int Users = 120;

    /// <summary>Pages the virtual list keeps by default: a quarter of the list, so that pages leave the cache.</summary>
    private const int SmallCache = 3;

    /// <summary>
    /// The app's cache (<see cref="VirtualRowList.DefaultMaxCachedPages"/>), for a test that bounds the reads or the rows
    /// shown as "Loading…" again of one step. A step reads the locate's pages (the seek's page and its neighbours), the
    /// view's (the shown rows, item 0 after a Reset) and the pages the view's selection walk queues after a Reset (up to
    /// <see cref="VirtualRowList.MaxPendingPages"/>): more than <see cref="SmallCache"/> pages, fewer than the app keeps.
    /// With the small cache, which of them leave it - and are read again, or turn the shown rows back into "Loading…" -
    /// depends on whether the view's layout pass or the fake DC's answers come first (timing: a loaded machine reverses
    /// it), not on the product; with the app's cache none leaves it within a step and the bound holds whatever the order.
    /// </summary>
    private const int AppCache = VirtualRowList.DefaultMaxCachedPages;

    /// <summary>How long a wait for a condition may take before it fails: only a hang takes that long, on a loaded machine too.</summary>
    private const int TimeoutMs = 30_000;

    /// <summary>Layout passes in a row that must find the list idle with nothing new read or reset (see <see cref="UntilIdleAsync"/>).</summary>
    private const int IdlePasses = 5;

    /// <summary>
    /// The modelled DCs (page size 10): "exact" (Samba); A - reports positions one higher (A-: two lower) from row 30 on,
    /// the windows are right; A0 - every reported position one higher, the first window's too; A' - windows asked from
    /// row 30 on really start two entries later (rows 30 and 31 are on no page read by offset; A'-: two earlier, so rows 28
    /// and 29 are shown twice and the last two on no such page; A'0: every window one later, row 0 on none; A'15: fifteen
    /// later from row 30 on); B - a content count one higher from row 50 on (seeks there too); C - keeps no server context
    /// (each request that sends one fails once); and combinations. Seeks are exact (the server finds the value in its
    /// index): the locate's anchored window finds the rows no offset window holds.
    /// </summary>
    private static readonly string[] ModelNames = ["exact", "A", "A-", "A0", "A'", "A'-", "B", "C", "A+B+C", "A'+B+C"];

    public static TheoryData<string> Models
    {
        get
        {
            var data = new TheoryData<string>();
            foreach (var model in ModelNames)
            {
                data.Add(model);
            }

            return data;
        }
    }

    public static TheoryData<string, bool> ModelsAndSelection
    {
        get
        {
            var data = new TheoryData<string, bool>();
            foreach (var model in ModelNames)
            {
                data.Add(model, false);
                data.Add(model, true);
            }

            return data;
        }
    }

    private static string UserDn(int i) => $"CN=Użytkownik {i:0000},{Masowe}";

    private static string UserName(int i) => $"Użytkownik {i:0000}";

    /// <summary>
    /// The quick search's suggestion with the container already shown (OpenSuggestion → ShellViewModel.LocateAsync →
    /// SelectAfterLoad): the object is selected and scrolled into view - also one that lands on the page next to the
    /// seek's estimate (79: the last row of a page, 110: the first) - with a seek and a few page reads, and nothing keeps
    /// reading or resetting afterwards. With a row selected beforehand, every Reset restores the selection by DN. The
    /// list keeps the app's twelve pages (<see cref="AppCache"/>): the bounds are what a locate costs in the app.
    /// </summary>
    [Theory]
    [MemberData(nameof(ModelsAndSelection))]
    public async Task Locate_InTheShownContainer_SelectsTheObject_WithBoundedReads(string model, bool rowSelected)
    {
        var (harness, shell, list, view) = await OpenAsync(model, cachedPages: AppCache);
        if (rowSelected)
        {
            view.Click(list.VirtualRows![5]);
        }

        await UntilIdleAsync(harness, view);
        foreach (var target in new[] { 47, 79, 110 })
        {
            var requests = harness.Directory.VirtualListRequests.Count;
            var resets = view.Resets;

            await shell.LocateAsync(UserDn(target));

            await UntilSelectedAndShownAsync(list, view, target);
            await UntilIdleAsync(harness, view);
            await UntilSelectedAndShownAsync(list, view, target);
            Assert.Contains(view.ScrolledTo, r => string.Equals(r.Dn, UserDn(target), StringComparison.OrdinalIgnoreCase));
            Assert.Equal([list.SelectedItem!], view.Selected);
            Assert.Equal(0, view.ShownPlaceholders);

            // A seek and the pages around its estimate (the seek's page, its neighbours, the shown rows), each twice when
            // the DC dropped the context it was sent with - never a request per row. After a Reset while a row is selected
            // (the previous target), the view's selection walk queues the last pages it passes (see MaxRequestsPerStep).
            // None when the object's page is still cached from an earlier step (a page that selection walk read).
            Assert.InRange(harness.Directory.VirtualListRequests.Count - requests, 0, MaxRequestsPerStep(model));
            Assert.InRange(view.Resets - resets, 0, MaxResetsPerStep(model));
        }

        await AssertSettledAsync(harness, view);
        Assert.Equal(UserDn(110), list.SelectedItem!.Dn);
        Assert.InRange(view.RowToPlaceholder, 0, Estimates(model, 'B') ? view.Visible : 0);

        // Only a DC whose numbers differ is taken for one that estimates (one that only drops contexts is exact).
        Assert.Equal(model is not ("exact" or "C"), list.VirtualRows!.ServerEstimates);
    }

    /// <summary>
    /// The quick search's suggestion while another container is shown: LocateAsync navigates (NavigateAsync with the DN),
    /// the container streams, becomes virtual and the object is selected.
    /// </summary>
    [Theory]
    [MemberData(nameof(Models))]
    public async Task Locate_FromAnotherContainer_OpensTheVirtualList_AndSelectsTheObject(string model)
    {
        var (harness, shell, list, view) = await OpenAsync(model, It);
        Assert.False(list.IsVirtual);

        await shell.LocateAsync(UserDn(110));

        await UntilAsync(view, () => list.IsVirtual);
        await UntilSelectedAndShownAsync(list, view, 110);
        await UntilIdleAsync(harness, view);
        await UntilSelectedAndShownAsync(list, view, 110);
        Assert.Equal(Masowe, list.Location!.BaseDn);
        Assert.Contains(view.ScrolledTo, r => string.Equals(r.Dn, UserDn(110), StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, view.ShownPlaceholders);
        Assert.InRange(harness.Directory.VirtualListRequests.Count, 2, (DropsContexts(model) ? 2 : 1) * 10);
        await AssertSettledAsync(harness, view);
        Assert.InRange(view.Resets, 0, MaxResetsPerStep(model));
    }

    /// <summary>The suggestion clicked in the shell's quick search, the owner's exact path (typing, the suggestion list, the click).</summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("A")]
    [InlineData("A'+B+C")]
    public async Task QuickSearchSuggestion_SelectsThePersonInTheVirtualList(string model)
    {
        var (harness, shell, list, view) = await OpenAsync(model);
        view.Click(list.VirtualRows![5]);

        shell.SearchText = UserName(93);
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await shell.PendingSearch;
        var suggestion = Assert.Single(shell.SearchSuggestions, s => string.Equals(s.Dn, UserDn(93), StringComparison.OrdinalIgnoreCase));
        await shell.OpenSuggestionCommand.ExecuteAsync(suggestion);

        await UntilSelectedAndShownAsync(list, view, 93);
        await AssertSettledAsync(harness, view);
        await UntilSelectedAndShownAsync(list, view, 93);
        Assert.Equal(0, view.ShownPlaceholders);
    }

    /// <summary>
    /// An object that is not in the list (deleted meanwhile): the operator is told. On a DC whose numbers are estimates the
    /// locate also reads the window anchored on the object's sort value (one more request each for the seek's entry - it
    /// lies between two windows of A' - and for the object) before it says so. Every request is counted once the list
    /// has settled, with the app's cache (<see cref="AppCache"/>): the seek, item 0's page (the seek's count is one lower
    /// than the list's, so the view gets a Reset and reads item 0 again), the seek's page and its two neighbours, and the
    /// anchored windows - exactly, whichever of the view and the DC's answers comes first.
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("A")]
    [InlineData("A'")]
    public async Task Locate_OfAnObjectTheListDoesNotShow_SaysSo(string model)
    {
        var (harness, shell, list, view) = await OpenAsync(model, cachedPages: AppCache);
        harness.Directory.Remove(UserDn(30));

        var requests = harness.Directory.VirtualListRequests.Count;
        await shell.LocateAsync(UserDn(30));

        await UntilAsync(view, () => list.Status.Current.Kind == PageStatusKind.Attention);
        Assert.Contains(UserName(30), list.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("List.Status.NotFoundInList", list.Status.Current.Log.Key);
        Assert.NotEqual(UserDn(30), list.SelectedItem?.Dn);
        await AssertSettledAsync(harness, view);
        var made = harness.Directory.VirtualListRequests.Skip(requests).ToList();
        var anchored = made.Count(r => r.Window.BeforeCount > 0);
        Assert.Equal(model switch { "exact" => 0, "A" => 1, _ => 2 }, anchored);
        Assert.Equal(5 + anchored, made.Count);
    }

    /// <summary>
    /// A list sorted by a column many objects share a value of (description "Wspólny" for users 0-99, rows 20-119 of
    /// the list): the locate reads on while the last row read still has the value - the object deep in the run is found
    /// (64: row 84, five pages past the seek's) - and when the run goes on past what it reads (95: row 115), the status line
    /// says that the object could not be shown, not that it is not in the list. On a DC that positions windows
    /// approximately (A') the anchored window holds only the run's first page: the same. Only an object whose value's run
    /// ended within the rows read is not in the list (a removed one).
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("A'")]
    public async Task Locate_InALongRunOfEqualSortValues_ReadsOn_AndNeverClaimsAnObjectIsMissing(string model)
    {
        var (harness, shell, list, view) = await OpenSortedByDescriptionAsync(model, i => i < 100 ? "Wspólny" : $"Opis {i:0000}");

        var requests = harness.Directory.VirtualListRequests.Count;
        await shell.LocateAsync(UserDn(64));
        await UntilSelectedAndShownAsync(list, view, 64);
        Assert.InRange(harness.Directory.VirtualListRequests.Count - requests, 1, 1 + 3 + VirtualRowList.MaxSeekBackPages + 2);

        await shell.LocateAsync(UserDn(95));
        await UntilAsync(view, () => list.Status.Current.Kind == PageStatusKind.Attention);
        Assert.Equal("List.Status.NotLocatedInList", list.Status.Current.Log.Key);
        Assert.Contains(UserName(95), list.Status.Current.Message, StringComparison.Ordinal);
        Assert.Contains(list.HeaderFor(Attr.Description), list.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(UserDn(64), list.SelectedItem?.Dn);

        harness.Directory.Remove(UserDn(103));
        await shell.LocateAsync(UserDn(103));
        await UntilAsync(view, () => list.Status.Current.Log.Key == "List.Status.NotFoundInList");
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// An object without a value in the sort column (user 31 has no description, the list is sorted by description
    /// descending): there is nothing to seek, so the status line says that the object could not be shown and why - not
    /// that it is not in the list, which it is.
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("A")]
    public async Task Locate_OfAnObjectWithoutTheSortValue_SaysItCouldNotBeShown(string model)
    {
        var (harness, shell, list, view) = await OpenSortedByDescriptionAsync(model, i => i == 31 ? null : $"Opis {i:0000}", descending: true);

        await shell.LocateAsync(UserDn(31));

        await UntilAsync(view, () => list.Status.Current.Kind == PageStatusKind.Attention);
        Assert.Equal("List.Status.NotLocatedInList", list.Status.Current.Log.Key);
        Assert.Contains(UserName(31), list.Status.Current.Message, StringComparison.Ordinal);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// Model A': a DC that positions offset windows only approximately leaves objects between two pages - the window asked
    /// at 30 starts at 32 (rows 30 and 31 are on no page), the window asked at 110 ends before the last rows (A'-), the
    /// window asked at 0 starts at 1 (A'0), or windows skip more than a page (A'15). The quick search's locate of such an
    /// object - right at a page boundary, the first or the last row - reads one window anchored on it, puts its page where
    /// the server reports the object and selects it; with every model combined (A'+B+C) too. Also on a DC whose windows
    /// look exact (A'r, A'r-, drift-: full windows that report the offset asked): the seek's entry on none of the pages
    /// around the position it reported, or reported at or past the count, shows that the DC estimates. A row was selected before
    /// (the view's selection walk runs on every Reset). The rows of a cached page that the anchored window replaces get
    /// Replace notifications - one Reset at most, when the count changed - and memory stays bounded.
    /// </summary>
    [Theory]
    [InlineData("A'", "30,31,0,119,75")]
    [InlineData("A'-", "118,119,0,29")]
    [InlineData("A'0", "0,9,119")]
    [InlineData("A'15", "37,30,44,29")]
    [InlineData("A'+B+C", "30,31,0,119,118,60")]
    [InlineData("A'r", "30,31,0,119,75")]
    [InlineData("A'r-", "119,117,118,0,60")]
    [InlineData("drift-", "119,118,116,0,61,30")]
    public async Task Locate_OfAnObjectBetweenTwoWindows_PutsItWhereTheServerReportsIt_AndSelectsIt(string model, string targets)
    {
        var (harness, shell, list, view) = await OpenAsync(model);
        var rows = list.VirtualRows!;
        view.Click(rows[5]);
        var events = new List<NotifyCollectionChangedAction>();
        rows.CollectionChanged += (_, e) => events.Add(e.Action);
        var anchoredLocates = 0;
        foreach (var target in targets.Split(',').Select(t => int.Parse(t, CultureInfo.InvariantCulture)))
        {
            var requests = harness.Directory.VirtualListRequests.Count;
            var resets = events.Count(a => a == NotifyCollectionChangedAction.Reset);

            await shell.LocateAsync(UserDn(target));

            await UntilSelectedAndShownAsync(list, view, target);
            await UntilIdleAsync(harness, view);
            await UntilSelectedAndShownAsync(list, view, target);
            Assert.NotEqual("List.Status.NotFoundInList", list.Status.Current.Log.Key);
            Assert.Equal([list.SelectedItem!], view.Selected);
            Assert.Equal(0, view.ShownPlaceholders);
            var index = rows.IndexOf(list.SelectedItem);
            Assert.Equal(UserName(target), rows.GetLoaded(index)?.Name);

            // The seek, the pages around its estimate and at most two anchored windows (the seek's entry, the object).
            var made = harness.Directory.VirtualListRequests.Skip(requests).ToList();
            var anchored = made.Count(r => r.Window.BeforeCount > 0);
            Assert.InRange(anchored, 0, 2);
            Assert.All(made.Where(r => r.Window.BeforeCount > 0), r => Assert.Equal((rows.PageSize - 1, rows.PageSize, true), (r.Window.BeforeCount, r.Window.Count, r.Window.SeekValue is not null)));
            anchoredLocates += anchored > 0 ? 1 : 0;
            Assert.InRange(made.Count, 0, MaxRequestsPerStep(model) + 2);
            Assert.InRange(events.Count(a => a == NotifyCollectionChangedAction.Reset) - resets, 0, MaxResetsPerStep(model) + 1);
            Assert.InRange(rows.CachedPageCount, 1, rows.MaxCachedPages);
            Assert.InRange(rows.PlaceholderCount, 0, rows.MaxPlaceholders);
        }

        // The objects between two windows were placed by an anchored window, the others found on the pages read by offset.
        Assert.True(anchoredLocates > 0);
        Assert.Contains(NotifyCollectionChangedAction.Replace, events);
        await AssertSettledAsync(harness, view);
        Assert.Equal(UserDn(int.Parse(targets.Split(',')[^1], CultureInfo.InvariantCulture)), list.SelectedItem!.Dn);
    }

    /// <summary>
    /// The anchored window replaces the rows of the page the view shows: one Replace per row that changed (the view swaps
    /// the shown rows, nothing turns back into "Loading…"), no Reset; the rows of the page are the objects around the
    /// located one in the list order, and a later page read by offset still lands where it was asked.
    /// </summary>
    [Fact]
    public async Task Anchor_OnTheShownPage_ReplacesItsRows_WithoutAReset()
    {
        var (harness, shell, list, view) = await OpenAsync("A'");
        var rows = list.VirtualRows!;
        view.ScrollTo(30);
        await UntilAsync(view, () => view.Shown.Count == view.Visible && view.ShownPlaceholders == 0);
        Assert.Equal(UserName(32), view.Shown[30].Name);
        var shownBefore = view.Shown[30];
        var events = new List<NotifyCollectionChangedEventArgs>();
        rows.CollectionChanged += (_, e) => events.Add(e);
        await UntilIdleAsync(harness, view);
        var requests = harness.Directory.VirtualListRequests.Count;

        await shell.LocateAsync(UserDn(31));

        await UntilSelectedAndShownAsync(list, view, 31);
        Assert.Equal(31, rows.IndexOf(list.SelectedItem));
        Assert.DoesNotContain(events, e => e.Action != NotifyCollectionChangedAction.Replace);
        Assert.Equal(Enumerable.Range(30, 10), events.Select(e => e.NewStartingIndex).Order());
        Assert.Contains(events, e => ReferenceEquals(e.OldItems![0], shownBefore));
        Assert.Equal(Enumerable.Range(30, 10).Select(UserName), Enumerable.Range(30, 10).Select(i => rows.GetLoaded(i)?.Name));
        Assert.Equal(Enumerable.Range(30, view.Visible).Select(UserName), view.Shown.OrderBy(s => s.Key).Select(s => s.Value.Name));
        Assert.Equal(0, view.RowToPlaceholder);
        Assert.Equal(0, view.Resets);
        var anchored = Assert.Single(harness.Directory.VirtualListRequests.Skip(requests), r => r.Window.BeforeCount > 0);
        Assert.Equal(UserName(31), anchored.Window.SeekValue, ignoreCase: true);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// The operator edits the object the locate placed between two windows (A'): each live update re-reads its page around
    /// the object again - read by offset, the DC would answer the rows after the gap there, which looks like a change - so
    /// the rows are updated in place, without a Reset, and the object stays selected where it is.
    /// </summary>
    [Theory]
    [InlineData("A'")]
    [InlineData("A'+B+C")]
    public async Task LiveUpdate_OfAnObjectPlacedByAnAnchoredWindow_UpdatesItInPlace(string model)
    {
        var (harness, shell, list, view) = await OpenAsync(model, watch: true);
        var rows = list.VirtualRows!;
        await shell.LocateAsync(UserDn(31));
        await UntilSelectedAndShownAsync(list, view, 31);
        var located = list.SelectedItem!;
        var index = rows.IndexOf(located);
        await AssertSettledAsync(harness, view);
        var resets = view.Resets;

        for (var k = 0; k < 3; k++)
        {
            var requests = harness.Directory.VirtualListRequests.Count;
            harness.Directory.Put(WithAttribute(harness.Directory.Find(UserDn(31))!, Attr.Description, $"Nowy opis {k} – kadry"));
            harness.Directory.RaiseChange(UserDn(31));
            harness.Time.Advance(TimeSpan.FromMilliseconds(500));

            await UntilAsync(view, () => located[Attr.Description] == $"Nowy opis {k} – kadry");
            Assert.Contains(harness.Directory.VirtualListRequests.Skip(requests), r => r.Window.BeforeCount > 0);
        }

        await AssertSettledAsync(harness, view);
        Assert.Equal(resets, view.Resets);
        Assert.Same(located, list.SelectedItem);
        Assert.Equal(index, rows.IndexOf(located));
        Assert.True(view.Shows(UserDn(31)));
    }

    /// <summary>Type-to-find of an object between two windows of A' places it by the anchored window, as the locate does.</summary>
    [Theory]
    [InlineData("A'")]
    [InlineData("A'+B+C")]
    public async Task TypeToFind_OfAnObjectBetweenTwoWindows_SelectsIt(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model);

        Assert.True(await list.FindByPrefixAsync(UserName(31)));
        Assert.Equal(UserDn(31), list.SelectedItem!.Dn);
        Assert.True(await list.FindByPrefixAsync(UserName(30)));
        Assert.Equal(UserDn(30), list.SelectedItem!.Dn);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// Type-to-find of a prefix that matches nothing, whose seek lands between two windows of A' (on "Użytkownik 0031",
    /// the first entry after "Użytkownik 0030x"; the view shows the page asked at 30, which starts at 32): the answer is
    /// false and the shown rows stay - the window anchored on the seek's entry holds no match for the walk back, so it is
    /// not placed (no Replace, no Reset, the seam does not move).
    /// </summary>
    [Fact]
    public async Task TypeToFind_OfAPrefixThatMatchesNothing_LeavesTheRowsAsTheyAre()
    {
        var (harness, _, list, view) = await OpenAsync("A'");
        var rows = list.VirtualRows!;
        view.ScrollTo(30);
        await UntilAsync(view, () => view.Shown.Count == view.Visible && view.ShownPlaceholders == 0);
        var shown = view.Shown.OrderBy(s => s.Key).Select(s => s.Value.Name).ToList();
        Assert.Equal(UserName(32), shown[0]);
        var events = new List<NotifyCollectionChangedAction>();
        void OnChanged(object? sender, NotifyCollectionChangedEventArgs e) => events.Add(e.Action);
        rows.CollectionChanged += OnChanged;
        await UntilIdleAsync(harness, view);
        var requests = harness.Directory.VirtualListRequests.Count;

        Assert.False(await list.FindByPrefixAsync("Użytkownik 0030x"));

        rows.CollectionChanged -= OnChanged;
        Assert.Empty(events);
        Assert.InRange(harness.Directory.VirtualListRequests.Skip(requests).Count(r => r.Window.BeforeCount > 0), 0, 1);
        view.ScrollTo(30);
        await UntilAsync(view, () => view.Shown.Count == view.Visible && view.ShownPlaceholders == 0);
        Assert.Equal(shown, view.Shown.OrderBy(s => s.Key).Select(s => s.Value.Name));
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// Where the anchored window goes (<see cref="VirtualRowList.AnchorAsync"/>): the object at its reported position on a
    /// full page of the entries around it - from the start of the list when the window holds fewer entries before the
    /// object than asked, ending with the last entry when fewer follow it -, a page past the count extends it, and a
    /// window smaller than a page is the whole list. Never on a list that trusts the DC.
    /// </summary>
    [Theory]
    [InlineData("start", 0, 0)]
    [InlineData("start", 4, 4)]
    [InlineData("middle", 64, 64)]
    [InlineData("end", 117, 117)]
    [InlineData("end", 119, 119)]
    [InlineData("reported+3", 64, 67)]
    [InlineData("reported+3", 119, 119)]
    [InlineData("equal", 27, 27)]
    [InlineData("equal", 29, 29)]
    [InlineData("low", 119, 119)]
    [InlineData("small", 3, 3)]
    [InlineData("end-known", 119, 118)]
    [InlineData("end-known", 115, 114)]
    public async Task Anchor_PutsTheObjectAtItsReportedPosition(string model, int target, int expected)
    {
        var users = model == "small" ? 6 : Users;
        var dc = new VirtualListDcModel
        {
            // Offset windows start one entry late (the list estimates from the first window on).
            Positioning = (_, start, total) => Math.Min(start + 1, total - 1),
            ReportedPosition = model switch
            {
                "reported+3" => (w, start, _) => w.SeekValue is null ? start : start + 3,
                "end-known" => (w, start, _) => w.SeekValue is null ? start : start + 2,
                _ => null,
            },
            // "low": the first window's count is 25 too low, the server's later estimates are right (the list keeps its count).
            ContentCount = model switch
            {
                "low" => (w, _, total) => w.SeekValue is null && w.Offset == 0 ? total - 25 : total,
                "small" => (_, _, total) => total + 3,
                _ => null,
            },
        };
        var rows = Scripted(users, dc, sortValue: model == "equal" ? i => $"Grupa {i / 20:00}" : null);
        Assert.True(rows.ServerEstimates);
        if (model == "end-known")
        {
            // The last page read by offset starts one entry late and holds 9 entries: the list ends at 119 (row 0 is on
            // no page). Positions the server reports for seeks are two too high.
            await rows.EnsureLoadedAsync(rows.Count - 1);
            Assert.Equal(Users - 1, rows.Count);
        }
        var countBefore = rows.Count;
        var events = new List<NotifyCollectionChangedAction>();
        rows.CollectionChanged += (_, e) => events.Add(e.Action);

        var (index, _) = await rows.AnchorAsync(model == "equal" ? $"Grupa {target / 20:00}" : UserName(target), UserDn(target));

        Assert.Equal(expected, index);
        Assert.Equal(UserName(target), rows.GetLoaded(expected)?.Name);
        var page = expected / rows.PageSize;
        var stored = Enumerable.Range(page * rows.PageSize, rows.PageSize).Select(rows.GetLoaded).TakeWhile(r => r is not null).Select(r => r!.Name).ToList();
        var first = target - (expected - (page * rows.PageSize));
        Assert.Equal(Enumerable.Range(first, stored.Count).Select(UserName), stored);
        switch (model)
        {
            case "small":
                Assert.Equal(users, rows.Count);
                Assert.Equal([NotifyCollectionChangedAction.Reset], events);
                break;
            case "low":
                Assert.Equal(Users, rows.Count);
                Assert.Equal([NotifyCollectionChangedAction.Reset], events);
                break;
            case "end-known":
                // The answer ends the list: its last entry is the list's last row, not two rows past it.
                Assert.Equal(Users - 1, rows.Count);
                Assert.Equal(rows.PageSize - 1, stored.Count);
                Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, events);
                break;
            default:
                Assert.Equal(countBefore, rows.Count);
                Assert.Equal(rows.PageSize, stored.Count);
                Assert.DoesNotContain(NotifyCollectionChangedAction.Reset, events);
                break;
        }

        // Not in the window: null, nothing read past it; a list that trusts the DC never anchors.
        Assert.Null((await rows.AnchorAsync(UserName(50), $"CN=Nieznany,{Masowe}")).Index);
        var exact = Scripted(users, dc: null);
        Assert.False(exact.ServerEstimates);
        Assert.Null((await exact.AnchorAsync(UserName(target), UserDn(target))).Index);
    }

    /// <summary>Type-to-find seeks on the server; the row is found by the DN of the entry the server positioned on.</summary>
    [Theory]
    [MemberData(nameof(Models))]
    public async Task TypeToFind_SelectsTheFirstMatch(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model);

        Assert.True(await list.FindByPrefixAsync("użytkownik 0077"));
        Assert.Equal(UserDn(77), list.SelectedItem!.Dn);
        Assert.True(await list.FindByPrefixAsync("Użytkownik 011"));
        Assert.Equal(UserDn(110), list.SelectedItem!.Dn);
        Assert.False(await list.FindByPrefixAsync("Zenon"));
        Assert.Equal(UserDn(110), list.SelectedItem!.Dn);

        // Descending: the matching block lies before the seek target and is walked back.
        await list.SortAsync(list.Columns.Single(c => c.Attribute == Attr.Name));
        Assert.True(list.IsVirtual);
        Assert.True(await list.FindByPrefixAsync("Użytkownik 004"));
        Assert.Equal(UserDn(49), list.SelectedItem!.Dn);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// The list's own quick filter runs on the server - a new virtual list of the matches. A hundred of them (users 0-99),
    /// so the rows from which the models' DCs estimate are in it: scrolled to the middle and to the end, the list ends
    /// at the last match without "Loading…" rows, holds only matches and nothing keeps reading. Then one match alone, then
    /// the whole container again.
    /// </summary>
    [Theory]
    [MemberData(nameof(Models))]
    public async Task QuickFilter_OnTheServer_ShowsTheMatches(string model)
    {
        const int Matches = 100;
        var (harness, _, list, view) = await OpenAsync(model);

        list.QuickFilterText = "Użytkownik 00";
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await list.ServerFilterRun;
        await list.CurrentLoad;
        await UntilAsync(view, () => list.IsVirtual && list.VirtualRows?.Count < Users && view.Shows(UserDn(0)) && view.ShownPlaceholders == 0);
        var rows = list.VirtualRows!;
        foreach (var top in new[] { 45, 62 })
        {
            view.ScrollTo(top);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);
        }

        for (var i = 0; i < 3; i++)
        {
            view.ScrollTo(int.MaxValue);
            await UntilIdleAsync(harness, view);
        }

        Assert.Same(rows, list.VirtualRows);
        Assert.InRange(rows.Count, Matches - 2, Matches);
        Assert.Equal(rows.Count, list.LoadedCount);
        Assert.Equal(0, view.ShownPlaceholders);
        Assert.Equal(rows.Count - 1, view.Shown.Keys.Max());
        Assert.All(rows.LoadedRows, r => Assert.StartsWith("Użytkownik 00", r.Name, StringComparison.Ordinal));
        await AssertSettledAsync(harness, view);

        list.QuickFilterText = "0042";
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await list.ServerFilterRun;
        await list.CurrentLoad;
        await UntilAsync(view, () => list.VirtualRows?.Count == 1 && view.Shows(UserDn(42)));
        Assert.Equal(UserName(42), list.VirtualRows![0].Name);

        list.QuickFilterText = string.Empty;
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await list.ServerFilterRun;
        await list.CurrentLoad;
        await UntilAsync(view, () => list.VirtualRows?.Count == Users && view.Shows(UserDn(0)) && view.ShownPlaceholders == 0);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>A window whose reported position differs from the offset asked is stored where it was asked, without a Reset.</summary>
    [Theory]
    [InlineData("A")]
    [InlineData("A-")]
    [InlineData("A0")]
    [InlineData("A'")]
    public async Task Page_WithAnEstimatedPosition_IsShownWhereItWasAsked_WithoutAReset(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model);
        view.ScrollTo(90);

        await UntilAsync(view, () => view.Shown.Count == view.Visible && view.ShownPlaceholders == 0);

        var shift = model == "A'" ? 2 : 0;
        Assert.Equal(UserName(95 + shift), list.VirtualRows![95].Name);
        Assert.Equal(0, view.Resets);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// Content counts that differ by position: the view shows rows 90-97 and, after a Reset, reads item 0 again (WPF's
    /// currency) - the list settles instead of dropping one page for the other.
    /// </summary>
    [Fact]
    public async Task CountEstimates_ThatDifferByPosition_Settle()
    {
        var (harness, _, list, view) = await OpenAsync("B");
        var before = harness.Directory.VirtualListRequests.Count;
        view.ScrollTo(90);

        await AssertSettledAsync(harness, view);

        Assert.InRange(harness.Directory.VirtualListRequests.Count - before, 1, 4);
        Assert.InRange(view.Resets, 0, 1);
        Assert.Equal(0, view.ShownPlaceholders);
        Assert.Equal(UserName(95), list.VirtualRows![95].Name);
    }

    /// <summary>
    /// The end of the list: a count estimate higher than the real number, or a last window that starts later or earlier
    /// than asked, leaves no row "Loading…" for good.
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("B")]
    [InlineData("B+3")]
    [InlineData("A'")]
    [InlineData("A'-")]
    [InlineData("A0")]
    public async Task TheEndOfTheList_HasNoEndlessPlaceholders(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model);

        // The operator drags the scroll thumb to the end, and again once the list knows where it ends.
        for (var i = 0; i < 3; i++)
        {
            view.ScrollTo(int.MaxValue);
            await UntilIdleAsync(harness, view);
        }

        var rows = list.VirtualRows!;
        Assert.Equal(0, view.ShownPlaceholders);
        Assert.Equal(rows.Count - 1, view.Shown.Keys.Max());
        Assert.False(rows[rows.Count - 1].IsPlaceholder);
        Assert.InRange(rows.Count, Users - 2, Users);
        Assert.Equal(rows.Count, list.LoadedCount);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// A seek after the DC dropped the list's server context (other lists evicted it, a timeout) is sent again without
    /// it, once - like a page read - on the list's own session.
    /// </summary>
    [Fact]
    public async Task Seek_SeeksAgainWithoutTheContext_WhenTheServerDroppedIt()
    {
        var dc = new VirtualListDcModel();
        var (harness, _, list, _) = await OpenAsync(dc);
        var rows = list.VirtualRows!;
        dc.ForgetContexts();
        var before = harness.Directory.VirtualListRequests.Count;

        Assert.Equal(93, await rows.SeekAsync("Użytkownik 0093"));

        Assert.Equal(UserName(93), rows.GetLoaded(93)?.Name);
        var seeks = harness.Directory.VirtualListRequests.Skip(before).Where(r => r.Window.SeekValue is not null).ToList();
        Assert.Equal(2, seeks.Count);
        Assert.NotNull(seeks[0].Window.ContextId);
        Assert.Null(seeks[1].Window.ContextId);
        Assert.Equal(1, dc.RejectedContexts);
    }

    /// <summary>The locate and type-to-find over a DC that drops every context it hands out (each request is retried once).</summary>
    [Fact]
    public async Task LocateAndTypeToFind_WorkWhenTheServerKeepsNoContext()
    {
        var dc = new VirtualListDcModel { KeptContexts = 0, IgnoresUnknownContext = true };
        var (harness, shell, list, view) = await OpenAsync(dc);

        await shell.LocateAsync(UserDn(93));
        await UntilSelectedAndShownAsync(list, view, 93);
        Assert.True(await list.FindByPrefixAsync("Użytkownik 0012"));
        Assert.Equal(UserDn(12), list.SelectedItem!.Dn);
        Assert.True(dc.RejectedContexts > 0);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// Exact DC: an object added before the shown rows while no live update reported it is found by the next page read
    /// (its count differs): one Reset, the rows after it move by one, and nothing loops.
    /// </summary>
    [Fact]
    public async Task Exact_ACountChangeFoundByAPageRead_ResetsOnce()
    {
        var (harness, _, list, view) = await OpenAsync("exact");
        harness.Directory.Put(User($"CN=Użytkownik 0000a,{Masowe}", "user0000a"));

        view.ScrollTo(55);
        await UntilAsync(view, () => list.VirtualRows!.Count == Users + 1 && view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);

        Assert.Equal(1, view.Resets);
        Assert.Equal(UserName(55), list.VirtualRows![56].Name);
        Assert.Equal("Użytkownik 0000a", list.VirtualRows[1].Name);
        Assert.Equal(Users + 1, list.LoadedCount);
        Assert.False(list.VirtualRows.ServerEstimates);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// Exact DC, no live updates: objects added one after the other before the shown rows, each found by a page read. The
    /// first three count changes reset the view as before; the fourth makes this list stop trusting the counts (more than
    /// <see cref="VirtualRowList.MaxCountChanges"/> between two refreshes look like a DC whose counts are estimates - the
    /// documented trade-off). Its rows stay right (an exact DC's windows are), the count follows once the end of the list
    /// is shown, and the next list of the session (F5) trusts the DC again: counts alone never mark the session.
    /// </summary>
    [Fact]
    public async Task Exact_ManyAddsFoundByPageReads_KeepTheRowsRight_AndTheNextListTrustsTheDc()
    {
        var (harness, _, list, view) = await OpenAsync("exact");
        var rows = list.VirtualRows!;
        for (var k = 1; k <= 5; k++)
        {
            // "Użytkownik 0000b" … sort right after "Użytkownik 0000": row i (past the added ones) is user i - k.
            harness.Directory.Put(User($"CN=Użytkownik 0000{(char)('a' + k)},{Masowe}", $"user0000{(char)('a' + k)}"));
            var top = 20 + (k * 20);
            view.ScrollTo(top);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible && view.Shows(UserDn(top + 2 - k)));
            Assert.Equal(UserName(top + 2 - k), rows.GetLoaded(top + 2)?.Name);
        }

        Assert.True(rows.ServerEstimates);
        Assert.False(rows.WindowsShowEstimates);
        view.ScrollTo(int.MaxValue);
        await UntilAsync(view, () => rows.Count == Users + 5 && view.ShownPlaceholders == 0 && view.Shows(UserDn(Users - 1)));
        await AssertSettledAsync(harness, view);

        await list.RefreshAsync();
        Assert.NotSame(rows, list.VirtualRows);
        Assert.False(list.VirtualRows!.ServerEstimates);
        Assert.Equal(Users + 5, list.VirtualRows.Count);
    }

    /// <summary>
    /// A new list of the same session (F5) knows that the DC estimates when a window showed it (here a position reported
    /// one higher from row 90): it does not take the count estimate that differs from row 50 on for a content change
    /// again, as the first list did before it saw the window.
    /// </summary>
    [Fact]
    public async Task Reload_OfASessionWhoseWindowsShowedEstimates_KnowsItFromTheStart()
    {
        var (harness, _, list, view) = await OpenAsync(new VirtualListDcModel
        {
            ReportedPosition = (_, start, _) => start >= 90 ? start + 1 : start,
            ContentCount = (_, start, total) => start >= 50 ? total + 1 : total,
        });
        view.ScrollTo(50);
        await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible && view.Shows(UserDn(53)));
        Assert.InRange(view.Resets, 1, 2);
        Assert.False(list.VirtualRows!.WindowsShowEstimates);
        view.ScrollTo(90);
        await UntilAsync(view, () => list.VirtualRows!.WindowsShowEstimates && view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);

        await list.RefreshAsync();
        var rows = list.VirtualRows!;
        Assert.True(rows.ServerEstimates);
        await UntilIdleAsync(harness, view);
        var resets = view.Resets;
        foreach (var top in new[] { 50, 90 })
        {
            view.ScrollTo(top);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible && view.Shows(UserDn(top + 3)));
        }

        Assert.Equal(resets, view.Resets);
        Assert.Equal(Users, rows.Count);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// Counts alone do not mark the session: an object added and removed again on an exact DC while no live update reported
    /// it (both found by page reads) may make that list stop trusting the counts - counts that go back and forth look like
    /// an estimating DC's -, but the next list (F5) trusts them again: a count change found by a page read resets the view
    /// as before. A DC whose counts are estimates but whose windows are exact (B): the next list starts trusting it too and
    /// sees the counts go back and forth again (a Reset or two).
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("B")]
    public async Task Reload_AfterCountsOnly_TrustsTheDcAgain(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model);
        var added = $"CN=Użytkownik 0000a,{Masowe}";
        harness.Directory.Put(User(added, "user0000a"));
        view.ScrollTo(40);
        await UntilIdleAsync(harness, view);
        harness.Directory.Remove(added);
        view.ScrollTo(80);
        await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible && view.Shows(UserDn(83)));
        Assert.False(list.VirtualRows!.WindowsShowEstimates);

        await list.RefreshAsync();
        var rows = list.VirtualRows!;
        Assert.False(rows.ServerEstimates);
        await UntilAsync(view, () => view.ShownPlaceholders == 0);
        await UntilIdleAsync(harness, view);
        var resets = view.Resets;

        if (model == "B")
        {
            foreach (var top in new[] { 0, 80 })
            {
                view.ScrollTo(top);
                await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible && view.Shows(UserDn(top + 3)));
            }

            // The count is the server's estimate (one too high from row 50 on) until the end of the list is shown.
            Assert.InRange(view.Resets - resets, 0, 2);
            Assert.InRange(rows.Count, Users, Users + 1);
            await AssertSettledAsync(harness, view);
            return;
        }

        harness.Directory.Put(User(added, "user0000a"));
        view.ScrollTo(30);
        await UntilAsync(view, () => rows.Count == Users + 1 && view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);
        Assert.Equal(resets + 1, view.Resets);
        Assert.Equal(UserName(30), rows[31].Name);
        Assert.False(rows.ServerEstimates);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// The live update of an attribute re-reads the shown pages: the rows are updated in place without a Reset - also on
    /// a DC whose reported positions are estimates (a position that differs is not a content change).
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("A")]
    [InlineData("A-")]
    [InlineData("A0")]
    [InlineData("A'")]
    [InlineData("C")]
    public async Task LiveUpdate_OfAnAttribute_UpdatesTheShownRowsInPlace(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model, watch: true);
        view.ScrollTo(90);
        await UntilAsync(view, () => view.Shown.Count == view.Visible && view.ShownPlaceholders == 0);
        var shown = view.Shown[93];
        view.Click(shown);
        await UntilIdleAsync(harness, view);
        var resets = view.Resets;

        harness.Directory.Put(WithAttribute(harness.Directory.Find(shown.Dn)!, Attr.Description, "Nowy opis – księgowość"));
        harness.Directory.RaiseChange(shown.Dn);
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));

        await UntilAsync(view, () => shown[Attr.Description] == "Nowy opis – księgowość");
        Assert.Equal(resets, view.Resets);
        Assert.Same(shown, list.VirtualRows![93]);
        Assert.Same(shown, list.SelectedItem);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// A live update that moved objects (one added before the shown rows): one Reset, the rows are right and the selected
    /// row is selected again by DN (the same row object).
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("A")]
    [InlineData("A'")]
    public async Task LiveUpdate_ThatMovedObjects_ResetsOnce_AndKeepsTheSelection(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model, watch: true);
        view.ScrollTo(90);
        await UntilAsync(view, () => view.Shown.Count == view.Visible && view.ShownPlaceholders == 0);
        var selected = view.Shown[93];
        view.Click(selected);
        var expected = list.VirtualRows!.IndexOf(selected) + 1;
        await UntilIdleAsync(harness, view);
        var resets = view.Resets;

        var added = $"CN=Użytkownik 0000a,{Masowe}";
        harness.Directory.Put(User(added, "user0000a"));
        harness.Directory.RaiseChange(added);
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));

        await UntilAsync(view, () => list.VirtualRows!.IndexOf(selected) == expected && view.ShownPlaceholders == 0);
        Assert.Equal(resets + 1, view.Resets);
        Assert.Same(selected, list.SelectedItem);
        Assert.Equal([selected], view.Selected);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>A live update of an object removed before the shown rows: one Reset, the list is one shorter, the rows move up.</summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("A")]
    [InlineData("A'")]
    public async Task LiveUpdate_ThatRemovedAnObject_ShowsTheListWithoutIt(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model, watch: true);
        view.ScrollTo(90);
        await UntilAsync(view, () => view.Shown.Count == view.Visible && view.ShownPlaceholders == 0);
        var selected = view.Shown[93];
        view.Click(selected);
        var expected = list.VirtualRows!.IndexOf(selected) - 1;
        await UntilIdleAsync(harness, view);
        var resets = view.Resets;

        harness.Directory.Remove(UserDn(10));
        harness.Directory.RaiseChange(UserDn(10));
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));

        await UntilAsync(view, () => list.VirtualRows!.Count == Users - 1 && list.VirtualRows.IndexOf(selected) == expected && view.ShownPlaceholders == 0);
        Assert.Equal(resets + 1, view.Resets);
        Assert.Equal(-1, list.VirtualRows!.IndexOfDn(UserDn(10)));
        Assert.Same(selected, list.SelectedItem);
        Assert.Equal(Users - 1, list.LoadedCount);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// A live update's refresh starts while the locate's seek is on its way and ends after it: the refresh drops the
    /// seek's answer (an older generation), the object stays pending and the refresh selects it when it ends - the
    /// status line does not say that an object the list holds was not found.
    /// </summary>
    [Theory]
    [InlineData("exact")]
    [InlineData("A")]
    public async Task Locate_SupersededByARefresh_IsSelectedWhenTheRefreshEnds(string model)
    {
        var (harness, shell, list, view) = await OpenAsync(model, watch: true);
        var seek = new TaskCompletionSource();
        var refresh = new TaskCompletionSource();

        // The refresh reads without a server context; the seek and the view's page reads carry one.
        harness.Directory.HoldVirtualList = w => w.SeekValue is not null ? seek.Task : w.ContextId is null ? refresh.Task : null;
        await shell.LocateAsync(UserDn(93));
        await UntilAsync(view, () => harness.Directory.VirtualListRequests.Any(r => r.Window.SeekValue is not null));
        var shown = UserDn(2);
        harness.Directory.Put(WithAttribute(harness.Directory.Find(shown)!, Attr.Description, "Nowy opis – księgowość"));
        harness.Directory.RaiseChange(shown);
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await UntilAsync(view, () => harness.Directory.VirtualListRequests.Any(r => r.Window.SeekValue is null && r.Window.ContextId is null && r.Window.Offset == 0));

        seek.SetResult();

        // The seek's answer is taken (only the refresh's held read is on its way): the locate is superseded.
        var rows = list.VirtualRows!;
        await UntilAsync(view, () => rows.RequestsInFlight == 1 && rows.Idle.IsCompleted && rows.PendingPages.Count == 0);
        Assert.NotEqual("List.Status.NotFoundInList", list.Status.Current.Log.Key);
        harness.Directory.HoldVirtualList = null;
        refresh.SetResult();

        await UntilSelectedAndShownAsync(list, view, 93);
        Assert.NotEqual("List.Status.NotFoundInList", list.Status.Current.Log.Key);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>A locate whose seek or page read fails (the DC is busy) shows the read error - not that the object is not in the list.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Locate_WhoseReadFails_ShowsTheReadError(bool seekFails)
    {
        var (harness, shell, list, view) = await OpenAsync("A");
        harness.Directory.FailVirtualList = (_, w) => (seekFails ? w.SeekValue is not null : w.SeekValue is null && w.Offset == 90)
            ? new DirectoryException(DirectoryErrorKind.Busy, "The server is busy.")
            : null;

        await shell.LocateAsync(UserDn(93));

        await UntilAsync(view, () => list.Status.Current.Kind == PageStatusKind.Error);
        Assert.Equal("List.Status.ReadFailed", list.Status.Current.Log.Key);
        Assert.NotEqual(UserDn(93), list.SelectedItem?.Dn);
        harness.Directory.FailVirtualList = null;
        await UntilIdleAsync(harness, view);
        Assert.Equal("List.Status.ReadFailed", list.Status.Current.Log.Key);
    }

    /// <summary>
    /// The end of the list when the server's count is off and every window but the last is right - a count one or a few
    /// too high, a count too low (the list grows a row past a full window until a window shows the end), and AD's last
    /// entry for an offset past the end, read before the page that holds it: after the operator pressed End (a few times,
    /// as the list grows) the list ends after the last object, shows no object twice and no "Loading…" row, and the
    /// objects near the end can be located.
    /// </summary>
    [Theory]
    [InlineData("count+1", 125)]
    [InlineData("count+1", 120)]
    [InlineData("count+4", 123)]
    [InlineData("count-25", 120)]
    [InlineData("count-25", 123)]
    [InlineData("A0+count+1", 120)]
    [InlineData("A0+count+5", 120)]
    [InlineData("A0+count-15", 120)]
    [InlineData("A0+count-15", 127)]
    public async Task TheEndOfTheList_IsWhereTheObjectsEnd_WhenTheCountIsOff(string model, int users)
    {
        var by = int.Parse(model[(model.IndexOf("count", StringComparison.Ordinal) + 5)..], CultureInfo.InvariantCulture);
        var (harness, shell, list, view) = await OpenAsync(
            new VirtualListDcModel
            {
                ReportedPosition = model.StartsWith("A0", StringComparison.Ordinal) ? (_, start, _) => start + 1 : null,
                ContentCount = (_, _, total) => total + by,
            },
            users: users);

        for (var i = 0; i < 6; i++)
        {
            view.ScrollTo(int.MaxValue);
            await UntilIdleAsync(harness, view);
        }

        var rows = list.VirtualRows!;
        Assert.Equal(users, rows.Count);
        Assert.Equal(users, list.LoadedCount);
        Assert.Equal(0, view.ShownPlaceholders);
        Assert.Equal(UserName(users - 1), rows[users - 1].Name);
        var keys = rows.LoadedRows.Select(r => r.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        await AssertSettledAsync(harness, view);

        foreach (var target in new[] { users - 5, users - 1 })
        {
            await shell.LocateAsync(UserDn(target));
            await UntilSelectedAndShownAsync(list, view, target);
        }

        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// The end of a list whose count estimate is far too high - twice the objects, or a quarter more - on a DC that
    /// answers a window asked past the end of the list with its last entry and reports the offset asked ("x2", "x1.25"),
    /// a position as far off as its count ("scaled") or the entry's real position ("x2-real"): the operator presses End or
    /// drags the thumb far down, also with a row selected whose page left the cache. The list finds where its windows end
    /// before the view gets a Reset: one Reset, a bounded number of reads, the last object on the last row, the
    /// selection kept. Taken as it is, an answer reported at the offset asked or past it ends the list one row after that
    /// offset, the view - clamped to that end - asks the page before it, and the end moves down a page per Reset: forty
    /// Resets here, fifty on the owner's container with a count twice too high (round 2 of the review).
    /// </summary>
    [Theory]
    [InlineData("x2", "end", false)]
    [InlineData("x2", "drag", false)]
    [InlineData("x1.25", "end", false)]
    [InlineData("scaled", "end", false)]
    [InlineData("x2-real", "end", false)]
    [InlineData("x2", "end", true)]
    [InlineData("x2", "drag", true)]
    public async Task TheEndOfTheList_BehindACountFarTooHigh_IsFoundWithOneReset(string model, string how, bool rowSelected)
    {
        const int users = 400;
        static int Asked(VirtualListRequest window, int start, int total) => window.SeekValue is null ? window.Offset : start;
        var dc = model switch
        {
            "x2" => new VirtualListDcModel { ContentCount = (_, _, total) => total * 2, ReportedPosition = Asked },
            "x1.25" => new VirtualListDcModel { ContentCount = (_, _, total) => total * 5 / 4, ReportedPosition = Asked },
            "scaled" => new VirtualListDcModel { ContentCount = (_, _, total) => total * 2, ReportedPosition = (_, start, _) => start * 2 },
            "x2-real" => new VirtualListDcModel { ContentCount = (_, _, total) => total * 2 },
            _ => throw new ArgumentOutOfRangeException(nameof(model), model, null),
        };
        var (harness, _, list, view) = await OpenAsync(dc, users: users);
        var rows = list.VirtualRows!;
        if (rowSelected)
        {
            view.Click(rows[3]);
            foreach (var top in new[] { 40, 80, 120, 160 })
            {
                view.ScrollTo(top);
                await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);
            }
        }

        var counts = new List<int>();
        rows.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                counts.Add(rows.Count);
            }
        };
        await UntilIdleAsync(harness, view);
        var requests = harness.Directory.VirtualListRequests.Count;

        view.ScrollTo(how == "end" ? int.MaxValue : rows.Count * 4 / 5);

        await UntilAsync(view, () => rows.Count == users && view.Shows(UserDn(users - 1)) && view.ShownPlaceholders == 0);
        await AssertSettledAsync(harness, view);
        var used = harness.Directory.VirtualListRequests.Count - requests;
        var trace = $"Resets at counts [{string.Join(", ", counts)}], {used} requests";
        Assert.True(counts.Count == 1, trace);
        Assert.True(used <= (rowSelected ? 20 : 12), trace);
        var (index, row) = view.Shown.MaxBy(s => s.Key);
        Assert.Equal((users - 1, UserName(users - 1)), (index, row.Name));
        var keys = rows.LoadedRows.Select(r => r.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        if (rowSelected)
        {
            Assert.Equal(UserDn(3), list.SelectedItem?.Dn);
        }
    }

    /// <summary>
    /// A DC whose offset windows start earlier the further down the list (a fifteenth of the offset, reported as asked;
    /// seeks exact), 125 objects: the last full window ends three objects before the last one, and the window past it
    /// answers AD's last entry. The list reads the tail by value - the entries after the full window's last one up to that
    /// entry - and ends with them: scrolled through the end, every object is shown (some twice where windows overlap),
    /// the last row is the last object. The tail stays when its page left the cache and is read again, and a live update
    /// at the end changes no position - no Reset either way. Before, the three objects were on no page (round 2).
    /// </summary>
    [Fact]
    public async Task TheEndOfTheList_OnADcWhoseWindowsStartEarlierDownTheList_ShowsTheLastObjects()
    {
        const int users = 125;
        var (harness, _, list, view) = await OpenAsync(
            new VirtualListDcModel
            {
                Positioning = (_, start, _) => start - (start / 15),
                ReportedPosition = (w, start, _) => w.SeekValue is null ? w.Offset : start,
            },
            watch: true,
            users: users);
        var rows = list.VirtualRows!;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var top = 80; top < rows.Count; top += view.Visible / 2)
        {
            view.ScrollTo(top);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count > 0);
            seen.UnionWith(view.Shown.Values.Select(r => r.Name));
        }

        await AssertSettledAsync(harness, view);
        var count = rows.Count;
        var missing = Enumerable.Range(80, users - 80).Select(UserName).Where(name => !seen.Contains(name)).ToList();
        Assert.True(missing.Count == 0, $"Never shown: {string.Join(", ", missing)}.");
        Assert.Equal(UserName(users - 1), rows[count - 1].Name);

        // The tail's page leaves the cache and is read again: the same end, without a Reset.
        foreach (var top in new[] { 0, 40 })
        {
            view.ScrollTo(top);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);
        }

        await UntilIdleAsync(harness, view);
        var resets = view.Resets;
        view.ScrollTo(int.MaxValue);
        await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shows(UserDn(users - 1)));
        await AssertSettledAsync(harness, view);
        Assert.Equal(count, rows.Count);
        Assert.Equal(resets, view.Resets);
        Assert.Equal(UserName(users - 1), rows[count - 1].Name);

        // A live update of the last object while the view shows the end: updated in place.
        var last = rows[count - 1];
        harness.Directory.Put(WithAttribute(harness.Directory.Find(UserDn(users - 1))!, Attr.Description, "opis"));
        harness.Directory.RaiseChange(UserDn(users - 1));
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await UntilAsync(view, () => last[Attr.Description] == "opis");
        await AssertSettledAsync(harness, view);
        Assert.Equal(count, rows.Count);
        Assert.Equal(resets, view.Resets);
    }

    /// <summary>
    /// The Windows UI test's scenario (<c>NavigationTrackTests</c>, the owner's report): 300 users in pages of 50, the
    /// twelve cached pages of the app, positions reported one higher from row 60 on, windows asked from row 150 on
    /// starting two entries later (offset reads end the list at 298), a count one higher from row 200 on; a row is
    /// selected and person 275 near the end is located. The seek's count (301) is taken for a change while the list still
    /// trusts the DC, and the Reset's selection walk (its row's page was dropped) queues the last pages - among them the
    /// page past the real end (offset 300). Its answer - AD's last entry, or Samba's none - may come after the window
    /// asked at 250 ended the list at 298: a list that knows where it ends does not move the count back out (a Reset each
    /// way, two "Loading…" rows at the end), whatever the view's size. Two Resets (301, 298) - also without a row selected
    /// (nothing reads past the end then); with Samba's empty answer read before the window that shows the end, one more
    /// (300: the empty window ends the list there first).
    /// </summary>
    [Theory]
    [InlineData(true, false, 10)]
    [InlineData(true, false, 20)]
    [InlineData(true, false, 30)]
    [InlineData(true, true, 10)]
    [InlineData(true, true, 20)]
    [InlineData(true, true, 30)]
    [InlineData(false, false, 20)]
    public async Task Locate_NearTheEnd_NeverMovesAKnownEndBackOut(bool rowSelected, bool emptyPastTheEnd, int visible)
    {
        var harness = await TestHarness.ConnectedAsync(bulkUsers: 300);
        harness.Directory.VirtualListDc = new VirtualListDcModel
        {
            ReportedPosition = (_, start, _) => start >= 60 ? start + 1 : start,
            Positioning = VirtualListDcModel.ShiftedFrom(150, 2),
            ContentCount = (_, start, total) => start >= 200 ? total + 1 : total,
            EmptyPastTheEnd = emptyPastTheEnd,
        };
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var list = shell.SelectedDocument!;
        list.VirtualThreshold = 100;
        list.VirtualPageSize = 50;
        var view = new ListViewEmulator(list, visible);
        await shell.NavigateAsync(ListLocation.ForContainer(Masowe));
        await UntilAsync(view, () => list.IsVirtual && view.Shown.Count == visible && view.ShownPlaceholders == 0);
        await UntilIdleAsync(harness, view);
        var rows = list.VirtualRows!;
        if (rowSelected)
        {
            view.Click(rows[5]);
        }

        var counts = new List<int>();
        rows.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Reset)
            {
                counts.Add(rows.Count);
            }
        };
        var requests = harness.Directory.VirtualListRequests.Count;

        await shell.LocateAsync(UserDn(275));

        await UntilSelectedAndShownAsync(list, view, 275);
        await AssertSettledAsync(harness, view);
        var made = harness.Directory.VirtualListRequests.Skip(requests)
            .Select(r => r.Window.SeekValue is null ? $"{r.Window.Offset}" : $"seek-{r.Window.BeforeCount}");
        var trace = $"Resets at counts [{string.Join(", ", counts)}], requests [{string.Join(", ", made)}]";
        Assert.True(counts.Count > 0 && counts[0] == 301, trace);
        Assert.True(counts.Zip(counts.Skip(1)).All(p => p.Second <= p.First), trace);
        Assert.Equal(298, rows.Count);
        Assert.InRange(counts.Count, 2, emptyPastTheEnd ? 3 : 2);
        Assert.Equal(UserDn(275), list.SelectedItem!.Dn);
        Assert.Equal(UserName(275), rows[rows.IndexOf(list.SelectedItem)].Name);
    }

    /// <summary>The list's quick filter on the server with a count estimate two higher than the matches: only the match, no "Loading…" rows.</summary>
    [Fact]
    public async Task QuickFilter_WithACountEstimateTooHigh_ShowsOnlyTheMatch()
    {
        var (harness, _, list, view) = await OpenAsync(new VirtualListDcModel { ContentCount = (_, _, total) => total + 2 });

        list.QuickFilterText = "0042";
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await list.ServerFilterRun;
        await list.CurrentLoad;

        await UntilAsync(view, () => list.VirtualRows?.Count == 1 && view.Shows(UserDn(42)));
        Assert.Equal(1, list.LoadedCount);
        Assert.Equal(0, view.ShownPlaceholders);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// A Reset that only ends the list (an estimating DC's count was too high) keeps every row where it was: the selection,
    /// whose page left the cache, is restored without scrolling the view back to it.
    /// </summary>
    [Fact]
    public async Task EndOfTheList_FoundWhileScrolledAway_DoesNotScrollBackToTheSelection()
    {
        var (harness, _, list, view) = await OpenAsync(new VirtualListDcModel { ReportedPosition = (_, start, _) => start + 1, ContentCount = (_, _, total) => total + 5 });
        var selected = list.VirtualRows![3];
        view.Click(selected);
        foreach (var top in new[] { 30, 50, 70, 90 })
        {
            view.ScrollTo(top);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);
        }

        var scrolled = view.ScrolledTo.Count;
        view.ScrollTo(int.MaxValue);
        await UntilAsync(view, () => list.VirtualRows!.Count == Users && view.ShownPlaceholders == 0 && list.SelectedItem?.Dn == UserDn(3));

        await AssertSettledAsync(harness, view);
        Assert.Equal(scrolled, view.ScrolledTo.Count);
        Assert.True(view.Top > 100, $"The view went back to row {view.Top}.");
        Assert.Equal(UserDn(3), list.SelectedItem!.Dn);
    }

    /// <summary>
    /// A DC whose count differs from request to request while the windows are right, the view at the top: the live update
    /// of an attribute asks the window once more when the count differs, sees the count change again and stops taking it
    /// for a content change - the rows are updated in place, not one Reset per live update.
    /// </summary>
    [Fact]
    public async Task LiveUpdates_OnADcWhoseCountChangesByRequest_UpdateInPlace()
    {
        var answers = 0;
        var (harness, _, list, view) = await OpenAsync(
            new VirtualListDcModel { ContentCount = (_, _, total) => total + (Interlocked.Increment(ref answers) % 2) },
            watch: true);
        var selected = list.VirtualRows![3];
        view.Click(selected);
        var resets = view.Resets;
        var shown = view.Shown[2];

        for (var k = 0; k < 6; k++)
        {
            harness.Directory.Put(WithAttribute(harness.Directory.Find(shown.Dn)!, Attr.Description, $"opis {k}"));
            harness.Directory.RaiseChange(shown.Dn);
            harness.Time.Advance(TimeSpan.FromMilliseconds(500));
            await UntilAsync(view, () => shown[Attr.Description] == $"opis {k}");
        }

        Assert.InRange(view.Resets - resets, 0, 1);
        Assert.True(list.VirtualRows!.ServerEstimates);
        Assert.Same(selected, list.SelectedItem);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// A live update that adds an object while the view shows the end of the list - after the last object ("after") or
    /// before every shown row ("before") - on a DC that reports positions one higher ("A") or a count twice too high with
    /// the offsets as asked ("x2"), with a last page of one row (121 objects) or two (122): right after the refresh, while
    /// the last page is still cached, the list is one longer and its end shows the last objects, the added one too; and
    /// every object near the end is on a row. Before (final review of the fix), a last page of one row was read by value
    /// and anchored on that row - the tail read of a DC whose windows end before the last objects, although none were
    /// missing - and its refresh kept it at one row: the object added after it was on no row until the page left the
    /// cache or F5. An object added before shifted the refreshed last window by a row: its first entry, the last row of
    /// the page before it in the cache from before the refresh, was taken for AD's answer past the end and placed there -
    /// the count did not grow and that object was on no row.
    /// </summary>
    [Theory]
    [InlineData("A", 121, "after")]
    [InlineData("A", 122, "after")]
    [InlineData("x2", 121, "after")]
    [InlineData("x2", 122, "after")]
    [InlineData("exact", 121, "after")]
    [InlineData("A", 121, "before")]
    [InlineData("A", 122, "before")]
    [InlineData("x2", 121, "before")]
    [InlineData("x2", 122, "before")]
    [InlineData("exact", 121, "before")]
    public async Task LiveUpdate_ThatAddsAnObject_WhileTheEndIsShown_ShowsEveryObject(string model, int users, string where)
    {
        var (harness, _, list, view) = await OpenAsync(EndDc(model), watch: true, users: users);
        var rows = list.VirtualRows!;
        view.ScrollTo(int.MaxValue);
        await UntilAsync(view, () => rows.Count == users && view.Shows(UserDn(users - 1)) && view.ShownPlaceholders == 0);
        await AssertSettledAsync(harness, view);
        var requests = harness.Directory.VirtualListRequests.Count;

        var added = where == "after" ? $"CN=Użytkownik 9999,{Masowe}" : $"CN=Użytkownik 0000ą,{Masowe}";
        harness.Directory.Put(User(added, where == "after" ? "user9999" : "user0000a"));
        harness.Directory.RaiseChange(added);
        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await UntilAsync(view, () => harness.Directory.VirtualListRequests.Count > requests);
        await AssertSettledAsync(harness, view);

        // Right after the refresh: the end's page was re-read and is still cached - no page read shows the object.
        requests = harness.Directory.VirtualListRequests.Count;
        view.ScrollTo(int.MaxValue);
        await UntilIdleAsync(harness, view);
        var last = Enumerable.Range(users - 5, 5).Select(UserDn).Concat(where == "after" ? [added] : []).ToList();
        var trace = $"count {rows.Count} (expected {users + 1}), the end shows rows {view.Shown.Keys.Min()}-{view.Shown.Keys.Max()}, "
            + $"not shown: {string.Join(", ", last.Where(dn => !view.Shows(dn)))}";
        Assert.True(rows.Count == users + 1 && last.All(view.Shows), trace);
        Assert.Equal(requests, harness.Directory.VirtualListRequests.Count);
        Assert.Equal(where == "after" ? added : UserDn(users - 1), rows[rows.Count - 1].Dn);

        // Every object near the end is on a row (pages read again by offset as the view scrolls).
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var top = rows.Count - 40; top < rows.Count; top += view.Visible / 2)
        {
            view.ScrollTo(top);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count > 0);
            seen.UnionWith(view.Shown.Values.Select(r => r.Dn));
        }

        var missing = Enumerable.Range(users - 35, 35).Select(UserDn).Concat(where == "after" ? [added] : []).Where(dn => !seen.Contains(dn)).ToList();
        Assert.True(missing.Count == 0, $"Never shown: {string.Join(", ", missing)}.");
        Assert.Equal(users + 1, rows.Count);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// A live update that removes objects while the view shows the end of the list - the last object ("last", a last page
    /// of one row: 121 objects), the last two ("last2", the whole last page of 122) or the first ("first", 121: every row
    /// moves up by one and the last page lies past the new end) - under A, a count twice too high with the offsets as
    /// asked (x2) and an exact DC: right after the refresh, while the last page is still cached, the list is shorter by
    /// as many objects, every row at the end shows the object of its index (none twice) and the last row is the last
    /// object. The re-read page past the new end gets AD's last entry, a row of the page before it, and is placed by the
    /// refresh's own windows. Before (review of the fix), "first" showed the last object twice with the count one too
    /// high - the rows cached before the refresh held that entry at the offset asked -, and a fix of the add-before case
    /// that took such a window as answered did the same for "last" and "last2" (the operator's own delete too: see
    /// <see cref="OwnDelete_OfTheLastObjects_WhileTheEndIsShown_EndsTheListBeforeThem"/>).
    /// </summary>
    [Theory]
    [InlineData("A", 121, "last")]
    [InlineData("A", 122, "last2")]
    [InlineData("A", 121, "first")]
    [InlineData("x2", 121, "last")]
    [InlineData("x2", 122, "last2")]
    [InlineData("x2", 121, "first")]
    [InlineData("exact", 121, "last")]
    [InlineData("exact", 121, "first")]
    public async Task LiveUpdate_ThatRemovesObjects_WhileTheEndIsShown_ShowsEachObjectOnce(string model, int users, string which)
    {
        var (harness, _, list, view) = await OpenAsync(EndDc(model), watch: true, users: users);
        var rows = list.VirtualRows!;
        view.ScrollTo(int.MaxValue);
        await UntilAsync(view, () => rows.Count == users && view.Shows(UserDn(users - 1)) && view.ShownPlaceholders == 0);
        await AssertSettledAsync(harness, view);
        var requests = harness.Directory.VirtualListRequests.Count;

        int[] removed = which switch
        {
            "last" => [users - 1],
            "last2" => [users - 2, users - 1],
            _ => [0],
        };
        foreach (var i in removed)
        {
            harness.Directory.Remove(UserDn(i));
            harness.Directory.RaiseChange(UserDn(i));
        }

        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
        await UntilAsync(view, () => harness.Directory.VirtualListRequests.Count > requests);
        await AssertSettledAsync(harness, view);

        // Right after the refresh: the end's page was re-read and is still cached.
        view.ScrollTo(int.MaxValue);
        await UntilIdleAsync(harness, view);
        var expected = Enumerable.Range(0, users).Except(removed).Select(UserDn).ToList();
        AssertEndShows(rows, view, expected);

        // Every object near the end is on a row (pages read again by offset as the view scrolls), each on one.
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var top = rows.Count - 40; top < rows.Count; top += view.Visible / 2)
        {
            view.ScrollTo(top);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count > 0);
            foreach (var (index, row) in view.Shown)
            {
                Assert.True(seen.TryAdd(row.Dn, index) || seen[row.Dn] == index, $"{row.Name} on rows {seen[row.Dn]} and {index}.");
            }
        }

        var missing = expected.TakeLast(35).Where(dn => !seen.ContainsKey(dn)).ToList();
        Assert.True(missing.Count == 0, $"Never shown: {string.Join(", ", missing)}.");
        Assert.Equal(expected.Count, rows.Count);
        await AssertSettledAsync(harness, view);
    }

    /// <summary>
    /// The operator's own delete of the last objects - the last one of 401, the last two of 402 (a last page of one row,
    /// or of two at the end of a full page) - while the view shows the end of the list, at the program's page size and
    /// cache: the list re-reads its shown pages (<see cref="ObjectListViewModel.RefreshObjectsAsync"/>), and under A, a
    /// count twice too high (x2) and an exact DC it ends before them, with every row at the end showing the object of its
    /// index. The re-read last page gets AD's last entry, the last row of the page before it. Before (review of the fix),
    /// a fix of the add-before case took that window as answered: the new last object was on two rows and the count one
    /// too high until the page left the cache or F5.
    /// </summary>
    [Theory]
    [InlineData("A", 401, 1)]
    [InlineData("A", 402, 2)]
    [InlineData("x2", 401, 1)]
    [InlineData("exact", 401, 1)]
    public async Task OwnDelete_OfTheLastObjects_WhileTheEndIsShown_EndsTheListBeforeThem(string model, int users, int removed)
    {
        var harness = await TestHarness.ConnectedAsync(bulkUsers: users);
        harness.Directory.VirtualListDc = EndDc(model);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var list = shell.SelectedDocument!;
        list.VirtualThreshold = 50;
        var view = new ListViewEmulator(list);
        await shell.NavigateAsync(ListLocation.ForContainer(Masowe));
        Assert.True(list.IsVirtual);
        var rows = list.VirtualRows!;
        Assert.Equal(VirtualRowList.DefaultPageSize, rows.PageSize);
        view.ScrollTo(int.MaxValue);
        await UntilAsync(view, () => rows.Count == users && view.Shows(UserDn(users - 1)) && view.ShownPlaceholders == 0);
        await AssertSettledAsync(harness, view);

        var gone = Enumerable.Range(users - removed, removed).Select(UserDn).ToList();
        foreach (var dn in gone)
        {
            harness.Directory.Remove(dn);
        }

        await list.RefreshObjectsAsync(gone, TestContext.Current.CancellationToken);
        view.ScrollTo(int.MaxValue);
        await UntilIdleAsync(harness, view);
        AssertEndShows(rows, view, [.. Enumerable.Range(0, users - removed).Select(UserDn)]);
        await AssertSettledAsync(harness, view);
        Assert.Equal(users - removed, rows.Count);
    }

    /// <summary>A DC whose count estimate is twice the count and whose windows report the offset asked ("x2"), else <see cref="Dc"/>.</summary>
    private static VirtualListDcModel? EndDc(string model) => model == "x2"
        ? new VirtualListDcModel { ContentCount = (_, _, total) => total * 2, ReportedPosition = (w, start, _) => w.SeekValue is null ? w.Offset : start }
        : Dc(model);

    /// <summary>The list holds <paramref name="expected"/>'s objects: its count, its last row, and each shown row at its index.</summary>
    private static void AssertEndShows(VirtualRowList rows, ListViewEmulator view, IReadOnlyList<string> expected)
    {
        var shown = view.Shown.OrderBy(p => p.Key).ToList();
        var trace = $"count {rows.Count} (expected {expected.Count}), the end shows "
            + string.Join(" | ", shown.Select(p => $"{p.Key}:{p.Value.Name}"));
        Assert.True(rows.Count == expected.Count, trace);
        Assert.True(shown.Count > 0 && shown.All(p => string.Equals(p.Value.Dn, expected[p.Key], StringComparison.OrdinalIgnoreCase)), trace);
        Assert.True(string.Equals(rows[rows.Count - 1].Dn, expected[^1], StringComparison.OrdinalIgnoreCase), trace);
    }

    private static bool Estimates(string model, char kind) => model.Contains(kind, StringComparison.Ordinal) && model != "exact";

    private static bool DropsContexts(string model) => model.Contains('C', StringComparison.Ordinal);

    /// <summary>
    /// Resets a step may cause: a count estimate taken for a change (B: until the list sees the counts go back and forth)
    /// and the end of the list found by a page the view's selection walk queued (B: the count was one too high), a last
    /// window that starts later than asked (A': the list ends earlier).
    /// </summary>
    private static int MaxResetsPerStep(string model) =>
        (model.Contains('B', StringComparison.Ordinal) ? 2 : 0) + (model == "A'" || model.StartsWith("A'+", StringComparison.Ordinal) ? 1 : 0);

    /// <summary>
    /// Requests a locate may make: the seek and the pages around its estimate and the shown rows (8), and for each Reset
    /// while a row is selected the pages the view's selection walk queues (WPF's <c>Selector.LocateSelectedItems</c> reads
    /// the items from 0 until it finds the selected row: at most <see cref="VirtualRowList.MaxPendingPages"/> wait); twice
    /// as many when the DC drops the contexts it is sent.
    /// </summary>
    private static int MaxRequestsPerStep(string model) =>
        (DropsContexts(model) ? 2 : 1) * (8 + (VirtualRowList.MaxPendingPages * MaxResetsPerStep(model)));

    private static VirtualListDcModel? Dc(string model)
    {
        static Func<VirtualListRequest, int, int, int> Reported(int from, int shift) => (_, start, _) => start >= from ? start + shift : start;
        static Func<VirtualListRequest, int, int, int> HigherCount(int by) => (_, start, total) => start >= 50 ? total + by : total;
        return model switch
        {
            "exact" => null,
            "A" => new VirtualListDcModel { ReportedPosition = Reported(30, 1) },
            "A-" => new VirtualListDcModel { ReportedPosition = Reported(30, -2) },
            "A0" => new VirtualListDcModel { ReportedPosition = Reported(0, 1) },
            "A'" => new VirtualListDcModel { Positioning = VirtualListDcModel.ShiftedFrom(30, 2) },
            "A'-" => new VirtualListDcModel { Positioning = VirtualListDcModel.ShiftedFrom(30, -2) },
            "A'0" => new VirtualListDcModel { Positioning = VirtualListDcModel.ShiftedFrom(0, 1) },
            "A'15" => new VirtualListDcModel { Positioning = VirtualListDcModel.ShiftedFrom(30, 15) },

            // Windows that look exact - full, reporting the offset asked - while positioned approximately (seeks report
            // the entry's real position): A'r - from row 30 on two later; A'r- - from row 60 on three earlier, seeks from
            // row 57 on reported three higher (the last three rows are on no page read by offset); drift- - every window
            // earlier the further down (a fifteenth), seeks reported later by as much, past the count near the end.
            "A'r" => new VirtualListDcModel
            {
                Positioning = VirtualListDcModel.ShiftedFrom(30, 2),
                ReportedPosition = (w, start, _) => w.SeekValue is null ? w.Offset : start,
            },
            "A'r-" => new VirtualListDcModel
            {
                Positioning = (_, start, _) => start >= 60 ? start - 3 : start,
                ReportedPosition = (w, start, total) => w.SeekValue is null ? w.Offset : Math.Min(total - 1, start >= 57 ? start + 3 : start),
            },
            "drift-" => new VirtualListDcModel
            {
                Positioning = (_, start, _) => start - (start / 15),
                ReportedPosition = (w, start, _) => w.SeekValue is null ? w.Offset : start + (start / 15),
            },
            "B" => new VirtualListDcModel { ContentCount = HigherCount(1) },
            "B+3" => new VirtualListDcModel { ContentCount = HigherCount(3) },
            "C" => new VirtualListDcModel { KeptContexts = 0 },
            "A+B+C" => new VirtualListDcModel { ReportedPosition = Reported(30, 1), ContentCount = HigherCount(1), KeptContexts = 0, IgnoresUnknownContext = true },
            "A'+B+C" => new VirtualListDcModel
            {
                Positioning = VirtualListDcModel.ShiftedFrom(30, 2),
                ReportedPosition = Reported(60, -1),
                ContentCount = HigherCount(1),
                KeptContexts = 1,
            },
            _ => throw new ArgumentOutOfRangeException(nameof(model), model, null),
        };
    }

    private static Task<(TestHarness Harness, ShellViewModel Shell, ObjectListViewModel List, ListViewEmulator View)> OpenAsync(
        string model, string container = Masowe, bool watch = false, int cachedPages = SmallCache) =>
        OpenAsync(Dc(model), container, watch, cachedPages: cachedPages);

    /// <summary>
    /// OU=Masowe (or <paramref name="container"/>) shown by the view, as a virtual list of page size 10 that keeps
    /// <paramref name="cachedPages"/> pages: <see cref="SmallCache"/> by default, so that pages leave the cache as on a
    /// container of thousands of objects; <see cref="AppCache"/> for a test that bounds what one step reads (see there).
    /// </summary>
    private static async Task<(TestHarness Harness, ShellViewModel Shell, ObjectListViewModel List, ListViewEmulator View)> OpenAsync(
        VirtualListDcModel? dc, string container = Masowe, bool watch = false, int users = Users, int cachedPages = SmallCache)
    {
        var harness = await TestHarness.ConnectedAsync(bulkUsers: users);
        harness.Directory.VirtualListDc = dc;
        harness.Directory.SupportsWatch = watch;
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var list = shell.SelectedDocument!;
        list.VirtualThreshold = 50;
        list.VirtualPageSize = 10;
        list.VirtualMaxCachedPages = cachedPages;
        var view = new ListViewEmulator(list);
        await shell.NavigateAsync(ListLocation.ForContainer(container));
        Assert.Equal(container == Masowe, list.IsVirtual);
        await UntilIdleAsync(harness, view);
        await UntilAsync(view, () => view.ShownPlaceholders == 0);
        return (harness, shell, list, view);
    }

    /// <summary>
    /// OU=Masowe (page size 10, 3 cached pages) sorted on the server by description - <paramref name="description"/> of
    /// each user, null for none -, ascending or descending.
    /// </summary>
    private static async Task<(TestHarness Harness, ShellViewModel Shell, ObjectListViewModel List, ListViewEmulator View)> OpenSortedByDescriptionAsync(
        string model, Func<int, string?> description, bool descending = false)
    {
        var (harness, shell, list, view) = await OpenAsync(model);
        for (var i = 0; i < Users; i++)
        {
            var user = harness.Directory.Find(UserDn(i))!;
            harness.Directory.Put(description(i) is { } value ? WithAttribute(user, Attr.Description, value) : user);
        }

        var column = list.Columns.Single(c => c.Attribute == Attr.Description);
        await list.SortAsync(column);
        if (descending)
        {
            await list.SortAsync(column);
        }

        Assert.True(list.IsVirtual);
        Assert.Equal(new AdMng.Core.Directory.SortKey(Attr.Description, descending), list.LastSearch?.Sort);
        await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);
        return (harness, shell, list, view);
    }

    /// <summary>
    /// A virtual list (page size 10, 3 cached pages) over <paramref name="users"/> users of OU=Masowe sorted by
    /// <paramref name="sortValue"/> (default: the name), read through <paramref name="dc"/> - null answers exactly.
    /// </summary>
    private static VirtualRowList Scripted(int users, VirtualListDcModel? dc, Func<int, string>? sortValue = null)
    {
        var valueOf = sortValue ?? UserName;
        var all = Enumerable.Range(0, users)
            .OrderBy(valueOf, StringComparer.Ordinal)
            .ThenBy(i => i)
            .Select(i => (Value: valueOf(i), Object: User(UserDn(i), $"user{i:0000}")))
            .ToList();
        var context = new RowContext(
            new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL")),
            new AttributeFormatter(TestSchema.Create()),
            DomainPolicy.Unknown,
            DateTimeOffset.UnixEpoch);

        IReadOnlyList<DirectoryObject> Take(int start, int count) => [.. all.Skip(start).Take(count).Select(e => e.Object)];

        VirtualListPage Read(VirtualListRequest window)
        {
            var target = window.SeekValue is { } seek
                ? all.FindIndex(e => string.Compare(e.Value, seek, StringComparison.OrdinalIgnoreCase) >= 0)
                : Math.Min(window.Offset, users - 1);
            target = target < 0 ? users : target;
            if (dc is not null)
            {
                return dc.Answer(window, users, target, Take);
            }

            var first = Math.Max(0, target - window.BeforeCount);
            return new VirtualListPage(Take(first, target - first + window.Count), target, users, null);
        }

        return new VirtualRowList(
            Read(new VirtualListRequest { Count = 10 }),
            10,
            (window, _) => Task.FromResult(Read(window)),
            o => new ObjectRowViewModel(o, context),
            () => ObjectRowViewModel.CreatePlaceholder(context),
            new SynchronousUiDispatcher(),
            maxCachedPages: 3);
    }

    private static Task UntilSelectedAndShownAsync(ObjectListViewModel list, ListViewEmulator view, int target) =>
        UntilAsync(view, () => string.Equals(list.SelectedItem?.Dn, UserDn(target), StringComparison.OrdinalIgnoreCase) && view.Shows(UserDn(target)));

    /// <summary>Waits for a condition while the view runs its layout passes.</summary>
    private static async Task UntilAsync(ListViewEmulator view, Func<bool> condition, int timeoutMs = TimeoutMs)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        view.Render();
        while (!condition())
        {
            Assert.True(Environment.TickCount64 < deadline, "Condition not met in time.");
            await Task.Delay(10, TestContext.Current.CancellationToken);
            view.Render();
        }
    }

    /// <summary>
    /// Runs the view's layout passes until the list is idle (<see cref="ListViewEmulator.IsIdle"/>) and nothing was read or
    /// reset for <see cref="IdlePasses"/> passes in a row. A condition, not a pause: however late the fake DC's answers come
    /// (they run on the pool, which a loaded machine keeps waiting), what is counted after it is complete.
    /// </summary>
    private static async Task UntilIdleAsync(TestHarness harness, ListViewEmulator view, string step = "the list")
    {
        var deadline = Environment.TickCount64 + TimeoutMs;
        var last = Activity(harness, view);
        for (var idle = 0; idle < IdlePasses;)
        {
            Assert.True(Environment.TickCount64 < deadline, $"{step}: still reading or resetting ({last} requests, Resets).");
            view.Render();
            await Task.Delay(15, TestContext.Current.CancellationToken);
            var now = Activity(harness, view);
            idle = view.IsIdle && now == last ? idle + 1 : 0;
            last = now;
        }

        view.Render();
    }

    private static (int Requests, int Resets) Activity(TestHarness harness, ListViewEmulator view) =>
        (harness.Directory.VirtualListRequests.Count, view.Resets);

    /// <summary>Nothing keeps reading or resetting: once idle, the list is left alone (the view runs its passes) for a second.</summary>
    private static async Task AssertSettledAsync(TestHarness harness, ListViewEmulator view)
    {
        await UntilIdleAsync(harness, view);
        var (requests, resets) = Activity(harness, view);
        var flips = view.RowToPlaceholder;

        await view.RunAsync(TimeSpan.FromSeconds(1));

        Assert.Equal((requests, resets), Activity(harness, view));
        Assert.Equal(flips, view.RowToPlaceholder);
        Assert.Equal(0, view.ShownPlaceholders);
    }

    /// <summary>
    /// Waits until the list is idle (<see cref="UntilIdleAsync"/>), then asserts that it stays so for another 300 ms with no
    /// "Loading…" row shown - the shorter settle check of the scenario runs.
    /// </summary>
    private static async Task SettleAsync(TestHarness harness, ListViewEmulator view, string step)
    {
        await UntilIdleAsync(harness, view, step);
        var last = Activity(harness, view);

        await view.RunAsync(TimeSpan.FromMilliseconds(300));
        Assert.True(Activity(harness, view) == last, $"{step}: still reading or resetting ({last} -> {Activity(harness, view)} requests, Resets).");
        Assert.True(view.ShownPlaceholders == 0, $"{step}: {view.ShownPlaceholders} rows shown as placeholders.");
    }

    /// <summary>
    /// Randomized operator sessions against modelled DCs - a bounded subset of the adversarial suite of the review of
    /// this fix (docs/dev/phase1-navigation.md, "Tests"). Each step scrolls (to the top, the end or anywhere), locates an
    /// object (the first, the last or any - the quick search's suggestion), types to find one, changes an attribute (a live
    /// update) or clicks a row; a row is selected from the start. After every step the list settles - no reads or Resets
    /// keep coming, no "Loading…" row is shown - having read a bounded number of pages (the seek and the pages around it,
    /// and per Reset the pages the view's selection walk queues), and the object located or typed is selected and shown:
    /// also between two windows of a DC that positions them approximately and at the end of a list whose count is off.
    /// A nested class: it runs next to the other scenarios. The review's model that answers every request differently
    /// (positions and counts random per request) stays out: with this test's three cached pages and answers that come
    /// back before the view's next layout pass, the pages the selection walk queues after a Reset evict the shown last
    /// page, and each read of it ends the list elsewhere - a few more Resets in a row that WPF (layout before the answers
    /// of the network come back) with the default twelve pages does not see. Per-request counts are covered by
    /// <see cref="LiveUpdates_OnADcWhoseCountChangesByRequest_UpdateInPlace"/>.
    /// </summary>
    public sealed class Stress
    {
        [Theory]
        [InlineData("randA'", 1)]
        [InlineData("randAll", 2)]
        [InlineData("randAll", 3)]
        [InlineData("B2x", 2)]
        [InlineData("Blow", 2)]
        [InlineData("A'-5end", 3)]
        [InlineData("A'+B-drift", 1)]
        public async Task OperatorSession_SettlesAfterEveryStep_AndSelectsWhatWasSought(string model, int seed)
        {
            var (harness, shell, list, view) = await OpenAsync(StressDc(model, seed), watch: true);
            var rows = list.VirtualRows!;
            var rnd = new Random(seed * 31);
            view.Click(rows[3]);
            for (var step = 0; step < 10; step++)
            {
                var requests = harness.Directory.VirtualListRequests.Count;
                var resets = view.Resets;
                int? target = null;
                string what;
                switch (rnd.Next(0, 6))
                {
                    case 0:
                        var top = rnd.Next(0, 3) switch { 0 => 0, 1 => int.MaxValue, _ => rnd.Next(0, Users) };
                        view.ScrollTo(top);
                        what = $"scroll to {top}";
                        break;
                    case 1:
                    case 2:
                        target = rnd.Next(0, 4) switch { 0 => 0, 1 => Users - 1, _ => rnd.Next(0, Users) };
                        what = $"locate {target}";
                        await shell.LocateAsync(UserDn(target.Value));
                        break;
                    case 3:
                        target = rnd.Next(0, Users);
                        what = $"type-to-find {target}";
                        Assert.True(await list.FindByPrefixAsync(UserName(target.Value)), what);
                        break;
                    case 4:
                        var changed = UserDn(rnd.Next(0, Users));
                        harness.Directory.Put(WithAttribute(harness.Directory.Find(changed)!, Attr.Description, $"opis {step}"));
                        harness.Directory.RaiseChange(changed);
                        harness.Time.Advance(TimeSpan.FromMilliseconds(500));
                        what = $"live update of {changed}";
                        break;
                    default:
                        var shown = view.Shown.Values.Where(r => !r.IsPlaceholder).ToList();
                        view.Click(shown[rnd.Next(shown.Count)]);
                        what = $"click {list.SelectedItem?.Name}";
                        break;
                }

                what = $"{model} step {step} ({what})";
                if (target is { } sought)
                {
                    await UntilAsync(view, () => string.Equals(list.SelectedItem?.Dn, UserDn(sought), StringComparison.OrdinalIgnoreCase) && view.Shows(UserDn(sought)));
                }

                await SettleAsync(harness, view, what);
                // The seek, the pages around it, two anchored windows and the shown rows; per Reset with a row selected the
                // pages the view's selection walk queues and the selection's own locate (its seek); twice as many when the
                // DC drops the contexts it is sent.
                var used = harness.Directory.VirtualListRequests.Count - requests;
                var bound = (model == "randAll" ? 2 : 1) * (12 + ((VirtualRowList.MaxPendingPages + 1) * (view.Resets - resets)));
                Assert.True(used <= bound, $"{what}: {used} requests, {view.Resets - resets} Resets.");
                if (target is { } found)
                {
                    Assert.Equal(UserDn(found), list.SelectedItem?.Dn);
                    Assert.True(view.Shows(UserDn(found)), $"{what}: selected but not shown.");
                    Assert.NotEqual("List.Status.NotFoundInList", list.Status.Current.Log.Key);
                }

                Assert.InRange(rows.CachedPageCount, 0, rows.MaxCachedPages);
                Assert.InRange(rows.PlaceholderCount, 0, rows.MaxPlaceholders);
            }
        }

        private static int H(int x, int seed) => (int)((uint)((x * 2654435761u) ^ (uint)(seed * 40503)) % 1000u);

        /// <summary>
        /// The modelled DCs: randA' - windows start up to two entries away from the offset asked (by offset); randAll - that,
        /// reported positions and counts off by up to two (by position), one context kept, AD's or Samba's answer to a
        /// context it dropped; B2x - a count twice the real one; Blow - a count 25 too low; A'-5end - windows asked from row
        /// 90 start five entries early (the last five rows are on no page read by offset); A'+B-drift - windows start later
        /// and counts grow the further down the list.
        /// </summary>
        private static VirtualListDcModel StressDc(string model, int seed) =>
            model switch
            {
                "randA'" => new VirtualListDcModel { Positioning = (w, start, _) => w.Offset == 0 ? start : start + ((H(w.Offset, seed) % 5) - 2) },
                "randAll" => new VirtualListDcModel
                {
                    Positioning = (w, start, _) => w.Offset == 0 ? start : start + ((H(w.Offset, seed) % 5) - 2),
                    ReportedPosition = (_, start, _) => start + ((H(start + 3, seed) % 5) - 2),
                    ContentCount = (_, start, total) => total + ((H(start + 7, seed) % 5) - 2),
                    KeptContexts = 1,
                    IgnoresUnknownContext = seed % 2 == 0,
                },
                "B2x" => new VirtualListDcModel { ContentCount = (_, _, total) => total * 2 },
                "Blow" => new VirtualListDcModel { ContentCount = (_, _, total) => total - 25 },
                "A'-5end" => new VirtualListDcModel { Positioning = VirtualListDcModel.ShiftedFrom(90, -5) },
                "A'+B-drift" => new VirtualListDcModel
                {
                    Positioning = (w, start, _) => w.Offset == 0 ? start : start + (w.Offset / 40),
                    ContentCount = (_, start, total) => total + (start / 25),
                },
                _ => throw new ArgumentOutOfRangeException(nameof(model), model, null),
            };
    }

    /// <summary>
    /// The end of the list on a DC that reports positions <c>shift</c> too high from row 30 on and a count <c>over</c>
    /// too high (the windows themselves are right), the real count a multiple of the page size or not, with a
    /// type-to-find of the last object while the view goes to the end: after the operator pressed End (a few times, as the
    /// list ends) the list has exactly the objects, the last row is the last object, the rows before it are there in
    /// order (scrolled to), nothing is shown twice and nothing keeps reading. A nested class: it runs next to the other
    /// scenarios.
    /// </summary>
    public sealed class EndOfTheList
    {
        public static TheoryData<int, int, int, bool> Cases
        {
            get
            {
                var data = new TheoryData<int, int, int, bool>();
                foreach (var users in new[] { 120, 129 })
                {
                    foreach (var (shift, over) in new[] { (0, 1), (0, 25), (3, 1), (3, 9), (6, 25) })
                    {
                        data.Add(users, shift, over, false);
                        data.Add(users, shift, over, true);
                    }
                }

                return data;
            }
        }

        [Theory]
        [MemberData(nameof(Cases))]
        public async Task TheEnd_HoldsTheLastObjects_InOrder(int users, int shift, int over, bool typeToFind)
        {
            var (harness, _, list, view) = await OpenAsync(
                new VirtualListDcModel { ReportedPosition = (_, start, _) => start >= 30 ? start + shift : start, ContentCount = (_, _, total) => total + over },
                users: users);
            view.ScrollTo(40);
            await UntilIdleAsync(harness, view);
            view.ScrollTo(int.MaxValue);
            var find = typeToFind ? list.FindByPrefixAsync(UserName(users - 1)) : null;
            await UntilIdleAsync(harness, view);
            if (find is not null)
            {
                Assert.True(await find);
                Assert.Equal(UserDn(users - 1), list.SelectedItem?.Dn);
            }

            for (var i = 0; i < 3; i++)
            {
                view.ScrollTo(int.MaxValue);
                await UntilIdleAsync(harness, view);
            }

            var rows = list.VirtualRows!;
            await SettleAsync(harness, view, "the end");
            Assert.Equal(users, rows.Count);
            Assert.Equal(users, list.LoadedCount);
            Assert.Equal(UserName(users - 1), view.Shown[users - 1].Name);

            view.ScrollTo(users - 12);
            await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible);
            Assert.Equal(Enumerable.Range(users - 12, view.Visible).Select(UserName), view.Shown.OrderBy(s => s.Key).Select(s => s.Value.Name));
            var keys = rows.LoadedRows.Select(r => r.Key).ToList();
            Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
            await SettleAsync(harness, view, "the rows before the end");
        }

        /// <summary>
        /// Objects near the end that no page read by offset holds, located with a row selected while the view is at the
        /// end, each followed by a live update of the located object: the anchored page must not fight the end the
        /// offset reads showed (a page that reaches past a known end would move it out, the next offset read back -
        /// with three cached pages the selection walk then evicts the anchored page and the locate starts over, without
        /// end). Every locate selects the object, settles and reads a bounded number of pages. The DCs: windows from row
        /// 100 on four later and a count five too high; windows from row 90 on twelve later (the end-gap: offset reads end
        /// the list at 108, rows 90-101 are on no such page); seeks reported twelve higher and a count eight too low;
        /// windows from row 60 on three earlier, seeks three lower and counts that change by request.
        /// </summary>
        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(4)]
        public async Task Locate_AtTheEnd_WithARowSelected_DoesNotFightTheEnd(int variant)
        {
            var dc = variant switch
            {
                1 => new VirtualListDcModel { Positioning = VirtualListDcModel.ShiftedFrom(100, 4), ContentCount = (_, _, total) => total + 5 },
                2 => new VirtualListDcModel { Positioning = VirtualListDcModel.ShiftedFrom(90, 12) },
                3 => new VirtualListDcModel { ReportedPosition = (w, start, _) => w.SeekValue is null ? start : start + 12, ContentCount = (_, _, total) => total - 8 },
                _ => new VirtualListDcModel
                {
                    Positioning = VirtualListDcModel.ShiftedFrom(60, -3),
                    ReportedPosition = (w, start, _) => w.SeekValue is null ? start : Math.Max(0, start - 3),
                    ContentCount = (w, start, total) => total + ((w.Offset + start) % 3) - 1,
                },
            };
            var (harness, shell, list, view) = await OpenAsync(dc, watch: true);
            var rows = list.VirtualRows!;
            view.Click(rows[2]);
            foreach (var target in new[] { 119, 101, 110, 117 })
            {
                var step = $"variant {variant}, locate {target}";
                var requests = harness.Directory.VirtualListRequests.Count;
                var resets = view.Resets;
                view.ScrollTo(int.MaxValue);
                await UntilIdleAsync(harness, view, step);

                await shell.LocateAsync(UserDn(target));

                await UntilAsync(view, () => list.SelectedItem?.Dn == UserDn(target) && view.Shows(UserDn(target)));
                view.ScrollTo(int.MaxValue);
                await SettleAsync(harness, view, step);
                var used = harness.Directory.VirtualListRequests.Count - requests;
                Assert.True(used <= 12 + ((VirtualRowList.MaxPendingPages + 1) * (view.Resets - resets)) && view.Resets - resets <= 3, $"{step}: {used} requests, {view.Resets - resets} Resets.");

                // A live update of the located object while the view is at the end: its rows are updated in place.
                resets = view.Resets;
                var located = list.SelectedItem!;
                harness.Directory.Put(WithAttribute(harness.Directory.Find(UserDn(target))!, Attr.Description, $"opis {target}"));
                harness.Directory.RaiseChange(UserDn(target));
                harness.Time.Advance(TimeSpan.FromMilliseconds(500));
                await UntilAsync(view, () => located[Attr.Description] == $"opis {target}");
                await SettleAsync(harness, view, $"{step}, live update");
                Assert.True(view.Resets == resets, $"{step}, live update: {view.Resets - resets} Resets.");
            }

            Assert.InRange(rows.CachedPageCount, 1, rows.MaxCachedPages);
        }
    }
}
