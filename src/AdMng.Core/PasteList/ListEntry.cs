using AdMng.Core.Correspondence.Import;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Core.PasteList;

/// <summary>What an entry looks like (docs/dev/p3-paste-list.md 4).</summary>
public enum ListShape
{
    /// <summary>Anything else: a logon name, an employee number, a display name.</summary>
    Text,

    /// <summary>One <c>@</c> and no spaces: a UPN or an e-mail address.</summary>
    Address,

    /// <summary><c>DOMAIN\logon</c>.</summary>
    DomainLogon,

    /// <summary>A DN with a <c>DC=</c> part.</summary>
    DistinguishedName,
}

/// <summary>
/// One entry of a pasted or loaded list. It holds what the operator typed, so <see cref="ToString"/> names the shape and
/// the count only.
/// </summary>
public sealed record ListEntry
{
    /// <summary>The longest value looked up; a longer entry is not valid.</summary>
    public const int MaxLength = 2048;

    /// <summary>The characters that open and close a quoted entry.</summary>
    private static readonly (char Open, char Close)[] Quotes =
    [
        ('"', '"'), ('\'', '\''), ('„', '”'), ('“', '”'), ('‘', '’'), ('‚', '’'), ('«', '»'),
    ];

    private ListEntry(string text, string value, ListShape shape, int count)
    {
        Text = text;
        Value = value;
        Shape = shape;
        Count = count;
    }

    /// <summary>The entry as typed (trimmed).</summary>
    public string Text { get; }

    /// <summary>The value to look up: quotes removed, the address of <c>Name &lt;a@x&gt;</c> or <c>mailto:</c>.</summary>
    public string Value { get; }

    /// <summary>What the value looks like (used by <see cref="ListContent.Automatic"/>).</summary>
    public ListShape Shape { get; }

    /// <summary>How many times the list holds this entry (ignoring case).</summary>
    public int Count { get; init; }

    /// <summary>Longer than <see cref="MaxLength"/> characters: not looked up.</summary>
    public bool IsTooLong => Value.Length > MaxLength;

    /// <summary>The key under which the same entry is the same row: ignoring case, DNs also ignoring their escaping.</summary>
    internal string Key => Shape == ListShape.DistinguishedName ? Dn.KeyOf(Value) : Value;

    /// <summary>The entry of one piece of text, or null when nothing is left of it.</summary>
    public static ListEntry? Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var typed = TrimSeparators(text.Trim());
        var value = Unquote(typed);
        if (value.Length == 0)
        {
            return null;
        }

        if (IsDistinguishedName(value))
        {
            return new ListEntry(typed, value, ListShape.DistinguishedName, 1);
        }

        value = Unquote(BracketedAddress(value) ?? value);
        if (PlainAddress(value) is { } address)
        {
            return new ListEntry(typed, address, ListShape.Address, 1);
        }

        return new ListEntry(typed, value, IsDomainLogon(value) ? ListShape.DomainLogon : ListShape.Text, 1);
    }

    public override string ToString() => $"ListEntry({Shape}, {Count}x)";

    /// <summary>A trailing <c>,</c> or <c>;</c> left over from the source (an escaped one stays).</summary>
    private static string TrimSeparators(string text)
    {
        while (text.Length > 0 && text[^1] is ',' or ';' && !(text.Length > 1 && text[^2] == '\\'))
        {
            text = text[..^1].TrimEnd();
        }

        return text;
    }

    /// <summary>The text without the quotes around it.</summary>
    private static string Unquote(string text)
    {
        while (text.Length > 1 && Array.Exists(Quotes, q => text[0] == q.Open && text[^1] == q.Close))
        {
            text = text[1..^1].Trim();
        }

        return text;
    }

    private static bool IsDistinguishedName(string value) =>
        Dn.TryParse(value, out var dn) && dn.Rdns.Any(r => r.Type.Equals("DC", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The address of <c>Name &lt;a@x&gt;</c> or <c>Name (a@x)</c>, null when the text is something else or holds more
    /// than one such part (a comma-separated list must not lose its first members silently).
    /// </summary>
    private static string? BracketedAddress(string value)
    {
        var open = value[^1] switch
        {
            '>' => '<',
            ')' => '(',
            _ => '\0',
        };
        if (open == '\0')
        {
            return null;
        }

        var start = value.LastIndexOf(open);
        if (start < 0)
        {
            return null;
        }

        var before = value[..start];
        if (before.Contains('>') || (before.Contains('@') && before.Contains(',')))
        {
            return null;
        }

        return PlainAddress(value[(start + 1)..^1].Trim());
    }

    /// <summary>
    /// The address of a value with one <c>@</c> and no spaces (also behind <c>mailto:</c> or <c>smtp:</c>), lower case and
    /// without surrounding punctuation; null for anything else.
    /// </summary>
    private static string? PlainAddress(string value)
    {
        if (value.StartsWith("smtp:", StringComparison.OrdinalIgnoreCase))
        {
            value = value[5..];
        }

        // A DN, a path or "DOMAIN\logon" holding an @ is no address.
        if (!value.Contains('@', StringComparison.Ordinal) || value.Contains('\\', StringComparison.Ordinal))
        {
            return null;
        }

        var address = EmailAddressText.Normalize(value);
        var at = address.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at < address.Length - 1 && address.IndexOf('@', at + 1) < 0 && !address.Any(char.IsWhiteSpace)
            ? address
            : null;
    }

    /// <summary><c>DOMAIN\logon</c>: one backslash, a domain part that could be a NetBIOS name.</summary>
    private static bool IsDomainLogon(string value)
    {
        var slash = value.IndexOf('\\', StringComparison.Ordinal);
        if (slash <= 0 || slash == value.Length - 1 || value.IndexOf('\\', slash + 1) >= 0)
        {
            return false;
        }

        return value.AsSpan(0, slash).IndexOfAny(" /=,:*?\"<>|@") < 0;
    }
}
