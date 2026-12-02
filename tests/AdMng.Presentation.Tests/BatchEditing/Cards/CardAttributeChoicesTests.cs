using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Schema;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Localization;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The one attribute picker of the card settings (design note docs/dev/phase3-card-lookup.md T5): the purposes
/// <em>Assign</em> (the card walk writes there) and <em>Lookup</em> (<em>Also look in</em> of <em>Find card owner</em>), the
/// groups <em>Suggested</em>, <em>Name suggests a card</em> (from the whole schema) and <em>Other attributes</em>, the entry
/// text with the LDAP name once and the kind word, the note of an attribute outside the static class chains, and why a
/// remembered attribute cannot be the card attribute (T6).
/// </summary>
public sealed class CardAttributeChoicesTests
{
    private static readonly ILocalizer English = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));
    private static readonly ILocalizer Polish = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));
    private static readonly ISchemaCatalog Schema = FakeSchema.Create(cards: true, cardAttributes: true);

    [Fact]
    public void Assign_ListsTheSuggested_ThenTheNamesThatSuggestACard_ThenTheOtherAttributes()
    {
        var choices = CardAttributeChoices.Build(Schema, English, CardAttributePurpose.Assign);

        var groups = choices.Select(c => c.Group).ToList();
        Assert.Equal(groups.Order(), groups);
        Assert.Equal([Attr.SerialNumber, Attr.EmployeeNumber, Attr.EmployeeId], choices.Where(c => c.IsSuggested).Select(c => c.LdapName));

        // From the whole schema: the attribute of a dynamic auxiliary class too; the read-only and the confidential one are not
        // written to, and a name with no card word stays out of this group (and, outside the class chains, out of the list).
        Assert.Equal(
            [FakeSchema.BadgeNumber, FakeSchema.CsnCaseExact, FakeSchema.CsnDigits, FakeSchema.CsnIa5, FakeSchema.CsnPrintable, FakeSchema.CsnText, FakeSchema.ULLegPracCsn],
            choices.Where(c => c.Group == CardAttributeGroup.NameSuggestsCard).Select(c => c.LdapName));
        Assert.DoesNotContain(choices, c => c.LdapName is FakeSchema.CsnReadOnly or FakeSchema.CsnSecret or FakeSchema.StaffCode);
        Assert.Contains(choices, c => c.Group == CardAttributeGroup.Other && c.LdapName == Attr.Department);

        Assert.Equal("Suggested", choices.First(c => c.Group == CardAttributeGroup.Suggested).GroupText);
        Assert.Equal("Name suggests a card", choices.First(c => c.Group == CardAttributeGroup.NameSuggestsCard).GroupText);
        Assert.Equal("Other attributes", choices.First(c => c.Group == CardAttributeGroup.Other).GroupText);
        var others = choices.Where(c => c.Group == CardAttributeGroup.Other).Select(c => c.DisplayName).ToList();
        Assert.Equal(others.Order(StringComparer.Create(English.Culture, ignoreCase: true)), others);
    }

    [Fact]
    public void TheEntry_NamesTheLdapNameOnce_TheKind_SingleOrMulti_AndTheLength()
    {
        var choices = CardAttributeChoices.Build(Schema, English, CardAttributePurpose.Assign);
        string Text(string name) => choices.Single(c => c.LdapName == name).Text;

        Assert.Equal("Serial number (serialNumber) · text · multi-valued · up to 64 characters", Text(Attr.SerialNumber));
        Assert.Equal("uLLegPracCSN · text · single-valued · up to 32 characters", Text(FakeSchema.ULLegPracCsn));
        Assert.Equal("admngTestCsnDigits · digits · single-valued · up to 32 characters", Text(FakeSchema.CsnDigits));
        Assert.Equal(CardAttributeKind.Digits, choices.Single(c => c.LdapName == FakeSchema.CsnDigits).Kind);
        Assert.Equal(CardAttributeKind.Text, choices.Single(c => c.LdapName == FakeSchema.ULLegPracCsn).Kind);

        var polish = CardAttributeChoices.Build(Schema, Polish, CardAttributePurpose.Assign);
        Assert.Equal("uLLegPracCSN · tekst · jednowartościowy · maks. 32 zn.", polish.Single(c => c.LdapName == FakeSchema.ULLegPracCsn).Text);
        Assert.Equal("admngTestCsnDigits · cyfry · jednowartościowy · maks. 32 zn.", polish.Single(c => c.LdapName == FakeSchema.CsnDigits).Text);
        Assert.Equal("Nazwa wskazuje na kartę", polish.First(c => c.Group == CardAttributeGroup.NameSuggestsCard).GroupText);
        Assert.Equal("Inne atrybuty", polish.First(c => c.Group == CardAttributeGroup.Other).GroupText);
    }

    [Fact]
    public void AnAttributeOutsideTheClassChains_SaysItIsOnlyOnAccountsWhoseClassesAllowIt()
    {
        var choices = CardAttributeChoices.Build(Schema, English, CardAttributePurpose.Assign);
        var badge = choices.Single(c => c.LdapName == FakeSchema.BadgeNumber);

        Assert.False(badge.InClassChains);
        Assert.Equal("admngTestBadgeNumber · text · single-valued · up to 32 characters · only on accounts whose classes allow it", badge.Text);
        Assert.All(choices.Where(c => c.LdapName != FakeSchema.BadgeNumber), c => Assert.True(c.InClassChains, c.LdapName));
        Assert.EndsWith(
            " · tylko na kontach, których klasy go dopuszczają",
            CardAttributeChoices.Build(Schema, Polish, CardAttributePurpose.Assign).Single(c => c.LdapName == FakeSchema.BadgeNumber).Text,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Lookup_TakesReadOnlyAttributes_ButNeverASecretAnIdentityOrAConstructedOne()
    {
        var lookup = CardAttributeChoices.Build(Schema, English, CardAttributePurpose.Lookup);

        Assert.Contains(lookup, c => c.LdapName == FakeSchema.CsnReadOnly && c.Group == CardAttributeGroup.NameSuggestsCard);
        Assert.Contains(lookup, c => c.LdapName == FakeSchema.BadgeNumber && !c.InClassChains);
        Assert.Contains(lookup, c => c.LdapName == FakeSchema.ULLegPracCsn);
        Assert.Contains(lookup, c => c.LdapName == Attr.SerialNumber && c.IsSuggested);

        // A DC matches no constructed attribute in a search filter (canonicalName is a text one on top): such a choice could
        // never find a card.
        foreach (var never in new[]
                 {
                     FakeSchema.CsnSecret, Attr.SamAccountName, Attr.UserPrincipalName, Attr.Mail, Attr.Cn, Attr.ThumbnailPhoto, Attr.Manager,
                     "unicodePwd", Attr.CanonicalName,
                 })
        {
            Assert.DoesNotContain(lookup, c => string.Equals(c.LdapName, never, StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Lookup_TakesTheAttributesOfContactsToo()
    {
        // L14: Find card owner searches users, inetOrgPersons and contacts – an attribute allowed on contacts only is offered,
        // through the contact's class chain alone: its name has no card word.
        const string ContactOnly = "msExtContactStaffId";
        Assert.False(CardAttributeChoices.SuggestsCard(ContactOnly));
        var schema = FakeSchema.Create(cards: true, cardAttributes: true);
        var contact = schema.Classes.Single(c => c.LdapName == "contact");
        var extended = new SchemaCatalog(
            [.. schema.Attributes, new AttributeDefinition { LdapName = ContactOnly, Syntax = AttributeSyntax.UnicodeString, IsSingleValued = true, RangeUpper = 20 }],
            [.. schema.Classes.Where(c => c != contact), contact with { MayContain = [.. contact.MayContain, ContactOnly] }]);

        var lookup = CardAttributeChoices.Build(extended, English, CardAttributePurpose.Lookup).Single(c => c.LdapName == ContactOnly);
        Assert.True(lookup.InClassChains);
        Assert.Equal(CardAttributeGroup.Other, lookup.Group);
        Assert.True(CardAttributeChoices.InClassChains(extended, ContactOnly, CardAttributePurpose.Lookup));

        // The card attribute is written to users and inetOrgPersons only: outside their chains, with no card word, not listed.
        Assert.False(CardAttributeChoices.InClassChains(extended, ContactOnly, CardAttributePurpose.Assign));
        Assert.DoesNotContain(CardAttributeChoices.Build(extended, English, CardAttributePurpose.Assign), c => c.LdapName == ContactOnly);
    }

    [Fact]
    public void AKeptAttribute_IsListed_WhenItFitsThePurpose()
    {
        // T5: the walk keeps a remembered attribute that exists and fits Assign, also outside the chains and without a card word.
        var kept = CardAttributeChoices.Build(Schema, English, CardAttributePurpose.Assign, [FakeSchema.StaffCode, FakeSchema.CsnSecret, "gone"]);

        var staff = kept.Single(c => c.LdapName == FakeSchema.StaffCode);
        Assert.Equal(CardAttributeGroup.Other, staff.Group);
        Assert.False(staff.InClassChains);
        Assert.EndsWith("only on accounts whose classes allow it", staff.Text, StringComparison.Ordinal);
        Assert.DoesNotContain(kept, c => c.LdapName is FakeSchema.CsnSecret or "gone");
        Assert.Equal(CardAttributeChoices.Build(Schema, English, CardAttributePurpose.Assign).Count + 1, kept.Count);
    }

    [Theory]
    [InlineData(FakeSchema.ULLegPracCsn, CardAttributeProblem.None)]
    [InlineData(FakeSchema.StaffCode, CardAttributeProblem.None)]
    [InlineData(FakeSchema.CsnDigits, CardAttributeProblem.None)]
    [InlineData("numerKarty", CardAttributeProblem.NotInSchema)]
    [InlineData(FakeSchema.CsnSecret, CardAttributeProblem.Secret)]
    [InlineData("unicodePwd", CardAttributeProblem.Secret)]
    [InlineData(Attr.ThumbnailPhoto, CardAttributeProblem.Binary)]
    [InlineData(FakeSchema.CsnReadOnly, CardAttributeProblem.NotWritable)]
    [InlineData(Attr.WhenCreated, CardAttributeProblem.NotWritable)]
    [InlineData(Attr.Manager, CardAttributeProblem.NotWritable)]
    [InlineData(Attr.SamAccountName, CardAttributeProblem.NotWritable)]
    [InlineData(Attr.Cn, CardAttributeProblem.NotWritable)]
    public void WhyAnAttributeCannotTakeTheCards_IsOneOfTheFallbackReasons(string attribute, CardAttributeProblem expected)
    {
        Assert.Equal(expected, CardAttributeChoices.AssignProblem(Schema, attribute));
    }

    [Fact]
    public void TheNoneEntry_HasNoAttribute()
    {
        var none = CardAttributeChoices.None(English);

        Assert.True(none.IsNone);
        Assert.Equal(string.Empty, none.LdapName);
        Assert.Equal("None", none.Text);
        Assert.Equal("Brak", CardAttributeChoices.None(Polish).Text);
        Assert.DoesNotContain(CardAttributeChoices.Build(Schema, English, CardAttributePurpose.Lookup), c => c.IsNone);
    }
}
