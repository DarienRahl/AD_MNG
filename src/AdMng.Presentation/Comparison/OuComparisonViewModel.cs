using System.Globalization;
using AdMng.Core.Comparison;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Formatting;
using AdMng.Core.Ldap;
using AdMng.Core.Schema;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Reports;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Comparison;

/// <summary>
/// "Compare OUs…" (design note docs/dev/p4-compare.md 3.5): the users, computers, groups, contacts and OUs of two containers
/// of the window's domain, one level or with their sub-OUs, matched by path, name and type - which are only in one, which
/// differ in the checked attributes and which are the same. Read only (rule 4: the window's pinned session); nothing is kept
/// but the checked attributes and the scope (never a DN, rule 1).
/// </summary>
/// <remarks>
/// Rows arrive in batches while the read runs; a finished result is ordered by sub-OU path and name. A stopped or failed
/// read keeps the rows found so far and says that the comparison is not complete - objects only in A are not listed then -
/// and copy and export stay off. A new run drops the old rows first; the end of the session of the window drops the result.
/// Members are UI-thread members; the read runs off the UI thread.
/// </remarks>
public sealed partial class OuComparisonViewModel : WindowViewModelBase, IHasPageStatus
{
    private const int FlushSize = 200;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(150);

    private readonly ICsvCodec _csv;
    private readonly IObjectComparisonLauncher? _launcher;
    private readonly List<OuComparisonRowViewModel> _all = [];
    private readonly int[] _counts = new int[Enum.GetValues<OuComparisonState>().Length];

    // What the rows were read with: the bases, the formatter and the schema of the session.
    private IAttributeFormatter? _formatter;
    private ISchemaCatalog? _schema;
    private string? _readA;
    private string? _readB;
    private int _generation;
    private bool _initializing = true;

    /// <param name="services">The window's services.</param>
    /// <param name="csv">The CSV writer.</param>
    /// <param name="launcher">Opens the two-object comparison of a matched row; null: not offered.</param>
    /// <param name="baseDnA">The OU of side A to start with, or null.</param>
    public OuComparisonViewModel(
        DialogServices services, ICsvCodec csv, IObjectComparisonLauncher? launcher = null, string? baseDnA = null)
        : base(services)
    {
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _launcher = launcher;
        var settings = Services.Settings.Current.Comparison;
        IncludeSubOus = settings.OuSubtree;
        ShowOnlyA = ShowOnlyB = ShowDifferent = true;
        AttributeGroups = BuildGroups(settings.OuAttributes);
        BaseDnA = baseDnA;
        _initializing = false;
        UpdateRefusal();
        UpdateSummary();
        UpdateLasting();
    }

    public override string WindowTitle => BaseDnA is null || BaseDnB is null
        ? Localizer[L.Comparison.OuTitle]
        : Localizer.Format(L.Comparison.OuWindowTitle, ColumnHeaderA, ColumnHeaderB);

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    // ---- What is compared ---------------------------------------------------------------------------------------

    /// <summary>The OU (or container) of side A.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BaseTextA), nameof(ColumnHeaderA), nameof(ColumnHeaderB), nameof(WindowTitle))]
    public partial string? BaseDnA { get; set; }

    /// <summary>The OU (or container) of side B.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BaseTextB), nameof(ColumnHeaderA), nameof(ColumnHeaderB), nameof(WindowTitle))]
    public partial string? BaseDnB { get; set; }

    /// <summary>The path of OU A, or "Not chosen".</summary>
    public string BaseTextA => PathText(BaseDnA);

    public string BaseTextB => PathText(BaseDnB);

    /// <summary>
    /// The header of the value columns of side A (CSV and copied text too): the name of the OU that was read (else chosen),
    /// with its parent's path when both OUs have the same name.
    /// </summary>
    public string ColumnHeaderA => Headers().A;

    public string ColumnHeaderB => Headers().B;

    /// <summary>The whole subtree of both OUs (default), else only the objects directly in them. Remembered.</summary>
    [ObservableProperty]
    public partial bool IncludeSubOus { get; set; }

    /// <summary>The checklist of the compared attributes, group by group. What is checked is remembered by name.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<OuAttributeGroupViewModel> AttributeGroups { get; private set; }

    /// <summary>Why the chosen OUs cannot be compared (nothing is read then), or null.</summary>
    [ObservableProperty]
    public partial string? RefusalText { get; private set; }

