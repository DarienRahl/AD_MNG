using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>A row of an inventory list (<i>W katalogu</i>, <i>W folderze</i>): what the list's filters and order need.</summary>
public interface ICertificateListRow
{
    /// <summary>The certificate's state.</summary>
    CertificateState State { get; }

    /// <summary>The row is a problem (<i>Tylko problemy</i>).</summary>
    bool IsProblem { get; }

    /// <summary>Days to expiry (negative after), null without a certificate.</summary>
    int? DaysLeft { get; }

    /// <summary>The literal text filter matches the row.</summary>
    bool Matches(string filter);

    /// <summary>The language changed: the row builds its texts again.</summary>
    void RefreshTexts();
}

/// <summary>One total of an inventory list: a state and how many rows have it (a chip that filters the list to it).</summary>
public sealed class CertificateStateTotal(CertificateState state, int count, string text, bool isSelected)
{
    public CertificateState State { get; } = state;

    public int Count { get; } = count;

    /// <summary>"Wygasa: 3".</summary>
    public string Text { get; } = text;

    /// <summary>The list is filtered to this state.</summary>
    public bool IsSelected { get; } = isSelected;

    /// <summary>The state and the count only.</summary>
    public override string ToString() => $"{nameof(CertificateStateTotal)}({State}, {Count})";
}

