using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Model;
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
    public void ThePickerAttributes_AreOneSystemOnlyAndOneConfidential_OnTheStaticClass_AndTwoOnADynamicClass()
    {
        // docs/dev/phase3-card-lookup.md T5 (unit 2): the picker's rules for read-only, confidential and dynamic attributes.
        var schema = FakeSchema.Create(cards: true, cardAttributes: true);
        string[] user = ["top", "person", "organizationalPerson", ObjectClasses.User];

        Assert.True(schema.FindAttribute(FakeSchema.CsnReadOnly)!.IsReadOnly);
        Assert.True(schema.FindAttribute(FakeSchema.CsnSecret)!.IsConfidential);
        Assert.True(SecretAttributes.IsSecret(FakeSchema.CsnSecret, schema));
        Assert.Contains(FakeSchema.CsnReadOnly, schema.GetAllowedAttributes(user), StringComparer.OrdinalIgnoreCase);
        Assert.Contains(FakeSchema.CsnSecret, schema.GetAllowedAttributes(user), StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(FakeSchema.CsnReadOnly, FakeSchema.CardAttributeNames);

        var dynamic = schema.FindClass(FakeSchema.DynamicCardHolderClass);
        Assert.NotNull(dynamic);
        Assert.Equal(ClassCategory.Auxiliary, dynamic.Category);
        Assert.DoesNotContain(schema.Classes, c => c.AuxiliaryClasses.Contains(FakeSchema.DynamicCardHolderClass, StringComparer.OrdinalIgnoreCase));
        foreach (var name in new[] { FakeSchema.BadgeNumber, FakeSchema.StaffCode })
        {
            Assert.Equal(CardAttributeKind.Text, CardAttributeKinds.Of(schema.FindAttribute(name)!));
            Assert.DoesNotContain(name, schema.GetAllowedAttributes(user), StringComparer.OrdinalIgnoreCase);
            Assert.Contains(name, schema.GetAllowedAttributes([.. user, FakeSchema.DynamicCardHolderClass]), StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task APerson_WithTheDynamicClass_TakesItsAttribute_AnotherDoesNot()
    {
        var builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(cards: true, cardAttributes: true));
        var company = builder.AddSampleCompany();
        var classes = builder.Session.GetValues(company.JanKowalski, Attr.ObjectClass).ToList();
        builder.Session.SetValues(company.JanKowalski, Attr.ObjectClass, [.. classes, FakeSchema.DynamicCardHolderClass]);

        await builder.Session.ModifyAsync(company.JanKowalski, [AttributeModification.Replace(FakeSchema.BadgeNumber, "04A1B2C3")], null, Ct);

        Assert.Equal(["04A1B2C3"], builder.Session.GetValues(company.JanKowalski, FakeSchema.BadgeNumber));
        Assert.Equal(ObjectKind.User, (await builder.Session.GetAsync(company.JanKowalski, [Attr.ObjectClass], Ct))!.Kind);
        var refused = await Assert.ThrowsAsync<DirectoryException>(
            () => builder.Session.ModifyAsync(company.LukaszWisniewski, [AttributeModification.Replace(FakeSchema.BadgeNumber, "0BB2C3D4")], null, Ct));
        Assert.Equal(DirectoryErrorKind.ObjectClassViolation, refused.Kind);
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
