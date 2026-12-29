using AdMng.Core.Csv;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.Delegation;

/// <summary>
/// The CSV export of the delegation review (docs/dev/p6-delegation.md 7): the rows as filtered, only when the operator asks
/// and only to the file the operator chose (rule 1), with formula protection - names of objects and principals are chosen by
/// whoever may name them.
/// </summary>
internal static class DelegationReviewExport
{
    public static IReadOnlyList<string> Headers(ILocalizer localizer) =>
    [
        localizer[L.Delegation.ColumnObjectDn],
        localizer[L.Delegation.ColumnObject],
        localizer[L.Delegation.ColumnKind],
        localizer[L.Delegation.ColumnPrincipal],
        localizer[L.Delegation.ColumnSid],
        localizer[L.Delegation.ColumnAccess],
        localizer[L.Delegation.ColumnRights],
        localizer[L.Delegation.ColumnMask],
        localizer[L.Delegation.ColumnObjectType],
        localizer[L.Delegation.ColumnAppliesTo],
        localizer[L.Delegation.ColumnClass],
        localizer[L.Delegation.ColumnInheritedFrom],
        localizer[L.Delegation.ColumnTier0],
    ];

    /// <summary>The cells of one row, in the order of <see cref="Headers"/>.</summary>
    public static IReadOnlyList<string> Row(ILocalizer localizer, DelegationEntryRowViewModel row) =>
    [
        row.ObjectDn,
        row.ObjectName,
        row.ObjectKindText,
        row.Principal,
        row.Sid,
        row.AccessText,
        row.Rights,
        row.MaskText,
        row.ObjectTypeText,
        row.AppliesTo,
        row.ClassText,
        row.InheritedFrom,
        localizer[row.IsTier0 ? L.Common.Yes : L.Common.No],
    ];

    /// <summary>
    /// Asks for a file and writes the rows (written on a background thread); nothing when cancelled. The rows are taken after
    /// the file was chosen, so that the file never holds a result that was dropped while the dialog was open.
    /// </summary>
    /// <param name="services">The window's services.</param>
    /// <param name="csv">The CSV writer.</param>
    /// <param name="rootName">The name of the root, for the default file name.</param>
    /// <param name="table">The rows to write and whether the review is complete; null when there is nothing to write any more.</param>
    public static async Task ExportCsvAsync(
        DialogServices services, ICsvCodec csv, string rootName,
        Func<(IReadOnlyList<IReadOnlyList<string>> Rows, bool Incomplete)?> table)
    {
        var localizer = services.Localizer;
        var title = localizer[L.Delegation.Export];
        var path = await services.Files.SaveFileAsync(
            title,
            ListExportSnapshot.SuggestFileName(localizer.Format(L.Delegation.ExportFileName, rootName), services.Time.GetLocalNow()),
            [new FileFilter(localizer[L.Files.CsvFilter], "*.csv")]).ConfigureAwait(true);
        if (path is null || table() is not { } content)
        {
            return;
        }

        var format = services.CsvExport;
        var headers = Headers(localizer);
        try
        {
            await CsvFiles.WriteAsync(
                path, format.Encoding, writer => csv.Write(writer, headers, content.Rows, format.Delimiter, protectFormulas: true)).ConfigureAwait(true);
            var (severity, key) = content.Incomplete
                ? (NotificationSeverity.Warning, L.Delegation.ExportIncomplete)
                : (NotificationSeverity.Success, L.Files.Exported);
            services.Notifications.Show(severity, localizer.Format(key, content.Rows.Count, Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await services.Dialogs.ShowErrorAsync(title, services.Errors.Translate(ex)).ConfigureAwait(true);
        }
    }
}
