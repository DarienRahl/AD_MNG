using AdMng.Core.Directory;
using AdMng.Core.Extraction;

namespace AdMng.Presentation.MailAddresses;

/// <summary>
/// How the mail addresses window is opened (docs/dev/p3-mail-addresses.md 9): where the recipients come from and which
/// kinds are taken. The source holds DNs, which live only here and in the window.
/// </summary>
public sealed record MailAddressesStart
{
    /// <summary>The kinds that have a mail address: users (inetOrgPerson included), groups and contacts.</summary>
    public const ExtractionObjectTypes Recipients =
        ExtractionObjectTypes.Users | ExtractionObjectTypes.Groups | ExtractionObjectTypes.Contacts;

    /// <param name="source">The recipients: an OU, a group or a list of objects.</param>
    /// <param name="types">The kinds to take; other kinds than <see cref="Recipients"/> are left out.</param>
    /// <exception cref="ArgumentException">No kind with a mail address is asked for.</exception>
    public MailAddressesStart(ExtractionSource source, ExtractionObjectTypes types = Recipients)
    {
        ArgumentNullException.ThrowIfNull(source);
        if ((types & Recipients) == 0)
        {
            throw new ArgumentException("Mail addresses are those of users, groups and contacts.", nameof(types));
        }

        Source = source;
        Types = types & Recipients;
    }

    public ExtractionSource Source { get; }

    public ExtractionObjectTypes Types { get; }

    /// <summary>The selected objects of a list; computers and other kinds are left out.</summary>
    public static MailAddressesStart ForSelection(IEnumerable<string> distinguishedNames) =>
        new(new ExtractionSource.Objects(distinguishedNames));

    /// <summary>The recipients of a container, with all sub-OUs unless asked otherwise.</summary>
    public static MailAddressesStart ForContainer(string containerDn, SearchScope scope = SearchScope.Subtree)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(containerDn);
        return new(new ExtractionSource.Query(containerDn, scope));
    }

    /// <summary>The members of a group, of nested groups too unless asked otherwise.</summary>
    public static MailAddressesStart ForGroup(string groupDn, bool nested = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(groupDn);
        return new(new ExtractionSource.GroupMembers(groupDn, nested));
    }

    /// <summary>The kind of source, a count and the types; no DN.</summary>
    public override string ToString() => $"MailAddressesStart({Source}, {Types})";
}
