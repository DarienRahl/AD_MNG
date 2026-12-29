using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Filters;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Filters;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.Extraction;

public sealed class ExtractionRequestFactoryTests
{
    private const string Nc = "DC=contoso,DC=test";

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private sealed record Setup(B2Harness Harness, FilterLibrary Filters, ExtractionRequestFactory Factory, ExtractionRequestContext Context)
    {
        public ExtractionRequestResult Create(ExtractionRecipe choices, params string[] selection) => Factory.Create(choices, selection, Context);
    }

    private static async Task<Setup> CreateSetupAsync()
    {
        var harness = await B2Harness.CreateAsync();
        var filters = new FilterLibrary(harness.Settings);
        var policy = await harness.Sessions.GetDomainPolicyAsync(Cancellation);
        var context = new ExtractionRequestContext(harness.Session.Info, harness.Session.Schema, policy, harness.Time.GetUtcNow(), harness.Settings.Current);
        return new Setup(harness, filters, new ExtractionRequestFactory(harness.Views, filters), context);
    }

    private static ExtractionRecipe Choices(ExtractionRecipeSource source, params ExtractionColumn[] columns) => new()
    {
        Source = source,
        Columns = columns.Length == 0 ? [ExtractionColumn.Of("mail")] : columns,
    };

    private static ExtractionRecipeSource Container(string dn = "OU=Sprzedaż,OU=Pracownicy,OU=Firma,{domain}", SearchScope scope = SearchScope.Subtree) =>
        new() { Kind = ExtractionSourceKind.Container, Dn = dn, Scope = scope };

    private static SavedFilter SalesFilter(string id = "sales") => new()
    {
        Id = id,
        Name = "Dział sprzedaży",
        Definition = FilterDefinition.Of(new FilterCondition(Attr.Department, FilterOperator.Equals, "Sprzedaż")),
    };

    [Fact]
    public async Task ContainerResolvesTheDomainAndLeavesTheAdvancedViewOut()
    {
        var setup = await CreateSetupAsync();

        var result = setup.Create(Choices(Container(scope: SearchScope.OneLevel)));

        var request = Assert.IsType<ExtractionRequest>(result.Request);
        var query = Assert.IsType<ExtractionSource.Query>(request.Source);
        Assert.Equal($"OU=Sprzedaż,OU=Pracownicy,OU=Firma,{Nc}", query.BaseDn);
        Assert.Equal(SearchScope.OneLevel, query.Scope);
        Assert.Equal("(!(showInAdvancedViewOnly=TRUE))", request.ExtraFilter);
        Assert.Null(request.ClientCheck);
        Assert.Equal(ExtractionObjectTypes.Users, request.Types);
        Assert.True(request.EnabledOnly);

        await setup.Harness.Settings.UpdateAsync(s => s.ShowAdvancedFeatures = true, Cancellation);
        Assert.Null(setup.Create(Choices(Container())).Request!.ExtraFilter);
    }

    [Fact]
    public async Task SavedViewKeepsItsBaseFilterChipsAndSavedFilters()
    {
        var setup = await CreateSetupAsync();
        await setup.Filters.SaveAsync(SalesFilter());
        await setup.Harness.Views.SaveViewAsync(new SavedView
        {
            Id = "v",
            Name = "Zablokowani",
            BaseDn = "OU=Pracownicy,OU=Firma,{domain}",
            Scope = SearchScope.Subtree,
            Filter = "(objectClass=user)",
            QuickFilters = [QuickFilterKind.Locked],
            SavedFilters = ["sales"],
        });

        var request = setup.Create(Choices(new ExtractionRecipeSource { Kind = ExtractionSourceKind.SavedView, ViewId = "v" })).Request!;

        var query = Assert.IsType<ExtractionSource.Query>(request.Source);
        Assert.Equal($"OU=Pracownicy,OU=Firma,{Nc}", query.BaseDn);
        Assert.Contains("(objectClass=user)", request.ExtraFilter!, StringComparison.Ordinal);
        Assert.Contains("lockoutTime", request.ExtraFilter!, StringComparison.Ordinal);
        Assert.Contains("(department=Sprzedaż)", request.ExtraFilter!, StringComparison.Ordinal);
        Assert.DoesNotContain("showInAdvancedViewOnly", request.ExtraFilter!, StringComparison.Ordinal);
        Assert.Contains(Attr.LockoutTime, request.ClientCheckAttributes);
        Assert.NotNull(request.ClientCheck);
    }

