using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Directory.IntegrationTests.Infrastructure;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// The Security view (docs/dev/p5-security-view.md) against the Samba lab: a real descriptor with an entry set on the
/// object and one inherited from its OU, the names of the principals and the source of the inherited entry. Everything
/// happens below an OU of the test in this run's OU; only that OU's and the object's DACL are written.
/// </summary>
public sealed class SecurityViewLabTests(LabFixture lab)
{
    /// <summary>The User-Account-Restrictions property set: userAccountControl belongs to it in the real schema.</summary>
    private static readonly Guid AccountRestrictions = ExtendedRights.UserAccountRestrictionsPropertySet;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IDirectorySession Admin => lab.Admin;

    [Fact]
    public async Task TheViewOfAnObject_ShowsItsEntries_NamesAndSources()
    {
        LabSettings.RequireLab();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Widok zabezpieczeń"));
        var group = await CreateGroupAsync(ou, TestNames.Unique("GG_Zabezpieczenia"));
        var groupSid = (await Admin.GetAsync(group, [Attr.ObjectSid], Ct))!.ObjectSid!;
        await AddEntriesAsync(ou, new AceSpec
        {
            Qualifier = AceQualifier.Allow,
            Flags = SecurityDescriptorAce.ContainerInheritFlag,
            Mask = DirectoryAccessMask.ReadProperty | DirectoryAccessMask.WriteProperty,
            TrusteeSid = groupSid,
        });
        var user = await lab.CreateUserAsync(ou, "Zażółć Obejrzany");
        var domainSid = (await Admin.GetAsync(Admin.Info.DefaultNamingContext, [Attr.ObjectSid], Ct))!.ObjectSid!;
        var domainUsers = $"{domainSid}-{WellKnownRids.DomainUsers}";
        await AddEntriesAsync(user,
            AceSpec.Allow(groupSid, DirectoryAccessMask.ReadProperty),
            AceSpec.Allow(domainUsers, DirectoryAccessMask.WriteProperty, AccountRestrictions));

        var reading = await new SecurityViewReader(Admin).ReadAsync(user, Ct);

        Assert.Equal(SecurityViewStatus.Read, reading.Status);
        Assert.Equal(ObjectKind.User, reading.Kind);
        Assert.NotNull(reading.OwnerSid);
        Assert.False(reading.IsProtected);
        Assert.Equal(domainSid, reading.DomainSid);
        Assert.Equal(PermissionOptionValue.Off, reading.Options!.ProtectFromDeletion);
        Assert.Contains(reading.Entries, e => !e.IsInherited && e.Sid == groupSid);
        var inherited = Assert.Single(reading.Entries, e => e.IsInherited && e.Sid == groupSid);
        Assert.Equal(PermissionScope.Of(SecurityDescriptorAce.ContainerInheritFlag, null), inherited.Scope);

        // The only marks are the broad entry of this test: the defaults of the class and of the domain stay quiet.
        var marked = reading.Entries.Where(e => e.Risk.Level != PermissionRiskLevel.None).ToList();
        var restrictions = Assert.Single(marked);
        Assert.Equal((domainUsers, PermissionRiskReason.SensitiveAttribute, Attr.UserAccountControl),
            (restrictions.Sid, restrictions.Risk.Reason, restrictions.Risk.Attribute));
        Assert.Equal(PermissionRisk.None, reading.OwnerRisk);
        Assert.False(string.IsNullOrWhiteSpace(reading.ObjectTypes!.DisplayName(AccountRestrictions)));

        var names = await new PrincipalNameResolver(Admin).ResolveAsync(reading.PrincipalSids, reading.DomainSid, Ct);
        Assert.False(names.DomainLookupFailed);
        Assert.Equal((DistinguishedName.Parse(group).Name, true), (names.Names[groupSid].Name, names.Names[groupSid].IsGroup));
        Assert.Contains(names.Names.Values, p => p.Sid == domainUsers);

        var sources = await new InheritanceSourceFinder(Admin).FindAsync(reading, Ct);
        Assert.True(DistinguishedName.AreEqual(ou, sources[inherited.Position].DistinguishedName));
    }

