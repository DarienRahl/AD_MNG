using AdMng.Core.ActiveDirectory;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Testing;
using AclGuids = AdMng.Testing.FakeDirectoryBuilder.AclGuids;

namespace AdMng.Core.Tests.SecurityView;

/// <summary>The pure rules: what an entry applies to and which entries are marked (docs/dev/p5-security-view.md section 3).</summary>
public class PermissionRulesTests
{
    private const string Everyone = "S-1-1-0";
    private const string DomainSid = FakeDirectorySession.DefaultDomainSid;

    private static readonly Guid SomeAttribute = new("11111111-2222-3333-4444-555555555555");

    private static readonly AclObjectTypes Types = new(null, null);

    private static SecurityDescriptorAce Ace(int mask, string sid = Everyone, Guid? objectType = null, byte flags = 0, bool deny = false) => new()
    {
        Type = (byte)((deny ? 1 : 0) + (objectType is null ? 0 : 5)),
        Flags = flags,
        Mask = mask,
        Sid = sid,
        ObjectType = objectType,
    };

    private static PermissionRisk High(PermissionRiskReason reason, string? attribute = null) => new(PermissionRiskLevel.High, reason, attribute);

    private static PermissionRisk Warning(PermissionRiskReason reason) => new(PermissionRiskLevel.Warning, reason);

    [Theory]
    [InlineData(0x00, true, PermissionDescendants.None)]
    [InlineData(0x02, true, PermissionDescendants.All)]
    [InlineData(0x0A, false, PermissionDescendants.All)]
    [InlineData(0x06, true, PermissionDescendants.Children)]
    [InlineData(0x0E, false, PermissionDescendants.Children)]
    [InlineData(0x08, false, PermissionDescendants.None)] // inherit only without container inherit: no object
    [InlineData(0x04, true, PermissionDescendants.None)] // no propagate alone means nothing
    [InlineData(0x13, true, PermissionDescendants.All)] // object inherit and inherited change nothing
    public void TheScope_FollowsTheFlags(byte flags, bool thisObject, PermissionDescendants descendants)
    {
        var scope = PermissionScope.Of(flags, null);

        Assert.Equal(new PermissionScope(thisObject, descendants, null), scope);
        Assert.Equal(!thisObject && descendants == PermissionDescendants.None, scope.AppliesToNothing);
    }

    [Theory]
    [InlineData(0x00, false)]
    [InlineData(0x08, false)]
    [InlineData(0x02, true)]
    [InlineData(0x0E, true)]
    public void TheClass_IsKeptOnlyForDescendants(byte flags, bool kept)
    {
        var scope = PermissionScope.Of(flags, AclGuids.User);

        Assert.Equal(kept ? AclGuids.User : null, scope.ClassType);
    }

