using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using AdMng.Core.Directory;
using AdMng.Core.GroupPolicy;
using AdMng.Core.Ldap;

namespace AdMng.Core.SavedQueries;

/// <summary>
/// The XML file of saved queries, in the form of the <em>Saved Queries</em> export of <c>dsa.msc</c> as this program
/// assumes it: <c>FOLDER</c> and <c>QUERY</c> elements with <c>NAME</c>, <c>DESCRIPTION</c>, <c>DN</c>, <c>SCOPE</c> and
/// <c>LDAPQUERY</c>. <strong>The format is not verified</strong> – no file written by <c>dsa.msc</c> has been read and no
/// published schema is known – so the reader is tolerant (docs/dev/p4-saved-queries.md section 5 has the rules).
/// </summary>
/// <remarks>
/// A file is untrusted input: it is loaded with <see cref="GpoXml.Load"/> (no DTD, no external resolver, a nesting limit)
/// after a size check, and the number of queries and folders is limited. Nothing is run: a filter is only checked for its
/// syntax. Neither exceptions nor results carry parser messages.
/// </remarks>
public static class AducSavedQueryXml
{
    /// <summary>The largest file that is read.</summary>
    public const int MaxFileBytes = 4 * 1024 * 1024;

    /// <summary>The most queries of one file, rejected ones included.</summary>
    public const int MaxQueries = 1000;

    /// <summary>The longest filter of a query, in characters.</summary>
    public const int MaxFilterLength = 16 * 1024;

    /// <summary>The longest search base, in characters.</summary>
    public const int MaxBaseDnLength = 4 * 1024;

    /// <summary>A longer description is cut.</summary>
    public const int MaxDescriptionLength = 1024;

    /// <summary>How many levels below a <c>QUERY</c> element its values are searched (below other elements: one).</summary>
    private const int QueryDepth = 3;

    private const string FolderElement = "FOLDER";
    private const string QueryElement = "QUERY";
    private const string NameElement = "NAME";
    private const string DescriptionElement = "DESCRIPTION";
    private const string DnElement = "DN";
    private const string ScopeElement = "SCOPE";
    private const string SubContainersElement = "SUBCONTAINERS";
    private const string FilterElement = "LDAPQUERY";

    private static readonly string[] FilterNames = [FilterElement, "LDAPFILTER", "FILTER", "QUERYSTRING"];
    private static readonly string[] BaseNames = [DnElement, "DNBASE", "BASEDN", "ROOT"];

    /// <summary>Reads a file.</summary>
    /// <param name="content">The bytes of the file (the encoding comes from its byte order mark or declaration).</param>
    /// <param name="defaultName">The name of a query without one, given its position in the file (from 1); <c>#n</c> when not set.</param>
    /// <returns>
    /// The queries and folders, with the queries that cannot be taken over listed apart. A base without a value is
    /// <c>{domain}</c>; other DNs are returned as the file has them (<see cref="DistinguishedName.ToPortable"/> is the
    /// caller's step, it needs the domain). Folders of one parent with the same name (case ignored) are one folder. The
    /// tree can be deeper than <see cref="SavedQueryFolders.MaxDepth"/> (<see cref="SavedQueryBranch.Flatten"/>).
    /// </returns>
    /// <exception cref="SavedQueryFileException">The file cannot be used.</exception>
    public static SavedQueryImport Read(ReadOnlySpan<byte> content, Func<int, string>? defaultName = null)
    {
        if (content.Length > MaxFileBytes)
        {
            throw new SavedQueryFileException(SavedQueryFileProblem.TooLarge);
        }

        XElement root;
        try
        {
            root = GpoXml.Load(content).Root!;
        }
        catch (GpoParseException)
        {
            // The parser's message can quote the file: it is dropped on purpose.
            throw new SavedQueryFileException(SavedQueryFileProblem.NotXml);
        }

        var reader = new Reader(defaultName);
        FolderBuilder top;
        if (IsQuery(root))
        {
            top = new FolderBuilder(string.Empty);
            reader.AddQuery(root, top);
        }
        else
        {
            top = new FolderBuilder(NameOf(root));
            reader.Walk(root, top);
        }

        if (reader.Entries == 0)
        {
            throw new SavedQueryFileException(SavedQueryFileProblem.NoQuery);
        }

        if (top.CountFolders() > SavedQueryFolders.MaxFolders)
        {
            throw new SavedQueryFileException(SavedQueryFileProblem.TooMany);
        }

        return new SavedQueryImport(top.ToBranch(), reader.Rejected, reader.Accepted);
    }

