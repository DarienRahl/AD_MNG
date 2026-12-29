using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Computers;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Reports;
using AdMng.Core.Security;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>
/// The reads of the inactive accounts wizard (docs/dev/p3-inactive-wizard.md 3): the privileged accounts of the scope, the
/// inactive accounts (one paged search, or one per batch of names handed over, streamed) and their protection from
/// accidental deletion, all on the window's DC. Never offered accounts (<see cref="QuarantineRules.ExclusionOf"/>) and
/// objects in the quarantine OU are not returned. Nothing is kept after the read. The reads of the delete after quarantine
/// are in <c>QuarantineReader.Delete.cs</c>.
/// </summary>
public sealed partial class QuarantineReader
{
    /// <summary>Candidates whose protection is read together.</summary>
    public const int ProtectionBatchSize = 100;

    /// <summary>Accounts read again at the same time.</summary>
    private const int ReReadParallelism = 4;

    private readonly TimeProvider _timeProvider;

    public QuarantineReader(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        _timeProvider = timeProvider;
    }

    /// <summary>The attributes read for each candidate.</summary>
    public static IReadOnlyList<string> Attributes { get; } =
    [
        Attr.ObjectClass, Attr.Name, Attr.DisplayName, Attr.SamAccountName, Attr.UserPrincipalName, Attr.ObjectSid,
        Attr.UserAccountControl, Attr.AdminCount, Attr.IsCriticalSystemObject, Attr.PrimaryGroupId, Attr.ServicePrincipalName,
        Attr.PwdLastSet, Attr.LastLogonTimestamp, Attr.WhenCreated, Attr.Description, Attr.OperatingSystem,
    ];

