using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;

namespace AdMng.Core.Security;

/// <summary>Whether an object is protected from accidental deletion.</summary>
public enum DeletionProtectionState
{
    NotProtected,
    Protected,

    /// <summary>The object does not exist or its permissions cannot be read: nothing may be said about it.</summary>
    Unreadable,
}

/// <summary>
/// Reads whether objects are protected from accidental deletion (docs/dev/p5-protection.md 4 and 6), on the reader's DC, DACL
/// only. A permission list is read, judged and dropped with its page; only counts and a few names are kept.
/// </summary>
public sealed class DeletionProtectionReader
{
    /// <summary>The page size of a scan below an object.</summary>
    private const int PageSize = 500;

    /// <summary>A scan reports its progress every this many objects (and once at its end).</summary>
    private const int ProgressStep = 100;

    private static readonly string[] TargetAttributes = [Attr.NtSecurityDescriptor];
    private static readonly string[] BelowAttributes = [Attr.Name, Attr.NtSecurityDescriptor];

    private readonly IDirectoryReader _reader;

    public DeletionProtectionReader(IDirectoryReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
    }

    /// <summary>Whether this object is protected.</summary>
    public async Task<DeletionProtectionState> ReadAsync(string distinguishedName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        var read = await DaclReads.GetAsync(_reader, distinguishedName, TargetAttributes, cancellationToken).ConfigureAwait(false);
        return Judge(DaclReads.ExplicitAces(read));
    }

    /// <summary>
    /// Reads every object below <paramref name="distinguishedName"/> (the object itself is not counted) in pages of 500 and
    /// says how many are protected, how many could not be read and the names of the first few protected ones.
    /// <paramref name="progress"/> receives the number of objects read.
    /// </summary>
    /// <exception cref="DirectoryException">The search failed (not for an object that is gone meanwhile).</exception>
    public async Task<ProtectionScan> ScanBelowAsync(string distinguishedName, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        var search = new DirectorySearch
        {
            BaseDn = distinguishedName,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.Present(Attr.ObjectClass),
            Attributes = BelowAttributes,
            SecurityDescriptorParts = SecurityDescriptorRights.Dacl,
            PageSize = PageSize,
        };
        var checkedCount = 0;
        var protectedCount = 0;
        var unreadable = 0;
        var names = new List<string>(ProtectionScan.MaxNames);
        try
        {
            await foreach (var found in _reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (DistinguishedName.AreEqual(found.DistinguishedName, distinguishedName))
                {
                    continue;
                }

                checkedCount++;
                switch (Judge(DaclReads.ExplicitAces(found)))
                {
                    case DeletionProtectionState.Protected:
                        protectedCount++;
                        if (names.Count < ProtectionScan.MaxNames)
                        {
                            names.Add(found.Name);
                        }

                        break;
                    case DeletionProtectionState.Unreadable:
                        unreadable++;
                        break;
                }

                if (checkedCount % ProgressStep == 0)
                {
                    progress?.Report(checkedCount);
                }
            }
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject)
        {
            // Deleted meanwhile: there is nothing below it any more.
        }

        progress?.Report(checkedCount);
        return new ProtectionScan(checkedCount, protectedCount, unreadable, names);
    }

    private static DeletionProtectionState Judge(IReadOnlyList<AceSpec>? dacl) => dacl is null
        ? DeletionProtectionState.Unreadable
        : DeletionProtection.IsProtected(dacl) ? DeletionProtectionState.Protected : DeletionProtectionState.NotProtected;
}
