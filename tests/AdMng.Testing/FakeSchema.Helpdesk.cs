using AdMng.Core.Schema;

namespace AdMng.Testing;

/// <summary>
/// Schema additions of the helpdesk reads (design note docs/dev/p5-helpdesk.md) - <b>opt-in</b> through
/// <c>FakeSchema.Create(…, helpdesk: true)</c>: Windows LAPS and legacy Microsoft LAPS on computers, the BitLocker recovery
/// attributes and the constructed linked value metadata, with the syntaxes and confidential flags of the real schema.
/// </summary>
public static partial class FakeSchema
{
    private static List<AttributeDefinition> CreateHelpdeskAttributes() =>
    [
        Def("msLAPS-PasswordExpirationTime", AttributeSyntax.LargeInteger),
        Def("msLAPS-Password", AttributeSyntax.UnicodeString) with { IsConfidential = true },
        Def("msLAPS-EncryptedPassword", AttributeSyntax.OctetString) with { IsConfidential = true },
        Def("ms-Mcs-AdmPwdExpirationTime", AttributeSyntax.LargeInteger),
        Def("ms-Mcs-AdmPwd", AttributeSyntax.UnicodeString) with { IsConfidential = true },
        Def("msFVE-RecoveryPassword", AttributeSyntax.UnicodeString) with { IsConfidential = true },
        Def("msFVE-RecoveryGuid", AttributeSyntax.OctetString, lower: 16, upper: 16),
        Def("msFVE-VolumeGuid", AttributeSyntax.OctetString, lower: 16, upper: 16),
        Def("msFVE-KeyPackage", AttributeSyntax.OctetString) with { IsConfidential = true },
        Def("msDS-ReplValueMetaData", AttributeSyntax.UnicodeString, single: false, constructed: true),
    ];

    private static void ExtendForHelpdesk(List<ClassDefinition> classes)
    {
        for (var i = 0; i < classes.Count; i++)
        {
            string[] extra = classes[i].LdapName switch
            {
                "top" => ["msDS-ReplValueMetaData"],
                "computer" =>
                [
                    "msLAPS-PasswordExpirationTime", "msLAPS-Password", "msLAPS-EncryptedPassword",
                    "ms-Mcs-AdmPwdExpirationTime", "ms-Mcs-AdmPwd",
                ],
                "msFVE-RecoveryInformation" => ["msFVE-RecoveryPassword", "msFVE-RecoveryGuid", "msFVE-VolumeGuid", "msFVE-KeyPackage"],
                _ => [],
            };
            if (extra.Length > 0)
            {
                classes[i] = classes[i] with { MayContain = [.. classes[i].MayContain, .. extra] };
            }
        }
    }
}
