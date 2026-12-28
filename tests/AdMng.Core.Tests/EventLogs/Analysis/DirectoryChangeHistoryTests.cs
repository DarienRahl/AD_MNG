using AdMng.Core.EventLogs;
using AdMng.Core.EventLogs.Analysis;
using static AdMng.Testing.EventLogs.EventLogSamples;

namespace AdMng.Core.Tests.EventLogs.Analysis;

/// <summary>Account and group changes in the DC logs – query plan, records as changes, evidence (design note e2-dc-history.md).</summary>
public sealed class DirectoryChangeHistoryTests
{
    private const string Accounting = "GG_Ksiegowosc";
    private const string Sales = "GG_Sprzedaz";

    private static readonly string AccountingSid = DomainSid + "-2001";
    private static readonly string SalesSid = DomainSid + "-2002";
    private static readonly string JanDn = "CN=Jan Kowalski,OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test";

    private static readonly HistorySubject Jan = new(HistorySubjectKind.User, Sid(JanKowalski), JanKowalski)
    {
        UserPrincipalName = "jan.kowalski@contoso.test",
        DnsDomain = "contoso.test",
        NetBiosDomain = NetBiosDomain,
    };

    private static readonly HistorySubject AccountingGroup = new(HistorySubjectKind.Group, AccountingSid, Accounting)
    {
        DnsDomain = "contoso.test",
        NetBiosDomain = NetBiosDomain,
    };

    private static DateTimeOffset At(int minutes) => Morning.AddMinutes(minutes);

    private static EventLogRecord Member(int eventId, long id, int minutes, string group, string groupSid, string account, string dc = Dc01) =>
        GroupMemberChanged(dc, eventId, id, At(minutes), group, groupSid, "CN=" + account + ",OU=Pracownicy,DC=contoso,DC=test", Sid(account));

    /// <summary>Changes of Jan Kowalski, one of each event, and records of other accounts.</summary>
    private static List<EventLogRecord> Records() =>
    [
        UserCreated(Dc01, 1, At(1), JanKowalski),
        UserEnabled(Dc01, 2, At(2), JanKowalski),
        PasswordReset(Dc01, 3, At(3), JanKowalski),
        PasswordChanged(Dc02, 4, At(4), JanKowalski, success: false),
        AccountLockedOut(Dc02, 5, At(5), JanKowalski, WawPc001),
        AccountUnlocked(Dc01, 6, At(6), JanKowalski),
        UserDisabled(Dc01, 7, At(7), JanKowalski),
        AccountRenamed(Dc01, 8, At(8), JanKowalski, "j.kowalski", JanKowalski),
        GroupMemberChanged(Dc01, 4728, 9, At(9), Accounting, AccountingSid, JanDn, Sid(JanKowalski)),
        GroupMemberChanged(Dc02, 4729, 10, At(10), Accounting, AccountingSid, null, Sid(JanKowalski), by: LukaszWisniewski),
        UserDeleted(Dc01, 11, At(11), JanKowalski),
        UserDisabled(Dc01, 12, At(12), ZofiaZak),
        Member(4728, 13, 13, Accounting, AccountingSid, ZofiaZak),
        Member(4732, 14, 14, Sales, SalesSid, JanKowalski),
        Member(4757, 15, 15, Sales, SalesSid, LukaszWisniewski),
    ];

