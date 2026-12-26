using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Copying;

/// <summary>What the copy takes and never takes (docs/dev/p3-copy-user.md 3).</summary>
public sealed class UserCopyPolicyTests
{
    private static readonly SchemaCatalog Schema = FakeSchema.CreateForCopyUser();

    private static readonly IReadOnlySet<string> Allowed =
        new HashSet<string>(Schema.GetAllowedAttributes(CreationNames.ClassChainOf(ObjectKind.User)), StringComparer.OrdinalIgnoreCase);

    [Theory]
    [InlineData("objectSid", UserCopySkipReason.Identity)]
    [InlineData("sIDHistory", UserCopySkipReason.Identity)]
    [InlineData("objectGUID", UserCopySkipReason.Identity)]
    [InlineData("cn", UserCopySkipReason.Identity)]
    [InlineData("sAMAccountName", UserCopySkipReason.Identity)]
    [InlineData("userPrincipalName", UserCopySkipReason.Identity)]
    [InlineData("givenName", UserCopySkipReason.Identity)]
    [InlineData("sn", UserCopySkipReason.Identity)]
    [InlineData("initials", UserCopySkipReason.Identity)]
    [InlineData("middleName", UserCopySkipReason.Identity)]
    [InlineData("displayName", UserCopySkipReason.Identity)]
    [InlineData("mail", UserCopySkipReason.Mail)]
    [InlineData("proxyAddresses", UserCopySkipReason.Mail)]
    [InlineData("mailNickname", UserCopySkipReason.Mail)]
    [InlineData("legacyExchangeDN", UserCopySkipReason.Mail)]
    [InlineData("showInAddressBook", UserCopySkipReason.Mail)]
    [InlineData("msExchHideFromAddressLists", UserCopySkipReason.Mail)]
    [InlineData("msRTCSIP-PrimaryUserAddress", UserCopySkipReason.Mail)]
    [InlineData("employeeID", UserCopySkipReason.OnePerson)]
    [InlineData("employeeNumber", UserCopySkipReason.OnePerson)]
    [InlineData("uidNumber", UserCopySkipReason.OnePerson)]
    [InlineData("thumbnailPhoto", UserCopySkipReason.OnePerson)]
    [InlineData("msRADIUSFramedIPAddress", UserCopySkipReason.OnePerson)]
    [InlineData("msRASSavedFramedRoute", UserCopySkipReason.OnePerson)]
    [InlineData("userCertificate", UserCopySkipReason.Credential)]
    [InlineData("userPKCS12", UserCopySkipReason.Credential)]
    [InlineData("altSecurityIdentities", UserCopySkipReason.Credential)]
    [InlineData("msDS-KeyCredentialLink", UserCopySkipReason.Credential)]
    [InlineData("msPKIAccountCredentials", UserCopySkipReason.Credential)]
    [InlineData("servicePrincipalName", UserCopySkipReason.Delegation)]
    [InlineData("msDS-AllowedToDelegateTo", UserCopySkipReason.Delegation)]
    [InlineData("msDS-AllowedToActOnBehalfOfOtherIdentity", UserCopySkipReason.Delegation)]
    [InlineData("adminCount", UserCopySkipReason.DirectoryKept)]
    [InlineData("nTSecurityDescriptor", UserCopySkipReason.DirectoryKept)]
    [InlineData("pwdLastSet", UserCopySkipReason.DirectoryKept)]
    [InlineData("lockoutTime", UserCopySkipReason.DirectoryKept)]
    [InlineData("lastLogonTimestamp", UserCopySkipReason.DirectoryKept)]
    [InlineData("badPwdCount", UserCopySkipReason.DirectoryKept)]
    [InlineData("LOGONCOUNT", UserCopySkipReason.DirectoryKept)]
    public void ExcludedAttributes_StayExcluded_EvenWhenTheSchemaMarksThem(string attribute, UserCopySkipReason reason)
    {
        Assert.Equal(reason, UserCopyPolicy.ExcludedByName(attribute));
        var marked = new AttributeDefinition { LdapName = attribute, Syntax = AttributeSyntax.UnicodeString, IsCopiedOnDuplicate = true };

        Assert.Equal(reason, UserCopyPolicy.Judge(marked, Allowed, Schema));
    }

