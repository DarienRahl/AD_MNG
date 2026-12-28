using AdMng.Core.DnsZones.Review;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.DnsZones.Review;

public class DnsAclEvaluatorTests
{
    private const string User = "S-1-5-21-1-2-3-1105";
    private const byte Allow = FakeAce.AccessAllowed;
    private const byte AllowObject = FakeAce.AccessAllowedObject;
    private const byte Inherit = SecurityDescriptorAce.ContainerInheritFlag;
    private const byte InheritOnly = SecurityDescriptorAce.InheritOnlyFlag;
    private const byte Inherited = SecurityDescriptorAce.InheritedFlag;

    private static readonly Guid DnsNodeClass = new("e0fa1e8c-9b45-11d0-afdd-00c04fd930c9");
    private static readonly Guid DnsZoneClass = new("e0fa1e8b-9b45-11d0-afdd-00c04fd930c9");
    private static readonly Guid DnsRecord = new("e0fa1e69-9b45-11d0-afdd-00c04fd930c9");
    private static readonly Guid DnsProperty = new("675a15fe-3b70-11d2-90cc-00c04fd91ab1");
    private static readonly Guid Tombstoned = new("d5eb2eb7-be4e-463b-a214-634a44d7392e");
    private static readonly Guid UnknownGuid = new("11111111-2222-3333-4444-555555555555");

    private static AclObjectTypes Types() => new(new FakeDirectoryBuilder().Session.Schema, null);

    private static SecurityDescriptorAce Ace(byte type, byte flags, int mask, Guid? objectType = null, Guid? inherited = null, string sid = User) =>
        new() { Type = type, Flags = flags, Mask = mask, Sid = sid, ObjectType = objectType, InheritedObjectType = inherited };

    private static (DnsRight Zone, DnsRight Records) Zone(params SecurityDescriptorAce[] aces) =>
        DnsAclEvaluator.EvaluateZone(aces, Types()) is [var grant] ? (grant.OnZone, grant.OnRecords) : (DnsRight.None, DnsRight.None);

    private static DnsRight Record(params SecurityDescriptorAce[] aces) =>
        DnsAclEvaluator.EvaluateRecord(aces, Types()) is [var grant] ? grant.Rights : DnsRight.None;

    [Theory]
    [InlineData(DirectoryAccessMask.FullControl, DnsRight.FullControl)]
    [InlineData(DirectoryAccessMask.GenericAll, DnsRight.FullControl)]
    [InlineData(DirectoryAccessMask.WriteDacl, DnsRight.WriteDacl)]
    [InlineData(DirectoryAccessMask.WriteOwner, DnsRight.WriteOwner)]
    [InlineData(DirectoryAccessMask.WriteProperty, DnsRight.WriteProperties)]
    [InlineData(DirectoryAccessMask.GenericWrite, DnsRight.WriteProperties)]
    [InlineData(DirectoryAccessMask.Delete, DnsRight.Delete)]
    [InlineData(DirectoryAccessMask.DeleteTree, DnsRight.Delete)]
    [InlineData(DirectoryAccessMask.DeleteChild, DnsRight.Delete)]
    [InlineData(DirectoryAccessMask.CreateChild, DnsRight.CreateRecords)]
    [InlineData(DirectoryAccessMask.MappedRead, DnsRight.None)]
    [InlineData(DirectoryAccessMask.GenericRead, DnsRight.None)]
    [InlineData(DirectoryAccessMask.ControlAccess, DnsRight.None)]
    [InlineData(DirectoryAccessMask.Self, DnsRight.None)]
    [InlineData(DirectoryAccessMask.CreateChild | DirectoryAccessMask.WriteProperty, DnsRight.CreateRecords | DnsRight.WriteProperties)]
    public void AMaskOnAZone_GivesItsRights(int mask, DnsRight expected) => Assert.Equal(expected, Zone(Ace(Allow, 0, mask)).Zone);

    [Fact]
    public void ARecordsEffectiveRights_IncludeInheritedEntries_NotInheritOnlyDenyOrPlaceholders()
    {
        var write = DirectoryAccessMask.WriteProperty;
        SecurityDescriptorAce[] aces =
        [
            Ace(Allow, Inherit | Inherited, write),
            Ace(Allow, Inherit | InheritOnly, DirectoryAccessMask.WriteDacl),
            Ace(FakeAce.AccessDenied, 0, DirectoryAccessMask.Delete),
            Ace(Allow, 0, write, sid: "S-1-3-0"),
        ];

        Assert.Equal(DnsRight.None, Record(aces));
        var grant = Assert.Single(DnsAclEvaluator.EvaluateRecordEffective(aces, Types()));
        Assert.Equal((User, DnsRight.WriteProperties), (grant.Sid, grant.Rights));
    }

    [Fact]
    public void AnAceWithoutInheritance_AppliesToTheZoneOnly_AnInheritableOneToTheRecordsToo()
    {
        Assert.Equal((DnsRight.WriteProperties, DnsRight.None), Zone(Ace(Allow, 0, DirectoryAccessMask.WriteProperty)));
        Assert.Equal((DnsRight.WriteProperties, DnsRight.WriteProperties), Zone(Ace(Allow, Inherit, DirectoryAccessMask.WriteProperty)));
        Assert.Equal((DnsRight.None, DnsRight.WriteProperties), Zone(Ace(Allow, Inherit | InheritOnly, DirectoryAccessMask.WriteProperty)));

        // An inherited entry of the zone counts too; and records are not created under a record.
        Assert.Equal((DnsRight.CreateRecords, DnsRight.None), Zone(Ace(Allow, Inherit | Inherited, DirectoryAccessMask.CreateChild)));
    }

