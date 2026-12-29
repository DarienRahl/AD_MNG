using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.PrivilegedAccess;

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
    /// <summary><c>CT_FLAG_EXPORTABLE_KEY</c> of <c>msPKI-Private-Key-Flag</c> (MS-CRTD 2.27).</summary>
    public const uint ExportableKeyFlag = 0x10;

    /// <summary>The schema-4 cryptography setting that names the key algorithm (<c>RSA</c>, <c>ECDSA_P256</c> …).</summary>
    public const string AsymmetricAlgorithmSetting = "msPKI-Asymmetric-Algorithm";

    /// <summary>The <i>keyEncipherment</i> bit of the first byte of <c>pKIKeyUsage</c> (the X.509 bit string, MSB first).</summary>
    private const byte KeyEnciphermentBit = 0x20;

    /// <summary>
    /// The fit of every template of <paramref name="snapshot"/> (with the CAs that publish each); <paramref name="findings"/> adds
    /// <see cref="SigningTemplateWarnings.EscFindings"/> for a template with a P1 finding of the area <see cref="PkiFindingArea.Template"/>.
    /// A template no enterprise CA publishes (or only CAs without a host name, which cannot be reached) gets
    /// <see cref="SigningTemplateBlocker.NotPublished"/>. In the order of the snapshot.
    /// </summary>
    public static IReadOnlyList<SigningTemplateFitResult> Evaluate(PkiSnapshot snapshot, PkiEscResult? findings)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var flagged = findings is null
            ? []
            : findings.Findings.Where(f => f.Area == PkiFindingArea.Template && f.ObjectId is not null).Select(f => f.ObjectId!.Value).ToHashSet();
        var results = new List<SigningTemplateFitResult>(snapshot.Templates.Count);
        foreach (var template in snapshot.Templates)
        {
            var fit = Evaluate(template);
            var cas = PublishingCas(snapshot, template.Cn);
            var blockers = cas.Count == 0 ? [.. fit.Blockers, SigningTemplateBlocker.NotPublished] : fit.Blockers;
            var warnings = flagged.Contains(template.ObjectGuid) ? fit.Warnings | SigningTemplateWarnings.EscFindings : fit.Warnings;
            results.Add(fit with { Blockers = blockers, Warnings = warnings, Cas = cas });
        }

        return results;
    }

    /// <summary>
    /// The fit of one template (without <see cref="SigningTemplateBlocker.NotPublished"/>, which needs the snapshot, and without
    /// <see cref="SigningTemplateWarnings.EscFindings"/>, which needs the findings). Every blocker that applies is listed, in the
    /// order of <see cref="SigningTemplateBlocker"/>: schema 1, <c>msPKI-RA-Signature</c> other than 1, no <i>Certificate Request
    /// Agent</i> among the RA application policies, a key that is not exportable, a schema-4 key algorithm other than RSA. The
    /// warnings: the subject supplied in the request, manager approval, <i>keyEncipherment</i> in <c>pKIKeyUsage</c>, neither
    /// <i>Document Signing</i> nor <i>Secure Email</i> among the purposes the CA puts into the certificate
    /// (<see cref="CertificateTemplate.EffectiveEku"/>; an empty list or <i>Any Purpose</i> names neither).
    /// </summary>
    public static SigningTemplateFitResult Evaluate(CertificateTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var blockers = new List<SigningTemplateBlocker>();
        if (template.SchemaVersion < 2)
        {
            blockers.Add(SigningTemplateBlocker.SchemaVersion);
        }

        if (template.RaSignatures != 1)
        {
            blockers.Add(SigningTemplateBlocker.AuthorizedSignatures);
        }

        if (!template.RaApplicationPolicies.Contains(PkiFlags.CertificateRequestAgent, StringComparer.Ordinal))
        {
            blockers.Add(SigningTemplateBlocker.NoRequestAgentPolicy);
        }

        if ((template.PrivateKeyFlag & ExportableKeyFlag) == 0)
        {
            blockers.Add(SigningTemplateBlocker.KeyNotExportable);
        }

        if (!IsRsa(template))
        {
            blockers.Add(SigningTemplateBlocker.NotRsa);
        }

        var warnings = SigningTemplateWarnings.None;
        if (template.EnrolleeSuppliesSubject)
        {
            warnings |= SigningTemplateWarnings.SubjectSuppliedInRequest;
        }

        if (template.RequiresManagerApproval)
        {
            warnings |= SigningTemplateWarnings.ManagerApproval;
        }

        if (template.KeyUsage is { Length: > 0 } keyUsage && (keyUsage[0] & KeyEnciphermentBit) != 0)
        {
            warnings |= SigningTemplateWarnings.KeyEncipherment;
        }

        var purposes = template.EffectiveEku;
        if (!purposes.Contains(EoboRequestBuilder.DocumentSigningOid, StringComparer.Ordinal)
            && !purposes.Contains(EoboRequestBuilder.SecureEmailOid, StringComparer.Ordinal))
        {
            warnings |= SigningTemplateWarnings.NoSigningEku;
        }

        return new SigningTemplateFitResult(template.Cn, blockers, warnings);
    }

    /// <summary>
    /// The key algorithm is RSA: a schema-4 cryptography setting <see cref="AsymmetricAlgorithmSetting"/> that is absent or
    /// <c>RSA</c> (case-insensitive); older templates use legacy RSA providers (3.11 item 6 keeps the first version to RSA).
    /// </summary>
    public static bool IsRsa(CertificateTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return !template.CryptoSettings.TryGetValue(AsymmetricAlgorithmSetting, out var algorithm)
            || string.IsNullOrWhiteSpace(algorithm)
            || string.Equals(algorithm.Trim(), "RSA", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The CAs of <paramref name="snapshot"/> that publish the template <paramref name="templateCn"/> and can be reached (a host name).</summary>
    public static IReadOnlyList<CaTarget> PublishingCas(PkiSnapshot snapshot, string templateCn)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(templateCn);
        return [.. snapshot.EnterpriseCas
            .Where(s => s.PublishedTemplates.Contains(templateCn, StringComparer.OrdinalIgnoreCase))
            .Select(CaTarget.Of)
            .OfType<CaTarget>()
            .Distinct()];
    }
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
    /// <summary>The principals every account is a member of (Everyone, Authenticated Users): an entry naming them names everyone.</summary>
    private static readonly string[] ImplicitSids = [PrivilegedGroupCatalog.EveryoneSid, PrivilegedGroupCatalog.AuthenticatedUsersSid];

    /// <summary>The verdict for one person.</summary>
    /// <param name="restrictions">The CA's restrictions.</param>
    /// <param name="agentSids">The agent's SID and the SIDs of its groups.</param>
    /// <param name="templateCn">The template's <c>cn</c>.</param>
    /// <param name="templateOid">The template's OID (restrictions may name either).</param>
    /// <param name="personSids">The person's SID and the SIDs of their groups.</param>
    /// <remarks>
    /// <see cref="CaAgentRestrictionState.None"/> is <see cref="AgentRestrictionVerdict.NoRestrictions"/> and
    /// <see cref="CaAgentRestrictionState.NotReadable"/> is <see cref="AgentRestrictionVerdict.NotChecked"/>. With entries, an entry
    /// applies when its agent is one of <paramref name="agentSids"/> (or Everyone / Authenticated Users), its template is null
    /// (every template) or names the template by <c>cn</c> (case-insensitive) or OID, and its targets are empty (everyone), name
    /// one of <paramref name="personSids"/>, or Everyone / Authenticated Users. An applicable deny entry excludes the person
    /// whatever an allow entry says; else an applicable allow entry allows them; else the person is excluded (a CA that restricts
    /// its agents lets an agent enroll only whom an entry names). Without the agent's SIDs or the person's SIDs (another domain
    /// whose groups the window cannot read) the entries cannot be matched: <see cref="AgentRestrictionVerdict.NotChecked"/>.
    /// </remarks>
    public static AgentRestrictionVerdict Decide(CaAgentRestrictions restrictions, IReadOnlySet<string> agentSids, string templateCn, string? templateOid, IReadOnlySet<string> personSids)
    {
        ArgumentNullException.ThrowIfNull(restrictions);
        ArgumentNullException.ThrowIfNull(agentSids);
        ArgumentNullException.ThrowIfNull(templateCn);
        ArgumentNullException.ThrowIfNull(personSids);
        switch (restrictions.State)
        {
            case CaAgentRestrictionState.None:
                return AgentRestrictionVerdict.NoRestrictions;
            case CaAgentRestrictionState.NotReadable:
                return AgentRestrictionVerdict.NotChecked;
        }

        if (agentSids.Count == 0 || personSids.Count == 0)
        {
            return AgentRestrictionVerdict.NotChecked;
        }

        var allowed = false;
        foreach (var entry in restrictions.Entries)
        {
            if (!Names(agentSids, entry.AgentSid) || !NamesTemplate(entry.Template, templateCn, templateOid)
                || !(entry.TargetSids.Count == 0 || entry.TargetSids.Any(t => Names(personSids, t))))
            {
                continue;
            }

            if (!entry.Allow)
            {
                return AgentRestrictionVerdict.Excluded;
            }

            allowed = true;
        }

        return allowed ? AgentRestrictionVerdict.Allowed : AgentRestrictionVerdict.Excluded;
    }

    /// <summary>The SID is one of <paramref name="sids"/> or an implicit principal everyone has.</summary>
    private static bool Names(IReadOnlySet<string> sids, string sid) =>
        !string.IsNullOrWhiteSpace(sid)
        && (ImplicitSids.Contains(sid.Trim(), StringComparer.OrdinalIgnoreCase)
            || sids.Any(s => string.Equals(s, sid.Trim(), StringComparison.OrdinalIgnoreCase)));

    private static bool NamesTemplate(string? template, string templateCn, string? templateOid) =>
        template is null
        || string.Equals(template.Trim(), templateCn, StringComparison.OrdinalIgnoreCase)
        || (templateOid is { Length: > 0 } && string.Equals(template.Trim(), templateOid, StringComparison.Ordinal));
}
