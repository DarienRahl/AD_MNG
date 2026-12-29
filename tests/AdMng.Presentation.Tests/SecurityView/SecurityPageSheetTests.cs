using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.SecurityView;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using static AdMng.Presentation.Tests.SecurityView.SecurityViewHarness;

namespace AdMng.Presentation.Tests.SecurityView;

/// <summary>The Security tab in the property sheet, and what its view binds to besides the read (p5-security-view.md).</summary>
public class SecurityPageSheetTests
{
    private const string Everyone = "S-1-1-0";
    private const string AuthenticatedUsers = "S-1-5-11";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<SecurityViewHarness> CreateJanAsync(string culture = "en-US")
    {
        var harness = await SecurityViewHarness.CreateAsync(culture);
        harness.AddAces(harness.Company.JanKowalski, Deny(0x10040, Everyone), Allow(0x20, AuthenticatedUsers));
        return harness;
    }

    [Fact]
    public async Task EverySheet_HasTheTabAfterObject_AndReadsNoDescriptorUntilItIsShown()
    {
        var harness = await SecurityViewHarness.CreateAsync();
        var company = harness.Company;
        foreach (var dn in new[]
        {
            company.JanKowalski, company.GroupIt, company.CompanyOu, company.Computer1, harness.B2.Builder.DomainDn,
            harness.B2.Builder.UsersDn,
        })
        {
            using var sheet = harness.B2.Factory.CreatePropertySheet(dn);
            harness.Session.ClearOperations();

            await sheet.InitializeAsync();

            var page = Assert.Single(sheet.Pages.OfType<SecurityPageViewModel>());
            var keys = sheet.Pages.Select(p => p.Key).ToList();
            Assert.Equal(keys.IndexOf(L.Pages.Object) + 1, sheet.Pages.IndexOf(page));
            Assert.Equal("Security", page.Title);
            Assert.Empty(page.Rows);
            // The check boxes of the permission options read the DACL with the sheet; only this tab asks for the owner too.
            Assert.DoesNotContain(harness.Session.Operations, o => AsksForTheOwner(o));

            sheet.SelectedPage = page;
            await B2Harness.WaitUntilAsync(() => !page.IsLoading && page.Rows.Count > 0);

            Assert.Null(page.Error);
            Assert.Equal(PageStatusKind.Idle, page.Status.Current.Kind);
            Assert.Contains(harness.Session.Operations, o => AsksForTheOwner(o));
            Assert.Empty(harness.Session.Writes);
        }
    }

    private static bool AsksForTheOwner(FakeOperation operation) =>
        operation.Search is { } search && search.SecurityDescriptorParts.HasFlag(SecurityDescriptorRights.Owner);

