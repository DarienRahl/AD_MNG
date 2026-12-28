using AdMng.Core.ActiveDirectory;
using AdMng.Core.RareTabs;
using AdMng.Core.Directory;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using H = AdMng.Presentation.Tests.RareTabs.RareTabsHarness;

namespace AdMng.Presentation.Tests.RareTabs;

/// <summary>The fields of the Dial-in tab: values, live validation, operations through the change plan, revert.</summary>
public class DialInPageTests
{
    private static async Task<(H Harness, PropertySheetViewModel Sheet)> OpenAsync()
    {
        var harness = await H.CreateAsync();
        var sheet = await harness.OpenAsync(harness.Sample.DialInUser);
        return (harness, sheet);
    }

    private static DialInAccessFieldViewModel Access(PropertySheetViewModel sheet) => H.Field<DialInAccessFieldViewModel>(sheet, L.Pages.DialIn);

    private static CallbackFieldViewModel Callback(PropertySheetViewModel sheet) => H.Field<CallbackFieldViewModel>(sheet, L.Pages.DialIn);

    private static StaticAddressFieldViewModel Address(PropertySheetViewModel sheet) => H.Field<StaticAddressFieldViewModel>(sheet, L.Pages.DialIn);

    private static StaticRoutesFieldViewModel Routes(PropertySheetViewModel sheet) => H.Field<StaticRoutesFieldViewModel>(sheet, L.Pages.DialIn);

    [Fact]
    public async Task Load_ShowsTheStoredValues()
    {
        var (_, sheet) = await OpenAsync();

        Assert.True(Access(sheet).IsAllow);
        Assert.True(Callback(sheet).IsAlways);
        Assert.Equal("+48 22 000 00 00", Callback(sheet).Number);
        Assert.True(Address(sheet).IsAssigned);
        Assert.Equal("192.168.1.1", Address(sheet).Address);
        var routes = Routes(sheet).Routes;
        Assert.Equal(2, routes.Count);
        Assert.Equal("10.20.0.0/16", routes[0].Destination);
        Assert.Equal("0.0.0.0", routes[0].Gateway);
        Assert.Equal("1", routes[0].Metric);
        Assert.False(routes[1].IsParsed);
        Assert.Equal("nietypowy wpis", routes[1].Destination);
        Assert.NotEmpty(routes[1].Note);
        Assert.DoesNotContain("10.20", routes[0].ToString()!, StringComparison.Ordinal);
        Assert.False(sheet.HasChanges);
    }

    [Theory]
    [InlineData(DialInAccess.Deny, "FALSE")]
    [InlineData(DialInAccess.ControlThroughPolicy, null)]
    public async Task Access_IsWrittenOrCleared(DialInAccess access, string? expected)
    {
        var (harness, sheet) = await OpenAsync();

        if (access == DialInAccess.Deny)
        {
            Access(sheet).IsDeny = true;
        }
        else
        {
            Access(sheet).IsPolicy = true;
        }

        Assert.Equal(access, Access(sheet).SelectedAccess);
        Assert.True(sheet.HasChanges);
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal(expected is null ? [] : [expected], harness.Values(harness.Sample.DialInUser, Attr.AllowDialin));
        Assert.Equal(["+48 22 000 00 00"], harness.Values(harness.Sample.DialInUser, Attr.RadiusCallbackNumber));
        Assert.False(sheet.HasChanges);
        Assert.Contains(harness.B2.AuditLog.Entries, e => e.Attribute == Attr.AllowDialin && e.Succeeded);
    }

    [Fact]
    public async Task Callback_SetByCaller_AndNone()
    {
        var (harness, sheet) = await OpenAsync();
        var dn = harness.Sample.DialInUser;

        Callback(sheet).IsSetByCaller = true;
        Assert.False(Callback(sheet).IsNumberEnabled);
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Empty(harness.Values(dn, Attr.RadiusCallbackNumber));
        Assert.Equal(["4"], harness.Values(dn, Attr.RadiusServiceType));
        Assert.True(Callback(sheet).IsSetByCaller);

        Callback(sheet).IsNone = true;
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Empty(harness.Values(dn, Attr.RadiusServiceType));
        Assert.True(Callback(sheet).IsNone);
    }

