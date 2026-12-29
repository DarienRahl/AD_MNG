using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Pki;
using AdMng.Testing;

namespace AdMng.CertificateAuthority.Tests.Lab;

/// <summary>
/// The CA client against a real CA (docs/dev/p-certificate-services.md 3.9; the CI job <c>ca-lab</c> installs a throwaway
/// standalone root CA on its Windows runner). Skipped without <c>ADMNG_TEST_CA_CONFIG</c>. With
/// <c>ADMNG_TEST_CA_STANDALONE=1</c> requests pend by default: a plain PKCS#10 (not EOBO) is submitted, approved or denied,
/// retrieved, revoked, unrevoked, revoked with an effective time, and the CRLs published; the views and the roles are read; a
/// server request of P2b (docs/dev/p2b-certificate-issuance.md 10) is read back, approved and sealed into a <c>.pfx</c>. The
/// CA's dates are compared as UTC – the job runs the runner in a zone off UTC, so a local-time mapping would fail. The template and EOBO tests need an
/// enterprise lab CA (<c>ADMNG_TEST_CA_TEMPLATE</c>, <c>ADMNG_TEST_CA_AGENT_THUMBPRINT</c>) and skip otherwise. Keys are made
/// in memory and dropped; nothing is written to a certificate store.
/// </summary>
public sealed class CaLabTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Connect_AndTheRoles_OfTheWindowsAccount()
    {
        var target = CaLabVariables.RequireCa();
        var client = new CertificateAuthorityClient();
        var directory = new FakeDirectorySession();

        Assert.Equal(CaClientState.Available, client.GetAvailability(directory).State);
        await using var session = await client.ConnectAsync(target, directory, Ct);
        var roles = await session.GetMyRolesAsync(Ct);

        TestContext.Current.SendDiagnosticMessage($"Roles: {roles}");
        Assert.True(CaPermissions.CanReadDatabase(roles));
        if (CaLabVariables.IsStandalone)
        {
            // The runner's account is a local administrator: it manages the CA and issues certificates.
            Assert.True(roles.HasFlag(CaRoles.Administrator));
            Assert.True(roles.HasFlag(CaRoles.Officer));
        }
    }

    [Fact]
    public async Task APendingRequest_IsApproved_Retrieved_Revoked_OnHoldAndBack_AndTheCrlsPublished()
    {
        var target = CaLabVariables.RequireCa();
        Assert.SkipUnless(CaLabVariables.IsStandalone, "Only a standalone CA pends a plain request by default.");
        await using var session = await new CertificateAuthorityClient().ConnectAsync(target, new FakeDirectorySession(), Ct);

        var submitted = await session.SubmitAsync(new CaSubmitRequest(PlainRequest("Sternik AD lab – Łucja Żółć"), CaRequestFormat.Pkcs10), Ct);
        Assert.True(submitted.IsPending, $"The submit answered {submitted.Disposition} (0x{submitted.StatusCode:X8}).");
        Assert.True(submitted.RequestId > 0);
        Assert.True((await session.RetrieveAsync(submitted.RequestId, Ct)).IsPending);

        var approved = await session.ApproveAsync(submitted.RequestId, Ct);
        Assert.True(approved.IsIssued, $"The approval answered {approved.Disposition}.");
        Assert.NotNull(approved.CertificateDer);
        var retrieved = await session.RetrieveAsync(submitted.RequestId, Ct);
        Assert.Equal(CaSubmitDisposition.Issued, retrieved.Disposition);
        Assert.Equal(approved.CertificateDer, retrieved.CertificateDer);
        using var certificate = X509CertificateLoader.LoadCertificate(retrieved.CertificateDer!);

        // The CA's dates are UTC both ways (CaMapping); the ca-lab job runs the runner in a zone off UTC, so that a mapping to local
        // time would show here as the zone's offset.
        TestContext.Current.SendDiagnosticMessage($"Local time zone: {TimeZoneInfo.Local.Id}, {TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow)} from UTC");
        var issuedRow = await SingleRowAsync(session, new CaViewQuery(CaView.Issued) { RequestId = submitted.RequestId, IncludeCertificate = true });
        Assert.Equal(CaRowDisposition.Issued, issuedRow.Disposition);
        Assert.Equal(certificate.SerialNumber.TrimStart('0'), issuedRow.SerialNumber!.TrimStart('0'));
        Assert.Equal(certificate.RawData, issuedRow.CertificateDer);
        Assert.Equal(certificate.Thumbprint, issuedRow.CertificateHash);
        Assert.NotNull(issuedRow.SubmittedWhen);
        Assert.NotNull(issuedRow.NotAfter);
        Assert.True(Math.Abs((issuedRow.NotAfter!.Value - new DateTimeOffset(certificate.NotAfter.ToUniversalTime())).TotalMinutes) < 1,
            "The CA's dates are read as UTC.");

        await session.RevokeAsync(certificate.SerialNumber, CaRevocationReason.CertificateHold, null, Ct);
        var held = await SingleRowAsync(session, new CaViewQuery(null) { RequestId = submitted.RequestId });
        Assert.Equal(CaRowDisposition.Revoked, held.Disposition);
        Assert.Equal(CaRevocationReason.CertificateHold, held.RevokedReason);
        Assert.NotNull(held.RevokedWhen);

        await session.UnrevokeAsync(certificate.SerialNumber, Ct);
        Assert.Equal(CaRowDisposition.Issued, (await SingleRowAsync(session, new CaViewQuery(null) { SerialNumber = certificate.SerialNumber })).Disposition);

        // A revocation that takes effect in an hour: the effective time goes to the CA as UTC and comes back as UTC.
        var now = DateTimeOffset.UtcNow;
        var effective = new DateTimeOffset(now.Ticks - (now.Ticks % TimeSpan.TicksPerSecond), TimeSpan.Zero).AddHours(1);
        await session.RevokeAsync(certificate.SerialNumber, CaRevocationReason.Superseded, effective, Ct);
        var revoked = await SingleRowAsync(session, new CaViewQuery(CaView.Revoked) { RequestId = submitted.RequestId });
        Assert.Equal(CaRevocationReason.Superseded, revoked.RevokedReason);
        TestContext.Current.SendDiagnosticMessage($"Effective time sent {effective:O}, read back {revoked.RevokedEffectiveWhen:O}");
        Assert.NotNull(revoked.RevokedEffectiveWhen);
        Assert.True(Math.Abs((revoked.RevokedEffectiveWhen!.Value - effective).TotalMinutes) < 1, "The effective time is sent and read as UTC.");
        // What the CA answers an unrevoke of a certificate that is not on hold (the planner refuses it before: NotOnHold).
        try
        {
            await session.UnrevokeAsync(certificate.SerialNumber, Ct);
            TestContext.Current.SendDiagnosticMessage("Unrevoke of a superseded certificate: accepted.");
        }
        catch (CertificateAuthorityException notOnHold)
        {
            TestContext.Current.SendDiagnosticMessage($"Unrevoke of a superseded certificate: {notOnHold.Kind} 0x{notOnHold.StatusCode:X8}");
        }

        await session.PublishCrlAsync(CaCrlPublish.Base, Ct);
    }

    [Fact]
    public async Task ARequestOfTheServerBuilder_IsReadSubmittedApprovedAndSealedIntoAPfx()
    {
        var target = CaLabVariables.RequireCa();
        Assert.SkipUnless(CaLabVariables.IsStandalone, "Only a standalone CA pends a plain request by default.");
        using var key = RSA.Create(2048);
        IReadOnlyList<ServerName> names = [new(ServerNameKind.Dns, "sternik-lab.contoso.test"), new(ServerNameKind.IpAddress, "10.0.0.1")];
        var subject = new ServerSubject { CommonName = "sternik-lab.contoso.test", Organization = "Sternik AD lab", Country = "PL" };
        var request = ServerRequestBuilder.Build(key, subject, names);
        var reading = CertificateRequestReader.Read(request);
        Assert.True(reading.IsAccepted, reading.ToString());
        Assert.Equal(names.Select(n => n.Value), reading.Request!.Names.Select(n => n.Value));
        await using var session = await new CertificateAuthorityClient().ConnectAsync(target, new FakeDirectorySession(), Ct);

        var submitted = await session.SubmitAsync(new CaSubmitRequest(request, CaRequestFormat.Pkcs10), Ct);
        Assert.True(submitted.IsPending, $"The submit answered {submitted.Disposition} (0x{submitted.StatusCode:X8}).");
        Assert.True((await session.ApproveAsync(submitted.RequestId, Ct)).IsIssued);
        var der = (await session.RetrieveAsync(submitted.RequestId, Ct)).CertificateDer!;

        using var certificate = X509CertificateLoader.LoadCertificate(der);
        using var certified = certificate.GetRSAPublicKey();
        Assert.Equal(key.ExportRSAPublicKey(), certified!.ExportRSAPublicKey());
        Assert.Equal("sternik-lab.contoso.test", certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false));
        // A standalone CA copies only the requested extensions its policy allows: the SAN is reported, not required.
        TestContext.Current.SendDiagnosticMessage(
            $"SAN in the issued certificate: {certificate.Extensions.Any(e => e.Oid?.Value == "2.5.29.17")}");

        using var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength);
        using var held = new HeldPrivateKey(new SensitiveBuffer(key.ExportPkcs8PrivateKey()), "RSA", key.KeySize);
        var pfx = KeyFilePkcs12.Build(der, [], held, password, Pkcs12Parameters.Aes256, "sternik-lab.contoso.test");
        using var content = KeyFilePkcs12.Read(pfx, password);
        Assert.Equal(PfxReadStatus.Ok, content.Status);
        Assert.Equal(der, content.CertificateDer);

        await session.RevokeAsync(certificate.SerialNumber, CaRevocationReason.CessationOfOperation, null, Ct);
    }

    [Fact]
    public async Task APendingRequest_IsDenied_AndShownAmongTheFailed()
    {
        var target = CaLabVariables.RequireCa();
        Assert.SkipUnless(CaLabVariables.IsStandalone, "Only a standalone CA pends a plain request by default.");
        await using var session = await new CertificateAuthorityClient().ConnectAsync(target, new FakeDirectorySession(), Ct);

        var submitted = await session.SubmitAsync(new CaSubmitRequest(PlainRequest("Sternik AD lab – Anna Nowak"), CaRequestFormat.Pkcs10), Ct);
        Assert.True(submitted.IsPending);
        Assert.True((await SingleRowAsync(session, new CaViewQuery(CaView.Pending) { RequestId = submitted.RequestId })).Disposition == CaRowDisposition.Pending);

        await session.DenyAsync(submitted.RequestId, Ct);

        Assert.Equal(CaSubmitDisposition.Denied, (await session.RetrieveAsync(submitted.RequestId, Ct)).Disposition);
        var failed = await SingleRowAsync(session, new CaViewQuery(CaView.Failed) { RequestId = submitted.RequestId });
        Assert.Equal(CaRowDisposition.Denied, failed.Disposition);
        Assert.NotNull(failed.ResolvedWhen);
    }

    [Fact]
    public async Task EveryDisposition_StreamsInBatches_AndTheRequesterFilterIsExact()
    {
        var target = CaLabVariables.RequireCa();
        await using var session = await new CertificateAuthorityClient().ConnectAsync(target, new FakeDirectorySession(), Ct);
        if (CaLabVariables.IsStandalone)
        {
            await session.SubmitAsync(new CaSubmitRequest(PlainRequest("Sternik AD lab – batch 1"), CaRequestFormat.Pkcs10), Ct);
            await session.SubmitAsync(new CaSubmitRequest(PlainRequest("Sternik AD lab – batch 2"), CaRequestFormat.Pkcs10), Ct);
        }

        var batches = new List<IReadOnlyList<CaRow>>();
        await foreach (var batch in session.ReadViewAsync(new CaViewQuery(null) { BatchSize = 1 }, Ct))
        {
            batches.Add(batch);
        }

        Assert.All(batches, batch => Assert.Single(batch));
        Assert.True(batches.Count >= (CaLabVariables.IsStandalone ? 2 : 0));
        var requester = batches.SelectMany(batch => batch).Select(row => row.RequesterName).FirstOrDefault(name => name is not null);
        if (requester is not null)
        {
            var mine = new List<CaRow>();
            await foreach (var batch in session.ReadViewAsync(new CaViewQuery(null) { RequesterName = requester }, Ct))
            {
                mine.AddRange(batch);
            }

            Assert.NotEmpty(mine);
            Assert.All(mine, row => Assert.Equal(requester, row.RequesterName, ignoreCase: true));
        }
    }

    [Fact]
    public async Task TheEnrollmentAgentRestrictions_AreAResult_NeverAFailure()
    {
        var target = CaLabVariables.RequireCa();
        await using var session = await new CertificateAuthorityClient().ConnectAsync(target, new FakeDirectorySession(), Ct);

        var restrictions = await session.GetEnrollmentAgentRestrictionsAsync(Ct);

        TestContext.Current.SendDiagnosticMessage($"Restrictions: {restrictions}");
        if (CaLabVariables.IsStandalone)
        {
            Assert.NotEqual(CaAgentRestrictionState.Entries, restrictions.State);
        }
    }

    [Fact]
    public async Task ARequestForTheSigningTemplate_WithoutTheAgentsSignature_IsRefusedAsAResult()
    {
        var (target, template) = CaLabVariables.RequireEnterprise();
        await using var session = await new CertificateAuthorityClient().ConnectAsync(target, new FakeDirectorySession(), Ct);

        var result = await session.SubmitAsync(
            new CaSubmitRequest(PlainRequest("Sternik AD lab – no agent"), CaRequestFormat.Pkcs10)
            {
                Attributes = [new CaRequestAttribute("CertificateTemplate", template)],
            },
            Ct);

        TestContext.Current.SendDiagnosticMessage($"Without the agent: {result.Disposition} 0x{result.StatusCode:X8}");
        Assert.True(result.Disposition is CaSubmitDisposition.Denied or CaSubmitDisposition.Error);
        Assert.Contains(CaErrors.Classify(result.StatusCode), new[] { CaErrorKind.DeniedByPolicy, CaErrorKind.TemplateNotAvailable });
    }

    [Fact]
    public async Task AnEoboRequest_SignedByTheAgent_NamesThePersonAsRequester_AndTheAgentAsCaller()
    {
        var (target, template) = CaLabVariables.RequireEnterprise(agent: true);
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var agent = FindAgent(CaLabVariables.ConfiguredAgent!);
        var requester = Environment.UserDomainName + "\\" + Environment.UserName;
        await using var session = await new CertificateAuthorityClient().ConnectAsync(target, new FakeDirectorySession(), Ct);

        var cms = EoboCmsWrapper.Wrap(PlainRequest("Sternik AD lab – EOBO"), agent, requester, DateTimeOffset.UtcNow);
        var result = await session.SubmitAsync(
            new CaSubmitRequest(cms, CaRequestFormat.Pkcs7) { Attributes = [new CaRequestAttribute("CertificateTemplate", template)] },
            Ct);

        TestContext.Current.SendDiagnosticMessage($"EOBO: {result.Disposition} 0x{result.StatusCode:X8}");
        Assert.True(result.IsIssued || result.IsPending, $"The CA answered {result.Disposition}.");
        var row = await SingleRowAsync(session, new CaViewQuery(null) { RequestId = result.RequestId });
        Assert.Equal(requester, row.RequesterName, ignoreCase: true);
        Assert.NotNull(row.CallerName);
        if (result.IsIssued && result.CertificateDer is not null)
        {
            using var certificate = X509CertificateLoader.LoadCertificate(result.CertificateDer);
            await session.RevokeAsync(certificate.SerialNumber, CaRevocationReason.CessationOfOperation, null, Ct);
        }
        else if (result.IsPending)
        {
            await session.DenyAsync(result.RequestId, Ct);
        }
    }

    private static byte[] PlainRequest(string commonName)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(new X500DistinguishedName("CN=" + commonName.Replace(",", "\\,", StringComparison.Ordinal)), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSigningRequest();
    }

    private static async Task<CaRow> SingleRowAsync(ICertificateAuthoritySession session, CaViewQuery query)
    {
        var rows = new List<CaRow>();
        await foreach (var batch in session.ReadViewAsync(query, Ct))
        {
            rows.AddRange(batch);
        }

        return Assert.Single(rows);
    }

    [SupportedOSPlatform("windows")]
    private static X509Certificate2 FindAgent(string thumbprint)
    {
        using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        var found = store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, validOnly: false);
        Assert.True(found.Count == 1, "The agent certificate is not in CurrentUser\\My.");
        return found[0];
    }
}
