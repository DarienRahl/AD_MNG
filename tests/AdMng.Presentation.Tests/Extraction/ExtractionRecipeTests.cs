using System.Text.Json;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Extraction;
using AdMng.Core.Filters;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Filters;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.Extraction;

public sealed class ExtractionRecipeTests
{
    private static string Stored(ExtractionWorkbench bench) => JsonSettingsStore.Serialize(bench.Harness.Settings.Current);

    [Fact]
    public async Task ARecipeStoresPortableDnsAndRunsAgain()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using (var first = bench.Open(ExtractValuesStart.ForContainer(bench.Harness.Company.SalesOu)))
        {
            first.AddColumnCommand.Execute("mail");
            first.Scope = Core.Directory.SearchScope.OneLevel;
            first.QuickFilters.Single(c => c.Kind == QuickFilterKind.PasswordNeverExpires).IsActive = false;
            first.FormatKind = ExtractionFormatKind.Lines;
            first.BatchSize = 2;
            first.RecipeName = "Adresy sprzedaży";
            await first.SaveRecipeCommand.ExecuteAsync(null);
            Assert.Equal(PageStatusKind.Done, first.Status.Current.Kind);
        }

        var recipe = Assert.Single(bench.Library.Recipes);
        Assert.Equal("OU=Sprzedaż,OU=Pracownicy,OU=Firma,{domain}", recipe.Source.Dn);
        Assert.DoesNotContain("DC=contoso", Stored(bench), StringComparison.Ordinal);
        Assert.DoesNotContain("@contoso.test", Stored(bench), StringComparison.Ordinal);

        using var window = bench.Open();
        Assert.Equal("Adresy sprzedaży", Assert.Single(window.Recipes).Text);
        window.ApplyRecipeCommand.Execute(recipe.Id);