    [Fact]
    public async Task TheSheetsPage_AsksTheGlobalCatalogOfTheSheetsDc_AndExportsThroughTheSheet()
    {
        const string foreign = "S-1-5-21-1111-2222-3333-4444";
        var harness = await SecurityViewHarness.CreateAsync(factoryWithConnector: true);
        harness.Session.Info = harness.Session.Info with { IsGlobalCatalogReady = true };
        harness.AddAces(harness.Company.JanKowalski, Allow(0x20, foreign));
        using var sheet = harness.B2.Factory.CreatePropertySheet(harness.Company.JanKowalski);
        await sheet.InitializeAsync();
        var page = sheet.Pages.OfType<SecurityPageViewModel>().Single();

        sheet.SelectedPage = page;
        await B2Harness.WaitUntilAsync(() => !page.IsLoading && page.Rows.Count > 0);

        Assert.Equal(1, harness.B2.Connector.GlobalCatalogConnectCount);
        var path = Path.Combine(Path.GetTempPath(), $"admng-security-sheet-{Guid.NewGuid():N}.csv");
        try
        {
            harness.B2.Files.NextSavePath = path;
            await page.ExportCommand.ExecuteAsync(null);
            Assert.Equal(page.Rows.Count + 1, (await File.ReadAllLinesAsync(path, Ct)).Length);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>A sample company without descriptors, as the UI tests that walk through every tab open it.</summary>
    [Fact]
    public async Task AnObjectWithoutADescriptor_IsIdle_WithANote()
    {
        var b2 = await B2Harness.CreateAsync();
        using var sheet = b2.Factory.CreatePropertySheet(b2.Company.JanKowalski);
        await sheet.InitializeAsync();
        var page = sheet.Pages.OfType<SecurityPageViewModel>().Single();

        sheet.SelectedPage = page;
        await B2Harness.WaitUntilAsync(() => !page.IsLoading);

        Assert.Null(page.Error);
        Assert.False(page.Status.IsWorking);
        Assert.Equal(PageStatusKind.Idle, page.Status.Current.Kind);
        Assert.Same(EmptyListState.None, page.EmptyState);
    }

    [Fact]
    public async Task TheRow_AndTheGroup_HaveTheTextsOfTheirMarks()
    {
        var harness = await CreateJanAsync("pl-PL");
        var page = await harness.OpenAsync(harness.Company.JanKowalski);

        var risky = page.Rows[1];
        Assert.Equal((StatusPillKind.Error, "Wysokie", "może zapisywać wszystkie właściwości"), (risky.RiskKind, risky.RiskLevelText, risky.RiskReasonText));
        Assert.StartsWith("Użytkownicy uwierzytelnieni, Zezwalaj, ", risky.AccessibleName, StringComparison.Ordinal);
        Assert.Contains(risky.RiskText, risky.AccessibleName, StringComparison.Ordinal);
        Assert.Equal(AuthenticatedUsers, risky.PrincipalDetails);

        var deny = page.Rows[0];
        Assert.Equal((StatusPillKind.Unknown, string.Empty, string.Empty), (deny.RiskKind, deny.RiskLevelText, deny.RiskReasonText));
        Assert.Contains(deny.SettingText, deny.AccessibleName, StringComparison.Ordinal);

        // An inherited entry says where it comes from once it is known.
        var inherited = page.Rows[^1];
        Assert.Contains("Dziedziczony z: Nie ustalono źródła", inherited.AccessibleName, StringComparison.Ordinal);

        page.IsGroupedByPrincipal = true;
        var group = Assert.Single(page.Groups, g => g.Sid == AuthenticatedUsers);
        Assert.True(group.IsRisky);
        Assert.Equal(StatusPillKind.Error, group.RiskKind);
        Assert.Equal($"Użytkownicy uwierzytelnieni, {group.Summary}, Wysokie", group.AccessibleName);
        Assert.False(Assert.Single(page.Groups, g => g.Sid == Everyone).IsRisky);
    }

    [Fact]
    public async Task ThePrincipalChoice_OfAList_IgnoresALostSelection()
    {
        var harness = await CreateJanAsync();
        var page = await harness.OpenAsync(harness.Company.JanKowalski);
        Assert.Null(page.SelectedPrincipal!.Sid);

        var everyone = page.PrincipalChoices.Single(c => c.Sid == Everyone);
        page.SelectedPrincipal = everyone;
        Assert.Equal(Everyone, page.PrincipalSid);
        Assert.Equal(everyone, page.SelectedPrincipal);

        page.SelectedPrincipal = null;
        Assert.Equal(Everyone, page.PrincipalSid);

        await page.RefreshCommand.ExecuteAsync(null);
        Assert.Equal(Everyone, page.SelectedPrincipal!.Sid);
    }

    [Fact]
    public async Task FiltersThatHideEverything_AreSaid_AndCleared()
    {
        var harness = await CreateJanAsync();
        var page = await harness.OpenAsync(harness.Company.JanKowalski);
        var all = page.Rows.Count;
        Assert.Same(EmptyListState.None, page.EmptyState);

        page.FilterText = "nie-ma-takiego";
        page.AccessFilter = SecurityAccessFilter.Deny;
        page.RiskyOnly = true;
        page.ShowInherited = false;

        Assert.Empty(page.Rows);
        Assert.Equal("No entry matches the filters.", page.EmptyState.Message);
        Assert.Equal("Clear filters", page.EmptyState.ActionText);

        page.EmptyState.ActionCommand!.Execute(null);

        Assert.Equal(all, page.Rows.Count);
        Assert.Equal((string.Empty, SecurityAccessFilter.All, false, true), (page.FilterText, page.AccessFilter, page.RiskyOnly, page.ShowInherited));
        Assert.Null(page.PrincipalSid);
        Assert.Same(EmptyListState.None, page.EmptyState);
    }
}
