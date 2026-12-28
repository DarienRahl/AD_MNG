using AdMng.Core.ActiveDirectory;
using AdMng.Core.DnsZones.Review;

namespace AdMng.Core.Tests.DnsZones.Review;

public class DnsStaleRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static DnsComputerIndex Computers()
    {
        var index = new DnsComputerIndex();
        index.Add("pc1.contoso.test", "PC1$", active: true);
        index.Add("stary.contoso.test", "STARY$", active: false);
        index.Add(null, "BEZDNS$", active: true);
        index.Add("dwa.contoso.test", "DWA$", active: false);
        index.Add("dwa.contoso.test", "DWA2$", active: true);
        return index;
    }

    private static DnsHostJudgement Judge(string name) =>
        DnsStaleRule.Judge(name, "contoso.test", ["oddzial.contoso.test", "fabrikam.test", "contoso.test"], Computers());

    [Theory]
    [InlineData("pc1.contoso.test", DnsHostJudgement.Served)]
    [InlineData("PC1.CONTOSO.TEST.", DnsHostJudgement.Served)]
    [InlineData("bezdns.contoso.test", DnsHostJudgement.Served)]
    [InlineData("dwa.contoso.test", DnsHostJudgement.Served)]
    [InlineData("stary.contoso.test", DnsHostJudgement.LooksStale)]
    [InlineData("nikt.contoso.test", DnsHostJudgement.LooksStale)]
    [InlineData("pc1.pod.contoso.test", DnsHostJudgement.LooksStale)]
    [InlineData("contoso.test", DnsHostJudgement.NotJudged)]
    [InlineData("gc.contoso.test", DnsHostJudgement.NotJudged)]
    [InlineData("DomainDnsZones.contoso.test", DnsHostJudgement.NotJudged)]
    [InlineData("ForestDnsZones.contoso.test", DnsHostJudgement.NotJudged)]
    [InlineData("_ldap._tcp.contoso.test", DnsHostJudgement.NotJudged)]
    [InlineData("gc._msdcs.contoso.test", DnsHostJudgement.NotJudged)]
    [InlineData("laptop.partner.test", DnsHostJudgement.OutsideDomain)]
    [InlineData("notcontoso.test", DnsHostJudgement.OutsideDomain)]
    [InlineData("pc.oddzial.contoso.test", DnsHostJudgement.OutsideDomain)]
    [InlineData("oddzial.contoso.test", DnsHostJudgement.OutsideDomain)]
    public void AName_IsJudged(string name, object expected) => Assert.Equal((DnsHostJudgement)expected, Judge(name));

    [Theory]
    [InlineData(0, null, null, true)] // never logged on, created date unknown: not said to be inactive
    [InlineData(0, null, 10, true)]
    [InlineData(0, null, 90, false)]
    [InlineData(0, 90, 200, true)]
    [InlineData(0, 91, 200, false)]
    [InlineData((int)UserAccountControl.AccountDisable, 1, 200, false)]
    public void AComputer_IsActive_ByK1sRule(int uac, int? logonDaysAgo, int? createdDaysAgo, bool expected)
    {
        var active = DnsStaleRule.IsActive(
            (UserAccountControl)uac,
            logonDaysAgo is { } logon ? Now.AddDays(-logon) : null,
            createdDaysAgo is { } created ? Now.AddDays(-created) : null,
            90,
            Now);

        Assert.Equal(expected, active);
    }
}
