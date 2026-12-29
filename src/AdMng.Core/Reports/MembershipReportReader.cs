using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Reports;

/// <summary>
/// Every group of several users, directly, through nesting and through the primary group, with the shortest path to each
/// (docs/dev/p4-reports.md 3.3). The accounts and then the groups above them are read by DN in batches, each group once
/// for all accounts, so there is no query per account and no chain matching rule. Only the domain of the session is read.
/// Nothing is written and nothing is kept.
/// </summary>
public static class MembershipReportReader
{
    /// <summary>The largest number of accounts of one report.</summary>
    public const int MaxAccounts = 200;

    private static readonly string[] AccountAttributes =
        [Attr.ObjectClass, Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.PrimaryGroupId, Attr.MemberOf, Attr.UserAccountControl];

    private static readonly string[] GroupAttributes =
        [Attr.ObjectClass, Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.GroupType, Attr.MemberOf];

    /// <summary>The report of the users named by <paramref name="accountDns"/> (in this order, duplicates once).</summary>
    /// <param name="reader">The session.</param>
    /// <param name="accountDns">At most <see cref="MaxAccounts"/> different DNs. What is no user is counted as left out.</param>
    /// <param name="pageSize">LDAP page size of the primary group search (the reads by DN use their own).</param>
    /// <param name="progress">The number of accounts and groups read so far.</param>
    /// <param name="cancellationToken">Stops the read; there is no result then (a partial report is a wrong one).</param>
    /// <exception cref="ArgumentException">Refused before any search: more than <see cref="MaxAccounts"/> accounts.</exception>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<MembershipReport> ReadAsync(
        IDirectoryReader reader, IReadOnlyCollection<string> accountDns, int pageSize, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(accountDns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        var asked = accountDns.DistinctBy(DistinguishedName.KeyOf).ToList();
        if (asked.Count > MaxAccounts)
        {
            throw new ArgumentException($"A report takes at most {MaxAccounts} accounts.", nameof(accountDns));
        }

        var accounts = await ReadAccountsAsync(reader, asked, cancellationToken).ConfigureAwait(false);
        progress?.Report(accounts.Count);
        var groups = new Dictionary<string, DirectoryObject>(StringComparer.Ordinal);
        var missingPrimaryGroups = await ReadPrimaryGroupsAsync(reader, accounts, groups, pageSize, cancellationToken).ConfigureAwait(false);
        var notRead = await ReadGroupsAsync(reader, accounts, groups, progress, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return Build(accounts, groups.Values, asked.Count - accounts.Count, missingPrimaryGroups + notRead);
    }

    /// <summary>The users among the names asked for, in that order, with all their <c>memberOf</c> values.</summary>
    private static async Task<List<DirectoryObject>> ReadAccountsAsync(
        IDirectoryReader reader, List<string> asked, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, DirectoryObject>(StringComparer.Ordinal);
        foreach (var batch in asked.Where(IsSearchable).Chunk(DistinguishedNameBatch.Size))
        {
            var search = DistinguishedNameBatch.Search(reader, batch, AccountAttributes);
            await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (BasketItem.TypeOf(obj.Kind) == ExtractionObjectTypes.Users)
                {
                    found[DistinguishedName.KeyOf(obj.DistinguishedName)] = obj;
                }
            }
        }

        var accounts = new List<DirectoryObject>(found.Count);
        foreach (var dn in asked)
        {
            if (found.TryGetValue(DistinguishedName.KeyOf(dn), out var account))
            {
                accounts.Add(await PrivilegedAccessScanner.CompleteMemberOfAsync(reader, account, cancellationToken).ConfigureAwait(false));
            }
        }

        return accounts;
    }

    /// <summary>Reads the primary groups (one search by their SIDs) into <paramref name="groups"/>; returns how many were not found.</summary>
    private static async Task<int> ReadPrimaryGroupsAsync(
        IDirectoryReader reader,
        List<DirectoryObject> accounts,
        Dictionary<string, DirectoryObject> groups,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var sids = accounts.Select(PrimaryGroupSidOf).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in sids.Chunk(DistinguishedNameBatch.Size))
        {
            var search = new DirectorySearch
            {
                BaseDn = reader.Info.DefaultNamingContext,
                Scope = SearchScope.Subtree,
                Filter = LdapFilter.And(
                    ObjectKind.Group.ToLdapFilter(),
                    LdapFilter.Or(chunk.Select(sid => LdapFilter.EqualBinary(Attr.ObjectSid, AdConvert.SidToBytes(sid))))),
                Attributes = GroupAttributes,
                PageSize = pageSize,
            };
            await foreach (var group in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                groups[DistinguishedName.KeyOf(group.DistinguishedName)] =
                    await PrivilegedAccessScanner.CompleteMemberOfAsync(reader, group, cancellationToken).ConfigureAwait(false);
                if (group.ObjectSid is { } sid)
                {
                    found.Add(sid);
                }
            }
        }

