using System.Globalization;
using System.Text;

namespace AdMng.Core.Pki.KeyFiles;

/// <summary>Why a folder or file name derived from an account cannot be used (docs/dev/p-certificate-services.md 3.3, path checks).</summary>
public enum KeyFilePathProblem
{
    /// <summary>The name or path can be used.</summary>
    None,

    /// <summary>Nothing is left after folding (every fallback empty).</summary>
    Empty,

    /// <summary>
    /// A reserved device name (<c>CON</c>, <c>PRN</c>, <c>AUX</c>, <c>NUL</c>, <c>COM1</c>–<c>COM9</c>, <c>LPT1</c>–<c>LPT9</c>; also
    /// <c>COM0</c>, <c>LPT0</c> and the superscript <c>COM¹</c>–<c>COM³</c>, <c>LPT¹</c>–<c>LPT³</c> Windows reserves), alone or
    /// before an extension (<c>NUL.pfx</c>), in any case.
    /// </summary>
    ReservedName,

    /// <summary>The name ends with a dot or a space.</summary>
    TrailingDotOrSpace,

    /// <summary>A character Windows does not allow in a file name (<c>\ / : * ? " &lt; &gt; |</c>, control characters).</summary>
    InvalidCharacters,

    /// <summary>The full path is longer than <see cref="KeyFileNames.MaxPathLength"/>.</summary>
    TooLong,
}

/// <summary>
/// Where one person's key files go below the root folder (3.3, <c>KeyFileNames</c>): the folder <c>&lt;sAMAccountName&gt;</c>
/// (raw) and the base name of <c>&lt;base&gt;.pfx</c> / <c>&lt;base&gt;.sig</c>. <see cref="ToString"/> prints no name.
/// </summary>
/// <param name="FolderName">The person's folder below the root (the raw <c>sAMAccountName</c>).</param>
/// <param name="BaseName">The folded base name of both files.</param>
public sealed record KeyFileLayout(string FolderName, string BaseName)
{
    /// <summary><c>&lt;base&gt;.pfx</c>.</summary>
    public string PfxFileName => BaseName + KeyFileNames.PfxExtension;

    /// <summary><c>&lt;base&gt;.sig</c>.</summary>
    public string SigFileName => BaseName + KeyFileNames.SigExtension;

    /// <summary>No folder or file name.</summary>
    public override string ToString() => nameof(KeyFileLayout);
}

/// <summary>
/// The file and folder names of the key files (docs/dev/p-certificate-services.md 3.3, <i>Files</i>) – a 1:1 port of the owner's
/// scripts' rules so that existing folders keep working: the base name <c>&lt;first letter of the folded givenName&gt;&lt;folded
/// sn&gt;</c> with the fallbacks folded <c>sn</c>, folded <c>sAMAccountName</c>, folded <c>displayName</c>, folded local part of
/// <c>mail</c>, the raw <c>sAMAccountName</c>; the folding (lower case, the explicit Polish map, NFD without marks, NFC,
/// whitespace runs → <c>.</c>, only <c>[a-z0-9._-]</c>, dot runs collapsed, dots trimmed); the <c>.bak_&lt;yyyyMMdd_HHmmss&gt;</c>
/// names of re-issue (the operator's local time); the temporary names of a write in progress; and the path checks. Pure.
/// </summary>
public static class KeyFileNames
{
    /// <summary>The PKCS#12 file extension.</summary>
    public const string PfxExtension = ".pfx";

    /// <summary>The key container extension.</summary>
    public const string SigExtension = SigContainer.Extension;

    /// <summary>The infix of a renamed earlier file: <c>&lt;base&gt;.bak_&lt;yyyyMMdd_HHmmss&gt;.pfx</c>.</summary>
    public const string BackupInfix = ".bak_";

    /// <summary>The timestamp format of <see cref="BackupInfix"/> names (the operator's local time, as the scripts).</summary>
    public const string BackupTimeFormat = "yyyyMMdd_HHmmss";

