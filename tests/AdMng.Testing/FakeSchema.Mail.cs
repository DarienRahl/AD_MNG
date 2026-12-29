using AdMng.Core.ActiveDirectory;
using AdMng.Core.MailAddresses;
using AdMng.Core.Schema;

namespace AdMng.Testing;

/// <summary>
/// Schema additions for the mail addresses (docs/dev/p3-mail-addresses.md 11), <b>opt-in</b> through
/// <see cref="CreateForMail"/> so the attribute lists other tests pin do not change: <c>mailNickname</c>,
/// <c>targetAddress</c> and the marks of an email address policy, allowed on every <c>mailRecipient</c> (users, contacts,
/// groups) like the Exchange extension does.
/// </summary>
public static partial class FakeSchema
{
    private static readonly string[] MailExtensionAttributes =
    [
        Attr.MailNickname, Attr.TargetAddress, MailAddressRules.PoliciesIncludedAttribute, MailAddressRules.PoliciesExcludedAttribute,
        MailAddressRules.RecipientDisplayTypeAttribute, MailAddressRules.RecipientTypeDetailsAttribute,
    ];

    /// <summary>The attributes replicated to the global catalog in the schema of <see cref="CreateForExchangeRecipients"/>.</summary>
    private static readonly string[] CatalogMailAttributes = [Attr.Mail, Attr.ProxyAddresses, Attr.MailNickname, Attr.TargetAddress];

    /// <summary><see cref="Create"/> plus the attributes of this extension.</summary>
    public static SchemaCatalog CreateForMail(string schemaNamingContext = DefaultSchemaNamingContext) =>
        CreateCore(schemaNamingContext, mailboxes: true, mail: true);

    /// <summary>
    /// <see cref="CreateForMail"/> plus what the other Exchange attributes of a recipient need
    /// (docs/dev/p3-exchange-attributes.md 9), <b>opt-in</b> like it: <c>extensionAttribute1–15</c> on every mailRecipient,
    /// the mailbox marks <c>homeMDB</c> and <c>msExchRemoteRecipientType</c> on users and the global catalog marks of
    /// <c>mail</c>, <c>proxyAddresses</c>, <c>mailNickname</c> and <c>targetAddress</c>.
    /// </summary>
    /// <param name="outsideGlobalCatalog">Those of the four that are not marked, as a schema without them in the catalog.</param>
    public static SchemaCatalog CreateForExchangeRecipients(params string[] outsideGlobalCatalog) =>
        CreateCore(DefaultSchemaNamingContext, mailboxes: true, mail: true, recipientsOutsideCatalog: outsideGlobalCatalog);

    /// <summary>The definitions the schema does not have yet (the mailbox extension defines the mailbox type).</summary>
    private static IEnumerable<AttributeDefinition> CreateMailAttributes(IReadOnlyList<AttributeDefinition> existing)
    {
        AttributeDefinition[] all =
        [
            Def(Attr.MailNickname, AttributeSyntax.UnicodeString, lower: 1, upper: 64),
            Def(Attr.TargetAddress, AttributeSyntax.UnicodeString),
            Def(MailAddressRules.PoliciesIncludedAttribute, AttributeSyntax.UnicodeString, single: false),
            Def(MailAddressRules.PoliciesExcludedAttribute, AttributeSyntax.UnicodeString, single: false),
            Def(MailAddressRules.RecipientDisplayTypeAttribute, AttributeSyntax.Integer),
            Def(MailAddressRules.RecipientTypeDetailsAttribute, AttributeSyntax.LargeInteger),
        ];
        var names = existing.Select(a => a.LdapName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. all.Where(a => !names.Contains(a.LdapName))];
    }

    private static void ExtendForMail(List<ClassDefinition> classes) => AllowOn(classes, "mailRecipient", MailExtensionAttributes);

    private static void ExtendForExchangeRecipients(
        List<AttributeDefinition> attributes, List<ClassDefinition> classes, IReadOnlyList<string> outsideGlobalCatalog)
    {
        var custom = MailAddressRules.CustomAttributes;
        var names = attributes.Select(a => a.LdapName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        attributes.AddRange(custom.Where(n => !names.Contains(n))
            .Select(n => Def(n, AttributeSyntax.UnicodeString, lower: 1, upper: 1024)));
        attributes.Add(Def(MailAddressRules.HomeMailboxDatabaseAttribute, AttributeSyntax.DistinguishedName));
        attributes.Add(Def(MailAddressRules.RemoteRecipientTypeAttribute, AttributeSyntax.LargeInteger));
        AllowOn(classes, "mailRecipient", custom);
        AllowOn(classes, "user", [MailAddressRules.HomeMailboxDatabaseAttribute, MailAddressRules.RemoteRecipientTypeAttribute]);
        for (var i = 0; i < attributes.Count; i++)
        {
            if (CatalogMailAttributes.Contains(attributes[i].LdapName, StringComparer.OrdinalIgnoreCase)
                && !outsideGlobalCatalog.Contains(attributes[i].LdapName, StringComparer.OrdinalIgnoreCase))
            {
                attributes[i] = attributes[i] with { IsInGlobalCatalog = true };
            }
        }
    }

    private static void AllowOn(List<ClassDefinition> classes, string className, IReadOnlyList<string> attributes)
    {
        for (var i = 0; i < classes.Count; i++)
        {
            if (string.Equals(classes[i].LdapName, className, StringComparison.OrdinalIgnoreCase))
            {
                classes[i] = classes[i] with
                {
                    MayContain = [.. classes[i].MayContain.Concat(attributes).Distinct(StringComparer.OrdinalIgnoreCase)],
                };
            }
        }
    }
}
