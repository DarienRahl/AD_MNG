using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using AdMng.Presentation.Lists;

namespace AdMng.Presentation.Tests.TestDoubles;

/// <summary>
/// Stands in for the WPF ListView of an object list in the virtual mode - a virtualizing panel over the
/// <c>ListCollectionView</c> WPF wraps an <see cref="System.Collections.IList"/> in - so a test sees what the operator
/// sees. Use it on the test's UI thread (<c>UiThreadAttribute</c>); it reacts to the list's notifications as WPF does:
/// <list type="bullet">
/// <item>A layout pass (<see cref="Render"/>) reads the rows it shows by index; it runs after a Reset or a scroll, as WPF
/// regenerates its containers in the next layout pass (<see cref="RunAsync"/> runs passes like the window's dispatcher).</item>
/// <item>On Reset, at once (<c>ListCollectionView.RefreshOverride</c>): it looks its current item up with IndexOf and,
/// when the list no longer holds it, reads item 0 (the collection view's currency). Then, like
/// <c>Selector.OnItemsChanged</c> → <c>LocateSelectedItems(deselectMissingItems: true)</c> (every selected item's index is
/// unknown after a Reset), it walks the items with the indexer from 0 until it has found each selected item by
/// reference - through the whole list when one is gone, which hands out placeholders and queues pages on the way -, drops
/// the selected items it did not find and pushes the new selected item to the view model.</item>
/// <item>A Replace swaps one shown row and unselects the item it swapped out.</item>
/// <item>ScrollIntoView brings the row among the shown rows.</item>
/// </list>
/// It counts Resets and shown rows that turned back into placeholders ("Ładowanie…" where a name was).
/// </summary>
internal sealed class ListViewEmulator
{
    private readonly ObjectListViewModel _list;
    private readonly Dictionary<int, ObjectRowViewModel> _shown = [];
    private VirtualRowList? _rows;
    private object? _current;
    private bool _layoutPending;

    public ListViewEmulator(ObjectListViewModel list, int visible = 8)
    {
        _list = list;
        Visible = visible;
        list.PropertyChanged += OnListPropertyChanged;
        list.ScrollIntoViewRequested += (_, row) => ScrollIntoView(row);
        list.SelectedItems = Selected;
        Attach();
    }

    /// <summary>The list control's selected items (ListView.SelectedItems, bound to the view model).</summary>
    public ObservableCollection<object> Selected { get; } = [];

    /// <summary>Rows the panel shows at once.</summary>
    public int Visible { get; }

    /// <summary>Index of the first shown row.</summary>
    public int Top { get; private set; }

    public int Resets { get; private set; }

    /// <summary>Items read by the walks of the selection after Resets (<c>Selector.LocateSelectedItems</c>).</summary>
    public int SelectionWalkReads { get; private set; }

    /// <summary>Shown rows that became a placeholder again (a row that was read flipped back to "Loading…").</summary>
    public int RowToPlaceholder { get; private set; }

    /// <summary>Rows the view model asked to scroll into view.</summary>
    public List<ObjectRowViewModel> ScrolledTo { get; } = [];

    /// <summary>The rows shown at the last layout pass, by index.</summary>
    public IReadOnlyDictionary<int, ObjectRowViewModel> Shown => _shown;

    /// <summary>
    /// Nothing is on its way: the list is not loading, no request of the virtual list, no page waiting for its pump and no
    /// layout pass owed. A condition, not a pause: the fake DC's answers run on the pool and come late on a loaded machine.
    /// (A chain that waits for something else - a base read for a sort value - shows here only between its requests, so a
    /// caller waits for several idle passes in a row.)
    /// </summary>
    public bool IsIdle =>
        !_layoutPending && !_list.IsLoading && _list.CurrentLoad.IsCompleted
        && (_rows is not { } rows || (rows.RequestsInFlight == 0 && rows.Idle.IsCompleted && rows.PendingPages.Count == 0));

    /// <summary>Shown rows that are placeholders.</summary>
    public int ShownPlaceholders => _shown.Values.Count(r => r.IsPlaceholder);

    /// <summary>True when the row of this DN is shown (loaded, not a placeholder).</summary>
    public bool Shows(string dn) =>
        _shown.Values.Any(r => !r.IsPlaceholder && string.Equals(r.Dn, dn, StringComparison.OrdinalIgnoreCase));

    /// <summary>The operator scrolls: the rows from <paramref name="top"/> are shown at the next layout pass.</summary>
    public void ScrollTo(int top)
    {
        Top = Math.Max(0, top);
        _shown.Clear();
        _layoutPending = true;
    }