    [Fact]
    public async Task APaddedStoredCallbackNumber_IsNoChange_AndStaysAsItIs()
    {
        var harness = await H.CreateAsync();
        var dn = harness.Sample.DialInUser;
        harness.Session.SetValues(dn, Attr.RadiusCallbackNumber, "555 0100 ");
        harness.Session.SetValues(dn, Attr.RadiusServiceType, []);
        var sheet = await harness.OpenAsync(dn);

        Assert.False(sheet.HasChanges);
        Access(sheet).IsDeny = true;
        harness.Session.ClearOperations();
        Assert.True(await sheet.ApplyChangesAsync());

        var written = Assert.Single(harness.Session.Writes).Modifications.Select(m => m.Attribute);
        Assert.All(written, a => Assert.Equal(Attr.AllowDialin, a));
        Assert.Equal(["555 0100 "], harness.Values(dn, Attr.RadiusCallbackNumber));
        Assert.Empty(harness.Values(dn, Attr.RadiusServiceType));
    }

    [Fact]
    public async Task Callback_Always_NeedsAnAsciiNumber()
    {
        var (harness, sheet) = await OpenAsync();
        var callback = Callback(sheet);
        callback.IsNone = true;
        Assert.True(await sheet.ApplyChangesAsync());
        callback = Callback(sheet);

        callback.IsAlways = true;
        Assert.True(callback.IsNumberEnabled);
        Assert.Equal("A value is required.", callback.Error);
        Assert.False(sheet.ApplyCommand.CanExecute(null));

        callback.Number = "numer ż";
        Assert.NotNull(callback.Error);
        Assert.True(sheet.HasErrors);

        callback.Number = "  600 100 200  ";
        Assert.Null(callback.Error);
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal(["600 100 200"], harness.Values(harness.Sample.DialInUser, Attr.RadiusCallbackNumber));
        Assert.Equal(["4"], harness.Values(harness.Sample.DialInUser, Attr.RadiusServiceType));
    }

    [Fact]
    public async Task StaticAddress_IsValidatedWrittenAndCleared()
    {
        var (harness, sheet) = await OpenAsync();
        var dn = harness.Sample.DialInUser;
        var address = Address(sheet);

        address.Address = "10.0.0";
        Assert.Equal("Enter an IPv4 address such as 10.0.0.1.", address.Error);
        Assert.False(sheet.ApplyCommand.CanExecute(null));

        address.Address = "10.0.0.1";
        Assert.Null(address.Error);
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Equal(["167772161"], harness.Values(dn, Attr.RadiusFramedIpAddress));

        address = Address(sheet);
        address.Address = "010.000.000.001";
        Assert.False(address.IsDirty);

        address.IsAssigned = false;
        Assert.False(address.IsAddressEnabled);
        Assert.True(await sheet.ApplyChangesAsync());
        Assert.Empty(harness.Values(dn, Attr.RadiusFramedIpAddress));
        Assert.False(Address(sheet).IsAssigned);
    }