    [Theory]
    [InlineData("userAccountControl")]
    [InlineData("accountExpires")]
    [InlineData("memberOf")]
    [InlineData("member")]
    [InlineData("primaryGroupID")]
    public void OwnRules_AreNoCopiedAttributes(string attribute)
    {
        Assert.True(UserCopyPolicy.IsHandled(attribute));
        Assert.DoesNotContain(attribute, UserCopyPolicy.AttributesToRead(Schema), StringComparer.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("department", null)]
    [InlineData("manager", null)]
    [InlineData("logonHours", null)]
    [InlineData("userWorkstations", null)]
    [InlineData("c", null)]
    [InlineData(FakeSchema.CopiedCustomAttribute, null)]
    public void MarkedAttributes_AreCopied(string attribute, UserCopySkipReason? reason)
    {
        var definition = Schema.FindAttribute(attribute)!;

        Assert.True(definition.IsCopiedOnDuplicate);
        Assert.Equal(reason, UserCopyPolicy.Judge(definition, Allowed, Schema));
    }

    [Theory]
    [InlineData("title")]
    [InlineData("telephoneNumber")]
    [InlineData("streetAddress")]
    [InlineData("description")]
    [InlineData(FakeSchema.UncopiedCustomAttribute)]
    public void UnmarkedAttributes_AreNotRead(string attribute)
    {
        Assert.False(Schema.FindAttribute(attribute)!.IsCopiedOnDuplicate);
        Assert.DoesNotContain(attribute, UserCopyPolicy.AttributesToRead(Schema), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void SecretsConfidentialBackLinksClassAndBinaryAttributes_AreNeverCopied()
    {
        var confidential = new AttributeDefinition { LdapName = "contosoPin", Syntax = AttributeSyntax.UnicodeString, IsCopiedOnDuplicate = true, IsConfidential = true };
        var catalog = new SchemaCatalog([.. Schema.Attributes, confidential], Schema.Classes);

        Assert.Equal(UserCopySkipReason.Secret, UserCopyPolicy.Judge(confidential, Allowed, catalog));
        Assert.DoesNotContain("contosoPin", UserCopyPolicy.AttributesToRead(catalog));
        Assert.DoesNotContain("unicodePwd", UserCopyPolicy.AttributesToRead(Schema));
        Assert.Equal(UserCopySkipReason.ReadOnly, UserCopyPolicy.Judge(Schema.FindAttribute("directReports")!, Allowed, Schema));
        Assert.Equal(UserCopySkipReason.NotAllowed,
            UserCopyPolicy.Judge(Schema.FindAttribute("dNSHostName")! with { IsCopiedOnDuplicate = true }, Allowed, Schema));
        var binary = new AttributeDefinition { LdapName = "contosoBlob", Syntax = AttributeSyntax.OctetString, IsCopiedOnDuplicate = true };
        var allowed = new HashSet<string>(Allowed, StringComparer.OrdinalIgnoreCase) { "contosoBlob" };
        Assert.Equal(UserCopySkipReason.Binary, UserCopyPolicy.Judge(binary, allowed, Schema));
    }

    [Fact]
    public void PrivilegedGroups_StartUnchecked()
    {
        Assert.True(UserCopyPolicy.IsGroupSelectedByDefault(isPrivileged: false));
        Assert.False(UserCopyPolicy.IsGroupSelectedByDefault(isPrivileged: true));
    }

    [Theory]
    [InlineData("anna.nowak@firma.pl", null, "firma.pl", null)]
    [InlineData("anna.nowak@FIRMA.PL", "contoso.com", "firma.pl", null)]
    [InlineData("anna.nowak@obce.example", "contoso.com", "contoso.com", null)]
    [InlineData("anna.nowak@obce.example", "CONTOSO.com", "contoso.com", null)]
    [InlineData("anna.nowak@obce.example", " literowka.example ", "contoso.test", "literowka.example")]
    [InlineData("anna.nowak@obce.example", null, "contoso.test", null)]
    [InlineData(null, "  ", "contoso.test", null)]
    public void UpnSuffix_TheTemplatesWhenOfTheForest_ElseTheProfiles_ElseTheDomain(
        string? templateUpn, string? profile, string expected, string? missing)
    {
        Assert.Equal(expected, UserCopyPolicy.UpnSuffixFor(templateUpn, ["firma.pl", "contoso.test", "contoso.com"], profile, "contoso.test", out var dropped));
        Assert.Equal(missing, dropped);
    }

    [Fact]
    public void Flags_AddOnlyTheCopiedBits_AndExcludeMustChange()
    {
        var flags = new UserCopyFlags(Disabled: true, PasswordNeverExpires: true, NotDelegated: true);

        Assert.Equal(UserAccountControl.DontExpirePassword | UserAccountControl.NotDelegated, flags.AddedAccountControl);
        Assert.True(flags.ExcludesMustChange);
        Assert.True(new UserCopyFlags(CannotChangePassword: true).ExcludesMustChange);
        Assert.False(new UserCopyFlags(SmartCardRequired: true).ExcludesMustChange);
        Assert.Equal(UserAccountControl.None, UserCopyPolicy.RefusedFlags & flags.AddedAccountControl);
    }
}
