using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.Dialogs;
using H = AdMng.Presentation.Tests.RareTabs.RareTabsHarness;

namespace AdMng.Presentation.Tests.RareTabs;

/// <summary>Which object shows which of the rarer ADUC tabs, and where (docs/dev/p6-aduc-tabs.md 1 and 5).</summary>
public class RareTabVisibilityTests
{
    private static List<string> Keys(PropertySheetViewModel sheet) => [.. sheet.Pages.Select(p => p.Key)];

    [Fact]
    public async Task User_HasDialInAndUnixAfterMemberOf()
    {
        var harness = await H.CreateAsync();
        var keys = Keys(await harness.OpenAsync(harness.Sample.UnixUser));

        var memberOf = keys.IndexOf(L.Pages.MemberOf);
        Assert.Equal([L.Pages.DialIn, L.Pages.UnixAttributes], keys.Skip(memberOf + 1).Take(2));
        Assert.DoesNotContain(L.Pages.PasswordReplication, keys);
    }

    [Fact]
    public async Task ReadOnlyDomainController_HasThePolicyAfterDelegationAndDialInAfterManagedBy()
    {
        var harness = await H.CreateAsync();
        var keys = Keys(await harness.OpenAsync(harness.Sample.Rodc));

        Assert.Equal(keys.IndexOf(L.Pages.Delegation) + 1, keys.IndexOf(L.Pages.PasswordReplication));
        Assert.Equal(keys.IndexOf(L.Pages.ManagedBy) + 1, keys.IndexOf(L.Pages.DialIn));
        Assert.DoesNotContain(L.Pages.UnixAttributes, keys);
    }

    [Fact]
    public async Task OtherComputers_HaveDialInButNoPolicy()
    {
        var harness = await H.CreateAsync();

        foreach (var computer in new[] { harness.Sample.CachedComputer, harness.B2.Builder.DomainControllerDn, harness.B2.Company.Computer1 })
        {
            var keys = Keys(await harness.OpenAsync(computer));
            Assert.Contains(L.Pages.DialIn, keys);
            Assert.DoesNotContain(L.Pages.PasswordReplication, keys);
        }
    }

    [Fact]
    public async Task Group_HasUnixAfterManagedBy_AndNoDialIn()
    {
        var harness = await H.CreateAsync();
        var keys = Keys(await harness.OpenAsync(harness.Sample.UnixUsersGroup));

        Assert.Equal(keys.IndexOf(L.Pages.ManagedBy) + 1, keys.IndexOf(L.Pages.UnixAttributes));
        Assert.DoesNotContain(L.Pages.DialIn, keys);
    }

    [Fact]
    public async Task Contact_HasNone()
    {
        var harness = await H.CreateAsync();
        var contact = harness.B2.Builder.AddContact("Kontakt", "Zewnętrzny", harness.Sample.Ou);

        var keys = Keys(await harness.OpenAsync(contact));

        Assert.DoesNotContain(L.Pages.DialIn, keys);
        Assert.DoesNotContain(L.Pages.UnixAttributes, keys);
        Assert.DoesNotContain(L.Pages.PasswordReplication, keys);
    }

    [Fact]
    public async Task ASchemaWithoutTheAttributes_ShowsNone()
    {
        var harness = await B2Harness.CreateAsync();
        var sheet = harness.Factory.CreatePropertySheet(harness.Company.Computer1);
        await sheet.InitializeAsync();

        var keys = Keys(sheet);

        Assert.DoesNotContain(L.Pages.DialIn, keys);
        Assert.DoesNotContain(L.Pages.UnixAttributes, keys);
        Assert.DoesNotContain(L.Pages.PasswordReplication, keys);
    }

    [Fact]
    public async Task PolishTitles()
    {
        var harness = await H.CreateAsync("pl-PL");

        var user = await harness.OpenAsync(harness.Sample.UnixUser);
        var rodc = await harness.OpenAsync(harness.Sample.Rodc);

        Assert.Equal("Telefonowanie", H.Page<FieldsPageViewModel>(user, L.Pages.DialIn).Title);
        Assert.Equal("Atrybuty systemu UNIX", H.Page<FieldsPageViewModel>(user, L.Pages.UnixAttributes).Title);
        Assert.Equal("Zasady replikacji haseł", H.Page<PasswordReplicationPageViewModel>(rodc, L.Pages.PasswordReplication).Title);
    }
}
