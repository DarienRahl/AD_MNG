using AdMng.Core.Schema;

namespace AdMng.Testing;

/// <summary>
/// Schema additions for the card walk (design note docs/dev/phase3-card-assignment.md 5) – <b>opt-in</b> through
/// <c>FakeSchema.Create(…, cards: true)</c>, so the attribute lists other tests and screenshots pin do not change:
/// <c>serialNumber</c> as in AD and the Samba lab – PrintableString, multi-valued, 1..64, not indexed, on <c>person</c> (so
/// on users, inetOrgPersons, contacts and computers).
/// </summary>
/// <remarks>
/// <c>caseExactSerialNumber: true</c> gives <c>serialNumber</c> the CaseExactString syntax instead – the fake's only lever for
/// case-exact equality matching (its filters and modify operations follow the syntax) – which proves that nothing relies
/// on how the DC matches the attribute. Its characters are then checked as a directory string, not as PrintableString.
/// </remarks>
public static partial class FakeSchema
{
    private static readonly Dictionary<string, string[]> CardsMayContain = new(StringComparer.OrdinalIgnoreCase)
    {
        ["person"] = ["serialNumber"],
    };

    private static List<AttributeDefinition> CreateCardAttributes(bool caseExactSerialNumber) =>
    [
        Def("serialNumber", caseExactSerialNumber ? AttributeSyntax.CaseExactString : AttributeSyntax.PrintableString,
            single: false, lower: 1, upper: 64),
    ];

    private static void ExtendForCards(List<ClassDefinition> classes)
    {
        for (var i = 0; i < classes.Count; i++)
        {
            if (CardsMayContain.TryGetValue(classes[i].LdapName, out var extra))
            {
                classes[i] = classes[i] with { MayContain = [.. classes[i].MayContain.Concat(extra).Distinct(StringComparer.OrdinalIgnoreCase)] };
            }
        }
    }
}
