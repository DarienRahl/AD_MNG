using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Copying;

/// <summary>
/// Reads the source and the targets of <em>copy memberships</em> (docs/dev/p3-wizards.md 6): memory only, reads only, on the
/// window's DC.
/// </summary>
public interface IMembershipCopyReader
{
    /// <summary>
    /// The account whose memberships are copied. An account that cannot be copied (absent, not a user or computer) is a source
    /// with an error issue (<see cref="MembershipSource.CanCopy"/>), not an exception. Groups of other domains cannot be read
    /// here and are counted in a warning.
    /// </summary>
    /// <exception cref="DirectoryException">A read failed.</exception>
    Task<MembershipSource> ReadSourceAsync(IDirectoryReader reader, string distinguishedName, CancellationToken cancellationToken);

    /// <summary>
    /// The accounts to add to groups, in the order given, each once. One that does not exist or is no user, inetOrgPerson or
    /// computer has an error issue (<see cref="MembershipTarget.CanReceive"/>).
    /// </summary>
    /// <exception cref="DirectoryException">A read failed.</exception>
    Task<IReadOnlyList<MembershipTarget>> ReadTargetsAsync(
        IDirectoryReader reader, IReadOnlyList<string> distinguishedNames, CancellationToken cancellationToken);
}

/// <summary>The default <see cref="IMembershipCopyReader"/>. Stateless.</summary>
public sealed class MembershipCopyReader : IMembershipCopyReader
{
    private static readonly string[] AccountAttributes =
    [
        Attr.ObjectClass, Attr.Name, Attr.SamAccountName, Attr.SamAccountType, Attr.ObjectSid, Attr.UserAccountControl,
        Attr.PrimaryGroupId,
    ];

    private static readonly string[] TargetAttributes = [.. AccountAttributes, Attr.MemberOf];

    public async Task<MembershipSource> ReadSourceAsync(IDirectoryReader reader, string distinguishedName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        var entry = await reader.GetAsync(distinguishedName, AccountAttributes, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return new MembershipSource { DistinguishedName = distinguishedName, Issues = [NotFound()] };
        }

        if (!IsAccount(entry))
        {
            return new MembershipSource { DistinguishedName = entry.DistinguishedName, Kind = entry.Kind, Name = entry.Name, Issues = [NotAccount()] };
        }

        var memberships = await GroupMembershipReader.ReadAsync(reader, entry, cancellationToken).ConfigureAwait(false);
        var notCopied = new List<UserCopyGroup>();
        if (memberships.Primary is { } primary)
        {
            notCopied.Add(primary);
        }

        if (memberships.IsDomainUsersMember && memberships.DomainUsers is { } domainUsers)
        {
            notCopied.Add(domainUsers);
        }

        var issues = new List<ValidationIssue>();
        if (memberships.Unread > 0)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Warning, UserCopyIssueCodes.GroupNotRead, "Groups of the source cannot be read.")
            {
                Arguments = [memberships.Unread.ToString(CultureInfo.InvariantCulture)],
            });
        }

        return new MembershipSource
        {
            DistinguishedName = entry.DistinguishedName,
            Kind = entry.Kind,
            Name = entry.Name,
            SamAccountName = entry.GetString(Attr.SamAccountName),
            Groups = memberships.Groups,
            NotCopied = notCopied,
            Issues = issues,
        };
    }

    public async Task<IReadOnlyList<MembershipTarget>> ReadTargetsAsync(
        IDirectoryReader reader, IReadOnlyList<string> distinguishedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        var wanted = distinguishedNames.DistinctBy(DistinguishedName.KeyOf, StringComparer.Ordinal).ToList();
        var found = new Dictionary<string, DirectoryObject>(StringComparer.Ordinal);
        foreach (var chunk in wanted.Where(IsSearchable).Chunk(DistinguishedNameBatch.Size))
        {
            await foreach (var entry in reader.SearchAsync(DistinguishedNameBatch.Search(reader, chunk, TargetAttributes), cancellationToken)
                               .ConfigureAwait(false))
            {
                found[DistinguishedName.KeyOf(entry.DistinguishedName)] = entry;
            }
        }

        var targets = new List<MembershipTarget>(wanted.Count);
        foreach (var dn in wanted)
        {
            if (!found.TryGetValue(DistinguishedName.KeyOf(dn), out var entry))
            {
                targets.Add(new MembershipTarget { DistinguishedName = dn, Issues = [NotFound()] });
                continue;
            }

            targets.Add(await ToTargetAsync(reader, entry, cancellationToken).ConfigureAwait(false));
        }

        return targets;
    }

    private static async Task<MembershipTarget> ToTargetAsync(IDirectoryReader reader, DirectoryObject entry, CancellationToken cancellationToken)
    {
        var account = IsAccount(entry);
        var memberOf = entry.GetStrings(Attr.MemberOf);
        if (entry.TryGet(Attr.MemberOf, out var values) && values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase))
        {
            var all = new List<string>();
            await foreach (var value in reader.GetAllValuesAsync(entry.DistinguishedName, Attr.MemberOf, cancellationToken).ConfigureAwait(false))
            {
                all.Add(value);
            }

            memberOf = all;
        }

        return new MembershipTarget
        {
            DistinguishedName = entry.DistinguishedName,
            Kind = entry.Kind,
            Name = entry.Name,
            SamAccountName = entry.GetString(Attr.SamAccountName),
            Sid = entry.ObjectSid,
            PrimaryGroupId = entry.GetInt64(Attr.PrimaryGroupId) is { } rid and > 0 and <= uint.MaxValue ? (uint)rid : null,
            MemberOf = memberOf,
            Issues = account ? [] : [NotAccount()],
        };
    }

    /// <summary>A user, inetOrgPerson or computer: no group, contact, managed service account or trust account.</summary>
    private static bool IsAccount(DirectoryObject entry)
    {
        var type = entry.GetInt32(Attr.SamAccountType);
        var uac = (UserAccountControl)(entry.GetInt32(Attr.UserAccountControl) ?? 0);
        return entry.Kind switch
        {
            ObjectKind.User or ObjectKind.InetOrgPerson => (type ?? SamAccountType.UserObject) == SamAccountType.UserObject
                && (uac & (UserAccountControl.InterdomainTrustAccount | UserAccountControl.WorkstationTrustAccount
                    | UserAccountControl.ServerTrustAccount)) == 0,
            ObjectKind.Computer => (type ?? SamAccountType.MachineAccount) == SamAccountType.MachineAccount,
            _ => false,
        };
    }

    private static bool IsSearchable(string dn) => DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot;

    private static ValidationIssue NotFound() => new(IssueSeverity.Error, IssueCodes.NotFound, "The account does not exist.");

    private static ValidationIssue NotAccount() =>
        new(IssueSeverity.Error, IssueCodes.NotApplicable, "Only a user, inetOrgPerson or computer can be used.");
}
