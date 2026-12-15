using System.Globalization;
using AdMng.Core.Pki.Ca;

namespace AdMng.Core.Pki;

/// <summary>Why a template cannot be chosen for issuance on behalf of others (docs/dev/p-certificate-services.md 3.3).</summary>
public enum SigningTemplateBlocker
{
    /// <summary>Schema version 1 (no issuance requirements).</summary>
    SchemaVersion,

    /// <summary><c>msPKI-RA-Signature</c> is not 1 (0: anyone enrolls for themselves; more: the program adds only one signature).</summary>
    AuthorizedSignatures,

    /// <summary>The RA application policies lack <i>Certificate Request Agent</i>.</summary>
    NoRequestAgentPolicy,

    /// <summary>The private key is not exportable (<c>CT_FLAG_EXPORTABLE_KEY</c>).</summary>
    KeyNotExportable,

    /// <summary>A key algorithm other than RSA (<i>nieobsługiwany w tej wersji</i>, 3.11 item 6).</summary>
    NotRsa,

    /// <summary>No enterprise CA of the snapshot publishes it.</summary>
    NotPublished,
}

/// <summary>The warnings of a selectable template (3.3), repeated in the preview.</summary>
[Flags]
public enum SigningTemplateWarnings
{
    None = 0,

    /// <summary>The subject is supplied in the request (<c>EnrolleeSuppliesSubject</c>; the dedicated non-ESC impersonation text).</summary>
    SubjectSuppliedInRequest = 0x1,

    /// <summary>CA certificate manager approval: the requests pend.</summary>
    ManagerApproval = 0x2,

    /// <summary>A key usage with <i>keyEncipherment</i> (Outlook may encrypt mail to a key the person may lose).</summary>
    KeyEncipherment = 0x4,

    /// <summary>Neither <i>Document Signing</i> nor <i>Secure Email</i>.</summary>
    NoSigningEku = 0x8,

    /// <summary>The template has P1 ESC findings.</summary>
    EscFindings = 0x10,
}

/// <summary>A template's fit for issuance on behalf of others. <see cref="ToString"/> prints the blockers and warnings, never the name.</summary>
/// <param name="TemplateCn">The template's <c>cn</c>.</param>
/// <param name="Blockers">Why it cannot be chosen (empty: selectable).</param>
/// <param name="Warnings">What the wizard and the preview warn about.</param>
public sealed record SigningTemplateFitResult(string TemplateCn, IReadOnlyList<SigningTemplateBlocker> Blockers, SigningTemplateWarnings Warnings)
{
    /// <summary>The CAs of the snapshot that publish it.</summary>
    public IReadOnlyList<CaTarget> Cas { get; init; } = [];

    /// <summary>The template can be chosen.</summary>
    public bool IsSelectable => Blockers.Count == 0;

    /// <summary>Kinds only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(SigningTemplateFitResult)}({Blockers.Count} blockers, {Warnings})");
}

/// <summary>
/// Whether a template fits issuance on behalf of others (3.3, pure over <see cref="CertificateTemplate"/>): schema ≥ 2,
/// <c>RaSignatures</c> = 1 with <i>Certificate Request Agent</i> (<see cref="PkiFlags.CertificateRequestAgent"/>) among the RA
/// application policies (MS-CERSOD example 6, the condition of the P1 ESC3 analyzer), an exportable key, RSA, published by an
/// enterprise CA. Templates that fail stay visible, disabled, with the reason.
/// </summary>
public static class SigningTemplateFit
{
    /// <summary>The fit of every template of <paramref name="snapshot"/> (with the CAs that publish each); <paramref name="findings"/> adds <see cref="SigningTemplateWarnings.EscFindings"/>.</summary>
    public static IReadOnlyList<SigningTemplateFitResult> Evaluate(PkiSnapshot snapshot, PkiEscResult? findings) =>
        throw new NotImplementedException("P2a A: SigningTemplateFit.Evaluate (3.3).");

    /// <summary>The fit of one template (without <see cref="SigningTemplateBlocker.NotPublished"/>, which needs the snapshot).</summary>
    public static SigningTemplateFitResult Evaluate(CertificateTemplate template) =>
        throw new NotImplementedException("P2a A: SigningTemplateFit.Evaluate (3.3).");
}

/// <summary>The decision of the CA's enrollment-agent restrictions for one person (3.3).</summary>
public enum AgentRestrictionVerdict
{
    /// <summary>An entry for the agent allows the template for the person.</summary>
    Allowed,

    /// <summary>The restrictions exclude the person (a row error before any submit).</summary>
    Excluded,

    /// <summary>The CA has no restrictions (the preview adds the P1 ESC3 note).</summary>
    NoRestrictions,

    /// <summary>The operator may not read them (<i>ograniczeń agentów rejestracji nie sprawdzono</i>).</summary>
    NotChecked,
}

/// <summary>
/// Decides the CA's enrollment-agent restrictions per person (3.3; pure): whether an entry for the agent (one of
/// <c>agentSids</c> – the agent account and its groups) allows the template for the person (one of <c>personSids</c> – the
/// person and their groups, expanded like U4). Deny entries win. The CA's <c>0x80094009</c> stays the final word.
/// </summary>
public static class EnrollmentAgentRestrictionCheck
{
    /// <summary>The verdict for one person.</summary>
    /// <param name="restrictions">The CA's restrictions.</param>
    /// <param name="agentSids">The agent's SID and the SIDs of its groups.</param>
    /// <param name="templateCn">The template's <c>cn</c>.</param>
    /// <param name="templateOid">The template's OID (restrictions may name either).</param>
    /// <param name="personSids">The person's SID and the SIDs of their groups.</param>
    public static AgentRestrictionVerdict Decide(CaAgentRestrictions restrictions, IReadOnlySet<string> agentSids, string templateCn, string? templateOid, IReadOnlySet<string> personSids) =>
        throw new NotImplementedException("P2a A: EnrollmentAgentRestrictionCheck.Decide (3.3).");
}
