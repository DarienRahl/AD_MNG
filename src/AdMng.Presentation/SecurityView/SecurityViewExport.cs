using AdMng.Core.Csv;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;

namespace AdMng.Presentation.SecurityView;

/// <summary>
/// The CSV export of the Security view: the rows as shown, only when the operator asks and only to the file the operator
/// chose (rule 1), with formula protection - names of objects are chosen by whoever may name them.
/// </summary>
internal static class SecurityViewExport
{
    public static IReadOnlyList<string> Headers(ILocalizer localizer) =>
    [
        localizer[L.SecurityView.ColumnObjectDn],
        localizer[L.SecurityView.ColumnOwner],
        localizer[L.SecurityView.ColumnOwnerSid],
        localizer[L.SecurityView.ColumnInheritanceDisabled],
        localizer[L.SecurityView.ColumnPrincipal],
        localizer[L.SecurityView.ColumnSid],
        localizer[L.SecurityView.ColumnAccess],
        localizer[L.SecurityView.ColumnRights],
        localizer[L.SecurityView.ColumnMask],
        localizer[L.SecurityView.ColumnObjectType],
        localizer[L.SecurityView.ColumnAppliesTo],
        localizer[L.SecurityView.ColumnInherited],
        localizer[L.SecurityView.ColumnInheritedFrom],
        localizer[L.SecurityView.ColumnRisk],
        localizer[L.SecurityView.ColumnSetting],
    ];

    /// <summary>The cells of one entry, in the order of <see cref="Headers"/>.</summary>
    public static IReadOnlyList<string> Row(
        string objectDn, string owner, string ownerSid, string inheritanceDisabled, PermissionEntryRowViewModel row) =>
    [
        objectDn,
        owner,
        ownerSid,
        inheritanceDisabled,
        row.Principal,
        row.Sid,
        row.AccessText,
        row.Rights,
        row.MaskText,
        row.ObjectTypeText,
        row.AppliesTo,
        row.InheritedText,
        row.InheritedFrom,
        row.RiskText,
        row.SettingText,
    ];

    /// <summary>Asks for a file and writes <paramref name="rows"/> (written on a background thread); nothing when cancelled.</summary>
    public static async Task ExportCsvAsync(
        DialogServices services, ICsvCodec csv, string objectName, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        var localizer = services.Localizer;
        var title = localizer[L.SecurityView.ExportCsv];
        var fileName = ListExportSnapshot.SuggestFileName(
            localizer.Format(L.SecurityView.ExportFileTitle, objectName), services.Time.GetLocalNow());
        var path = await services.Files.SaveFileAsync(title, fileName, [new FileFilter(localizer[L.Files.CsvFilter], "*.csv")])
            .ConfigureAwait(true);
        if (path is null)
        {
            return;
        }

        var format = services.CsvExport;
        var headers = Headers(localizer);
        try
        {
            await CsvFiles.WriteAsync(path, format.Encoding, writer => csv.Write(writer, headers, rows, format.Delimiter, protectFormulas: true))
                .ConfigureAwait(true);
            services.Notifications.Show(NotificationSeverity.Success, localizer.Format(L.Files.Exported, rows.Count, Path.GetFileName(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await services.Dialogs.ShowErrorAsync(title, services.Errors.Translate(ex)).ConfigureAwait(true);
        }
    }
}
