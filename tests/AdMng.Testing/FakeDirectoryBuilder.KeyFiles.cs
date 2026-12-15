using AdMng.Core.ActiveDirectory;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Testing;

/// <summary>The template cn values of <see cref="FakeDirectoryBuilder.AddKeyFileSample(SampleCompany, PublicKeySample)"/> by role.</summary>
public static class KeyFileTemplates
{
    /// <summary>
    /// The fitting signing template (docs/dev/p-certificate-services.md 3.3, the CA preparation): schema 2, one authorized
    /// signature with <i>Certificate Request Agent</i>, an exportable RSA key, <i>Document Signing</i> and <i>Secure Email</i>, a
    /// signature-only key usage, the subject built from AD.
    /// </summary>
    public const string Signing = "Podpis-Dokumentów";

    /// <summary>The same without the RA requirement (<c>msPKI-RA-Signature</c> 0): anyone enrolls for themselves.</summary>
    public const string SigningWithoutAgent = "Podpis-Bez-Agenta";

    /// <summary>The same with a key that cannot be exported.</summary>
    public const string SigningKeyNotExportable = "Podpis-Klucz-Nieeksportowalny";

    /// <summary>A schema-4 signing template with an ECDSA P-256 key (<i>nieobsługiwany w tej wersji</i>).</summary>
    public const string SigningEcc = "Podpis-ECC";

    /// <summary>The fitting template with the subject supplied in the request (the impersonation warning, not ESC1).</summary>
    public const string SigningSubjectInRequest = "Podpis-Nazwa-Z-Żądania";

    /// <summary>An enrollment-agent template without manager approval (the lasting P1 ESC3 finding).</summary>
    public const string AgentWithoutApproval = "Agent-Rejestracji-Bez-Zatwierdzenia";

    /// <summary>Every template of the sample (all published by the issuing CA).</summary>
    public static IReadOnlyList<string> All { get; } =
        [Signing, SigningWithoutAgent, SigningKeyNotExportable, SigningEcc, SigningSubjectInRequest, AgentWithoutApproval];
}

