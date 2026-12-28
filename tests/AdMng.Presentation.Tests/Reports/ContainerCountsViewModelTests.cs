using System.Globalization;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Reports;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Reports;

public sealed class ContainerCountsViewModelTests
{
    private static async Task<ContainerCountsViewModel> ReadAsync(ReportsTestBed bed)
    {
        var window = bed.CreateContainers();
        await window.ReadCommand.ExecuteAsync(null);
        return window;
    }

    private static ContainerCountRowViewModel Row(ContainerCountsViewModel window, string dn) =>
        window.Rows.Single(r => r.DistinguishedName == dn);

    [Fact]
    public async Task Read_ShowsTheTree_WithBothTallies()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateContainers();
        Assert.NotEmpty(window.EmptyMessage);

        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Done, window.Status.Current.Kind);
        Assert.True(window.HasResult);
        Assert.Empty(window.EmptyMessage);
        var domain = window.Rows[0];
        Assert.Equal((0, "contoso.test", "contoso.test", "Domain"), (domain.Depth, domain.Name, domain.Path, domain.TypeText));
        var accounting = Row(window, bed.Company.AccountingOu);
        Assert.Equal((3, 3, 0, 3), (accounting.Depth, accounting.Users, accounting.Groups, accounting.AllTotal));
        var company = Row(window, bed.Company.CompanyOu);
        Assert.Equal((0, 8, 3, 4), (company.Total, company.AllUsers, company.AllComputers, company.AllGroups));
        Assert.Equal("contoso.test/Firma", company.Path);
        Assert.Equal("Organizational Unit", company.TypeText);
        Assert.True(company.IsOrganizationalUnit);
        var users = window.Rows.Single(r => r.Name == "Users");
        Assert.Equal("Container", users.TypeText);
        // A container comes before what is in it, and the domain counts everything below it.
        var order = window.Rows.Select(r => r.DistinguishedName).ToList();
        Assert.True(order.IndexOf(bed.Company.CompanyOu) < order.IndexOf(bed.Company.AccountingOu));
        Assert.Equal(domain.AllTotal, window.Rows.Where(r => r.Depth == 1).Sum(r => r.AllTotal) + domain.Total);
        Assert.Contains($"Containers shown: {window.Rows.Count}; objects: {domain.AllTotal}.", window.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HideEmpty_HidesContainersWithoutObjects_WithoutANewRead()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var empty = bed.Builder.AddOu("Puste", bed.Company.CompanyOu);
        var window = await ReadAsync(bed);
        var all = window.Rows.Count;
        Assert.True(Row(window, empty).IsEmpty);
        var searches = bed.Searches;

        window.HideEmpty = true;

        Assert.DoesNotContain(window.Rows, r => r.DistinguishedName == empty);
        Assert.True(window.Rows.Count < all);
        Assert.Equal(searches, bed.Searches);
        window.HideEmpty = false;
        Assert.Equal(all, window.Rows.Count);
    }

    [Fact]
    public async Task ABaseContainer_CountsOnlyUnderIt()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = bed.CreateContainers();
        bed.Harness.Dialogs.PickedContainers.Enqueue(bed.Company.EmployeesOu);

        await window.PickContainerCommand.ExecuteAsync(null);
        await window.ReadCommand.ExecuteAsync(null);

        Assert.Equal(4, window.Rows.Count);
        Assert.Equal((0, "Pracownicy"), (window.Rows[0].Depth, window.Rows[0].Name));
        Assert.Equal(8, window.Rows[0].AllUsers);
        Assert.Contains("contoso.test/Firma/Pracownicy", window.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stop_ShowsNothing()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Hold(FakeOperationKind.Search, 2, reached, release);
        var window = bed.CreateContainers();

        var reading = window.ReadCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(ReportsTestBed.Token);
        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await reading;

        Assert.Empty(window.Rows);
        Assert.False(window.HasResult);
        Assert.Empty(window.Summary);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.False(window.ExportCsvCommand.CanExecute(null));
    }

    [Fact]
    public async Task ReadFailure_SaysWhy_WithRetry()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        bed.FailSearches();

        var window = await ReadAsync(bed);

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.NotNull(window.Status.Current.Action);
        Assert.Empty(window.Rows);
    }

    [Fact]
    public async Task ExportCsv_WritesTheShownRows()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        bed.Builder.AddOu("Puste", bed.Company.CompanyOu);
        var window = await ReadAsync(bed);
        window.HideEmpty = true;
        var path = bed.SaveTo("counts.csv");

        await window.ExportCsvCommand.ExecuteAsync(null);

        var lines = ReportsTestBed.Lines(path);
        Assert.Equal(window.Rows.Count + 1, lines.Count);
        Assert.StartsWith("Path,Type,Users,Computers,Groups,Contacts,Total,Users with sub-containers", lines[0], StringComparison.Ordinal);
        Assert.Contains(lines, l => l.StartsWith("contoso.test/Firma/Pracownicy/IT,Organizational Unit,2,0,0,0,2,2,0,0,0,2,", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("Puste", StringComparison.Ordinal));
        Assert.StartsWith("Object counts per OU_", bed.Harness.Files.LastDefaultFileName!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARow_CanBeShownInTheTree_OrGoToExtractValues()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);
        var it = Row(window, bed.Company.ItOu);
        window.SelectedItem = it;

        window.ShowInTreeCommand.Execute(null);
        await window.ExtractValuesCommand.ExecuteAsync(it);

        Assert.Equal([bed.Company.ItOu], bed.Located);
        var start = Assert.Single(bed.Harness.Dialogs.ExtractionStarts);
        Assert.Equal((ExtractionSourceKind.Container, bed.Company.ItOu), (start.Kind, start.Dn));
        Assert.False(bed.CreateContainers(locator: false).ShowInTreeCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheEndOfTheSession_DropsTheResult()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.Empty(window.Rows);
        Assert.False(window.HasResult);
        Assert.False(window.ReadCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
    }

    [Fact]
    public async Task ANewLanguage_RefreshesTheTexts()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Liczba obiektów w OU – contoso.test", window.WindowTitle);
        Assert.Equal("Jednostka organizacyjna", Row(window, bed.Company.CompanyOu).TypeText);
        Assert.Contains("Pokazane kontenery: ", window.Summary, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatIsLogged_AndToString_HoldNoNames()
    {
        using var bed = await ReportsTestBed.CreateAsync();
        var window = await ReadAsync(bed);

        Assert.DoesNotContain("Firma", bed.Log.AllText, StringComparison.Ordinal);
        Assert.DoesNotContain("Firma", window.ToString(), StringComparison.Ordinal);
        Assert.All(window.Rows, r => Assert.DoesNotContain("Firma", r.ToString(), StringComparison.Ordinal));
    }
}