    [Fact]
    public void TheInheritedObjectType_DecidesWhetherAnAceReachesRecords()
    {
        var mask = DirectoryAccessMask.WriteProperty;
        Assert.Equal(DnsRight.WriteProperties, Zone(Ace(AllowObject, Inherit | InheritOnly, mask, inherited: DnsNodeClass)).Records);
        Assert.Equal(DnsRight.WriteProperties, Zone(Ace(AllowObject, Inherit | InheritOnly, mask, inherited: UnknownGuid)).Records);
        Assert.Equal((DnsRight.None, DnsRight.None), Zone(Ace(AllowObject, Inherit | InheritOnly, mask, inherited: DnsZoneClass)));

        // The entry itself still applies to the zone when it is not inherit-only.
        Assert.Equal((DnsRight.WriteProperties, DnsRight.None), Zone(Ace(AllowObject, Inherit, mask, inherited: DnsZoneClass)));
    }

    [Fact]
    public void ObjectTypes_NarrowPropertyAndChildRights()
    {
        var write = DirectoryAccessMask.WriteProperty;
        foreach (var attribute in new[] { DnsRecord, DnsProperty, Tombstoned, UnknownGuid })
        {
            Assert.Equal(DnsRight.WriteProperties, Zone(Ace(AllowObject, 0, write, attribute)).Zone);
        }

        var description = new FakeDirectoryBuilder().Session.Schema.FindAttribute("description")!.SchemaIdGuid;
        Assert.Equal((DnsRight.None, DnsRight.None), Zone(Ace(AllowObject, 0, write, description)));

        var create = DirectoryAccessMask.CreateChild;
        Assert.Equal(DnsRight.CreateRecords, Zone(Ace(AllowObject, 0, create, DnsNodeClass)).Zone);
        Assert.Equal((DnsRight.None, DnsRight.None), Zone(Ace(AllowObject, 0, create, DnsZoneClass)));

        // The standard rights count whatever the object type.
        Assert.Equal(DnsRight.WriteDacl, Zone(Ace(AllowObject, 0, DirectoryAccessMask.WriteDacl, description)).Zone);

        // Full control for one object type is not full control of the object.
        Assert.NotEqual(DnsRight.FullControl, Zone(Ace(AllowObject, 0, DirectoryAccessMask.FullControl, description)).Zone);
    }

    [Fact]
    public void DenyAces_AndPlaceholders_AreLeftOut()
    {
        Assert.Empty(DnsAclEvaluator.EvaluateZone([Ace(FakeAce.AccessDenied, 0, DirectoryAccessMask.FullControl)], Types()));
        foreach (var sid in new[] { "S-1-3-0", "S-1-3-4", "S-1-5-10" })
        {
            Assert.Empty(DnsAclEvaluator.EvaluateZone([Ace(Allow, Inherit, DirectoryAccessMask.FullControl, sid: sid)], Types()));
            Assert.Empty(DnsAclEvaluator.EvaluateRecord([Ace(Allow, 0, DirectoryAccessMask.FullControl, sid: sid)], Types()));
        }
    }

    [Fact]
    public void Rights_OfSeveralAcesAreJoined_AndFullControlStandsAlone()
    {
        var grant = Assert.Single(DnsAclEvaluator.EvaluateZone(
            [
                Ace(Allow, 0, DirectoryAccessMask.CreateChild),
                Ace(Allow, Inherit, DirectoryAccessMask.WriteProperty),
                Ace(Allow, Inherit | InheritOnly, DirectoryAccessMask.FullControl),
            ],
            Types()));

        Assert.Equal(DnsRight.CreateRecords | DnsRight.WriteProperties, grant.OnZone);
        Assert.Equal(DnsRight.FullControl, grant.OnRecords);
        Assert.Equal(DnsRight.FullControl, grant.All);
        Assert.Equal([DnsRight.FullControl], DnsAclEvaluator.Split(grant.All));
        Assert.Equal([DnsRight.WriteProperties, DnsRight.CreateRecords], DnsAclEvaluator.Split(grant.OnZone));
        Assert.DoesNotContain(User, grant.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void OnARecord_OnlyItsOwnEntriesCount()
    {
        Assert.Equal(DnsRight.WriteProperties, Record(Ace(Allow, 0, DirectoryAccessMask.WriteProperty)));
        Assert.Equal(DnsRight.None, Record(Ace(Allow, Inherit | Inherited, DirectoryAccessMask.FullControl)));
        Assert.Equal(DnsRight.None, Record(Ace(Allow, Inherit | InheritOnly, DirectoryAccessMask.FullControl)));
        Assert.Equal(DnsRight.None, Record(Ace(Allow, 0, DirectoryAccessMask.CreateChild | DirectoryAccessMask.DeleteChild)));
        Assert.Equal(DnsRight.Delete, Record(Ace(Allow, 0, DirectoryAccessMask.Delete)));
        Assert.Equal(DnsRight.FullControl, Record(Ace(Allow, 0, DirectoryAccessMask.FullControl)));
    }
}
