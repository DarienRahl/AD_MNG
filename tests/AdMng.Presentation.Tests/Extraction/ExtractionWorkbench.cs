using System.Globalization;
using AdMng.Core.Csv;
using AdMng.Core.Extraction;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Filters;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.Extraction;

/// <summary>The extraction window over the real services and the Polish sample company.</summary>
internal sealed class ExtractionWorkbench
{
    private ExtractionWorkbench(B2Harness harness)
    {
        Harness = harness;
        Filters = new FilterLibrary(harness.Settings);
        Library = new ExtractionRecipeLibrary(harness.Settings);
    }

    public B2Harness Harness { get; }

    public FilterLibrary Filters { get; }

    public ExtractionRecipeLibrary Library { get; }

    public static async Task<ExtractionWorkbench> CreateAsync(CultureInfo? culture = null, bool cardsSchema = false) =>
        new(await B2Harness.CreateAsync(culture, cardsSchema: cardsSchema, cardAttributes: cardsSchema));

    /// <summary>
    /// Connected to a domain controller session over the shared directory, so that a test can reconnect without closing it.
    /// </summary>
    public static async Task<ExtractionWorkbench> CreateOnDomainControllerAsync() => new(await B2Harness.CreateOnDomainControllerAsync());

    public ExtractValuesViewModel Open(ExtractValuesStart? start = null, ICsvCodec? csv = null) =>
        new(Harness.Services, Library, Harness.Views, Filters, csv ?? new CsvCodec(), Harness.AuditLog, start);

    /// <summary>A window over the OU of the sales department with the e-mail column, read.</summary>
    public async Task<ExtractValuesViewModel> ReadSalesMailAsync()
    {
        var window = Open(ExtractValuesStart.ForContainer(Harness.Company.SalesOu));
        window.AddColumnCommand.Execute("mail");
        await window.ReadCommand.ExecuteAsync(null);
        return window;
    }

    public static ExtractionColumnViewModel Column(ExtractValuesViewModel window, string attribute) =>
        window.Columns.Single(c => c.Kind == ExtractionColumnKind.Attribute && c.Attribute == attribute);
}
