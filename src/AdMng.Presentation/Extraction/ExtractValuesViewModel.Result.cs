using System.Runtime.CompilerServices;
using AdMng.Core.Audit;
using AdMng.Core.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Extraction;

/// <content>The read, the preview, the copy and the file.</content>
public sealed partial class ExtractValuesViewModel
{
    /// <summary>Objects read between two progress messages.</summary>
    private const int ReportEvery = 500;

    private readonly SerialCancellation _refreshing = new();
    private ReadResult? _result;
    private ExtractionTable? _table;
    private OperationScope? _read;

    /// <summary>Completes when the preview shows the current choices.</summary>
    internal Task Refreshing { get; private set; } = Task.CompletedTask;

    /// <summary>The start of the text that <see cref="CopyCommand"/> would put on the clipboard.</summary>
    [ObservableProperty]
    public partial string Preview { get; private set; } = string.Empty;

    /// <summary>Objects, rows, skipped values and objects not included; empty without a result.</summary>
    [ObservableProperty]
    public partial string CountsText { get; private set; } = string.Empty;

    /// <summary>Why the current format cannot write the result (a list of two columns, no separator), or null.</summary>
    [ObservableProperty]
    public partial string? FormatProblem { get; private set; }

    /// <summary>Values that contain the separator of the list, or null.</summary>
    [ObservableProperty]
    public partial string? SeparatorWarning { get; private set; }

    /// <summary>A result is shown (also an empty one).</summary>
    [ObservableProperty]
    public partial bool HasResult { get; private set; }

    /// <summary>The choices changed since the read: nothing can be copied or saved until they are read again.</summary>
    [ObservableProperty]
    public partial bool IsOutdated { get; private set; }

    /// <summary>The table and the preview are being built.</summary>
    [ObservableProperty]
    public partial bool IsPreparing { get; private set; }

    /// <summary>The objects are being read: <see cref="ReadCommand"/>'s button is its Cancel.</summary>
    [ObservableProperty]
    public partial bool IsReading { get; private set; }

    /// <summary>The file is being written: <see cref="SaveFileCommand"/>'s button is its Cancel.</summary>
    [ObservableProperty]
    public partial bool IsSaving { get; private set; }

    /// <summary>Clipboard parts of the current format: one per batch.</summary>
    [ObservableProperty]
    public partial int PartCount { get; private set; }

    /// <summary>The part <see cref="CopyPartCommand"/> copies next, from 1.</summary>
    [ObservableProperty]
    public partial int NextPart { get; private set; } = 1;

    /// <summary>The label of the button that copies the next part.</summary>
    public string CopyPartText => Localizer.Format(L.Extraction.CopyPart, NextPart, Math.Max(PartCount, 1));

    /// <summary>The result is written in batches, so the clipboard gets one at a time.</summary>
    public bool IsBatched => PartCount > 1;

    private bool CanRead() => !IsSessionEnded && Session is not null && !IsSaving;

    private bool CanUseResult() => !IsSessionEnded && !IsOutdated && !IsPreparing && FormatProblem is null && _table is { Rows.Count: > 0 };

    private bool CanCopyPart() => CanUseResult() && IsBatched;

