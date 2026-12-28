using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Renaming;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Tests.BulkCreate;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Wizards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The fixture of the guided operations' view model tests: the real services and engines of <see cref="B2Harness"/> over the
/// schema with the mail attributes, a forest of one domain (its crossRef and two more UPN suffixes) and <em>Anna
/// Kowalska</em> of OU IT with a display name, a home folder and two addresses.
/// </summary>
internal sealed class WizardTestBed
{
    public const string HomePath = @"\\fs01\home$\anna.kowalska";

    private WizardTestBed(B2Harness harness)
    {
        Harness = harness;
        var builder = harness.Builder;
        builder.AddContainer("Configuration", builder.DomainDn);
        builder.AddContainer("Partitions", ConfigurationDn, new Dictionary<string, object?>
        {
            ["uPNSuffixes"] = new[] { "firma.example", "contoso.example" },
        });
        AddDomain("CONTOSO", "contoso.test", builder.DomainDn);
        Anna = builder.AddUser("Anna", "Kowalska", Company.ItOu, new Dictionary<string, object?>
        {
            [Attr.Mail] = "anna.kowalska@contoso.test",
            [Attr.ProxyAddresses] = new[] { "SMTP:anna.kowalska@contoso.test", "smtp:a.kowalska@contoso.test" },
            [Attr.HomeDirectory] = HomePath,
        });
        Session.ClearOperations();
    }

    public B2Harness Harness { get; }

    public FakeDirectorySession Session => Harness.Session;

    public FakeDirectoryBuilder Builder => Harness.Builder;

    public SampleCompany Company => Harness.Company;

    public string ConfigurationDn => Session.Info.ConfigurationNamingContext;

    public string Anna { get; }

    public static async Task<WizardTestBed> CreateAsync(CultureInfo? culture = null) =>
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

    /// <summary>The single value of an attribute as stored, or null.</summary>
    public string? Value(string dn, string attribute) => Session.GetValues(dn, attribute) is [var value] ? value : null;

    public string[] Values(string dn, string attribute) => [.. Session.GetValues(dn, attribute)];

    public async Task<SurnameChangeViewModel> OpenSurnameAsync(string? dn = null)
    {
        var window = Harness.Factory.CreateSurnameChange(dn ?? Anna);
        await window.InitializeAsync();
        await window.Catalog.Opened;
        return window;
    }

    public static NameFieldViewModel Field(SurnameChangeViewModel window, NameChangeField field) => window.Fields.Single(f => f.Field == field);

    public async Task<UpnSuffixViewModel> OpenSuffixAsync(UpnSuffixStart start)
    {
        var window = Harness.Factory.CreateUpnSuffixChange(start);
        await window.InitializeAsync();
        await window.Catalog.Opened;
        return window;
    }

    public async Task<CopyMembershipsViewModel> OpenMembershipsAsync(string source, params string[] targets)
    {
        var window = Harness.Factory.CreateCopyMemberships(source, targets);
        await window.InitializeAsync();
        return window;
    }

    /// <summary>Next, which must reach the preview.</summary>
    public static async Task<ChangePlanPreviewViewModel> NextAsync(PlanWizardViewModel window)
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

    public static async Task UndoAsync(ChangePlanPreviewViewModel preview)
    {
        preview.UndoCommand.Execute(null);
        await ExecuteAsync(preview);
    }

    public static string PreviewText(ChangePlanPreviewViewModel preview) => string.Join(" | ", preview.Rows.Select(r => r.IssueText));
}
