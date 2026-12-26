using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.Security;

public class PermissionOptionReaderTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly PermissionOptionSample _sample;

    public PermissionOptionReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _sample = _builder.AddPermissionOptionSample(_company);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private PermissionOptionReader Reader => new(Session);

    private async Task<List<PermissionOptionReading>> ReadAsync(params string[] dns)
    {
        var readings = new List<PermissionOptionReading>();
        await foreach (var reading in Reader.ReadAsync(dns, Ct))
        {
            readings.Add(reading);
        }

        return readings;
    }

    private static FakeAce Deny(int mask, string sid = "S-1-1-0") => new(FakeAce.AccessDenied, 0, mask, sid);

    private void AddAces(string dn, params FakeAce[] extra)
    {
        var kind = ObjectKinds.FromObjectClasses(Session.GetValues(dn, Attr.ObjectClass).OfType<string>());
        _builder.SetSecurityDescriptor(dn, $"{_builder.DomainSid}-512", [.. extra, .. _builder.DefaultDacl(kind)]);
    }

    [Fact]
    public async Task DefaultDacls_HaveNoOptionOn()
    {
        var readings = await ReadAsync(_company.JanKowalski, _company.Computer1, _sample.ManagedGroup, _company.GroupSales, _company.ItOu, _builder.DomainDn);

        var user = readings[0];
        Assert.Equal((_company.JanKowalski, "Jan Kowalski", ObjectKind.User), (user.DistinguishedName, user.Name, user.Kind));
        Assert.Equal(PermissionOptionValue.Off, user.ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.Off, user.CannotChangePassword);
        Assert.Equal(PermissionOptionValue.NotApplicable(PermissionOptionReason.NotAGroup), user.ManagerCanUpdateMembership);
        Assert.True(user.CanWriteDacl);
        Assert.True(user.CanWriteParentDacl);
        Assert.False(user.MustChangePassword);

        Assert.Equal(PermissionOptionReason.NotAUser, readings[1].CannotChangePassword.Reason);

        var group = readings[2];
        Assert.Equal(PermissionOptionValue.Off, group.ManagerCanUpdateMembership);
        Assert.Equal(("Jan Kowalski", _company.JanKowalski), (group.ManagerName, group.ManagerDn));
        Assert.Equal(Session.Snapshot(_company.JanKowalski)!.ObjectSid, group.ManagerSid);
        Assert.Null(user.ManagerSid);
        Assert.Equal(PermissionOptionReason.NoManager, readings[3].ManagerCanUpdateMembership.Reason);
        Assert.Null(readings[3].ManagerName);

        Assert.Equal(PermissionOptionReason.NotAUser, readings[4].CannotChangePassword.Reason);
        Assert.Equal(PermissionOptionValue.Off, readings[4][PermissionOption.ProtectFromDeletion]);
        Assert.Equal(PermissionOptionValue.NotApplicable(PermissionOptionReason.DomainHead), readings[5].ProtectFromDeletion);
    }

    [Fact]
    public async Task States_FollowTheEntries()
    {
        AddAces(_company.ItOu, Deny(0x2));
        AddAces(_company.JanKowalski, Deny(0x10040), new FakeAce(FakeAce.AccessDeniedObject, 0, 0x100, "S-1-5-10", ExtendedRights.ChangePassword));
        AddAces(_company.LukaszWisniewski, Deny(0x10000));
        AddAces(_company.MalgorzataWojcik, Deny(0x10040));
        var jan = Session.Snapshot(_company.JanKowalski)!.ObjectSid!;
        AddAces(_sample.ManagedGroup, new FakeAce(FakeAce.AccessAllowedObject, 0, 0x20, jan, PermissionOptionRules.MemberAttribute));
        Session.SetValues(_company.BartlomiejKozlowski, Attr.PwdLastSet, "0");

        var readings = await ReadAsync(_company.JanKowalski, _company.LukaszWisniewski, _company.MalgorzataWojcik, _sample.ManagedGroup, _company.BartlomiejKozlowski);

        Assert.Equal(PermissionOptionValue.On, readings[0].ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.Partial(PermissionOptionReason.OneOfTwoEntries), readings[0].CannotChangePassword);
        Assert.Equal(PermissionOptionValue.Partial(PermissionOptionReason.RightMissing), readings[1].ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.Partial(PermissionOptionReason.ParentEntryMissing), readings[2].ProtectFromDeletion); // OU=Księgowość
        Assert.Equal(PermissionOptionValue.On, readings[3].ManagerCanUpdateMembership);
        Assert.True(readings[4].MustChangePassword);
    }

    [Fact]
    public async Task Managers_WithoutSidOrGone_AreNotApplicable()
    {
        var contact = _builder.AddContact("Helena", "Nowak", _company.GroupsOu);
        Session.SetValues(_company.GroupAccounting, Attr.ManagedBy, contact);
        Session.SetValues(_company.GroupSales, Attr.ManagedBy, $"CN=Nie Ma,{_company.ItOu}");

        var readings = await ReadAsync(_company.GroupAccounting, _company.GroupSales);

        Assert.Equal(PermissionOptionValue.NotApplicable(PermissionOptionReason.ManagerWithoutSid), readings[0].ManagerCanUpdateMembership);
        Assert.Equal("Helena Nowak", readings[0].ManagerName);
        Assert.Equal(PermissionOptionValue.NotApplicable(PermissionOptionReason.ManagerNotFound), readings[1].ManagerCanUpdateMembership);
        Assert.Null(readings[1].ManagerName);
    }

    [Fact]
    public async Task Unreadable_NamesWhatDidNotComeBack()
    {
        AddAces(_company.JanKowalski, Deny(0x10040));
        Session.SetValues(_company.ItOu, Attr.NtSecurityDescriptor); // the parent's DACL does not come back
        Session.SetValues(_company.LukaszWisniewski, Attr.NtSecurityDescriptor);

        var readings = await ReadAsync(_company.JanKowalski, _company.LukaszWisniewski, $"CN=Nie Ma,{_company.ItOu}");

        Assert.Equal(PermissionOptionValue.Unreadable(PermissionOptionReason.ParentNotReadable), readings[0].ProtectFromDeletion);
        Assert.False(readings[0].CanWriteParentDacl);
        Assert.Equal(PermissionOptionValue.Unreadable(PermissionOptionReason.DaclNotReadable), readings[1].ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.Unreadable(PermissionOptionReason.DaclNotReadable), readings[1].CannotChangePassword);
        Assert.Equal(PermissionOptionReason.NotAGroup, readings[1].ManagerCanUpdateMembership.Reason);
        Assert.Equal(PermissionOptionValue.Unreadable(PermissionOptionReason.ObjectNotFound), readings[2].CannotChangePassword);
        Assert.Equal("Nie Ma", readings[2].Name);
    }

    [Fact]
    public async Task Writability_ComesFromSdRightsEffective()
    {
        var none = new EffectivePermissions { IsKnown = true, SecurityDescriptorRights = SecurityDescriptorRights.None };
        var dacl = new EffectivePermissions { IsKnown = true, SecurityDescriptorRights = SecurityDescriptorRights.Dacl };
        Session.SetPermissions(_company.JanKowalski, none);
        Session.SetPermissions(_company.LukaszWisniewski, dacl);
        Session.SetPermissions(_company.ItOu, none);
        Session.SetPermissions(_company.AccountingOu, dacl);

        var readings = await ReadAsync(_company.JanKowalski, _company.LukaszWisniewski, _company.MalgorzataWojcik);

        Assert.False(readings[0].CanWriteDacl);
        Assert.True(readings[1].CanWriteDacl);
        Assert.False(readings[1].CanWriteParentDacl);
        Assert.True(readings[2].CanWriteParentDacl);

        // A parent that already holds the entry need not be written.
        AddAces(_company.ItOu, Deny(0x2));
        Assert.True((await Reader.ReadAsync(_company.LukaszWisniewski, Ct)).CanWriteParentDacl);
    }

    [Fact]
    public async Task Reads_AskForTheDaclOnly_AndEachParentAndManagerOnce()
    {
        Session.SetValues(_company.GroupSales, Attr.ManagedBy, _company.JanKowalski);
        Session.ClearOperations();

        var readings = await ReadAsync(
            _company.JanKowalski, _company.LukaszWisniewski, _sample.ManagedGroup, _company.GroupSales, _company.GroupAccounting);

        Assert.Equal(
            [_company.JanKowalski, _company.LukaszWisniewski, _sample.ManagedGroup, _company.GroupSales, _company.GroupAccounting],
            readings.Select(r => r.DistinguishedName));
        var operations = Session.Operations;
        Assert.All(operations.Where(o => o.Kind == FakeOperationKind.Search), o =>
        {
            Assert.Equal(SearchScope.Base, o.Search!.Scope);
            Assert.Equal(SecurityDescriptorRights.Dacl, o.Search.SecurityDescriptorParts);
        });
        Assert.DoesNotContain(operations, o => o.Kind == FakeOperationKind.Get && o.Attributes.Contains(Attr.NtSecurityDescriptor));
        Assert.Single(operations, o => o.DistinguishedName == _company.ItOu);
        Assert.Single(operations, o => o.DistinguishedName == _company.GroupsOu);
        Assert.Single(operations, o => o.Kind == FakeOperationKind.Get && o.DistinguishedName == _company.JanKowalski);
        Assert.Empty(Session.Writes);
    }

    [Fact]
    public async Task ADaclOnlySearch_ReturnsNeitherOwnerNorGroup()
    {
        var search = new DirectorySearch
        {
            BaseDn = _company.JanKowalski,
            Scope = SearchScope.Base,
            Attributes = [Attr.NtSecurityDescriptor],
            SecurityDescriptorParts = SecurityDescriptorRights.Dacl,
        };

        await foreach (var found in Session.SearchAsync(search, Ct))
        {
            var descriptor = found.GetBytes(Attr.NtSecurityDescriptor)!;
            Assert.True(SecurityDescriptorSummary.TryParse(descriptor, out var summary));
            Assert.Null(summary!.Owner);
            Assert.NotEmpty(summary.Aces);
        }
    }

    [Fact]
    public async Task Stop_EndsTheStream()
    {
        using var stop = new CancellationTokenSource();
        var reader = new PermissionOptionReader(Session, degreeOfParallelism: 2);
        var seen = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var _ in reader.ReadAsync([_company.JanKowalski, _company.LukaszWisniewski, _company.PawelLewandowski], stop.Token))
            {
                seen++;
                await stop.CancelAsync();
            }
        });

        Assert.Equal(1, seen);
    }

    [Fact]
    public async Task ALostConnection_EndsTheEnumeration()
    {
        Session.FailNext(FakeOperationKind.Search, _company.LukaszWisniewski, DirectoryErrorKind.ServerUnavailable);

        var error = await Assert.ThrowsAsync<DirectoryException>(() => ReadAsync(_company.JanKowalski, _company.LukaszWisniewski));

        Assert.Equal(DirectoryErrorKind.ServerUnavailable, error.Kind);
    }

    [Fact]
    public async Task ToString_ShowsNoValues()
    {
        var reading = await Reader.ReadAsync(_sample.ManagedGroup, Ct);

        Assert.Equal("PermissionOptionReading", reading.ToString());
    }
}