    [RelayCommand(CanExecute = nameof(CanRead))]
    private async Task ReadAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var choices = CurrentChoices();
        using var operation = Status.Begin(Localizer[L.Extraction.Reading], new PageStatusLog(L.Extraction.Reading), canCancel: true);
        _read = operation;
        IsReading = true;
        var token = operation.Token;
        try
        {
            var policy = await Services.Sessions.GetDomainPolicyAsync(token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(Session, session))
            {
                operation.Complete(null);
                return;
            }

            var context = new ExtractionRequestContext(session.Info, session.Schema, policy, Services.Time.GetUtcNow(), Services.Settings.Current);
            var created = _requests.Create(choices, _selection, context);
            if (created.Request is not { } request)
            {
                var key = RefusalKey(created.Refusal!.Value);
                operation.CompleteAttention(RefusalText(key, created.Detail), new PageStatusLog(key));
                return;
            }

            var signature = Signature(choices);
            var sourceName = SourceName(choices);
            DropResult();
            NotifyCommands();
            var formatter = Services.Sessions.Formatter;
            var culture = Localizer.Culture;
            var objects = await Task.Run(
                async () =>
                {
                    var read = new List<ExtractedObject>();
                    await foreach (var found in ExtractionReader.ReadAsync(session, request, formatter, culture, token).ConfigureAwait(false))
                    {
                        read.Add(found);
                        if (read.Count % ReportEvery == 0)
                        {
                            operation.Report(
                                Localizer.Format(L.Extraction.ReadingCount, read.Count),
                                log: new PageStatusLog(L.Extraction.ReadingCount, read.Count));
                        }
                    }

                    return read;
                },
                token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            if (!ReferenceEquals(Session, session))
            {
                operation.Complete(null);
                return;
            }

            var notIncluded = request.Source is ExtractionSource.Objects named ? Math.Max(named.DistinguishedNames.Count - objects.Count, 0) : 0;
            var onlyEnabled = request.EnabledOnly
                && (request.Types & (ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers)) != 0;
            _result = new ReadResult(
                objects, request.Columns, request.Source is ExtractionSource.Objects, notIncluded, onlyEnabled, signature, sourceName);
            HasResult = true;
            UpdateOutdated();
            await RefreshAsync().ConfigureAwait(true);
            operation.CompleteDone(Localizer.Format(L.Extraction.ReadDone, objects.Count), new PageStatusLog(L.Extraction.ReadDone, objects.Count));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || IsSessionEnded))
        {
            // Stopped by the operator: nothing is kept. Replaced, closed or the session ended: nothing to say (also for
            // the error a closed connection raises while a search runs).
            if (IsSessionEnded)
            {
                operation.Complete(null);
            }
            else if (operation.IsCancelling)
            {
                operation.CompleteAttention(Localizer[L.Extraction.ReadStopped], new PageStatusLog(L.Extraction.ReadStopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            operation.CompleteError(
                PageStatusText.Failure(Localizer[L.Extraction.ReadFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext], ResultCode.Of(ex)),
                new PageStatusLog(L.Extraction.ReadFailed).WithCode(ResultCode.Of(ex)),
                new PageStatusAction(Localizer[L.Common.Retry], ReadCommand));
        }
        finally
        {
            _read = null;
            IsReading = false;
            UpdateLasting();
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseResult))]
    private Task CopyAsync() => CopyTextAsync(part: false);

    [RelayCommand(CanExecute = nameof(CanCopyPart))]
    private Task CopyPartAsync() => CopyTextAsync(part: true);

    /// <summary>Copies the whole result (in one piece, whatever the batch size) or the next batch.</summary>
    private async Task CopyTextAsync(bool part)
    {
        if (!CanUseResult() || _table is not { } table)
        {
            return;
        }

        var format = part ? Format : Format with { BatchSize = 0 };
        var index = part ? NextPart - 1 : 0;
        var headers = HeadersOf(table);
        var parts = ExtractionText.PartCount(table, format);
        if (index >= parts)
        {
            return;
        }

        var text = await Task.Run(() => ExtractionText.Part(table, format, index, headers, _csv)).ConfigureAwait(true);
        if (!ReferenceEquals(table, _table) || !CanUseResult())
        {
            return;
        }

        var rows = format.BatchSize > 0 ? table.Rows.Skip(index * format.BatchSize).Take(format.BatchSize).ToList() : table.Rows;
        var confirmation = part
            ? Localizer.Format(L.Extraction.CopiedPart, index + 1, parts, rows.Count)
            : Localizer.Format(L.Copy.CopiedRows, rows.Count);
        if (!ClipboardCopy.Text(Services.Clipboard, Services.Notifications, text, confirmation))
        {
            return;
        }

        Record(table, rows, format);
        if (part && ReferenceEquals(table, _table))
        {
            NextPart = index + 1 >= parts ? 1 : index + 2;
        }
    }

    [RelayCommand(CanExecute = nameof(CanUseResult))]
    private async Task SaveFileAsync()
    {
        if (!CanUseResult() || _table is not { } table || _result is not { } result)
        {
            return;
        }

        var format = Format;
        var headers = HeadersOf(table);
        var csv = format.Kind == ExtractionFormatKind.Csv;
        var suggested = ListExportSnapshot.SuggestFileName(result.SourceName, Services.Time.GetLocalNow());
        var path = await Services.Files.SaveFileAsync(
            Localizer[L.Extraction.SaveTitle],
            csv ? suggested : Path.ChangeExtension(suggested, ".txt"),
            [csv ? new FileFilter(Localizer[L.Files.CsvFilter], "*.csv") : new FileFilter(Localizer[L.Extraction.TextFiles], "*.txt")])
            .ConfigureAwait(true);
        if (path is null || !ReferenceEquals(table, _table) || !CanUseResult())
        {
            return;
        }

        // CSV as every CSV export of the program; lists and tab tables are UTF-8 with the byte order mark.
        var encoding = csv ? Services.CsvExport.Encoding : CsvFiles.Utf8WithBom;
        var name = Path.GetFileName(path);
        var started = new StrongBox<bool>();
        IsSaving = true;
        NotifyCommands();
        using var writing = Status.Begin(
            Localizer[L.Extraction.Saving], new PageStatusLog(L.Extraction.Saving), canCancel: true, writes: OperationWrites.Other);
        var token = writing.Token;
        try
        {
            await CsvFiles.WriteAsync(
                path,
                encoding,
                writer =>
                {
                    started.Value = true;
                    ExtractionText.Write(writer, table, format, headers, _csv, token);
                },
                token).ConfigureAwait(true);
            Record(table, table.Rows, format);
            writing.CompleteDone(Localizer.Format(L.Files.Exported, table.Rows.Count, name), new PageStatusLog(L.Files.Exported, table.Rows.Count));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Stopped: the part written is this window's own file and is deleted. A file never opened is not touched.
            var deleted = !started.Value || await RemovePartAsync(path).ConfigureAwait(true);
            var key = deleted ? L.Extraction.SaveStopped : L.Extraction.SaveStoppedLeft;
            writing.CompleteAttention(Localizer.Format(key, name), new PageStatusLog(key));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            writing.CompleteError(
                PageStatusText.Failure(Localizer[L.Extraction.SaveFailed], Errors.Translate(ex), Localizer[L.Feedback.RetryNext]),
                new PageStatusLog(L.Extraction.SaveFailed));
        }
        finally
        {
            IsSaving = false;
            NotifyCommands();
        }
    }

    private static Task<bool> RemovePartAsync(string path) => Task.Run(() =>
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    });

