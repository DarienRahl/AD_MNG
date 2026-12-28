using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.GroupSync;
using AdMng.Core.Model;
using AdMng.Testing;
using static AdMng.Core.Tests.GroupSync.GroupSyncScenario;

namespace AdMng.Core.Tests.GroupSync;

public sealed class GroupSyncReaderTests
{
    private readonly GroupSyncScenario _s = new();

    private SampleCompany Company => _s.Company;

    private FakeDirectorySession Session => _s.Session;

    private IReadOnlyList<DirectorySearch> Searches => [.. Session.Operations.Where(o => o.Kind == FakeOperationKind.Search).Select(o => o.Search!)];

    // ------------------------------------------------------------------ the group

    [Fact]
    public async Task The_target_holds_identity_names_and_sid()
    {
        var target = await _s.TargetAsync(Company.GroupIt);

        Assert.Equal(Company.GroupIt, target.DistinguishedName);
        Assert.Equal(Session.Snapshot(Company.GroupIt)!.ObjectGuid, target.ObjectGuid);
        Assert.Equal("GG_IT", target.Name);
        Assert.Equal("GG_IT", target.LogonName);
        Assert.Equal(Session.Snapshot(Company.GroupIt)!.ObjectSid, target.Sid);
        Assert.Equal(GroupSyncPrivilege.None, target.Privilege);
    }

    [Theory]
    [InlineData("CN=Nikt,OU=Grupy,OU=Firma,DC=contoso,DC=test")]
    [InlineData("OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test")]
    [InlineData("CN=GG_IT,OU=Grupy,OU=Firma,DC=child,DC=contoso,DC=test")]
    [InlineData("CN=GG_IT,DC=example,DC=com")]
    [InlineData("not a dn")]
    [InlineData("")]
    public async Task No_group_of_this_domain_there(string dn) =>
        Assert.Null(await GroupSyncReader.ReadTargetAsync(Session, dn, Token));

    [Fact]
    public async Task A_group_nested_into_a_tier0_group_is_privileged_through_it()
    {
        _s.AddMember(Company.GroupAll, Company.GroupIt);
        _s.AddBuiltinGroup("Administrators", 544, Company.GroupAll);

        var privilege = (await _s.TargetAsync(Company.GroupIt)).Privilege;

        Assert.Equal(GroupSyncPrivilegeLevel.Privileged, privilege.Level);
        Assert.Equal("Administrators", privilege.CatalogId);
        Assert.Equal("Administrators", privilege.ThroughGroup);
        Assert.False(privilege.AdminCount);
    }

    [Fact]
    public async Task A_privileged_group_is_named_itself()
    {
        var dns = _s.Builder.AddGroup("DnsAdmins", Company.GroupsOu, GroupScope.DomainLocal);

        var privilege = (await _s.TargetAsync(dns)).Privilege;

        Assert.Equal(GroupSyncPrivilegeLevel.Privileged, privilege.Level);
        Assert.Equal("DnsAdmins", privilege.CatalogId);
        Assert.Null(privilege.ThroughGroup);
    }

    [Fact]
    public async Task The_group_itself_wins_over_a_container_of_the_same_level()
    {
        var domainAdmins = _s.Builder.DomainAdminsDn;
        _s.AddBuiltinGroup("Administrators", 544, domainAdmins);

        var privilege = (await _s.TargetAsync(domainAdmins)).Privilege;

        Assert.Equal(GroupSyncPrivilegeLevel.Privileged, privilege.Level);
        Assert.Equal("DomainAdmins", privilege.CatalogId);
        Assert.Null(privilege.ThroughGroup);
        Assert.True(privilege.AdminCount);
    }

    [Fact]
    public async Task An_elevated_right_is_sensitive_only()
    {
        _s.AddBuiltinGroup("Remote Desktop Users", 555, Company.GroupIt);

        var privilege = (await _s.TargetAsync(Company.GroupIt)).Privilege;

        Assert.Equal(GroupSyncPrivilegeLevel.Sensitive, privilege.Level);
        Assert.Equal("RemoteDesktopUsers", privilege.CatalogId);
        Assert.Equal("Remote Desktop Users", privilege.ThroughGroup);
    }

