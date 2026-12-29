using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Inventory;

/// <summary>
/// <see cref="PkiChecks.Evaluate"/> (<i>Kontrole</i>, docs/dev/p-certificate-services.md 3.6): every rule over hand-made sources
/// (the CA rows, the directory and folder rows, the requesters, the findings, the agents) and the CRL rule over the inventory
/// sample; the order of the rows.
/// </summary>
public sealed class PkiChecksTests
{
    private const string SigningOid = PkiSamples.ForestOid + ".1.90";
    private const string UserOid = PkiSamples.ForestOid + ".1.91";
    private const string Jan = @"CONTOSO\jan.kowalski";
    private const string Zbigniew = @"CONTOSO\zbigniew.kazmierczak";
    private const string Gone = @"CONTOSO\ktos.usuniety";
    private const string JanDn = "CN=Jan Kowalski,OU=IT,OU=Pracownicy,OU=Firma,DC=contoso,DC=test";
    private const string ZbigniewDn = "CN=Zbigniew Kaźmierczak,OU=Księgowość,OU=Pracownicy,OU=Firma,DC=contoso,DC=test";

    private static readonly DateTimeOffset Now = PkiSamples.Now;
    private static readonly CaTarget Ca = KeyFileSamples.IssuingCa;
    private static readonly CertificateSummary IssuingCa = CertificateSummary.Of(PkiSamples.IssuingCaDer)!;
    private static readonly Guid AgentTemplateGuid = new("0b7e4a52-1f3c-4d8e-9a6b-5c4d3e2f1a0b");

    private static readonly IReadOnlyDictionary<string, RequesterAccount> Requesters = new Dictionary<string, RequesterAccount>(StringComparer.OrdinalIgnoreCase)
    {
        [Jan] = new(JanDn, false),
        [Zbigniew] = new(ZbigniewDn, true),
        [Gone] = new(null, false),
    };

