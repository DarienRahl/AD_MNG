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

    /// <summary><see cref="Create"/> plus the attributes of this extension.</summary>
    public static SchemaCatalog CreateForMail(string schemaNamingContext = DefaultSchemaNamingContext) =>
        CreateCore(schemaNamingContext, mailboxes: true, mail: true);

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

    private static void ExtendForMail(List<ClassDefinition> classes)
    {
        for (var i = 0; i < classes.Count; i++)
        {
            if (string.Equals(classes[i].LdapName, "mailRecipient", StringComparison.OrdinalIgnoreCase))
            {
                classes[i] = classes[i] with
                {
                    MayContain = [.. classes[i].MayContain.Concat(MailExtensionAttributes).Distinct(StringComparer.OrdinalIgnoreCase)],
                };
            }
        }
    }
}
