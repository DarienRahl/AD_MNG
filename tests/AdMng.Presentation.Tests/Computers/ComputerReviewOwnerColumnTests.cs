using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Computers;
using AdMng.Presentation.Computers;
using static AdMng.Presentation.Tests.Computers.ComputerScenario;

namespace AdMng.Presentation.Tests.Computers;

/// <summary>Every list of the computer review says who owns the computer (<c>managedBy</c>), docs/dev/p3-daily-small.md 5.</summary>
public class ComputerReviewOwnerColumnTests
{
    [Theory]
    [InlineData(ComputerReport.EndOfSupport)]
    [InlineData(ComputerReport.Releases)]
    [InlineData(ComputerReport.Inactive)]
    [InlineData(ComputerReport.NeverLoggedOn)]
    [InlineData(ComputerReport.ServersWithoutOwner)]
    [InlineData(ComputerReport.UnexpectedContainer)]
    [InlineData(ComputerReport.Disabled)]
    [InlineData(ComputerReport.WithoutOperatingSystem)]
    public void EveryList_HasTheOwnerOnce_BeforeTheContainer(ComputerReport report)
    {
        var columns = ComputerReviewColumns.For(report, withSites: false);
        var withSites = ComputerReviewColumns.For(report, withSites: true);

        Assert.Single(columns, ComputerReviewColumns.Owner);
        Assert.Single(withSites, ComputerReviewColumns.Owner);
        Assert.Equal(ComputerReviewColumns.Container, columns[^1]);
        var owner = columns.ToList().IndexOf(ComputerReviewColumns.Owner);
        Assert.True(owner > 0 && owner < columns.Count - 1);
        Assert.True(withSites.ToList().IndexOf(ComputerReviewColumns.Owner) < withSites.ToList().IndexOf(ComputerReviewColumns.Site));
    }

    [Fact]
    public async Task TheOwner_IsShownInEveryList_AsResolved_AndGoesIntoTheExport()
    {
        var scenario = await ComputerScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        session.SetValues(scenario.Sample.Disabled, Attr.ManagedBy, scenario.Company.ZbigniewKazmierczak);
        session.SetValues(scenario.Sample.Inactive, Attr.ManagedBy, scenario.Company.JanKowalski);
        session.SetValues(scenario.Sample.Prestaged, Attr.ManagedBy, "CN=Józef Usunięty,OU=Firma,DC=contoso,DC=test");
        using var review = await scenario.RunAsync();

        Assert.Equal("Zbigniew Kaźmierczak (owner's account disabled)", Row(review, ComputerReport.Disabled, "OLD-PC401")[ComputerReviewColumns.Owner]);
        Assert.Equal("Jan Kowalski", Row(review, ComputerReport.Inactive, "WAW-PC108")[ComputerReviewColumns.Owner]);
        Assert.Equal("Józef Usunięty (owner deleted)", Row(review, ComputerReport.NeverLoggedOn, "PREST-PC201")[ComputerReviewColumns.Owner]);
        Assert.Equal(
            "Józef Usunięty (owner deleted)", Row(review, ComputerReport.WithoutOperatingSystem, "PREST-PC201")[ComputerReviewColumns.Owner]);
        Assert.Equal("no owner", Row(review, ComputerReport.UnexpectedContainer, "NEW-PC301")[ComputerReviewColumns.Owner]);
        Assert.Contains(review.Columns, c => c.Id == ComputerReviewColumns.Owner && c.Header == "Owner");

        review.SelectedTile = review.Tiles.Single(t => t.Report == ComputerReport.Disabled);
        var path = Path.Combine(Path.GetTempPath(), $"admng-owner-{Guid.NewGuid():N}.csv");
        harness.Files.NextSavePath = path;
        try
        {
            await review.ExportCsvCommand.ExecuteAsync(null);
            var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
            Assert.Contains("Owner", lines[0], StringComparison.Ordinal);
            Assert.Contains("Zbigniew Kaźmierczak (owner's account disabled)", lines[1], StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("en-US", "Owner")]
    [InlineData("pl-PL", "Właściciel")]
    public void TheHeaderOfTheOwnerColumn_IsInBothLanguages(string culture, string header)
    {
        // The exact text: a missing Polish entry would fall back to the English one.
        var localizer = new Presentation.Localization.ResxLocalizer(CultureInfo.GetCultureInfo(culture));

        Assert.Equal(header, localizer["ComputerReview.Column.Owner"]);
    }
}