    [Theory]
    [InlineData(4720, DirectoryChangeKind.Created)]
    [InlineData(4722, DirectoryChangeKind.Enabled)]
    [InlineData(4723, DirectoryChangeKind.PasswordChanged)]
    [InlineData(4724, DirectoryChangeKind.PasswordReset)]
    [InlineData(4725, DirectoryChangeKind.Disabled)]
    [InlineData(4726, DirectoryChangeKind.Deleted)]
    [InlineData(4740, DirectoryChangeKind.LockedOut)]
    [InlineData(4767, DirectoryChangeKind.Unlocked)]
    [InlineData(4781, DirectoryChangeKind.Renamed)]
    [InlineData(4728, DirectoryChangeKind.MemberAdded)]
    [InlineData(4729, DirectoryChangeKind.MemberRemoved)]
    [InlineData(4732, DirectoryChangeKind.MemberAdded)]
    [InlineData(4733, DirectoryChangeKind.MemberRemoved)]
    [InlineData(4746, DirectoryChangeKind.MemberAdded)]
    [InlineData(4747, DirectoryChangeKind.MemberRemoved)]
    [InlineData(4751, DirectoryChangeKind.MemberAdded)]
    [InlineData(4752, DirectoryChangeKind.MemberRemoved)]
    [InlineData(4756, DirectoryChangeKind.MemberAdded)]
    [InlineData(4757, DirectoryChangeKind.MemberRemoved)]
    [InlineData(4761, DirectoryChangeKind.MemberAdded)]
    [InlineData(4762, DirectoryChangeKind.MemberRemoved)]
    public void Read_EveryEventIdHasItsKind(int eventId, DirectoryChangeKind kind)
    {
        EventLogRecord record = eventId switch
        {
            4720 => UserCreated(Dc01, 1, Morning, JanKowalski),
            4722 => UserEnabled(Dc01, 1, Morning, JanKowalski),
            4723 => PasswordChanged(Dc01, 1, Morning, JanKowalski),
            4724 => PasswordReset(Dc01, 1, Morning, JanKowalski),
            4725 => UserDisabled(Dc01, 1, Morning, JanKowalski),
            4726 => UserDeleted(Dc01, 1, Morning, JanKowalski),
            4740 => AccountLockedOut(Dc01, 1, Morning, JanKowalski, WawPc001),
            4767 => AccountUnlocked(Dc01, 1, Morning, JanKowalski),
            4781 => AccountRenamed(Dc01, 1, Morning, JanKowalski, "j.kowalski", JanKowalski),
            _ => GroupMemberChanged(Dc01, eventId, 1, Morning, Accounting, AccountingSid, JanDn, Sid(JanKowalski)),
        };

        var change = Assert.Single(DirectoryChangeHistory.Read([record], Jan));

        Assert.Equal((kind, eventId, "dc01.contoso.test", true), (change.Kind, change.EventId, change.DomainController, change.Succeeded));
        Assert.Equal(new EventRecordRef(Dc01, 1), change.Record);
        Assert.Equal(eventId is 4728 or 4729 or 4732 or 4733 or 4746 or 4747 or 4751 or 4752 or 4756 or 4757 or 4761 or 4762,
            DirectoryChangeHistory.MemberEventIds.Contains(eventId));
    }

    [Fact]
    public void Read_ActorsNamesAndDetails_NewestFirst()
    {
        var changes = DirectoryChangeHistory.Read(Records(), Jan);

        Assert.Equal([4732, 4726, 4729, 4728, 4781, 4725, 4767, 4740, 4723, 4724, 4722, 4720], changes.Select(c => c.EventId));
        Assert.Equal(changes.OrderByDescending(c => c.Time).Select(c => c.Record), changes.Select(c => c.Record));

        var created = changes.Single(c => c.Kind == DirectoryChangeKind.Created);
        Assert.Equal((@"CONTOSO\zofia.zak", Sid(ZofiaZak), @"CONTOSO\jan.kowalski", Sid(JanKowalski)),
            (created.ActorName, created.ActorSid, created.TargetName, created.TargetSid));

        var failedChange = changes.Single(c => c.Kind == DirectoryChangeKind.PasswordChanged);
        Assert.False(failedChange.Succeeded);
        Assert.Equal((@"CONTOSO\jan.kowalski", "dc02.contoso.test"), (failedChange.ActorName, failedChange.DomainController));

        var lockout = changes.Single(c => c.Kind == DirectoryChangeKind.LockedOut);
        Assert.Equal((WawPc001, "jan.kowalski", @"CONTOSO\DC02$", "S-1-5-18"), (lockout.CallerComputer, lockout.TargetName, lockout.ActorName, lockout.ActorSid));

        var renamed = changes.Single(c => c.Kind == DirectoryChangeKind.Renamed);
        Assert.Equal(("j.kowalski", "jan.kowalski", @"CONTOSO\jan.kowalski"), (renamed.OldName, renamed.NewName, renamed.TargetName));

        var added = changes.Single(c => c.EventId == 4728);
        Assert.Equal((@"CONTOSO\GG_Ksiegowosc", AccountingSid, JanDn, Sid(JanKowalski)), (added.TargetName, added.TargetSid, added.MemberDn, added.MemberSid));
        var removed = changes.Single(c => c.EventId == 4729);
        Assert.Equal((null, Sid(JanKowalski), @"CONTOSO\lukasz.wisniewski"), (removed.MemberDn, removed.MemberSid, removed.ActorName));
    }