    [Fact]
    public async Task AdminCount_alone_makes_a_group_privileged()
    {
        Session.SetValues(Company.GroupIt, Attr.AdminCount, 1);

        var privilege = (await _s.TargetAsync(Company.GroupIt)).Privilege;

        Assert.Equal(GroupSyncPrivilegeLevel.Privileged, privilege.Level);
        Assert.Null(privilege.CatalogId);
        Assert.Null(privilege.ThroughGroup);
        Assert.True(privilege.AdminCount);
    }

    [Fact]
    public async Task A_builtin_group_and_a_forest_root_group_are_privileged()
    {
        var builtin = _s.AddBuiltinGroup("Backup Operators", 551);
        var enterprise = _s.Builder.AddGroup("Administratorzy przedsiębiorstwa", Company.GroupsOu, GroupScope.Universal,
            attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = $"{_s.Builder.DomainSid}-519" });
        _s.AddMember(enterprise, Company.GroupIt);

        Assert.Equal("BackupOperators", (await _s.TargetAsync(builtin)).Privilege.CatalogId);
        var nested = (await _s.TargetAsync(Company.GroupIt)).Privilege;
        Assert.Equal(GroupSyncPrivilegeLevel.Privileged, nested.Level);
        Assert.Equal("EnterpriseAdmins", nested.CatalogId);
    }

    [Fact]
    public async Task A_right_of_a_member_group_does_not_reach_the_group()
    {
        // GG_IT is privileged; DL_Wszyscy holds it, but what GG_IT gives is not given to DL_Wszyscy's members.
        _s.AddBuiltinGroup("Administrators", 544, Company.GroupIt);

        Assert.Equal(GroupSyncPrivilegeLevel.None, (await _s.TargetAsync(Company.GroupAll)).Privilege.Level);
    }

    // ------------------------------------------------------------------ members

    [Fact]
    public async Task Members_are_read_with_one_search_and_their_facts()
    {
        var target = await _s.TargetAsync(Company.GroupIt);
        Session.ClearOperations();

        var members = await _s.MembersAsync(target);

        Assert.Equal(Ordered(Company.JanKowalski, Company.LukaszWisniewski), Dns(members));
        Assert.All(members, m =>
        {
            Assert.Null(m.KeepReason);
            Assert.False(m.ThroughPrimaryGroup);
            Assert.Equal(ObjectKind.User, m.Item!.Kind);
        });
        var search = Assert.Single(Searches);
        Assert.Equal(Company.GroupIt, Session.Snapshot(Company.GroupIt)!.DistinguishedName);
        Assert.Contains("primaryGroupID=", search.Filter, StringComparison.Ordinal);
        Assert.Equal(500, search.PageSize);
    }

    [Fact]
    public async Task More_members_than_the_dc_returns_at_once_are_all_read()
    {
        var extra = Enumerable.Range(1, 7).Select(i => _s.Builder.AddUser("Krzysztof", $"Zając{i}", Company.ItOu)).ToArray();
        _s.AddMember(Company.GroupIt, extra);
        Session.MaxValueRange = 3;

        var members = await _s.MembersAsync(await _s.TargetAsync(Company.GroupIt));

        Assert.Equal(9, members.Count);
        Assert.Contains(Session.Operations, o => o.Kind == FakeOperationKind.GetAllValues);
    }

    [Fact]
    public async Task A_group_of_a_builtin_sid_is_nobodys_primary_group()
    {
        var builtin = _s.AddBuiltinGroup("Print Operators", 550, Company.JanKowalski);
        Session.ClearOperations();

        var members = await _s.MembersAsync(await _s.TargetAsync(builtin));

        Assert.Equal(Company.JanKowalski, Assert.Single(members).DistinguishedName);
        Assert.DoesNotContain(Searches, s => s.Filter.Contains("primaryGroupID=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Primary_group_members_are_marked()
    {
        var members = await _s.MembersAsync(await _s.TargetAsync(_s.Builder.DomainUsersDn));

        var jan = Assert.Single(members, m => m.DistinguishedName == Company.JanKowalski);
        Assert.True(jan.ThroughPrimaryGroup);
        Assert.Equal(GroupSyncKeepReason.PrimaryGroup, jan.KeepReason);
    }

    [Fact]
    public async Task A_member_the_search_does_not_return_is_classed_by_its_dn()
    {
        var childDomain = "CN=Ewa Nowak,CN=Users,DC=child,DC=contoso,DC=test";
        var otherDomain = "CN=Obcy,DC=example,DC=com";
        var unknownPrincipal = $"CN=S-1-5-21-1-2-3-1100,CN=ForeignSecurityPrincipals,{_s.Builder.DomainDn}";
        var ghost = $"CN=Duch,OU=IT,{_s.Builder.DomainDn}";
        Session.SetValues(Company.GroupIt, Attr.Member, childDomain, otherDomain, unknownPrincipal, ghost);

        var members = await _s.MembersAsync(await _s.TargetAsync(Company.GroupIt));

        Assert.Equal(
            [GroupSyncKeepReason.OtherDomain, GroupSyncKeepReason.OtherDomain, GroupSyncKeepReason.ForeignSecurityPrincipal, GroupSyncKeepReason.Unreadable],
            new[] { childDomain, otherDomain, unknownPrincipal, ghost }.Select(dn => Assert.Single(members, m => m.DistinguishedName == dn).KeepReason!.Value));
        Assert.All(members, m => Assert.Null(m.Item));
    }

    [Fact]
    public async Task Found_principals_and_protected_accounts_keep_their_reason()
    {
        var container = _s.Builder.AddContainer("ForeignSecurityPrincipals", _s.Builder.DomainDn);
        var principal = Session.Seed($"CN=S-1-5-11,{container}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "foreignSecurityPrincipal" },
            [Attr.ObjectSid] = "S-1-5-11",
        });
        var critical = _s.Builder.AddGroup("Krytyczna", Company.GroupsOu, attributes: new Dictionary<string, object?> { [Attr.IsCriticalSystemObject] = true });
        var readOnlyDc = _s.Builder.AddComputer("RODC1", _s.Builder.DomainControllersDn, new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)(UserAccountControl.WorkstationTrustAccount | UserAccountControl.PartialSecretsAccount),
        });
        _s.AddMember(Company.GroupIt, principal, critical, _s.Builder.AdministratorDn, _s.Builder.KrbtgtDn, _s.Builder.DomainControllerDn, readOnlyDc);

        var members = await _s.MembersAsync(await _s.TargetAsync(Company.GroupIt));

        GroupSyncKeepReason? Reason(string dn) => Assert.Single(members, m => m.DistinguishedName == dn).KeepReason;
        Assert.Equal(GroupSyncKeepReason.ForeignSecurityPrincipal, Reason(principal));
        Assert.All(
            [critical, _s.Builder.AdministratorDn, _s.Builder.KrbtgtDn, _s.Builder.DomainControllerDn, readOnlyDc],
            dn => Assert.Equal(GroupSyncKeepReason.Protected, Reason(dn)));
        Assert.Null(Reason(Company.JanKowalski));
    }

    [Fact]
    public async Task Members_whose_memberOf_cannot_be_read_are_unreadable()
    {
        Session.HideAttributes(Company.JanKowalski, Attr.MemberOf);
        Session.HideAttributes(Company.LukaszWisniewski, Attr.MemberOf);

        var members = await _s.MembersAsync(await _s.TargetAsync(Company.GroupIt));

        Assert.Equal(2, members.Count);
        Assert.All(members, m =>
        {
            Assert.Null(m.Item);
            Assert.Equal(GroupSyncKeepReason.Unreadable, m.KeepReason);
        });
    }

    [Fact]
    public async Task With_member_unreadable_the_members_come_from_memberOf()
    {
        Session.HideAttributes(Company.GroupIt, Attr.Member);

        var members = await _s.MembersAsync(await _s.TargetAsync(Company.GroupIt));

        Assert.Equal(Ordered(Company.JanKowalski, Company.LukaszWisniewski), Dns(members));
    }

    [Fact]
    public async Task A_group_name_with_special_characters_is_escaped_everywhere()
    {
        var odd = _s.Builder.AddGroup("Zespół (A) *\\ B", Company.GroupsOu, members: [Company.JanKowalski]);
        _s.AddBuiltinGroup("Administrators", 544, odd);
        Session.ClearOperations();

        var target = await _s.TargetAsync(odd);
        var members = await _s.MembersAsync(target);

        Assert.Equal(Company.JanKowalski, Assert.Single(members).DistinguishedName);
        Assert.Equal(GroupSyncPrivilegeLevel.Privileged, target.Privilege.Level);
        Assert.All(Searches, s => Assert.DoesNotContain("(A)", s.Filter, StringComparison.Ordinal));
        Assert.Equal(2, Searches.Count(s => s.Filter.Contains("\\28A\\29 \\2a\\5c\\5c", StringComparison.Ordinal)));
    }

    // ------------------------------------------------------------------ query

    [Fact]
    public async Task A_query_reads_a_container_with_disabled_and_hidden_accounts()
    {
        Session.SetValues(Company.GrazynaDabrowska, "showInAdvancedViewOnly", "TRUE");

        var items = await GroupSyncReader.ReadQueryAsync(Session, _s.Query(Company.AccountingOu), Token);

        Assert.Equal(Ordered(Company.MalgorzataWojcik, Company.GrazynaDabrowska, Company.ZbigniewKazmierczak), Dns(items));
        Assert.Contains(items, i => i.IsDisabled);
    }

    [Fact]
    public async Task A_query_follows_scope_types_filter_and_client_check()
    {
        var request = _s.Query(Company.EmployeesOu, types: ExtractionObjectTypes.Users) with
        {
            ExtraFilter = "(department=IT)",
            ClientCheck = o => o.GetString(Attr.Title) == "Programista",
            ClientCheckAttributes = [Attr.Title],
        };

        var items = await GroupSyncReader.ReadQueryAsync(Session, request, Token);
        var oneLevel = await GroupSyncReader.ReadQueryAsync(Session, _s.Query(Company.EmployeesOu, SearchScope.OneLevel), Token);
        var computers = await GroupSyncReader.ReadQueryAsync(Session, _s.Query(Company.ComputersOu, types: ExtractionObjectTypes.Computers), Token);

        Assert.Equal(Company.LukaszWisniewski, Assert.Single(items).DistinguishedName);
        Assert.Empty(oneLevel);
        Assert.Equal(3, computers.Count);
    }

    [Fact]
    public async Task A_failed_query_gives_nothing()
    {
        Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.Timeout);

        await Assert.ThrowsAsync<DirectoryException>(() => GroupSyncReader.ReadQueryAsync(Session, _s.Query(Company.ItOu), Token));
    }

    [Fact]
    public async Task An_object_without_a_readable_guid_fails_the_query()
    {
        Session.HideAttributes(Company.JanKowalski, Attr.ObjectGuid);

        var error = await Assert.ThrowsAsync<DirectoryException>(() => GroupSyncReader.ReadQueryAsync(Session, _s.Query(Company.ItOu), Token));

        Assert.Equal(DirectoryErrorKind.AccessDenied, error.Kind);
    }

    [Fact]
    public async Task A_stopped_query_gives_nothing()
    {
        using var stop = new CancellationTokenSource();
        Session.BeforeOperation = _ => stop.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => GroupSyncReader.ReadQueryAsync(Session, _s.Query(Company.ItOu), stop.Token));
    }

    [Fact]
    public async Task Queries_that_are_refused_search_nothing()
    {
        var child = _s.Query("OU=IT,DC=child,DC=contoso,DC=test");
        var members = _s.Query(Company.ItOu) with { Source = new ExtractionSource.GroupMembers(Company.GroupIt) };
        var noTypes = _s.Query(Company.ItOu) with { Types = ExtractionObjectTypes.None };
        var secret = _s.Query(Company.ItOu) with { ClientCheck = _ => true, ClientCheckAttributes = ["unicodePwd"] };
        var secretInFilter = _s.Query(Company.ItOu) with { ExtraFilter = "(&(department=IT)(!(msLAPS-Password=*)))" };
        Session.ClearOperations();

        foreach (var request in new[] { child, members, noTypes, secret, secretInFilter })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => GroupSyncReader.ReadQueryAsync(Session, request, Token));
        }

        Assert.Empty(Session.Operations);
    }
}