    /// <summary>
    /// One entry per copy or save: column names, counts and format. No value, object DN, recipe name or path; the entry's
    /// object is the domain, as for other entries that are not about one object.
    /// </summary>
    private void Record(ExtractionTable table, IReadOnlyList<ExtractionRow> rows, ExtractionFormat format)
    {
        var first = table.KeyColumn == ExtractionKeyColumn.None ? 0 : 1;
        var values = rows.Sum(r => r.Cells.Skip(first).Count(c => c.Length > 0));
        _auditLog.Record(new AuditEntry(
            Services.Time.GetUtcNow(),
            _info?.BoundIdentity ?? string.Empty,
            _info?.Server ?? string.Empty,
            _info?.DefaultNamingContext ?? string.Empty,
            SessionLogAction,
            string.Join(", ", table.LdapNames),
            OldValue: null,
            Localizer.Format(L.Extraction.SessionLogValue, table.Counts.Objects, values, Localizer[FormatKey(format.Kind)]),
            Succeeded: true,
            Error: null));
    }

    /// <summary>
    /// Rebuilds the table from what was read (while the chosen columns are those of the read), then the preview and the
    /// warnings. The latest call wins.
    /// </summary>
    private Task RefreshAsync()
    {
        if (_applying)
        {
            return Task.CompletedTask;
        }

        var token = _refreshing.Next();
        if (_result is not { } result)
        {
            ShowNothing();
            return Refreshing = Task.CompletedTask;
        }

        var previous = _table;

        // The multi-value options of now, while the chosen columns are those that were read; else the table stays.
        var chosen = Columns.Select(c => c.ToColumn()).ToList();
        var columns = chosen.Select(c => (c.Kind, c.Attribute)).SequenceEqual(result.Columns.Select(c => (c.Kind, c.Attribute)))
            ? chosen
            : null;
        var key = KeyColumn;
        var format = Format;
        var culture = Services.Regional.Culture;
        var emptyKey = result is { Objects.Count: 0, OnlyEnabled: true } ? L.Extraction.NoEnabledAccount : L.Extraction.NothingToExtract;
        IsPreparing = true;
        NotifyCommands();
        return Refreshing = ApplyAsync();

        async Task ApplyAsync()
        {
            var view = await Task.Run(() =>
            {
                var table = columns is null && previous is not null
                    ? previous
                    : ExtractionTableBuilder.Build(result.Objects, columns ?? result.Columns, key, culture, result.KeepOrder);
                return Prepare(table, format, emptyKey);
            }).ConfigureAwait(true);
            if (!_refreshing.IsCurrent(token) || IsDisposed)
            {
                return;
            }

            _table = view.Table;
            Preview = view.Preview;
            FormatProblem = view.Problem;
            SeparatorWarning = view.Warning;
            PartCount = view.Parts;
            NextPart = 1;
            CountsText = CountsOf(view.Table, result);
            IsPreparing = false;
            OnPropertyChanged(nameof(IsBatched));
            OnPropertyChanged(nameof(CopyPartText));
            NotifyCommands();
        }
    }

