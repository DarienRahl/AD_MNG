using AdMng.Core.Csv;
using AdMng.Core.Reports;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Reports;

/// <summary>
/// The <em>object counts per OU</em> report (docs/dev/p4-reports.md 3.2 and 5): users, computers, groups and contacts in each
/// OU and container, directly and with all sub-containers, counted on the window's domain controller. Empty containers can
/// be hidden; the rows can be exported to a CSV file the operator chooses, shown in the tree or handed to the value
/// extraction. Nothing is written and nothing is kept (rule 1).
/// </summary>
/// <remarks>
/// A stopped or failed read shows nothing: partial numbers would be wrong numbers. The result is dropped when a new read
/// starts, when the session of the window ends and when the window closes. Members are UI-thread members; the read runs off
/// the UI thread.
/// </remarks>
public sealed partial class ContainerCountsViewModel : WindowViewModelBase, IHasPageStatus
{
    private readonly ICsvCodec _csv;
    private readonly IObjectLocator? _locator;
    private readonly List<ContainerCountRowViewModel> _all = [];
    private string _readBaseDn = string.Empty;
    private int _generation;

    public ContainerCountsViewModel(DialogServices services, ICsvCodec csv, IObjectLocator? locator = null)
        : base(services)
    {
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _locator = locator;
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        UpdateLasting();
    }

    public override string WindowTitle => Session is { } session
        ? Localizer.Format(L.Reports.Containers.WindowTitle, session.Info.DomainDnsName)
        : Localizer[L.Reports.Containers.Title];

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    /// <summary>The container that is counted; null is the whole domain.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BaseText))]
    [NotifyCanExecuteChangedFor(nameof(UseDomainCommand))]
    public partial string? BaseDn { get; set; }

    public string BaseText => BaseDn is { } dn ? AddressResolver.ToDisplayPath(dn) : Session?.Info.DomainDnsName ?? string.Empty;

    /// <summary>Containers without objects, directly and below, are not shown.</summary>
    [ObservableProperty]
    public partial bool HideEmpty { get; set; }