    [Fact]
    public void Read_DropsOtherSubjectsAndDuplicates_AGroupOnlyItsMembers()
    {
        var records = Records();

        var group = DirectoryChangeHistory.Read([.. records, .. records], AccountingGroup);

        Assert.Equal([13L, 10, 9], group.Select(c => c.Record.RecordId));
        Assert.Equal([Sid(ZofiaZak), Sid(JanKowalski), Sid(JanKowalski)], group.Select(c => c.MemberSid));
        Assert.All(group, c => Assert.True(c.Kind is DirectoryChangeKind.MemberAdded or DirectoryChangeKind.MemberRemoved));
        Assert.Equal(12, DirectoryChangeHistory.Read([.. records, .. records], Jan).Count);

        // A change of the group's own account (4720…4781 with its SID) is not a membership change.
        var renamedGroup = AccountRenamed(Dc01, 99, At(20), "nobody", Accounting, "GG_Finanse");
        Assert.Empty(DirectoryChangeHistory.Read([renamedGroup], AccountingGroup with { Sid = Sid("nobody") }));
    }

    [Fact]
    public void Queries_UserBySidAndMemberSid_GroupByTargetSid()
    {
        var to = Morning.AddDays(1);

        var user = DirectoryChangeHistory.Queries(Jan with { Sid = " " + Jan.Sid.ToLowerInvariant() + " " }, Morning, to);
        var group = DirectoryChangeHistory.Queries(AccountingGroup, Morning, to);

        Assert.Equal(2, user.Count);
        Assert.Equal([4720, 4722, 4723, 4724, 4725, 4726, 4740, 4767, 4781], user[0].EventIds);
        Assert.Equal(("TargetSid", Sid(JanKowalski)), (user[0].Data[0].Name, Assert.Single(user[0].Data[0].Values)));
        Assert.Equal([4728, 4729, 4732, 4733, 4746, 4747, 4751, 4752, 4756, 4757, 4761, 4762], user[1].EventIds);
        Assert.Equal(("MemberSid", Sid(JanKowalski)), (user[1].Data[0].Name, Assert.Single(user[1].Data[0].Values)));
        var members = Assert.Single(group);
        Assert.Equal(DirectoryChangeHistory.MemberEventIds, members.EventIds);
        Assert.Equal(("TargetSid", AccountingSid), (members.Data[0].Name, Assert.Single(members.Data[0].Values)));
        Assert.All(user.Concat(group), q =>
        {
            Assert.Equal(("Security", (DateTimeOffset?)Morning, (DateTimeOffset?)to, (EventAuditOutcome?)null, true), (q.Channel, q.From, q.To, q.Outcome, q.NewestFirst));
            Assert.Contains("TimeCreated", EventQueryXml.Build(q), StringComparison.Ordinal);
        });
        Assert.Throws<ArgumentException>(() => DirectoryChangeHistory.Queries(Jan, Morning, Morning.AddMinutes(-1)));
        Assert.Throws<ArgumentException>(() => DirectoryChangeHistory.Queries(Jan with { Sid = " " }, Morning, to));
        Assert.Throws<ArgumentException>(() => DirectoryChangeHistory.Queries(Jan with { Sid = "S-1-'\"" }, Morning, to));
    }

    [Fact]
    public void Queries_SelectExactlyTheSubjectsRecords()
    {
        var records = Records();

        static long[] Read(HistorySubject subject, List<EventLogRecord> log) =>
        [
            .. DirectoryChangeHistory.Queries(subject, Morning, Morning.AddDays(1))
                .SelectMany(q => EventLogMatcher.Apply(q, log)).Select(r => r.RecordId).Distinct().Order(),
        ];

        Assert.Equal([1L, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 14], Read(Jan, records));
        Assert.Equal([9L, 10, 13], Read(AccountingGroup, records));
    }