/// <summary>
/// P2a (docs/dev/p-certificate-services.md 3.9, 3.13 item A): the signing templates, the people and the <c>crossRef</c> objects
/// of the key-file tests, on top of <see cref="AddPublicKeySample"/> (which stays unchanged). Synthetic data only.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    /// <summary>The NetBIOS name of the sample's second domain of the forest (a <c>crossRef</c> only – no objects).</summary>
    public const string KeyFileChildNetBios = "ODDZIAL";

    /// <summary>The DNS name of the sample's second domain.</summary>
    public const string KeyFileChildDomain = "oddzial.contoso.test";

    /// <summary>Seeds the PKI of <see cref="AddPublicKeySample"/> first, then <see cref="AddKeyFileSample(SampleCompany, PublicKeySample)"/>.</summary>
    public KeyFileSample AddKeyFileSample(SampleCompany company) => AddKeyFileSample(company, AddPublicKeySample(company));

    /// <summary>
    /// The key-file sample on top of <see cref="AddPublicKeySample"/> (call that first and pass its result):
    /// <list type="bullet">
    /// <item>the templates of <see cref="KeyFileTemplates"/>, all published by the issuing CA (<i>Kontoso Wystawiający CA</i>): the
    /// fitting signing template (Enroll for the agents' group and the staff group), one without the RA requirement, one with a
    /// key that cannot be exported, a schema-4 ECC one, one with the subject supplied in the request, and an agent template
    /// without approval (Enroll for GG_IT);</item>
    /// <item>in <c>OU=Podpis dokumentów</c> the people of <see cref="KeyFileSamples"/> with their <c>sAMAccountName</c>, UPN,
    /// <c>mail</c> and <c>objectSid</c> – Łucja Żółć-Nowak, Jan de la Cruz and the disabled Grzegorz Brzęczyszczykiewicz
    /// without <c>mail</c> and UPN – and the operator <i>Operator IT</i> with <see cref="KeyFileSamples.AgentEmail"/>;</item>
    /// <item>GG_Podpis_Dokumentow (Łucja, Grzegorz and the nested GG_Podpis_Zarzad with Jan) and GG_Agenci_Rejestracji (the
    /// operator);</item>
    /// <item><c>crossRef</c> objects in <c>CN=Partitions</c>: the domain's with <c>nETBIOSName</c>
    /// <see cref="KeyFileSamples.NetBiosDomain"/> (added to an existing one), a second domain of the forest
    /// (<see cref="KeyFileChildDomain"/>, <see cref="KeyFileChildNetBios"/>) and the configuration partition's without a
    /// NetBIOS name.</item>
    /// </list>
    /// </summary>
    public KeyFileSample AddKeyFileSample(SampleCompany company, PublicKeySample pki)
    {
        ArgumentNullException.ThrowIfNull(company);
        ArgumentNullException.ThrowIfNull(pki);
        var da = $"{DomainSid}-{WellKnownRids.DomainAdmins}";
        var ea = pki.EnterpriseAdminsSid;

        // The people.
        var ou = AddOu("Podpis dokumentów", company.CompanyOu);
        string Person(string givenName, string surname, KeyFilePerson sample, bool disabled = false) =>
            AddUser(givenName, surname, ou, new Dictionary<string, object?>
            {
                [Attr.SamAccountName] = sample.SamAccountName,
                [Attr.UserPrincipalName] = sample.UserPrincipalName,
                [Attr.Mail] = sample.Mail,
                [Attr.ObjectSid] = sample.ObjectSid,
                [Attr.DisplayName] = sample.DisplayName,
                [Attr.UserAccountControl] = (int)(disabled
                    ? UserAccountControl.NormalAccount | UserAccountControl.AccountDisable
                    : UserAccountControl.NormalAccount),
            });
        var lucja = Person("Łucja", "Żółć-Nowak", KeyFileSamples.Lucja);
        var jan = Person("Jan", "de la Cruz", KeyFileSamples.Jan);
        var disabled = Person("Grzegorz", "Brzęczyszczykiewicz", KeyFileSamples.Disabled, disabled: true);
        var operatorAccount = AddUser("Operator", "IT", company.ItOu, new Dictionary<string, object?>
        {
            [Attr.SamAccountName] = "operator.it",
            [Attr.UserPrincipalName] = "operator.it@" + DomainDnsName,
            [Attr.Mail] = KeyFileSamples.AgentEmail,
        });

        // The groups: the staff (with a nested group) and the agents.
        var board = AddGroup("GG_Podpis_Zarzad", company.GroupsOu, GroupScope.Global, members: [jan]);
        var staff = AddGroup("GG_Podpis_Dokumentow", company.GroupsOu, GroupScope.Global, members: [lucja, disabled, board]);
        var agents = AddGroup("GG_Agenci_Rejestracji", company.GroupsOu, GroupScope.Global, members: [operatorAccount]);

        // The templates.
        var templates = new Dictionary<string, string>(StringComparer.Ordinal);
        var number = 60;
        const int AdSubjectWithMail = unchecked((int)0xA6000000);
        const int EnrolleeSuppliesSubject = 0x1;
        const int ExportableKey = 0x01010010;
        const int KeyNotExportable = 0x01010000;
        string[] signing = [EoboRequestBuilder.DocumentSigningOid, EoboRequestBuilder.SecureEmailOid];
        FakeAce[] signingEnroll = [Enroll(SidOf(agents)), Enroll(SidOf(staff))];
        void Add(string cn, string display, int schema, int nameFlag, string[] ekus, FakeAce[] aces, IReadOnlyDictionary<string, object?> more)
        {
            var attributes = TemplateAttributes(cn, schema, nameFlag, 0, ekus, ++number, machine: false);
            attributes[Attr.DisplayName] = display;
            foreach (var (key, value) in more)
            {
                attributes[key] = value;
            }

            attributes[Attr.NtSecurityDescriptor] = TemplateSecurity(da, ea, aces);
            templates[cn] = AddCertificateTemplate(cn, attributes);
        }

        Dictionary<string, object?> Signing(int raSignatures, int privateKeyFlag) => new(StringComparer.OrdinalIgnoreCase)
        {
            ["msPKI-RA-Signature"] = raSignatures,
            ["msPKI-RA-Application-Policies"] = raSignatures > 0 ? PkiSamples.CertificateRequestAgent : null,
            ["msPKI-Private-Key-Flag"] = privateKeyFlag,
            ["pKIKeyUsage"] = new byte[] { 0xC0, 0x00 },
        };

        Add(KeyFileTemplates.Signing, "Podpis dokumentów", 2, AdSubjectWithMail, signing, signingEnroll, Signing(1, ExportableKey));
        Add(KeyFileTemplates.SigningWithoutAgent, "Podpis bez agenta", 2, AdSubjectWithMail, signing, signingEnroll, Signing(0, ExportableKey));
        Add(KeyFileTemplates.SigningKeyNotExportable, "Podpis – klucz nieeksportowalny", 2, AdSubjectWithMail, signing, signingEnroll,
            Signing(1, KeyNotExportable));
        Add(KeyFileTemplates.SigningEcc, "Podpis ECC", 4, AdSubjectWithMail, signing, signingEnroll, new Dictionary<string, object?>(Signing(1, ExportableKey))
        {
            ["msPKI-RA-Application-Policies"] =
                "msPKI-RA-Application-Policies`PZPWSTR`" + PkiSamples.CertificateRequestAgent
                + "`msPKI-Asymmetric-Algorithm`PZPWSTR`ECDSA_P256`msPKI-Hash-Algorithm`PZPWSTR`SHA256`msPKI-Key-Usage`DWORD`16777215`",
        });
        Add(KeyFileTemplates.SigningSubjectInRequest, "Podpis – nazwa z żądania", 2, EnrolleeSuppliesSubject, signing, signingEnroll,
            Signing(1, ExportableKey));
        Add(KeyFileTemplates.AgentWithoutApproval, "Agent rejestracji bez zatwierdzenia", 2, AdSubjectWithMail, [PkiSamples.CertificateRequestAgent],
            [Enroll(SidOf(company.GroupIt))], new Dictionary<string, object?> { ["msPKI-Private-Key-Flag"] = KeyNotExportable });

        // Published by the issuing CA, next to the templates of AddPublicKeySample.
        Session.SetValues(pki.IssuingCa, "certificateTemplates",
            [.. Session.GetValues(pki.IssuingCa, "certificateTemplates").Concat(KeyFileTemplates.All).Distinct(StringComparer.Ordinal)]);

        // The crossRef objects of CN=Partitions.
        var domainCrossRef = EnsureKeyFileCrossRef(DomainDnsName.Split('.')[0].ToUpperInvariant(), DomainDn, DomainDnsName, KeyFileSamples.NetBiosDomain, 3);
        var childCrossRef = EnsureKeyFileCrossRef(KeyFileChildNetBios, "DC=oddzial," + DomainDn, KeyFileChildDomain, KeyFileChildNetBios, 3);
        var configurationCrossRef = EnsureKeyFileCrossRef("Enterprise Configuration", ConfigurationDn, null, null, 1);

        return new KeyFileSample(
            pki, templates, ou, lucja, jan, disabled, operatorAccount, staff, board, agents, domainCrossRef, childCrossRef, configurationCrossRef);
    }

    /// <summary>A <c>crossRef</c> of <c>CN=Partitions</c>, created when missing; an existing one gets the NetBIOS name when it has none.</summary>
    private string EnsureKeyFileCrossRef(string cn, string namingContext, string? dnsRoot, string? netBios, int systemFlags)
    {
        var dn = Dn("CN", cn, PartitionsDn);
        if (!Session.Exists(dn))
        {
            return Seed(dn, new Dictionary<string, object?>
            {
                [Attr.ObjectClass] = new[] { "top", "crossRef" },
                ["systemFlags"] = systemFlags,
                ["dnsRoot"] = dnsRoot,
                [IssuancePeopleReader.NamingContextAttribute] = namingContext,
                [IssuancePeopleReader.NetBiosNameAttribute] = netBios,
            }, null);
        }

        if (netBios is not null && Session.GetValues(dn, IssuancePeopleReader.NetBiosNameAttribute).Count == 0)
        {
            Session.SetValues(dn, IssuancePeopleReader.NetBiosNameAttribute, netBios);
        }

        return dn;
    }
}

