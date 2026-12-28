using System.Buffers.Binary;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Testing;
using AclGuids = AdMng.Testing.FakeDirectoryBuilder.AclGuids;

namespace AdMng.Core.Tests.SecurityView;

public class SecurityViewReaderTests
{
    private const ushort DaclPresent = 0x0004;
    private const ushort DaclProtected = 0x1000;

    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly PermissionOptionSample _sample;

    public SecurityViewReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _sample = _builder.AddPermissionOptionSample(_company);
        _builder.AddAclDefinitions();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private string Admins => $"{_builder.DomainSid}-{WellKnownRids.DomainAdmins}";

    private Task<SecurityViewReading> ReadAsync(string dn) => new SecurityViewReader(Session).ReadAsync(dn, Ct);

    private string Sid(string dn) => Session.GetValues(dn, Attr.ObjectSid).Single();

    private static FakeAce Deny(int mask, string sid = "S-1-1-0", byte flags = 0) => new(FakeAce.AccessDenied, flags, mask, sid);

    private static FakeAce DenyRight(string sid, Guid right) => new(FakeAce.AccessDeniedObject, 0, 0x100, sid, right);

    private void AddAces(string dn, params FakeAce[] extra)
    {
        var kind = ObjectKinds.FromObjectClasses(Session.GetValues(dn, Attr.ObjectClass).OfType<string>());
        _builder.SetSecurityDescriptor(dn, Admins, [.. extra, .. _builder.DefaultDacl(kind)]);
    }

    private void SetDescriptor(string dn, byte[] descriptor) => Session.SetValues(dn, Attr.NtSecurityDescriptor, descriptor);

    private static byte[] WithControl(byte[] descriptor, ushort set, ushort clear)
    {
        var copy = (byte[])descriptor.Clone();
        var control = BinaryPrimitives.ReadUInt16LittleEndian(copy.AsSpan(2));
        BinaryPrimitives.WriteUInt16LittleEndian(copy.AsSpan(2), (ushort)((control | set) & ~clear));
        return copy;
    }

