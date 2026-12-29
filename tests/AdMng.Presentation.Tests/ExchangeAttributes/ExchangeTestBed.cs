using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.BulkCreate;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.ExchangeAttributes;

/// <summary>
/// The fixture of the Exchange attribute tests (docs/dev/p3-exchange-attributes.md 9): the real services and engines of
/// <see cref="B2Harness"/> over the schema with the recipient attributes, a forest of one domain (its crossRef), the sample
/// company and one contact in OU IT.
/// </summary>
internal sealed class ExchangeTestBed
{
    private ExchangeTestBed(B2Harness harness)
    {
        Harness = harness;
        var builder = harness.Builder;
        builder.AddContainer("Configuration", builder.DomainDn);
        builder.AddContainer("Partitions", ConfigurationDn);
        AddDomain("CONTOSO", "contoso.test", builder.DomainDn);
        Anna = builder.AddContact("Anna", "Zewnętrzna", harness.Company.ItOu);
        Session.ClearOperations();
    }

    public B2Harness Harness { get; }

    public FakeDirectorySession Session => Harness.Session;

    public string ConfigurationDn => Session.Info.ConfigurationNamingContext;

    public string Jan => Harness.Company.JanKowalski;

    public string Lukasz => Harness.Company.LukaszWisniewski;

    public string Group => Harness.Company.GroupIt;

    /// <summary>A contact "Anna Zewnętrzna" of OU IT.</summary>
    public string Anna { get; }

    public static async Task<ExchangeTestBed> CreateAsync(CultureInfo? culture = null) =>
        new(await B2Harness.CreateAsync(culture, exchangeSchema: true));

    public void AddDomain(string name, string dnsRoot, string namingContext) =>
        Session.Seed($"CN={name},CN=Partitions,{ConfigurationDn}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "crossRef" },
            ["systemFlags"] = 3,
            ["dnsRoot"] = dnsRoot,
            ["nCName"] = namingContext,
        });

    /// <summary>A second domain of the forest, the window's DC a ready GC and the GC session of the connector.</summary>
    public (FakeDirectoryBuilder Child, GlobalCatalogSessionDouble Catalog) AddChildDomain(bool globalCatalogReady = true)
    {
        var child = new FakeDirectoryBuilder(
            "child.contoso.test", schema: FakeSchema.CreateForExchangeRecipients(), guidNamespace: 7, domainSid: "S-1-5-21-1-2-3");
        AddDomain("CHILD", "child.contoso.test", child.DomainDn);
        Session.Info = Session.Info with { IsGlobalCatalogReady = globalCatalogReady };
        var catalog = new GlobalCatalogSessionDouble(new FakeGlobalCatalogReader(Session, child.Session));
        Harness.Connector.GlobalCatalogSession = catalog;
        return (child, catalog);
    }

    public void Set(string dn, string attribute, params string[] values) => Session.SetValues(dn, attribute, values);

    public string? Value(string dn, string attribute) => Harness.Value(dn, attribute);

    /// <summary>The attributes the writes since the last <c>ClearOperations</c> changed, each once, sorted.</summary>
    public string[] WrittenAttributes() =>
        [.. Session.Writes.SelectMany(w => w.Modifications).Select(m => m.Attribute).Distinct().Order(StringComparer.Ordinal)];

    public async Task<PropertySheetViewModel> OpenSheetAsync(string dn)
    {
        var sheet = Harness.Factory.CreatePropertySheet(dn);
        await sheet.InitializeAsync();
        Session.ClearOperations();
        return sheet;
    }
}