/// <summary>
/// The list of an inventory page (docs/dev/p-certificate-services.md 3.6): the rows stream in batches (<see cref="AppendRows"/>)
/// and are put in the order of the page when the read ends (<see cref="SortRows"/>, problems first: the state, then the days
/// left); the filters – a literal text (<see cref="FilterText"/>), <i>Tylko problemy</i> (<see cref="OnlyProblems"/>) and one state
/// (<see cref="SelectedState"/>, also through a total: <see cref="ShowStateCommand"/>) – and the totals per state
/// (<see cref="Totals"/>).
/// </summary>
/// <remarks>
/// <b>What the view binds</b> besides the page base: <see cref="Rows"/> (a virtualized list; one notification per batch),
/// <see cref="SelectedRow"/>, the filter box (<see cref="FilterText"/>), <see cref="OnlyProblems"/>, the state combo box
/// (<see cref="StateOptions"/>, <see cref="SelectedState"/>), the totals as chips (<see cref="Totals"/> with
/// <see cref="ShowStateCommand"/> and the total's <c>State</c> as parameter), <see cref="ShownText"/> and <see cref="ThresholdText"/>.
/// </remarks>
/// <typeparam name="TRow">The row view model.</typeparam>
public abstract partial class CertificateListPageBase<TRow> : CertificatesPageBase
    where TRow : class, ICertificateListRow
{
    private readonly List<TRow> _all = [];

    protected CertificateListPageBase(CertificatesServices services, PkiPageKind kind, Action<PkiPageRequest>? navigate)
        : base(services, kind, navigate)
    {
        StateOptions = BuildStateOptions();
        SelectedState = StateOptions[0];
        Totals = [];
    }

    /// <summary>The rows the filters let through, in the page's order (all rows while no filter is on).</summary>
    public BulkObservableCollection<TRow> Rows { get; } = [];

    /// <summary>Every row of the last read.</summary>
    public IReadOnlyList<TRow> AllRows => _all;

    /// <summary>The selected row.</summary>
    [ObservableProperty]
    public partial TRow? SelectedRow { get; set; }

    /// <summary>The literal text filter.</summary>
    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    /// <summary><i>Tylko problemy</i>.</summary>
    [ObservableProperty]
    public partial bool OnlyProblems { get; set; }

    /// <summary>The states the list can be filtered to (the first: every state).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<CertificateState?>> StateOptions { get; private set; }

    /// <summary>The state filter. A combo box writes null back while <see cref="StateOptions"/> is replaced; the reads allow it.</summary>
    [ObservableProperty]
    public partial Option<CertificateState?> SelectedState { get; set; }

    /// <summary>The totals per state of every row (problems first).</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CertificateStateTotal> Totals { get; private set; }

    /// <summary>"pokazano 3 z 12" while a filter is on, else empty.</summary>
    [ObservableProperty]
    public partial string ShownText { get; private set; } = string.Empty;

    /// <summary>A filter is on.</summary>
    public bool IsFiltered => !string.IsNullOrWhiteSpace(FilterText) || OnlyProblems || SelectedState?.Value is not null;

    /// <summary>"„Wygasa” oznacza: w ciągu 30 dni (ustawienie)."</summary>
    public string ThresholdText => Localizer.Format(L.CertificatesInventory.Threshold, Services.WarningDays);

    /// <summary>A total was clicked: the list shows that state (the same total again: every state).</summary>
    [RelayCommand]
    private void ShowState(CertificateState? state)
    {
        var wanted = state is { } value && SelectedState?.Value == value ? null : state;
        SelectedState = StateOptions.FirstOrDefault(o => o.Value == wanted) ?? StateOptions[0];
    }

    /// <summary>Every filter off.</summary>
    [RelayCommand]
    private void ClearFilter()
    {
        FilterText = string.Empty;
        OnlyProblems = false;
        SelectedState = StateOptions[0];
    }

    /// <summary>The counts of what was read (the page's summary without the filter).</summary>
    protected abstract string CountsText();

    /// <summary>The order of the page: problems first (the state, then the days left), then the page's own order.</summary>
    protected virtual int Compare(TRow left, TRow right)
    {
        var rank = CertificateTexts.Rank(left.State).CompareTo(CertificateTexts.Rank(right.State));
        if (rank != 0)
        {
            return rank;
        }

        return (left.DaysLeft ?? int.MaxValue).CompareTo(right.DaysLeft ?? int.MaxValue);
    }

    /// <summary>The selection changed (the page refreshes its row commands).</summary>
    protected virtual void OnSelectionChanged()
    {
    }

    /// <summary>A read starts: no rows.</summary>
    protected void ClearRows()
    {
        _all.Clear();
        Rows.ReplaceAll([]);
        SelectedRow = null;
        UpdateCounts();
    }

    /// <summary>A batch arrived: the rows join the list (those the filters let through are shown at once).</summary>
    protected void AppendRows(IReadOnlyCollection<TRow> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        _all.AddRange(rows);
        Rows.AddRange(rows.Where(Passes));
        UpdateCounts();
    }

    /// <summary>The read ended: the rows in the page's order (the selection is kept).</summary>
    protected void SortRows()
    {
        var selected = SelectedRow;
        var ordered = _all.Select((row, index) => (Row: row, Index: index)).ToList();
        ordered.Sort((a, b) =>
        {
            var order = Compare(a.Row, b.Row);
            return order != 0 ? order : a.Index.CompareTo(b.Index);
        });
        _all.Clear();
        _all.AddRange(ordered.Select(o => o.Row));
        ApplyFilter();
        SelectedRow = selected is not null && Rows.Contains(selected) ? selected : null;
    }

    /// <summary>The page's summary: the counts, and what the filter shows.</summary>
    protected void UpdateCounts()
    {
        Totals = [.. _all.GroupBy(r => r.State)
            .OrderBy(g => CertificateTexts.Rank(g.Key))
            .Select(g => new CertificateStateTotal(g.Key, g.Count(), Localizer.Format(L.CertificatesInventory.StateTotal, CertificateTexts.State(Localizer, g.Key), g.Count()), SelectedState?.Value == g.Key))];
        ShownText = IsFiltered ? Localizer.Format(L.CertificatesInventory.Shown, Rows.Count, _all.Count) : string.Empty;
        SetSummary(HasLoaded || _all.Count > 0 ? string.Join(" · ", new[] { CountsText(), ShownText }.Where(t => t.Length > 0)) : string.Empty);
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        var state = SelectedState?.Value;
        StateOptions = BuildStateOptions();
        SelectedState = StateOptions.FirstOrDefault(o => o.Value == state) ?? StateOptions[0];
        foreach (var row in _all)
        {
            row.RefreshTexts();
        }

        OnPropertyChanged(nameof(ThresholdText));
        UpdateCounts();
    }

    protected override void OnSettingsChanged()
    {
        base.OnSettingsChanged();
        OnPropertyChanged(nameof(ThresholdText));
    }

    protected override void OnClear() => ClearRows();

    /// <summary>
    /// Selects the first row that <paramref name="match"/>es and shows it (the filters go off when they hide it); false when
    /// there is none.
    /// </summary>
    protected bool SelectFirst(Func<TRow, bool> match)
    {
        ArgumentNullException.ThrowIfNull(match);
        if (AllRows.FirstOrDefault(match) is not { } row)
        {
            return false;
        }

        if (!Rows.Contains(row))
        {
            ClearFilter();
        }

        SelectedRow = row;
        return true;
    }

    partial void OnFilterTextChanged(string value) => ApplyFilter();

    partial void OnOnlyProblemsChanged(bool value) => ApplyFilter();

    partial void OnSelectedStateChanged(Option<CertificateState?> value) => ApplyFilter();

    partial void OnSelectedRowChanged(TRow? value) => OnSelectionChanged();

    private bool Passes(TRow row) =>
        (!OnlyProblems || row.IsProblem)
        && (SelectedState?.Value is not { } state || row.State == state)
        && (string.IsNullOrWhiteSpace(FilterText) || row.Matches(FilterText.Trim()));

    private void ApplyFilter()
    {
        if (StateOptions is null)
        {
            // The generated setters run while the constructor sets the first values.
            return;
        }

        Rows.ReplaceAll(_all.Where(Passes).ToList());
        if (SelectedRow is not null && !Rows.Contains(SelectedRow))
        {
            SelectedRow = null;
        }

        OnPropertyChanged(nameof(IsFiltered));
        UpdateCounts();
    }

    private List<Option<CertificateState?>> BuildStateOptions() =>
    [
        new(null, Localizer[L.CertificatesInventory.AllStates]),
        .. Enum.GetValues<CertificateState>().OrderBy(CertificateTexts.Rank).Select(s => new Option<CertificateState?>(s, CertificateTexts.State(Localizer, s))),
    ];
}
