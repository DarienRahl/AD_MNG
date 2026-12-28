using System.Globalization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.RareTabs;

/// <summary>The presentation harness with the rare tab schema and its sample objects (<c>OU=Rzadkie</c>).</summary>
internal sealed class RareTabsHarness
{
    private RareTabsHarness(B2Harness b2, RareTabsSample sample)
    {
        B2 = b2;
        Sample = sample;
    }

    public B2Harness B2 { get; }

    public RareTabsSample Sample { get; }

    public FakeDirectorySession Session => B2.Session;

    public static async Task<RareTabsHarness> CreateAsync(string culture = "en-US")
    {
        var b2 = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo(culture), rareTabsSchema: true);
        var harness = new RareTabsHarness(b2, b2.Builder.AddRareTabsSample());
        harness.Session.ClearOperations();
        return harness;
    }

    public async Task<PropertySheetViewModel> OpenAsync(string dn)
    {
        var sheet = B2.Factory.CreatePropertySheet(dn);
        await sheet.InitializeAsync();
        return sheet;
    }

    public static TPage Page<TPage>(PropertySheetViewModel sheet, string key)
        where TPage : PropertyPageViewModel =>
        Assert.IsType<TPage>(Assert.Single(sheet.Pages, p => p.Key == key));

    public static TField Field<TField>(PropertySheetViewModel sheet, string key)
        where TField : PropertyFieldViewModel =>
        Assert.Single(Page<FieldsPageViewModel>(sheet, key).Fields.OfType<TField>(), f => f.GetType() == typeof(TField));

    /// <summary>Whether a search for the groups of a GID was made.</summary>
    public bool SearchedByGid() =>
        Session.Operations.Any(o => o.Search?.Filter.Contains("gidNumber=", StringComparison.OrdinalIgnoreCase) == true);

    /// <summary>Whether the revealed list was read.</summary>
    public bool ReadRevealedList() =>
        Session.Operations.Any(o => o.Attributes.Contains("msDS-RevealedList", StringComparer.OrdinalIgnoreCase));

    public IReadOnlyList<string> Values(string dn, string attribute) => Session.GetValues(dn, attribute);
}
