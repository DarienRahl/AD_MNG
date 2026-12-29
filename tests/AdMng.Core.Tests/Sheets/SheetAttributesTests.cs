using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Sheets;
using AdMng.Testing;

namespace AdMng.Core.Tests.Sheets;

/// <summary>The column rules of the spreadsheet editor (docs/dev/p3-sheet-editor.md 3).</summary>
public class SheetAttributesTests
{
    private static readonly ISchemaCatalog Schema = FakeSchema.Create(cardAttributes: true, helpdesk: true);

    private static readonly string[] UserClasses = ["top", "person", "organizationalPerson", "user"];
    private static readonly string[] GroupClasses = ["top", "group"];
    private static readonly string[] ContactClasses = ["top", "person", "organizationalPerson", "contact"];
    private static readonly string[] ComputerClasses = ["top", "person", "organizationalPerson", "user", "computer"];

    [Theory]
    [InlineData("displayName")]
    [InlineData("DISPLAYNAME")]
    [InlineData("title")]
    [InlineData("description")]
    [InlineData("mail")]
    [InlineData("sAMAccountName")]
    [InlineData("userPrincipalName")]
    [InlineData("msExchHideFromAddressLists")]
    [InlineData(FakeSchema.CsnText)]
    [InlineData(FakeSchema.CsnCaseExact)]
    [InlineData(FakeSchema.CsnIa5)]
    [InlineData(FakeSchema.CsnDigits)]
    public void AStringOrBooleanAttribute_IsAColumn(string attribute) => Assert.True(SheetAttributes.IsColumn(attribute, Schema));

    [Theory]
    // The names the sheet never edits.
    [InlineData("cn")]
    [InlineData("CN")]
    [InlineData("name")]
    [InlineData("ou")]
    [InlineData("dc")]
    [InlineData("distinguishedName")]
    [InlineData("objectClass")]
    [InlineData("dNSHostName")]
    [InlineData("c")]
    [InlineData("co")]
    [InlineData("legacyExchangeDN")]
    // System-only, constructed and back links.
    [InlineData("objectGUID")]
    [InlineData("whenCreated")]
    [InlineData("canonicalName")]
    [InlineData("memberOf")]
    [InlineData(FakeSchema.CsnReadOnly)]
    // Syntaxes left for later.
    [InlineData("manager")]
    [InlineData("userAccountControl")]
    [InlineData("accountExpires")]
    [InlineData("thumbnailPhoto")]
    // Multi-valued.
    [InlineData("member")]
    [InlineData("otherTelephone")]
    [InlineData("proxyAddresses")]
    [InlineData(FakeSchema.CsnPrintable)]
    // Secrets and confidential values.
    [InlineData("unicodePwd")]
    [InlineData("ms-Mcs-AdmPwd")]
    [InlineData("msLAPS-Password")]
    [InlineData("msFVE-RecoveryPassword")]
    [InlineData(FakeSchema.CsnSecret)]
    // No attribute of the schema, or no plain name.
    [InlineData("nothingOfTheSchema")]
    [InlineData("description;binary")]
    [InlineData("*")]
    [InlineData("1.2.840.113556.1.2.13")]
    [InlineData("")]
    public void OtherAttributes_AreNoColumns(string attribute) => Assert.False(SheetAttributes.IsColumn(attribute, Schema));

    [Fact]
    public void WithoutASchema_NothingIsAColumn() => Assert.False(SheetAttributes.IsColumn("displayName", SchemaCatalog.Empty));

    [Fact]
    public void Limits() => Assert.Equal((5000, 20, 50), (SheetAttributes.MaxRows, SheetAttributes.MaxColumns, SheetReader.BatchSize));

    [Fact]
    public void RowKinds_AreTheAccountsGroupsAndContacts()
    {
        ObjectKind[] rows =
        [
            ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Computer, ObjectKind.ManagedServiceAccount,
            ObjectKind.GroupManagedServiceAccount, ObjectKind.Group, ObjectKind.Contact,
        ];
        Assert.All(rows, kind => Assert.True(SheetAttributes.IsRowKind(kind)));
        Assert.All(Enum.GetValues<ObjectKind>().Except(rows), kind => Assert.False(SheetAttributes.IsRowKind(kind)));
    }

    [Fact]
    public void Offered_AreTheColumnAttributesOfTheClasses_Once_Sorted()
    {
        var users = SheetAttributes.Offered([UserClasses, UserClasses], Schema);
        var groups = SheetAttributes.Offered([GroupClasses], Schema);
        var both = SheetAttributes.Offered([UserClasses, GroupClasses], Schema);

        Assert.Contains("title", users);
        Assert.Contains("sAMAccountName", users);
        Assert.DoesNotContain("title", groups);
        Assert.DoesNotContain("member", groups);
        Assert.Contains("title", both);
        Assert.Equal(users.Order(StringComparer.OrdinalIgnoreCase), users);
        Assert.Equal(users.Count, users.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(users, name => Assert.True(SheetAttributes.IsColumn(name, Schema)));
    }

    [Fact]
    public void DefaultColumns_AreTheDefaultsTheClassesOffer_InTheirOrder()
    {
        Assert.Equal(SheetAttributes.Defaults, SheetAttributes.DefaultColumns([UserClasses], Schema));
        Assert.Equal(["displayName", "telephoneNumber", "description"], SheetAttributes.DefaultColumns([GroupClasses], Schema));
        Assert.Equal(SheetAttributes.Defaults, SheetAttributes.DefaultColumns([GroupClasses, ContactClasses], Schema));
    }

    [Fact]
    public void TheFirstRead_AsksForTheDefaultsTheSchemaAllows()
    {
        Assert.Equal(SheetAttributes.Defaults, SheetAttributes.DefaultReadAttributes(Schema));
        Assert.Empty(SheetAttributes.DefaultReadAttributes(SchemaCatalog.Empty));
    }

    [Fact]
    public void ReadOnlyReason_NamesWhyACellCannotBeEdited()
    {
        var user = SheetAttributes.AllowedBySchema(UserClasses, Schema);
        var computer = SheetAttributes.AllowedBySchema(ComputerClasses, Schema);
        var group = SheetAttributes.AllowedBySchema(GroupClasses, Schema);

        Assert.Equal(SheetReadOnlyReason.None, SheetAttributes.ReadOnlyReason(ObjectKind.User, user, "Title", []));
        Assert.Equal(SheetReadOnlyReason.NotAllowed, SheetAttributes.ReadOnlyReason(ObjectKind.Group, group, "title", []));
        Assert.Equal(SheetReadOnlyReason.MultipleValues,
            SheetAttributes.ReadOnlyReason(ObjectKind.Group, group, Attr.Description, ["a", "b"]));
        Assert.Equal(SheetReadOnlyReason.ComputerLogon,
            SheetAttributes.ReadOnlyReason(ObjectKind.Computer, computer, Attr.SamAccountName, ["WAW-PC001$"]));
        Assert.Equal(SheetReadOnlyReason.None,
            SheetAttributes.ReadOnlyReason(ObjectKind.User, user, Attr.SamAccountName, ["jan.kowalski"]));

        // A schema that knows nothing of the classes restricts nothing: the domain controller decides.
        Assert.Equal(SheetReadOnlyReason.None,
            SheetAttributes.ReadOnlyReason(ObjectKind.User, new HashSet<string>(), "title", []));
    }
}
