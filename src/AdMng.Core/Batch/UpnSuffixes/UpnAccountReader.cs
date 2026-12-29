using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.UpnSuffixes;

/// <summary>
/// The users and inetOrgPersons of a selection, a container or a group for the UPN suffix change (docs/dev/p3-wizards.md 6),
/// streamed from the object stream of the value extraction (one filter and one paging for every source). Disabled accounts
/// are included. Reads only, keeps nothing.
/// </summary>
public static class UpnAccountReader
{
    private static readonly string[] Attributes =
    [
        Attr.Name, Attr.DisplayName, Attr.SamAccountName, Attr.UserPrincipalName, Attr.UserAccountControl, Attr.AdminCount,
        Attr.ObjectSid, Attr.ServicePrincipalName,
    ];

    /// <summary>
    /// The accounts of <paramref name="source"/>. A stopped or failed read throws instead of ending, so the caller has no
    /// half list to use.
    /// </summary>
    /// <exception cref="DirectoryException">The group of the source does not exist, or a read failed.</exception>
    public static IAsyncEnumerable<UpnAccount> ReadAsync(IDirectoryReader reader, ExtractionSource source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(source);
        return ReadCoreAsync(reader, source, cancellationToken);
    }

    private static async IAsyncEnumerable<UpnAccount> ReadCoreAsync(
        IDirectoryReader reader, ExtractionSource source, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The object types of the extraction: "users" are the accounts with sAMAccountType user (inetOrgPerson among them),
        // no computers, managed service accounts, trust accounts or contacts.
        var request = new ExtractionRequest { Source = source, Types = ExtractionObjectTypes.Users, EnabledOnly = false, Columns = [] };
        await foreach (var obj in ExtractionReader.ObjectsAsync(reader, request, Attributes, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return ToAccount(obj);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static UpnAccount ToAccount(DirectoryObject obj) => new()
    {
        DistinguishedName = obj.DistinguishedName,
        Name = obj.Name,
        DisplayName = obj.GetString(Attr.DisplayName),
        SamAccountName = obj.GetString(Attr.SamAccountName),
        UserPrincipalName = obj.GetString(Attr.UserPrincipalName),
        AccountControl = (UserAccountControl)(obj.GetInt32(Attr.UserAccountControl) ?? 0),
        IsAdminProtected = obj.GetInt32(Attr.AdminCount) == 1,
        Sid = obj.ObjectSid,
        HasServicePrincipalName = obj.Has(Attr.ServicePrincipalName),
    };
}
