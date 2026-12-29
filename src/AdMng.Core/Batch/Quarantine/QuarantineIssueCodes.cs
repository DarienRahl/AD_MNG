namespace AdMng.Core.Batch.Quarantine;

/// <summary>
/// The issue codes of the inactive accounts wizard (docs/dev/p3-inactive-wizard.md 7, p3-inactive-delete.md 7), translated through
/// <c>Issue.&lt;code&gt;</c> like <see cref="IssueCodes"/>. They are not part of <see cref="IssueCodes"/>. A code with
/// placeholders takes <see cref="ValidationIssue.Arguments"/> as documented.
/// </summary>
public static class QuarantineIssueCodes
{
    /// <summary>The object is protected from accidental deletion: it is disabled and noted, but not moved (warning).</summary>
    public const string QuarantineStaysInPlace = "QuarantineStaysInPlace";

    /// <summary>The object is privileged and the operator chose it (warning).</summary>
    public const string QuarantinePrivileged = "QuarantinePrivileged";

    /// <summary>
    /// The description with the note would be longer than the attribute allows ({0} its length, {1} the maximum); nothing of
    /// the object is changed (error).
    /// </summary>
    public const string QuarantineNoteTooLong = "QuarantineNoteTooLong";

    /// <summary><c>description</c> has more than one value; nothing of the object is changed (error).</summary>
    public const string QuarantineDescriptionMultiValued = "QuarantineDescriptionMultiValued";

    /// <summary>The operator's note text is not valid: too long, more than one line, or it holds the marker (error).</summary>
    public const string QuarantineNoteTextInvalid = "QuarantineNoteTextInvalid";

    /// <summary>The description already holds the marker of this date, so the note is not written again (info).</summary>
    public const string QuarantineAlreadyNoted = "QuarantineAlreadyNoted";

    /// <summary>
    /// The quarantine target is not an organizational unit or container of the domain, or is the domain head or inside
    /// OU=Domain Controllers; nothing is changed (error).
    /// </summary>
    public const string QuarantineTargetInvalid = "QuarantineTargetInvalid";

    /// <summary>The account is one the wizard never offers (own account, critical system object, domain controller …) (error).</summary>
    public const string QuarantineNeverOffered = "QuarantineNeverOffered";

    /// <summary>
    /// The account may not be deleted: it is enabled, outside the quarantine, noted too recently, never offered or blocked
    /// (docs/dev/p3-inactive-delete.md 4) (error).
    /// </summary>
    public const string QuarantineNotDeletable = "QuarantineNotDeletable";

    /// <summary>The child objects of the account are deleted with it; {0} their number (warning).</summary>
    public const string QuarantineDeletesChildren = "QuarantineDeletesChildren";

    /// <summary>Every code (for the completeness test of the localized texts).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        QuarantineStaysInPlace, QuarantinePrivileged, QuarantineNoteTooLong, QuarantineDescriptionMultiValued,
        QuarantineNoteTextInvalid, QuarantineAlreadyNoted, QuarantineTargetInvalid, QuarantineNeverOffered,
        QuarantineNotDeletable, QuarantineDeletesChildren,
    ];
}
