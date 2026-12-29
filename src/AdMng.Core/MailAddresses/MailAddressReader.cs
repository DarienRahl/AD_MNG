using System.Runtime.CompilerServices;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Model;

namespace AdMng.Core.MailAddresses;

/// <summary>
/// Reads the recipients of the mail window (docs/dev/p3-mail-addresses.md 5): the objects of an OU (with or without sub-OUs),
/// the members of a group or a list of objects, read as <see cref="ExtractionReader"/> reads them, with their mail
/// attributes. Disabled accounts are included (shared mailboxes are disabled accounts). Nothing is written and nothing is
/// kept: the recipients are streamed to the caller.
/// </summary>
public static class MailAddressReader
{
    private const ExtractionObjectTypes Supported =
        ExtractionObjectTypes.Users | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;

    /// <summary>
    /// The recipients of <paramref name="source"/>. A stopped or failed read throws instead of ending, so the caller has no
    /// half list to plan with.
    /// </summary>
    /// <param name="reader">The session.</param>
    /// <param name="source">Where the objects come from.</param>
    /// <param name="types">Users (inetOrgPerson included), groups and contacts; computers have no mail address here.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <exception cref="ArgumentException">No type, or a type other than users, groups and contacts.</exception>
    /// <exception cref="DirectoryException">The group of a member source does not exist, or a read failed.</exception>
    public static IAsyncEnumerable<MailRecipient> ReadAsync(
        IDirectoryReader reader,
        ExtractionSource source,
        ExtractionObjectTypes types,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(source);
        if (types == ExtractionObjectTypes.None || (types & ~Supported) != 0)
        {
            throw new ArgumentException("Mail addresses are read of users, groups and contacts.", nameof(types));
        }

        var request = new ExtractionRequest { Source = source, Types = types, EnabledOnly = false, Columns = [] };
        return ReadCoreAsync(reader, request, cancellationToken);
    }

    private static async IAsyncEnumerable<MailRecipient> ReadCoreAsync(
        IDirectoryReader reader,
        ExtractionRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var attributes = MailAddressRules.RecipientAttributes.ToArray();
        await foreach (var obj in ExtractionReader.ObjectsAsync(reader, request, attributes, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            // Ranges are completed first: the kind comes from objectClass.
            var complete = await CompleteRangesAsync(reader, obj, cancellationToken).ConfigureAwait(false);
            if (MailAddressRules.IsMailRecipient(complete.Kind))
            {
                yield return MailRecipient.From(complete);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Attributes with more values than the DC returns at once (MaxValRange) are read completely.</summary>
    private static async Task<DirectoryObject> CompleteRangesAsync(IDirectoryReader reader, DirectoryObject obj, CancellationToken cancellationToken)
    {
        var completed = new List<AttributeValues>();
        foreach (var values in obj.Attributes.Values)
        {
            if (!values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase) || values.Name.EndsWith("-*", StringComparison.Ordinal))
            {
                continue;
            }

            var name = values.Name[..values.Name.IndexOf(';', StringComparison.Ordinal)];
            var all = new List<object>();
            await foreach (var value in reader.GetAllValuesAsync(obj.DistinguishedName, name, cancellationToken).ConfigureAwait(false))
            {
                all.Add(value);
            }

            completed.Add(new AttributeValues(name, all));
        }

        return completed.Count == 0 ? obj : obj.With(completed);
    }
}
