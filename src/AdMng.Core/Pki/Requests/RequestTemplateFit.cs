using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Requests;

/// <summary>Why a template cannot take a request (docs/dev/p2b-certificate-issuance.md 4).</summary>
public enum RequestTemplateBlocker
{
    /// <summary>The CA builds the names from AD: it would name the operator's own account.</summary>
    NamesFromDirectory,

    /// <summary>A purpose that signs in (or none): a typed or foreign name could sign in.</summary>
    AllowsSignIn,

    /// <summary>A CA template.</summary>
    CertificationAuthority,

    /// <summary>Authorized signatures are required; this stage signs nothing.</summary>
    AuthorizedSignatures,

    /// <summary>The key's algorithm is not the template's.</summary>
    KeyAlgorithm,

    /// <summary>The key is below the template's minimum size.</summary>
    KeyTooSmall,

    /// <summary>The request names another template inside.</summary>
    OtherTemplateNamed,

    /// <summary>The request carries application policies and the template is version 1 (ESC15).</summary>
    ApplicationPoliciesOnVersion1,

    /// <summary>Server kind: no Server Authentication.</summary>
    NotServerTemplate,

    /// <summary>Server kind: the key would have to wait for a certificate manager.</summary>
    ManagerApproval,

    /// <summary>Server kind: the template does not allow key export.</summary>
    KeyNotExportable,
}

/// <summary>The warnings of a selectable template, repeated in the preview.</summary>
[Flags]
public enum RequestTemplateWarnings
{
    None = 0,

    /// <summary>File kind: the request will wait for a certificate manager.</summary>
    ManagerApproval = 0x1,

    /// <summary>A wildcard name.</summary>
    Wildcard = 0x2,

    /// <summary>No subject alternative name (current clients ignore the common name).</summary>
    NoAlternativeName = 0x4,

    /// <summary>E-mail or URI names.</summary>
    EmailOrUriNames = 0x8,

    /// <summary>The template has ESC findings.</summary>
    EscFindings = 0x10,
}

/// <summary>What the template rules need of a request (file kind) or of the typed names (server kind).</summary>
/// <param name="Kind">The kind.</param>
public sealed record RequestFacts(CertificateRequestKind Kind)
{
    /// <summary>The key's algorithm (the program's keys are RSA).</summary>
    public RequestKeyAlgorithm KeyAlgorithm { get; init; } = RequestKeyAlgorithm.Rsa;

    /// <summary>The key's size; null for a key the program makes to the template's size.</summary>
    public int? KeySize { get; init; }

    /// <summary>The template the request names.</summary>
    public RequestedTemplate NamedTemplate { get; init; } = RequestedTemplate.None;

    /// <summary>The request carries application policies.</summary>
    public bool CarriesApplicationPolicies { get; init; }

    /// <summary>A common name or DNS name has an asterisk.</summary>
    public bool HasWildcard { get; init; }

    /// <summary>The request has a subject alternative name.</summary>
    public bool HasAlternativeName { get; init; } = true;

    /// <summary>E-mail or URI names.</summary>
    public bool HasEmailOrUriNames { get; init; }

    /// <summary>The facts of a request from a file.</summary>
    public static RequestFacts Of(CertificateRequestInfo request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return new RequestFacts(CertificateRequestKind.FromFile)
        {
            KeyAlgorithm = request.KeyAlgorithm,
            KeySize = request.KeySize,
            NamedTemplate = request.Template,
            CarriesApplicationPolicies = request.CarriesApplicationPolicies,
            HasWildcard = request.HostNames.Any(n => n.Contains('*', StringComparison.Ordinal)),
            HasAlternativeName = request.Names.Count > 0,
            HasEmailOrUriNames = request.Names.Any(n => n.Kind is RequestNameKind.Email or RequestNameKind.Uri),
        };
    }

    /// <summary>The facts of a server certificate with <paramref name="names"/> (a new RSA key).</summary>
    public static RequestFacts Server(IReadOnlyList<ServerName> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return new RequestFacts(CertificateRequestKind.ServerKey)
        {
            HasWildcard = names.Any(n => n.Value.Contains('*', StringComparison.Ordinal)),
            HasAlternativeName = names.Count > 0,
        };
    }

    /// <summary>The kind and algorithm only.</summary>
    public override string ToString() => $"{nameof(RequestFacts)}({Kind}, {KeyAlgorithm})";
}

/// <summary>A template's fit for a request. <see cref="ToString"/> prints the blockers and warnings, never the name.</summary>
/// <param name="Template">The template.</param>
/// <param name="Blockers">Why it cannot be chosen (all reasons).</param>
/// <param name="Warnings">What to say when it is chosen.</param>
public sealed record RequestTemplateFitResult(CertificateTemplate Template, IReadOnlyList<RequestTemplateBlocker> Blockers, RequestTemplateWarnings Warnings)
{
    /// <summary>The template can be chosen.</summary>
    public bool IsSelectable => Blockers.Count == 0;

    /// <summary>Kinds only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(RequestTemplateFitResult)}({Blockers.Count} blockers, {Warnings})");
}

/// <summary>
/// Whether a template takes a certificate request (docs/dev/p2b-certificate-issuance.md 4; pure over
/// <see cref="CertificateTemplate"/>). Templates that fail stay visible with every reason.
/// </summary>
public static class RequestTemplateFit
{
    /// <summary><c>CT_FLAG_IS_CA</c> and <c>CT_FLAG_IS_CROSS_CA</c> of the general flags.</summary>
    private const uint CertificationAuthorityFlags = 0x80 | 0x800;

    /// <summary>The largest RSA key the program makes.</summary>
    private const int MaximumRsaKeySize = 16384;