    public static TheoryData<int, Guid?, PermissionRiskLevel, PermissionRiskReason, string?> Marks => new()
    {
        { 0xF01FF, null, PermissionRiskLevel.High, PermissionRiskReason.FullControl, null },
        { 0x10000000, null, PermissionRiskLevel.High, PermissionRiskReason.FullControl, null }, // generic all
        { 0x40000, null, PermissionRiskLevel.High, PermissionRiskReason.ChangePermissions, null },
        { 0x80000, null, PermissionRiskLevel.High, PermissionRiskReason.ChangeOwner, null },
        { 0x40000, SomeAttribute, PermissionRiskLevel.High, PermissionRiskReason.ChangePermissions, null },
        { 0x10000, null, PermissionRiskLevel.High, PermissionRiskReason.Delete, null },
        { 0x40, null, PermissionRiskLevel.High, PermissionRiskReason.DeleteSubtree, null },
        { 0x01, AclGuids.Computer, PermissionRiskLevel.High, PermissionRiskReason.CreateOrDeleteChildren, null },
        { 0x02, null, PermissionRiskLevel.High, PermissionRiskReason.CreateOrDeleteChildren, null },
        { 0x20, null, PermissionRiskLevel.High, PermissionRiskReason.WriteAllProperties, null },
        { 0x40000000, null, PermissionRiskLevel.High, PermissionRiskReason.WriteAllProperties, null }, // generic write
        { 0x100, null, PermissionRiskLevel.High, PermissionRiskReason.AllExtendedRights, null },
        { 0x100, AclGuids.ForceChangePassword, PermissionRiskLevel.High, PermissionRiskReason.ResetPassword, null },
        { 0x100, AclGuids.GetChanges, PermissionRiskLevel.High, PermissionRiskReason.Replication, null },
        { 0x100, AclGuids.GetChangesAll, PermissionRiskLevel.High, PermissionRiskReason.Replication, null },
        { 0x100, new Guid("89e95b76-444d-4c62-991a-0facbeda640c"), PermissionRiskLevel.High, PermissionRiskReason.Replication, null },
        { 0x100, AclGuids.ChangePassword, PermissionRiskLevel.None, PermissionRiskReason.None, null },
        { 0x100, AclGuids.ApplyGroupPolicy, PermissionRiskLevel.None, PermissionRiskReason.None, null },
        { 0x20, AclGuids.SelfMembership, PermissionRiskLevel.High, PermissionRiskReason.SensitiveAttribute, "member" },
        { 0x30, new Guid("bc0ac240-79a9-11d0-9020-00c04fc2d4cf"), PermissionRiskLevel.High, PermissionRiskReason.SensitiveAttribute, "member" },
        { 0x20, AclGuids.KeyCredentialLink, PermissionRiskLevel.High, PermissionRiskReason.SensitiveAttribute, "msDS-KeyCredentialLink" },
        { 0x20, new Guid("3f78c3e5-f79a-46bd-a0b8-9d18116ddc79"), PermissionRiskLevel.High, PermissionRiskReason.SensitiveAttribute, "msDS-AllowedToActOnBehalfOfOtherIdentity" },
        { 0x20, new Guid("00fbf30c-91fe-11d1-aebc-0000f80367c1"), PermissionRiskLevel.High, PermissionRiskReason.SensitiveAttribute, "altSecurityIdentities" },
        { 0x20, new Guid("f30e3bbe-9ff0-11d1-b603-0000f80367c1"), PermissionRiskLevel.High, PermissionRiskReason.SensitiveAttribute, "gPLink" },
        { 0x20, AclGuids.UserAccountRestrictions, PermissionRiskLevel.High, PermissionRiskReason.SensitiveAttribute, "msDS-AllowedToActOnBehalfOfOtherIdentity" },
        { 0x20, SomeAttribute, PermissionRiskLevel.Warning, PermissionRiskReason.WriteProperty, null },
        { 0x08, AclGuids.SelfMembership, PermissionRiskLevel.Warning, PermissionRiskReason.ValidatedWrite, null }, // add self only
        { 0x08, null, PermissionRiskLevel.Warning, PermissionRiskReason.ValidatedWrite, null },
        { 0x10, null, PermissionRiskLevel.None, PermissionRiskReason.None, null }, // read
        { 0x20094, null, PermissionRiskLevel.None, PermissionRiskReason.None, null }, // read all, list, read permissions
        { unchecked((int)0x80000000), null, PermissionRiskLevel.None, PermissionRiskReason.None, null }, // generic read
    };

    [Theory]
    [MemberData(nameof(Marks))]
    public void ABroadAllowEntry_IsMarkedByItsRights(int mask, Guid? objectType, PermissionRiskLevel level, PermissionRiskReason reason, string? attribute)
    {
        Assert.Equal(new PermissionRisk(level, reason, attribute), PermissionRiskRules.Evaluate(Ace(mask, objectType: objectType), Types));
    }

    [Theory]
    [InlineData("S-1-1-0", true)] // Everyone
    [InlineData("S-1-5-2", true)] // Network
    [InlineData("S-1-5-7", true)] // Anonymous
    [InlineData("S-1-5-11", true)] // Authenticated Users
    [InlineData("S-1-5-32-545", true)] // Users
    [InlineData("S-1-5-32-546", true)] // Guests
    [InlineData("S-1-5-32-554", true)] // Pre-Windows 2000 Compatible Access
    [InlineData(DomainSid + "-513", true)] // Domain Users
    [InlineData(DomainSid + "-514", true)] // Domain Guests
    [InlineData(DomainSid + "-515", true)] // Domain Computers
    [InlineData("S-1-5-21-1-2-3-513", true)] // of another domain
    [InlineData(DomainSid + "-512", false)] // Domain Admins
    [InlineData(DomainSid + "-1103", false)]
    [InlineData("S-1-5-32-544", false)] // Administrators
    [InlineData("S-1-5-32-548", false)] // Account Operators
    [InlineData("S-1-5-10", false)] // SELF
    [InlineData("S-1-5-18", false)] // SYSTEM
    [InlineData(null, false)]
    public void TheBroadPrincipals_AreKnown(string? sid, bool broad)
    {
        Assert.Equal(broad, PermissionRiskRules.IsBroadPrincipal(sid));
        Assert.Equal(broad ? High(PermissionRiskReason.BroadOwner) : PermissionRisk.None, PermissionRiskRules.Owner(sid));
    }