    /// <param name="table">The table to show.</param>
    /// <param name="format">How it is written.</param>
    /// <param name="emptyKey">What the preview says when there is no row.</param>
    private PreparedResult Prepare(ExtractionTable table, ExtractionFormat format, string emptyKey)
    {
        if (!ExtractionText.Supports(table, format))
        {
            var problem = format.IsList && !table.IsSingleColumn
                ? Localizer[L.Extraction.ListNeedsOneColumn]
                : Localizer[L.Extraction.SeparatorMissing];
            return new PreparedResult(table, string.Empty, problem, null, 0);
        }

        var preview = table.Rows.Count == 0
            ? Localizer[emptyKey]
            : ExtractionText.Preview(table, format, HeadersOf(table), _csv);
        var containing = ExtractionText.CountValuesContainingSeparator(table, format);
        var warning = containing > 0 ? Localizer.Format(L.Extraction.SeparatorInValues, containing) : null;
        return new PreparedResult(table, preview, null, warning, ExtractionText.PartCount(table, format));
    }

    private string CountsOf(ExtractionTable table, ReadResult result)
    {
        var counts = table.Counts;
        var text = Localizer.Format(L.Extraction.Counts, counts.Objects, counts.Rows, counts.WithoutValue, counts.Repeated);
        return result.NotIncluded > 0 ? $"{text} {Localizer.Format(L.Extraction.NotIncluded, result.NotIncluded)}" : text;
    }

    /// <summary>The names of the columns of a tab table, the key column first.</summary>
    private IReadOnlyList<string> HeadersOf(ExtractionTable table)
    {
        var headers = new List<string>();
        if (table.KeyColumn != ExtractionKeyColumn.None)
        {
            headers.Add(Localizer[table.KeyColumn == ExtractionKeyColumn.DistinguishedName ? L.Copy.DistinguishedName : L.Copy.Login]);
        }

        headers.AddRange(table.Columns.Select(HeaderOf));
        return headers;
    }

    /// <summary>The base of the default file name: the view, container or group the values come from.</summary>
    private string SourceName(ExtractionRecipe choices) => choices.Source.Kind switch
    {
        ExtractionSourceKind.SavedView => _views.FindView(choices.Source.ViewId ?? string.Empty)?.Name ?? Localizer[L.Extraction.FileName],
        ExtractionSourceKind.Container => ContainerDn is { } dn && Core.Ldap.DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot
            ? parsed.Name
            : Localizer[L.Extraction.FileName],
        ExtractionSourceKind.Group => GroupDn is null ? Localizer[L.Extraction.FileName] : GroupText,
        _ => Localizer[L.Extraction.FileName],
    };

    private void UpdateOutdated()
    {
        IsOutdated = _result is { } result && !string.Equals(Signature(CurrentChoices()), result.Signature, StringComparison.Ordinal);
    }

    /// <summary>A choice that decides what is read changed.</summary>
    private void ChoicesChanged()
    {
        if (_applying || IsDisposed)
        {
            return;
        }

        var was = IsOutdated;
        UpdateOutdated();
        UpdateLasting();
        NotifyCommands();
        if (was && !IsOutdated)
        {
            _ = RefreshAsync();
        }
    }