    /// <summary>The issuing CA publishing a document-signing template with the subject in the request, a user template and an agent template.</summary>
    private static PkiSnapshot Snapshot { get; } = PkiSnapshot.Empty(PkiSamples.ConfigurationDn, Now) with
    {
        EnterpriseCas =
        [
            new PkiEnrollmentService("CN=" + PkiSamples.IssuingCaName + ",CN=Enrollment Services," + PkiSamples.PublicKeyServicesDn, Guid.NewGuid(),
                PkiSamples.IssuingCaName, PkiSamples.IssuingCaName, PkiSamples.IssuingCaHost, null, null,
                [new PkiCertificate(PkiSamples.IssuingCaDer, IssuingCa)], ["Podpis-Dokumentów", "Użytkownik", "Agent"], [], true),
        ],
        Templates =
        [
            new CertificateTemplate
            {
                Dn = "CN=Podpis-Dokumentów,CN=Certificate Templates," + PkiSamples.PublicKeyServicesDn,
                Cn = "Podpis-Dokumentów",
                Oid = SigningOid,
                SchemaVersion = 2,
                Ekus = [PkiChecks.DocumentSigning],
                NameFlag = 0x1,
            },
            new CertificateTemplate
            {
                Dn = "CN=Użytkownik,CN=Certificate Templates," + PkiSamples.PublicKeyServicesDn,
                Cn = "Użytkownik",
                Oid = UserOid,
                SchemaVersion = 2,
                Ekus = [PkiFlags.ClientAuthentication],
                NameFlag = 0x1,
            },
            new CertificateTemplate
            {
                Dn = "CN=Podpis-Nieopublikowany,CN=Certificate Templates," + PkiSamples.PublicKeyServicesDn,
                Cn = "Podpis-Nieopublikowany",
                SchemaVersion = 2,
                Ekus = [PkiChecks.DocumentSigning],
                NameFlag = 0x1,
            },
            new CertificateTemplate
            {
                Dn = "CN=Agent,CN=Certificate Templates," + PkiSamples.PublicKeyServicesDn,
                ObjectGuid = AgentTemplateGuid,
                Cn = "Agent",
                SchemaVersion = 2,
                Ekus = [PkiFlags.CertificateRequestAgent],
            },
        ],
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CaDatabaseRow Issued(int id, string requester, string template, int daysValid, int daysAgo = 30, string? serial = null) => new(Ca,
        new CaRow(id, CaRowDisposition.Issued)
        {
            RequesterName = requester,
            Template = template,
            SerialNumber = serial ?? $"5A{id:D2}",
            NotBefore = Now.AddDays(-daysAgo),
            NotAfter = Now.AddDays(daysValid),
            SubmittedWhen = Now.AddDays(-daysAgo),
        });

    private static CertificateSummary Certificate(string serial, int daysValid, string? templateOid = SigningOid, int daysAgo = 30) => new()
    {
        SerialNumber = serial,
        Issuer = IssuingCa.Subject,
        AuthorityKeyIdentifier = IssuingCa.SubjectKeyIdentifier,
        NotBefore = Now.AddDays(-daysAgo),
        NotAfter = Now.AddDays(daysValid),
        TemplateOid = templateOid,
    };

    private static DirectoryCertificateRow DirectoryRow(string dn, CertificateSummary certificate, bool disabled = false) =>
        new(dn, DirectoryCertificateSource.UserCertificate, CertificateStates.Evaluate(certificate, null, Now, 30))
        {
            Certificate = certificate,
            AccountDisabled = disabled,
        };

    private static PkiCheckInput Input() => new(Snapshot, Now, 30);

    [Fact]
    public void ExpiringCertificates_AreListedPerSource_UnlessALaterOneRenewedThem()
    {
        var input = Input() with
        {
            CaRows =
            [
                Issued(1, Jan, SigningOid, 10),
                Issued(2, Zbigniew, UserOid, 12),
                Issued(3, Zbigniew, UserOid, 300, daysAgo: 1),
                Issued(4, Jan, UserOid, -2),
                new(Ca, new CaRow(5, CaRowDisposition.Pending) { RequesterName = Jan, Template = SigningOid, SubmittedWhen = Now.AddDays(-3) }),
            ],
            Requesters = Requesters,
            Directory =
            [
                DirectoryRow(JanDn, Certificate("6001", 5)),
                DirectoryRow(ZbigniewDn, Certificate("6002", 6, UserOid)),
                DirectoryRow(ZbigniewDn, Certificate("6003", 200, UserOid, daysAgo: 2)),
            ],
            Folder =
            [
                new FolderKeyFileRow("jan.kowalski", KeyFileRowKind.Current, CertificateState.Expiring) { Certificate = Certificate("6101", 8), SigPath = "jan.kowalski/jkowalski.sig", AccountDn = JanDn },
                new FolderKeyFileRow("jan.kowalski", KeyFileRowKind.Backup, CertificateState.Expiring) { Certificate = Certificate("6100", 7) },
            ],
        };

        var rows = PkiChecks.Evaluate(input);

        var ca = Assert.Single(rows, r => r.Kind == PkiCheckKind.ExpiringInCaDatabase);
        Assert.Equal((Ca, 1, "5A01", "Podpis-Dokumentów", 10, JanDn), (ca.Ca, ca.RequestId!.Value, ca.SerialNumber, ca.TemplateCn, ca.Days!.Value, ca.AccountDn));
        Assert.Equal(PkiCheckTarget.CaDatabase, ca.Target);
        var directory = Assert.Single(rows, r => r.Kind == PkiCheckKind.ExpiringInDirectory);
        Assert.Equal(("6001", JanDn, Ca, PkiCheckTarget.InDirectory), (directory.SerialNumber, directory.AccountDn, directory.Ca, directory.Target));
        var folder = Assert.Single(rows, r => r.Kind == PkiCheckKind.ExpiringInFolder);
        Assert.Equal(("6101", "jan.kowalski/jkowalski.sig", 8), (folder.SerialNumber, folder.Path, folder.Days!.Value));
        Assert.All(rows.Where(r => r.Kind is PkiCheckKind.ExpiringInCaDatabase or PkiCheckKind.ExpiringInDirectory or PkiCheckKind.ExpiringInFolder),
            r => Assert.Equal(IssueSeverity.Warning, r.Severity));
    }

    [Fact]
    public void ValidCertificatesOfDisabledAccounts_AreListedOncePerSerial()
    {
        var input = Input() with
        {
            CaRows = [Issued(1, Zbigniew, SigningOid, 50, serial: "7001"), Issued(2, Jan, SigningOid, 200, serial: "7002"), Issued(3, Zbigniew, UserOid, -5, serial: "7003")],
            Requesters = Requesters,
            Directory = [DirectoryRow(ZbigniewDn, Certificate("007001", 50), disabled: true), DirectoryRow(ZbigniewDn, Certificate("7004", 150), disabled: true)],
            Folder =
            [
                new FolderKeyFileRow("zbigniew.kazmierczak", KeyFileRowKind.Current, CertificateState.Valid)
                {
                    Certificate = Certificate("7005", 200),
                    Owner = KeyFolderOwnerState.AccountDisabled,
                    AccountDn = ZbigniewDn,
                    FolderPath = "zbigniew.kazmierczak",
                },
            ],
        };

        var rows = PkiChecks.Evaluate(input).Where(r => r.Kind == PkiCheckKind.ValidOnDisabledAccount).ToList();
        var withoutRequesters = PkiChecks.Evaluate(input with { Requesters = null }).Where(r => r.Kind == PkiCheckKind.ValidOnDisabledAccount).ToList();

        Assert.Equal(["7001", "7004", "7005"], rows.Select(r => r.SerialNumber));
        Assert.Equal([PkiCheckTarget.CaDatabase, PkiCheckTarget.InDirectory, PkiCheckTarget.InFolder], rows.Select(r => r.Target));
        Assert.All(rows, r => Assert.Equal(ZbigniewDn, r.AccountDn));
        Assert.Equal(1, rows[0].RequestId);

        // Without the requesters the CA rows are left out; the directory's value then stands for the serial.
        Assert.Equal(["007001", "7004", "7005"], withoutRequesters.Select(r => r.SerialNumber));
    }

    [Fact]
    public void ARequesterWithoutAccount_IsListed_AndOneThatWasNotResolved_IsNot()
    {
        var input = Input() with
        {
            CaRows = [Issued(1, Gone, SigningOid, 200), Issued(2, @"ODDZIAL\lucja.zolc", SigningOid, 200), Issued(3, Gone, SigningOid, -1), Issued(4, Jan, SigningOid, 200, serial: "5A99")],
            Requesters = Requesters,
        };

        var rows = PkiChecks.Evaluate(input);

        var row = Assert.Single(rows, r => r.Kind == PkiCheckKind.RequesterWithoutAccount);
        Assert.Equal((1, (string?)null), (row.RequestId!.Value, row.AccountDn));
        Assert.DoesNotContain(PkiChecks.Evaluate(input with { Requesters = null }), r => r.Kind == PkiCheckKind.RequesterWithoutAccount);
    }

    [Fact]
    public void SeveralValidSigningCertificates_NameEveryOneButTheNewest()
    {
        var input = Input() with
        {
            CaRows =
            [
                Issued(1, Jan, SigningOid, 100, daysAgo: 200),
                Issued(2, Jan, SigningOid, 300, daysAgo: 10),
                Issued(3, Jan.ToUpperInvariant(), SigningOid, 250, daysAgo: 50),
                Issued(4, Jan, UserOid, 300, daysAgo: 10),
                Issued(5, Jan, UserOid, 100, daysAgo: 100),
                Issued(6, Zbigniew, SigningOid, 300, daysAgo: 10),
            ],
            Directory =
            [
                DirectoryRow(JanDn, Certificate("5A02", 300, daysAgo: 10)),
                DirectoryRow(JanDn, Certificate("5A01", 100, daysAgo: 200)),
                DirectoryRow(ZbigniewDn, Certificate("8001", 300, daysAgo: 10)),
                DirectoryRow(ZbigniewDn, Certificate("8002", 100, daysAgo: 100)),
            ],
        };

        var rows = PkiChecks.Evaluate(input).Where(r => r.Kind == PkiCheckKind.SeveralValidSigningCertificates).ToList();

        // The CA names Jan's 3 and 1 (2 is the newest); the directory adds Zbigniew's older value, not Jan's again.
        Assert.Equal(["5A01", "5A03", "8002"], rows.Select(r => r.SerialNumber!).Order(StringComparer.Ordinal));
        Assert.All(rows.Where(r => r.Target == PkiCheckTarget.CaDatabase), r => Assert.Equal(3, r.Count));
        Assert.Equal(2, rows.Single(r => r.SerialNumber == "8002").Count);
        Assert.Equal(PkiCheckTarget.InDirectory, rows.Single(r => r.SerialNumber == "8002").Target);
    }

    [Fact]
    public void OneCertificateListedTwiceForAnAccount_IsOneCertificate_WithoutTheCaRows()
    {
        // The same certificate in userCertificate and in the userSMIMECertificate bundle (rows of an older reader, or of two pages):
        // never "several valid" – its own serial would be offered for Odwołaj… – nor two expiring rows.
        var signing = Certificate("7001", 300);
        var expiring = Certificate("7002", 10, UserOid);
        var input = Input() with
        {
            Directory =
            [
                DirectoryRow(JanDn, signing),
                DirectoryRow(JanDn, signing) with { Source = DirectoryCertificateSource.UserSmimeCertificate },
                DirectoryRow(ZbigniewDn, expiring),
                DirectoryRow(ZbigniewDn.ToUpperInvariant(), expiring with { SerialNumber = "007002" }) with { Source = DirectoryCertificateSource.UserSmimeCertificate },
            ],
        };

        var rows = PkiChecks.Evaluate(input);

        Assert.DoesNotContain(rows, r => r.Kind == PkiCheckKind.SeveralValidSigningCertificates);
        Assert.Equal("7002", Assert.Single(rows, r => r.Kind == PkiCheckKind.ExpiringInDirectory).SerialNumber);
    }

    [Fact]
    public void SeveralValidSigningCertificates_InTheDirectory_StayNamed_WhenTheCaRowsKnowOnlyTheOlderOne()
    {
        // The newer certificate is from a CA the window did not read: the CA rows alone name no duplicate, the directory's pair does.
        var input = Input() with
        {
            CaRows = [Issued(1, Jan, SigningOid, 100, daysAgo: 200, serial: "5A01")],
            Directory =
            [
                DirectoryRow(JanDn, Certificate("6B02", 300, daysAgo: 10)),
                DirectoryRow(JanDn, Certificate("5A01", 100, daysAgo: 200)),
            ],
        };

        var withCaRows = PkiChecks.Evaluate(input).Where(r => r.Kind == PkiCheckKind.SeveralValidSigningCertificates).ToList();
        var withoutCaRows = PkiChecks.Evaluate(input with { CaRows = null }).Where(r => r.Kind == PkiCheckKind.SeveralValidSigningCertificates).ToList();

        foreach (var rows in new[] { withCaRows, withoutCaRows })
        {
            var row = Assert.Single(rows);
            Assert.Equal(("5A01", 2, PkiCheckTarget.InDirectory, JanDn), (row.SerialNumber, row.Count, row.Target, row.AccountDn));
        }
    }

    [Fact]
    public void ASigOlderThanItsPfx_IsNotCalledExpiring_ButItsCertificateStillCountsForADisabledAccount()
    {
        var input = Input() with
        {
            Folder =
            [
                new FolderKeyFileRow("jan.kowalski", KeyFileRowKind.OlderCopy, CertificateState.Expiring)
                {
                    Certificate = Certificate("6201", 8),
                    SigPath = "jan.kowalski/jkowalski.sig",
                    NewerPfxPath = "jan.kowalski/jkowalski.pfx",
                    Owner = KeyFolderOwnerState.AccountDisabled,
                    AccountDn = JanDn,
                },
            ],
        };

        var rows = PkiChecks.Evaluate(input);

        Assert.DoesNotContain(rows, r => r.Kind == PkiCheckKind.ExpiringInFolder);
        Assert.Equal("6201", Assert.Single(rows, r => r.Kind == PkiCheckKind.ValidOnDisabledAccount).SerialNumber);
    }

    [Fact]
    public void TheFolderChecks_NameAnotherPersonsFolder_UnreadableFiles_LonePfxFiles_AndCopies()
    {
        var input = Input() with
        {
            Folder =
            [
                new FolderKeyFileRow("jan.kowalski", KeyFileRowKind.Current, CertificateState.Valid)
                {
                    FolderPath = "jan.kowalski",
                    Owner = KeyFolderOwnerState.OtherPerson,
                    AccountDn = JanDn,
                    BackupCount = 2,
                    OldestBackup = Now.AddDays(-40),
                },
                new FolderKeyFileRow("zbigniew.kazmierczak", KeyFileRowKind.Current, CertificateState.Unknown)
                {
                    FolderPath = "zbigniew.kazmierczak",
                    SigPath = "zbigniew.kazmierczak/zkazmierczak.sig",
                    Sig = new SigFile(SigReadStatus.Unreadable),
                },
                new FolderKeyFileRow("grazyna.dabrowska", KeyFileRowKind.PfxWithoutSig, CertificateState.Unknown)
                {
                    FolderPath = "grazyna.dabrowska",
                    PfxPath = "grazyna.dabrowska/gdabrowska.pfx",
                },
                new FolderKeyFileRow("grazyna.dabrowska", KeyFileRowKind.Backup, CertificateState.Expired)
                {
                    FolderPath = "grazyna.dabrowska",
                    LastWriteTime = Now.AddDays(-400),
                },
            ],
        };

        var rows = PkiChecks.Evaluate(input);

        var other = Assert.Single(rows, r => r.Kind == PkiCheckKind.FolderOfAnotherPerson);
        Assert.Equal((IssueSeverity.Error, "jan.kowalski", JanDn), (other.Severity, other.Path, other.AccountDn));
        Assert.Equal("zbigniew.kazmierczak/zkazmierczak.sig", Assert.Single(rows, r => r.Kind == PkiCheckKind.UnreadableSig).Path);
        var pfx = Assert.Single(rows, r => r.Kind == PkiCheckKind.PfxWithoutSig);
        Assert.Equal((PkiCheckTarget.SigFromPfx, "grazyna.dabrowska/gdabrowska.pfx", IssueSeverity.Info), (pfx.Target, pfx.Path, pfx.Severity));
        var copies = rows.Where(r => r.Kind == PkiCheckKind.BackupCopies).ToList();
        Assert.Equal([("grazyna.dabrowska", 1, 400), ("jan.kowalski", 2, 40)], copies.Select(r => (r.Path!, r.Count, r.Days!.Value)));
        Assert.Same(other, rows[0]);
    }

    [Fact]
    public void PublishedSigningTemplates_WithTheSubjectInTheRequest_AndAgentTemplatesWithoutApproval_AreListed()
    {
        var findings = new PkiEscResult(
        [
            new PkiFinding(PkiFindingCodes.EnrollmentAgentTemplate, PkiFindingSeverity.Medium, PkiFindingArea.Template, AgentTemplateGuid, []),
            new PkiFinding(PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiFindingSeverity.Critical, PkiFindingArea.Template, Guid.NewGuid(), []),
        ]);

        var rows = PkiChecks.Evaluate(Input() with { Findings = findings });

        var signing = Assert.Single(rows, r => r.Kind == PkiCheckKind.SigningTemplateSubjectInRequest);
        Assert.Equal(("Podpis-Dokumentów", PkiCheckTarget.Templates), (signing.TemplateCn, signing.Target));
        var agent = Assert.Single(rows, r => r.Kind == PkiCheckKind.AgentTemplateWithoutApproval);
        Assert.Equal((PkiFindingCodes.EnrollmentAgentTemplate, "Agent", PkiCheckTarget.SecurityReview), (agent.FindingCode, agent.TemplateCn, agent.Target));
        Assert.DoesNotContain(PkiChecks.Evaluate(Input()), r => r.Kind == PkiCheckKind.AgentTemplateWithoutApproval);
    }

    [Fact]
    public void TheAgentCertificate_ThePendingRequests_AndTheOrderOfTheRows()
    {
        EnrollmentAgentCandidate Agent(string thumbprint, int daysValid) =>
            new(new EnrollmentAgentRef(thumbprint, EnrollmentAgentLocation.CurrentUser), Certificate("7A" + thumbprint, daysValid, templateOid: null));

        var input = Input() with
        {
            Agents = [Agent("01", 20), Agent("01", 20), Agent("02", 200), Agent("03", -1)],
            CaRows =
            [
                new(Ca, new CaRow(7, CaRowDisposition.Pending) { RequesterName = Jan, SubmittedWhen = Now.AddDays(-2) }),
                new(Ca, new CaRow(8, CaRowDisposition.Pending) { RequesterName = Jan, SubmittedWhen = Now.AddDays(-9) }),
                new(Ca, new CaRow(9, CaRowDisposition.Pending) { RequesterName = Jan }),
            ],
        };

        var rows = PkiChecks.Evaluate(input);

        var agents = rows.Where(r => r.Kind == PkiCheckKind.AgentCertificateExpiring).ToList();
        Assert.Equal([(IssueSeverity.Error, -1), (IssueSeverity.Warning, 20)], agents.Select(r => (r.Severity, r.Days!.Value)));
        Assert.All(agents, r => Assert.Equal(PkiCheckTarget.Issue, r.Target));
        Assert.Equal([8, 7, 9], rows.Where(r => r.Kind == PkiCheckKind.PendingRequests).Select(r => r.RequestId!.Value));

        // Errors first, then warnings in the page's order, then the notes.
        Assert.Equal(PkiCheckKind.AgentCertificateExpiring, rows[0].Kind);
        Assert.Equal(rows.OrderByDescending(r => r.Severity).Select(r => r.Severity), rows.Select(r => r.Severity));
        Assert.Equal(PkiCheckKind.PendingRequests, rows[^1].Kind);
    }

    [Fact]
    public async Task CrlsNearTheirNextUpdate_AreWarnings_AndExpiredOnesErrors()
    {
        var builder = new FakeDirectoryBuilder(timeProvider: new ManualTimeProvider(Now));
        builder.AddCertificateInventorySample(builder.AddSampleCompany());
        var snapshot = await PkiOverviewReader.ReadAsync(builder.Session, new PkiReadOptions { Time = new ManualTimeProvider(Now) }, null, Ct);

        var rows = PkiChecks.Evaluate(new PkiCheckInput(snapshot, Now, 30)).Where(r => r.Kind == PkiCheckKind.CrlNearNextUpdate).ToList();

        // Partition 2's base CRL is past its next update; the issuing CA's delta 43 and partition 1's delta 51 have 12 h left.
        Assert.Equal([(IssueSeverity.Error, -13), (IssueSeverity.Warning, 0), (IssueSeverity.Warning, 0)], rows.Select(r => (r.Severity, r.Days!.Value)));
        Assert.All(rows, r => Assert.Equal(PkiCheckTarget.Overview, r.Target));
        Assert.All(rows, r => Assert.Equal(KeyFileSamples.IssuingCa, r.Ca));
    }

    [Fact]
    public void AMissingSource_LeavesItsChecksOut()
    {
        var rows = PkiChecks.Evaluate(new PkiCheckInput(PkiSnapshot.Empty(PkiSamples.ConfigurationDn, Now), Now, 30));

        Assert.Empty(rows);
        Assert.True(PkiChecks.IsSigningTemplate(Snapshot.Templates[0]));
        Assert.False(PkiChecks.IsSigningTemplate(Snapshot.Templates[1]));
        Assert.True(PkiChecks.IsSigningTemplate(new CertificateTemplate
        {
            Dn = "CN=Eobo",
            Cn = "Eobo",
            SchemaVersion = 2,
            Ekus = [PkiSamples.SecureEmail],
            RaSignatures = 1,
            RaApplicationPolicies = [PkiFlags.CertificateRequestAgent],
        }));
        Assert.Equal("PkiCheckRow(PendingRequests, Info, 1)", new PkiCheckRow(PkiCheckKind.PendingRequests, IssueSeverity.Info, PkiCheckTarget.CaDatabase) { Path = "jan.kowalski" }.ToString());
    }
}
