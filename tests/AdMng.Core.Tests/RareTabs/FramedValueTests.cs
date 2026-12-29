using AdMng.Core.RareTabs;

namespace AdMng.Core.Tests.RareTabs;

public class FramedValueTests
{
    [Theory]
    [InlineData("10.0.0.1", 167772161)]
    [InlineData("192.168.1.1", -1062731519)]
    [InlineData("0.0.0.0", 0)]
    [InlineData("255.255.255.255", -1)]
    [InlineData("127.0.0.1", 2130706433)]
    [InlineData("128.0.0.0", int.MinValue)]
    public void Address_IsStoredAsASignedInteger(string dotted, int stored)
    {
        Assert.True(FramedIpv4Address.TryParse(dotted, out var address));

        Assert.Equal(stored, address.StoredValue);
        Assert.Equal(dotted, FramedIpv4Address.FromStored(stored).ToString());
        Assert.Equal(address, FramedIpv4Address.FromStored(stored.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData(" 10.0.0.1 ", "10.0.0.1")]
    [InlineData("010.001.000.009", "10.1.0.9")]
    public void Address_IgnoresSpacesAndReadsLeadingZerosAsDecimal(string text, string expected)
    {
        Assert.True(FramedIpv4Address.TryParse(text, out var address));

        Assert.Equal(expected, address.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("10.1")]
    [InlineData("10.0.0")]
    [InlineData("10.0.0.0.1")]
    [InlineData("10.0.0.256")]
    [InlineData("10.0.0.-1")]
    [InlineData("10.0.0.+1")]
    [InlineData("10. 0.0.1")]
    [InlineData("10.0.0.1000")]
    [InlineData("10..0.1")]
    [InlineData("::1")]
    public void Address_RejectsOtherForms(string? text) => Assert.False(FramedIpv4Address.TryParse(text, out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("10.0.0.1")]
    public void StoredValueThatIsNoInteger_IsNoAddress(string? stored) => Assert.Null(FramedIpv4Address.FromStored(stored));

    [Fact]
    public void Route_IsParsed()
    {
        var route = FramedRoute.Parse("192.168.10.0/24 10.0.0.254 5");

        Assert.True(route.IsParsed);
        Assert.Equal("192.168.10.0", route.Destination.ToString());
        Assert.Equal(24, route.PrefixLength);
        Assert.Equal("10.0.0.254", route.Gateway.ToString());
        Assert.Equal(5, route.Metric);
        Assert.Equal("192.168.10.0/24 10.0.0.254 5", route.Text);
    }

    [Fact]
    public void Route_KeepsTheStoredTextAsItIs()
    {
        var route = FramedRoute.Parse("10.0.0.0/8   0.0.0.0  1");

        Assert.True(route.IsParsed);
        Assert.Equal("10.0.0.0/8   0.0.0.0  1", route.Text);
    }

    [Theory]
    [InlineData("nietypowy wpis")]
    [InlineData("")]
    [InlineData("10.0.0.0 0.0.0.0 1")]
    [InlineData("10.0.0.0/33 0.0.0.0 1")]
    [InlineData("10.0.0.0/24 0.0.0.0")]
    [InlineData("10.0.0.0/24 0.0.0.0 1 2")]
    [InlineData("10.0.0.0/24 brama 1")]
    [InlineData("10.0.0.0/24 0.0.0.0 -1")]
    public void UnknownRoute_IsKeptAsText(string value)
    {
        var route = FramedRoute.Parse(value);

        Assert.False(route.IsParsed);
        Assert.Null(route.Destination);
        Assert.Null(route.Gateway);
        Assert.Equal(value, route.Text);
        Assert.Equal(value, route.ToString());
    }

    [Fact]
    public void NewRoute_IsFormattedAndReadBack()
    {
        FramedIpv4Address.TryParse("10.20.0.0", out var destination);

        var route = FramedRoute.Create(destination, 16, FramedIpv4Address.FromStored(0));

        Assert.Equal("10.20.0.0/16 0.0.0.0 1", route.Text);
        Assert.Equal(route, FramedRoute.Parse(route.Text));
        Assert.Throws<ArgumentOutOfRangeException>(() => FramedRoute.Create(destination, 33, destination));
        Assert.Throws<ArgumentOutOfRangeException>(() => FramedRoute.Create(destination, -1, destination));
        Assert.Throws<ArgumentOutOfRangeException>(() => FramedRoute.Create(destination, 8, destination, -1));
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData(" 20001 ", 20001)]
    [InlineData("2147483647", int.MaxValue)]
    public void UnixNumber_IsParsed(string text, int expected)
    {
        Assert.True(UnixIdRules.TryParse(text, out var value));
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("1,000")]
    [InlineData("2147483648")]
    [InlineData("abc")]
    public void UnixNumber_OutsideTheRangeIsRejected(string? text) => Assert.False(UnixIdRules.TryParse(text, out _));
}
