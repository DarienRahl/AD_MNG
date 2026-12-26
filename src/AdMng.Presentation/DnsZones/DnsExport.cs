using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// The CSV export of the DNS documents: only when the operator asks, only to the file the operator chose (rule 1), with
/// formula protection - record names and texts are chosen by whoever may register them.
/// </summary>
internal static class DnsExport
{
    /// <summary>Asks for a file and writes <paramref name="rows"/> (formatted on a background thread); nothing when cancelled.</summary>
    public static async Task ExportCsvAsync(
        DnsZonesServices services,
        string fileNameTitle,
        IReadOnlyList<string> headers,
        int count,
        IEnumerable<IReadOnlyList<string>> rows)
    {
        var localizer = services.Localizer;
        var title = localizer[L.DnsZones.ExportCsv];
        var fileName = ListExportSnapshot.SuggestFileName(fileNameTitle, services.Time.GetLocalNow());
        var path = await services.Ui.Files.SaveFileAsync(title, fileName, [new FileFilter(localizer[L.Files.CsvFilter], "*.csv")])
            .ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        var format = services.Ui.CsvExport;
        try
        {
            await CsvFiles.WriteAsync(path, format.Encoding, writer => services.Csv.Write(writer, headers, rows, format.Delimiter, protectFormulas: true))
                .ConfigureAwait(true);
            services.Ui.Notifications.Show(NotificationSeverity.Success, localizer.Format(L.Files.Exported, count, Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await services.Ui.Dialogs.ShowErrorAsync(title, services.Errors.Translate(ex)).ConfigureAwait(true);
        }
    }
}
