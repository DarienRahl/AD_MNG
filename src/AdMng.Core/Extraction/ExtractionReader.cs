using System.Globalization;
using System.Runtime.CompilerServices;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Formatting;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Extraction;

/// <summary>One object of an extraction. It holds directory values, so <see cref="ToString"/> counts the columns only.</summary>
public sealed class ExtractedObject
{
    public ExtractedObject(string distinguishedName, string? samAccountName, IReadOnlyList<IReadOnlyList<string>> values)
    {
        ArgumentNullException.ThrowIfNull(distinguishedName);
        ArgumentNullException.ThrowIfNull(values);
        DistinguishedName = distinguishedName;
        SamAccountName = samAccountName;
        Values = values;
    }

    public string DistinguishedName { get; }

    /// <summary>sAMAccountName, null for an object without one (contacts).</summary>
    public string? SamAccountName { get; }

    /// <summary>Per column of the request (in its order) the formatted values, without blank ones.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Values { get; }

    public override string ToString() => $"ExtractedObject({Values.Count} columns)";
}

/// <summary>
/// Reads the objects of an <see cref="ExtractionRequest"/> from the session's domain controller and formats their values.
/// Every filter and DN goes through <see cref="LdapFilter"/>, the DNs of an object list are read in batches
/// (<see cref="DistinguishedNameBatch"/>), large values are completed with ranged retrieval. Nothing is written and
/// nothing is kept: the objects are streamed to the caller.
/// </summary>
public static class ExtractionReader
{
    /// <summary>
    /// The objects of the request. A stopped or failed read throws instead of ending, so the caller has no result to use
    /// (a half list must not be pasted).
    /// </summary>
    /// <param name="reader">The session.</param>
    /// <param name="request">Source, types, conditions and columns.</param>
    /// <param name="formatter">Formats the values as the lists do (dates, flags, GUIDs, SIDs).</param>
    /// <param name="culture">Culture of dates.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <exception cref="ArgumentException">
    /// Refused before any search: no column or no type, a column that <see cref="ExtractionAttributes.IsAvailable"/> does not
    /// allow (secret, confidential, binary or unknown to the schema), <c>DOMAIN\logon</c> in a session without the NetBIOS
    /// name of the domain.
    /// </exception>
    /// <exception cref="DirectoryException">The group of <see cref="ExtractionSource.GroupMembers"/> does not exist, or a read failed.</exception>
    public static IAsyncEnumerable<ExtractedObject> ReadAsync(
        IDirectoryReader reader,
        ExtractionRequest request,
        IAttributeFormatter formatter,
        CultureInfo culture,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(formatter);
        ArgumentNullException.ThrowIfNull(culture);
        Check(reader, request);
        var columns = request.Columns.ToArray();
        return ReadCoreAsync(reader, request, columns, formatter, culture, cancellationToken);
    }

    private static void Check(IDirectoryReader reader, ExtractionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.Source, nameof(request));
        ArgumentNullException.ThrowIfNull(request.Columns, nameof(request));
        const ExtractionObjectTypes all = ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers
            | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;
        if (request.Types == ExtractionObjectTypes.None || (request.Types & ~all) != 0)
        {
            throw new ArgumentException("At least one known object type is required.", nameof(request));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.PageSize, nameof(request));
        if (request.Columns.Count == 0)
        {
            throw new ArgumentException("At least one column is required.", nameof(request));
        }