    /// <summary>
    /// What the DC writes for an entry with generic rights (two copies, both from the OU) and for <em>CREATOR OWNER</em>: the
    /// creator's copy gets no source, although an OU higher up grants the creator the same rights.
    /// </summary>
    [Fact]
    public async Task TheCopiesTheDcSplits_GetTheirSource_AndTheCreatorsCopyNone()
    {
        LabSettings.RequireLab();
        const string creatorOwner = "S-1-3-0";
        var top = await lab.CreateOuAsync(TestNames.Unique("Widok zabezpieczeń góra"));
        var ou = DistinguishedName.Parse(top).Child("OU", "Dół").ToString();
        await Admin.AddAsync(ou, new Dictionary<string, IReadOnlyList<object>> { [Attr.ObjectClass] = ["top", "organizationalUnit"] }, Ct);
        var group = await CreateGroupAsync(top, TestNames.Unique("GG_Pełne"));
        var groupSid = (await Admin.GetAsync(group, [Attr.ObjectSid], Ct))!.ObjectSid!;
        var domainSid = (await Admin.GetAsync(Admin.Info.DefaultNamingContext, [Attr.ObjectSid], Ct))!.ObjectSid!;
        var admins = $"{domainSid}-{WellKnownRids.DomainAdmins}"; // the owner of what a domain administrator creates
        await AddEntriesAsync(top, Inheritable(admins, DirectoryAccessMask.FullControl));
        await AddEntriesAsync(ou,
            Inheritable(groupSid, DirectoryAccessMask.GenericAll),
            Inheritable(creatorOwner, DirectoryAccessMask.GenericAll, SecurityDescriptorAce.InheritOnlyFlag));
        var user = await lab.CreateUserAsync(ou, "Łucja Twórczyni");

        var reading = await new SecurityViewReader(Admin).ReadAsync(user, Ct);
        var sources = await new InheritanceSourceFinder(Admin).FindAsync(reading, Ct);

        Assert.Equal(admins, reading.OwnerSid);
        var split = reading.Entries.Where(e => e.IsInherited && e.Sid == groupSid).ToList();
        Assert.Equal(2, split.Count);
        Assert.All(split, e => Assert.True(DistinguishedName.AreEqual(ou, sources[e.Position].DistinguishedName)));
        // The domain head has a CREATOR OWNER entry of its own (a validated write), so the one of the OU is picked by its mask.
        var template = Assert.Single(
            reading.Entries, e => e.IsInherited && e.Sid == creatorOwner && e.Mask == DirectoryAccessMask.GenericAll);
        Assert.True(DistinguishedName.AreEqual(ou, sources[template.Position].DistinguishedName));

        // Domain Admins: the creator's copy (it does not pass on) and the copy of the entry of the OU above.
        var ownCopies = reading.Entries.Where(e => e.IsInherited && e.Sid == admins && e.Rights == DirectoryAccessMask.FullControl).ToList();
        var creators = Assert.Single(ownCopies, e => !e.Ace.IsContainerInherit);
        Assert.False(sources.ContainsKey(creators.Position));
        var above = Assert.Single(ownCopies, e => e.Ace.IsContainerInherit);
        Assert.True(DistinguishedName.AreEqual(top, sources[above.Position].DistinguishedName));
    }

    private static AceSpec Inheritable(string sid, int mask, byte more = 0) => new()
    {
        Qualifier = AceQualifier.Allow,
        Flags = (byte)(SecurityDescriptorAce.ContainerInheritFlag | more),
        Mask = mask,
        TrusteeSid = sid,
    };

    private async Task<string> CreateGroupAsync(string ou, string name)
    {
        var dn = DistinguishedName.Parse(ou).Child("CN", name).ToString();
        await Admin.AddAsync(dn, new Dictionary<string, IReadOnlyList<object>>
        {
            [Attr.ObjectClass] = ["top", ObjectClasses.Group],
            [Attr.SamAccountName] = [TestNames.SamAccountName()],
        }, Ct);
        return dn;
    }

    private async Task AddEntriesAsync(string dn, params AceSpec[] entries)
    {
        var search = new DirectorySearch
        {
            BaseDn = dn,
            Scope = SearchScope.Base,
            Attributes = [Attr.NtSecurityDescriptor],
            SecurityDescriptorParts = SecurityDescriptorRights.Dacl,
        };
        byte[]? stored = null;
        await foreach (var found in Admin.SearchAsync(search, Ct))
        {
            stored = found.GetBytes(Attr.NtSecurityDescriptor);
        }

        var changed = DaclEditor.Apply(stored!, new AclChange(entries, []));
        await Admin.ModifyAsync(
            dn,
            [AttributeModification.Replace(Attr.NtSecurityDescriptor, changed.Descriptor)],
            new ModifyOptions { SecurityDescriptorFlags = SecurityDescriptorRights.Dacl },
            Ct);
    }
}
