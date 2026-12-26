using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Filters;
using AdMng.Core.GroupSync;
using AdMng.Core.PasteList;
using AdMng.Presentation.Filters;
using AdMng.Presentation.GroupSync;
using AdMng.Presentation.Views;
using AdMng.Testing;
using static AdMng.Presentation.Tests.GroupSync.GroupSyncTestBed;

namespace AdMng.Presentation.Tests.GroupSync;

/// <summary>The query sources, the object types and what makes a comparison old (docs/dev/p3-group-sync.md 4 and 11).</summary>
public sealed class GroupSyncSourceTests
{
    private static async Task<GroupSyncViewModel> QueryWindowAsync(GroupSyncTestBed bed, string containerDn)
    {
        var window = await bed.OpenAsync();
        window.SourceKind = GroupSyncSourceKind.Container;
        window.ContainerDn = containerDn;
        return window;
    }

    private static IEnumerable<string?> Added(GroupSyncViewModel window) =>
        window.Rows.Where(r => r.Result == GroupSyncRowResult.Add).Select(r => r.DistinguishedName).Order(StringComparer.Ordinal);

    [Fact]
    public async Task TheTypes_AreOneChoice_ForTheWindowAndTheList()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await ListAsync(window, "jan.kowalski");

        window.IncludeGroups = true;
        Assert.True(window.List.IncludeGroups);
        Assert.Equal(window.Types, window.List.Types);

        window.List.IncludeComputers = true;
        Assert.True(window.IncludeComputers);
        Assert.Equal(window.Types, window.List.Types);

        // The list was looked up with other types: it has to be looked up again.
        Assert.False(window.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task UsersOnly_LeavesANestedGroupAlone_AndGroupsAlsoRemovesIt()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        bed.Harness.Builder.AddMembers(bed.Company.GroupIt, bed.Company.GroupSales);
        using var window = await bed.ComparedAsync("jan.kowalski\nlukasz.wisniewski");

        var group = Row(window, "GG_Sprzedaz");
        Assert.Equal(GroupSyncRowResult.LeftAlone, group.Result);
        Assert.Equal(GroupSyncKeepReason.TypeNotSelected, group.Reason);
        Assert.Equal("Its type is not chosen", group.ReasonText);

        window.IncludeGroups = true;
        await ListAsync(window, "jan.kowalski\nlukasz.wisniewski ");
        await CompareAsync(window);

        Assert.Equal(GroupSyncRowResult.Remove, Row(window, "GG_Sprzedaz").Result);
    }

    [Fact]
    public async Task NoType_CannotBeCompared()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await QueryWindowAsync(bed, bed.Company.AccountingOu);
        Assert.True(window.CompareCommand.CanExecute(null));

        window.IncludeUsers = false;

        Assert.False(window.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task AContainerQuery_WantsDisabledAndHiddenObjects_UnlessOnlyEnabledAreAsked()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        bed.Session.SetValues(bed.Grazyna, Attr.ShowInAdvancedViewOnly, "TRUE");
        using var window = bed.Create();
        await window.SelectGroupAsync(bed.Company.GroupIt);
        window.SourceKind = GroupSyncSourceKind.Container;
        bed.Harness.Dialogs.PickedContainers.Enqueue(bed.Company.AccountingOu);
        await window.PickContainerCommand.ExecuteAsync(null);
        Assert.Equal("contoso.test/Firma/Pracownicy/Księgowość", window.ContainerText);

        await CompareAsync(window);

        Assert.Equal(
            Ordered(bed.Malgorzata, bed.Grazyna, bed.Company.ZbigniewKazmierczak), Added(window));
        Assert.True(Row(window, "Zbigniew Kaźmierczak").IsDisabled);
        Assert.Equal(2, window.RemoveCount);
        Assert.True(window.CanRemoveMissing);

        window.EnabledOnly = true;
        Assert.False(window.HasComparison);
        await CompareAsync(window);

        Assert.Equal(Ordered(bed.Malgorzata, bed.Grazyna), Added(window));
    }

    [Fact]
    public async Task AnEmptyContainer_BlocksRemoving()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await QueryWindowAsync(bed, bed.Company.ComputersOu);

        await CompareAsync(window);

