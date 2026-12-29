using AdMng.Core.ActiveDirectory;
using AdMng.Testing.Pki;

namespace AdMng.Testing;

/// <summary>The template cn values of <see cref="FakeDirectoryBuilder.AddCertificateRequestSample(SampleCompany, PublicKeySample)"/> by role.</summary>
public static class CertificateRequestTemplates
{
    /// <summary>A server template: names from the request, Server Authentication only, an exportable RSA key.</summary>
    public const string Server = "Serwer-WWW-Eksportowalny";

    /// <summary>The same with a key that cannot be exported.</summary>
    public const string ServerNotExportable = "Serwer-WWW-Bez-Eksportu";

    /// <summary>The same with CA certificate manager approval (file requests wait).</summary>
    public const string ServerWithApproval = "Urządzenie-Z-Zatwierdzeniem";

    /// <summary>A schema-4 server template with an ECDSA P-256 key.</summary>
    public const string ServerEcc = "Serwer-ECC";

    /// <summary>Client and Server Authentication with names from the request (not offered).</summary>
    public const string ClientAndServer = "Komputer-Klient-Serwer";

    /// <summary>Every template of the sample (all published by the issuing CA).</summary>
    public static IReadOnlyList<string> All { get; } = [Server, ServerNotExportable, ServerWithApproval, ServerEcc, ClientAndServer];
}

/// <summary>
/// P2b (docs/dev/p2b-certificate-issuance.md 10): the server templates of the certificate request tests, on top of
/// <see cref="AddPublicKeySample"/>. Synthetic data only.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    /// <summary>Seeds <see cref="AddPublicKeySample"/> first, then <see cref="AddCertificateRequestSample(SampleCompany, PublicKeySample)"/>.</summary>
    public PublicKeySample AddCertificateRequestSample(SampleCompany company) => AddCertificateRequestSample(company, AddPublicKeySample(company));

    /// <summary>
    /// Adds the templates of <see cref="CertificateRequestTemplates"/> (Enroll for the domain computers and GG_IT), published by
    /// the issuing CA. Returns the sample with the new templates in its map.
    /// </summary>
    public PublicKeySample AddCertificateRequestSample(SampleCompany company, PublicKeySample pki)
    {
        ArgumentNullException.ThrowIfNull(company);
        ArgumentNullException.ThrowIfNull(pki);
        var da = $"{DomainSid}-{WellKnownRids.DomainAdmins}";
        var ea = pki.EnterpriseAdminsSid;
        FakeAce[] enroll = [Enroll($"{DomainSid}-{WellKnownRids.DomainComputers}"), Enroll(SidOf(company.GroupIt))];
        var templates = new Dictionary<string, string>(pki.Templates, StringComparer.Ordinal);
        var number = 80;
        const int EnrolleeSuppliesSubject = 0x1;
        const int ExportableKey = 0x01010010;
        const int KeyNotExportable = 0x01010000;
        const int ManagerApproval = 0x2;
        void Add(string cn, string display, int schema, string[] ekus, int privateKeyFlag, int enrollmentFlag = 0,
            IReadOnlyDictionary<string, object?>? more = null)
        {
            var attributes = TemplateAttributes(cn, schema, EnrolleeSuppliesSubject, enrollmentFlag, ekus, ++number, machine: true);
            attributes[Attr.DisplayName] = display;
            attributes["msPKI-Private-Key-Flag"] = privateKeyFlag;
            foreach (var (key, value) in more ?? new Dictionary<string, object?>())
            {
                attributes[key] = value;
            }

            attributes[Attr.NtSecurityDescriptor] = TemplateSecurity(da, ea, enroll);
            templates[cn] = AddCertificateTemplate(cn, attributes);
        }

        string[] server = [PkiSamples.ServerAuthentication];
        Add(CertificateRequestTemplates.Server, "Serwer WWW (eksportowalny)", 2, server, ExportableKey);
        Add(CertificateRequestTemplates.ServerNotExportable, "Serwer WWW (bez eksportu)", 2, server, KeyNotExportable);
        Add(CertificateRequestTemplates.ServerWithApproval, "Urządzenie z zatwierdzeniem", 2, server, ExportableKey, ManagerApproval);
        Add(CertificateRequestTemplates.ServerEcc, "Serwer ECC", 4, server, ExportableKey, more: new Dictionary<string, object?>
        {
            ["msPKI-RA-Application-Policies"] = "msPKI-Asymmetric-Algorithm`PZPWSTR`ECDSA_P256`msPKI-Hash-Algorithm`PZPWSTR`SHA256`",
            ["msPKI-Minimal-Key-Size"] = 256,
        });
        Add(CertificateRequestTemplates.ClientAndServer, "Komputer (klient i serwer)", 2,
            [PkiSamples.ClientAuthentication, PkiSamples.ServerAuthentication], ExportableKey);

        Session.SetValues(pki.IssuingCa, "certificateTemplates",
            [.. Session.GetValues(pki.IssuingCa, "certificateTemplates").Concat(CertificateRequestTemplates.All).Distinct(StringComparer.Ordinal)]);

        return pki with { Templates = templates };
    }
}
