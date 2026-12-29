using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Changes;
using AdMng.Presentation.MailAddresses;
using AdMng.Presentation.Tests.BulkCreate;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.MailAddresses;

/// <summary>
/// The fixture of the mail addresses view model tests: the real services and engines of <see cref="B2Harness"/> over the
/// schema with the mail attributes, a forest of one domain (its crossRef), and Jan Kowalski and Łukasz Wiśniewski of OU IT
/// with addresses.
/// </summary>
internal sealed class MailAddressesTestBed
{
    private MailAddressesTestBed(B2Harness harness)
    {
        Harness = harness;
        var builder = harness.Builder;
        builder.AddContainer("Configuration", builder.DomainDn);
        builder.AddContainer("Partitions", ConfigurationDn, new Dictionary<string, object?> { ["uPNSuffixes"] = new[] { "firma.example" } });
        AddDomain("CONTOSO", "contoso.test", builder.DomainDn);

        Set(Jan, "jan.kowalski@contoso.test", "SMTP:jan.kowalski@contoso.test", "smtp:jkowalski@contoso.test", "X500:/o=Contoso/cn=jk");
        Set(Lukasz, "lukasz.wisniewski@contoso.test", "SMTP:lukasz.wisniewski@contoso.test");
        Session.ClearOperations();
    }

    public B2Harness Harness { get; }

    public FakeDirectorySession Session => Harness.Session;

    public string ConfigurationDn => Session.Info.ConfigurationNamingContext;

    public string ItOu => Harness.Company.ItOu;

    public string Jan => Harness.Company.JanKowalski;

    public string Lukasz => Harness.Company.LukaszWisniewski;

    public static async Task<MailAddressesTestBed> CreateAsync(CultureInfo? culture = null) =>
        new(await B2Harness.CreateAsync(culture, mailSchema: true));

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
        var child = new FakeDirectoryBuilder("child.contoso.test", schema: FakeSchema.CreateForMail(), guidNamespace: 7, domainSid: "S-1-5-21-1-2-3");
        AddDomain("CHILD", "child.contoso.test", child.DomainDn);
        Session.Info = Session.Info with { IsGlobalCatalogReady = globalCatalogReady };
        var catalog = new GlobalCatalogSessionDouble(new FakeGlobalCatalogReader(Session, child.Session));
        Harness.Connector.GlobalCatalogSession = catalog;
        return (child, catalog);
    }

    /// <summary>The <c>mail</c> (null: none) and <c>proxyAddresses</c> of an object.</summary>
    public void Set(string dn, string? mail, params string[] proxy)
    {
        Session.SetValues(dn, Attr.Mail, mail is null ? [] : [mail]);
        Session.SetValues(dn, Attr.ProxyAddresses, proxy);
    }

    public string[] Proxy(string dn) => [.. Session.GetValues(dn, Attr.ProxyAddresses)];

    public string? Mail(string dn) => Session.GetValues(dn, Attr.Mail) is [var mail] ? mail : null;

    /// <summary>A user of a new OU "Poczta" with the given addresses; the OU is made on the first call.</summary>
    public string AddInPostOu(string givenName, string surname, string? mail, params string[] proxy)
    {
        PostOu ??= Harness.Builder.AddOu("Poczta", Harness.Company.CompanyOu);
        var dn = Harness.Builder.AddUser(givenName, surname, PostOu);
        Set(dn, mail, proxy);
        return dn;
    }

    public string? PostOu { get; private set; }

    public MailAddressesViewModel Create(MailAddressesStart start) => Harness.Factory.CreateMailAddresses(start);

    /// <summary>A window over <paramref name="start"/> (default: OU IT) that has read its recipients and context.</summary>
    public async Task<MailAddressesViewModel> OpenAsync(MailAddressesStart? start = null)
    {
        var window = Create(start ?? MailAddressesStart.ForContainer(ItOu));
        await window.InitializeAsync();
        await window.GlobalCatalogConnected;
        return window;
    }

    public static MailRecipientRow Row(MailAddressesViewModel window, string name) => window.Rows.Single(r => r.Name == name);

    public static async Task<ChangePlanPreviewViewModel> NextAsync(MailAddressesViewModel window)
    {
        await window.NextCommand.ExecuteAsync(null);
        Assert.True(window.IsPreviewStep, window.Error ?? window.Status.Current.Message);
        return Assert.IsType<ChangePlanPreviewViewModel>(window.Preview);
    }

    public static async Task ExecuteAsync(ChangePlanPreviewViewModel preview)
    {
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.True(preview.IsResultsStep);
        Assert.Equal(0, preview.Result!.FailedCount);
    }
}