    /// <summary>The folder the old scripts left for their logs; the folder scan skips it (3.6).</summary>
    public const string LegacyLogsFolder = "_logs";

    /// <summary>The longest full path the program writes (the Windows limit without the long-path prefix).</summary>
    public const int MaxPathLength = 259;

    /// <summary>The suffix of a temporary file of a write in progress (<see cref="TemporaryFileName"/>).</summary>
    public const string TemporarySuffix = ".admng-tmp";

    /// <summary>The whole names of <see cref="IsSystemMetadata"/> (the AppleDouble <c>._</c> prefix is checked apart).</summary>
    private static readonly string[] SystemMetadataNames = ["desktop.ini", "Thumbs.db", ".DS_Store"];

    private static readonly string[] ReservedNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM\u00B9", "COM\u00B2", "COM\u00B3",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT\u00B9", "LPT\u00B2", "LPT\u00B3",
    ];

    /// <summary>
    /// Folds a name to the ASCII the scripts write (<i>Łucja Żółć-Nowak</i> → <c>lucja.zolc-nowak</c>); empty for null. The
    /// steps of the scripts' <c>ConvertTo-AsciiFileName</c>: lower case (invariant); the explicit map
    /// <c>ą→a ć→c ę→e ł→l ń→n ó→o ś→s ź→z ż→z</c> (<c>ł</c> does not decompose); NFD without the non-spacing marks, NFC;
    /// whitespace runs → <c>.</c>; everything outside <c>[a-z0-9._-]</c> removed (<i>Weiß</i> → <c>wei</c>, <i>O'Brien</i> →
    /// <c>obrien</c>); dot runs collapsed; dots trimmed at both ends.
    /// </summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var lower = text.ToLowerInvariant();
        var mapped = new StringBuilder(lower.Length);
        foreach (var c in lower)
        {
            mapped.Append(c switch
            {
                'ą' => 'a',
                'ć' => 'c',
                'ę' => 'e',
                'ł' => 'l',
                'ń' => 'n',
                'ó' => 'o',
                'ś' => 's',
                'ź' => 'z',
                'ż' => 'z',
                _ => c,
            });
        }

        var decomposed = mapped.ToString().Normalize(NormalizationForm.FormD);
        var withoutMarks = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                withoutMarks.Append(c);
            }
        }

        var composed = withoutMarks.ToString().Normalize(NormalizationForm.FormC);
        var folded = new StringBuilder(composed.Length);
        var inWhiteSpace = false;
        foreach (var c in composed)
        {
            // \s+ → "." first, then [^a-z0-9._-] removed (the dot runs this leaves are collapsed below).
            if (IsRegexWhiteSpace(c))
            {
                if (!inWhiteSpace)
                {
                    folded.Append('.');
                }

                inWhiteSpace = true;
                continue;
            }

            inWhiteSpace = false;
            if (c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '-' or '_')
            {
                folded.Append(c);
            }
        }

        // .{2,} → "." and the dots trimmed at both ends.
        var result = new StringBuilder(folded.Length);
        foreach (var c in folded.ToString())
        {
            if (c == '.' && result.Length > 0 && result[^1] == '.')
            {
                continue;
            }

            result.Append(c);
        }

        return result.ToString().Trim('.');
    }

    /// <summary>
    /// The base name of a person's files with the fallbacks of 3.3 (<i>Łucja Żółć-Nowak</i> → <c>lzolc-nowak</c>): the first
    /// character of the folded <c>givenName</c> and the folded <c>sn</c>; else the folded <c>sn</c>, the folded
    /// <c>sAMAccountName</c>, the folded <c>displayName</c>, the folded local part of <c>mail</c>, the raw <c>sAMAccountName</c>.
    /// </summary>
    public static string BaseName(KeyFilePerson person)
    {
        ArgumentNullException.ThrowIfNull(person);
        var given = Fold(person.GivenName);
        var surname = Fold(person.Surname);
        if (given.Length > 0 && surname.Length > 0)
        {
            return given[..1] + surname;
        }

        var mail = person.Mail;
        var at = mail?.IndexOf('@', StringComparison.Ordinal) ?? -1;
        var mailLocalPart = at >= 0 ? mail![..at] : mail;
        foreach (var candidate in new[] { surname, Fold(person.SamAccountName), Fold(person.DisplayName), Fold(mailLocalPart) })
        {
            if (candidate.Length > 0)
            {
                return candidate;
            }
        }

        return person.SamAccountName;
    }

    /// <summary>The folder (raw <c>sAMAccountName</c>) and base name of a person.</summary>
    public static KeyFileLayout Layout(KeyFilePerson person)
    {
        ArgumentNullException.ThrowIfNull(person);
        return new KeyFileLayout(person.SamAccountName, BaseName(person));
    }

    /// <summary>
    /// <c>&lt;base&gt;.bak_&lt;yyyyMMdd_HHmmss&gt;&lt;extension&gt;</c> of a file name at <paramref name="localTime"/> (its own clock
    /// time – the caller passes the operator's local time): <c>lzolc-nowak.pfx</c> → <c>lzolc-nowak.bak_20261013_140000.pfx</c>.
    /// </summary>
    public static string BackupFileName(string fileName, DateTimeOffset localTime)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        var extension = Path.GetExtension(fileName);
        var baseName = fileName[..^extension.Length];
        return baseName + BackupInfix + localTime.ToString(BackupTimeFormat, CultureInfo.InvariantCulture) + extension;
    }

    /// <summary>
    /// The time in a <c>.bak_&lt;yyyyMMdd_HHmmss&gt;</c> name (<see cref="BackupFileName"/>; the last such infix of the name) as
    /// the clock time it was written with – the operator's local time, so <see cref="DateTimeKind.Unspecified"/>; null when the
    /// name has none or the stamp is not a valid time.
    /// </summary>
    public static DateTime? BackupTime(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        var infix = fileName.LastIndexOf(BackupInfix, StringComparison.OrdinalIgnoreCase);
        if (infix < 0 || fileName.Length < infix + BackupInfix.Length + BackupTimeFormat.Length)
        {
            return null;
        }

        var stamp = fileName.AsSpan(infix + BackupInfix.Length, BackupTimeFormat.Length);
        return DateTime.TryParseExact(stamp, BackupTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;
    }

    /// <summary>
    /// A renamed earlier file (<see cref="BackupInfix"/> anywhere in the name, case-insensitive, as the scripts' overview
    /// skips it) or a script's alternative <c>&lt;base&gt;_&lt;yyyyMMdd_HHmmss&gt;.sig</c> (3.6).
    /// </summary>
    public static bool IsBackup(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        if (fileName.Contains(BackupInfix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.Equals(Path.GetExtension(fileName), SigExtension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // "_" + 8 digits + "_" + 6 digits at the end of the name without the extension.
        var stem = Path.GetFileNameWithoutExtension(fileName);
        const int stampLength = 1 + 8 + 1 + 6;
        if (stem.Length <= stampLength)
        {
            return false;
        }

        var stamp = stem.AsSpan(stem.Length - stampLength);
        return stamp[0] == '_' && stamp[9] == '_' && IsAsciiDigits(stamp.Slice(1, 8)) && IsAsciiDigits(stamp[10..]);
    }

    /// <summary>
    /// The temporary name a new file is written under in the person's folder before it is moved into place:
    /// <c>&lt;file name&gt;.admng-tmp</c> (an extension no scan reads; the writer deletes a stale one first).
    /// </summary>
    public static string TemporaryFileName(string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        return fileName + TemporarySuffix;
    }

    /// <summary>A temporary file of an interrupted write (<see cref="TemporaryFileName"/>); the folder scan ignores it.</summary>
    public static bool IsTemporary(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return fileName.EndsWith(TemporarySuffix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A file the operating system or a file browser leaves in any folder – <c>desktop.ini</c> and <c>Thumbs.db</c> (Windows,
    /// hidden and system), <c>.DS_Store</c> and the AppleDouble <c>._&lt;name&gt;</c> companions macOS writes to a share
    /// (case-insensitive): never a key file and no content of a person folder – the ownership check counts a folder that holds
    /// only such files as empty, and the folder scan reads none of them (the store lists hidden and system files, 3.6).
    /// </summary>
    public static bool IsSystemMetadata(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        return fileName.StartsWith("._", StringComparison.Ordinal)
            || SystemMetadataNames.Contains(fileName, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The check of one folder or file name with the Windows rules (on every platform – the root folder may be a share a
    /// Windows computer reads): empty, characters Windows does not allow (<c>\ / : * ? " &lt; &gt; |</c>, control characters), a
    /// trailing dot or space (also <c>.</c> and <c>..</c>), a reserved device name alone or before an extension.
    /// </summary>
    public static KeyFilePathProblem CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return KeyFilePathProblem.Empty;
        }

        foreach (var c in name)
        {
            if (c < ' ' || c is '\\' or '/' or ':' or '*' or '?' or '"' or '<' or '>' or '|')
            {
                return KeyFilePathProblem.InvalidCharacters;
            }
        }

        if (name[^1] is '.' or ' ')
        {
            return KeyFilePathProblem.TrailingDotOrSpace;
        }

        var dot = name.IndexOf('.', StringComparison.Ordinal);
        var device = (dot < 0 ? name : name[..dot]).TrimEnd(' ');
        return ReservedNames.Contains(device, StringComparer.OrdinalIgnoreCase) ? KeyFilePathProblem.ReservedName : KeyFilePathProblem.None;
    }

    /// <summary>
    /// The check of a full path to be written: at most <see cref="MaxPathLength"/> characters and <see cref="CheckName"/> of
    /// every component below the root (a drive <c>X:\</c>, a share <c>\\server\share\</c>, the <c>\\?\</c> prefix or a leading
    /// separator; both <c>\</c> and <c>/</c> separate).
    /// </summary>
    public static KeyFilePathProblem CheckPath(string fullPath)
    {
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            return KeyFilePathProblem.Empty;
        }

        if (fullPath.Length > MaxPathLength)
        {
            return KeyFilePathProblem.TooLong;
        }

        foreach (var component in Components(fullPath))
        {
            var problem = CheckName(component);
            if (problem != KeyFilePathProblem.None)
            {
                return problem;
            }
        }

        return KeyFilePathProblem.None;
    }

    /// <summary>The components of a path below its root; empty components (repeated separators) are skipped.</summary>
    private static IEnumerable<string> Components(string path)
    {
        var rest = path;
        if (rest.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            rest = @"\\" + rest[8..];
        }
        else if (rest.StartsWith(@"\\?\", StringComparison.Ordinal) || rest.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            rest = rest[4..];
        }

        var parts = rest.Split(['\\', '/']);
        var skip = 0;
        if (rest.Length >= 2 && char.IsAsciiLetter(rest[0]) && rest[1] == ':')
        {
            // "X:" (and the empty part after "X:\").
            parts[0] = parts[0][2..];
        }
        else if (rest.Length >= 2 && IsSeparator(rest[0]) && IsSeparator(rest[1]))
        {
            // "\\server\share": two empty parts, the server and the share.
            skip = 4;
        }

        return parts.Skip(skip).Where(p => p.Length > 0);
    }

    private static bool IsSeparator(char c) => c is '\\' or '/';

    private static bool IsAsciiDigits(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>What .NET's (and PowerShell's) <c>\s</c> matches: <c>[\f\n\r\t\v\x85\p{Z}]</c>.</summary>
    private static bool IsRegexWhiteSpace(char c) =>
        c is '\f' or '\n' or '\r' or '\t' or '\v' or '\x85' || char.GetUnicodeCategory(c) is UnicodeCategory.SpaceSeparator
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
}