    [Fact]
    public async Task Routes_AreValidatedAddedRemovedAndKeptAsTheyAre()
    {
        var (harness, sheet) = await OpenAsync();
        var routes = Routes(sheet);
        Assert.False(routes.AddCommand.CanExecute(null));

        routes.NewDestination = "10.30.0.0";
        routes.AddCommand.Execute(null);
        Assert.Equal("The prefix length must be a number from 0 to 32.", routes.NewRouteError);

        routes.NewPrefixLength = "33";
        routes.AddCommand.Execute(null);
        Assert.NotNull(routes.NewRouteError);

        routes.NewPrefixLength = "24";
        routes.NewGateway = "brama";
        routes.AddCommand.Execute(null);
        Assert.StartsWith("The gateway", routes.NewRouteError, StringComparison.Ordinal);

        routes.NewGateway = string.Empty;
        routes.NewMetric = "-1";
        routes.AddCommand.Execute(null);
        Assert.StartsWith("The metric", routes.NewRouteError, StringComparison.Ordinal);

        routes.NewMetric = string.Empty;
        routes.AddCommand.Execute(null);
        Assert.Null(routes.NewRouteError);
        Assert.Equal(string.Empty, routes.NewDestination);
        Assert.Equal(3, routes.Routes.Count);
        Assert.True(routes.IsDirty);

        routes.NewDestination = "10.30.0.0";
        routes.NewPrefixLength = "24";
        routes.AddCommand.Execute(null);
        Assert.Equal("This value is already in the list.", routes.NewRouteError);

        Assert.False(routes.RemoveCommand.CanExecute(null));
        routes.SelectedRoute = routes.Routes[0];
        routes.RemoveCommand.Execute(null);
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal(
            ["10.30.0.0/24 0.0.0.0 1", "nietypowy wpis"],
            harness.Values(harness.Sample.DialInUser, Attr.RadiusFramedRoute).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Revert_RestoresEveryField_AndNothingIsWritten()
    {
        var (harness, sheet) = await OpenAsync();
        var access = Access(sheet);
        var callback = Callback(sheet);
        var address = Address(sheet);
        var routes = Routes(sheet);

        access.IsDeny = true;
        callback.IsNone = true;
        address.IsAssigned = false;
        routes.SelectedRoute = routes.Routes[1];
        routes.RemoveCommand.Execute(null);
        Assert.True(sheet.HasChanges);

        H.Page<FieldsPageViewModel>(sheet, L.Pages.DialIn).Revert();

        Assert.False(sheet.HasChanges);
        Assert.True(access.IsAllow);
        Assert.True(callback.IsAlways);
        Assert.Equal("+48 22 000 00 00", callback.Number);
        Assert.True(address.IsAssigned);
        Assert.Equal(2, routes.Routes.Count);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task WithoutPermission_TheFieldsAreReadOnly()
    {
        var harness = await H.CreateAsync();
        harness.Session.SetPermissions(harness.Sample.DialInUser, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>([Attr.AllowDialin, Attr.Description], StringComparer.OrdinalIgnoreCase),
        });
        var sheet = await harness.OpenAsync(harness.Sample.DialInUser);

        Assert.False(Access(sheet).IsReadOnly);
        Assert.True(Callback(sheet).IsReadOnly);
        Assert.Equal("You do not have permission to change this value.", Callback(sheet).ReadOnlyReason);
        Assert.False(Callback(sheet).IsNumberEnabled);
        Assert.True(Address(sheet).IsReadOnly);
        var routes = Routes(sheet);
        Assert.True(routes.IsReadOnly);
        routes.NewDestination = "10.0.0.0";
        routes.SelectedRoute = routes.Routes[0];
        Assert.False(routes.AddCommand.CanExecute(null));
        Assert.False(routes.RemoveCommand.CanExecute(null));
    }

    [Fact]
    public async Task AComputer_WithoutValues_CanBeGivenThem()
    {
        var harness = await H.CreateAsync();
        var sheet = await harness.OpenAsync(harness.Sample.CachedComputer);

        Assert.True(Access(sheet).IsPolicy);
        Assert.True(Callback(sheet).IsNone);
        Assert.False(Address(sheet).IsAssigned);
        Assert.Empty(Routes(sheet).Routes);

        Access(sheet).IsAllow = true;
        Address(sheet).IsAssigned = true;
        Address(sheet).Address = "10.1.2.3";
        Assert.True(await sheet.ApplyChangesAsync());

        Assert.Equal(["TRUE"], harness.Values(harness.Sample.CachedComputer, Attr.AllowDialin));
        Assert.Equal(["167838211"], harness.Values(harness.Sample.CachedComputer, Attr.RadiusFramedIpAddress));
    }
}
