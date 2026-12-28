using System.Globalization;
using AdMng.Core.Sheets;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Services;
using AdMng.Presentation.Sheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Sheets;

/// <summary>
/// The fixture of the sheet editor view model tests: the real services and engines of <see cref="B2Harness"/> over the sample
/// company; a sheet of Jan Kowalski and Łukasz Wiśniewski unless other objects are asked for.
/// </summary>
internal sealed class SheetTestBed
{
    public const string Company = "Contoso Sp. z o.o.";

    private SheetTestBed(B2Harness harness)
    {
        Harness = harness;
        Session.ClearOperations();
    }

    public B2Harness Harness { get; }

    public FakeDirectorySession Session => Harness.Session;

    public SampleCompany Sample => Harness.Company;

    public string Jan => Harness.Company.JanKowalski;

    public string Lukasz => Harness.Company.LukaszWisniewski;

    public static async Task<SheetTestBed> CreateAsync(CultureInfo? culture = null) => new(await B2Harness.CreateAsync(culture));

    public SheetEditorViewModel Create(params string[] dns) =>
        new(Harness.Services, Harness.Engines, new SheetStart(dns.Length == 0 ? [Jan, Lukasz] : dns));

    public async Task<SheetEditorViewModel> OpenAsync(params string[] dns)
    {
        var window = Create(dns);
        await window.InitializeAsync();
        return window;
    }

    public string? Value(string dn, string attribute) => Harness.Value(dn, attribute);

    public static SheetRowViewModel Row(SheetEditorViewModel window, string name) => window.Rows.Single(r => r.Name == name);

    public static int Column(SheetEditorViewModel window, string attribute) =>
        window.Columns.Single(c => string.Equals(c.Attribute, attribute, StringComparison.OrdinalIgnoreCase)).Index;

    public static SheetCellRef At(SheetEditorViewModel window, string name, string attribute) =>
        new(Row(window, name).Index, Column(window, attribute));

    public static SheetCellViewModel Cell(SheetEditorViewModel window, string name, string attribute) =>
        Row(window, name).Cells[Column(window, attribute)];

    public static IReadOnlyList<SheetCellRef> Cells(params SheetCellRef[] cells) => cells;

    /// <summary>Puts the text on the clipboard as Excel does.</summary>
    public void Clipboard(string text) => Harness.Clipboard.Formatted = new ClipboardContent(null, null, null, text);

    public static async Task<ChangePlanPreviewViewModel> NextAsync(SheetEditorViewModel window)
    {
        await window.NextCommand.ExecuteAsync(null);
        Assert.True(window.IsPreviewStep, window.Status.Current.Message);
        return Assert.IsType<ChangePlanPreviewViewModel>(window.Preview);
    }

    public static async Task ExecuteAsync(ChangePlanPreviewViewModel preview)
    {
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.True(preview.IsResultsStep);
    }
}
