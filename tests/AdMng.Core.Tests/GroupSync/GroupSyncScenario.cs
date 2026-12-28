using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.GroupSync;
using AdMng.Core.PasteList;
using AdMng.Testing;

namespace AdMng.Core.Tests.GroupSync;

/// <summary>The sample company and the steps a window takes: read the group and its members, look a list up, compare.</summary>
internal sealed class GroupSyncScenario
{
    public GroupSyncScenario()
    {
        Company = Builder.AddSampleCompany();
    }

    public FakeDirectoryBuilder Builder { get; } = new(timeProvider: new ManualTimeProvider());

    public SampleCompany Company { get; }

    public FakeDirectorySession Session => Builder.Session;

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public async Task<GroupSyncTarget> TargetAsync(string groupDn)
    {
        var target = await GroupSyncReader.ReadTargetAsync(Session, groupDn, Token);
        return Assert.IsType<GroupSyncTarget>(target);
    }

    public Task<IReadOnlyList<GroupSyncMember>> MembersAsync(GroupSyncTarget target) =>
        GroupSyncReader.ReadMembersAsync(Session, target, pageSize: 500, Token);

    public BasketItem Item(string dn) => BasketItem.From(Session.Snapshot(dn)!)!;

    /// <summary>A desired set of the objects themselves, as a query gives it.</summary>
    public GroupSyncDesired Wanted(params string[] dns) => GroupSyncDesired.FromQuery([.. dns.Select(Item)]);

    public async Task<GroupSyncComparison> CompareAsync(
        string groupDn, GroupSyncDesired desired, ExtractionObjectTypes types = ExtractionObjectTypes.Users)
    {
        var target = await TargetAsync(groupDn);
        var members = await MembersAsync(target);
        return GroupSyncComparer.Compare(target, members, desired, types, Session.Info);
    }

    /// <summary>The list typed in, looked up and turned into rows as the window shows them (nothing checked).</summary>
    public async Task<(IReadOnlyList<GroupSyncListRow> Rows, ListEntries Entries)> LookupAsync(
        string text, ExtractionObjectTypes types = ExtractionObjectTypes.Users, ListContent content = ListContent.Automatic)
    {
        var entries = ListInput.FromClipboard(text).Read();
        var results = (await ListLookup.ReadAsync(
                Session, entries.Entries, new ListLookupOptions { Types = types, Content = content }, Token).ToListAsync(Token))
            .SelectMany(batch => batch)
            .ToDictionary(r => r.Entry);
        var rows = entries.Entries.Select(e =>
        {
            if (!results.TryGetValue(e, out var result))
            {
                return new GroupSyncListRow(null, [], []);
            }

            var candidates = result.Matches.Select(m => m.Item).ToList();
            return new GroupSyncListRow(
                result.Status, result.Status == ListLookupStatus.Found ? candidates : [], candidates);
        }).ToList();
        return (rows, entries);
    }

    public ExtractionRequest Query(
        string baseDn, SearchScope scope = SearchScope.Subtree, ExtractionObjectTypes types = ExtractionObjectTypes.Users) =>
        new()
        {
            Source = new ExtractionSource.Query(baseDn, scope),
            Types = types,
            EnabledOnly = false,
            Columns = [new ExtractionColumn(ExtractionColumnKind.DistinguishedName)],
        };

    public static IReadOnlyList<string> Dns(IEnumerable<BasketItem> items) => [.. items.Select(i => i.DistinguishedName).Order(StringComparer.Ordinal)];

    public static IReadOnlyList<string> Dns(IEnumerable<GroupSyncMember> members) =>
        [.. members.Select(m => m.DistinguishedName).Order(StringComparer.Ordinal)];

    public static IReadOnlyList<string> Ordered(params string[] dns) => [.. dns.Order(StringComparer.Ordinal)];

    /// <summary>The reason of the one left-alone member at <paramref name="dn"/>.</summary>
    public static GroupSyncKeepReason ReasonOf(GroupSyncComparison comparison, string dn) =>
        Assert.Single(comparison.LeftAlone, m => m.DistinguishedName == dn).KeepReason!.Value;

    /// <summary>Makes the DNs members of the group, without any check (they may point anywhere).</summary>
    public void AddMember(string groupDn, params string[] dns) => Builder.AddMembers(groupDn, dns);

    public string AddBuiltinGroup(string name, uint rid, params string[] members) => Builder.AddGroup(
        name,
        Builder.BuiltinDn,
        GroupScope.BuiltinLocal,
        members: members,
        attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = $"S-1-5-32-{rid}" });
}
