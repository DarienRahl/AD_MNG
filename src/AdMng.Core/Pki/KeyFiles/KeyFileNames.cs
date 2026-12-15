namespace AdMng.Core.Pki.KeyFiles;

/// <summary>Why a folder or file name derived from an account cannot be used (docs/dev/p-certificate-services.md 3.3, path checks).</summary>
public enum KeyFilePathProblem
{
    /// <summary>The name or path can be used.</summary>
    None,

    /// <summary>Nothing is left after folding (every fallback empty).</summary>
    Empty,

    /// <summary>A reserved device name (<c>CON</c>, <c>PRN</c>, <c>AUX</c>, <c>NUL</c>, <c>COM1</c>–<c>COM9</c>, <c>LPT1</c>–<c>LPT9</c>).</summary>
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

    /// <summary>Folds a name to the ASCII the scripts write (<i>Łucja Żółć-Nowak</i> → <c>lucja.zolc-nowak</c>); empty for null.</summary>
    public static string Fold(string? text) =>
        throw new NotImplementedException("P2a A: KeyFileNames.Fold (3.3).");

    /// <summary>The base name of a person's files with the fallbacks of 3.3 (<i>Łucja Żółć-Nowak</i> → <c>lzolc-nowak</c>).</summary>
    public static string BaseName(KeyFilePerson person) =>
        throw new NotImplementedException("P2a A: KeyFileNames.BaseName (3.3).");

    /// <summary>The folder (raw <c>sAMAccountName</c>) and base name of a person.</summary>
    public static KeyFileLayout Layout(KeyFilePerson person) =>
        throw new NotImplementedException("P2a A: KeyFileNames.Layout (3.3).");

    /// <summary><c>&lt;base&gt;.bak_&lt;yyyyMMdd_HHmmss&gt;&lt;extension&gt;</c> of a file name at <paramref name="localTime"/>.</summary>
    public static string BackupFileName(string fileName, DateTimeOffset localTime) =>
        throw new NotImplementedException("P2a A: KeyFileNames.BackupFileName (3.3).");

    /// <summary>A renamed earlier file (<see cref="BackupInfix"/>) or a script's alternative <c>&lt;base&gt;_&lt;time&gt;.sig</c> (3.6).</summary>
    public static bool IsBackup(string fileName) =>
        throw new NotImplementedException("P2a A: KeyFileNames.IsBackup (3.3, 3.6).");

    /// <summary>The temporary name a new file is written under in the person's folder before it is moved into place.</summary>
    public static string TemporaryFileName(string fileName) =>
        throw new NotImplementedException("P2a A: KeyFileNames.TemporaryFileName (3.3).");

    /// <summary>A temporary file of an interrupted write (<see cref="TemporaryFileName"/>); the folder scan ignores it.</summary>
    public static bool IsTemporary(string fileName) =>
        throw new NotImplementedException("P2a A: KeyFileNames.IsTemporary (3.3).");

    /// <summary>The check of one folder or file name (reserved names, trailing dot or space, invalid characters).</summary>
    public static KeyFilePathProblem CheckName(string name) =>
        throw new NotImplementedException("P2a A: KeyFileNames.CheckName (3.3).");

    /// <summary>The check of a full path to be written (every component and <see cref="MaxPathLength"/>).</summary>
    public static KeyFilePathProblem CheckPath(string fullPath) =>
        throw new NotImplementedException("P2a A: KeyFileNames.CheckPath (3.3).");
}