    // ---- The result ---------------------------------------------------------------------------------------------

    /// <summary>The rows the toggles show.</summary>
    public BulkObservableCollection<OuComparisonRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial OuComparisonRowViewModel? SelectedRow { get; set; }

    /// <summary>The differing attributes of the selected <i>different</i> row (value A, value B); empty otherwise.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AttributeComparisonRowViewModel> DetailRows { get; private set; } = [];

    /// <summary>"Differences: Jan Kowalski" above <see cref="DetailRows"/>, or null.</summary>
    public string? DetailHeader => SelectedRow is { State: OuComparisonState.Different } row
        ? Localizer.Format(L.Comparison.OuDifferences, row.Name)
        : null;

    /// <summary>The accessible name of the list of <see cref="DetailRows"/>: never null.</summary>
    public string DetailListName => DetailHeader ?? Localizer[L.Comparison.OuDifferencesOfSelection];

    /// <summary>Show the objects only in A (on).</summary>
    [ObservableProperty]
    public partial bool ShowOnlyA { get; set; }

    [ObservableProperty]
    public partial bool ShowOnlyB { get; set; }

    [ObservableProperty]
    public partial bool ShowDifferent { get; set; }

    /// <summary>Show the objects that are the same (off).</summary>
    [ObservableProperty]
    public partial bool ShowSame { get; set; }

    public int OnlyACount => _counts[(int)OuComparisonState.OnlyA];

    public int OnlyBCount => _counts[(int)OuComparisonState.OnlyB];

    public int DifferentCount => _counts[(int)OuComparisonState.Different];

    public int SameCount => _counts[(int)OuComparisonState.Same];

    /// <summary>"Only in A (3)" - the toggle; without a result, the name alone.</summary>
    /// <remarks>
    /// Which objects are only in A is known when B was read to its end, so a running, stopped or failed read has no
    /// number here (a "0" would look like an answer).
    /// </remarks>
    public string OnlyAText => HasResult ? ToggleText(L.Comparison.StateOnlyA, OnlyACount) : Localizer[L.Comparison.StateOnlyA];

    public string OnlyBText => ToggleText(L.Comparison.StateOnlyB, OnlyBCount);

    public string DifferentText => ToggleText(L.Comparison.StateDifferent, DifferentCount);

    public string SameText => ToggleText(L.Comparison.StateSame, SameCount);

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>A comparison ran to the end.</summary>
    [ObservableProperty]
    public partial bool HasResult { get; private set; }

    /// <summary>A stopped or failed read: the rows are those found so far.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IncompleteMessage))]
    public partial bool IsIncomplete { get; private set; }

    /// <summary>The note above an incomplete result, or null.</summary>
    public string? IncompleteMessage => IsIncomplete ? Localizer[L.Comparison.OuIncomplete] : null;

    /// <summary>
    /// "Only in A: 2; only in B: 1; …" - also the status line at rest. Of an incomplete result: that it is not complete,
    /// with what was found and no number of the objects only in A.
    /// </summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    public string EmptyMessage =>
        Rows.Count > 0 || IsBusy || IsSessionEnded || Session is null || IsDisposed ? string.Empty
        : HasResult && _all.Count == 0 ? Localizer[L.Comparison.OuNothing]
        : HasResult || IsIncomplete ? (_all.Count == 0 ? string.Empty : Localizer[L.Comparison.OuAllHidden])
        : Localizer[L.Comparison.OuNotRead];

    /// <summary>The comparison of two objects can be opened from a matched row (the host has the window).</summary>
    public bool IsOpenPairAvailable => _launcher is not null;

    /// <summary>Counts only: no name or DN.</summary>
    public override string ToString() => $"OuComparison ({Rows.Count} of {_all.Count} rows)";

    // ---- Commands -----------------------------------------------------------------------------------------------

    private bool CanPickBase() => !IsBusy && !IsSessionEnded && Session is not null;

    [RelayCommand(CanExecute = nameof(CanPickBase))]
    private async Task ChooseAAsync()
    {
        if (await PickAsync(BaseDnA).ConfigureAwait(true) is { } dn)
        {
            BaseDnA = dn;
        }
    }

    [RelayCommand(CanExecute = nameof(CanPickBase))]
    private async Task ChooseBAsync()
    {
        if (await PickAsync(BaseDnB ?? BaseDnA).ConfigureAwait(true) is { } dn)
        {
            BaseDnB = dn;
        }
    }

