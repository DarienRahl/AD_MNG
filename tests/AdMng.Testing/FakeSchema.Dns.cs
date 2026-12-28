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
        // "dc" is the RDN attribute of a dnsNode (mustContain in the real schema); an added node gets it from its DN.
        Allow(classes, "dnsNode", ["dnsRecord", "dc"]);
        if (!classes.Exists(c => c.LdapName == "crossRef"))
        {
            classes.Add(Class("crossRef", "top", schemaNc, "Cross-Ref"));
        }

        Allow(classes, "crossRef", ["nCName", "msDS-NC-Replica-Locations"]);
        classes.Add(Class("dnsZone", "top", schemaNc, "Dns-Zone", ["dNSProperty"]));

        // The real schemaIDGUIDs of the base schema (the same in every forest), so that access entries can name them.
        SetClassGuid(classes, "dnsZone", new("e0fa1e8b-9b45-11d0-afdd-00c04fd930c9"));
        SetClassGuid(classes, "dnsNode", new("e0fa1e8c-9b45-11d0-afdd-00c04fd930c9"));
        SetAttributeGuid(attributes, "dnsRecord", new("e0fa1e69-9b45-11d0-afdd-00c04fd930c9"));
        SetAttributeGuid(attributes, "dNSProperty", new("675a15fe-3b70-11d2-90cc-00c04fd91ab1"));
        SetAttributeGuid(attributes, "dNSTombstoned", new("d5eb2eb7-be4e-463b-a214-634a44d7392e"));
    }

    private static void SetClassGuid(List<ClassDefinition> classes, string name, Guid guid)
    {
        var index = classes.FindIndex(c => c.LdapName == name);
        classes[index] = classes[index] with { SchemaIdGuid = guid };
    }

    private static void SetAttributeGuid(List<AttributeDefinition> attributes, string name, Guid guid)
    {
        var index = attributes.FindIndex(a => a.LdapName == name);
        if (index >= 0)
        {
            attributes[index] = attributes[index] with { SchemaIdGuid = guid };
        }
    }

    private static void Allow(List<ClassDefinition> classes, string name, IReadOnlyList<string> attributes)
    {
        var index = classes.FindIndex(c => c.LdapName == name);
        classes[index] = classes[index] with { MayContain = [.. classes[index].MayContain.Concat(attributes).Distinct(StringComparer.OrdinalIgnoreCase)] };
    }
}
