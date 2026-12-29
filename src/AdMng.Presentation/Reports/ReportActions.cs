using System.Globalization;
using AdMng.Core.Csv;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.Reports;

/// <summary>What the three reports of phase 4 do in the same way: the CSV export and "Add to basket".</summary>
internal static class ReportActions
{
    /// <summary>A number of a CSV cell: digits only, so that a spreadsheet reads it as a number.</summary>
    public static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The explicit export of a report to a CSV file the operator chooses (CLAUDE.md rule 1: the only directory data a report
    /// writes). The table is taken after the file was chosen, so that a file never holds a result that was dropped or became
    /// outdated while the dialog was open. Formulas are neutralized.
    /// </summary>
    /// <param name="services">The window's services.</param>
    /// <param name="csv">The CSV writer.</param>
    /// <param name="fileName">The base of the default file name.</param>
    /// <param name="table">The headers and rows to write, or null when there is nothing to write any more.</param>
    /// <param name="title">The title of the file dialog; null: the title of the reports.</param>
    public static async Task ExportCsvAsync(
        DialogServices services, ICsvCodec csv, string fileName,
        Func<(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows)?> table, string? title = null)
    {
        var localizer = services.Localizer;
        title ??= localizer[L.Reports.ExportTitle];
        var path = await services.Files.SaveFileAsync(
            title,
            ListExportSnapshot.SuggestFileName(fileName, services.Time.GetLocalNow()),
            [new FileFilter(localizer[L.Files.CsvFilter], "*.csv")]).ConfigureAwait(true);
        if (path is null || table() is not { } content)
        {
            return;
        }

        var format = services.CsvExport;
        try
        {
            await CsvFiles.WriteAsync(
                path, format.Encoding, writer => csv.Write(writer, content.Headers, content.Rows, format.Delimiter, protectFormulas: true)).ConfigureAwait(true);
            services.Notifications.Show(
                NotificationSeverity.Success, localizer.Format(L.Files.Exported, content.Rows.Count, Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await services.Dialogs.ShowErrorAsync(title, services.Errors.Translate(ex)).ConfigureAwait(true);
        }
    }

    /// <summary>
    /// Reads the objects by DN again and adds them to the basket of the window, saying on <paramref name="status"/> how it
    /// went. Stopped: nothing is added. Closed or the session ended: nothing is said.
    /// </summary>
    public static async Task AddToBasketAsync(
        DialogServices services, BasketService basket, PageStatusHolder status, IReadOnlyList<string> distinguishedNames, Func<bool> gone)
    {
        var localizer = services.Localizer;
        using var adding = status.Begin(
            localizer[L.Reports.AddingToBasket], new PageStatusLog(L.Reports.AddingToBasket, distinguishedNames.Count));
        var token = adding.Token;
        try
        {
            var outcome = await basket.AddAsync(distinguishedNames, token).ConfigureAwait(true);
            if (gone() || adding.IsEnded)
            {
                return;
            }

            var (message, attention) = BasketFeedback.Added(localizer, outcome, loading: 0);
            var log = new PageStatusLog(L.PasteList.Added, outcome.Result.Added, outcome.Result.AlreadyThere, outcome.Missing);
            adding.Complete(attention ? PageStatus.Attention(message, log) : PageStatus.Done(message, log));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && (token.IsCancellationRequested || gone()))
        {
            if (!gone() && adding.IsCancelling)
            {
                adding.CompleteAttention(localizer[L.Reports.AddStopped], new PageStatusLog(L.Reports.AddStopped));
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            var code = ResultCode.Of(ex);
            adding.CompleteError(
                PageStatusText.Failure(localizer[L.Reports.AddFailed], services.Errors.Translate(ex), null, code),
                new PageStatusLog(L.Reports.AddFailed).WithCode(code));
        }
    }
}

/// <summary>A progress that calls straight through (no synchronization context): an operation's report is thread-safe.</summary>
internal sealed class ReportProgress(Action<int> report) : IProgress<int>
{
    public void Report(int value) => report(value);
}
