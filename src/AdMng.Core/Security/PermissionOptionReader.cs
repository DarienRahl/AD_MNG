using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Security;

/// <summary>
/// Reads the state of the permission options of objects (docs/dev/p5-acl.md section 3): base reads only, on the session's
/// DC, DACL only, each parent and manager once per call. Nothing is kept after the enumeration.
/// </summary>
public sealed class PermissionOptionReader
{
    /// <summary>Attributes read from each object.</summary>
    internal static readonly string[] ObjectAttributes =
        [Attr.ObjectClass, Attr.Name, Attr.NtSecurityDescriptor, Attr.SdRightsEffective, Attr.ManagedBy, Attr.PwdLastSet];

    /// <summary>Attributes read from a parent container.</summary>
    internal static readonly string[] ParentAttributes = [Attr.ObjectClass, Attr.Name, Attr.NtSecurityDescriptor, Attr.SdRightsEffective];

    /// <summary>Attributes read from a manager.</summary>
    internal static readonly string[] ManagerAttributes = [Attr.ObjectSid, Attr.Name];

    private readonly IDirectoryReader _reader;
    private readonly int _degreeOfParallelism;

    public PermissionOptionReader(IDirectoryReader reader, int degreeOfParallelism = 4)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentOutOfRangeException.ThrowIfLessThan(degreeOfParallelism, 1);
        _reader = reader;
        _degreeOfParallelism = degreeOfParallelism;
    }

    /// <summary>Reads one object.</summary>
    public async Task<PermissionOptionReading> ReadAsync(string distinguishedName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        return await ReadOneAsync(distinguishedName, new Related(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Streams one reading per DN, in the order of <paramref name="distinguishedNames"/>, reading several objects at a time.
    /// A failure other than a missing object or an unreadable DACL (e.g. a lost connection) ends the enumeration.
    /// </summary>
    public IAsyncEnumerable<PermissionOptionReading> ReadAsync(IReadOnlyList<string> distinguishedNames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        return StreamAsync(distinguishedNames, cancellationToken);
    }

    private async IAsyncEnumerable<PermissionOptionReading> StreamAsync(
        IReadOnlyList<string> distinguishedNames, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var related = new Related();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pending = new Queue<Task<PermissionOptionReading>>();
        var next = 0;
        try
        {
            while (next < distinguishedNames.Count || pending.Count > 0)
            {
                while (next < distinguishedNames.Count && pending.Count < _degreeOfParallelism)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    pending.Enqueue(ReadOneAsync(distinguishedNames[next++], related, stop.Token));
                }

                var reading = await pending.Dequeue().ConfigureAwait(false);
                yield return reading;
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
        finally
        {
            // Reads still on their way when the caller stops: ended and observed before the enumerator is done.
            await stop.CancelAsync().ConfigureAwait(false);
            try
            {
                await Task.WhenAll(pending).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Only the first failure matters, and it was thrown by the loop.
            }
        }
    }

    private async Task<PermissionOptionReading> ReadOneAsync(string distinguishedName, Related related, CancellationToken cancellationToken)
    {
        var current = await DaclReads.GetAsync(_reader, distinguishedName, ObjectAttributes, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            var missing = PermissionOptionValue.Unreadable(PermissionOptionReason.ObjectNotFound);
            return new PermissionOptionReading
            {
                DistinguishedName = distinguishedName,
                Name = DistinguishedName.TryParse(distinguishedName, out var asked) && !asked.IsRoot ? asked.Name : distinguishedName,
                ProtectFromDeletion = missing,
                CannotChangePassword = missing,
                ManagerCanUpdateMembership = missing,
            };
        }

        var kind = current.Kind;
        var head = PermissionOptionRules.IsPartitionHead(_reader.Info, current.DistinguishedName, kind);
        var dacl = DaclReads.ExplicitAces(current);
        var parent = head ? null : await related.ParentAsync(this, current.Dn.Parent!.ToString(), cancellationToken).ConfigureAwait(false);
        var managerDn = kind == ObjectKind.Group ? current.GetString(Attr.ManagedBy) : null;
        var manager = managerDn is null ? null : await related.ManagerAsync(this, managerDn, cancellationToken).ConfigureAwait(false);
        var parentAces = DaclReads.ExplicitAces(parent);
        return new PermissionOptionReading
        {
            DistinguishedName = current.DistinguishedName,
            Name = current.Name,
            Kind = kind,
            ProtectFromDeletion = State(PermissionOption.ProtectFromDeletion),
            CannotChangePassword = State(PermissionOption.CannotChangePassword),
            ManagerCanUpdateMembership = State(PermissionOption.ManagerCanUpdateMembership),
            ManagerDn = managerDn,
            ManagerName = manager?.GetString(Attr.Name),
            ManagerSid = manager?.ObjectSid,
            CanWriteDacl = DaclReads.CanWriteDacl(current),
            CanWriteParentDacl = head || (parentAces is not null
                && (PermissionOptionRules.ForParent(PermissionOption.ProtectFromDeletion, enabled: true).All(r => PermissionOptionRules.IsSatisfied(parentAces, r))
                    || DaclReads.CanWriteDacl(parent!))),
            MustChangePassword = current.GetString(Attr.PwdLastSet) == "0",
        };

        PermissionOptionValue State(PermissionOption option)
        {
            var reason = PermissionOptionRules.Inapplicable(option, kind, head);
            if (reason == PermissionOptionReason.None && option == PermissionOption.ManagerCanUpdateMembership)
            {
                reason = managerDn is null ? PermissionOptionReason.NoManager
                    : manager is null ? PermissionOptionReason.ManagerNotFound
                    : manager.ObjectSid is null ? PermissionOptionReason.ManagerWithoutSid
                    : PermissionOptionReason.None;
            }

            if (reason != PermissionOptionReason.None)
            {
                return PermissionOptionValue.NotApplicable(reason);
            }

            return dacl is null
                ? PermissionOptionValue.Unreadable(PermissionOptionReason.DaclNotReadable)
                : PermissionOptionRules.Evaluate(option, dacl, parentAces, manager?.ObjectSid);
        }
    }

    /// <summary>A manager; null when it cannot be read (deleted, in another domain, no right).</summary>
    internal static async Task<DirectoryObject?> ReadManagerAsync(IDirectoryReader reader, string distinguishedName, CancellationToken cancellationToken)
    {
        try
        {
            return await reader.GetAsync(distinguishedName, ManagerAttributes, cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.Referral
            or DirectoryErrorKind.AccessDenied)
        {
            return null;
        }
    }

    /// <summary>Parents and managers of one enumeration, read once each.</summary>
    private sealed class Related
    {
        private readonly ConcurrentDictionary<string, Lazy<Task<DirectoryObject?>>> _parents = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, Lazy<Task<DirectoryObject?>>> _managers = new(StringComparer.OrdinalIgnoreCase);

        public Task<DirectoryObject?> ParentAsync(PermissionOptionReader owner, string dn, CancellationToken cancellationToken) =>
            _parents.GetOrAdd(dn, _ => new Lazy<Task<DirectoryObject?>>(
                () => DaclReads.GetAsync(owner._reader, dn, ParentAttributes, cancellationToken))).Value;

        public Task<DirectoryObject?> ManagerAsync(PermissionOptionReader owner, string dn, CancellationToken cancellationToken) =>
            _managers.GetOrAdd(dn, _ => new Lazy<Task<DirectoryObject?>>(
                () => ReadManagerAsync(owner._reader, dn, cancellationToken))).Value;
    }
}
