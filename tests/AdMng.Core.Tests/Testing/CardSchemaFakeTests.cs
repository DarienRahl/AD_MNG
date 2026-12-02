using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.Testing;

/// <summary>
/// The custom card attributes of the fake schema (design note docs/dev/phase3-card-lookup.md 8, unit 1): an auxiliary
/// class attached to <c>user</c>, as <c>tools/testlab/card-schema.ldf</c> adds it to the Samba lab.
/// </summary>
public sealed class CardSchemaFakeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void TheCardAttributes_AreOptIn()
    {
        Assert.Null(FakeSchema.Create(cards: true).FindAttribute(FakeSchema.CsnText));
        Assert.Null(FakeSchema.Create().FindClass(FakeSchema.CardHolderClass));
    }

    [Fact]
    public void TheAuxiliaryClass_BringsTheTextCardAttributes_ToUsersAndInetOrgPersons_NotToContacts()
    {
        var schema = FakeSchema.Create(cards: true, cardAttributes: true);

        var holder = schema.FindClass(FakeSchema.CardHolderClass);
        Assert.NotNull(holder);
        Assert.Equal(ClassCategory.Auxiliary, holder.Category);
        Assert.Contains(FakeSchema.CardHolderClass, schema.FindClass(ObjectClasses.User)!.AuxiliaryClasses);
        string[] person = ["top", "person", "organizationalPerson"];
        foreach (var name in FakeSchema.CardAttributeNames)
        {
            Assert.Contains(name, schema.GetAllowedAttributes([.. person, ObjectClasses.User]), StringComparer.OrdinalIgnoreCase);
            Assert.Contains(name, schema.GetAllowedAttributes([.. person, ObjectClasses.User, "inetOrgPerson"]), StringComparer.OrdinalIgnoreCase);
            Assert.DoesNotContain(name, schema.GetAllowedAttributes([.. person, ObjectClasses.Contact]), StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void TheCardAttributes_HaveTheSyntaxesOfTheLab_AndAreNotIndexed()
    {
        var schema = FakeSchema.Create(cards: true, cardAttributes: true);

        Assert.Equal(
            [
                (FakeSchema.CsnText, AttributeSyntax.UnicodeString, CardAttributeKind.Text),
                (FakeSchema.CsnPrintable, AttributeSyntax.PrintableString, CardAttributeKind.Text),
                (FakeSchema.CsnCaseExact, AttributeSyntax.CaseExactString, CardAttributeKind.Text),
                (FakeSchema.CsnIa5, AttributeSyntax.IA5String, CardAttributeKind.Text),
                (FakeSchema.CsnDigits, AttributeSyntax.NumericString, CardAttributeKind.Digits),
                (FakeSchema.ULLegPracCsn, AttributeSyntax.UnicodeString, CardAttributeKind.Text),
            ],
            FakeSchema.CardAttributeNames.Select(n => schema.FindAttribute(n)!).Select(d => (d.LdapName, d.Syntax, CardAttributeKinds.Of(d))));
        Assert.All(FakeSchema.CardAttributeNames, n => Assert.False(schema.FindAttribute(n)!.IsIndexed));
        Assert.True(schema.FindAttribute(FakeSchema.CsnText)!.IsSingleValued);
        Assert.False(schema.FindAttribute(FakeSchema.CsnPrintable)!.IsSingleValued);
    }

    [Fact]
    public async Task AUser_TakesACardValue_AContact_DoesNot()
    {
        var builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(cards: true, cardAttributes: true));
        var company = builder.AddSampleCompany();
        var contact = builder.AddContact("Żaneta", "Gość", company.SalesOu);

        await builder.Session.ModifyAsync(company.JanKowalski, [AttributeModification.Replace(FakeSchema.CsnPrintable, "04-a1-b2-c3")], null, Ct);

        Assert.Equal(["04-a1-b2-c3"], builder.Session.GetValues(company.JanKowalski, FakeSchema.CsnPrintable));
        var refused = await Assert.ThrowsAsync<DirectoryException>(
            () => builder.Session.ModifyAsync(contact, [AttributeModification.Replace(FakeSchema.CsnText, "04A1B2C3")], null, Ct));
        Assert.Equal(DirectoryErrorKind.ObjectClassViolation, refused.Kind);
    }
}
