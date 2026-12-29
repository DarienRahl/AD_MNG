using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace AdMng.Core.Pki.Requests;

/// <summary>The kind of a name of a server certificate.</summary>
public enum ServerNameKind
{
    Dns,

    IpAddress,
}

/// <summary>Why a server name, or the list of names, is refused.</summary>
public enum ServerNameProblem
{
    None,

    /// <summary>Nothing typed.</summary>
    Empty,

    /// <summary>Over <see cref="ServerNames.MaximumDnsLength"/> characters.</summary>
    TooLong,

    /// <summary>An empty label, a label over 63 characters or one that starts or ends with a hyphen.</summary>
    BadLabel,

    /// <summary>A character other than letters, digits, hyphens and dots (also: not convertible to punycode).</summary>
    BadCharacters,

    /// <summary>An asterisk elsewhere than as the whole first label with two labels after it.</summary>
    Wildcard,

    /// <summary>A DNS name that is an IP address: add it as an address.</summary>
    IsAddress,

    /// <summary>Not an IP address written in full (four decimal numbers, or IPv6).</summary>
    NotAnAddress,

    /// <summary>The unspecified or a multicast (or broadcast) address.</summary>
    ReservedAddress,

    /// <summary>The same name twice.</summary>
    Duplicate,

    /// <summary>Over <see cref="ServerNames.MaximumCount"/> names.</summary>
    TooMany,

    /// <summary>No name at all.</summary>
    NoName,
}

/// <summary>One name of a server certificate, normalized. <see cref="ToString"/> prints the kind only.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Value">The ASCII DNS name (punycode) or the canonical IP address.</param>
public sealed record ServerName(ServerNameKind Kind, string Value)
{
    /// <summary>The kind only.</summary>
    public override string ToString() => $"{nameof(ServerName)}({Kind})";
}

/// <summary>A typed name checked: the normalized name, or why it is refused. <see cref="ToString"/> prints the problem only.</summary>
/// <param name="Name">The normalized name, null when refused.</param>
/// <param name="Problem">Why it is refused.</param>
public sealed record ServerNameCheck(ServerName? Name, ServerNameProblem Problem)
{
    /// <summary>The problem only.</summary>
    public override string ToString() => $"{nameof(ServerNameCheck)}({Problem})";
}

/// <summary>A problem of one name of a list (<see cref="Index"/> -1: of the list). Counts and codes only.</summary>
/// <param name="Index">The position in the list, or -1.</param>
/// <param name="Problem">Why.</param>
public sealed record ServerNameIssue(int Index, ServerNameProblem Problem)
{
    /// <summary>The position and code only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(ServerNameIssue)}({Index}, {Problem})");
}

/// <summary>
/// The names of a server certificate (docs/dev/p2b-certificate-issuance.md 5): DNS names (letters, digits and hyphens, at most
/// 63 per label and 253 in all, <c>*.</c> only as the whole first label before two labels, other letters converted to
/// punycode) and IP addresses written in full (not unspecified or multicast). Pure.
/// </summary>
public static class ServerNames
{
    public const int MaximumCount = 100;

    public const int MaximumDnsLength = 253;

    public const int MaximumLabelLength = 63;

    /// <summary>An address when <paramref name="text"/> reads as one (also a shortened one), else a DNS name.</summary>
    public static ServerNameKind KindOf(string? text) =>
        text is not null && IPAddress.TryParse(text.Trim(), out _) ? ServerNameKind.IpAddress : ServerNameKind.Dns;

    /// <summary>Checks and normalizes a typed name.</summary>
    public static ServerNameCheck Check(ServerNameKind kind, string? text)
    {
        var trimmed = text?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return Refused(ServerNameProblem.Empty);
        }

