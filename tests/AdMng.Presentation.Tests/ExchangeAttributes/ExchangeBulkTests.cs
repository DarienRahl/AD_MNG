using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.MailAddresses;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Services;
using AdMng.Presentation.Sheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.Sheets;

namespace AdMng.Presentation.Tests.ExchangeAttributes;

/// <summary>
/// The other writers of the Exchange attributes (docs/dev/p3-exchange-attributes.md 2, 4): the pickers of the batch and
/// sheet editors already offer them, and a taken alias stops the object in the batch editor, the CSV import and the sheet.
/// </summary>
public sealed class ExchangeBulkTests
{
    private static readonly string[] Offered =
        [Attr.MailNickname, Attr.TargetAddress, Attr.HideFromAddressLists, "extensionAttribute1", "extensionAttribute15"];

    private static async Task<BatchEditorViewModel> OpenBatchAsync(
        ExchangeTestBed bed, IReadOnlyList<string> targets, params BatchOperation[] operations)
    {
        var editor = bed.Harness.Factory.CreateBatchEditor(new BatchEditorRequest(targets) { Operations = operations });
        await editor.InitializeAsync();
        return editor;
    }

    private static string Issues(BatchEditorViewModel editor, string name) =>
        string.Join(" ", editor.PreviewObjects.Single(o => o.Name == name).Rows.Select(r => r.IssueText));

    [Fact]
    public async Task BatchAndSheetPickers_OfferTheAttributes()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var editor = await OpenBatchAsync(bed, [bed.Jan, bed.Anna, bed.Group]);
        using var sheet = bed.Harness.Factory.CreateSheetEditor(new SheetStart([bed.Jan, bed.Anna, bed.Group]));
        await sheet.InitializeAsync();

        Assert.Equal([], Offered.Except(editor.AttributeOptions.Select(o => o.LdapName), StringComparer.OrdinalIgnoreCase));
        Assert.Equal([], Offered.Except(sheet.AttributeChoices.Select(o => o.LdapName), StringComparer.OrdinalIgnoreCase));
        editor.Dispose();
    }

    [Fact]
    public async Task BatchEditor_ATakenAliasAndOneGivenTwice_StopTheObjects()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.Set(bed.Anna, Attr.MailNickname, "anna");
        var taken = await OpenBatchAsync(bed, [bed.Jan], new SetAttributeOperation(Attr.MailNickname, "anna"));
        var twice = await OpenBatchAsync(bed, [bed.Jan, bed.Lukasz], new SetAttributeOperation(Attr.MailNickname, "wspólny"));

        await taken.PreviewCommand.ExecuteAsync(null);
        await twice.PreviewCommand.ExecuteAsync(null);

        Assert.Equal(1, taken.ErrorCount);
        Assert.Contains("Anna Zewnętrzna", Issues(taken, "Jan Kowalski"), StringComparison.Ordinal);
        Assert.Equal(2, twice.ErrorCount);
        Assert.Contains(
            bed.Harness.Localizer.Format("Issue." + MailIssueCodes.NicknameInBatch, "wspólny"),
            Issues(twice, "Łukasz Wiśniewski"),
            StringComparison.Ordinal);
        Assert.Empty(bed.Session.Writes);
        taken.Dispose();
        twice.Dispose();
    }

    [Fact]
    public async Task BatchEditor_OpensTheGlobalCatalogForACheckedAttribute_AndClosesItWithTheWindow()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var (child, catalog) = bed.AddChildDomain();
        child.AddUser("Obcy", "Pracownik", attributes: new Dictionary<string, object?> { [Attr.MailNickname] = "obcy" });
        var other = await OpenBatchAsync(bed, [bed.Jan], new SetAttributeOperation(Attr.Department, "IT"));
        var alias = await OpenBatchAsync(bed, [bed.Jan], new SetAttributeOperation(Attr.MailNickname, "obcy"));

        await other.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);

        await alias.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(1, bed.Harness.Connector.GlobalCatalogConnectCount);
        Assert.Equal(1, alias.ErrorCount);
        Assert.Contains("Obcy Pracownik", Issues(alias, "Jan Kowalski"), StringComparison.Ordinal);

        alias.Dispose();
        other.Dispose();
        await B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
    }

    [Fact]
    public async Task CsvImport_ATakenAliasStopsTheRow_AndMailAloneReadsNoForest()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.AddChildDomain();
        bed.Set(bed.Anna, Attr.MailNickname, "anna");

        var mail = bed.Harness.Factory.CreateBatchEditor(new BatchEditorRequest([]));
        mail.CsvImport!.Load(new CsvTable(["sAMAccountName", "mail"], [["jan.kowalski", "jan@firma.example"]], ','));
        await mail.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(0, mail.ErrorCount);
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);

        var alias = bed.Harness.Factory.CreateBatchEditor(new BatchEditorRequest([]));
        alias.CsvImport!.Load(new CsvTable(["sAMAccountName", "mailNickname"], [["jan.kowalski", "anna"]], ','));
        await alias.PreviewCommand.ExecuteAsync(null);

        Assert.Equal(1, alias.ErrorCount);
        Assert.Contains("Anna Zewnętrzna", Issues(alias, "Jan Kowalski"), StringComparison.Ordinal);
        Assert.Equal(1, bed.Harness.Connector.GlobalCatalogConnectCount);
        mail.Dispose();
        alias.Dispose();
    }

    [Fact]
    public async Task SheetEditor_ATakenAliasIsAnErrorOfThePreview_AndTheCatalogIsClosedWithTheWindow()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var (child, catalog) = bed.AddChildDomain();
        child.AddUser("Obcy", "Pracownik", attributes: new Dictionary<string, object?> { [Attr.MailNickname] = "obcy" });
        var window = bed.Harness.Factory.CreateSheetEditor(new SheetStart([bed.Jan, bed.Lukasz]));
        await window.InitializeAsync();
        window.SelectedAttribute = Attr.MailNickname;
        await window.AddColumnCommand.ExecuteAsync(null);
        SheetTestBed.Cell(window, "Jan Kowalski", Attr.MailNickname).EditText = "obcy";

        var preview = await SheetTestBed.NextAsync(window);

        Assert.Equal(1, preview.Plan.ErrorCount);
        var plan = Assert.Single(preview.Plan.Objects);
        Assert.Contains(plan.Changes.SelectMany(c => c.Issues).Concat(plan.Issues), i => i.Code == MailIssueCodes.NicknameInUse);
        Assert.Empty(bed.Session.Writes);

        window.Dispose();
        await B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
    }
}
