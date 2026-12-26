using AdMng.Core.Schema;

namespace AdMng.Testing;

/// <summary>
/// Schema additions for the DNS zones of Track N: the <c>dnsZone</c> and <c>crossRef</c> classes and the attributes the
/// readers ask for (<c>dnsNode</c> itself is in the watchdog schema, which gets <c>dnsRecord</c> here). Additions only
/// relax the fake; what the bulk creation additions already define is kept.
/// </summary>
public static partial class FakeSchema
{
    private static void ExtendForDns(List<AttributeDefinition> attributes, List<ClassDefinition> classes, string schemaNc)
    {
        AttributeDefinition[] dnsAttributes =
        [
            Def("dnsRecord", AttributeSyntax.OctetString, single: false),
            Def("dNSProperty", AttributeSyntax.OctetString, single: false),
            Def("nCName", AttributeSyntax.DistinguishedName),
            Def("msDS-NC-Replica-Locations", AttributeSyntax.DistinguishedName, single: false),
        ];
        attributes.AddRange(dnsAttributes.Where(added => !attributes.Exists(a => a.LdapName == added.LdapName)));
        Allow(classes, "dnsNode", ["dnsRecord"]);
        if (!classes.Exists(c => c.LdapName == "crossRef"))
        {
            classes.Add(Class("crossRef", "top", schemaNc, "Cross-Ref"));
        }

        Allow(classes, "crossRef", ["nCName", "msDS-NC-Replica-Locations"]);
        classes.Add(Class("dnsZone", "top", schemaNc, "Dns-Zone", ["dNSProperty"]));
    }

    private static void Allow(List<ClassDefinition> classes, string name, IReadOnlyList<string> attributes)
    {
        var index = classes.FindIndex(c => c.LdapName == name);
        classes[index] = classes[index] with { MayContain = [.. classes[index].MayContain.Concat(attributes).Distinct(StringComparer.OrdinalIgnoreCase)] };
    }
}
