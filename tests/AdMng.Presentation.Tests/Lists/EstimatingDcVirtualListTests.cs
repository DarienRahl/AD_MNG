using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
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

    /// <summary>
    /// The modelled DCs (page size 10): "exact" (Samba); A - reports positions one higher (A-: two lower) from row 30 on,
    /// the windows are right; A0 - every reported position one higher, the first window's too; A' - windows asked from
    /// row 30 on really start two entries later (rows 30 and 31 are never shown; A'-: two earlier, so rows 28 and 29 are
    /// shown twice and the last two never); B - a content count one higher from row 50 on (seeks there too); C - keeps no
    /// server context (each request that sends one fails once); and combinations.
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
    /// reading or resetting afterwards. With a row selected beforehand, every Reset restores the selection by DN.
    /// </summary>
    [Theory]
    [MemberData(nameof(ModelsAndSelection))]
    public async Task Locate_InTheShownContainer_SelectsTheObject_WithBoundedReads(string model, bool rowSelected)
    {
        var (harness, shell, list, view) = await OpenAsync(model);
        if (rowSelected)
        {
            view.Click(list.VirtualRows![5]);
        }

        await view.RunAsync(TimeSpan.FromMilliseconds(100));
        foreach (var target in new[] { 47, 79, 110 })
        {
            var requests = harness.Directory.VirtualListRequests.Count;
            var resets = view.Resets;

            await shell.LocateAsync(UserDn(target));

            await UntilSelectedAndShownAsync(list, view, target);
            await view.RunAsync(TimeSpan.FromMilliseconds(200));
            await UntilSelectedAndShownAsync(list, view, target);
            Assert.Contains(view.ScrolledTo, r => string.Equals(r.Dn, UserDn(target), StringComparison.OrdinalIgnoreCase));
            Assert.Equal([list.SelectedItem!], view.Selected);
            Assert.Equal(0, view.ShownPlaceholders);

            // A seek and the pages around its estimate (the seek's page, its neighbours, the shown rows), each twice when
            // the DC dropped the context it was sent with - never a request per row. After a Reset while a row is selected
            // (the previous target), the view's selection walk queues the last pages it passes (see MaxRequestsPerStep).
            Assert.InRange(harness.Directory.VirtualListRequests.Count - requests, 1, MaxRequestsPerStep(model));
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
        await view.RunAsync(TimeSpan.FromMilliseconds(200));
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

    /// <summary>An object the list cannot find (deleted meanwhile, or between two windows of an approximate DC): the operator is told.</summary>
    [Theory]
    [InlineData("exact", true)]
    [InlineData("A", true)]
    [InlineData("A'", false)]
    public async Task Locate_OfAnObjectTheListDoesNotShow_SaysSo(string model, bool deleted)
    {
        // A' never shows rows 30 and 31 (the window asked at 30 starts at 32); "exact" and "A": user 30 is deleted.
        var (harness, shell, list, view) = await OpenAsync(model);
        if (deleted)
        {
            harness.Directory.Remove(UserDn(30));
        }

        var requests = harness.Directory.VirtualListRequests.Count;
        await shell.LocateAsync(UserDn(30));

        await UntilAsync(view, () => list.Status.Current.Kind == PageStatusKind.Attention);
        Assert.Contains(UserName(30), list.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("List.Status.NotFoundInList", list.Status.Current.Log.Key);
        Assert.NotEqual(UserDn(30), list.SelectedItem?.Dn);
        Assert.InRange(harness.Directory.VirtualListRequests.Count - requests, 1, 6);
        await AssertSettledAsync(harness, view);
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

    /// <summary>The list's own quick filter runs on the server (a new virtual list of the matches).</summary>
    [Theory]
    [MemberData(nameof(Models))]
    public async Task QuickFilter_OnTheServer_ShowsTheMatches(string model)
    {
        var (harness, _, list, view) = await OpenAsync(model);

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

        await view.RunAsync(TimeSpan.FromSeconds(1));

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
            await view.RunAsync(TimeSpan.FromMilliseconds(200));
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
        await view.RunAsync(TimeSpan.FromMilliseconds(200));
        harness.Directory.Remove(added);
        view.ScrollTo(80);
        await UntilAsync(view, () => view.ShownPlaceholders == 0 && view.Shown.Count == view.Visible && view.Shows(UserDn(83)));
        Assert.False(list.VirtualRows!.WindowsShowEstimates);

        await list.RefreshAsync();
        var rows = list.VirtualRows!;
        Assert.False(rows.ServerEstimates);
        await UntilAsync(view, () => view.ShownPlaceholders == 0);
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
        await view.RunAsync(TimeSpan.FromMilliseconds(200));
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
        await view.RunAsync(TimeSpan.FromMilliseconds(200));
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
        var by = int.Parse(model[(model.IndexOf("count", StringComparison.Ordinal) + 5)..], System.Globalization.CultureInfo.InvariantCulture);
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
            await view.RunAsync(TimeSpan.FromMilliseconds(150));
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

    private static Task<(TestHarness Harness, ShellViewModel Shell, ObjectListViewModel List, ListViewEmulator View)> OpenAsync(string model, string container = Masowe, bool watch = false) =>
        OpenAsync(Dc(model), container, watch);

    private static async Task<(TestHarness Harness, ShellViewModel Shell, ObjectListViewModel List, ListViewEmulator View)> OpenAsync(
        VirtualListDcModel? dc, string container = Masowe, bool watch = false, int users = Users)
    {
        var harness = await TestHarness.ConnectedAsync(bulkUsers: users);
        harness.Directory.VirtualListDc = dc;
        harness.Directory.SupportsWatch = watch;
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var list = shell.SelectedDocument!;
        list.VirtualThreshold = 50;
        list.VirtualPageSize = 10;
        list.VirtualMaxCachedPages = 3;
        var view = new ListViewEmulator(list);
        await shell.NavigateAsync(ListLocation.ForContainer(container));
        Assert.Equal(container == Masowe, list.IsVirtual);
        await view.RunAsync(TimeSpan.FromMilliseconds(50));
        await UntilAsync(view, () => view.ShownPlaceholders == 0);
        return (harness, shell, list, view);
    }

    private static Task UntilSelectedAndShownAsync(ObjectListViewModel list, ListViewEmulator view, int target) =>
        UntilAsync(view, () => string.Equals(list.SelectedItem?.Dn, UserDn(target), StringComparison.OrdinalIgnoreCase) && view.Shows(UserDn(target)));

    /// <summary>Waits for a condition while the view runs its layout passes.</summary>
    private static async Task UntilAsync(ListViewEmulator view, Func<bool> condition, int timeoutMs = 5000)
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

    /// <summary>Nothing keeps reading or resetting: the list is left alone (the view runs its passes) for a second.</summary>
    private static async Task AssertSettledAsync(TestHarness harness, ListViewEmulator view)
    {
        await view.RunAsync(TimeSpan.FromMilliseconds(200));
        var requests = harness.Directory.VirtualListRequests.Count;
        var resets = view.Resets;
        var flips = view.RowToPlaceholder;

        await view.RunAsync(TimeSpan.FromSeconds(1));

        Assert.Equal(requests, harness.Directory.VirtualListRequests.Count);
        Assert.Equal(resets, view.Resets);
        Assert.Equal(flips, view.RowToPlaceholder);
        Assert.Equal(0, view.ShownPlaceholders);
    }
}
