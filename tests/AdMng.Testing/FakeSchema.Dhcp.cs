using AdMng.Core.Schema;

namespace AdMng.Testing;

/// <summary>
/// Schema additions for the authorised DHCP servers of Track N: the <c>dHCPClass</c> objects of <c>CN=NetServices</c> with
/// their real syntaxes (<c>dhcpServers</c> is IA5, multi-valued; the four mandatory attributes of the class are allowed, the
/// readers ask for none of them).
/// </summary>
public static partial class FakeSchema
{
    private static void ExtendForDhcp(List<AttributeDefinition> attributes, List<ClassDefinition> classes, string schemaNc)
    {
        attributes.AddRange(
        [
            Def("dhcpServers", AttributeSyntax.IA5String, single: false),
            Def("dhcpFlags", AttributeSyntax.LargeInteger),
            Def("dhcpIdentification", AttributeSyntax.UnicodeString),
            Def("dhcpType", AttributeSyntax.Integer),
            Def("dhcpUniqueKey", AttributeSyntax.LargeInteger),
        ]);
        classes.Add(Class("dHCPClass", "top", schemaNc, "DHCP-Class", ["dhcpServers", "dhcpFlags", "dhcpIdentification", "dhcpType", "dhcpUniqueKey"]));
    }
}
