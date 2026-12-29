using AdMng.Core.Batch;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;

namespace AdMng.Core.Tests.MailAddresses;

public sealed class MailAddressListTests
{
    private static readonly string[] Sample =
    [
        "X500:/o=Contoso/ou=Exchange/cn=Jan", "smtp:jk@contoso.test", "SMTP:Jan.Kowalski@contoso.test",
        "SIP:jan.kowalski@contoso.test", "x400:C=PL;S=Kowalski;", "bez-typu",
    ];

    [Fact]
    public void Parse_KeepsEveryValueByteForByte()
    {
        var list = MailAddressList.From(Sample);

        Assert.Equal(Sample, list.Values);
        Assert.Equal(6, list.Count);
        Assert.Equal("Jan.Kowalski@contoso.test", list.PrimarySmtp);
        Assert.Equal(1, list.PrimarySmtpCount);
        Assert.True(list.HasSmtp);
        Assert.Equal(["jk@contoso.test", "Jan.Kowalski@contoso.test"], list.SmtpAddresses);
    }

    [Theory]
    [InlineData("SMTP:a@b.test", "SMTP", "a@b.test", true, true)]
    [InlineData("smtp:a@b.test", "SMTP", "a@b.test", false, true)]
    [InlineData("Smtp:a@b.test", "SMTP", "a@b.test", false, true)]
    [InlineData("X500:/o=a:b", "X500", "/o=a:b", true, false)]
    [InlineData("sip:a@b.test", "SIP", "a@b.test", false, false)]
    [InlineData("a@b.test", "", "a@b.test", false, false)]
    [InlineData(":a@b.test", "", ":a@b.test", false, false)]
    public void ProxyAddress_Parse(string value, string type, string address, bool primary, bool smtp)
    {
        var parsed = ProxyAddress.Parse(value);

        Assert.Equal(type, parsed.Type);
        Assert.Equal(address, parsed.Address);
        Assert.Equal(primary, parsed.IsPrimary);
        Assert.Equal(smtp, parsed.IsSmtp);
        Assert.Equal(value, parsed.Value);
    }

    [Fact]
    public void Contains_ComparesWithoutCaseAmongSmtpValuesOnly()
    {
        var list = MailAddressList.From(Sample);

        Assert.True(list.Contains("JK@CONTOSO.TEST"));
        Assert.True(list.Contains("jan.kowalski@contoso.test"));
        Assert.False(MailAddressList.From(["SIP:jan@contoso.test"]).Contains("jan@contoso.test"));
    }

    [Fact]
    public void AddAlias_AppendsOnlyWhatIsMissing()
    {
        var list = MailAddressList.From(Sample);

        var added = list.AddAlias("nowy@firma.test");

        Assert.Equal([.. Sample, "smtp:nowy@firma.test"], added.Values);
        Assert.Same(list, list.AddAlias("JK@contoso.test"));
        Assert.Same(list, list.AddAlias("jan.kowalski@CONTOSO.TEST"));
    }

    [Fact]
    public void SetPrimary_PromotesTheAliasInItsPlaceAndDemotesTheOldOne()
    {
        var result = MailAddressList.From(Sample).SetPrimary("JK@CONTOSO.TEST", keepOld: true);

        Assert.Equal(
            [
                "X500:/o=Contoso/ou=Exchange/cn=Jan", "SMTP:jk@contoso.test", "smtp:Jan.Kowalski@contoso.test",
                "SIP:jan.kowalski@contoso.test", "x400:C=PL;S=Kowalski;", "bez-typu",
            ],
            result.Values);
        Assert.Equal(1, result.PrimarySmtpCount);
    }

    [Fact]
    public void SetPrimary_WithoutKeepingDropsTheOldPrimaryAndAppendsAnUnknownAddress()
    {
        var result = MailAddressList.From(Sample).SetPrimary("jan@nowa.test", keepOld: false);

        Assert.Equal(
            [
                "X500:/o=Contoso/ou=Exchange/cn=Jan", "smtp:jk@contoso.test", "SIP:jan.kowalski@contoso.test",
                "x400:C=PL;S=Kowalski;", "bez-typu", "SMTP:jan@nowa.test",
            ],
            result.Values);
    }

    [Fact]
    public void SetPrimary_OfSeveralPrimariesLeavesOne()
    {
        var broken = MailAddressList.From(["SMTP:a@x.test", "SMTP:b@x.test", "smtp:c@x.test"]);

        Assert.Equal(["smtp:a@x.test", "SMTP:b@x.test", "smtp:c@x.test"], broken.SetPrimary("b@x.test", keepOld: true).Values);
        Assert.Equal(["SMTP:b@x.test", "smtp:c@x.test"], broken.SetPrimary("b@x.test", keepOld: false).Values);
    }