    /// <summary>The rows in tree order.</summary>
    public BulkObservableCollection<ContainerCountRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    public partial ContainerCountRowViewModel? SelectedItem { get; set; }

    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>A read ran to the end.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EmptyActionText))]
    public partial bool HasResult { get; private set; }

    /// <summary>"Rows: 25; objects: 1 234. Read from: contoso.test." (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    public string EmptyMessage =>
        Rows.Count > 0 || IsBusy || IsSessionEnded || Session is null || IsDisposed ? string.Empty
        : HasResult ? Localizer[L.Reports.Containers.AllHidden]
        : Localizer[L.Reports.Containers.NotRead];

    /// <summary>The label of the empty list's button <em>Read</em>: offered until a read ran (empty otherwise).</summary>
    public string EmptyActionText => HasResult ? string.Empty : Localizer[L.Reports.View.Read];

    /// <summary>"Show in the tree" is offered only when the host answers it.</summary>
    public bool CanLocate => _locator is not null;

    /// <summary>Counts only: no name or DN.</summary>
    public override string ToString() => $"ContainerCounts ({Rows.Count} of {_all.Count} containers)";

    /// <summary>
    /// Presets the container to count - the window is opened from a container's menu; the domain itself is the whole
    /// domain. Nothing is read, and a result that is shown stays (its summary names the base that was read).
    /// </summary>
    public void StartAt(string? containerDn)
    {
        if (containerDn is null || IsSessionEnded || IsDisposed)
        {
            return;
        }

        BaseDn = Session is { } session && Core.Ldap.DistinguishedName.AreEqual(containerDn, session.Info.DefaultNamingContext)
            ? null
            : containerDn;
    }

    // ---- Commands -----------------------------------------------------------------------------------------------

    private bool CanPickBase() => !IsBusy && !IsSessionEnded && Session is not null;

    [RelayCommand(CanExecute = nameof(CanPickBase))]
    private async Task PickContainerAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var dn = await Services.Dialogs.PickContainerAsync(session, BaseDn ?? session.Info.DefaultNamingContext).ConfigureAwait(true);
        if (dn is not null && !IsSessionEnded && !IsDisposed)
        {
            BaseDn = dn;
        }
    }

    private bool CanUseDomain() => CanPickBase() && BaseDn is not null;

    /// <summary>Back to the whole domain.</summary>
    [RelayCommand(CanExecute = nameof(CanUseDomain))]
    private void UseDomain() => BaseDn = null;

    private bool CanRead() => CanPickBase();

    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReadAsync()
    {
        if (!CanRead() || Session is not { } session)
        {
            return;
        }

        var baseDn = BaseDn ?? session.Info.DefaultNamingContext;
        var domainDn = session.Info.DefaultNamingContext;
        var pageSize = Math.Clamp(Services.Settings.Current.PageSize, 1, 5000);
        Drop();
        var generation = _generation;

        using var reading = Status.Begin(
            Localizer.Format(L.Reports.Containers.Reading, 0), new PageStatusLog(L.Reports.Containers.Reading, 0));
        var token = reading.Token;
        IsBusy = true;
        try
        {
            var progress = new ReportProgress(count => reading.Report(
                Localizer.Format(L.Reports.Containers.Reading, count), log: new PageStatusLog(L.Reports.Containers.Reading, count)));
            var counts = await Task.Run(() => ContainerCountReader.ReadAsync(session, baseDn, pageSize, progress, token), token)
                .ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (!IsCurrent(generation))
            {
                return;
            }

            _all.AddRange(counts.Select(c => new ContainerCountRowViewModel(c, domainDn, Localizer)));
            _readBaseDn = baseDn;
            HasResult = true;
            Refresh();
            var objects = counts.Count > 0 ? counts[0].WithSubcontainers.Total : 0;
            reading.CompleteDone(
                Localizer.Format(L.Reports.Containers.ReadDone, objects, _all.Count),
                new PageStatusLog(L.Reports.Containers.ReadDone, objects, _all.Count));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            if (IsCurrent(generation) && !IsSessionEnded && reading.IsCancelling)
            {
                reading.CompleteAttention(
                    Localizer[L.Reports.Containers.Stopped],
                    new PageStatusLog(L.Reports.Containers.Stopped),
                    new PageStatusAction(Localizer[L.Common.Retry], ReadCommand));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!IsCurrent(generation))
            {
                return;
            }

            var code = ResultCode.Of(ex);
            var reason = ex is ArgumentException ? Localizer[L.Reports.BaseOutsideDomain] : Errors.Translate(ex);
            reading.CompleteError(
                PageStatusText.Failure(Localizer[L.Reports.Containers.ReadFailed], reason, Localizer[L.Feedback.RetryNext], code),
                new PageStatusLog(L.Reports.Containers.ReadFailed).WithCode(code),
                new PageStatusAction(Localizer[L.Common.Retry], ReadCommand));
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanExport() => !IsBusy && !IsSessionEnded && Rows.Count > 0;

    /// <summary>The rows shown to a CSV file the operator chooses.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private Task ExportCsvAsync() => ReportActions.ExportCsvAsync(Services, _csv, Localizer[L.Reports.Containers.Title], Table);

    private bool CanShowInTree(ContainerCountRowViewModel? row) =>
        _locator is not null && !IsSessionEnded && (row ?? SelectedItem) is { IsDomain: false };

    /// <summary>The container of a row (or of the selected one) in the tree of the main window.</summary>
    [RelayCommand(CanExecute = nameof(CanShowInTree))]
    private void ShowInTree(ContainerCountRowViewModel? row)
    {
        row ??= SelectedItem;
        if (row is not null && !IsSessionEnded)
        {
            _locator?.Request(row.DistinguishedName);
        }
    }

    private bool CanExtract(ContainerCountRowViewModel? row) =>
        !IsSessionEnded && Session is not null && (row ?? SelectedItem) is not null;

    /// <summary><em>Extract values…</em> with the container of the row (or of the selected one) as the source.</summary>
    [RelayCommand(CanExecute = nameof(CanExtract))]
    private Task ExtractValuesAsync(ContainerCountRowViewModel? row)
    {
        row ??= SelectedItem;
        return row is null || !CanExtract(row)
            ? Task.CompletedTask
            : Services.Dialogs.ShowExtractValuesAsync(ExtractValuesStart.ForContainer(row.DistinguishedName));
    }

    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(false);

    // ---- Rows and state -----------------------------------------------------------------------------------------

    private bool IsCurrent(int generation) => generation == _generation && !IsDisposed;

    private void Refresh()
    {
        // A hidden row has no objects anywhere below it, so the rows that stay still form a tree.
        Rows.ReplaceAll(_all.Where(r => !HideEmpty || !r.IsEmpty).ToList());
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(EmptyActionText));
        UpdateSummary();
        NotifyCommands();
    }

    private void UpdateSummary()
    {
        Summary = !HasResult
            ? string.Empty
            : Localizer.Format(
                L.Reports.Containers.Summary,
                Rows.Count, _all.Count > 0 ? _all[0].AllTotal : 0, AddressResolver.ToDisplayPath(_readBaseDn));
        Status.SetIdle(Summary);
    }

    private (IReadOnlyList<string>, IReadOnlyList<IReadOnlyList<string>>)? Table()
    {
        if (!CanExport())
        {
            return null;
        }

        string[] headers =
        [
            Localizer[L.Reports.Containers.ColumnPath], Localizer[L.Reports.Containers.ColumnType],
            Localizer[L.Reports.Containers.ColumnUsers], Localizer[L.Reports.Containers.ColumnComputers],
            Localizer[L.Reports.Containers.ColumnGroups], Localizer[L.Reports.Containers.ColumnContacts],
            Localizer[L.Reports.Containers.ColumnTotal], Localizer[L.Reports.Containers.ColumnAllUsers],
            Localizer[L.Reports.Containers.ColumnAllComputers], Localizer[L.Reports.Containers.ColumnAllGroups],
            Localizer[L.Reports.Containers.ColumnAllContacts], Localizer[L.Reports.Containers.ColumnAllTotal],
            Localizer[L.Copy.DistinguishedName],
        ];
        var rows = Rows.Select(r => (IReadOnlyList<string>)
        [
            r.Path, r.TypeText, ReportActions.Number(r.Users), ReportActions.Number(r.Computers), ReportActions.Number(r.Groups),
            ReportActions.Number(r.Contacts), ReportActions.Number(r.Total), ReportActions.Number(r.AllUsers),
            ReportActions.Number(r.AllComputers), ReportActions.Number(r.AllGroups), ReportActions.Number(r.AllContacts),
            ReportActions.Number(r.AllTotal), r.DistinguishedName,
        ]).ToList();
        return (headers, rows);
    }

    private void Drop()
    {
        _generation++;
        _all.Clear();
        SelectedItem = null;
        HasResult = false;
        Refresh();
    }

    protected override void OnSessionEnded()
    {
        Status.Operation?.Dispose();
        Drop();
        OnPropertyChanged(nameof(BaseText));
        UpdateLasting();
        NotifyCommands();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        foreach (var row in _all)
        {
            row.RefreshTexts();
        }

        Refresh();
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

    private void UpdateLasting() => Status.SetLasting(
        SessionEndedStatus ?? (Session is null ? PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false) : null));

    private void NotifyCommands()
    {
        PickContainerCommand.NotifyCanExecuteChanged();
        UseDomainCommand.NotifyCanExecuteChanged();
        ReadCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
        ShowInTreeCommand.NotifyCanExecuteChanged();
        ExtractValuesCommand.NotifyCanExecuteChanged();
    }

    partial void OnHideEmptyChanged(bool value) => Refresh();

    partial void OnSelectedItemChanged(ContainerCountRowViewModel? value)
    {
        ShowInTreeCommand.NotifyCanExecuteChanged();
        ExtractValuesCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(EmptyMessage));
        NotifyCommands();
    }
}
