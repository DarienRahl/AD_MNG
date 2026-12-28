using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Renaming;
using AdMng.Core.Model;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Renaming;

public sealed class NameChangeProposerTests
{
    private const string Dn = "CN=Wiśniewska Anna,OU=IT,DC=contoso,DC=test";

    private static readonly DateTimeOffset Now = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);

    private static NameChangeAccount Account(
        string surname = "Wiśniewska", string given = "Anna", string? cn = null, string? display = null, string? sam = null,
        string? upn = null, string? mail = null, string[]? proxy = null) => new()
        {
            DistinguishedName = Dn,
            Name = cn ?? $"{surname} {given}",
            Surname = surname,
            GivenName = given,
            DisplayName = display ?? $"{given} {surname}",
            SamAccountName = sam ?? "a.wisniewska",
            UserPrincipalName = upn,
            Mail = mail,
            ProxyAddresses = proxy ?? [],
        };

    private static NameChangeProposal Propose(NameChangeAccount account, string surname, string? given = null) =>
        NameChangeProposer.Propose(account, new NameChangeInput(surname, given));

    private static string? Value(NameChangeProposal proposal, NameChangeField field) => proposal[field].Proposed;

    [Fact]
    public void PolishLetters_AreReplaced_IdentifiersTransliterated()
    {
        var account = Account(upn: "a.wisniewska@firma.pl", mail: "a.wisniewska@firma.pl", proxy: ["SMTP:a.wisniewska@firma.pl"]);

        var proposal = Propose(account, "Zielińska");

        Assert.Equal("Zielińska", Value(proposal, NameChangeField.Surname));
        Assert.Equal("Zielińska Anna", Value(proposal, NameChangeField.FullName));
        Assert.Equal("Anna Zielińska", Value(proposal, NameChangeField.DisplayName));
        Assert.Equal("a.zielinska@firma.pl", Value(proposal, NameChangeField.UserPrincipalName));
        Assert.Equal("a.zielinska@firma.pl", Value(proposal, NameChangeField.Mail));
        Assert.Equal("a.zielinska", Value(proposal, NameChangeField.SamAccountName));
        Assert.All(proposal.Values.Where(v => v.Field != NameChangeField.GivenName), v => Assert.Equal(NameChangeOrigin.Replaced, v.Origin));
        Assert.False(proposal[NameChangeField.SamAccountName].AppliedByDefault);
        Assert.True(proposal[NameChangeField.UserPrincipalName].AppliedByDefault);
    }

    [Theory]
    [InlineData("WIŚNIEWSKA Anna", "ZIELIŃSKA Anna")]
    [InlineData("wiśniewska anna", "zielińska anna")]
    [InlineData("Wisniewska Anna", "Zielinska Anna")]
    [InlineData("Anna Wiśniewska (IT)", "Anna Zielińska (IT)")]
    public void TheReplacementTakesTheCaseAndTheMarksOfTheMatch(string display, string expected)
    {
        var proposal = Propose(Account(display: display), "Zielińska");

        Assert.Equal(expected, Value(proposal, NameChangeField.DisplayName));
    }

    [Theory]
    [InlineData("akowalska", "anowak")]
    [InlineData("kowalska.a", "nowak.a")]
    [InlineData("AKowalska", "ANowak")]
    [InlineData("A.KOWALSKA", "A.NOWAK")]
    [InlineData("anna.kowalska2", "anna.nowak2")]
    [InlineData("kowalskaa", "nowaka")]
    public void TheSurnameIsReplacedAtTheEndOfAWord(string sam, string expected)
    {
        var proposal = Propose(Account("Kowalska", sam: sam), "Nowak");

        Assert.Equal(expected, Value(proposal, NameChangeField.SamAccountName));
    }

    [Theory]
    [InlineData("Nowak Nowakowska", "Zielińska Nowakowska")]
    [InlineData("Nowakowska Nowak", "Nowakowska Zielińska")]
    [InlineData("Carlos Nowak los", "Carlos Zielińska los")]
    public void AWholeWordWins(string display, string expected)
    {
        var proposal = Propose(Account("Nowak", display: display), "Zielińska");

        Assert.Equal(expected, Value(proposal, NameChangeField.DisplayName));
    }

    [Theory]
    [InlineData("Li", "alina", "alina")]
    [InlineData("Li", "a.li", "a.nowak")]
    [InlineData("Li", "ali", "anowak")]
    [InlineData("O", "o.anna", "nowak.anna")]
    [InlineData("O", "monika", "monika")]
    public void AVeryShortSurname_IsNotTakenFromInsideAWord(string surname, string sam, string expected)
    {
        var proposal = Propose(Account(surname, sam: sam), "Nowak");

        Assert.Equal(expected, Value(proposal, NameChangeField.SamAccountName));
    }

    [Theory]
    [InlineData("Kowalska-Nowak", "Zielińska", "a.kowalskanowak", "a.zielinska")]
    [InlineData("Kowalska-Nowak", "Zielińska", "a.kowalska-nowak", "a.zielinska")]
    [InlineData("Kowalska Nowak", "Lis-Zając", "a.kowalska.nowak", "a.lis.zajac")]
    [InlineData("Nowak", "Nowak-Kowalska", "a.nowak", "a.nowak-kowalska")]
    public void DoubleSurnames_AreFoundInIdentifiers(string oldSurname, string newSurname, string login, string expected)
    {
        var proposal = Propose(Account(oldSurname, sam: login), newSurname);

        Assert.Equal(expected, Value(proposal, NameChangeField.SamAccountName));
    }

    [Fact]
    public void AGivenName_IsReplacedOnlyAsAWholeWord_NeverAnInitial()
    {
        var account = Account("Kowalska", "Anna", cn: "Kowalska Anna", display: "A. Kowalska", sam: "annakowalska",
            upn: "anna.kowalska@firma.pl", mail: "a.kowalska@firma.pl");

        var proposal = Propose(account, "Nowak", "Hanna");

        Assert.Equal("Nowak Hanna", Value(proposal, NameChangeField.FullName));
        Assert.Equal("A. Nowak", Value(proposal, NameChangeField.DisplayName));
        Assert.Equal("annanowak", Value(proposal, NameChangeField.SamAccountName));
        Assert.Equal("hanna.nowak@firma.pl", Value(proposal, NameChangeField.UserPrincipalName));
        Assert.Equal("a.nowak@firma.pl", Value(proposal, NameChangeField.Mail));
        Assert.Equal("Hanna", Value(proposal, NameChangeField.GivenName));
    }

    [Fact]
    public void OnlyTheGivenName_LeavesTheSurname()
    {
        var proposal = Propose(Account("Kowalska", sam: "a.kowalska", upn: "anna.kowalska@firma.pl"), "Kowalska", "Zofia");

        Assert.Equal("Kowalska Zofia", Value(proposal, NameChangeField.FullName));
        Assert.Equal("zofia.kowalska@firma.pl", Value(proposal, NameChangeField.UserPrincipalName));
        Assert.Equal(NameChangeOrigin.Unchanged, proposal[NameChangeField.SamAccountName].Origin);
        Assert.Equal(NameChangeOrigin.Unchanged, proposal[NameChangeField.Surname].Origin);
    }

    [Fact]
    public void AValueWithoutTheOldName_StaysAndSaysSo()
    {
        var account = Account("Kowalska", sam: "kd201", upn: "kd201@firma.pl", mail: "biuro@firma.pl");

        var proposal = Propose(account, "Nowak");

        foreach (var field in new[] { NameChangeField.SamAccountName, NameChangeField.UserPrincipalName, NameChangeField.Mail })
        {
            Assert.Equal(NameChangeOrigin.Unchanged, proposal[field].Origin);
            Assert.Equal(proposal[field].Current, proposal[field].Proposed);
            Assert.False(proposal[field].AppliedByDefault);
        }
    }

    [Fact]
    public void WithoutACurrentValue_NothingIsProposed()
    {
        var account = Account("Kowalska") with { UserPrincipalName = null, Mail = null, DisplayName = null, SamAccountName = null };

        var proposal = Propose(account, "Nowak");

        foreach (var field in new[] { NameChangeField.UserPrincipalName, NameChangeField.Mail, NameChangeField.DisplayName, NameChangeField.SamAccountName })
        {
            Assert.Equal(NameChangeOrigin.None, proposal[field].Origin);
            Assert.Null(proposal[field].Proposed);
        }
    }

    [Fact]
    public void WithoutATypedName_EverythingIsProposedAsItIs()
    {
        var proposal = Propose(Account(upn: "a.wisniewska@firma.pl"), "  ", "");

        Assert.All(proposal.Values, v => Assert.False(v.IsChange));
        Assert.DoesNotContain(proposal.Values, v => v.Origin == NameChangeOrigin.Unchanged && v.Field == NameChangeField.FullName);
    }

    [Fact]
    public void TheAddressIsThePrimaryOne_ElseMail_AndTheDomainStays()
    {
        var account = Account("Kowalska", mail: "stary.kowalska@mail.pl", proxy: ["smtp:x@firma.pl", "SMTP:a.kowalska@firma.pl"]);

        var proposal = Propose(account, "Nowak");

        Assert.Equal("a.kowalska@firma.pl", proposal[NameChangeField.Mail].Current);
        Assert.Equal("a.nowak@firma.pl", proposal[NameChangeField.Mail].Proposed);
        Assert.True(account.MailDiffersFromPrimary);
        Assert.Equal("a.kowalska@firma.pl", account.PrimaryAddress);
    }

    [Fact]
    public void ATooLongLogonName_IsCut()
    {
        var proposal = Propose(Account("Lis", sam: "malgorzata.lis"), "Brzęczyszczykiewicz");

        Assert.Equal("malgorzata.brzeczysz", Value(proposal, NameChangeField.SamAccountName));
    }

    // ------------------------------------------------------------------ values that hold the new name already

    [Theory]
    [InlineData("Kowalska", "Kowalska-Nowak", "Anna Kowalska-Nowak", "a.kowalska-nowak")]
    [InlineData("Kowalska", "Kowalska-Nowak", "Anna Kowalska Nowak", "akowalskanowak")]
    [InlineData("Kowalska", "Kowalska-Nowak", "KOWALSKA-NOWAK Anna", "kowalska.nowak.a")]
    [InlineData("Nowak", "Nowak-Kowalski", "Anna Nowak-Kowalski", "a.nowak-kowalski")]
    [InlineData("Kowalska", "Nowak", "Anna Nowak (Kowalska)", "a.nowak")]
    [InlineData("Wiśniewska", "Wiśniewska-Żak", "Anna Wiśniewska-Żak", "a.wisniewska-zak")]
    public void AValueThatHoldsTheNewName_Stays_SoItIsNeverWrittenTwice(string oldSurname, string newSurname, string display, string login)
    {
        var account = Account(oldSurname, cn: display, display: display, sam: login, upn: $"{login}@firma.pl", mail: $"{login}@firma.pl");

        var proposal = Propose(account, newSurname);

        foreach (var field in new[]
                 {
                     NameChangeField.DisplayName, NameChangeField.FullName, NameChangeField.UserPrincipalName,
                     NameChangeField.Mail, NameChangeField.SamAccountName,
                 })
        {
            Assert.Equal((field, NameChangeOrigin.AlreadyNew), (field, proposal[field].Origin));
            Assert.Equal(proposal[field].Current, proposal[field].Proposed);
            Assert.False(proposal[field].AppliedByDefault);
        }
    }

    [Fact]
    public void AGivenNameThatTheValueHoldsAlready_IsNotWrittenTwice_TheSurnameStillChanges()
    {
        var account = Account("Kowalska", cn: "Kowalska Anna Maria", display: "Anna Maria Kowalska", sam: "anna-maria.kowalska");

        var given = Propose(account, "Kowalska", "Anna Maria");
        var both = Propose(account, "Nowak", "Anna Maria");

        Assert.Equal(NameChangeOrigin.AlreadyNew, given[NameChangeField.DisplayName].Origin);
        Assert.Equal(NameChangeOrigin.AlreadyNew, given[NameChangeField.SamAccountName].Origin);
        Assert.Equal("Anna Maria Nowak", Value(both, NameChangeField.DisplayName));
        Assert.Equal("Nowak Anna Maria", Value(both, NameChangeField.FullName));
        Assert.Equal("anna-maria.nowak", Value(both, NameChangeField.SamAccountName));
        Assert.Equal(NameChangeOrigin.Replaced, both[NameChangeField.DisplayName].Origin);
    }

    [Theory]
    [InlineData("Nowak-Kowalski", "Nowak", "j.nowak-kowalski", "j.nowak")]
    [InlineData("Nowak-Kowalski", "Kowalski", "jnowakkowalski", "jkowalski")]
    [InlineData("Kowalska", "Li", "ali.kowalska", "ali.li")]
    public void ANewNameInsideTheOldOne_OrInsideAnotherWord_DoesNotHoldItBack(
        string oldSurname, string newSurname, string login, string expected)
    {
        var proposal = Propose(Account(oldSurname, sam: login), newSurname);

        Assert.Equal(expected, Value(proposal, NameChangeField.SamAccountName));
        Assert.Equal(NameChangeOrigin.Replaced, proposal[NameChangeField.SamAccountName].Origin);
    }

    [Theory]
    [InlineData("Wisniewska", "Wiśniewska", "Anna Wisniewska", "Anna Wiśniewska")]
    [InlineData("Kowalska Nowak", "Kowalska-Nowak", "Anna Kowalska Nowak", "Anna Kowalska-Nowak")]
    public void OnlyTheMarksOrTheJoinChange_IsStillReplaced(string oldSurname, string newSurname, string display, string expected)
    {
        var proposal = Propose(Account(oldSurname, display: display), newSurname);

        Assert.Equal(expected, Value(proposal, NameChangeField.DisplayName));
        Assert.Equal(NameChangeOrigin.Replaced, proposal[NameChangeField.DisplayName].Origin);
    }

    // ------------------------------------------------------------------ naming rules

    private static readonly AttributeRule[] Standard =
    [
        new(Attr.Cn, "{givenName} {sn}"),
        new(Attr.DisplayName, "{sn} {givenName}"),
        new(Attr.SamAccountName, "{givenName|sam|lower}.{sn|sam|lower}"),
        new(Attr.UserPrincipalName, "{sAMAccountName}"),
        new(Attr.Mail, "{sAMAccountName}@{$mailDomain}"),
    ];

    private static NameChangeProposal ProposeWith(NameChangeAccount account, string surname, params AttributeRule[] rules) =>
        NameChangeProposer.Propose(account, new NameChangeInput(surname, null, NameChangeMode.NamingRules,
            NameChangeRules.Compile(new BulkCreateRules { Attributes = rules }, ObjectKind.User, FakeSchema.CreateForMail(), Now)));

    [Fact]
    public void NamingRules_RenderTheValues_SuffixAndDomainStay()
    {
        var account = Account("Wiśniewska", upn: "cokolwiek@firma.pl", mail: "cos@poczta.pl");

        var proposal = ProposeWith(account, "Żak", Standard);

        Assert.Equal("Anna Żak", Value(proposal, NameChangeField.FullName));
        Assert.Equal("Żak Anna", Value(proposal, NameChangeField.DisplayName));
        Assert.Equal("anna.zak", Value(proposal, NameChangeField.SamAccountName));
        Assert.Equal("anna.zak@firma.pl", Value(proposal, NameChangeField.UserPrincipalName));
        Assert.Equal("anna.zak@poczta.pl", Value(proposal, NameChangeField.Mail));
        Assert.All(proposal.Values.Where(v => v.Field >= NameChangeField.DisplayName), v => Assert.Equal(NameChangeOrigin.Rule, v.Origin));
        Assert.False(proposal[NameChangeField.SamAccountName].AppliedByDefault);
    }

    [Fact]
    public void RulesWithACounter_AreNotUsed_ANumberedAccountKeepsItsNumber()
    {
        AttributeRule[] numbered =
        [
            new(Attr.Cn, "{givenName} {sn}"),
            new(Attr.DisplayName, "{givenName} {sn}"),
            new(Attr.SamAccountName, "kd{$nr:201}"),
            new(Attr.UserPrincipalName, "{sAMAccountName}"),
            new(Attr.Mail, "{sAMAccountName}@{$mailDomain}"),
        ];
        var account = Account("Kowalska", sam: "kd201", upn: "kd201@firma.pl", mail: "anna.kowalska@firma.pl");

        var proposal = ProposeWith(account, "Nowak", numbered);

        Assert.Equal("Anna Nowak", Value(proposal, NameChangeField.FullName));
        Assert.Equal((NameChangeOrigin.Unchanged, "kd201"), (proposal[NameChangeField.SamAccountName].Origin, Value(proposal, NameChangeField.SamAccountName)));
        Assert.Equal("kd201@firma.pl", Value(proposal, NameChangeField.UserPrincipalName));

        // The mail rule depends on the counter too: the address keeps the account's format.
        Assert.Equal("anna.nowak@firma.pl", Value(proposal, NameChangeField.Mail));
        Assert.Equal(NameChangeOrigin.Replaced, proposal[NameChangeField.Mail].Origin);
    }

    [Fact]
    public void RulesThatReadASheetColumn_AreNotUsed_AFieldWithoutARuleKeepsTheFormat()
    {
        AttributeRule[] rules = [new(Attr.Cn, "{sn} {$column:Dział}"), new(Attr.SamAccountName, "{sn|sam|lower}")];
        var account = Account("Kowalska", cn: "Kowalska Anna", sam: "kowalska", upn: "a.kowalska@firma.pl");

        var proposal = ProposeWith(account, "Nowak", rules);

        Assert.Equal((NameChangeOrigin.Replaced, "Nowak Anna"), (proposal[NameChangeField.FullName].Origin, Value(proposal, NameChangeField.FullName)));
        Assert.Equal((NameChangeOrigin.Rule, "nowak"), (proposal[NameChangeField.SamAccountName].Origin, Value(proposal, NameChangeField.SamAccountName)));
        Assert.Equal("a.nowak@firma.pl", Value(proposal, NameChangeField.UserPrincipalName));
    }

    [Fact]
    public void RulesReadTheAttributesTheyName()
    {
        var rules = NameChangeRules.Compile(
            new BulkCreateRules { Attributes = [new(Attr.DisplayName, "{givenName} {sn} ({department})"), new(Attr.Description, "{unicodePwd}")] },
            ObjectKind.User, FakeSchema.CreateForMail(), Now);
        var account = Account("Kowalska") with
        {
            RuleValues = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase) { [Attr.Department] = ["Księgowość"] },
        };

        var proposal = NameChangeProposer.Propose(account, new NameChangeInput("Nowak", null, NameChangeMode.NamingRules, rules));

        Assert.Contains(Attr.Department, rules.ReferencedAttributes);
        Assert.DoesNotContain("unicodePwd", rules.ReferencedAttributes);
        Assert.Equal("Anna Nowak (Księgowość)", Value(proposal, NameChangeField.DisplayName));
    }

    [Fact]
    public void ToStrings_ShowNoValues()
    {
        var account = Account(upn: "a.wisniewska@firma.pl", mail: "a.wisniewska@firma.pl");
        var input = new NameChangeInput("Zielińska", "Hanna");
        var proposal = NameChangeProposer.Propose(account, input);
        var choice = NameChangeChoice.From(proposal) with { SamAccountName = "azielinska" };

        var texts = new[] { account.ToString(), input.ToString(), proposal.ToString(), choice.ToString() }
            .Concat(proposal.Values.Select(v => v.ToString()));

        Assert.All(texts, t => Assert.DoesNotMatch("(?i)wisniewska|wiśniewska|zielinska|zielińska|hanna|anna|firma|contoso|CN=", t));
    }
}
