using AdMng.Core.ActiveDirectory;
using AdMng.Core.Extraction;
using AdMng.Core.GroupSync;
using AdMng.Core.PasteList;
using AdMng.Testing;
using static AdMng.Core.Tests.GroupSync.GroupSyncScenario;

namespace AdMng.Core.Tests.GroupSync;

public sealed class GroupSyncComparerTests
{
    private const ExtractionObjectTypes Everything = ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers
        | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;

    private readonly GroupSyncScenario _s = new();

    private SampleCompany Company => _s.Company;

    private FakeDirectorySession Session => _s.Session;

    [Fact]
    public async Task Wanted_members_are_added_kept_and_removed()
    {
        var comparison = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.JanKowalski, Company.MalgorzataWojcik));

        Assert.Equal([Company.MalgorzataWojcik], Dns(comparison.Add));
        Assert.Equal([Company.JanKowalski], Dns(comparison.Keep));
        Assert.Equal([Company.LukaszWisniewski], Dns(comparison.Remove));
        Assert.Empty(comparison.LeftAlone);
        Assert.Equal(GroupSyncRemovalState.Available, comparison.Removal);
        Assert.False(comparison.RemovesAllOfChosenTypes);
    }

    [Fact]
    public async Task Removing_every_member_of_the_chosen_types_is_noticed()
    {
        _s.AddMember(Company.GroupIt, Company.GroupSales);

        var comparison = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.MalgorzataWojcik));

        Assert.Equal(2, comparison.Remove.Count);
        Assert.True(comparison.RemovesAllOfChosenTypes);
        Assert.Equal(GroupSyncKeepReason.TypeNotSelected, ReasonOf(comparison, Company.GroupSales));
    }

    [Fact]
    public async Task A_protected_member_of_the_chosen_types_keeps_the_group_from_being_emptied()
    {
        _s.AddMember(Company.GroupIt, _s.Builder.AdministratorDn);

        var comparison = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.MalgorzataWojcik));

        Assert.Equal(2, comparison.Remove.Count);
        Assert.False(comparison.RemovesAllOfChosenTypes);
    }

    [Fact]
    public async Task Types_limit_what_is_removed()
    {
        var group = _s.Builder.AddGroup("GG_Mieszana", Company.GroupsOu, members: [Company.JanKowalski, Company.Computer1, Company.GroupSales]);

        var users = await _s.CompareAsync(group, _s.Wanted(Company.MalgorzataWojcik));
        var all = await _s.CompareAsync(group, _s.Wanted(Company.MalgorzataWojcik), Everything);

        Assert.Equal([Company.JanKowalski], Dns(users.Remove));
        Assert.Equal(Ordered(Company.Computer1, Company.GroupSales), Dns(users.LeftAlone));
        Assert.All(users.LeftAlone, m => Assert.Equal(GroupSyncKeepReason.TypeNotSelected, m.KeepReason));
        Assert.Equal(3, all.Remove.Count);
    }

    [Fact]
    public async Task Members_that_are_not_users_or_groups_are_never_removed_by_type()
    {
        _s.AddMember(Company.GroupIt, Company.SalesOu);

        var comparison = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.JanKowalski), Everything);

        Assert.Equal(GroupSyncKeepReason.TypeNotSelected, ReasonOf(comparison, Company.SalesOu));
    }

    [Fact]
    public async Task Every_reason_leaves_a_member_alone_in_its_order()
    {
        var childDomain = "CN=Ewa Nowak,CN=Users,DC=child,DC=contoso,DC=test";
        var ghost = $"CN=Duch,OU=IT,{_s.Builder.DomainDn}";
        var principal = $"CN=S-1-5-21-1-2-3-1100,CN=ForeignSecurityPrincipals,{_s.Builder.DomainDn}";
        Session.SetValues(Company.GroupIt, Attr.Member,
            childDomain, ghost, principal, Company.Computer1, _s.Builder.DomainControllerDn, _s.Builder.AdministratorDn, Company.JanKowalski);
        var desired = _s.Wanted(Company.MalgorzataWojcik);

        var users = await _s.CompareAsync(Company.GroupIt, desired);
        var computers = await _s.CompareAsync(Company.GroupIt, desired, ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers);

        Assert.Equal(GroupSyncKeepReason.OtherDomain, ReasonOf(users, childDomain));
        Assert.Equal(GroupSyncKeepReason.ForeignSecurityPrincipal, ReasonOf(users, principal));
        Assert.Equal(GroupSyncKeepReason.Unreadable, ReasonOf(users, ghost));

        // The type comes before the protection: a domain controller is first of all not a user.
        Assert.Equal(GroupSyncKeepReason.TypeNotSelected, ReasonOf(users, _s.Builder.DomainControllerDn));
        Assert.Equal(GroupSyncKeepReason.TypeNotSelected, ReasonOf(users, Company.Computer1));
        Assert.Equal(GroupSyncKeepReason.Protected, ReasonOf(users, _s.Builder.AdministratorDn));
        Assert.Equal(GroupSyncKeepReason.Protected, ReasonOf(computers, _s.Builder.DomainControllerDn));
        Assert.Equal([Company.JanKowalski], Dns(users.Remove));
        Assert.Equal(Ordered(Company.JanKowalski, Company.Computer1), Dns(computers.Remove));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_signed_in_account_is_never_removed(bool knownDn)
    {
        Session.Info = Session.Info with
        {
            BoundUserDn = knownDn ? Company.JanKowalski : null,
            BoundIdentity = @"CONTOSO\jan.kowalski",
        };

        var comparison = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.MalgorzataWojcik));

        Assert.Equal(GroupSyncKeepReason.Protected, ReasonOf(comparison, Company.JanKowalski));
        Assert.Equal([Company.LukaszWisniewski], Dns(comparison.Remove));
    }

    [Fact]
    public async Task The_signed_in_account_is_known_by_its_upn_without_a_dn()
    {
        Session.Info = Session.Info with { BoundUserDn = null, BoundIdentity = "lukasz.wisniewski@contoso.test" };

        var comparison = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.MalgorzataWojcik));

        Assert.Equal(GroupSyncKeepReason.Protected, ReasonOf(comparison, Company.LukaszWisniewski));
    }

    [Fact]
    public async Task Members_through_the_primary_group_are_kept_or_left_alone()
    {
        var comparison = await _s.CompareAsync(
            _s.Builder.DomainUsersDn, _s.Wanted(Company.JanKowalski, Company.MalgorzataWojcik));

        Assert.Empty(comparison.Add);
        Assert.Equal(Ordered(Company.JanKowalski, Company.MalgorzataWojcik), Dns(comparison.Keep));
        Assert.All(comparison.Keep, m => Assert.True(m.ThroughPrimaryGroup));
        Assert.Empty(comparison.Remove);
        Assert.All(comparison.LeftAlone, m => Assert.Equal(GroupSyncKeepReason.PrimaryGroup, m.KeepReason));
        Assert.Contains(comparison.LeftAlone, m => m.DistinguishedName == Company.LukaszWisniewski);
    }

    [Fact]
    public async Task A_member_that_could_not_be_read_but_is_wanted_is_kept_not_added()
    {
        Session.HideAttributes(Company.JanKowalski, Attr.MemberOf);

        var comparison = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.JanKowalski));

        Assert.Empty(comparison.Add);
        var kept = Assert.Single(comparison.Keep);
        Assert.Equal(Company.JanKowalski, kept.DistinguishedName);
        Assert.Equal("Jan Kowalski", kept.Item!.Name);
        Assert.Null(kept.KeepReason);
    }

    [Fact]
    public async Task A_renamed_wanted_object_is_still_a_member()
    {
        var item = _s.Item(Company.JanKowalski) with { DistinguishedName = $"CN=Jan Nowy,{Company.ItOu}" };

        var comparison = await _s.CompareAsync(Company.GroupIt, GroupSyncDesired.FromQuery([item]));

        Assert.Empty(comparison.Add);
        Assert.Equal([Company.JanKowalski], Dns(comparison.Keep));
    }

    [Fact]
    public async Task The_group_itself_is_never_wanted()
    {
        var desired = GroupSyncDesired.FromQuery(await GroupSyncReader.ReadQueryAsync(
            Session, _s.Query(Company.GroupsOu, types: ExtractionObjectTypes.Groups), Token));

        var comparison = await _s.CompareAsync(Company.GroupIt, desired, ExtractionObjectTypes.Groups);

        Assert.DoesNotContain(comparison.Add, a => a.DistinguishedName == Company.GroupIt);
        Assert.Contains(comparison.Add, a => a.DistinguishedName == Company.GroupSales);
        Assert.Empty(comparison.Remove);
    }

    // ------------------------------------------------------------------ list

    [Fact]
    public async Task A_list_gives_wanted_objects_and_candidates()
    {
        _s.Builder.AddContact("Jan", "Nowak", Company.SalesOu, new Dictionary<string, object?> { [Attr.DisplayName] = "Jan Kowalski" });
        var (rows, entries) = await _s.LookupAsync("malgorzata.wojcik\nJan Kowalski\nnikt\nMalgorzata.Wojcik@contoso.test", Everything);

        var desired = GroupSyncDesired.FromList(rows, entries, lookupCompleted: true);

        Assert.Equal(Company.MalgorzataWojcik, Assert.Single(desired.Wanted).DistinguishedName);
        Assert.Equal(2, desired.Undecided.Count);
        Assert.Equal(new GroupSyncGaps { Ambiguous = 1, NotFound = 1 }, desired.Gaps);
        Assert.True(desired.IsComplete);
    }

    [Fact]
    public async Task Undecided_candidates_are_left_alone_and_need_an_acknowledgement()
    {
        _s.Builder.AddContact("Jan", "Nowak", Company.SalesOu, new Dictionary<string, object?> { [Attr.DisplayName] = "Jan Kowalski" });
        var (rows, entries) = await _s.LookupAsync("Jan Kowalski\nmalgorzata.wojcik", Everything);
        var desired = GroupSyncDesired.FromList(rows, entries, lookupCompleted: true);

        var comparison = await _s.CompareAsync(Company.GroupIt, desired);

        Assert.Equal(GroupSyncKeepReason.AmbiguousCandidate, ReasonOf(comparison, Company.JanKowalski));
        Assert.Equal([Company.LukaszWisniewski], Dns(comparison.Remove));
        Assert.Equal(GroupSyncRemovalState.NeedsAcknowledgement, comparison.Removal);
    }

    [Fact]
    public async Task A_checked_candidate_decides_the_entry()
    {
        _s.Builder.AddContact("Jan", "Nowak", Company.SalesOu, new Dictionary<string, object?> { [Attr.DisplayName] = "Jan Kowalski" });
        var (rows, entries) = await _s.LookupAsync("Jan Kowalski", Everything);
        var row = Assert.Single(rows);
        var chosen = row with { Checked = [row.Candidates.Single(c => c.DistinguishedName != Company.JanKowalski)] };

        var desired = GroupSyncDesired.FromList([chosen], entries, lookupCompleted: true);
        var comparison = await _s.CompareAsync(Company.GroupIt, desired);

        Assert.Empty(desired.Undecided);
        Assert.False(desired.Gaps.Any);
        Assert.Equal(Ordered(Company.JanKowalski, Company.LukaszWisniewski), Dns(comparison.Remove));
    }

    [Fact]
    public async Task Every_kind_of_unresolved_entry_is_counted()
    {
        var (rows, entries) = await _s.LookupAsync(
            "nikt@contoso.test\njan\nCN=Obcy,DC=example,DC=com\nlukasz.wisniewski", content: ListContent.Upn);
        var withUnchecked = rows.Append(new GroupSyncListRow(null, [], [])).ToList();
        var withEntry = entries with { Entries = [.. entries.Entries, ListEntry.Parse("x")!] };

        var desired = GroupSyncDesired.FromList(withUnchecked, withEntry, lookupCompleted: true);

        Assert.Equal(new GroupSyncGaps { NotFound = 1, NotValid = 3, NotChecked = 1 }, desired.Gaps);
        Assert.Equal(5, desired.Gaps.Unresolved);
    }

    [Fact]
    public async Task A_dn_of_another_domain_is_counted()
    {
        var (rows, entries) = await _s.LookupAsync("CN=Obcy,DC=example,DC=com\njan.kowalski");

        var desired = GroupSyncDesired.FromList(rows, entries, lookupCompleted: true);

        Assert.Equal(new GroupSyncGaps { OtherDomain = 1 }, desired.Gaps);
        Assert.Single(desired.Wanted);
    }

    [Fact]
    public void Left_out_parts_of_the_input_are_counted_and_password_columns_are_not()
    {
        var entries = new ListEntries
        {
            Entries = [ListEntry.Parse("jan.kowalski")!],
            DroppedEntries = 1,
            DroppedRows = 2,
            DroppedColumns = 3,
            CutCells = 4,
            ErrorCells = 5,
            HiddenRows = 6,
            OtherSheets = 7,
            PasswordColumns = 8,
            HeaderWordDropped = true,
        };

        var desired = GroupSyncDesired.FromList(
            [new GroupSyncListRow(ListLookupStatus.Found, [_s.Item(Company.JanKowalski)], [])], entries, lookupCompleted: true);

        Assert.Equal(28, desired.Gaps.LeftOut);
        Assert.Equal(0, desired.Gaps.Unresolved);
        Assert.True(desired.Gaps.Any);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task A_lookup_that_did_not_run_to_the_end_is_incomplete(bool completed, int missingRows)
    {
        var (rows, entries) = await _s.LookupAsync("jan.kowalski\nmalgorzata.wojcik");
        rows = [.. rows.Take(rows.Count - missingRows)];

        var desired = GroupSyncDesired.FromList(rows, entries, completed);
        var comparison = await _s.CompareAsync(Company.GroupIt, desired);

        Assert.False(desired.IsComplete);
        Assert.Equal(GroupSyncRemovalState.Blocked, comparison.Removal);
    }

    // ------------------------------------------------------------------ removal state

    [Fact]
    public async Task No_object_at_all_blocks_removing()
    {
        var nothing = await _s.CompareAsync(Company.GroupIt, GroupSyncDesired.FromQuery([]));
        var itself = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.GroupIt), ExtractionObjectTypes.Groups);
        var (rows, entries) = await _s.LookupAsync("hasło\nZima@2026\njan.kowalski");
        var passwords = await _s.CompareAsync(Company.GroupIt, GroupSyncDesired.FromList(rows, entries, lookupCompleted: true));

        Assert.Equal(GroupSyncRemovalState.Blocked, nothing.Removal);
        Assert.Equal(GroupSyncRemovalState.Blocked, itself.Removal);
        Assert.Equal(GroupSyncRemovalState.Blocked, passwords.Removal);
        Assert.Equal(2, nothing.Remove.Count);
    }

    [Fact]
    public async Task Gaps_need_an_acknowledgement_and_a_full_source_does_not()
    {
        var (rows, entries) = await _s.LookupAsync("jan.kowalski\nnikt");

        var withGaps = await _s.CompareAsync(Company.GroupIt, GroupSyncDesired.FromList(rows, entries, lookupCompleted: true));
        var full = await _s.CompareAsync(Company.GroupIt, _s.Wanted(Company.JanKowalski));

        Assert.Equal(GroupSyncRemovalState.NeedsAcknowledgement, withGaps.Removal);
        Assert.Equal(1, withGaps.Gaps.NotFound);
        Assert.Equal(GroupSyncRemovalState.Available, full.Removal);
    }

    [Fact]
    public async Task Types_must_be_known()
    {
        var target = await _s.TargetAsync(Company.GroupIt);

        Assert.Throws<ArgumentException>(
            () => GroupSyncComparer.Compare(target, [], _s.Wanted(), ExtractionObjectTypes.None, Session.Info));
    }

    [Fact]
    public async Task Texts_name_no_value_and_no_dn()
    {
        _s.AddMember(Company.GroupIt, Company.GroupSales);
        var target = await _s.TargetAsync(Company.GroupIt);
        var members = await _s.MembersAsync(target);
        var (rows, entries) = await _s.LookupAsync("Małgorzata Wójcik\nnikt");
        var desired = GroupSyncDesired.FromList(rows, entries, lookupCompleted: true);
        var comparison = GroupSyncComparer.Compare(target, members, desired, ExtractionObjectTypes.Users, Session.Info);

        var texts = new[] { target.ToString(), target.Privilege.ToString(), desired.ToString(), comparison.ToString(), desired.Gaps.ToString() }
            .Concat(members.Select(m => m.ToString()))
            .Concat(rows.Select(r => r.ToString()))
            .ToList();

        Assert.All(texts, text => Assert.DoesNotContain("DC=", text, StringComparison.OrdinalIgnoreCase));
        Assert.All(texts, text => Assert.DoesNotContain("Kowalski", text, StringComparison.OrdinalIgnoreCase));
        Assert.All(texts, text => Assert.DoesNotContain("GG_", text, StringComparison.OrdinalIgnoreCase));
        Assert.All(texts, text => Assert.DoesNotContain("Wójcik", text, StringComparison.OrdinalIgnoreCase));
    }
}
