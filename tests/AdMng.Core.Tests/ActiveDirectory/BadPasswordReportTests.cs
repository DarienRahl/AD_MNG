using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Testing;

namespace AdMng.Core.Tests.ActiveDirectory;

public class BadPasswordReportTests
{
    private const string Dn = "CN=Łukasz Źródło,OU=Księgowość,DC=contoso,DC=test";

    private static readonly DateTimeOffset Earlier = new(2026, 12, 27, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = new(2026, 12, 28, 15, 30, 0, TimeSpan.Zero);

    private static DirectoryObject Account(string? count, DateTimeOffset? time = null, string? rawTime = null)
    {
        var values = new List<AttributeValues>();
        if (count is not null)
        {
            values.Add(new AttributeValues(Attr.BadPwdCount, [count]));
        }

        rawTime ??= time is { } moment ? AdConvert.ToFileTime(moment).ToString(CultureInfo.InvariantCulture) : null;
        if (rawTime is not null)
        {
            values.Add(new AttributeValues(Attr.BadPasswordTime, [rawTime]));
        }

        return new DirectoryObject(Dn, values);
    }

    [Fact]
    public void TheCountsOfSeveralDcsAreNotAddedUp_AndTheNewestAttemptWins()
    {
        var report = BadPasswordReport.From(
        [
            ("dc01.contoso.test", Account("3", Earlier), true),
            ("dc02.contoso.test", Account("5", Later), true),
            ("dc03.contoso.test", Account("1", Earlier), true),
        ]);

        Assert.Equal(5, report.HighestCount);
        Assert.Equal(Later, report.LastAttempt);
        Assert.Empty(report.NotRead);
        Assert.Equal(["dc01.contoso.test", "dc02.contoso.test", "dc03.contoso.test"], report.Servers.Select(s => s.Server));
        Assert.Equal(new BadPasswordOnServer("dc01.contoso.test", BadPasswordReadState.Read, 3, Earlier), report.Servers[0]);
        Assert.Equal(new BadPasswordOnServer("dc02.contoso.test", BadPasswordReadState.Read, 5, Later), report.Servers[1]);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("0", null)]
    [InlineData(null, "0")]
    [InlineData("0", "0")]
    public void AMissingAttributeOrZeroMeansNoAttempt(string? count, string? time)
    {
        var report = BadPasswordReport.From([("dc01.contoso.test", Account(count, rawTime: time), true)]);

        Assert.Equal(new BadPasswordOnServer("dc01.contoso.test", BadPasswordReadState.Read, 0, null), Assert.Single(report.Servers));
        Assert.Equal(0, report.HighestCount);
        Assert.Null(report.LastAttempt);
    }

    [Fact]
    public void ASuccessfulLogonResetsTheCountButKeepsTheTime()
    {
        var report = BadPasswordReport.From([("dc01.contoso.test", Account("0", Later), true)]);

        Assert.Equal(0, report.HighestCount);
        Assert.Equal(Later, report.LastAttempt);
    }

    [Fact]
    public void ADcThatWasNotReadIsNamed_AndWhatItGaveIsIgnored()
    {
        var report = BadPasswordReport.From(
        [
            ("dc01.contoso.test", Account("0"), true),
            ("dc02.contoso.test", Account("7", Later), false),
            ("dc03.contoso.test", null, false),
        ]);

        Assert.Equal(["dc02.contoso.test", "dc03.contoso.test"], report.NotRead);
        Assert.Equal(new BadPasswordOnServer("dc02.contoso.test", BadPasswordReadState.NotRead, 0, null), report.Servers[1]);
        Assert.Equal(0, report.HighestCount);
        Assert.Null(report.LastAttempt);
    }

    [Fact]
    public void AnAccountADcDoesNotHaveIsNotFoundThere()
    {
        var report = BadPasswordReport.From(
        [
            ("dc01.contoso.test", Account("2", Earlier), true),
            ("dc02.contoso.test", null, true),
        ]);

        Assert.Equal(new BadPasswordOnServer("dc02.contoso.test", BadPasswordReadState.NotFound, 0, null), report.Servers[1]);
        Assert.Empty(report.NotRead);
        Assert.Equal(2, report.HighestCount);
        Assert.Equal(Earlier, report.LastAttempt);
    }

    [Fact]
    public void NoReadsGiveAnEmptyReport()
    {
        var report = BadPasswordReport.From([]);

        Assert.Empty(report.Servers);
        Assert.Empty(report.NotRead);
        Assert.Equal(0, report.HighestCount);
        Assert.Null(report.LastAttempt);
    }

    [Fact]
    public void ToStringPrintsNoHostNameAndNoValue()
    {
        var report = BadPasswordReport.From([("dc01.contoso.test", Account("4", Later), true)]);

        var text = Assert.Single(report.Servers).ToString();

        Assert.DoesNotContain("contoso", text, StringComparison.Ordinal);
        Assert.DoesNotContain("4", text, StringComparison.Ordinal);
        Assert.Equal("BadPasswordOnServer { State = Read }", text);
    }

    [Fact]
    public async Task TheAttributesAreTheOnesTheDirectoryReturns()
    {
        var builder = new FakeDirectoryBuilder();
        var company = builder.AddSampleCompany();
        var dn = builder.AddUser("Żaneta", "Ćwiąkała", company.ItOu);
        builder.Session.SetValues(dn, Attr.BadPwdCount, 4);
        builder.Session.SetValues(dn, Attr.BadPasswordTime, AdConvert.ToFileTime(Later));

        var found = await builder.Session.GetAsync(dn, BadPasswordReport.Attributes, TestContext.Current.CancellationToken);
        var report = BadPasswordReport.From([(builder.Session.Info.Server, found, true)]);

        Assert.Equal([Attr.BadPwdCount, Attr.BadPasswordTime], BadPasswordReport.Attributes);
        Assert.Equal(4, report.HighestCount);
        Assert.Equal(Later, report.LastAttempt);
    }
}