    /// <summary>
    /// The inactive accounts of the scope, in the order of the server. <paramref name="progress"/> gets the number of
    /// accounts returned so far.
    /// </summary>
    /// <exception cref="ArgumentException">Refused before any search: no type, a base-only scope, or a base outside the domain.</exception>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public IAsyncEnumerable<QuarantineAccount> ReadAsync(
        IDirectoryReader reader, QuarantineCriteria criteria, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        Check(reader, criteria);
        return ReadCoreAsync(reader, criteria.Normalized(), progress, cancellationToken);
    }

    /// <summary>
    /// The accounts read again before the plan, aligned with <paramref name="distinguishedNames"/>: null for an object that
    /// is gone, is of another type, is in the quarantine OU or is never offered. The activity filter is not applied - compare
    /// with <see cref="QuarantineRules.Compare"/>.
    /// </summary>
    public async Task<IReadOnlyList<QuarantineAccount?>> ReadByDnAsync(
        IDirectoryReader reader,
        IReadOnlyList<string> distinguishedNames,
        QuarantineCriteria criteria,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        Check(reader, criteria);
        criteria = criteria.Normalized();
        var results = new QuarantineAccount?[distinguishedNames.Count];
        if (results.Length == 0)
        {
            return results;
        }

        var now = _timeProvider.GetUtcNow();
        var zone = _timeProvider.LocalTimeZone;
        var privilegedFilter = await PrivilegedFilterAsync(reader, cancellationToken).ConfigureAwait(false);
        var quarantine = Quarantine(criteria);
        await Parallel.ForEachAsync(
            Enumerable.Range(0, results.Length),
            new ParallelOptions { MaxDegreeOfParallelism = ReReadParallelism, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                var found = await reader.GetAsync(distinguishedNames[index], Attributes, token).ConfigureAwait(false);
                if (found is null || !IsWanted(found, criteria) || IsInside(found, quarantine))
                {
                    return;
                }

                var privileged = await MatchesAsync(reader, found.DistinguishedName, privilegedFilter, token).ConfigureAwait(false);
                var account = ToAccount(found, now, zone, privileged);
                if (QuarantineRules.ExclusionOf(account, reader.Info) == QuarantineExclusion.None)
                {
                    results[index] = account;
                }
            }).ConfigureAwait(false);

        var present = Enumerable.Range(0, results.Length).Where(i => results[i] is not null).ToList();
        var withProtection = await WithProtectionAsync(reader, [.. present.Select(i => results[i]!)], cancellationToken)
            .ConfigureAwait(false);
        for (var i = 0; i < present.Count; i++)
        {
            results[present[i]] = withProtection[i];
        }

        return results;
    }

    private async IAsyncEnumerable<QuarantineAccount> ReadCoreAsync(
        IDirectoryReader reader,
        QuarantineCriteria criteria,
        IProgress<int>? progress,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var zone = _timeProvider.LocalTimeZone;
        var privileged = await ReadPrivilegedAsync(reader, criteria, cancellationToken).ConfigureAwait(false);
        var quarantine = Quarantine(criteria);
        var batch = new List<QuarantineAccount>(ProtectionBatchSize);
        var returned = 0;
        await foreach (var found in SearchCandidatesAsync(reader, criteria, now, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsInside(found, quarantine))
            {
                continue;
            }

            var account = ToAccount(found, now, zone, privileged.Contains(DistinguishedName.KeyOf(found.DistinguishedName)));
            if (QuarantineRules.ExclusionOf(account, reader.Info) != QuarantineExclusion.None)
            {
                continue;
            }

            batch.Add(account);
            if (batch.Count < ProtectionBatchSize)
            {
                continue;
            }

            foreach (var complete in await WithProtectionAsync(reader, batch, cancellationToken).ConfigureAwait(false))
            {
                yield return complete;
            }

            returned += batch.Count;
            progress?.Report(returned);
            batch.Clear();
        }

        if (batch.Count > 0)
        {
            foreach (var complete in await WithProtectionAsync(reader, batch, cancellationToken).ConfigureAwait(false))
            {
                yield return complete;
            }

            progress?.Report(returned + batch.Count);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// The candidate search of the scope. With <see cref="QuarantineCriteria.OnlyDistinguishedNames"/> it is run once per
    /// <see cref="DistinguishedNameBatch.Size"/> names, each name once, with the names added to the candidate filter.
    /// </summary>
    private static async IAsyncEnumerable<DirectoryObject> SearchCandidatesAsync(
        IDirectoryReader reader,
        QuarantineCriteria criteria,
        DateTimeOffset now,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var candidates = CandidateFilter(criteria, now);
        var filters = criteria.OnlyDistinguishedNames is not { } only
            ? [candidates]
            : only
                .Where(n => DistinguishedName.TryParse(n, out var dn) && !dn.IsRoot)
                .DistinctBy(DistinguishedName.KeyOf)
                .Chunk(DistinguishedNameBatch.Size)
                .Select(chunk => LdapFilter.And(candidates, LdapFilter.Or(chunk.Select(n => LdapFilter.Equal(Attr.DistinguishedName, n)))))
                .ToList();
        foreach (var filter in filters)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var search = new DirectorySearch
            {
                BaseDn = criteria.BaseDn,
                Scope = criteria.Scope,
                Filter = filter,
                Attributes = Attributes,
                PageSize = criteria.PageSize,
            };
            await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                yield return found;
            }
        }
    }

    /// <summary>The filter of the candidate search: the types, the inactivity rule and, unless asked for, enabled accounts only.</summary>
    internal static string CandidateFilter(QuarantineCriteria criteria, DateTimeOffset now)
    {
        var cutoff = now.AddDays(-criteria.InactiveDays);
        var activity = LdapFilter.Or(
            LdapFilter.LessOrEqual(Attr.LastLogonTimestamp, AdConvert.ToFileTime(cutoff)),
            LdapFilter.And(
                LdapFilter.NotPresent(Attr.LastLogonTimestamp),
                LdapFilter.LessOrEqual(Attr.WhenCreated, AdConvert.ToGeneralizedTime(cutoff))));
        var enabled = criteria.IncludeDisabled
            ? null
            : LdapFilter.Not(LdapFilter.BitAnd(Attr.UserAccountControl, (long)UserAccountControl.AccountDisable));
        return LdapFilter.And(TypeFilter(criteria), activity, enabled);
    }

    private static string TypeFilter(QuarantineCriteria criteria) => LdapFilter.Or(
        criteria.Users ? ObjectKind.User.ToLdapFilter() : null,
        criteria.Computers ? ComputerReports.ComputersFilter : null);

    private static void Check(IDirectoryReader reader, QuarantineCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (!criteria.Users && !criteria.Computers)
        {
            throw new ArgumentException("Choose users, computers or both.", nameof(criteria));
        }

        if (criteria.Scope == SearchScope.Base)
        {
            throw new ArgumentException("The scope is the container with or without the containers below it.", nameof(criteria));
        }

        ReportReads.CheckBase(reader, criteria.BaseDn);
    }

    /// <summary>The DNs (keys) of the privileged accounts of the scope.</summary>
    private static async Task<HashSet<string>> ReadPrivilegedAsync(
        IDirectoryReader reader, QuarantineCriteria criteria, CancellationToken cancellationToken)
    {
        var filter = await PrivilegedFilterAsync(reader, cancellationToken).ConfigureAwait(false);
        var result = new HashSet<string>(StringComparer.Ordinal);
        var search = new DirectorySearch
        {
            BaseDn = criteria.BaseDn,
            Scope = criteria.Scope,
            Filter = LdapFilter.And(TypeFilter(criteria), filter),
            Attributes = [],
            PageSize = criteria.PageSize,
        };
        await foreach (var account in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            result.Add(DistinguishedName.KeyOf(account.DistinguishedName));
        }

        return result;
    }

    /// <summary>adminCount = 1, or a member (nested, or by primary group) of a protected group of the domain.</summary>
    private static async Task<string> PrivilegedFilterAsync(IDirectoryReader reader, CancellationToken cancellationToken)
    {
        var domain = await reader.GetAsync(reader.Info.DefaultNamingContext, [Attr.ObjectSid], cancellationToken).ConfigureAwait(false);
        var groups = new List<string>();
        var rids = new List<uint>(PrivilegedMemberFilters.ProtectedGroupRids);
        await foreach (var group in SearchGroupsAsync(reader, PrivilegedMemberFilters.ProtectedGroupsFilter(domain?.ObjectSid), cancellationToken)
            .ConfigureAwait(false))
        {
            groups.Add(group.DistinguishedName);
        }

        // An account whose primary group is nested in a protected group is a member without appearing in memberOf.
        if (groups.Count > 0)
        {
            await foreach (var nested in SearchGroupsAsync(reader, PrivilegedMemberFilters.NestedGroupsFilter(groups), cancellationToken)
                .ConfigureAwait(false))
            {
                if (AdConvert.GetRid(nested.ObjectSid) is { } rid)
                {
                    rids.Add(rid);
                }
            }
        }

        return PrivilegedMemberFilters.PrivilegedFilter(groups, rids);
    }

    private static IAsyncEnumerable<DirectoryObject> SearchGroupsAsync(
        IDirectoryReader reader, string filter, CancellationToken cancellationToken) =>
        reader.SearchAsync(
            new DirectorySearch
            {
                BaseDn = reader.Info.DefaultNamingContext,
                Scope = SearchScope.Subtree,
                Filter = filter,
                Attributes = [Attr.ObjectSid],
            },
            cancellationToken);

    private static async Task<bool> MatchesAsync(IDirectoryReader reader, string dn, string filter, CancellationToken cancellationToken)
    {
        var search = new DirectorySearch { BaseDn = dn, Scope = SearchScope.Base, Filter = filter, Attributes = [] };
        try
        {
            await foreach (var _ in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                return true;
            }
        }
        catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
        {
            // Deleted meanwhile: the protection read finds it gone too.
        }

        return false;
    }

    private static async Task<IReadOnlyList<QuarantineAccount>> WithProtectionAsync(
        IDirectoryReader reader, IReadOnlyList<QuarantineAccount> accounts, CancellationToken cancellationToken)
    {
        var result = new List<QuarantineAccount>(accounts.Count);
        var permissions = new PermissionOptionReader(reader);
        var names = accounts.Select(a => a.DistinguishedName).ToList();
        await foreach (var reading in permissions.ReadAsync(names, cancellationToken).ConfigureAwait(false))
        {
            result.Add(accounts[result.Count] with { Protection = ProtectionOf(reading.ProtectFromDeletion) });
        }

        return result;
    }

    /// <summary>Any entry of the protection on the object counts: an object that is partly protected is treated as protected.</summary>
    internal static QuarantineProtection ProtectionOf(PermissionOptionValue value) => value.State switch
    {
        PermissionOptionState.On or PermissionOptionState.Partial => QuarantineProtection.Protected,
        // The object's own entries are there, the parent's could not be read.
        PermissionOptionState.Unreadable when value.Reason == PermissionOptionReason.ParentNotReadable => QuarantineProtection.Protected,
        PermissionOptionState.Unreadable => QuarantineProtection.Unreadable,
        _ => QuarantineProtection.NotProtected,
    };

    private static QuarantineAccount ToAccount(DirectoryObject obj, DateTimeOffset now, TimeZoneInfo zone, bool privileged) => new()
    {
        DistinguishedName = obj.DistinguishedName,
        Name = obj.Name,
        DisplayName = obj.GetString(Attr.DisplayName),
        SamAccountName = obj.GetString(Attr.SamAccountName),
        UserPrincipalName = obj.GetString(Attr.UserPrincipalName),
        Kind = obj.Kind,
        ObjectSid = obj.ObjectSid,
        Control = (UserAccountControl)(obj.GetInt32(Attr.UserAccountControl) ?? 0),
        Status = AccountStatus.Evaluate(obj, now, zone),
        Descriptions = obj.GetStrings(Attr.Description),
        OperatingSystem = obj.GetString(Attr.OperatingSystem),
        ServicePrincipalNames = obj.GetStrings(Attr.ServicePrincipalName),
        PrimaryGroupId = obj.GetInt64(Attr.PrimaryGroupId) is { } rid ? (uint)rid : null,
        IsCriticalSystemObject = obj.GetBoolean(Attr.IsCriticalSystemObject) == true,
        IsPrivileged = privileged || obj.IsProtectedByAdminSdHolder,
    };

    private static bool IsWanted(DirectoryObject obj, QuarantineCriteria criteria) => obj.Kind switch
    {
        ObjectKind.User or ObjectKind.InetOrgPerson => criteria.Users,
        ObjectKind.Computer => criteria.Computers,
        _ => false,
    };

    private static DistinguishedName? Quarantine(QuarantineCriteria criteria) =>
        DistinguishedName.TryParse(criteria.QuarantineContainerDn, out var dn) && !dn.IsRoot ? dn : null;

    private static bool IsInside(DirectoryObject obj, DistinguishedName? container) =>
        container is not null && obj.Dn.IsDescendantOf(container);
}