    /// <summary>
    /// Writes a branch as UTF-8 XML: a <c>FOLDER</c> root, or a <c>QUERY</c> root for one query without a folder name.
    /// The DNs are written as they are, so <c>{domain}</c> is replaced before. Every scope but one level is written as
    /// the subtree. The limits of <see cref="Read"/> are not checked.
    /// </summary>
    public static byte[] Write(SavedQueryBranch branch)
    {
        ArgumentNullException.ThrowIfNull(branch);
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            NewLineChars = "\r\n",
            NewLineHandling = NewLineHandling.Entitize,
        };
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
        {
            writer.WriteStartDocument();
            if (SavedQueryFolders.CleanName(branch.Name).Length == 0 && branch.Folders.Count == 0 && branch.Queries.Count == 1)
            {
                WriteQuery(writer, branch.Queries[0]);
            }
            else
            {
                WriteFolder(writer, branch);
            }

            writer.WriteEndDocument();
        }

        return stream.ToArray();
    }

    private static void WriteFolder(XmlWriter writer, SavedQueryBranch branch)
    {
        writer.WriteStartElement(FolderElement);
        var name = SavedQueryFolders.CleanName(branch.Name);
        if (name.Length > 0)
        {
            writer.WriteElementString(NameElement, name);
        }

        foreach (var folder in branch.Folders)
        {
            WriteFolder(writer, folder);
        }

        foreach (var query in branch.Queries)
        {
            WriteQuery(writer, query);
        }

        writer.WriteEndElement();
    }

    private static void WriteQuery(XmlWriter writer, SavedQueryDefinition query)
    {
        writer.WriteStartElement(QueryElement);
        writer.WriteElementString(NameElement, SavedQueryFolders.CleanName(query.Name));
        if (CleanDescription(query.Description) is { } description)
        {
            writer.WriteElementString(DescriptionElement, description);
        }

        if (!string.IsNullOrWhiteSpace(query.BaseDn))
        {
            writer.WriteElementString(DnElement, EscapeInvalid(query.BaseDn));
        }

        writer.WriteElementString(ScopeElement, query.Scope == SearchScope.OneLevel ? "onelevel" : "subtree");
        writer.WriteElementString(FilterElement, EscapeInvalid(LdapFilter.Wrap(query.Filter)));
        writer.WriteEndElement();
    }

    /// <summary>
    /// Characters that XML cannot hold as <c>\xx</c> of their UTF-8 bytes, which means the same character in a filter
    /// value and in a DN.
    /// </summary>
    private static string EscapeInvalid(string text)
    {
        var result = new StringBuilder(text.Length);
        Span<byte> bytes = stackalloc byte[4];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (XmlConvert.IsXmlChar(c))
            {
                result.Append(c);
            }
            else if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                result.Append(c).Append(text[++i]);
            }
            else
            {
                var rune = Rune.TryCreate(c, out var valid) ? valid : Rune.ReplacementChar;
                var written = rune.EncodeToUtf8(bytes);
                foreach (var b in bytes[..written])
                {
                    result.Append('\\').Append(b.ToString("x2", CultureInfo.InvariantCulture));
                }
            }
        }

        return result.ToString();
    }

    private static string? CleanDescription(string? text)
    {
        var lines = (text ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var clean = SavedQueryFolders.Cut(SavedQueryFolders.Sanitize(lines, keepLineBreaks: true).Trim(), MaxDescriptionLength).TrimEnd();
        return clean.Length == 0 ? null : clean;
    }

    private static bool Is(XElement element, string localName) =>
        element.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase);

    private static bool IsAnyOf(XElement element, string[] localNames) => localNames.Any(n => Is(element, n));

    /// <summary>The <c>NAME</c> child, else the <c>name</c> attribute, cleaned; empty when there is none.</summary>
    private static string NameOf(XElement element)
    {
        var name = SavedQueryFolders.CleanName(GpoXml.Child(element, NameElement) is { HasElements: false } child ? child.Value : null);
        return name.Length > 0 ? name : SavedQueryFolders.CleanName(GpoXml.Attribute(element, "name"));
    }

    /// <summary>
    /// A <c>QUERY</c> element with child elements or any element with a direct filter child – but never an element named
    /// <c>FOLDER</c> or one that holds folders or queries itself, which would be lost as one query.
    /// </summary>
    private static bool IsQuery(XElement element)
    {
        if (Is(element, FolderElement) || element.Elements().Any(e => Is(e, FolderElement) || (Is(e, QueryElement) && e.HasElements)))
        {
            return false;
        }

        return (Is(element, QueryElement) && element.HasElements) || element.Elements().Any(e => IsAnyOf(e, FilterNames));
    }

    /// <summary>The elements without children down to <paramref name="depth"/> levels, in document order.</summary>
    private static IEnumerable<(XElement Element, int Level)> Leaves(XElement element, int depth, int level = 1)
    {
        foreach (var child in element.Elements())
        {
            if (!child.HasElements)
            {
                yield return (child, level);
            }
            else if (level < depth)
            {
                foreach (var leaf in Leaves(child, depth, level + 1))
                {
                    yield return leaf;
                }
            }
        }
    }

    /// <summary>A syntax check only; every filter has a <c>=</c>, and line breaks are the only control characters expected.</summary>
    private static bool IsUsableFilter(string filter)
    {
        var lines = filter.Replace("\r", string.Empty, StringComparison.Ordinal);
        return filter.Contains('=', StringComparison.Ordinal)
            && SavedQueryFolders.Sanitize(lines, keepLineBreaks: true) == lines
            && LdapFilter.Validate(filter) is null;
    }

    private static bool IsUsableBase(string text)
    {
        if (text.Length > MaxBaseDnLength || SavedQueryFolders.Sanitize(text, keepLineBreaks: false) != text)
        {
            return false;
        }

        var probe = text.Replace(DistinguishedName.DomainPlaceholder, "DC=example,DC=com", StringComparison.OrdinalIgnoreCase);
        return DistinguishedName.TryParse(probe, out var dn)
            && !dn.IsRoot
            && dn.Rdns.All(r => r.Type.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.'));
    }

    /// <summary>A text that is meant as a base although its element name does not say so: a DN with <c>DC=</c> parts.</summary>
    private static bool LooksLikeDomainDn(string text) =>
        !text.StartsWith('(')
        && DistinguishedName.TryParse(text, out var dn)
        && !dn.IsRoot
        && !dn.DomainComponent.IsRoot
        && IsUsableBase(text);

    private sealed class Reader(Func<int, string>? defaultName)
    {
        private readonly List<SavedQueryRejection> _rejected = [];

        public int Entries { get; private set; }

        public int Accepted { get; private set; }

        public IReadOnlyList<SavedQueryRejection> Rejected => _rejected;

        public void Walk(XElement element, FolderBuilder target)
        {
            foreach (var child in element.Elements())
            {
                if (IsQuery(child))
                {
                    AddQuery(child, target);
                    continue;
                }

                var name = NameOf(child);
                if (name.Length == 0)
                {
                    Walk(child, target);
                    continue;
                }

                var folder = new FolderBuilder(name);
                Walk(child, folder);
                if (Is(child, FolderElement) || folder.HasContent)
                {
                    target.Add(folder);
                }
            }
        }

        public void AddQuery(XElement element, FolderBuilder target)
        {
            if (++Entries > MaxQueries)
            {
                throw new SavedQueryFileException(SavedQueryFileProblem.TooMany);
            }

            var name = NameOf(element);
            if (name.Length == 0)
            {
                name = SavedQueryFolders.CleanName(defaultName?.Invoke(Entries));
            }

            if (name.Length == 0)
            {
                name = string.Create(CultureInfo.InvariantCulture, $"#{Entries}");
            }

            var isQueryElement = Is(element, QueryElement);
            var leaves = Leaves(element, isQueryElement ? QueryDepth : 1).ToList();
            var byLevel = leaves.OrderBy(l => l.Level).Select(l => l.Element).ToList();
            // Where a value is not named: only the first fitting text, and never the name or the description.
            var unnamed = isQueryElement
                ? leaves.Select(l => l.Element).Where(e => !Is(e, NameElement) && !Is(e, DescriptionElement)).ToList()
                : [];

            var filter = Named(byLevel, FilterNames)
                ?? unnamed.Select(e => e.Value.Trim()).FirstOrDefault(t => t.StartsWith('(') && IsUsableFilter(t));
            if (filter is null)
            {
                Reject(name, SavedQueryRejectionReason.NoFilter);
                return;
            }

            if (filter.Length > MaxFilterLength)
            {
                Reject(name, SavedQueryRejectionReason.FilterTooLong);
                return;
            }

            if (!IsUsableFilter(filter))
            {
                Reject(name, SavedQueryRejectionReason.BadFilter);
                return;
            }

            var baseDn = Named(byLevel, BaseNames);
            if (baseDn is null)
            {
                baseDn = unnamed.Where(e => !IsAnyOf(e, FilterNames)).Select(e => e.Value.Trim()).FirstOrDefault(LooksLikeDomainDn)
                    ?? DistinguishedName.DomainPlaceholder;
            }
            else if (!IsUsableBase(baseDn))
            {
                Reject(name, SavedQueryRejectionReason.BadBaseDn);
                return;
            }

            var scope = Named(byLevel, [ScopeElement])?.ToUpperInvariant() is "ONELEVEL" or "ONE" or "1"
                || Named(byLevel, [SubContainersElement])?.ToUpperInvariant() is "FALSE" or "0"
                    ? SearchScope.OneLevel
                    : SearchScope.Subtree;
            var description = CleanDescription(
                GpoXml.Child(element, DescriptionElement) is { HasElements: false } d ? d.Value : GpoXml.Attribute(element, "description"));

            target.Queries.Add(new SavedQueryDefinition(name, description, baseDn, scope, LdapFilter.Wrap(filter)));
            Accepted++;
        }

        /// <summary>The trimmed text of the first element of the first of the names that has any, else null.</summary>
        private static string? Named(List<XElement> elements, string[] names) =>
            names
                .SelectMany(name => elements.Where(e => Is(e, name)))
                .Select(e => e.Value.Trim())
                .FirstOrDefault(t => t.Length > 0);

        private void Reject(string name, SavedQueryRejectionReason reason) => _rejected.Add(new SavedQueryRejection(name, reason));
    }

    private sealed class FolderBuilder(string name)
    {
        private readonly List<FolderBuilder> _folders = [];
        private readonly Dictionary<string, FolderBuilder> _byName = new(StringComparer.OrdinalIgnoreCase);

        public List<SavedQueryDefinition> Queries { get; } = [];

        public bool HasContent => Queries.Count > 0 || _folders.Count > 0;

        private string Name { get; } = name;

        /// <summary>Adds a subfolder; one with the name of an earlier one is merged into it.</summary>
        public void Add(FolderBuilder folder)
        {
            if (_byName.TryGetValue(folder.Name, out var existing))
            {
                existing.Queries.AddRange(folder.Queries);
                foreach (var sub in folder._folders)
                {
                    existing.Add(sub);
                }
            }
            else
            {
                _byName.Add(folder.Name, folder);
                _folders.Add(folder);
            }
        }

        public int CountFolders() => _folders.Sum(f => 1 + f.CountFolders());

        public SavedQueryBranch ToBranch() => new(Name, [.. _folders.Select(f => f.ToBranch())], Queries);
    }
}
