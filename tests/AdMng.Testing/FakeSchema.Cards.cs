using AdMng.Core.Schema;

namespace AdMng.Testing;

/// <summary>
/// Schema additions for the card walk (design note docs/dev/phase3-card-assignment.md 5) – <b>opt-in</b> through
/// <c>FakeSchema.Create(…, cards: true)</c>, so the attribute lists other tests and screenshots pin do not change:
/// <c>serialNumber</c> as in AD and the Samba lab – PrintableString, multi-valued, 1..64, not indexed, on <c>person</c> (so
/// on users, inetOrgPersons, contacts and computers). <c>cardAttributes: true</c> adds the custom text card attributes of
/// <em>Find card owner</em> (docs/dev/phase3-card-lookup.md 8, unit 1) on the auxiliary class
/// <see cref="CardHolderClass"/>, none of them indexed.
/// </summary>
/// <remarks>
/// <para>For the attribute picker (docs/dev/phase3-card-lookup.md T5, unit 2) <c>cardAttributes: true</c> also adds, fake only,
/// a system-only (<see cref="CsnReadOnly"/>) and a confidential (<see cref="CsnSecret"/>) text attribute on
/// <see cref="CardHolderClass"/>, and the auxiliary class <see cref="DynamicCardHolderClass"/> that no class lists – an object
/// gets it as an <c>objectClass</c> value of its own, as a dynamic auxiliary class – with <see cref="BadgeNumber"/> (a name
/// that suggests a card) and <see cref="StaffCode"/> (a name that does not).</para>
/// <c>caseExactSerialNumber: true</c> gives <c>serialNumber</c> the CaseExactString syntax instead – the fake's only lever for
/// case-exact equality matching (its filters and modify operations follow the syntax) – which proves that nothing relies
/// on how the DC matches the attribute. Its characters are then checked as a directory string, not as PrintableString.
/// </remarks>
public static partial class FakeSchema
{
    /// <summary>The auxiliary class of the custom card attributes (<c>cardAttributes: true</c>), attached to <c>user</c>.</summary>
    public const string CardHolderClass = "admngTestCardHolder";

    /// <summary>Unicode String (2.5.5.12), single-valued, 1..64 – as in the lab (<c>tools/testlab/card-schema.ldf</c>).</summary>
    public const string CsnText = "admngTestCsnText";

    /// <summary>Printable String (2.5.5.5, oMSyntax 19), multi-valued, 1..64 – as in the lab.</summary>
    public const string CsnPrintable = "admngTestCsnPrintable";

    /// <summary>Case-exact String (2.5.5.3), single-valued, 1..64 – the fake's lever for case-exact matching (fake only).</summary>
    public const string CsnCaseExact = "admngTestCsnCaseExact";

    /// <summary>IA5 String (2.5.5.5, oMSyntax 22), single-valued, 1..64 (fake only).</summary>
    public const string CsnIa5 = "admngTestCsnIa5";

    /// <summary>Numeric String (2.5.5.6), single-valued, 1..32 (fake only).</summary>
    public const string CsnDigits = "admngTestCsnDigits";

    /// <summary>
    /// The owner's attribute (design note docs/dev/phase3-card-lookup.md 1). Its real syntax is not known yet (question
    /// 1); the fake gives it the most common syntax of a custom attribute, Unicode String, single-valued, 1..32.
    /// </summary>
    public const string ULLegPracCsn = "uLLegPracCSN";

    /// <summary>Unicode String, single-valued, 1..64, system-only (fake only): the lookup may search it, the walk cannot write it.</summary>
    public const string CsnReadOnly = "admngTestCsnReadOnly";

    /// <summary>Unicode String, single-valued, 1..64, confidential (searchFlags 0x80; fake only): no card picker lists it.</summary>
    public const string CsnSecret = "admngTestCsnSecret";

    /// <summary>
    /// An auxiliary class that no class lists in its <c>auxiliaryClass</c> (fake only): an object holds its attributes only
    /// when its own <c>objectClass</c> names it – a dynamic auxiliary class.
    /// </summary>
    public const string DynamicCardHolderClass = "admngTestBadgeHolder";

    /// <summary>Unicode String, single-valued, 1..32, on <see cref="DynamicCardHolderClass"/> only; its name suggests a card.</summary>
    public const string BadgeNumber = "admngTestBadgeNumber";

    /// <summary>Unicode String, single-valued, 1..32, on <see cref="DynamicCardHolderClass"/> only; its name suggests no card.</summary>
    public const string StaffCode = "admngTestStaffCode";

    /// <summary>The custom card attributes of <c>cardAttributes: true</c>, in their schema order.</summary>
    public static IReadOnlyList<string> CardAttributeNames { get; } = [CsnText, CsnPrintable, CsnCaseExact, CsnIa5, CsnDigits, ULLegPracCsn];

    private static readonly Dictionary<string, string[]> CardsMayContain = new(StringComparer.OrdinalIgnoreCase)
    {
        ["person"] = ["serialNumber"],
    };

    private static List<AttributeDefinition> CreateCardAttributes(bool caseExactSerialNumber) =>
    [
        Def("serialNumber", caseExactSerialNumber ? AttributeSyntax.CaseExactString : AttributeSyntax.PrintableString,
            single: false, lower: 1, upper: 64),
    ];

    private static List<AttributeDefinition> CreateCustomCardAttributes() =>
    [
        Def(CsnText, AttributeSyntax.UnicodeString, lower: 1, upper: 64),
        Def(CsnPrintable, AttributeSyntax.PrintableString, single: false, lower: 1, upper: 64),
        Def(CsnCaseExact, AttributeSyntax.CaseExactString, lower: 1, upper: 64),
        Def(CsnIa5, AttributeSyntax.IA5String, lower: 1, upper: 64),
        Def(CsnDigits, AttributeSyntax.NumericString, lower: 1, upper: 32),
        Def(ULLegPracCsn, AttributeSyntax.UnicodeString, lower: 1, upper: 32),
        Def(CsnReadOnly, AttributeSyntax.UnicodeString, lower: 1, upper: 64, systemOnly: true),
        Def(CsnSecret, AttributeSyntax.UnicodeString, lower: 1, upper: 64) with { IsConfidential = true },
        Def(BadgeNumber, AttributeSyntax.UnicodeString, lower: 1, upper: 32),
        Def(StaffCode, AttributeSyntax.UnicodeString, lower: 1, upper: 32),
    ];

    /// <summary>
    /// The auxiliary class <see cref="CardHolderClass"/> with the custom card attributes, in the <c>auxiliaryClass</c> list of
    /// <c>user</c> (so of inetOrgPerson and computer, not of contact) – how the lab's schema step attaches it.
    /// </summary>
    private static void ExtendForCustomCardAttributes(List<ClassDefinition> classes)
    {
        classes.Add(new ClassDefinition
        {
            LdapName = CardHolderClass,
            Category = ClassCategory.Auxiliary,
            SubClassOf = "top",
            MayContain = [.. CardAttributeNames, CsnReadOnly, CsnSecret],
        });
        classes.Add(new ClassDefinition
        {
            LdapName = DynamicCardHolderClass,
            Category = ClassCategory.Auxiliary,
            SubClassOf = "top",
            MayContain = [BadgeNumber, StaffCode],
        });
        var user = classes.FindIndex(c => string.Equals(c.LdapName, "user", StringComparison.OrdinalIgnoreCase));
        classes[user] = classes[user] with { AuxiliaryClasses = [.. classes[user].AuxiliaryClasses, CardHolderClass] };
    }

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