        return sids.Count - found.Count;
    }

    /// <summary>
    /// Walks upwards: the groups that accounts and the groups read so far point at with <c>memberOf</c>, round by round,
    /// until nothing is new. A DN is asked for once, so a cycle ends. Returns how many DNs the DC did not return.
    /// </summary>
    private static async Task<int> ReadGroupsAsync(
        IDirectoryReader reader,
        List<DirectoryObject> accounts,
        Dictionary<string, DirectoryObject> groups,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        var requested = new HashSet<string>(groups.Keys, StringComparer.Ordinal);
        var next = new List<string>();
        foreach (var obj in accounts.Concat(groups.Values))
        {
            Ask(obj);
        }

        while (next.Count > 0)
        {
            var round = next;
            next = [];
            foreach (var batch in round.Where(IsSearchable).Chunk(DistinguishedNameBatch.Size))
            {
                var search = DistinguishedNameBatch.Search(reader, batch, GroupAttributes);
                await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
                {
                    if (obj.Kind == ObjectKind.Group)
                    {
                        var group = await PrivilegedAccessScanner.CompleteMemberOfAsync(reader, obj, cancellationToken).ConfigureAwait(false);
                        groups[DistinguishedName.KeyOf(group.DistinguishedName)] = group;
                        Ask(group);
                    }
                }

                cancellationToken.ThrowIfCancellationRequested();
                progress?.Report(accounts.Count + groups.Count);
            }
        }

        return requested.Count(key => !groups.ContainsKey(key));

        void Ask(DirectoryObject obj)
        {
            foreach (var dn in obj.GetStrings(Attr.MemberOf))
            {
                if (requested.Add(DistinguishedName.KeyOf(dn)))
                {
                    next.Add(dn);
                }
            }
        }
    }

    private static MembershipReport Build(List<DirectoryObject> accounts, IEnumerable<DirectoryObject> groups, int leftOut, int notRead)
    {
        // Every group read, security and distribution; no Everyone or Authenticated Users (none is read).
        var graph = new GroupGraph(groups);
        var reportGroups = new Dictionary<GroupNode, ReportGroup>();
        var result = new List<ReportAccount>(accounts.Count);
        foreach (var account in accounts)
        {
            var paths = graph.Reach(
                new PrivilegePathStep(account.DistinguishedName, account.Name, PrivilegePathStepKind.Account),
                account.GetStrings(Attr.MemberOf),
                PrimaryGroupSidOf(account),
                includeImplicit: false);
            var memberships = new List<ReportMembership>();
            foreach (var node in paths.Groups)
            {
                var path = paths.PathTo(node);
                memberships.Add(new ReportMembership(GroupOf(node), HowOf(path), path));
            }

            result.Add(new ReportAccount(
                account.DistinguishedName,
                account.Name,
                account.GetString(Attr.SamAccountName),
                account.IsDisabled,
                [.. ByName(memberships, m => m.Group)]));
        }

        return new MembershipReport(result, [.. ByName(reportGroups.Values, g => g)], leftOut, notRead);

        ReportGroup GroupOf(GroupNode node)
        {
            if (!reportGroups.TryGetValue(node, out var group))
            {
                reportGroups[node] = group = new ReportGroup(
                    node.Dn, node.Name, node.SamAccountName, node.Sid, node.Object.GetInt32(Attr.GroupType) ?? 0);
            }

            return group;
        }
    }

    private static IOrderedEnumerable<T> ByName<T>(IEnumerable<T> items, Func<T, ReportGroup> group) =>
        items.OrderBy(i => group(i).Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(i => group(i).DistinguishedName, StringComparer.Ordinal);

    private static MembershipHow HowOf(IReadOnlyList<PrivilegePathStep> path) => path.Count != 2
        ? MembershipHow.Nested
        : path[1].Kind == PrivilegePathStepKind.PrimaryGroup ? MembershipHow.Primary : MembershipHow.Direct;

    /// <summary>Domain SID of the account and its <c>primaryGroupID</c>; null without them.</summary>
    private static string? PrimaryGroupSidOf(DirectoryObject account) =>
        GroupMembershipReader.DomainSidOf(account.ObjectSid) is { } domain && account.GetInt64(Attr.PrimaryGroupId) is { } rid and > 0 and <= uint.MaxValue
            ? string.Create(CultureInfo.InvariantCulture, $"{domain}-{rid}")
            : null;

    private static bool IsSearchable(string dn) => DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot;
}
