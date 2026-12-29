using AdMng.Core.Dhcp;
using AdMng.Testing;

namespace AdMng.Core.Tests.Dhcp;

public class DhcpServerValueTests
{
    [Fact]
    public void Parse_ReadsTheDocumentedForm()
    {
        var value = DhcpServerValues.Parse("i192.0.2.10$rcn=dhcp01.contoso.test$f0x00000000$sdhcp01.contoso.test$");

        Assert.Equal("192.0.2.10", value.Address);
        Assert.Equal("dhcp01.contoso.test", value.ObjectName);
        Assert.Equal("dhcp01.contoso.test", value.ServerName);
        Assert.False(value.IsIpv6Only);
        Assert.False(value.IsUnreadable);
        Assert.Equal("i192.0.2.10$rcn=dhcp01.contoso.test$f0x00000000$sdhcp01.contoso.test$", value.Raw);
        Assert.Equal(value, DhcpServerValues.Parse(FakeDirectoryBuilder.DhcpServersValue("192.0.2.10", "dhcp01.contoso.test")));
    }

    [Theory]
    [InlineData("sdhcp01.contoso.test$i192.0.2.10$", "192.0.2.10", "dhcp01.contoso.test")] // any order
    [InlineData("I192.0.2.10$Sdhcp01.contoso.test.", "192.0.2.10", "dhcp01.contoso.test")] // case, trailing dot
    [InlineData("i192.0.2.10$xunknown$zzz$sdhcp01$", "192.0.2.10", "dhcp01")] // unknown fields
    [InlineData("i192.0.2.10$i192.0.2.11$sa.contoso.test$sb.contoso.test", "192.0.2.10", "a.contoso.test")] // the first wins
    [InlineData("sdhcp01.contoso.test", null, "dhcp01.contoso.test")]
    [InlineData("i192.0.2.10$f0x00000000$s$", "192.0.2.10", null)]
    [InlineData("s192.0.2.20$", "192.0.2.20", null)] // a name that is an address is one
    [InlineData("i300.1.1.1$sdhcp01.contoso.test", null, "dhcp01.contoso.test")]
    [InlineData("i10$sdhcp01.contoso.test", null, "dhcp01.contoso.test")]
    public void Parse_IsTolerant(string text, string? address, string? name)
    {
        var value = DhcpServerValues.Parse(text);

        Assert.Equal((address, name), (value.Address, value.ServerName));
    }

    [Fact]
    public void Parse_TreatsTheIpv6PlaceholderAsNoAddress()
    {
        var value = DhcpServerValues.Parse("i255.0.0.1$rcn=v6.contoso.test$f0x00000000$sv6.contoso.test$");
        var alone = DhcpServerValues.Parse("i255.0.0.1$");

        Assert.Null(value.Address);
        Assert.True(value.IsIpv6Only);
        Assert.Equal("v6.contoso.test", value.ServerName);
        Assert.True(alone.IsIpv6Only);
        Assert.False(alone.IsUnreadable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("$$$")]
    [InlineData("garbage")]
    [InlineData("rcn=DhcpRoot$f0x00000000$")]
    [InlineData("i$s$")]
    public void Parse_NeverThrows_AValueWithoutAddressAndNameIsUnreadable(string? text)
    {
        var value = DhcpServerValues.Parse(text);

        Assert.True(value.IsUnreadable);
        Assert.Null(value.Address);
        Assert.Null(value.ServerName);
    }

    [Fact]
    public void Parse_MakesTextPrintable_AndToStringCarriesNoValue()
    {
        var value = DhcpServerValues.Parse("i192.0.2.10$sdhcp\u202e01.contoso.test$");

        Assert.Equal(@"dhcp\226\128\17401.contoso.test", value.ServerName);
        Assert.DoesNotContain('\u202e', value.Raw);
        Assert.Equal("DhcpServerValue", value.ToString());
    }

    [Theory]
    [InlineData("192.0.2.1", true)]
    [InlineData("255.255.255.255", true)]
    [InlineData("0.0.0.0", true)]
    [InlineData("010.0.2.1", true)]
    [InlineData("192.0.2", false)]
    [InlineData("192.0.2.1.5", false)]
    [InlineData("10", false)]
    [InlineData("192.0.2.256", false)]
    [InlineData("192.0.2.-1", false)]
    [InlineData("192.0.2.+1", false)]
    [InlineData("192.0.2.1 ", false)]
    [InlineData("::1", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Addresses_AreDottedQuadsOnly(string? text, bool expected) =>
        Assert.Equal(expected, DhcpAddresses.TryParse(text, out _));

    [Fact]
    public void Addresses_OrderByNumber()
    {
        string?[] addresses = ["192.0.2.101", null, "192.0.2.12", "x", "10.0.0.1", "192.0.2.2"];

        Assert.Equal(["10.0.0.1", "192.0.2.2", "192.0.2.12", "192.0.2.101", "x", null], addresses.Order(DhcpAddresses.Comparer));
    }
}