        Assert.Equal(bench.Harness.Company.SalesOu, window.ContainerDn);
        Assert.Equal(Core.Directory.SearchScope.OneLevel, window.Scope);
        Assert.Equal(ExtractionFormatKind.Lines, window.FormatKind);
        Assert.Equal(2, window.BatchSize);
        await window.ReadCommand.ExecuteAsync(null);
        Assert.Equal(2, window.PartCount);
    }

    [Fact]
    public async Task SavingTheSameNameReplacesTheRecipe()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open();
        window.AddColumnCommand.Execute("mail");
        window.RecipeName = "Adresy";
        await window.SaveRecipeCommand.ExecuteAsync(null);
        var id = Assert.Single(bench.Library.Recipes).Id;

        window.AddColumnCommand.Execute(Attr.Department);
        window.RecipeName = " ADRESY ";
        await window.SaveRecipeCommand.ExecuteAsync(null);

        var recipe = Assert.Single(bench.Library.Recipes);
        Assert.Equal(id, recipe.Id);
        Assert.Equal(2, recipe.Columns.Count);
    }

    [Fact]
    public async Task ARecipeOfASelectionStoresNoDistinguishedName()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        var company = bench.Harness.Company;
        using var window = bench.Open(ExtractValuesStart.ForSelection([company.PawelLewandowski, company.ZanetaSzymanska]));
        window.AddColumnCommand.Execute("mail");
        window.RecipeName = "Wybrani";

        await window.SaveRecipeCommand.ExecuteAsync(null);

        var recipe = Assert.Single(bench.Library.Recipes);
        Assert.Equal(ExtractionSourceKind.Selection, recipe.Source.Kind);
        Assert.Null(recipe.Source.Dn);
        Assert.DoesNotContain("Lewandowski", Stored(bench), StringComparison.Ordinal);
        Assert.DoesNotContain("Szymańska", Stored(bench), StringComparison.Ordinal);

        // Applied to a window without a selection it asks for one instead of reading everything.
        using var other = bench.Open();
        other.ApplyRecipeCommand.Execute(recipe.Id);
        await other.ReadCommand.ExecuteAsync(null);
        Assert.False(other.HasResult);
        Assert.Contains("Select objects on a list", other.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARecipeWithAMissingSavedFilterRefuses()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        await bench.Filters.SaveAsync(new SavedFilter
        {
            Id = "it",
            Name = "Dział IT",
            Definition = FilterDefinition.Of(new FilterCondition(Attr.Department, FilterOperator.Equals, "IT")),
        });
        using (var first = bench.Open())
        {
            first.AddColumnCommand.Execute("mail");
            Assert.Single(first.SavedFilterChoices).IsSelected = true;
            first.RecipeName = "IT";
            await first.SaveRecipeCommand.ExecuteAsync(null);
        }

        await bench.Filters.DeleteAsync("it");
        using var window = bench.Open();
        window.ApplyRecipeCommand.Execute(Assert.Single(bench.Library.Recipes).Id);

        var missing = Assert.Single(window.SavedFilterChoices);
        Assert.True(missing.IsMissing);
        Assert.True(missing.IsSelected);
        await window.ReadCommand.ExecuteAsync(null);
        Assert.False(window.HasResult);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Contains("saved filter", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARecipeWithAMissingViewRefuses()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        await bench.Harness.Views.SaveViewAsync(new SavedView { Id = "v", Name = "Pracownicy", BaseDn = "OU=Pracownicy,OU=Firma,{domain}" });
        using (var first = bench.Open(ExtractValuesStart.ForSavedView("v")))
        {
            first.AddColumnCommand.Execute("mail");
            first.RecipeName = "Widok";
            await first.SaveRecipeCommand.ExecuteAsync(null);
            await first.ReadCommand.ExecuteAsync(null);
            Assert.StartsWith("Objects: 7.", first.CountsText, StringComparison.Ordinal);
        }

        await bench.Harness.Views.DeleteViewAsync("v");
        using var window = bench.Open();
        window.ApplyRecipeCommand.Execute(Assert.Single(bench.Library.Recipes).Id);

        Assert.Equal("v", window.SelectedViewId);
        Assert.Contains(window.SavedViews, o => o.Value == "v");
        await window.ReadCommand.ExecuteAsync(null);
        Assert.False(window.HasResult);
        Assert.Contains("saved view", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASavedViewSourceFollowsChangesOfTheView()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        var view = new SavedView { Id = "v", Name = "Pracownicy", BaseDn = "OU=Sprzedaż,OU=Pracownicy,OU=Firma,{domain}" };
        await bench.Harness.Views.SaveViewAsync(view);
        using var window = bench.Open(ExtractValuesStart.ForSavedView("v"));
        window.AddColumnCommand.Execute("mail");
        await window.ReadCommand.ExecuteAsync(null);

        await bench.Harness.Views.SaveViewAsync(view with { BaseDn = "OU=Pracownicy,OU=Firma,{domain}" });

        Assert.True(window.IsOutdated);
        Assert.False(window.CopyCommand.CanExecute(null));
    }

    [Fact]
    public async Task ARecipeNeedsANameAndAColumn()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open();

        await window.SaveRecipeCommand.ExecuteAsync(null);
        Assert.Equal("Type a name for the recipe.", window.Status.Current.Message);

        window.RecipeName = "Pusty";
        await window.SaveRecipeCommand.ExecuteAsync(null);
        Assert.Equal("Add at least one column.", window.Status.Current.Message);
        Assert.Empty(bench.Library.Recipes);
    }

    [Fact]
    public async Task DeletingAsksFirst()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = bench.Open();
        window.AddColumnCommand.Execute("mail");
        window.RecipeName = "Adresy";
        await window.SaveRecipeCommand.ExecuteAsync(null);

        bench.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await window.DeleteRecipeCommand.ExecuteAsync(null);
        Assert.Single(bench.Library.Recipes);

        bench.Harness.Dialogs.ConfirmAnswers.Enqueue(true);
        await window.DeleteRecipeCommand.ExecuteAsync(null);
        Assert.Empty(bench.Library.Recipes);
        Assert.Empty(window.Recipes);
        Assert.Empty(window.RecipeName);
    }

    [Fact]
    public async Task TheLibraryKeepsAtMostTwoHundredRecipes()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        for (var i = 0; i < ExtractionSettings.MaxRecipes; i++)
        {
            Assert.True(await bench.Library.SaveAsync(new ExtractionRecipe { Name = $"r{i}", Columns = [ExtractionColumn.Of("mail")] }));
        }

        Assert.False(await bench.Library.SaveAsync(new ExtractionRecipe { Name = "one more", Columns = [ExtractionColumn.Of("mail")] }));
        Assert.Equal(ExtractionSettings.MaxRecipes, bench.Library.Recipes.Count);
    }

    [Fact]
    public void NormalizeRepairsHandEditedRecipes()
    {
        var columns = new[] { ExtractionColumn.Of("mail") };
        var settings = new ExtractionSettings
        {
            Recipes =
            [
                null!,
                new ExtractionRecipe { Name = "", Columns = columns },
                new ExtractionRecipe { Name = "no columns" },
                new ExtractionRecipe { Name = "no types", Types = 0, Columns = columns },
                new ExtractionRecipe { Name = "unknown source", Columns = columns, Source = new ExtractionRecipeSource { Kind = (ExtractionSourceKind)99 } },
                new ExtractionRecipe
                {
                    Id = "a",
                    Name = " kept ",
                    Source = new ExtractionRecipeSource { Kind = ExtractionSourceKind.Selection, Dn = "CN=x,{domain}", ViewId = "v" },
                    Types = ExtractionObjectTypes.Users | (ExtractionObjectTypes)64,
                    QuickFilters = [QuickFilterKind.Enabled, QuickFilterKind.Enabled, (QuickFilterKind)99],
                    SavedFilters = ["f", "f", " "],
                    Columns =
                    [
                        ExtractionColumn.Of(" mail ", MultivalueMode.EachValue),
                        ExtractionColumn.Of("MAIL"),
                        ExtractionColumn.Of("proxyAddresses", MultivalueMode.EachValue),
                        new ExtractionColumn(ExtractionColumnKind.Attribute, " "),
                    ],
                    Key = (ExtractionKeyColumn)99,
                    Format = new ExtractionFormat { Kind = (ExtractionFormatKind)99, BatchSize = -3, CsvDelimiter = '|', Separator = null! },
                },
                new ExtractionRecipe { Id = "a", Name = "same id", Columns = columns },
            ],
        };

        settings.Normalize();

        var recipe = Assert.Single(settings.Recipes);
        Assert.Equal("kept", recipe.Name);
        Assert.Null(recipe.Source.Dn);
        Assert.Null(recipe.Source.ViewId);
        Assert.Equal(ExtractionObjectTypes.Users, recipe.Types);
        Assert.Equal([QuickFilterKind.Enabled], recipe.QuickFilters);
        Assert.Equal(["f"], recipe.SavedFilters);
        Assert.Equal(
            [new ExtractionColumn(ExtractionColumnKind.Attribute, "mail", MultivalueMode.EachValue), ExtractionColumn.Of("proxyAddresses")],
            recipe.Columns);
        Assert.Equal(ExtractionKeyColumn.None, recipe.Key);
        Assert.Equal(new ExtractionFormat { Kind = ExtractionFormatKind.SemicolonList, CsvDelimiter = ';' }, recipe.Format);
    }

    [Fact]
    public async Task RecipesSurviveTheSettingsFile()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        await bench.Library.SaveAsync(new ExtractionRecipe
        {
            Id = "a",
            Name = "Loginy",
            Source = new ExtractionRecipeSource { Kind = ExtractionSourceKind.Group, Dn = "CN=GG_IT,OU=Grupy,{domain}", Nested = false },
            Columns = [new ExtractionColumn(ExtractionColumnKind.DomainLogon)],
            Format = new ExtractionFormat { Kind = ExtractionFormatKind.Csv, CsvDelimiter = '\t' },
        });

        var loaded = JsonSerializer.Deserialize<AppSettings>(Stored(bench), JsonSettingsStore.SerializerOptions)!;
        loaded.Normalize();

        var recipe = Assert.Single(loaded.Extraction.Recipes);
        Assert.Equal("Loginy", recipe.Name);
        Assert.False(recipe.Source.Nested);
        Assert.Equal(ExtractionColumnKind.DomainLogon, Assert.Single(recipe.Columns).Kind);
        Assert.Equal('\t', recipe.Format.CsvDelimiter);
    }

    [Theory]
    [InlineData("Group", "SearchResult")]
    [InlineData("DomainLogon", "Initials")]
    [InlineData("Csv", "Xlsx")]
    [InlineData("Inactive", "Dormant")]
    public async Task ARecipeWithAnUnknownNameIsLeftOutAndTheRestOfTheFileStays(string known, string unknown)
    {
        using var paths = new TempAppPaths();
        var store = new JsonSettingsStore(paths);
        await store.UpdateAsync(
            s =>
            {
                s.CsvSeparator = CsvSeparatorChoice.Comma;
                s.Extraction.Recipes.Add(new ExtractionRecipe { Name = "Adresy", Columns = [ExtractionColumn.Of("mail")] });
                s.Extraction.Recipes.Add(new ExtractionRecipe
                {
                    Name = "Loginy",
                    Source = new ExtractionRecipeSource { Kind = ExtractionSourceKind.Group, Dn = "CN=GG_IT,{domain}" },
                    QuickFilters = [QuickFilterKind.Inactive],
                    Columns = [new ExtractionColumn(ExtractionColumnKind.DomainLogon)],
                    Format = new ExtractionFormat { Kind = ExtractionFormatKind.Csv },
                });
            },
            TestContext.Current.CancellationToken);
        var text = await File.ReadAllTextAsync(store.FilePath, TestContext.Current.CancellationToken);
        var later = text.Replace($"\"{known}\"", $"\"{unknown}\"", StringComparison.Ordinal);
        Assert.NotEqual(text, later);
        await File.WriteAllTextAsync(store.FilePath, later, TestContext.Current.CancellationToken);

        var reopened = new JsonSettingsStore(paths);
        await reopened.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(CsvSeparatorChoice.Comma, reopened.Current.CsvSeparator);
        Assert.Equal("Adresy", Assert.Single(reopened.Current.Extraction.Recipes).Name);
        Assert.Empty(Directory.GetFiles(paths.SettingsDirectory, "settings.corrupt-*.json"));
    }

    [Fact]
    public void RecipesThatAreNoListReadAsNone()
    {
        var settings = JsonSerializer.Deserialize<ExtractionSettings>("{ \"recipes\": 5 }", JsonSettingsStore.SerializerOptions)!;

        Assert.Empty(settings.Recipes);
    }

    [Fact]
    public async Task TheSessionLogNamesTheActionInTheLanguageOfTheWindow()
    {
        var bench = await ExtractionWorkbench.CreateAsync();
        using var window = await bench.ReadSalesMailAsync();
        await window.CopyCommand.ExecuteAsync(null);

        using var log = new SessionLogViewModel(bench.Harness.Services, bench.Harness.AuditLog, new Core.Audit.AuditLogExporter(new Core.Csv.CsvCodec()));

        var entry = Assert.Single(log.Entries);
        Assert.Equal("Extract values", entry.Action);

        await log.OpenCommand.ExecuteAsync(entry);
        Assert.Equal([bench.Harness.Session.Info.DefaultNamingContext], bench.Harness.Dialogs.PropertiesShown);
    }
}