    [Fact]
    public async Task ADefaultUser_IsReadWholeAndQuiet()
    {
        var reading = await ReadAsync(_company.JanKowalski);

        Assert.Equal(SecurityViewStatus.Read, reading.Status);
        Assert.Equal((_company.JanKowalski, "Jan Kowalski", ObjectKind.User), (reading.DistinguishedName, reading.Name, reading.Kind));
        Assert.Equal(Admins, reading.OwnerSid);
        Assert.Equal(PermissionRisk.None, reading.OwnerRisk);
        Assert.False(reading.IsProtected);
        Assert.Equal(_builder.DomainSid, reading.DomainSid);
        Assert.NotNull(reading.ObjectTypes);
        Assert.Equal("Change Password", reading.ObjectTypes.DisplayName(AclGuids.ChangePassword));
        Assert.Equal(PermissionOptionValue.Off, reading.Options!.ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.Off, reading.Options.CannotChangePassword);

        // Every entry, in DACL order, as stored.
        var expected = _builder.DefaultDacl(ObjectKind.User);
        Assert.Equal(expected.Count, reading.Entries.Count);
        Assert.Equal(Enumerable.Range(0, expected.Count), reading.Entries.Select(e => e.Position));
        Assert.Equal(
            expected.Select(a => (a.Type, a.Flags, a.Mask, a.Sid, a.ObjectType, a.InheritedObjectType)),
            reading.Entries.Select(e => (e.Ace.Type, e.Ace.Flags, e.Ace.Mask, e.Ace.Sid, e.Ace.ObjectType, e.Ace.InheritedObjectType)));
        Assert.All(reading.Entries, e => Assert.Equal(PermissionRisk.None, e.Risk));
        Assert.All(reading.Entries, e => Assert.Empty(e.Settings));
        Assert.All(reading.Entries, e => Assert.False(e.IsConditional));
        Assert.Contains(reading.Entries, e => e.IsInherited);
        Assert.Contains(reading.Entries, e => e.Qualifier == AceQualifier.Allow && e.Sid == Admins);
        Assert.Contains(Admins, reading.PrincipalSids);
        Assert.Equal(reading.PrincipalSids.Count, reading.PrincipalSids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task TheReadAsksForOwnerAndDaclOnly_AndWritesNothing()
    {
        Session.ClearOperations();

        await ReadAsync(_company.JanKowalski);

        var operations = Session.Operations;
        Assert.Empty(Session.Writes);
        var descriptorReads = operations.Where(o => o.Attributes.Concat(o.Search?.Attributes ?? []).Contains(Attr.NtSecurityDescriptor)).ToList();
        Assert.NotEmpty(descriptorReads);
        Assert.All(descriptorReads, o =>
        {
            var parts = Assert.IsType<DirectorySearch>(o.Search).SecurityDescriptorParts;
            Assert.NotEqual(SecurityDescriptorRights.None, parts);
            Assert.Equal(SecurityDescriptorRights.None, parts & ~(SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl));
        });
        var own = descriptorReads[0].Search!;
        Assert.Equal(
            (_company.JanKowalski, SearchScope.Base, SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl),
            (own.BaseDn, own.Scope, own.SecurityDescriptorParts));
    }

    [Fact]
    public async Task AMissingObject_IsNotFound()
    {
        var dn = $"CN=Nie Ma,{_company.ItOu}";

        var reading = await ReadAsync(dn);

        Assert.Equal(SecurityViewStatus.NotFound, reading.Status);
        Assert.Equal((dn, "Nie Ma"), (reading.DistinguishedName, reading.Name));
        Assert.Null(reading.OwnerSid);
        Assert.Empty(reading.Entries);
        Assert.Null(reading.ObjectTypes);
        Assert.Null(reading.Options);
    }

    [Fact]
    public async Task ADescriptorThatDoesNotComeBack_IsNotReadable()
    {
        Session.SetValues(_company.JanKowalski, Attr.NtSecurityDescriptor);

        var reading = await ReadAsync(_company.JanKowalski);

        Assert.Equal(SecurityViewStatus.NotReadable, reading.Status);
        Assert.Equal("Jan Kowalski", reading.Name);
        Assert.Empty(reading.Entries);
        Assert.Null(reading.Options);
    }

    [Fact]
    public async Task ADescriptorTheParserRefuses_IsMalformed()
    {
        var descriptor = FakeSecurityDescriptor.Build(Admins, Admins, _builder.DefaultDacl(ObjectKind.User));
        var acl = BinaryPrimitives.ReadInt32LittleEndian(descriptor.AsSpan(16));
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(acl + 4), 999); // more entries than the ACL holds
        SetDescriptor(_company.JanKowalski, descriptor);

        var reading = await ReadAsync(_company.JanKowalski);

        Assert.Equal(SecurityViewStatus.Malformed, reading.Status);
        Assert.Empty(reading.Entries);
    }

    [Theory]
    [InlineData(true)] // a null DACL: the present bit, no offset
    [InlineData(false)] // no DACL at all
    public async Task ADescriptorWithoutADacl_IsNoDacl(bool presentBit)
    {
        var descriptor = FakeSecurityDescriptor.Build(Admins, Admins, _builder.DefaultDacl(ObjectKind.User));
        BinaryPrimitives.WriteInt32LittleEndian(descriptor.AsSpan(16), 0);
        SetDescriptor(_company.JanKowalski, presentBit ? descriptor : WithControl(descriptor, 0, DaclPresent));

        var reading = await ReadAsync(_company.JanKowalski);

        Assert.Equal(SecurityViewStatus.NoDacl, reading.Status);
        Assert.Equal(Admins, reading.OwnerSid);
        Assert.Empty(reading.Entries);
        Assert.Null(reading.Options);
    }

    [Fact]
    public async Task AnEmptyDacl_IsReadWithNoEntries()
    {
        SetDescriptor(_company.JanKowalski, FakeSecurityDescriptor.Build(Admins, Admins));

        var reading = await ReadAsync(_company.JanKowalski);

        Assert.Equal(SecurityViewStatus.Read, reading.Status);
        Assert.Empty(reading.Entries);
        Assert.NotNull(reading.Options);
    }

    [Fact]
    public async Task ProtectionAndABroadOwner_AreShown()
    {
        var descriptor = FakeSecurityDescriptor.Build("S-1-1-0", "S-1-1-0", _builder.DefaultDacl(ObjectKind.User));
        SetDescriptor(_company.JanKowalski, WithControl(descriptor, DaclProtected, 0));

        var reading = await ReadAsync(_company.JanKowalski);

        Assert.True(reading.IsProtected);
        Assert.Equal("S-1-1-0", reading.OwnerSid);
        Assert.Equal(new PermissionRisk(PermissionRiskLevel.High, PermissionRiskReason.BroadOwner), reading.OwnerRisk);
    }

    [Fact]
    public async Task EntriesWithACondition_AreMarkedAsConditional()
    {
        var jan = Sid(_company.JanKowalski);
        AddAces(_company.MalgorzataWojcik,
            new FakeAce(0x09, 0, 0x20, jan),
            new FakeAce(0x0C, 0, 0x100, jan, AclGuids.ChangePassword),
            Deny(0x10040, jan));

        var entries = (await ReadAsync(_company.MalgorzataWojcik)).Entries;

        Assert.Equal((true, AceQualifier.Allow), (entries[0].IsConditional, entries[0].Qualifier));
        Assert.Equal((true, AceQualifier.Deny), (entries[1].IsConditional, entries[1].Qualifier));
        Assert.Equal(AclGuids.ChangePassword, entries[1].ObjectType);
        Assert.False(entries[2].IsConditional);
        Assert.All(entries.Take(2), e => Assert.Empty(e.Settings));
    }

    [Fact]
    public async Task ThePermissionOptions_MarkTheirEntries()
    {
        var jan = Sid(_company.JanKowalski);
        AddAces(_company.JanKowalski,
            Deny(0x10040),
            DenyRight("S-1-5-10", ExtendedRights.ChangePassword),
            DenyRight("S-1-1-0", ExtendedRights.ChangePassword),
            Deny(0x100),
            Deny(0x10040, flags: 0x0A), // inherit only: not this object
            Deny(0x10040, flags: 0x10)); // inherited: not set here
        AddAces(_company.ItOu, Deny(0x2));
        AddAces(_sample.ManagedGroup,
            new FakeAce(FakeAce.AccessAllowedObject, 0, 0x20, jan, PermissionOptionRules.MemberAttribute),
            new FakeAce(FakeAce.AccessAllowed, 0, 0x20, jan),
            new FakeAce(FakeAce.AccessDeniedObject, 0, 0x20, jan, PermissionOptionRules.MemberAttribute));
        AddAces(_company.Computer1, DenyRight("S-1-5-10", ExtendedRights.ChangePassword));
        AddAces(_builder.DomainDn, Deny(0x10040), Deny(0x2));

        var user = await ReadAsync(_company.JanKowalski);
        Assert.Equal([ManagedSetting.ProtectFromDeletion], user.Entries[0].Settings);
        Assert.Equal([ManagedSetting.CannotChangePassword], user.Entries[1].Settings);
        Assert.Equal([ManagedSetting.CannotChangePassword], user.Entries[2].Settings);
        Assert.All(user.Entries.Skip(3), e => Assert.Empty(e.Settings));
        Assert.Equal(PermissionOptionValue.On, user.Options!.ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.On, user.Options.CannotChangePassword);

        var unit = await ReadAsync(_company.ItOu);
        Assert.Equal([ManagedSetting.ProtectChildren], unit.Entries[0].Settings);
        Assert.Equal(PermissionOptionValue.Off, unit.Options!.ProtectFromDeletion);

        var group = await ReadAsync(_sample.ManagedGroup);
        Assert.Equal([ManagedSetting.ManagerCanUpdateMembership], group.Entries[0].Settings);
        Assert.Empty(group.Entries[1].Settings); // write of every property is not the option's entry
        Assert.Empty(group.Entries[2].Settings); // a deny is not either
        Assert.Equal((PermissionOptionValue.On, jan), (group.Options!.ManagerCanUpdateMembership, group.Options.ManagerSid));

        var computer = await ReadAsync(_company.Computer1);
        Assert.Empty(computer.Entries[0].Settings);

        var domain = await ReadAsync(_builder.DomainDn);
        Assert.Empty(domain.Entries[0].Settings); // a partition head cannot be protected from deletion
        Assert.Equal([ManagedSetting.ProtectChildren], domain.Entries[1].Settings);
    }

    [Fact]
    public async Task OneEntry_CanBelongToBothProtections()
    {
        AddAces(_company.ItOu, Deny(0x10042));

        var reading = await ReadAsync(_company.ItOu);

        Assert.Equal([ManagedSetting.ProtectFromDeletion, ManagedSetting.ProtectChildren], reading.Entries[0].Settings);
    }

    [Fact]
    public async Task ABroadEntry_IsMarked()
    {
        AddAces(_company.JanKowalski, new FakeAce(FakeAce.AccessAllowed, 0, 0x40000, "S-1-5-11"));

        var reading = await ReadAsync(_company.JanKowalski);

        Assert.Equal(new PermissionRisk(PermissionRiskLevel.High, PermissionRiskReason.ChangePermissions), reading.Entries[0].Risk);
    }

    [Fact]
    public async Task ValuesStayOutOfToString()
    {
        var reading = await ReadAsync(_company.JanKowalski);

        Assert.Equal($"SecurityViewReading (Read, {reading.Entries.Count} entries)", reading.ToString());
        Assert.Equal("PermissionEntry", reading.Entries[0].ToString());
    }

    [Fact]
    public async Task Cancelled_Throws()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new SecurityViewReader(Session).ReadAsync(_company.JanKowalski, cancelled.Token));
    }

    [Fact]
    public async Task AFailedRead_IsThrown()
    {
        Session.FailNext(FakeOperationKind.Search, _company.JanKowalski, DirectoryErrorKind.ServerUnavailable);

        var failed = await Assert.ThrowsAsync<DirectoryException>(() => ReadAsync(_company.JanKowalski));

        Assert.Equal(DirectoryErrorKind.ServerUnavailable, failed.Kind);
    }
}
