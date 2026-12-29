using AdMng.Core.Schema;

namespace AdMng.Testing;

/// <summary>
/// Schema additions of the rarer ADUC tabs (design note docs/dev/p6-aduc-tabs.md) - <b>opt-in</b> through
/// <see cref="CreateWithRareTabs"/>: the dial-in attributes on <c>user</c> (and so on computers), the RFC 2307 attributes on
/// the auxiliary classes <c>posixAccount</c> and <c>posixGroup</c>, and the password replication policy of a read-only
/// domain controller on <c>computer</c>. The default schema does not define them, so its page lists do not change.
/// </summary>
public static partial class FakeSchema
{
    /// <summary>The default schema with the rare tab attributes.</summary>
    public static SchemaCatalog CreateWithRareTabs(string schemaNamingContext = DefaultSchemaNamingContext) =>
        WithRareTabs(Create(schemaNamingContext));

    /// <summary><paramref name="baseline"/> (e.g. one with other opt-ins) with the rare tab attributes.</summary>
    public static SchemaCatalog WithRareTabs(ISchemaCatalog baseline)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        List<AttributeDefinition> attributes = [.. baseline.Attributes];
        attributes.AddRange(
        [
            Def("msNPAllowDialin", AttributeSyntax.Boolean),
            Def("msRADIUSServiceType", AttributeSyntax.Integer),
            Def("msRADIUSCallbackNumber", AttributeSyntax.IA5String, lower: 1, upper: 48),
            Def("msRADIUSFramedIPAddress", AttributeSyntax.Integer),
            Def("msRADIUSFramedRoute", AttributeSyntax.IA5String, single: false),
            Def("uid", AttributeSyntax.UnicodeString, single: false),
            Def("uidNumber", AttributeSyntax.Integer),
            Def("gidNumber", AttributeSyntax.Integer),
            Def("unixHomeDirectory", AttributeSyntax.IA5String, lower: 1, upper: 2048),
            Def("loginShell", AttributeSyntax.IA5String, lower: 1, upper: 1024),
            Def("msDS-RevealOnDemandGroup", AttributeSyntax.DistinguishedName, single: false, linkId: 2112),
            Def("msDS-NeverRevealGroup", AttributeSyntax.DistinguishedName, single: false, linkId: 2110),
            Def("msDS-RevealedList", AttributeSyntax.DistinguishedName, single: false, constructed: true),
        ]);

        var classes = baseline.Classes.Select(c => c.LdapName switch
        {
            "user" => c with
            {
                AuxiliaryClasses = [.. c.AuxiliaryClasses, "posixAccount"],
                MayContain =
                [
                    .. c.MayContain, "msNPAllowDialin", "msRADIUSServiceType", "msRADIUSCallbackNumber",
                    "msRADIUSFramedIPAddress", "msRADIUSFramedRoute",
                ],
            },
            "group" => c with { AuxiliaryClasses = [.. c.AuxiliaryClasses, "posixGroup"] },
            "computer" => c with
            {
                MayContain = [.. c.MayContain, "msDS-RevealOnDemandGroup", "msDS-NeverRevealGroup", "msDS-RevealedList"],
            },
            _ => c,
        }).ToList();
        classes.Add(new ClassDefinition
        {
            LdapName = "posixAccount",
            Category = ClassCategory.Auxiliary,
            MayContain = ["uid", "uidNumber", "gidNumber", "unixHomeDirectory", "loginShell"],
        });
        classes.Add(new ClassDefinition { LdapName = "posixGroup", Category = ClassCategory.Auxiliary, MayContain = ["gidNumber"] });
        return new SchemaCatalog(attributes, classes, CreateDisplayNames());
    }
}