    private bool CanCompare() => CanPickBase() && BaseDnA is not null && BaseDnB is not null && RefusalText is null;

    /// <summary>
    /// "Compare": reads both OUs and streams the rows ("Stop" keeps what was found and marks the comparison incomplete).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCompare), IncludeCancelCommand = true)]
    private async Task CompareAsync(CancellationToken cancellationToken)
    {
        if (!CanCompare() || Session is not { } session || BaseDnA is not { } baseA || BaseDnB is not { } baseB)
        {
            return;
        }

        var request = new OuComparisonRequest
        {
            BaseDnA = baseA,
            BaseDnB = baseB,
            IncludeSubOus = IncludeSubOus,
            Attributes = CheckedAttributes(),
            PageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000),
        };
        Drop();
        _readA = baseA;
        _readB = baseB;
        _formatter = Services.Sessions.Formatter;
        _schema = session.Schema;
        RaiseHeaders();
        var generation = _generation;

        using var reading = Status.Begin(
            Localizer.Format(L.Comparison.OuReading, 0, 0), new PageStatusLog(L.Comparison.OuReading, 0, 0));
        using var stop = cancellationToken.Register(reading.Cancel);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(reading.Token, Services.Connection?.Lifetime ?? CancellationToken.None);
        var token = linked.Token;
        IsBusy = true;
        try
        {
            var progress = new OuProgress(p => reading.Report(
                Localizer.Format(L.Comparison.OuReading, p.ReadA, p.ReadB),
                log: new PageStatusLog(L.Comparison.OuReading, p.ReadA, p.ReadB)));
            await Task.Run(() => StreamAsync(session, request, progress, generation, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (!IsCurrent(generation))
            {
                return;
            }

            HasResult = true;
            _all.Sort(Order);
            reading.CompleteDone(
                Localizer.Format(L.Comparison.OuSummary, OnlyACount, OnlyBCount, DifferentCount, SameCount),
                new PageStatusLog(L.Comparison.OuSummary, OnlyACount, OnlyBCount, DifferentCount, SameCount));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: the rows found so far stay. Closed or the session ended: nothing to say.
            if (IsCurrent(generation) && !IsSessionEnded)
            {
                MarkIncomplete();
                if (reading.IsCancelling)
                {
                    reading.CompleteAttention(
                        Localizer[L.Comparison.OuStopped],
                        new PageStatusLog(L.Comparison.OuStopped),
                        new PageStatusAction(Localizer[L.Common.Retry], CompareCommand));
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            MarkIncomplete();
            var code = ResultCode.Of(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.Comparison.OuFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Comparison.OuFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], CompareCommand));
        }
        finally
        {
            IsBusy = false;
            Refresh();
        }
    }

    private bool CanOpenPair(OuComparisonRowViewModel? row) =>
        _launcher is not null && !IsSessionEnded && (row ?? SelectedRow) is { CanOpenPair: true };

    /// <summary>"Compare these two objects" (double click) of a matched user, group, computer or contact.</summary>
    [RelayCommand(CanExecute = nameof(CanOpenPair))]
    private Task OpenPairAsync(OuComparisonRowViewModel? row)
    {
        row ??= SelectedRow;
        return _launcher is null || IsSessionEnded || row is not { CanOpenPair: true }
            ? Task.CompletedTask
            : _launcher.ComparePairAsync(row.Row.DistinguishedNameA!, row.Row.DistinguishedNameB!);
    }

    private bool CanExport() => !IsBusy && !IsSessionEnded && HasResult && !IsIncomplete && Rows.Count > 0;

    /// <summary>"Copy": the rows shown as tab-separated text, with the formula protection of a CSV file.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private void Copy()
    {
        if (Table() is not var (headers, rows))
        {
            return;
        }

        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        _csv.Write(writer, headers, rows, '\t', protectFormulas: true);
        ClipboardCopy.Text(Services.Clipboard, Services.Notifications, writer.ToString(), Localizer.Format(L.Copy.CopiedRows, rows.Count));
    }

    /// <summary>"Export CSV…": the rows shown, to the file the operator chooses (rule 1).</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportCsvAsync() => ReportActions.ExportCsvAsync(
        Services, _csv, Localizer[L.Comparison.OuFileName], Table, Localizer[L.Comparison.ExportTitle]);

    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    // ---- Lifetime -----------------------------------------------------------------------------------------------

