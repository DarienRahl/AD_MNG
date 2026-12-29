using System.Globalization;

namespace AdMng.Core.Security;

/// <summary>
/// Rights that must be in a DACL (<see cref="Present"/> true) or must not (false): what an option wants of the DACL of an
/// object or of its parent (docs/dev/p5-acl.md). <see cref="PermissionOptionRules.Delta(IReadOnlyList{AceSpec}, IReadOnlyList{AceRequirement})"/>
/// turns a set of requirements into the delta that reaches them. A plan step carries the requirements
/// (<see cref="Batch.PlannedChange.AceRequirements"/>), so that the executor can compute the delta again from the DACL it
/// reads.
/// </summary>
/// <param name="Qualifier">Allow or deny entry.</param>
/// <param name="TrusteeSid">The trustee.</param>
/// <param name="ObjectType">The extended right or property of an object ACE; null for a plain ACE.</param>
/// <param name="Mask">The rights (<see cref="DirectoryAccessMask"/> bits).</param>
/// <param name="Present">The rights must be there (true) or must not be there (false).</param>
public sealed record AceRequirement(AceQualifier Qualifier, string TrusteeSid, Guid? ObjectType, int Mask, bool Present)
{
    /// <summary>Display name of the trustee for the preview and the export (never written to the directory).</summary>
    public string? TrusteeName { get; init; }

    /// <summary>Qualifier, rights and direction only (no SID, no name: they are directory data).</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"AceRequirement {{ {(Present ? "present" : "absent")} {Qualifier} 0x{Mask:X} }}");
}
