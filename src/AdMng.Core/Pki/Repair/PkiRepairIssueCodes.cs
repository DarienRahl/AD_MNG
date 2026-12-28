using AdMng.Core.Batch;

namespace AdMng.Core.Pki.Repair;

/// <summary>
/// The validation codes of a repair plan (docs/dev/p3-pki-remediation.md 3.1), shown as <c>Issue.&lt;code&gt;</c> like
/// <see cref="IssueCodes"/>; none takes an argument. A plan with an error is not executed. The general codes
/// (<see cref="IssueCodes.NotFound"/>, <see cref="IssueCodes.NotWritable"/>, <see cref="IssueCodes.SecurityNotReadable"/>,
/// <see cref="IssueCodes.SecurityNotWritable"/>) are used too.
/// </summary>
public static class PkiRepairIssueCodes
{
    /// <summary>The object is not a certificate template of the Certificate Templates container (error).</summary>
    public const string NotATemplate = "PkiRepairNotATemplate";

    /// <summary>A chosen repair needs another schema version of the template (error).</summary>
    public const string TemplateVersion = "PkiRepairTemplateVersion";

    /// <summary>The template already names a policy an authorized signature must carry; it is not rewritten (error).</summary>
    public const string ExistingSignaturePolicy = "PkiRepairExistingSignaturePolicy";

    /// <summary>The DACL holds nothing the repair could take away (error: the choice is out of date).</summary>
    public const string NothingToRemove = "PkiRepairNothingToRemove";

    /// <summary>The right comes from inherited or inheriting entries only (error).</summary>
    public const string InheritedOnly = "PkiRepairInheritedOnly";

    /// <summary>The write right is the ownership only (error).</summary>
    public const string OwnerOnly = "PkiRepairOwnerOnly";

    /// <summary>The template already is as the repair would leave it (information: nothing is written for it).</summary>
    public const string AlreadySet = "PkiRepairAlreadySet";

    /// <summary>A permission repair without a chosen principal (error).</summary>
    public const string NoTrustee = "PkiRepairNoTrustee";

    /// <summary>A chosen principal is Tier 0; the program never takes rights from Tier 0 (error).</summary>
    public const string Tier0Trustee = "PkiRepairTier0Trustee";

    /// <summary>Every code of this class (each needs an English and a Polish text).</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        NotATemplate, TemplateVersion, ExistingSignaturePolicy, NothingToRemove, InheritedOnly, OwnerOnly, AlreadySet, NoTrustee,
        Tier0Trustee,
    ];
}