        foreach (var column in request.Columns)
        {
            if (column is null || !Enum.IsDefined(column.Kind))
            {
                throw new ArgumentException("A column of an unknown kind.", nameof(request));
            }

            if (column.Kind == ExtractionColumnKind.Attribute && !ExtractionAttributes.IsAvailable(column.Attribute, reader.Schema))
            {
                throw new ArgumentException($"The attribute '{column.Attribute}' cannot be extracted.", nameof(request));
            }

            if (column.Kind == ExtractionColumnKind.DomainLogon && string.IsNullOrWhiteSpace(reader.Info.DomainNetBiosName))
            {
                throw new ArgumentException("The NetBIOS name of the domain is unknown.", nameof(request));
            }
        }
    }

    private static async IAsyncEnumerable<ExtractedObject> ReadCoreAsync(
        IDirectoryReader reader,
        ExtractionRequest request,
        ExtractionColumn[] columns,
        IAttributeFormatter formatter,
        CultureInfo culture,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var netBios = reader.Info.DomainNetBiosName?.Trim();
        await foreach (var obj in ObjectsAsync(reader, request, AttributesOf(columns, request), cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.ClientCheck is { } check && !check(obj))
            {
                continue;
            }

            var values = new IReadOnlyList<string>[columns.Length];
            for (var i = 0; i < columns.Length; i++)
            {
                values[i] = await ValuesAsync(reader, obj, columns[i], netBios, formatter, culture, cancellationToken).ConfigureAwait(false);
            }

            yield return new ExtractedObject(obj.DistinguishedName, obj.GetString(Attr.SamAccountName), values);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>The columns' attributes, sAMAccountName (key column, DOMAIN\logon) and those of the client check.</summary>
    private static string[] AttributesOf(ExtractionColumn[] columns, ExtractionRequest request)
    {
        var attributes = columns.Where(c => c.Kind == ExtractionColumnKind.Attribute).Select(c => c.Attribute!).Append(Attr.SamAccountName);
        if (request.ClientCheck is not null)
        {
            attributes = attributes.Concat(request.ClientCheckAttributes).Append(Attr.ObjectClass);
        }

        return [.. attributes.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The object types as a filter; "enabled only" concerns the account types. The list lookup
    /// (<see cref="PasteList.ListLookup"/>) uses it too.
    /// </summary>
    internal static string TypeFilter(ExtractionObjectTypes types, bool enabledOnly)
    {
        var parts = new List<string>();
        AddType(ExtractionObjectTypes.Users, ObjectKind.User, account: true);
        AddType(ExtractionObjectTypes.Computers, ObjectKind.Computer, account: true);
        AddType(ExtractionObjectTypes.Groups, ObjectKind.Group, account: false);
        AddType(ExtractionObjectTypes.Contacts, ObjectKind.Contact, account: false);
        return LdapFilter.Or(parts);

        void AddType(ExtractionObjectTypes type, ObjectKind kind, bool account)
        {
            if (!types.HasFlag(type))
            {
                return;
            }

            var filter = kind.ToLdapFilter();
            parts.Add(account && enabledOnly
                ? LdapFilter.And(filter, LdapFilter.Not(LdapFilter.BitAnd(Attr.UserAccountControl, (int)UserAccountControl.AccountDisable)))
                : filter);
        }
    }

    /// <summary>
    /// The objects of the request's source and types (no columns): the columns' read above and the mail addresses
    /// (<see cref="MailAddresses.MailAddressReader"/>) start here.
    /// </summary>
    internal static async IAsyncEnumerable<DirectoryObject> ObjectsAsync(
        IDirectoryReader reader,
        ExtractionRequest request,
        string[] attributes,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var types = TypeFilter(request.Types, request.EnabledOnly);
        var domain = reader.Info.DefaultNamingContext;
        switch (request.Source)
        {
            case ExtractionSource.Query query:
                await foreach (var obj in reader.SearchAsync(Search(query.BaseDn, query.Scope, null), cancellationToken).ConfigureAwait(false))
                {
                    yield return obj;
                }

                break;

            case ExtractionSource.GroupMembers members:
                var group = await reader.GetAsync(members.GroupDn, [Attr.ObjectSid], cancellationToken).ConfigureAwait(false)
                    ?? throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The group does not exist.") { DistinguishedName = members.GroupDn };
                var memberFilter = GroupMemberFilter.Build(group.DistinguishedName, AdConvert.GetRid(group.ObjectSid), members.Nested);
                await foreach (var obj in reader.SearchAsync(Search(domain, SearchScope.Subtree, memberFilter), cancellationToken).ConfigureAwait(false))
                {
                    yield return obj;
                }

                break;

            case ExtractionSource.Objects list:
                // One search per batch of names; the objects are returned in the order of the list, not of the server.
                foreach (var batch in list.DistinguishedNames.Where(IsSearchable).Chunk(DistinguishedNameBatch.Size))
                {
                    var search = DistinguishedNameBatch.Search(reader, batch, attributes);
                    search = search with { Filter = LdapFilter.And(types, request.ExtraFilter, search.Filter) };
                    var found = new Dictionary<string, DirectoryObject>(StringComparer.Ordinal);
                    await foreach (var obj in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
                    {
                        found[DistinguishedName.KeyOf(obj.DistinguishedName)] = obj;
                    }

                    foreach (var dn in batch)
                    {
                        if (found.Remove(DistinguishedName.KeyOf(dn), out var obj))
                        {
                            yield return obj;
                        }
                    }
                }

                break;

            default:
                throw new InvalidOperationException("Unknown source.");
        }

        DirectorySearch Search(string baseDn, SearchScope scope, string? sourceFilter) => new()
        {
            BaseDn = baseDn,
            Scope = scope,
            Filter = LdapFilter.And(types, request.ExtraFilter, sourceFilter),
            Attributes = attributes,
            PageSize = request.PageSize,
        };
    }

    private static bool IsSearchable(string dn) => DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot;

    private static async Task<IReadOnlyList<string>> ValuesAsync(
        IDirectoryReader reader,
        DirectoryObject obj,
        ExtractionColumn column,
        string? netBios,
        IAttributeFormatter formatter,
        CultureInfo culture,
        CancellationToken cancellationToken)
    {
        switch (column.Kind)
        {
            case ExtractionColumnKind.DomainLogon:
                var login = obj.GetString(Attr.SamAccountName)?.Trim();
                return string.IsNullOrEmpty(login) ? [] : [$@"{netBios}\{login}"];
            case ExtractionColumnKind.DistinguishedName:
                return [obj.DistinguishedName];
            case ExtractionColumnKind.CanonicalPath:
                return [obj.Dn.ToCanonicalName()];
        }

        var attribute = column.Attribute!;
        if (!obj.TryGet(attribute, out var values))
        {
            return [];
        }

        IReadOnlyList<object> all = values;
        if (values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase) && !values.Name.EndsWith("-*", StringComparison.Ordinal))
        {
            // More values than the DC returns at once (MaxValRange): read all of them.
            var complete = new List<object>();
            await foreach (var value in reader.GetAllValuesAsync(obj.DistinguishedName, attribute, cancellationToken).ConfigureAwait(false))
            {
                complete.Add(value);
            }

            all = complete;
        }

        var formatted = new List<string>(all.Count);
        foreach (var value in all)
        {
            var text = formatter.FormatValue(attribute, value, culture).Trim();
            if (text.Length > 0)
            {
                formatted.Add(text);
            }
        }

        return formatted;
    }
}