    [Fact]
    public void DenyEntries_OthersAndUnreachableOnes_AreNotMarked()
    {
        Assert.Equal(PermissionRisk.None, PermissionRiskRules.Evaluate(Ace(0xF01FF, deny: true), Types));
        Assert.Equal(PermissionRisk.None, PermissionRiskRules.Evaluate(Ace(0xF01FF, sid: "S-1-5-10"), Types));
        Assert.Equal(PermissionRisk.None, PermissionRiskRules.Evaluate(Ace(0xF01FF, sid: DomainSid + "-512"), Types));
        Assert.Equal(PermissionRisk.None, PermissionRiskRules.Evaluate(Ace(0xF01FF, flags: 0x08), Types)); // applies to no object
        Assert.Equal(High(PermissionRiskReason.FullControl), PermissionRiskRules.Evaluate(Ace(0xF01FF, flags: 0x0A), Types)); // descendants only
    }

    [Fact]
    public void ASensitiveAttributeInAPropertySetOfTheSchema_Counts()
    {
        var set = new Guid("5f202010-79a5-11d0-9020-00c04fc2d4cf");
        var schema = new SchemaCatalog([new AttributeDefinition { LdapName = "scriptPath", PropertySetGuid = set }], []);
        var types = new AclObjectTypes(schema, [(set, "User-Logon", 0x30)]);

        Assert.Equal(
            High(PermissionRiskReason.SensitiveAttribute, "scriptPath"),
            PermissionRiskRules.Evaluate(Ace(0x20, objectType: set), types));
        Assert.Equal(Warning(PermissionRiskReason.WriteProperty), PermissionRiskRules.Evaluate(Ace(0x20, objectType: set), Types));
    }

    [Fact]
    public void TheClassDefaults_StayQuiet()
    {
        foreach (var (name, sddl) in FakeDirectoryBuilder.DefaultSecurityDescriptors)
        {
            foreach (var ace in Sddl.ParseDacl(sddl, DomainSid))
            {
                Assert.True(PermissionRiskRules.Evaluate(ace, Types) == PermissionRisk.None, $"{name}: {ace.ToSummaryValue()}");
            }
        }
    }

    [Fact]
    public void TheDomainHeadEntriesOfARealDomain_StayQuiet()
    {
        // Entries of the domain head for Authenticated Users and Pre-Windows 2000: single extended rights and reads.
        const string sddl = "D:(OA;;CR;ccc2dc7d-a6ad-4a7a-8846-c04e3cc53501;;AU)(OA;;CR;280f369c-67c7-438e-ae98-1d46f3c6f541;;AU)"
            + "(OA;;CR;e2a36dc9-ae17-47c3-b58b-cd34c6f0dfe4;;AU)(OA;;CR;05c74c5e-4deb-43b4-bd9f-86664c2a7fd5;;AU)"
            + "(OA;;CR;ab721a53-1e2f-11d0-9819-00aa0040529b;;WD)(A;CI;LC;;;RU)(A;;RPRC;;;RU)(A;;RPLCLORC;;;AU)(A;;LCRPLORC;;;ED)";

        var aces = Sddl.ParseDacl(sddl, DomainSid);

        Assert.Equal(9, aces.Count);
        Assert.All(aces, ace => Assert.Equal(PermissionRisk.None, PermissionRiskRules.Evaluate(ace, Types)));
    }

    [Fact]
    public void ADnsZoneThatLetsEveryoneCreateRecords_IsMarked()
    {
        var ace = Sddl.ParseDacl("D:(A;CI;CC;;;AU)", DomainSid).Single();

        Assert.Equal(High(PermissionRiskReason.CreateOrDeleteChildren), PermissionRiskRules.Evaluate(ace, Types));
    }

    [Fact]
    public void TheSensitiveAttributes_AreTheOnesOfTheNote()
    {
        Assert.Equal(
            [
                Attr.Member, Attr.UserAccountControl, Attr.ServicePrincipalName, "msDS-KeyCredentialLink",
                Attr.AllowedToActOnBehalfOfOtherIdentity, "msDS-GroupMSAMembership", "altSecurityIdentities", Attr.GpLink, Attr.ScriptPath,
            ],
            PermissionRiskRules.SensitiveAttributes);
    }
}
