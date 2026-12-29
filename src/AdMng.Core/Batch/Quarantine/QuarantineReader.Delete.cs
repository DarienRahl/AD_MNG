using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Computers;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Security;

namespace AdMng.Core.Batch.Quarantine;

// The reads of the delete after quarantine (docs/dev/p3-inactive-delete.md 3).
public sealed partial class QuarantineReader
{
    /// <summary>
    /// The disabled users and computers of the quarantine (sub-OUs included) whose description holds a note of the wizard,
    /// whatever its age, with their child objects and protection. Accounts of <see cref="QuarantineRules.ExclusionOf"/> are
    /// not returned. The accounts are returned in batches after the searches, in the order of the server;
    /// <paramref name="progress"/> gets the number of accounts returned so far.
    /// </summary>
    /// <exception cref="ArgumentException">Refused before any search: the OU cannot be a quarantine (<see cref="QuarantineTarget.IsAllowedDn"/>).</exception>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public IAsyncEnumerable<QuarantineDeleteCandidate> ReadQuarantinedAsync(
        IDirectoryReader reader, QuarantineDeleteCriteria criteria, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        CheckDelete(reader, criteria);
        return ReadQuarantinedCoreAsync(reader, criteria.Normalized(), progress, cancellationToken);
    }

    /// <summary>
    /// The accounts read again, aligned with <paramref name="distinguishedNames"/>: null for an object that is gone, is
    /// outside the OU, is enabled, has no note or is never offered. Compare with <see cref="QuarantineDeleteRules.HasChanged"/>.
    /// </summary>
    public async Task<IReadOnlyList<QuarantineDeleteCandidate?>> ReadQuarantinedByDnAsync(
        IDirectoryReader reader,
        IReadOnlyList<string> distinguishedNames,
        QuarantineDeleteCriteria criteria,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        CheckDelete(reader, criteria);
        criteria = criteria.Normalized();
        var results = new QuarantineDeleteCandidate?[distinguishedNames.Count];
        if (results.Length == 0)
        {
            return results;
        }

        var now = _timeProvider.GetUtcNow();
        var zone = _timeProvider.LocalTimeZone;
        var quarantine = DistinguishedName.Parse(criteria.QuarantineContainerDn);
        var privilegedFilter = await PrivilegedFilterAsync(reader, cancellationToken).ConfigureAwait(false);
        string[] attributes = [.. Attributes, Attr.ObjectGuid];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, results.Length),
            new ParallelOptions { MaxDegreeOfParallelism = ReReadParallelism, CancellationToken = cancellationToken },
            async (index, token) =>
            {
                var found = await reader.GetAsync(distinguishedNames[index], attributes, token).ConfigureAwait(false);
                if (found is null || !found.Dn.IsDescendantOf(quarantine))
                {
                    return;
                }

                var privileged = await MatchesAsync(reader, found.DistinguishedName, privilegedFilter, token).ConfigureAwait(false);
                if (ToCandidate(found, reader.Info, now, zone, privileged) is not { } candidate)
                {
                    return;
                }

                try
                {
                    var children = await ReadChildrenAsync(reader, found.DistinguishedName, criteria.PageSize, [found.Dn], token)
                        .ConfigureAwait(false);
                    results[index] = candidate with { Children = children[found.Dn] };
                }
                catch (DirectoryException ex) when (ex.Kind == DirectoryErrorKind.NoSuchObject)
                {
                    // Deleted meanwhile.
                }
            }).ConfigureAwait(false);

        var present = Enumerable.Range(0, results.Length).Where(i => results[i] is not null).ToList();
        var complete = await WithDeleteProtectionAsync(reader, [.. present.Select(i => results[i]!)], cancellationToken)
            .ConfigureAwait(false);
        for (var i = 0; i < present.Count; i++)
        {
            results[present[i]] = complete[i];
        }

        return results;
    }

    private async IAsyncEnumerable<QuarantineDeleteCandidate> ReadQuarantinedCoreAsync(
        IDirectoryReader reader,
        QuarantineDeleteCriteria criteria,
        IProgress<int>? progress,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var now = _timeProvider.GetUtcNow();
        var zone = _timeProvider.LocalTimeZone;
        var scope = new QuarantineCriteria
        {
            BaseDn = criteria.QuarantineContainerDn,
            Users = true,
            Computers = true,
            PageSize = criteria.PageSize,
        };
        var privileged = await ReadPrivilegedAsync(reader, scope, cancellationToken).ConfigureAwait(false);
        var search = new DirectorySearch
        {
            BaseDn = criteria.QuarantineContainerDn,
            Scope = SearchScope.Subtree,
            Filter = QuarantinedFilter(),
            Attributes = [.. Attributes, Attr.ObjectGuid],
            PageSize = criteria.PageSize,
        };
        var candidates = new List<QuarantineDeleteCandidate>();
        await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var isPrivileged = privileged.Contains(DistinguishedName.KeyOf(found.DistinguishedName));
            if (ToCandidate(found, reader.Info, now, zone, isPrivileged) is { } candidate)
            {
                candidates.Add(candidate);
            }
        }

        if (candidates.Count > 0)
        {
            var children = await ReadChildrenAsync(
                reader,
                criteria.QuarantineContainerDn,
                criteria.PageSize,
                [.. candidates.Select(c => DistinguishedName.Parse(c.DistinguishedName))],
                cancellationToken).ConfigureAwait(false);
            var returned = 0;
            foreach (var batch in candidates.Chunk(ProtectionBatchSize))
            {
                var withChildren = batch.Select(c => c with { Children = children[DistinguishedName.Parse(c.DistinguishedName)] });
                foreach (var complete in await WithDeleteProtectionAsync(reader, [.. withChildren], cancellationToken).ConfigureAwait(false))
                {
                    yield return complete;
                }

                returned += batch.Length;
                progress?.Report(returned);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Users and computers that are disabled and whose description holds the start of the wizard's marker.</summary>
    private static string QuarantinedFilter() => LdapFilter.And(
        LdapFilter.Or(ObjectKind.User.ToLdapFilter(), ComputerReports.ComputersFilter),
        LdapFilter.BitAnd(Attr.UserAccountControl, (long)UserAccountControl.AccountDisable),
        LdapFilter.Contains(Attr.Description, QuarantineNote.MarkerPrefix));

    /// <summary>The candidate of a read object; null when it is not a disabled, noted user or computer that can be listed.</summary>
    private static QuarantineDeleteCandidate? ToCandidate(
        DirectoryObject obj, SessionInfo info, DateTimeOffset now, TimeZoneInfo zone, bool privileged)
    {
        if (obj.Kind is not (ObjectKind.User or ObjectKind.InetOrgPerson or ObjectKind.Computer) || obj.ObjectGuid is not { } guid)
        {
            return null;
        }

        var account = ToAccount(obj, now, zone, privileged);
        if (!account.Control.HasFlag(UserAccountControl.AccountDisable)
            || QuarantineNote.NewestDate(account.Descriptions) is not { } noteDate
            || QuarantineRules.ExclusionOf(account, info) != QuarantineExclusion.None)
        {
            return null;
        }

        return new QuarantineDeleteCandidate { Account = account, ObjectGuid = guid, NoteDate = noteDate, TimeZone = zone };
    }

    /// <summary>
    /// The objects below each of <paramref name="accounts"/>, by one search of <paramref name="baseDn"/> that asks for
    /// <c>objectClass</c> only (no other attribute of a child, so never a BitLocker recovery password). The protection of the
    /// children is read later (<see cref="WithDeleteProtectionAsync"/>).
    /// </summary>
    private static async Task<Dictionary<DistinguishedName, List<QuarantineDeleteChild>>> ReadChildrenAsync(
        IDirectoryReader reader,
        string baseDn,
        int pageSize,
        IReadOnlyList<DistinguishedName> accounts,
        CancellationToken cancellationToken)
    {
        var result = accounts.Distinct().ToDictionary(a => a, _ => new List<QuarantineDeleteChild>());
        var search = new DirectorySearch
        {
            BaseDn = baseDn,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.Present(Attr.ObjectClass),
            Attributes = [Attr.ObjectClass],
            PageSize = pageSize,
        };
        await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var parent = found.Dn.Parent; parent is { IsRoot: false }; parent = parent.Parent)
            {
                if (result.TryGetValue(parent, out var children))
                {
                    children.Add(new QuarantineDeleteChild(found.DistinguishedName, found.Kind, QuarantineProtection.NotProtected));
                }
            }
        }

        return result;
    }

    /// <summary>The candidates with the protection from deletion of each account and each of its child objects.</summary>
    private static async Task<IReadOnlyList<QuarantineDeleteCandidate>> WithDeleteProtectionAsync(
        IDirectoryReader reader, IReadOnlyList<QuarantineDeleteCandidate> candidates, CancellationToken cancellationToken)
    {
        List<string> names = [];
        foreach (var candidate in candidates)
        {
            names.Add(candidate.DistinguishedName);
            names.AddRange(candidate.Children.Select(c => c.DistinguishedName));
        }

        var protections = new List<QuarantineProtection>(names.Count);
        await foreach (var reading in new PermissionOptionReader(reader).ReadAsync(names, cancellationToken).ConfigureAwait(false))
        {
            protections.Add(ProtectionOf(reading.ProtectFromDeletion));
        }

        var result = new List<QuarantineDeleteCandidate>(candidates.Count);
        var next = 0;
        foreach (var candidate in candidates)
        {
            var account = candidate.Account with { Protection = protections[next++] };
            List<QuarantineDeleteChild> children = [];
            foreach (var child in candidate.Children)
            {
                children.Add(child with { Protection = protections[next++] });
            }

            result.Add(candidate with { Account = account, Children = children });
        }

        return result;
    }

    private static void CheckDelete(IDirectoryReader reader, QuarantineDeleteCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (!QuarantineTarget.IsAllowedDn(criteria.QuarantineContainerDn, reader.Info))
        {
            throw new ArgumentException(
                "The quarantine must be an organizational unit or container of the domain, outside OU=Domain Controllers.",
                nameof(criteria));
        }
    }
}