        Assert.Equal(2, window.RemoveCount);
        Assert.False(window.CanRemoveMissing);
        window.RemoveMissing = true;
        Assert.False(window.RemoveMissing);
        Assert.Equal("Removing is blocked: the source gave no object.", window.RemovalNote);
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task OneLevel_ReadsTheContainerAlone()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await QueryWindowAsync(bed, bed.Company.EmployeesOu);
        window.Scope = SearchScope.OneLevel;

        await CompareAsync(window);
        Assert.Equal(0, window.AddCount);

        window.Scope = SearchScope.Subtree;
        await CompareAsync(window);
        Assert.Equal(6, window.AddCount);
    }

    [Fact]
    public async Task ATypedFilter_NarrowsTheContainer_AndAnInvalidOneStopsIt()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await QueryWindowAsync(bed, bed.Company.EmployeesOu);

        window.TypedFilter = "(department=";

        Assert.Equal("The LDAP filter is not valid (check parentheses and escape sequences).", window.FilterError);
        Assert.False(window.CompareCommand.CanExecute(null));

        window.TypedFilter = "department=Sprzedaż";

        Assert.Null(window.FilterError);
        await CompareAsync(window);
        Assert.Equal(
            Ordered(bed.Company.PawelLewandowski, bed.Company.ZanetaSzymanska, bed.Company.BartlomiejKozlowski), Added(window));
    }

    [Fact]
    public async Task ASavedFilter_NarrowsTheContainer_AndItsChangeMakesTheComparisonOld()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var filter = new SavedFilter
        {
            Id = "sprzedaz",
            Name = "Sprzedaż",
            Definition = FilterDefinition.Of(new FilterCondition(Attr.Department, FilterOperator.Equals, "Sprzedaż")),
        };
        await bed.Filters.SaveAsync(filter);
        using var window = await QueryWindowAsync(bed, bed.Company.EmployeesOu);
        window.SavedFilterChoices.Single().IsSelected = true;

        await CompareAsync(window);
        Assert.Equal(3, window.AddCount);

        await bed.Filters.SaveAsync(filter with
        {
            Definition = FilterDefinition.Of(new FilterCondition(Attr.Department, FilterOperator.Equals, "IT")),
        });

        Assert.False(window.HasComparison);
        Assert.True(window.IsSetupStep);
        await CompareAsync(window);
        Assert.Equal(0, window.AddCount);
        Assert.Equal(2, window.KeepCount);
    }

    [Fact]
    public async Task ASavedView_IsReadWithItsFilter()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        await bed.Harness.Views.SaveViewAsync(new SavedView
        {
            Id = "ksg",
            Name = "Księgowe",
            BaseDn = SavedView.ToPortableDn(bed.Company.AccountingOu, bed.Session.Info.DefaultNamingContext),
            Filter = "(title=Księgowa)",
        });
        using var window = await bed.OpenAsync();
        window.SourceKind = GroupSyncSourceKind.SavedView;
        Assert.False(window.CompareCommand.CanExecute(null));
        Assert.Equal(["Księgowe"], window.SavedViews.Select(v => v.Text));
        window.SelectedViewId = "ksg";

        await CompareAsync(window);

        Assert.Equal([bed.Grazyna], Added(window));

        // An edit of the view of the comparison: it is old.
        await bed.Harness.Views.SaveViewAsync(bed.Harness.Views.FindView("ksg")! with { Filter = "(objectClass=user)" });
        Assert.False(window.HasComparison);
        await CompareAsync(window);
        Assert.Equal(3, window.AddCount);
    }

    [Fact]
    public async Task ASavedViewOfAnotherDomain_OrGone_IsRefused_BeforeAnySearch()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        await bed.Harness.Views.SaveViewAsync(new SavedView { Id = "far", Name = "Daleko", BaseDn = "OU=X,DC=inna,DC=test" });
        using var window = await bed.OpenAsync();
        window.SourceKind = GroupSyncSourceKind.SavedView;
        window.SelectedViewId = "far";

        await window.CompareCommand.ExecuteAsync(null);

        Assert.True(window.IsSetupStep);
        Assert.False(window.HasComparison);
        Assert.Equal("The search base is not in the domain of this window.", window.Status.Current.Message);

        await bed.Harness.Views.DeleteViewAsync("far");
        await window.CompareCommand.ExecuteAsync(null);

        Assert.False(window.HasComparison);
        Assert.Contains("The saved view no longer exists", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Contains(window.SavedViews, v => v.Value == "far");
    }

    [Theory]
    [InlineData("typed")]
    [InlineData("view")]
    [InlineData("saved")]
    public async Task AConditionOnASecretAttribute_IsRefused_BeforeAnySearch(string condition)
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        await bed.Harness.Views.SaveViewAsync(new SavedView
        {
            Id = "haslo",
            Name = "Bez hasła lokalnego",
            BaseDn = SavedView.ToPortableDn(bed.Company.AccountingOu, bed.Session.Info.DefaultNamingContext),
            Filter = "(!(msLAPS-Password=*))",
        });
        await bed.Filters.SaveAsync(new SavedFilter
        {
            Id = "klucz",
            Name = "Klucz odzyskiwania",
            Definition = FilterDefinition.Raw("(msFVE-RecoveryPassword=*)"),
        });
        using var window = await QueryWindowAsync(bed, bed.Company.AccountingOu);
        switch (condition)
        {
            case "typed":
                window.TypedFilter = "(&(department=IT)(!(unicodePwd=*)))";
                break;
            case "view":
                window.SourceKind = GroupSyncSourceKind.SavedView;
                window.SelectedViewId = "haslo";
                break;
            default:
                window.SavedFilterChoices.Single().IsSelected = true;
                break;
        }

        bed.Session.ClearOperations();
        await window.CompareCommand.ExecuteAsync(null);

        Assert.False(window.HasComparison);
        Assert.True(window.IsSetupStep);
        Assert.Equal(
            "A condition reads a secret or confidential attribute, so this search cannot be run.", window.Status.Current.Message);
        Assert.DoesNotContain(bed.Session.Operations, o => o.Kind == FakeOperationKind.Search);
    }

    [Theory]
    [InlineData("types")]
    [InlineData("source")]
    [InlineData("list")]
    [InlineData("content")]
    [InlineData("group")]
    [InlineData("lookup")]
    public async Task AChangeOfAListSource_DropsTheComparisonAndTheAcknowledgement(string change)
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nnikt");
        window.RemoveMissing = true;
        window.AcknowledgeGaps = true;

        switch (change)
        {
            case "types":
                window.IncludeContacts = true;
                break;
            case "source":
                window.SourceKind = GroupSyncSourceKind.Container;
                break;
            case "list":
                window.List.Text = "jan.kowalski";
                await window.List.PendingRead;
                break;
            case "content":
                window.List.Content = ListContent.Name;
                break;
            case "group":
                await window.SelectGroupAsync(bed.Company.GroupSales);
                break;
            default:
                await window.List.FindCommand.ExecuteAsync(null);
                break;
        }

        AssertDropped(window);
    }

    [Theory]
    [InlineData("container")]
    [InlineData("scope")]
    [InlineData("filter")]
    [InlineData("enabled")]
    [InlineData("types")]
    [InlineData("source")]
    public async Task AChangeOfAQuerySource_DropsTheComparison(string change)
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await QueryWindowAsync(bed, bed.Company.AccountingOu);
        await CompareAsync(window);
        window.RemoveMissing = true;

        switch (change)
        {
            case "container":
                window.ContainerDn = bed.Company.SalesOu;
                break;
            case "scope":
                window.Scope = SearchScope.OneLevel;
                break;
            case "filter":
                window.TypedFilter = "(department=IT)";
                break;
            case "enabled":
                window.EnabledOnly = true;
                break;
            case "types":
                window.IncludeGroups = true;
                break;
            default:
                window.SourceKind = GroupSyncSourceKind.List;
                break;
        }

        AssertDropped(window);
    }

    private static void AssertDropped(GroupSyncViewModel window)
    {
        Assert.False(window.HasComparison);
        Assert.Empty(window.Rows);
        Assert.True(window.IsSetupStep);
        Assert.False(window.RemoveMissing);
        Assert.False(window.AcknowledgeGaps);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.Equal(string.Empty, window.Summary);
    }

    [Fact]
    public async Task APinnedContainer_LeavesTheComparison()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await QueryWindowAsync(bed, bed.Company.AccountingOu);
        await CompareAsync(window);

        await bed.Harness.Views.PinAsync(bed.Company.SalesOu, "Sprzedaż");

        Assert.True(window.HasComparison);
    }
}