    [Fact]
    public void RemoveDomain_DropsSecondarySmtpOfThatDomainOnly()
    {
        var list = MailAddressList.From(
            ["SMTP:a@old.test", "smtp:b@OLD.test", "smtp:c@sub.old.test", "smtp:d@new.test", "x400:e@old.test", "SIP:f@old.test"]);

        var result = list.RemoveDomain("Old.Test");

        Assert.Equal(["SMTP:a@old.test", "smtp:c@sub.old.test", "smtp:d@new.test", "x400:e@old.test", "SIP:f@old.test"], result.Values);
        Assert.Same(result, result.RemoveDomain("old.test"));
    }

    [Fact]
    public void RemoveAlias_LeavesThePrimary()
    {
        var list = MailAddressList.From(["SMTP:a@x.test", "smtp:b@x.test"]);

        Assert.Equal(["SMTP:a@x.test"], list.RemoveAlias("B@x.test").Values);
        Assert.Same(list, list.RemoveAlias("a@x.test"));
    }

    [Fact]
    public void ToString_NeverHoldsAnAddress()
    {
        var list = MailAddressList.From(Sample);
        var recipient = new MailRecipient
        {
            DistinguishedName = "CN=Jan Kowalski,DC=contoso,DC=test",
            Name = "Jan Kowalski",
            Kind = ObjectKind.User,
            Mail = "Jan.Kowalski@contoso.test",
            Addresses = list,
        };
        var pattern = new MailAddressPattern("{givenName}.{sn}", "contoso.test");
        object[] printed =
        [
            list, list.Addresses[2], recipient, pattern, new MailAddressPattern("", "contoso.test"),
            new AddMailAliasOperation(pattern), new SetPrimaryMailOperation(pattern, KeepOldAsAlias: false),
            new RemoveMailDomainOperation("contoso.test"), new AlignMailOperation(),
        ];

        foreach (var text in printed.Select(p => p.ToString()!))
        {
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Kowalski", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("givenName", text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal("MailAddressList(6 values, 1 primary SMTP, types: X500, SMTP, SIP, X400, )", list.ToString());
        Assert.Equal("MailRecipient(User, 6 addresses, None)", recipient.ToString());
    }

    [Theory]
    [InlineData("jan.kowalski@contoso.test", true)]
    [InlineData("jan.kowalski", false)]
    [InlineData(" jan@contoso.test", false)]
    [InlineData("jan@contoso.test ", false)]
    [InlineData("jan kowalski@contoso.test", false)]
    [InlineData("jan@@contoso.test", false)]
    [InlineData("jan@contoso..test", false)]
    [InlineData("@contoso.test", false)]
    public void IsValidAddress(string address, bool valid) => Assert.Equal(valid, MailAddressRules.IsValidAddress(address));

    [Fact]
    public void IsValidAddress_LimitsTheLocalPartAndTheWholeAddress()
    {
        Assert.True(MailAddressRules.IsValidAddress(new string('a', 64) + "@contoso.test"));
        Assert.False(MailAddressRules.IsValidAddress(new string('a', 65) + "@contoso.test"));
        Assert.False(MailAddressRules.IsValidAddress("jan@" + new string('a', 250) + ".test"));
        Assert.False(MailAddressRules.IsValidAddress(null));
    }

    [Theory]
    [InlineData("contoso.test", true)]
    [InlineData("żółć.test", true)]
    [InlineData("", false)]
    [InlineData("a@contoso.test", false)]
    [InlineData("contoso test", false)]
    [InlineData(".contoso.test", false)]
    public void IsValidDomain(string domain, bool valid) => Assert.Equal(valid, MailAddressRules.IsValidDomain(domain));

    [Fact]
    public void NormalizeDomain_TrimsAndDropsALeadingAt() => Assert.Equal("contoso.test", MailAddressRules.NormalizeDomain("  @contoso.test "));

    [Theory]
    [InlineData("jan.kowalski", true)]
    [InlineData("jan_k+1", true)]
    [InlineData("józef", true)]
    [InlineData("jan kowalski", false)]
    [InlineData("jan@kowalski", false)]
    [InlineData("łukasz", false)]
    [InlineData(".jan", false)]
    [InlineData("jan.", false)]
    [InlineData("jan..kowalski", false)]
    [InlineData("jan(1)", false)]
    public void IsAcceptedNickname(string nickname, bool accepted) => Assert.Equal(accepted, MailAddressRules.IsAcceptedNickname(nickname));

    [Theory]
    [InlineData("SMTP:jan@contoso.test", true)]
    [InlineData("smtp:jan@contoso.test", true)]
    [InlineData("jan@contoso.test", false)]
    [InlineData("SMTP:jan", false)]
    [InlineData("X400:jan@contoso.test", false)]
    public void IsTargetAddress(string value, bool valid) => Assert.Equal(valid, MailAddressRules.IsTargetAddress(value));
}
