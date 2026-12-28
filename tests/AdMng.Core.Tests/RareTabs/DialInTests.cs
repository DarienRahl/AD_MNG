using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.RareTabs;

namespace AdMng.Core.Tests.RareTabs;

public class DialInTests : RareTabTestBase
{
    private async Task<DialInSettings> ReadSettingsAsync(string dn) =>
        DialInSettings.Read(await ReadAsync(dn, DialInSettings.Attributes));

    private Task<BatchResult> ApplyAsync(string dn, DialInSettings from, DialInSettings to) =>
        ApplyAsync(dn, [.. from.OperationsTo(to)]);

    private static FramedIpv4Address Address(string dotted)
    {
        Assert.True(FramedIpv4Address.TryParse(dotted, out var address));
        return address;
    }

    private static Dictionary<string, IReadOnlyList<string>> Written(IReadOnlyList<SetValuesOperation> operations) =>
        operations.ToDictionary(o => o.Attribute, o => o.Values);

    [Fact]
    public async Task Read_ShowsAllValues()
    {
        var settings = await ReadSettingsAsync(Sample.DialInUser);

        Assert.Equal(DialInAccess.Allow, settings.Access);
        Assert.Equal(CallbackMode.Always, settings.Callback);
        Assert.Equal("+48 22 000 00 00", settings.CallbackNumber);
        Assert.Equal(4, settings.ServiceType);
        Assert.Equal("192.168.1.1", settings.StaticAddress.ToString());
        Assert.Equal(2, settings.Routes.Count);
        Assert.Single(settings.Routes, r => r.IsParsed && r.PrefixLength == 16);
        Assert.Single(settings.Routes, r => !r.IsParsed && r.Text == "nietypowy wpis");
    }

    [Fact]
    public async Task Read_OfAnAccountWithoutDialIn_IsControlThroughPolicy()
    {
        var settings = await ReadSettingsAsync(Sample.UnixUser);

        Assert.Equal(DialInAccess.ControlThroughPolicy, settings.Access);
        Assert.Equal(CallbackMode.None, settings.Callback);
        Assert.Empty(settings.CallbackNumber);
        Assert.Null(settings.ServiceType);
        Assert.Null(settings.StaticAddress);
        Assert.Empty(settings.Routes);
    }

    [Theory]
    [InlineData(null, null, CallbackMode.None)]
    [InlineData(1, null, CallbackMode.None)]
    [InlineData(4, null, CallbackMode.SetByCaller)]
    [InlineData(4, "123", CallbackMode.Always)]
    [InlineData(null, "123", CallbackMode.Always)]
    public async Task CallbackMode_FollowsServiceTypeAndNumber(int? serviceType, string? number, CallbackMode expected)
    {
        var dn = Builder.AddUser("Test", "Ćwik", Sample.Ou, new Dictionary<string, object?>
        {
            [Attr.RadiusServiceType] = serviceType,
            [Attr.RadiusCallbackNumber] = number,
        });

        Assert.Equal(expected, (await ReadSettingsAsync(dn)).Callback);
    }

    [Fact]
    public async Task UnchangedSettings_WriteNothing()
    {
        var settings = await ReadSettingsAsync(Sample.DialInUser);

        Assert.Empty(settings.OperationsTo(settings with { }));

        // The order of the routes does not matter.
        Assert.Empty(settings.OperationsTo(settings with { Routes = [.. settings.Routes.Reverse()] }));
    }

    [Theory]
    [InlineData(DialInAccess.ControlThroughPolicy, new string[0])]
    [InlineData(DialInAccess.Deny, new[] { "FALSE" })]
    public async Task Access_IsWrittenAndRolledBack(DialInAccess access, string[] expected)
    {
        var settings = await ReadSettingsAsync(Sample.DialInUser);

        var operation = Assert.Single(settings.OperationsTo(settings with { Access = access }));
        var result = await ApplyAsync(Sample.DialInUser, operation);

        Assert.Equal(Attr.AllowDialin, operation.Attribute);
        Assert.Equal(expected, Values(Sample.DialInUser, Attr.AllowDialin));
        await RollbackAsync(result);
        Assert.Equal(["TRUE"], Values(Sample.DialInUser, Attr.AllowDialin));
    }

    [Fact]
    public async Task Callback_ToNone_ClearsTheNumberAndTheCallbackServiceType()
    {
        var settings = await ReadSettingsAsync(Sample.DialInUser);

        var result = await ApplyAsync(Sample.DialInUser, settings, settings with { Callback = CallbackMode.None });

        Assert.Empty(Values(Sample.DialInUser, Attr.RadiusCallbackNumber));
        Assert.Empty(Values(Sample.DialInUser, Attr.RadiusServiceType));
        Assert.Equal(CallbackMode.None, (await ReadSettingsAsync(Sample.DialInUser)).Callback);
        await RollbackAsync(result);
        Assert.Equal(["+48 22 000 00 00"], Values(Sample.DialInUser, Attr.RadiusCallbackNumber));
        Assert.Equal(["4"], Values(Sample.DialInUser, Attr.RadiusServiceType));
    }

