using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Security;

/// <summary>The one read of the permission options: an object and its DACL, and nothing else of the descriptor.</summary>
internal static class DaclReads
{
    /// <summary>
    /// A base search for one object with <c>LDAP_SERVER_SD_FLAGS</c> = DACL, so <c>nTSecurityDescriptor</c> holds the DACL
    /// only (no owner, group or SACL). Null when the object does not exist.
    /// </summary>
    public static Task<DirectoryObject?> GetAsync(
        IDirectoryReader reader, string distinguishedName, IReadOnlyList<string> attributes, CancellationToken cancellationToken) =>
        GetAsync(reader, distinguishedName, attributes, SecurityDescriptorRights.Dacl, cancellationToken);

    /// <summary>
    /// The same base search with the named parts of the descriptor in the SD flags control (the Security view asks for the
    /// owner too; the SACL is never asked for).
    /// </summary>
    public static async Task<DirectoryObject?> GetAsync(
        IDirectoryReader reader,
        string distinguishedName,
        IReadOnlyList<string> attributes,
        SecurityDescriptorRights parts,
        CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = distinguishedName,
            Scope = SearchScope.Base,
            Filter = LdapFilter.Present(Attr.ObjectClass),
            Attributes = attributes,
            SecurityDescriptorParts = parts,
        };
        try
        {
            await foreach (var found in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                return found;
            }
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.NoSuchObject)
        {
            // Deleted meanwhile (or never there).
        }

        return null;
    }

    /// <summary>The explicit ACEs of the DACL of a read object; null when no readable DACL came back.</summary>
    public static IReadOnlyList<AceSpec>? ExplicitAces(DirectoryObject? read) =>
        read?.GetBytes(Attr.NtSecurityDescriptor) is { } descriptor && DaclEditor.TryReadExplicit(descriptor, out var aces) ? aces : null;

    /// <summary>
    /// Whether <c>sDRightsEffective</c> lets the account write the DACL; true when the DC did not say (it decides at the write).
    /// </summary>
    public static bool CanWriteDacl(DirectoryObject read) =>
        read.GetInt32(Attr.SdRightsEffective) is not { } rights || ((SecurityDescriptorRights)rights).HasFlag(SecurityDescriptorRights.Dacl);
}
