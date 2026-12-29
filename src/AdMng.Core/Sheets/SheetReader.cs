using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Sheets;

/// <summary>
/// Reads the rows of the spreadsheet editor from the window's domain controller (docs/dev/p3-sheet-editor.md 4). Only
/// <c>objectGUID</c>, <c>objectClass</c>, <c>name</c> and the asked attributes are read, and only attributes that
/// <see cref="SheetAttributes.IsColumn"/> allows may be asked for. Both reads stream and end by throwing when they are stopped
/// or fail, so a half read is never mistaken for a whole one. Nothing is written and nothing is kept.
/// </summary>
public static class SheetReader
{
    /// <summary><c>objectGUID</c>s per search of <see cref="ReadAgainAsync"/>.</summary>
    public const int BatchSize = 50;

    /// <summary>
    /// The users, computers, groups and contacts among the objects, in the order of the list (one search per 100 names). A name
    /// listed twice counts once; only the first <see cref="SheetAttributes.MaxRows"/> names are read. Objects of another kind
    /// and names that give no object are left out (the caller counts them as names minus objects).
    /// </summary>
    /// <exception cref="ArgumentException">An attribute that may not be a column.</exception>
    public static IAsyncEnumerable<SheetObject> ReadAsync(
        IDirectoryReader reader,
        IEnumerable<string> distinguishedNames,
        IReadOnlyList<string> attributes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(distinguishedNames);
        var columns = CheckColumns(reader, attributes);
        var list = new ExtractionSource.Objects(distinguishedNames);
        var source = list.DistinguishedNames.Count > SheetAttributes.MaxRows
            ? new ExtractionSource.Objects(list.DistinguishedNames.Take(SheetAttributes.MaxRows))
            : list;
        return ReadCoreAsync(reader, source, columns, cancellationToken);
    }

    /// <summary>
    /// The objects again by <c>objectGUID</c> (renamed and moved ones are found), in the order of the ids. An object that no
    /// longer exists in the domain is left out.
    /// </summary>
    /// <exception cref="ArgumentException">An attribute that may not be a column.</exception>
    public static IAsyncEnumerable<SheetObject> ReadAgainAsync(
        IDirectoryReader reader,
        IEnumerable<Guid> objectGuids,
        IReadOnlyList<string> attributes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(objectGuids);
        var columns = CheckColumns(reader, attributes);
        Guid[] ids = [.. objectGuids.Distinct()];
        return ReadAgainCoreAsync(reader, ids, columns, cancellationToken);
    }

    private static string[] CheckColumns(IDirectoryReader reader, IReadOnlyList<string> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        foreach (var attribute in attributes)
        {
            if (!SheetAttributes.IsColumn(attribute, reader.Schema))
            {
                throw new ArgumentException($"The attribute '{attribute}' cannot be a column.", nameof(attributes));
            }
        }

        return [.. attributes.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private static string[] AttributesOf(string[] columns) => [Attr.ObjectGuid, Attr.ObjectClass, Attr.Name, .. columns];

    private static async IAsyncEnumerable<SheetObject> ReadCoreAsync(
        IDirectoryReader reader,
        ExtractionSource.Objects source,
        string[] columns,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var request = new ExtractionRequest
        {
            Source = source,
            Types = ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts,
            EnabledOnly = false,
            Columns = [],
        };
        await foreach (var obj in ExtractionReader.ObjectsAsync(reader, request, AttributesOf(columns), cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (obj.ObjectGuid is not null && SheetAttributes.IsRowKind(obj.Kind))
            {
                yield return SheetObject.From(obj, columns);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private static async IAsyncEnumerable<SheetObject> ReadAgainCoreAsync(
        IDirectoryReader reader,
        Guid[] ids,
        string[] columns,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var batch in ids.Chunk(BatchSize))
        {
            var search = new DirectorySearch
            {
                BaseDn = reader.Info.DefaultNamingContext,
                Scope = SearchScope.Subtree,
                Filter = LdapFilter.Or(batch.Select(id => LdapFilter.EqualGuid(Attr.ObjectGuid, id))),
                Attributes = AttributesOf(columns),
                PageSize = BatchSize,
            };
            var found = new Dictionary<Guid, DirectoryObject>();
            await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
            {
                if (obj.ObjectGuid is { } id)
                {
                    found[id] = obj;
                }
            }

            foreach (var id in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (found.TryGetValue(id, out var obj))
                {
                    yield return SheetObject.From(obj, columns);
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }
}
