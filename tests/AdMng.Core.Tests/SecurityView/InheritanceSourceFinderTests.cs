using System.Buffers.Binary;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.SecurityView;
using AdMng.Testing;
using AclGuids = AdMng.Testing.FakeDirectoryBuilder.AclGuids;

namespace AdMng.Core.Tests.SecurityView;

/// <summary>
/// The walk up (docs/dev/p5-security-view.md section 3). The fake directory computes no inheritance, so each test writes the
/// entries of the object and of its ancestors as a domain controller would have stored them. The chain is
/// domain → OU=Firma → OU=Pracownicy → OU=IT → the user.
/// </summary>
public class InheritanceSourceFinderTests
{
    private const string Trustee = "S-1-5-21-3623811015-3361044348-30300820-1201";
    private const string Other = "S-1-5-21-3623811015-3361044348-30300820-1202";
    private const string CreatorOwner = "S-1-3-0";

    private const byte Ci = 0x02;
    private const byte Np = 0x04;
    private const byte Io = 0x08;
    private const byte Id = 0x10;

    private const int FullControl = 0xF01FF;
    private const int GenericAll = 0x10000000;

    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;

    public InheritanceSourceFinderTests()
    {
        _company = _builder.AddSampleCompany();
        _builder.AddAclDefinitions();
        foreach (var dn in new[] { _builder.DomainDn, _company.CompanyOu, _company.EmployeesOu, _company.ItOu, _company.JanKowalski })
        {
            Set(dn);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private static FakeAce Allow(string sid, int mask = 0x20, byte flags = Ci, Guid? objectType = null, Guid? inheritedType = null) =>
        new(objectType is null && inheritedType is null ? FakeAce.AccessAllowed : FakeAce.AccessAllowedObject, flags, mask, sid, objectType, inheritedType);

    private static FakeAce Deny(string sid, int mask = 0x20, byte flags = Ci) => new(FakeAce.AccessDenied, flags, mask, sid);

    private void Set(string dn, params FakeAce[] aces) => _builder.SetSecurityDescriptor(dn, $"{_builder.DomainSid}-512", aces);

    private void Protect(string dn)
    {
        var descriptor = Session.Snapshot(dn)!.GetBytes(Attr.NtSecurityDescriptor)!;
        var control = BinaryPrimitives.ReadUInt16LittleEndian(descriptor.AsSpan(2));
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(2), (ushort)(control | 0x1000));
        Session.SetValues(dn, Attr.NtSecurityDescriptor, descriptor);
    }

    /// <summary>The DN of each inherited entry's source, by position (null: not determined).</summary>
    private async Task<IReadOnlyList<string?>> SourcesAsync(string? dn = null)
    {
        var reading = await new SecurityViewReader(Session).ReadAsync(dn ?? _company.JanKowalski, Ct);
        var sources = await new InheritanceSourceFinder(Session).FindAsync(reading, Ct);
        Assert.All(sources.Keys, position => Assert.True(reading.Entries[position].IsInherited));
        return [.. reading.Entries.Select(e => sources.TryGetValue(e.Position, out var source) ? source.DistinguishedName : null)];
    }

    [Fact]
    public async Task TheParent_AndAGrandparent_AreFound()
    {
        Set(_company.ItOu, Allow(Trustee));
        Set(_company.EmployeesOu, Allow(Other));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id), Allow(Other, flags: Ci | Id), Allow(Trustee, mask: 0x10, flags: Ci | Id));

        var reading = await new SecurityViewReader(Session).ReadAsync(_company.JanKowalski, Ct);
        var sources = await new InheritanceSourceFinder(Session).FindAsync(reading, Ct);