    [Fact]
    public void ProbesAndEvidence_SeenOrCannotTell_PerDcAndSubcategory()
    {
        EventLogRecord[] records =
        [
            UserDisabled(Dc01, 1, At(1), ZofiaZak),
            Member(4732, 2, 2, Sales, SalesSid, LukaszWisniewski, Dc02),
            CredentialValidation(Dc02, 3, At(3), ZofiaZak, KrkLt001),
        ];
        var to = Morning.AddDays(1);

        var evidence = DirectoryChangeHistory.Evidence(HistorySubjectKind.User, records, [Dc01, Dc02, "dc01.contoso.test."]);
        var probes = DirectoryChangeHistory.Probes(HistorySubjectKind.User, records, Morning, to, [Dc01, Dc02, "DC03.contoso.test"]);

        Assert.Equal(
            [
                (Dc01, "UserAccountManagement", true), (Dc01, "SecurityGroupManagement", false), (Dc01, "DistributionGroupManagement", false),
                (Dc02, "UserAccountManagement", false), (Dc02, "SecurityGroupManagement", true), (Dc02, "DistributionGroupManagement", false),
            ],
            evidence.Select(e => (e.Host, e.Subcategory.Id, e.Seen)));
        Assert.EndsWith("cannot tell", evidence[1].ToString(), StringComparison.Ordinal);

        Assert.Equal([Dc01, Dc02, "DC03.contoso.test"], probes.Select(p => p.Host));
        Assert.Equal(["SecurityGroupManagement", "DistributionGroupManagement"], probes[0].Subcategories.Select(s => s.Id));
        Assert.Equal(["UserAccountManagement", "DistributionGroupManagement"], probes[1].Subcategories.Select(s => s.Id));
        Assert.Equal(3, probes[2].Queries.Count);
        Assert.All(probes.SelectMany(p => p.Queries), q =>
        {
            Assert.Equal(((int?)1, (DateTimeOffset?)Morning, (DateTimeOffset?)to), (q.MaxRecords, q.From, q.To));
            Assert.Empty(q.Data);
            EventQueryXml.Build(q);
        });
        Assert.Equal([4746, 4747, 4751, 4752, 4761, 4762], probes[0].Queries[1].EventIds);
        Assert.Throws<ArgumentException>(() => DirectoryChangeHistory.Probes(HistorySubjectKind.User, records, to, Morning, [Dc01]));

        // A group history needs the group management subcategories only; a DC with all seen needs no probe.
        Assert.Equal(["SecurityGroupManagement", "DistributionGroupManagement"],
            DirectoryChangeHistory.Subcategories(HistorySubjectKind.Group).Select(s => s.Id));
        EventLogRecord[] all =
        [
            Member(4728, 4, 4, Sales, SalesSid, LukaszWisniewski),
            Member(4747, 5, 5, Sales, SalesSid, LukaszWisniewski),
        ];
        Assert.Empty(DirectoryChangeHistory.Probes(HistorySubjectKind.Group, all, Morning, to, [Dc01]));
    }

    [Fact]
    public void EventIds_AreTheThreeSubcategoriesEvents()
    {
        var all = DirectoryChangeHistory.Subcategories(HistorySubjectKind.User).SelectMany(DirectoryChangeHistory.EventIdsOf).Order();

        Assert.Equal(DirectoryChangeHistory.AccountEventIds.Concat(DirectoryChangeHistory.MemberEventIds).Order(), all);
    }

    [Fact]
    public void ToString_HoldsNoDirectoryValue()
    {
        var change = DirectoryChangeHistory.Read(Records(), Jan)[0];
        var probe = DirectoryChangeHistory.Probes(HistorySubjectKind.User, [], Morning, At(1), [Dc01])[0];
        var evidence = DirectoryChangeHistory.Evidence(HistorySubjectKind.User, [], [Dc01])[0];

        foreach (var text in new[] { change.ToString(), Jan.ToString(), AccountingGroup.ToString(), probe.ToString(), evidence.ToString() })
        {
            Assert.DoesNotContain("kowalski", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("contoso", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("S-1-5", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Ksiegowosc", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
