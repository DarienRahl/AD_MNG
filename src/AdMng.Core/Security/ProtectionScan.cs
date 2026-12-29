using System.Globalization;

namespace AdMng.Core.Security;

/// <summary>
/// What <see cref="DeletionProtectionReader.ScanBelowAsync"/> found below an object (docs/dev/p5-protection.md 4 and 6): counts
/// and at most <see cref="MaxNames"/> names of protected objects. The names are directory data: they are shown and dropped,
/// never logged or written (<see cref="ToString"/> gives counts only). An object the account cannot list is not seen.
/// </summary>
/// <param name="Checked">The objects below that were read, the unreadable ones included.</param>
/// <param name="Protected">Those whose permissions deny Everyone to delete them.</param>
/// <param name="Unreadable">Those whose permissions could not be read.</param>
/// <param name="Names">The names of the first protected objects found.</param>
public sealed record ProtectionScan(int Checked, int Protected, int Unreadable, IReadOnlyList<string> Names)
{
    /// <summary>The most names kept.</summary>
    public const int MaxNames = 5;

    /// <summary>The names as a list, with an ellipsis when there are more protected objects than names; empty when none.</summary>
    public string NamesText => Names.Count == 0
        ? string.Empty
        : string.Join(", ", Names) + (Protected > Names.Count ? ", …" : string.Empty);

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"ProtectionScan {{ Checked = {Checked}, Protected = {Protected}, Unreadable = {Unreadable} }}");
}