    /// <summary>The key algorithm a template asks for (schema 3 and 4 name it; older templates use RSA providers).</summary>
    public static RequestKeyAlgorithm RequiredAlgorithm(CertificateTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (!template.CryptoSettings.TryGetValue(SigningTemplateFit.AsymmetricAlgorithmSetting, out var setting) || string.IsNullOrWhiteSpace(setting))
        {
            return RequestKeyAlgorithm.Rsa;
        }

        var value = setting.Trim();
        return value.Equals("RSA", StringComparison.OrdinalIgnoreCase) ? RequestKeyAlgorithm.Rsa
            : value.StartsWith("ECDSA", StringComparison.OrdinalIgnoreCase) || value.StartsWith("ECDH", StringComparison.OrdinalIgnoreCase)
                ? RequestKeyAlgorithm.Ecdsa
                : RequestKeyAlgorithm.Other;
    }

    /// <summary>The fit of one template.</summary>
    public static RequestTemplateFitResult Evaluate(CertificateTemplate template, RequestFacts facts, bool hasEscFindings = false)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(facts);
        var server = facts.Kind == CertificateRequestKind.ServerKey;
        var purposes = template.Ekus.Concat(template.ApplicationPolicies).Distinct(StringComparer.Ordinal).ToList();
        var blockers = new List<RequestTemplateBlocker>();
        if (!template.EnrolleeSuppliesSubject)
        {
            blockers.Add(RequestTemplateBlocker.NamesFromDirectory);
        }

        if (PkiFlags.IsClientAuth(purposes) || PkiFlags.IsEnrollmentAgent(purposes) || purposes.Contains(PkiFlags.KdcAuthentication, StringComparer.Ordinal))
        {
            blockers.Add(RequestTemplateBlocker.AllowsSignIn);
        }

        if ((template.GeneralFlag & CertificationAuthorityFlags) != 0)
        {
            blockers.Add(RequestTemplateBlocker.CertificationAuthority);
        }

        if (template.RequiresAuthorizedSignature)
        {
            blockers.Add(RequestTemplateBlocker.AuthorizedSignatures);
        }

        var algorithm = RequiredAlgorithm(template);
        if (facts.KeyAlgorithm != algorithm)
        {
            blockers.Add(RequestTemplateBlocker.KeyAlgorithm);
        }
        else if (facts.KeySize is { } size ? size < (template.MinimalKeySize ?? 0) : EoboRequestBuilder.KeySize(template) > MaximumRsaKeySize)
        {
            blockers.Add(RequestTemplateBlocker.KeyTooSmall);
        }

        if (facts.NamedTemplate.IsNamed && !facts.NamedTemplate.Matches(template))
        {
            blockers.Add(RequestTemplateBlocker.OtherTemplateNamed);
        }

        if (facts.CarriesApplicationPolicies && template.SchemaVersion < 2)
        {
            blockers.Add(RequestTemplateBlocker.ApplicationPoliciesOnVersion1);
        }

        if (server)
        {
            if (!purposes.Contains(PkiFlags.ServerAuthentication, StringComparer.Ordinal))
            {
                blockers.Add(RequestTemplateBlocker.NotServerTemplate);
            }

            if (template.RequiresManagerApproval)
            {
                blockers.Add(RequestTemplateBlocker.ManagerApproval);
            }

            if ((template.PrivateKeyFlag & SigningTemplateFit.ExportableKeyFlag) == 0)
            {
                blockers.Add(RequestTemplateBlocker.KeyNotExportable);
            }
        }

        var warnings = RequestTemplateWarnings.None;
        if (!server && template.RequiresManagerApproval)
        {
            warnings |= RequestTemplateWarnings.ManagerApproval;
        }

        if (facts.HasWildcard)
        {
            warnings |= RequestTemplateWarnings.Wildcard;
        }

        if (!facts.HasAlternativeName)
        {
            warnings |= RequestTemplateWarnings.NoAlternativeName;
        }

        if (facts.HasEmailOrUriNames)
        {
            warnings |= RequestTemplateWarnings.EmailOrUriNames;
        }

        if (hasEscFindings)
        {
            warnings |= RequestTemplateWarnings.EscFindings;
        }

        return new RequestTemplateFitResult(template, blockers, warnings);
    }

    /// <summary>
    /// The fit of every template <paramref name="ca"/> publishes, in the order of the snapshot; <paramref name="findings"/>
    /// adds <see cref="RequestTemplateWarnings.EscFindings"/>. A published name without a readable template is left out.
    /// </summary>
    public static IReadOnlyList<RequestTemplateFitResult> ForCa(PkiSnapshot snapshot, CaTarget ca, RequestFacts facts, PkiEscResult? findings)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(ca);
        ArgumentNullException.ThrowIfNull(facts);
        var published = PublishedBy(snapshot, ca);
        return [.. snapshot.Templates
            .Where(t => published.Contains(t.Cn))
            .Select(t => Evaluate(t, facts, HasFindings(findings, t)))];
    }

    /// <summary>The template names the CA's enrollment service lists.</summary>
    internal static HashSet<string> PublishedBy(PkiSnapshot snapshot, CaTarget ca) =>
        snapshot.EnterpriseCas
            .Where(s => CaTarget.Of(s) == ca)
            .SelectMany(s => s.PublishedTemplates)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The template has a finding of the area <see cref="PkiFindingArea.Template"/>.</summary>
    internal static bool HasFindings(PkiEscResult? findings, CertificateTemplate template) =>
        findings is not null && findings.Any(f => f.Area == PkiFindingArea.Template && f.ObjectId == template.ObjectGuid);
}