        return kind == ServerNameKind.IpAddress ? CheckAddress(trimmed) : CheckDns(trimmed);
    }

    /// <summary>
    /// The problems of a list of names: each name is checked again, duplicates (case-insensitive) and the count. Empty: the
    /// list can be used.
    /// </summary>
    public static IReadOnlyList<ServerNameIssue> CheckAll(IReadOnlyList<ServerName> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var issues = new List<ServerNameIssue>();
        if (names.Count == 0)
        {
            issues.Add(new ServerNameIssue(-1, ServerNameProblem.NoName));
        }

        if (names.Count > MaximumCount)
        {
            issues.Add(new ServerNameIssue(-1, ServerNameProblem.TooMany));
        }

        var seen = new HashSet<(ServerNameKind, string)>();
        for (var i = 0; i < names.Count; i++)
        {
            var check = Check(names[i].Kind, names[i].Value);
            if (check.Name is not { } name)
            {
                issues.Add(new ServerNameIssue(i, check.Problem));
                continue;
            }

            if (!string.Equals(name.Value, names[i].Value, StringComparison.Ordinal))
            {
                // A name that was not normalized first: what is shown would differ from what is sent.
                issues.Add(new ServerNameIssue(i, ServerNameProblem.BadCharacters));
                continue;
            }

            if (!seen.Add((name.Kind, name.Value.ToLowerInvariant())))
            {
                issues.Add(new ServerNameIssue(i, ServerNameProblem.Duplicate));
            }
        }

        return issues;
    }

    private static ServerNameCheck CheckDns(string text)
    {
        var name = text.EndsWith('.') ? text[..^1] : text;
        if (name.Length == 0)
        {
            return Refused(ServerNameProblem.BadLabel);
        }

        var wildcard = name.StartsWith("*.", StringComparison.Ordinal);
        var rest = wildcard ? name[2..] : name;
        if (rest.Contains('*', StringComparison.Ordinal) || (!wildcard && name == "*"))
        {
            return Refused(ServerNameProblem.Wildcard);
        }

        if (!Ascii.IsValid(rest))
        {
            try
            {
                rest = new IdnMapping { UseStd3AsciiRules = true }.GetAscii(rest).ToLowerInvariant();
            }
            catch (ArgumentException)
            {
                return Refused(ServerNameProblem.BadCharacters);
            }
        }

        var labels = rest.Split('.');
        foreach (var label in labels)
        {
            if (label.Length is 0 or > MaximumLabelLength || label.StartsWith('-') || label.EndsWith('-'))
            {
                return Refused(ServerNameProblem.BadLabel);
            }

            if (!label.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            {
                return Refused(ServerNameProblem.BadCharacters);
            }
        }

        if (wildcard && labels.Length < 2)
        {
            return Refused(ServerNameProblem.Wildcard);
        }

        var ascii = wildcard ? "*." + rest : rest;
        if (ascii.Length > MaximumDnsLength)
        {
            return Refused(ServerNameProblem.TooLong);
        }

        // Digits and dots only would be read as an address by some clients.
        return labels.All(l => l.All(char.IsAsciiDigit))
            ? Refused(ServerNameProblem.IsAddress)
            : new ServerNameCheck(new ServerName(ServerNameKind.Dns, ascii), ServerNameProblem.None);
    }

    private static ServerNameCheck CheckAddress(string text)
    {
        if (!text.Contains(':', StringComparison.Ordinal))
        {
            // IPAddress.Parse accepts "10.1" and reads "010" as octal: only four plain decimal numbers count.
            var parts = text.Split('.');
            if (parts.Length != 4 || parts.Any(p => p.Length is 0 or > 3 || !p.All(char.IsAsciiDigit) || (p.Length > 1 && p[0] == '0')
                    || int.Parse(p, CultureInfo.InvariantCulture) > 255))
            {
                return Refused(ServerNameProblem.NotAnAddress);
            }
        }
        else if (text.IndexOfAny(['%', '[', ']', '/']) >= 0)
        {
            return Refused(ServerNameProblem.NotAnAddress);
        }

        if (!IPAddress.TryParse(text, out var address))
        {
            return Refused(ServerNameProblem.NotAnAddress);
        }

        var bytes = address.GetAddressBytes();
        var mapped = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        var reserved = mapped.AddressFamily == AddressFamily.InterNetwork
            ? mapped.Equals(IPAddress.Any) || mapped.Equals(IPAddress.Broadcast) || (mapped.GetAddressBytes()[0] & 0xF0) == 0xE0
            : address.Equals(IPAddress.IPv6Any) || bytes[0] == 0xFF;
        return reserved
            ? Refused(ServerNameProblem.ReservedAddress)
            : new ServerNameCheck(new ServerName(ServerNameKind.IpAddress, address.ToString()), ServerNameProblem.None);
    }

    private static ServerNameCheck Refused(ServerNameProblem problem) => new(null, problem);
}
