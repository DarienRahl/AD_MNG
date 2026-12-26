using AdMng.Core.Schema;

namespace AdMng.Testing;

/// <summary>
/// Schema additions for <em>copy user</em> (docs/dev/p3-copy-user.md 9). Microsoft's default copy set
/// (<c>searchFlags</c> 0x10) among the fake's attributes carries <see cref="AttributeDefinition.IsCopiedOnDuplicate"/> in
/// every fake schema. The attributes the base schema lacks are <b>opt-in</b> (<see cref="CreateForCopyUser"/>), so the
/// attribute lists other tests pin do not change: <c>assistant</c> and <c>msRADIUSFramedIPAddress</c> (both copied by
/// Windows), a custom attribute marked as copied and a custom one that is not.
/// </summary>
public static partial class FakeSchema
{
    /// <summary>A custom attribute of the company that the schema marks as copied.</summary>
    public const string CopiedCustomAttribute = "contosoCostCenter";

    /// <summary>A custom attribute of the company that is not marked.</summary>
    public const string UncopiedCustomAttribute = "contosoDeskNumber";

    /// <summary>The attributes of this schema that Windows marks as copied by default (Microsoft's schema reference).</summary>
    private static readonly HashSet<string> CopiedByDefault = new(StringComparer.OrdinalIgnoreCase)
    {
        "accountExpires", "logonHours", "userWorkstations", "userAccountControl", "primaryGroupID", "memberOf",
        "homeDirectory", "homeDrive", "profilePath", "scriptPath", "company", "department", "employeeType", "manager", "assistant",
        "c", "co", "countryCode", "l", "st", "postalCode", "postOfficeBox", "msRADIUSFramedIPAddress",
    };

    /// <summary>
    /// <see cref="Create"/> (with the bulk-create attributes) plus the attributes of this extension, allowed on users.
    /// </summary>
    public static SchemaCatalog CreateForCopyUser(string schemaNamingContext = DefaultSchemaNamingContext) =>
        CreateCore(schemaNamingContext, mailboxes: true, bulkCreate: true, copyUser: true);

    private static List<AttributeDefinition> CreateCopyUserAttributes() =>
    [
        Def("assistant", AttributeSyntax.DistinguishedName),
        Def("msRADIUSFramedIPAddress", AttributeSyntax.Integer),
        Def(CopiedCustomAttribute, AttributeSyntax.UnicodeString, lower: 1, upper: 16) with { IsCopiedOnDuplicate = true },
        Def(UncopiedCustomAttribute, AttributeSyntax.UnicodeString, lower: 1, upper: 16),
    ];

    private static void ExtendForCopyUser(List<ClassDefinition> classes)
    {
        for (var i = 0; i < classes.Count; i++)
        {
            if (string.Equals(classes[i].LdapName, "user", StringComparison.OrdinalIgnoreCase))
            {
                classes[i] = classes[i] with
                {
                    MayContain =
                    [
                        .. classes[i].MayContain.Concat(["assistant", "msRADIUSFramedIPAddress", CopiedCustomAttribute, UncopiedCustomAttribute])
                            .Distinct(StringComparer.OrdinalIgnoreCase),
                    ],
                };
            }
        }
    }
}