        Assert.Equal((_company.ItOu, "IT"), (sources[0].DistinguishedName, sources[0].Name));
        Assert.Equal(_company.EmployeesOu, sources[1].DistinguishedName);
        Assert.False(sources.ContainsKey(2)); // no ancestor grants that
        Assert.Equal("InheritanceSource", sources[0].ToString());
    }

    [Fact]
    public async Task TheNearestAncestor_Wins()
    {
        Set(_company.ItOu, Allow(Trustee));
        Set(_company.EmployeesOu, Allow(Trustee));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id));

        Assert.Equal([_company.ItOu], await SourcesAsync());
    }

    [Fact]
    public async Task IdenticalEntries_TakeOneMatchEach()
    {
        Set(_company.ItOu, Allow(Trustee));
        Set(_company.CompanyOu, Allow(Trustee));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id), Allow(Trustee, flags: Ci | Id), Allow(Trustee, flags: Ci | Id));

        Assert.Equal([_company.ItOu, _company.CompanyOu, null], await SourcesAsync());
    }

    [Fact]
    public async Task OnlyExplicitInheritableEntries_Count()
    {
        Set(_company.ItOu, Allow(Trustee, flags: 0), Allow(Other, flags: Ci | Id), Deny(Trustee));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id), Allow(Other, flags: Ci | Id));

        Assert.Equal([null, null], await SourcesAsync());
    }

    [Fact]
    public async Task TypeAndObjectTypes_HaveToMatch()
    {
        Set(_company.ItOu, Allow(Trustee, objectType: AclGuids.SelfMembership, inheritedType: AclGuids.Group));
        Set(_company.JanKowalski,
            Allow(Trustee, flags: Ci | Io | Id, objectType: AclGuids.SelfMembership, inheritedType: AclGuids.Group),
            Allow(Trustee, flags: Ci | Io | Id, objectType: AclGuids.SelfMembership),
            Allow(Trustee, flags: Ci | Io | Id, inheritedType: AclGuids.Group));

        Assert.Equal([_company.ItOu, null, null], await SourcesAsync());
    }

    [Fact]
    public async Task GenericRights_MatchTheirSpecificOnes()
    {
        // As Active Directory stores it: the child gets an effective entry with the specific rights and the inherit-only one.
        Set(_company.ItOu, Allow(Trustee, mask: GenericAll));
        Set(_company.JanKowalski, Allow(Trustee, mask: FullControl, flags: Id), Allow(Trustee, mask: GenericAll, flags: Ci | Io | Id));

        Assert.Equal([_company.ItOu, _company.ItOu], await SourcesAsync());
    }

    [Fact]
    public async Task CreatorOwnerReplacedByTheCreator_HasNoSource()
    {
        Set(_company.ItOu, Allow(CreatorOwner, mask: GenericAll, flags: Ci | Io));
        Set(_company.JanKowalski, Allow(Trustee, mask: FullControl, flags: Id), Allow(CreatorOwner, mask: GenericAll, flags: Ci | Io | Id));

        Assert.Equal([null, _company.ItOu], await SourcesAsync());
    }

    [Fact]
    public async Task TheCreatorsCopy_IsNotToldToComeFromAHigherGrantOfTheSameRights()
    {
        // The first entry is the creator's copy of the parent's CREATOR OWNER entry; the grandparent grants the creator the
        // same rights, and its own copy passes on.
        Set(_company.ItOu, Allow(CreatorOwner, mask: GenericAll, flags: Ci | Io));
        Set(_company.EmployeesOu, Allow(Trustee, mask: FullControl));
        Set(_company.JanKowalski,
            Allow(Trustee, mask: FullControl, flags: Id),
            Allow(CreatorOwner, mask: GenericAll, flags: Ci | Io | Id),
            Allow(Trustee, mask: FullControl, flags: Ci | Id));

        Assert.Equal([null, _company.ItOu, _company.EmployeesOu], await SourcesAsync());
    }

    [Fact]
    public async Task ACopyThatDoesNotPassOn_IsMatchedOnlyAsTheEffectiveHalfOfASplit()
    {
        // Generic rights without their inherit-only copy are no split: the entry may be anybody's.
        Set(_company.ItOu, Allow(Trustee, mask: GenericAll), Allow(Other));
        Set(_company.JanKowalski, Allow(Trustee, mask: FullControl, flags: Id), Allow(Other, flags: Id));

        Assert.Equal([null, null], await SourcesAsync());
    }

    [Fact]
    public async Task NoPropagate_ReachesOnlyTheChildren()
    {
        Set(_company.ItOu, Allow(Trustee, flags: Ci | Np));
        Set(_company.EmployeesOu, Allow(Other, flags: Ci | Np));
        Set(_company.JanKowalski,
            Allow(Trustee, flags: Id), // the parent's: the copy no longer passes on
            Allow(Other, flags: Id), // from the grandparent: NO_PROPAGATE does not get there
            Allow(Trustee, flags: Ci | Id)); // a copy that still passes on is not of a NO_PROPAGATE entry

        Assert.Equal([_company.ItOu, null, null], await SourcesAsync());
    }

    [Fact]
    public async Task TheWalk_EndsAtAProtectedDacl()
    {
        Set(_company.ItOu, Allow(Other));
        Set(_company.EmployeesOu, Allow(Trustee));
        Protect(_company.ItOu);
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id), Allow(Other, flags: Ci | Id));

        Assert.Equal([null, _company.ItOu], await SourcesAsync()); // the protected object's own entries still come down
    }

    [Fact]
    public async Task TheWalk_EndsAfterANamingContextHead()
    {
        Session.SetValues(_company.EmployeesOu, "instanceType", "5");
        Set(_company.CompanyOu, Allow(Trustee));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id));

        Assert.Equal([null], await SourcesAsync());
    }

    [Fact]
    public async Task TheDomainHead_IsAnAncestor()
    {
        Set(_builder.DomainDn, Allow(Trustee));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id));
        Session.ClearOperations();

        Assert.Equal([_builder.DomainDn], await SourcesAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAncestorThatCannotBeRead_EndsTheWalk(bool denied)
    {
        Set(_company.EmployeesOu, Allow(Trustee));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id));
        if (denied)
        {
            Session.FailNext(FakeOperationKind.Search, _company.ItOu, DirectoryErrorKind.AccessDenied, 10);
        }
        else
        {
            Session.SetValues(_company.ItOu, Attr.NtSecurityDescriptor);
        }

        var reading = await ReadWithoutOptionsAsync();
        var sources = await new InheritanceSourceFinder(Session).FindAsync(reading, Ct);

        Assert.Empty(sources);
    }

    [Fact]
    public async Task ConditionalEntries_HaveNoSource()
    {
        Set(_company.ItOu, new FakeAce(0x09, Ci, 0x20, Trustee));
        Set(_company.JanKowalski, new FakeAce(0x09, Ci | Id, 0x20, Trustee));

        Assert.Equal([null], await SourcesAsync());
    }

    [Fact]
    public async Task AProtectedObject_AndAnObjectWithoutInheritedEntries_ReadNoAncestor()
    {
        Set(_company.JanKowalski, Allow(Trustee));
        var reading = await new SecurityViewReader(Session).ReadAsync(_company.JanKowalski, Ct);
        Session.ClearOperations();
        Assert.Empty(await new InheritanceSourceFinder(Session).FindAsync(reading, Ct));
        Assert.Empty(Session.Operations);

        Set(_company.ItOu, Allow(Trustee));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id));
        Protect(_company.JanKowalski);
        reading = await new SecurityViewReader(Session).ReadAsync(_company.JanKowalski, Ct);
        Session.ClearOperations();
        Assert.Empty(await new InheritanceSourceFinder(Session).FindAsync(reading, Ct));
        Assert.Empty(Session.Operations);
    }

    [Fact]
    public async Task TheAncestors_AreReadForTheDaclOnly_AndOnlyAsFarAsNeeded()
    {
        Set(_company.ItOu, Allow(Trustee));
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id));
        var reading = await new SecurityViewReader(Session).ReadAsync(_company.JanKowalski, Ct);
        Session.ClearOperations();

        await new InheritanceSourceFinder(Session).FindAsync(reading, Ct);

        var search = Assert.Single(Session.Operations).Search!;
        Assert.Equal(
            (_company.ItOu, SearchScope.Base, SecurityDescriptorRights.Dacl),
            (search.BaseDn, search.Scope, search.SecurityDescriptorParts));
        Assert.Empty(Session.Writes);
    }

    [Fact]
    public async Task Cancelled_Throws()
    {
        Set(_company.JanKowalski, Allow(Trustee, flags: Ci | Id));
        var reading = await new SecurityViewReader(Session).ReadAsync(_company.JanKowalski, Ct);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new InheritanceSourceFinder(Session).FindAsync(reading, cancelled.Token));
    }

    /// <summary>The permission options read the parent themselves; a failure injected for it must hit the walk.</summary>
    private Task<SecurityViewReading> ReadWithoutOptionsAsync()
    {
        var descriptor = Session.Snapshot(_company.JanKowalski)!.GetBytes(Attr.NtSecurityDescriptor)!;
        Assert.True(AdMng.Core.Security.SecurityDescriptorSummary.TryParse(descriptor, out var summary));
        return Task.FromResult(new SecurityViewReading
        {
            Status = SecurityViewStatus.Read,
            DistinguishedName = _company.JanKowalski,
            Name = DistinguishedName.Parse(_company.JanKowalski).Name,
            Entries = [.. summary!.Aces.Select((ace, position) => new PermissionEntry { Position = position, Ace = ace, Scope = PermissionScope.Of(ace) })],
        });
    }
}