    /// <summary>A click on a row: the control selects it alone and pushes it to the view model.</summary>
    public void Click(ObjectRowViewModel row)
    {
        Selected.Clear();
        Selected.Add(row);
        _list.SelectedItem = row;
    }

    /// <summary>A layout pass: reads the shown rows when a Reset or a scroll asked for one.</summary>
    public void Render()
    {
        Attach();
        if (!_layoutPending || _rows is not { } rows)
        {
            return;
        }

        _layoutPending = false;
        var count = rows.Count;
        Top = Math.Max(0, Math.Min(Top, count - Visible));
        foreach (var index in _shown.Keys.Where(i => i < Top || i >= Math.Min(count, Top + Visible)).ToList())
        {
            _shown.Remove(index);
        }

        for (var i = Top; i < Math.Min(count, Top + Visible); i++)
        {
            Show(i, rows[i]);
        }
    }

    /// <summary>Layout passes every 15 ms for <paramref name="time"/>, as the window's dispatcher would run them.</summary>
    public async Task RunAsync(TimeSpan time)
    {
        var until = Environment.TickCount64 + (long)time.TotalMilliseconds;
        do
        {
            Render();
            await Task.Delay(15, TestContext.Current.CancellationToken);
        }
        while (Environment.TickCount64 < until);
        Render();
    }

    private void Attach()
    {
        var rows = _list.VirtualRows;
        if (ReferenceEquals(rows, _rows))
        {
            return;
        }

        if (_rows is not null)
        {
            _rows.CollectionChanged -= OnCollectionChanged;
        }

        _rows = rows;
        _shown.Clear();
        _current = null;
        if (rows is not null)
        {
            rows.CollectionChanged += OnCollectionChanged;

            // A new items source: the collection view makes its first item current.
            _current = rows.Count > 0 ? rows[0] : null;
            _layoutPending = true;
        }
    }

    private void OnListPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ObjectListViewModel.Rows) or nameof(ObjectListViewModel.IsVirtual))
        {
            Attach();
        }
        else if (e.PropertyName == nameof(ObjectListViewModel.SelectedItem))
        {
            // Selector.SelectedItem through the binding: that item alone is selected when the control holds it.
            var item = _list.SelectedItem;
            if (item is null)
            {
                Selected.Clear();
            }
            else if (!(Selected.Count == 1 && ReferenceEquals(Selected[0], item)) && _rows is { } rows && rows.IndexOf(item) >= 0)
            {
                Selected.Clear();
                Selected.Add(item);
            }
        }
    }

    private void ScrollIntoView(ObjectRowViewModel row)
    {
        ScrolledTo.Add(row);
        var index = _rows?.IndexOf(row) ?? -1;
        if (index >= 0 && (index < Top || index >= Top + Visible))
        {
            ScrollTo(index - (Visible / 2));
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!ReferenceEquals(sender, _rows) || _rows is not { } rows)
        {
            return;
        }

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Reset:
                Resets++;

                // ListCollectionView.RefreshOverride: the old current item, else item 0.
                if (_current is null || rows.IndexOf(_current) < 0)
                {
                    _current = rows.Count > 0 ? rows[0] : null;
                }

                // Selector.LocateSelectedItems: the items are read from 0 until every selected item is found; the ones
                // not found leave the selection.
                var unknown = Selected.ToList();
                for (var i = 0; unknown.Count > 0 && i < rows.Count; i++)
                {
                    var item = rows[i];
                    SelectionWalkReads++;
                    unknown.RemoveAll(u => ReferenceEquals(u, item));
                }

                foreach (var item in unknown)
                {
                    Selected.Remove(item);
                }

                if (_list.SelectedItem is { } selected && !Selected.Contains(selected))
                {
                    _list.SelectedItem = Selected.OfType<ObjectRowViewModel>().FirstOrDefault();
                }

                _layoutPending = true;
                break;

            case NotifyCollectionChangedAction.Replace:
                if (e.OldItems?[0] is { } old)
                {
                    if (ReferenceEquals(_current, old))
                    {
                        _current = e.NewItems?[0];
                    }

                    if (Selected.Remove(old) && ReferenceEquals(_list.SelectedItem, old))
                    {
                        _list.SelectedItem = Selected.OfType<ObjectRowViewModel>().FirstOrDefault();
                    }
                }

                if (e.NewItems?[0] is ObjectRowViewModel row && _shown.ContainsKey(e.NewStartingIndex))
                {
                    Show(e.NewStartingIndex, row);
                }

                break;
        }
    }

    private void Show(int index, ObjectRowViewModel row)
    {
        if (_shown.TryGetValue(index, out var before) && !before.IsPlaceholder && row.IsPlaceholder)
        {
            RowToPlaceholder++;
        }

        _shown[index] = row;
    }
}