/// <summary>The objects of <see cref="FakeDirectoryBuilder.AddKeyFileSample(SampleCompany, PublicKeySample)"/> by role (DNs).</summary>
/// <param name="Pki">The PKI the sample is built on.</param>
/// <param name="Templates">The cn values of <see cref="KeyFileTemplates"/> → the template DNs.</param>
/// <param name="Ou"><c>OU=Podpis dokumentów</c>.</param>
/// <param name="Lucja">Łucja Żółć-Nowak (<see cref="KeyFileSamples.Lucja"/>).</param>
/// <param name="Jan">Jan de la Cruz (<see cref="KeyFileSamples.Jan"/>; in the nested group).</param>
/// <param name="Disabled">Grzegorz Brzęczyszczykiewicz (<see cref="KeyFileSamples.Disabled"/>: disabled, no mail and UPN).</param>
/// <param name="Operator">Operator IT (<see cref="KeyFileSamples.AgentEmail"/>), in the agents' group.</param>
/// <param name="StaffGroup">GG_Podpis_Dokumentow: Łucja, Grzegorz and <paramref name="BoardGroup"/>.</param>
/// <param name="BoardGroup">GG_Podpis_Zarzad: Jan.</param>
/// <param name="AgentsGroup">GG_Agenci_Rejestracji: the operator.</param>
/// <param name="DomainCrossRef">The domain's <c>crossRef</c> (NetBIOS <see cref="KeyFileSamples.NetBiosDomain"/>).</param>
/// <param name="ChildCrossRef">The second domain's <c>crossRef</c> (NetBIOS <see cref="FakeDirectoryBuilder.KeyFileChildNetBios"/>).</param>
/// <param name="ConfigurationCrossRef">The configuration partition's <c>crossRef</c> (no NetBIOS name).</param>
public sealed record KeyFileSample(
    PublicKeySample Pki,
    IReadOnlyDictionary<string, string> Templates,
    string Ou,
    string Lucja,
    string Jan,
    string Disabled,
    string Operator,
    string StaffGroup,
    string BoardGroup,
    string AgentsGroup,
    string DomainCrossRef,
    string ChildCrossRef,
    string ConfigurationCrossRef)
{
    /// <summary>The DN of a template by its cn.</summary>
    public string Template(string cn) => Templates[cn];
}
