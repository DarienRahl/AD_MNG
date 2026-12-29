using AdMng.Core.ActiveDirectory;
using AdMng.Core.Schema;
using AdMng.Core.Sheets;
using AdMng.Testing;

namespace AdMng.Core.Tests.Sheets;

/// <summary>The sample company as a sheet: the shared setup of the spreadsheet editor tests.</summary>
internal sealed class SheetFixture
{
    public const string Company = "Contoso Sp. z o.o.";

    public SheetFixture(ISchemaCatalog? schema = null)
    {
        Builder = new FakeDirectoryBuilder(schema: schema ?? FakeSchema.Create(cardAttributes: true, helpdesk: true));
        Sample = Builder.AddSampleCompany();
    }

    public FakeDirectoryBuilder Builder { get; }

    public SampleCompany Sample { get; }

    public FakeDirectorySession Session => Builder.Session;

    public ISchemaCatalog Schema => Session.Schema;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public Guid GuidOf(string dn) => Guid.Parse(Assert.Single(Session.GetValues(dn, Attr.ObjectGuid)));

    public async Task<List<SheetObject>> ReadAsync(IEnumerable<string> dns, params string[] attributes)
    {
        var result = new List<SheetObject>();
        await foreach (var obj in SheetReader.ReadAsync(Session, dns, attributes, Ct))
        {
            result.Add(obj);
        }

        return result;
    }

    public async Task<List<SheetObject>> ReadAgainAsync(IEnumerable<Guid> ids, params string[] attributes)
    {
        var result = new List<SheetObject>();
        await foreach (var obj in SheetReader.ReadAgainAsync(Session, ids, attributes, Ct))
        {
            result.Add(obj);
        }

        return result;
    }

    public async Task<SheetDocument> OpenAsync(IEnumerable<string> dns, params string[] columns) =>
        new(await ReadAsync(dns, columns), columns, Schema);

    /// <summary>The sheet read again, as the window's reload does.</summary>
    public async Task<int> ReloadAsync(SheetDocument sheet) =>
        sheet.Rebase(await ReadAgainAsync(sheet.ObjectGuids, [.. sheet.Columns]));

    /// <summary>A cell by row and attribute.</summary>
    public static SheetCellRef Cell(SheetDocument sheet, int row, string attribute)
    {
        var column = sheet.Columns.ToList().FindIndex(c => string.Equals(c, attribute, StringComparison.OrdinalIgnoreCase));
        Assert.True(column >= 0, $"No column {attribute}.");
        return new SheetCellRef(row, column);
    }
}