    /// <summary>The format, the key column or a multi-value option changed: the values read stay.</summary>
    private void FormatChanged()
    {
        if (_applying || IsDisposed)
        {
            return;
        }

        OnPropertyChanged(nameof(Format));
        _ = RefreshAsync();
    }

    private void DropResult()
    {
        _refreshing.Cancel();
        _result = null;
        _table = null;
        ShowNothing();
    }

    private void ShowNothing()
    {
        Preview = string.Empty;
        CountsText = string.Empty;
        FormatProblem = null;
        SeparatorWarning = null;
        PartCount = 0;
        NextPart = 1;
        HasResult = _result is not null;
        IsPreparing = false;
        IsOutdated = false;
        OnPropertyChanged(nameof(IsBatched));
        OnPropertyChanged(nameof(CopyPartText));
    }

    private void UpdateLasting() => Status.SetLasting(SessionEndedStatus
        ?? (IsOutdated ? PageStatus.Attention(Localizer[L.Extraction.Outdated], new PageStatusLog(L.Extraction.Outdated), canClose: false) : null));

    private void NotifyCommands()
    {
        ReadCommand.NotifyCanExecuteChanged();
        CopyCommand.NotifyCanExecuteChanged();
        CopyPartCommand.NotifyCanExecuteChanged();
        SaveFileCommand.NotifyCanExecuteChanged();
        PickContainerCommand.NotifyCanExecuteChanged();
        PickGroupCommand.NotifyCanExecuteChanged();
    }

    partial void OnNextPartChanged(int value) => OnPropertyChanged(nameof(CopyPartText));

    private static string RefusalKey(ExtractionRefusal refusal) => refusal switch
    {
        ExtractionRefusal.NoContainer => L.Extraction.NoContainer,
        ExtractionRefusal.NoGroup => L.Extraction.NoGroup,
        ExtractionRefusal.NoSelection => L.Extraction.NoSelection,
        ExtractionRefusal.ViewMissing => L.Extraction.ViewMissing,
        ExtractionRefusal.FilterMissing => L.Extraction.FilterMissing,
        ExtractionRefusal.FilterInvalid => L.Extraction.FilterInvalid,
        ExtractionRefusal.ColumnUnavailable => L.Extraction.ColumnUnavailable,
        ExtractionRefusal.NoDomainName => L.Extraction.NoDomainName,
        ExtractionRefusal.NoTypes => L.Extraction.NoTypes,
        _ => L.Extraction.NoColumns,
    };

    private string RefusalText(string key, string? detail) => detail is null ? Localizer[key] : Localizer.Format(key, detail);

    /// <summary>The resource key of a format's name.</summary>
    internal static string FormatKey(ExtractionFormatKind kind) => kind switch
    {
        ExtractionFormatKind.Lines => L.Extraction.FormatLines,
        ExtractionFormatKind.CommaList => L.Extraction.FormatComma,
        ExtractionFormatKind.CustomList => L.Extraction.FormatCustom,
        ExtractionFormatKind.Table => L.Extraction.FormatTable,
        ExtractionFormatKind.Csv => L.Extraction.FormatCsv,
        _ => L.Extraction.FormatSemicolon,
    };

    /// <summary>What was read, in memory only.</summary>
    private sealed class ReadResult(
        IReadOnlyList<ExtractedObject> objects,
        IReadOnlyList<ExtractionColumn> columns,
        bool keepOrder,
        int notIncluded,
        bool onlyEnabled,
        string signature,
        string sourceName)
    {
        public IReadOnlyList<ExtractedObject> Objects { get; } = objects;

        public IReadOnlyList<ExtractionColumn> Columns { get; } = columns;

        public bool KeepOrder { get; } = keepOrder;

        public int NotIncluded { get; } = notIncluded;

        /// <summary>Only enabled accounts were read (an empty result then says so).</summary>
        public bool OnlyEnabled { get; } = onlyEnabled;

        /// <summary>The choices that were read.</summary>
        public string Signature { get; } = signature;

        public string SourceName { get; } = sourceName;

        public override string ToString() => $"ReadResult({Objects.Count} objects)";
    }

    private sealed record PreparedResult(ExtractionTable Table, string Preview, string? Problem, string? Warning, int Parts)
    {
        public override string ToString() => $"PreparedResult({Table.Rows.Count} rows)";
    }
}