    [Fact]
    public async Task Callback_ToSetByCaller_KeepsTheServiceTypeAndClearsTheNumber()
    {
        var settings = await ReadSettingsAsync(Sample.DialInUser);

        var result = await ApplyAsync(Sample.DialInUser, settings, settings with { Callback = CallbackMode.SetByCaller });

        Assert.Empty(Values(Sample.DialInUser, Attr.RadiusCallbackNumber));
        Assert.Equal(["4"], Values(Sample.DialInUser, Attr.RadiusServiceType));
        Assert.Equal(CallbackMode.SetByCaller, (await ReadSettingsAsync(Sample.DialInUser)).Callback);
        await RollbackAsync(result);
        Assert.Equal(["+48 22 000 00 00"], Values(Sample.DialInUser, Attr.RadiusCallbackNumber));
    }

    [Fact]
    public async Task Callback_ToAlways_SetsServiceTypeAndTrimmedNumber()
    {
        var settings = await ReadSettingsAsync(Sample.UnixUser);

        var operations = settings.OperationsTo(settings with { Callback = CallbackMode.Always, CallbackNumber = " 600 " });
        var result = await ApplyAsync(Sample.UnixUser, [.. operations]);

        Assert.Equal(["600"], Values(Sample.UnixUser, Attr.RadiusCallbackNumber));
        Assert.Equal(["4"], Values(Sample.UnixUser, Attr.RadiusServiceType));
        await RollbackAsync(result);
        Assert.Empty(Values(Sample.UnixUser, Attr.RadiusCallbackNumber));
        Assert.Empty(Values(Sample.UnixUser, Attr.RadiusServiceType));
    }

    [Fact]
    public async Task Callback_OfAnotherNumberOnly_WritesTheNumber()
    {
        var settings = await ReadSettingsAsync(Sample.DialInUser);

        await ApplyAsync(Sample.DialInUser, settings, settings with { CallbackNumber = "700" });

        Assert.Equal(["700"], Values(Sample.DialInUser, Attr.RadiusCallbackNumber));
        Assert.Equal(["4"], Values(Sample.DialInUser, Attr.RadiusServiceType));
    }

    [Fact]
    public async Task Callback_AlwaysWithoutANumber_CannotBeWritten()
    {
        var settings = await ReadSettingsAsync(Sample.UnixUser);
        var edited = settings with { Callback = CallbackMode.Always, CallbackNumber = "  " };

        Assert.True(edited.IsCallbackNumberMissing);
        Assert.Throws<InvalidOperationException>(() => settings.OperationsTo(edited));
    }

    [Fact]
    public async Task Callback_ToNone_LeavesAnotherServiceTypeAlone()
    {
        Session.SetValues(Sample.DialInUser, Attr.RadiusServiceType, "2");
        var settings = await ReadSettingsAsync(Sample.DialInUser);

        var operations = settings.OperationsTo(settings with { Callback = CallbackMode.None });

        Assert.Equal([Attr.RadiusCallbackNumber], operations.Select(o => o.Attribute));
    }

    [Fact]
    public async Task StaticAddress_IsWrittenAsInteger_ClearedAndRolledBack()
    {
        var settings = await ReadSettingsAsync(Sample.UnixUser);

        var result = await ApplyAsync(Sample.UnixUser, settings, settings with { StaticAddress = Address("10.0.0.1") });

        Assert.Equal(["167772161"], Values(Sample.UnixUser, Attr.RadiusFramedIpAddress));
        await RollbackAsync(result);
        Assert.Empty(Values(Sample.UnixUser, Attr.RadiusFramedIpAddress));

        var dialIn = await ReadSettingsAsync(Sample.DialInUser);
        await ApplyAsync(Sample.DialInUser, dialIn, dialIn with { StaticAddress = null });
        Assert.Empty(Values(Sample.DialInUser, Attr.RadiusFramedIpAddress));
    }

    [Fact]
    public async Task Routes_KeepUnparsedValues_AndAreRolledBack()
    {
        var settings = await ReadSettingsAsync(Sample.DialInUser);
        var added = FramedRoute.Create(Address("172.16.0.0"), 12, Address("0.0.0.0"), 3);
        var edited = settings with { Routes = [.. settings.Routes.Where(r => !r.Text.StartsWith("10.", StringComparison.Ordinal)), added] };

        var operation = Assert.Single(settings.OperationsTo(edited));
        var result = await ApplyAsync(Sample.DialInUser, operation);

        Assert.Equal(Attr.RadiusFramedRoute, operation.Attribute);
        Assert.Equal(["nietypowy wpis", "172.16.0.0/12 0.0.0.0 3"], Values(Sample.DialInUser, Attr.RadiusFramedRoute));
        await RollbackAsync(result);
        Assert.Equal(
            ["10.20.0.0/16 0.0.0.0 1", "nietypowy wpis"],
            Values(Sample.DialInUser, Attr.RadiusFramedRoute).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Edit_OfAllPartsWritesOnlyTheChangedAttributes()
    {
        var settings = await ReadSettingsAsync(Sample.UnixUser);

        var written = Written(settings.OperationsTo(settings with { Access = DialInAccess.Deny, StaticAddress = Address("10.1.1.1") }));

        Assert.Equal([Attr.AllowDialin, Attr.RadiusFramedIpAddress], written.Keys);
    }

    [Fact]
    public async Task Computer_HasTheSameSettings()
    {
        var settings = await ReadSettingsAsync(Sample.CachedComputer);

        await ApplyAsync(Sample.CachedComputer, settings, settings with { Access = DialInAccess.Allow });

        Assert.Equal(["TRUE"], Values(Sample.CachedComputer, Attr.AllowDialin));
    }
}