    protected override void OnSessionEnded()
    {
        Status.Operation?.Dispose();
        IsBusy = false;
        Drop();
        UpdateRefusal();
        UpdateLasting();
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        AttributeGroups = BuildGroups(CheckedAttributes());

        // The texts of the rows (and of the details of the selected one) in the new language; the order stays.
        var selected = SelectedRow?.Row;
        SelectedRow = null;
        if (_schema is { } schema)
        {
            var rows = _all.Select(r => new OuComparisonRowViewModel(r.Row, Localizer, schema)).ToList();
            _all.Clear();
            _all.AddRange(rows);
        }

        Refresh();
        SelectedRow = Rows.FirstOrDefault(r => ReferenceEquals(r.Row, selected));
        UpdateRefusal();
        RaiseHeaders();
        OnPropertyChanged(nameof(BaseTextA));
        OnPropertyChanged(nameof(BaseTextB));
        OnPropertyChanged(nameof(IncompleteMessage));
        UpdateLasting();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
            Drop();
        }
    }

    // ---- Rows and state -----------------------------------------------------------------------------------------

    private bool IsCurrent(int generation) => generation == _generation && !IsDisposed;

    /// <summary>The rows on a worker thread; each batch is handed to the window.</summary>
    private async Task StreamAsync(
        IDirectorySession session,
        OuComparisonRequest request,
        IProgress<OuComparisonProgress> progress,
        int generation,
        CancellationToken token)
    {
        var time = Services.Time;
        var buffer = new List<OuComparisonRow>(FlushSize);
        var lastFlush = time.GetTimestamp();
        try
        {
            await foreach (var row in OuComparisonReader.ReadAsync(session, request, progress, token).ConfigureAwait(false))
            {
                buffer.Add(row);
                if (buffer.Count >= FlushSize || time.GetElapsedTime(lastFlush) >= FlushInterval)
                {
                    await FlushAsync(buffer, generation).ConfigureAwait(false);
                    buffer = new List<OuComparisonRow>(FlushSize);
                    lastFlush = time.GetTimestamp();
                }
            }
        }
        finally
        {
            // Stopped or failed: the rows found so far stay (the window says the comparison is not complete).
            await FlushAsync(buffer, generation).ConfigureAwait(false);
        }
    }

    private Task FlushAsync(List<OuComparisonRow> batch, int generation) => batch.Count == 0
        ? Task.CompletedTask
        : Services.Dispatcher.InvokeAsync(
            () =>
            {
                if (IsCurrent(generation) && _schema is { } schema)
                {
                    Append(batch.Select(r => new OuComparisonRowViewModel(r, Localizer, schema)).ToList());
                }
            },
            UiDispatchPriority.Background);

    private void Append(IReadOnlyList<OuComparisonRowViewModel> rows)
    {
        _all.AddRange(rows);
        foreach (var row in rows)
        {
            _counts[(int)row.State]++;
        }

        Rows.AddRange(rows.Where(Matches));
        RaiseCounts();
        OnPropertyChanged(nameof(EmptyMessage));
    }

    private bool Matches(OuComparisonRowViewModel row) => row.State switch
    {
        OuComparisonState.OnlyA => ShowOnlyA,
        OuComparisonState.OnlyB => ShowOnlyB,
        OuComparisonState.Different => ShowDifferent,
        _ => ShowSame,
    };

    private static int Order(OuComparisonRowViewModel x, OuComparisonRowViewModel y)
    {
        var comparer = StringComparer.CurrentCultureIgnoreCase;
        var result = comparer.Compare(x.SubPath, y.SubPath);
        if (result == 0)
        {
            result = comparer.Compare(x.Name, y.Name);
        }

        return result != 0 ? result : x.Kind.CompareTo(y.Kind);
    }

    private void MarkIncomplete()
    {
        IsIncomplete = true;
        _all.Sort(Order);
    }

    private void Refresh()
    {
        var selected = SelectedRow;
        var shown = _all.Where(Matches).ToList();
        Rows.ReplaceAll(shown);
        SelectedRow = selected is not null && shown.Contains(selected) ? selected : null;
        RaiseCounts();
        OnPropertyChanged(nameof(EmptyMessage));
        UpdateSummary();
        NotifyCommands();
    }

    private void Drop()
    {
        _generation++;
        _all.Clear();
        Array.Clear(_counts);
        _readA = _readB = null;
        SelectedRow = null;
        HasResult = false;
        IsIncomplete = false;
        Refresh();
        RaiseHeaders();
    }

    private void UpdateSummary()
    {
        Summary = HasResult ? Localizer.Format(L.Comparison.OuSummary, OnlyACount, OnlyBCount, DifferentCount, SameCount)
            : IsIncomplete ? Localizer.Format(L.Comparison.OuSummaryIncomplete, OnlyBCount, DifferentCount, SameCount)
            : string.Empty;
        Status.SetIdle(Summary);
    }

    private void UpdateLasting() => Status.SetLasting(
        SessionEndedStatus ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null));

    private void UpdateRefusal()
    {
        OuComparisonRefusal? refusal = Session is { } session && BaseDnA is { } a && BaseDnB is { } b
            ? OuComparisonReader.Check(session, new OuComparisonRequest { BaseDnA = a, BaseDnB = b, IncludeSubOus = IncludeSubOus })
            : null;
        RefusalText = refusal switch
        {
            null => null,
            OuComparisonRefusal.SameBase => Localizer[L.Comparison.OuSameBase],
            OuComparisonRefusal.NestedBases => Localizer[L.Comparison.OuNestedBases],
            _ => Localizer[L.Comparison.OuOutsideDomain],
        };
        CompareCommand.NotifyCanExecuteChanged();
    }

    private void RaiseCounts()
    {
        foreach (var name in (string[])
        [
            nameof(OnlyACount), nameof(OnlyBCount), nameof(DifferentCount), nameof(SameCount),
            nameof(OnlyAText), nameof(OnlyBText), nameof(DifferentText), nameof(SameText),
        ])
        {
            OnPropertyChanged(name);
        }
    }

    private void RaiseHeaders()
    {
        OnPropertyChanged(nameof(ColumnHeaderA));
        OnPropertyChanged(nameof(ColumnHeaderB));
        OnPropertyChanged(nameof(WindowTitle));
    }

    private string ToggleText(string key, int count) => HasResult || IsIncomplete || _all.Count > 0
        ? Localizer.Format(L.Comparison.TabWithCount, Localizer[key], count)
        : Localizer[key];

    private void NotifyCommands()
    {
        ChooseACommand.NotifyCanExecuteChanged();
        ChooseBCommand.NotifyCanExecuteChanged();
        CompareCommand.NotifyCanExecuteChanged();
        OpenPairCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
    }

    private async Task<string?> PickAsync(string? start)
    {
        if (Session is not { } session)
        {
            return null;
        }

        var dn = await Services.Dialogs.PickContainerAsync(session, start ?? session.Info.DefaultNamingContext).ConfigureAwait(true);
        return IsSessionEnded || IsDisposed ? null : dn;
    }

    private string PathText(string? dn) => dn is null ? Localizer[L.Comparison.OuNotChosen] : AddressResolver.ToDisplayPath(dn);

    private (string A, string B) Headers()
    {
        var a = _readA ?? BaseDnA;
        var b = _readB ?? BaseDnB;
        var nameA = a is null ? Localizer[L.Comparison.OuBaseA] : NameOf(a);
        var nameB = b is null ? Localizer[L.Comparison.OuBaseB] : NameOf(b);
        return a is null || b is null ? (nameA, nameB) : ComparisonText.ColumnHeaders(nameA, a, nameB, b);
    }

    /// <summary>The RDN value of a container; the domain's path for the domain itself.</summary>
    private static string NameOf(string dn) =>
        DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot && !string.Equals(parsed.Leaf.Type, "DC", StringComparison.OrdinalIgnoreCase)
            ? parsed.Name
            : AddressResolver.ToDisplayPath(dn);

    private IReadOnlyList<OuAttributeGroupViewModel> BuildGroups(IReadOnlyCollection<string> chosen)
    {
        var schema = Session?.Schema;
        var names = new HashSet<string>(chosen, StringComparer.OrdinalIgnoreCase);
        var groups = new List<OuAttributeGroupViewModel>();
        foreach (var group in OuComparisonAttributes.All.GroupBy(a => a.Group))
        {
            var items = group
                .Select(a => new OuAttributeChoiceViewModel(a.Name, Localizer.AttributeName(a.Name, schema), names.Contains(a.Name)))
                .ToList();
            foreach (var item in items)
            {
                item.Changed += OnChoiceChanged;
            }

            var header = Localizer[group.Key switch
            {
                OuComparisonAttributeGroup.AccountOptions => L.Comparison.OuGroupAccount,
                OuComparisonAttributeGroup.Memberships => L.Comparison.OuGroupMemberships,
                OuComparisonAttributeGroup.Organization => L.Comparison.OuGroupOrganization,
                _ => L.Comparison.OuGroupProfile,
            }];
            groups.Add(new OuAttributeGroupViewModel(group.Key, header, items));
        }

        return groups;
    }

    private List<string> CheckedAttributes() => [.. AttributeGroups.SelectMany(g => g.Items).Where(i => i.IsChecked).Select(i => i.Name)];

    private AttributeComparisonRowViewModel Detail(AttributeComparison difference, ISchemaCatalog schema, IAttributeFormatter formatter) =>
        new(difference, Localizer, schema, schema, formatter, formatter);

    private (IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<string>>)? Table()
    {
        if (!CanExport() || _schema is not { } schema || _formatter is not { } formatter)
        {
            return null;
        }

        string[] headers =
        [
            Localizer[L.Comparison.ColumnState], Localizer[L.Comparison.ColumnType], Localizer[L.Comparison.ColumnName],
            Localizer[L.Comparison.ColumnPathA], Localizer[L.Comparison.ColumnPathB], Localizer[L.Comparison.ColumnAttribute],
            Localizer[L.Comparison.ColumnLdapName], ColumnHeaderA, ColumnHeaderB,
        ];
        var lines = new List<IReadOnlyList<string>>();
        foreach (var row in Rows)
        {
            if (row.Row.Differences.Count == 0)
            {
                lines.Add([row.StateText, row.TypeText, row.Name, row.PathA, row.PathB, string.Empty, string.Empty, string.Empty, string.Empty]);
                continue;
            }

            foreach (var difference in row.Row.Differences)
            {
                var detail = Detail(difference, schema, formatter);
                lines.Add(
                [
                    row.StateText, row.TypeText, row.Name, row.PathA, row.PathB, detail.DisplayName, detail.LdapName,
                    detail.ExportCell(sideB: false), detail.ExportCell(sideB: true),
                ]);
            }
        }

        return (headers, lines);
    }

    partial void OnBaseDnAChanged(string? value)
    {
        if (!_initializing)
        {
            UpdateRefusal();
        }
    }

    partial void OnBaseDnBChanged(string? value)
    {
        if (!_initializing)
        {
            UpdateRefusal();
        }
    }

    partial void OnIncludeSubOusChanged(bool value)
    {
        if (!_initializing)
        {
            UpdateRefusal();
            Remember(s => s.Comparison.OuSubtree = value);
        }
    }

    partial void OnShowOnlyAChanged(bool value) => RefreshFilter();

    partial void OnShowOnlyBChanged(bool value) => RefreshFilter();

    partial void OnShowDifferentChanged(bool value) => RefreshFilter();

    partial void OnShowSameChanged(bool value) => RefreshFilter();

    partial void OnSelectedRowChanged(OuComparisonRowViewModel? value)
    {
        DetailRows = value is { State: OuComparisonState.Different } && _schema is { } schema && _formatter is { } formatter
            ? [.. value.Row.Differences.Select(d => Detail(d, schema, formatter))]
            : [];
        OnPropertyChanged(nameof(DetailHeader));
        OnPropertyChanged(nameof(DetailListName));
        OpenPairCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(EmptyMessage));
        NotifyCommands();
    }

    private void RefreshFilter()
    {
        if (!_initializing)
        {
            Refresh();
        }
    }

    private void OnChoiceChanged(object? sender, EventArgs e)
    {
        var chosen = CheckedAttributes();
        Remember(s => s.Comparison.OuAttributes = chosen);
    }

    private void Remember(Action<Settings.AppSettings> change)
    {
        if (!_initializing && !IsDisposed)
        {
            _ = Services.Settings.UpdateAsync(change);
        }
    }

    /// <summary>A progress that calls straight through (no synchronization context): an operation's report is thread-safe.</summary>
    private sealed class OuProgress(Action<OuComparisonProgress> report) : IProgress<OuComparisonProgress>
    {
        public void Report(OuComparisonProgress value) => report(value);
    }
}