    [Fact]
    public async Task SavedFilterOfTheWindowJoinsTheQuickFilters()
    {
        var setup = await CreateSetupAsync();
        await setup.Filters.SaveAsync(SalesFilter());

        var request = setup.Create(Choices(Container()) with { SavedFilters = ["sales"], QuickFilters = [QuickFilterKind.PasswordNeverExpires] }).Request!;

        Assert.Contains("(department=Sprzedaż)", request.ExtraFilter!, StringComparison.Ordinal);
        Assert.Contains("65536", request.ExtraFilter!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GroupAndSelectionSources()
    {
        var setup = await CreateSetupAsync();

        var group = setup.Create(Choices(new ExtractionRecipeSource
        {
            Kind = ExtractionSourceKind.Group,
            Dn = "CN=GG_IT,OU=Grupy,OU=Firma,{domain}",
            Nested = false,
        })).Request!;
        var members = Assert.IsType<ExtractionSource.GroupMembers>(group.Source);
        Assert.Equal($"CN=GG_IT,OU=Grupy,OU=Firma,{Nc}", members.GroupDn);
        Assert.False(members.Nested);

        var selection = setup.Create(
            Choices(new ExtractionRecipeSource { Kind = ExtractionSourceKind.Selection }),
            setup.Harness.Company.PawelLewandowski,
            setup.Harness.Company.ZanetaSzymanska).Request!;
        var objects = Assert.IsType<ExtractionSource.Objects>(selection.Source);
        Assert.Equal([setup.Harness.Company.PawelLewandowski, setup.Harness.Company.ZanetaSzymanska], objects.DistinguishedNames);
    }

    [Fact]
    public async Task RefusesWhatCannotBeRead()
    {
        var setup = await CreateSetupAsync();
        ExtractionRefusal? Of(ExtractionRecipe choices, params string[] selection) => setup.Create(choices, selection).Refusal;

        Assert.Equal(ExtractionRefusal.NoContainer, Of(Choices(new ExtractionRecipeSource())));
        Assert.Equal(ExtractionRefusal.NoGroup, Of(Choices(new ExtractionRecipeSource { Kind = ExtractionSourceKind.Group })));
        Assert.Equal(ExtractionRefusal.NoSelection, Of(Choices(new ExtractionRecipeSource { Kind = ExtractionSourceKind.Selection })));
        Assert.Equal(
            ExtractionRefusal.ViewMissing,
            Of(Choices(new ExtractionRecipeSource { Kind = ExtractionSourceKind.SavedView, ViewId = "gone" })));
        Assert.Equal(ExtractionRefusal.FilterMissing, Of(Choices(Container()) with { SavedFilters = ["gone"] }));
        Assert.Equal(ExtractionRefusal.NoTypes, Of(Choices(Container()) with { Types = ExtractionObjectTypes.None }));
        Assert.Equal(ExtractionRefusal.NoColumns, Of(Choices(Container()) with { Columns = [] }));

        var secret = setup.Create(Choices(Container(), ExtractionColumn.Of("unicodePwd")));
        Assert.Equal(ExtractionRefusal.ColumnUnavailable, secret.Refusal);
        Assert.Equal("unicodePwd", secret.Detail);
    }

    [Fact]
    public async Task DomainLogonNeedsTheNetBiosName()
    {
        var setup = await CreateSetupAsync();
        var withoutName = setup.Context with { Info = setup.Context.Info with { DomainNetBiosName = null } };
        var choices = Choices(Container(), new ExtractionColumn(ExtractionColumnKind.DomainLogon));

        Assert.Equal(ExtractionRefusal.NoDomainName, setup.Factory.Create(choices, [], withoutName).Refusal);
        Assert.NotNull(setup.Create(choices).Request);
    }

    [Fact]
    public async Task ToStringNamesNoDn()
    {
        var setup = await CreateSetupAsync();
        var choices = Choices(Container());

        Assert.DoesNotContain("OU=", choices.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("OU=", choices.Source.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("OU=", ExtractValuesStart.ForContainer(Nc).ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("DC=", setup.Context.ToString(), StringComparison.Ordinal);
    }
}
