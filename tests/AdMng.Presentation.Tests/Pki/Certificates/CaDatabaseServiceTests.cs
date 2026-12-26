using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The CA work of a connection (docs/dev/p-certificate-services.md 3.5, 3.12) against the fake CA: one CA session per CA and
/// connection, closed on <c>Invalidate</c>, on a session change and with the scope; a failed connect is not remembered; the roles are
/// cached per connection; <see cref="ICaDatabaseService.PlanAsync"/> re-reads the rows and the roles right before the Core planner and
/// passes the availability; the history of a requester across the enterprise CAs.
/// </summary>
public sealed class CaDatabaseServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OneCaSession_PerCaAndConnection_ClosedOnInvalidateAndOnASessionChange()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var ca = KeyFileSamples.IssuingCa;

        await h.CaDatabase.GetRolesAsync(ca, refresh: false, Ct);
        await h.CaDatabase.ReadRowAsync(ca, 1, Ct);
        await h.CaDatabase.GetAgentRestrictionsAsync(ca, Ct);
        Assert.Single(h.Ca.Calls, c => c.Operation == "Connect");
        Assert.Equal(1, h.Ca.OpenSessions);

        h.CaDatabase.Invalidate();
        await B2HarnessWait(() => h.Ca.OpenSessions == 0);
        await h.CaDatabase.GetRolesAsync(ca, refresh: false, Ct);
        Assert.Equal(2, h.Ca.Calls.Count(c => c.Operation == "Connect"));

        await h.B2.Sessions.DisconnectAsync();
        await B2HarnessWait(() => h.Ca.OpenSessions == 0);
        Assert.Equal(CaClientState.NotSupported, h.CaDatabase.Availability.State);
        await Assert.ThrowsAsync<Presentation.Session.SessionEndedException>(() => h.CaDatabase.GetRolesAsync(ca, refresh: false, Ct));
    }

    [Fact]
    public async Task TheScopesEnd_ClosesItsCaSessions()
    {
        using var h = await CertificatesHarness.CreateAsync();
        await h.CaDatabase.GetRolesAsync(KeyFileSamples.IssuingCa, refresh: false, Ct);

        await h.CaSessions.DisposeAsync();

        Assert.Equal(0, h.Ca.OpenSessions);
        Assert.Equal(0, h.CaSessions.Count);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => h.CaSessions.GetAsync(KeyFileSamples.IssuingCa, h.B2.Sessions.Current!, Ct));
    }

    [Fact]
    public async Task AFailedConnect_IsNotRemembered_AndAHostWithoutAClientCannotConnect()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var ca = KeyFileSamples.IssuingCa;
        h.Ca.ConnectFailures[ca] = CaErrorKind.Unreachable;

        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(() => h.CaDatabase.GetRolesAsync(ca, refresh: false, Ct));
        Assert.Equal(CaErrorKind.Unreachable, failure.Kind);
        Assert.Equal("Urząd certyfikacji nie odpowiada.", h.B2.Errors.Translate(failure));

        h.Ca.ConnectFailures.Remove(ca);
        Assert.Equal(h.IssuingCa.Roles, await h.CaDatabase.GetRolesAsync(ca, refresh: false, Ct));

        using var none = new CaSessionCache(null);
        var notSupported = await Assert.ThrowsAsync<CertificateAuthorityException>(() => none.GetAsync(ca, h.B2.Sessions.Current!, Ct));
        Assert.Equal(CaErrorKind.NotSupported, notSupported.Kind);
        using var withoutClient = new CaDatabaseService(h.Services, h.Snapshot, none);
        Assert.Equal(CaClientState.NotSupported, withoutClient.Availability.State);
    }

    [Fact]
    public async Task TheRoles_AreCachedPerConnection_AndRefreshAsksAgain()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var ca = KeyFileSamples.IssuingCa;

        Assert.Null(h.CaDatabase.CachedRoles(ca));
        await h.CaDatabase.GetRolesAsync(ca, refresh: false, Ct);
        h.IssuingCa.Roles = CaRoles.Read;
        Assert.NotEqual(CaRoles.Read, await h.CaDatabase.GetRolesAsync(ca, refresh: false, Ct));
        Assert.Equal(CaRoles.Read, await h.CaDatabase.GetRolesAsync(ca, refresh: true, Ct));
        Assert.Equal(CaRoles.Read, h.CaDatabase.CachedRoles(ca));
        Assert.Equal(2, h.Ca.Calls.Count(c => c.Operation == "Roles"));
    }

    [Fact]
    public async Task ThePlan_ReReadsTheRowsAndTheRoles_RightBeforePlanning()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var ca = KeyFileSamples.IssuingCa;
        var csr = new byte[] { 0x30, 0x03, 0x02, 0x01, 0x01 };
        var record = h.IssuingCa.AddPending(csr, @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddMinutes(-5));
        var shown = new CaRow(record.RequestId, CaRowDisposition.Pending) { RequesterName = @"CONTOSO\lucja.zolc" };
        await h.CaDatabase.GetRolesAsync(ca, refresh: false, Ct);

        // The page shows the row as pending, the cached roles say officer – but the CA denied it meanwhile and the role is gone.
        var plan = await h.CaDatabase.PlanAsync(new CaActionRequest(ca, ChangeAction.ApproveCertificateRequest, [shown]) { Title = "Zatwierdzenie" }, Ct);
        Assert.Equal(0, plan.ErrorCount);
        Assert.Equal(h.Sample.Lucja, plan.Objects[0].DistinguishedName, StringComparer.OrdinalIgnoreCase);

        h.IssuingCa.Roles = CaRoles.Read | CaRoles.Enroll;
        var denied = await DenyOnTheCaAsync(h, record.RequestId);
        Assert.Equal(CaRowDisposition.Denied, denied);

        plan = await h.CaDatabase.PlanAsync(new CaActionRequest(ca, ChangeAction.ApproveCertificateRequest, [shown]) { Title = "Zatwierdzenie" }, Ct);

        var issues = plan.Objects[0].Changes[0].Issues;
        Assert.Contains(issues, i => i.Code == CaIssueCodes.NotPending);
        Assert.Contains(issues, i => i.Code == CaIssueCodes.RoleMissing && i.Arguments[0] == nameof(CaRoles.Officer));
        Assert.Equal("Nie masz na urzędzie certyfikacji roli, której to wymaga: Wystawianie certyfikatów i zarządzanie nimi.",
            h.B2.Errors.TranslateIssue(issues.First(i => i.Code == CaIssueCodes.RoleMissing)));
        Assert.Equal(CaRoles.Read | CaRoles.Enroll, h.CaDatabase.CachedRoles(ca));
    }

    [Fact]
    public async Task ACaThatCannotBeReached_PutsItsReasonOnEveryStep_AndIsNotAsked()
    {
        using var h = await CertificatesHarness.CreateAsync();
        h.Ca.Availability = new CaClientAvailability(CaClientState.NoWindowsLogon);
        var row = new CaRow(7, CaRowDisposition.Issued) { SerialNumber = "6A01" };

        var plan = await h.CaDatabase.PlanAsync(new CaActionRequest(KeyFileSamples.IssuingCa, ChangeAction.RevokeCertificate, [row]) { Reason = CaRevocationReason.KeyCompromise }, Ct);

        var issue = Assert.Single(plan.Objects[0].Changes[0].Issues, i => i.Code == CaIssueCodes.Unavailable);
        Assert.Equal("Z tego okna nie można połączyć się z urzędem certyfikacji (okno połączono prostym powiązaniem, bez logowania Windows); nic nie zostanie wysłane.",
            h.B2.Errors.TranslateIssue(issue));
        Assert.Empty(h.Ca.Calls);
    }

    [Fact]
    public async Task TheHistory_IsTheIssuedAndPendingRowsOfTheRequester_OnEveryEnterpriseCa()
    {
        using var h = await CertificatesHarness.CreateAsync();
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A01);
        key.Dispose();
        h.IssuingCa.AddIssued(certificate, @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddDays(-40), callerName: @"CONTOSO\operator.it");
        h.IssuingCa.AddPending([0x30, 0x03, 0x02, 0x01, 0x01], @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddMinutes(-5));
        h.IssuingCa.AddPending([0x30, 0x03, 0x02, 0x01, 0x01], @"CONTOSO\jan.delacruz", IssuanceSamples.Template.Oid, PkiSamples.Now.AddMinutes(-5));

        var history = await h.CaDatabase.ReadHistoryAsync(@"CONTOSO\lucja.zolc", Ct);

        Assert.Equal([CaRowDisposition.Issued, CaRowDisposition.Pending], history.Select(r => r.Row.Disposition));
        Assert.All(history, r => Assert.Equal(KeyFileSamples.IssuingCa, r.Ca));
        Assert.Equal(@"CONTOSO\operator.it", history[0].Row.CallerName);
        Assert.NotNull(await h.CaDatabase.ReadBySerialAsync(KeyFileSamples.IssuingCa, FakeCertificateAuthorityExtensions.SerialOf(certificate).ToLowerInvariant(), Ct));
        Assert.Null(await h.CaDatabase.ReadBySerialAsync(KeyFileSamples.IssuingCa, "0BAD", Ct));
        Assert.Matches(@"^CaDatabaseService\(\d+ CAs with roles\)$", h.CaDatabase.ToString());
    }

    /// <summary>The CA denies a request by itself (another officer, <c>certsrv.msc</c>).</summary>
    private static async Task<CaRowDisposition> DenyOnTheCaAsync(CertificatesHarness h, int requestId)
    {
        var session = await h.Ca.ConnectAsync(KeyFileSamples.IssuingCa, h.B2.Sessions.Current!, Ct);
        await using (session)
        {
            var roles = h.IssuingCa.Roles;
            h.IssuingCa.Roles = CaRoles.Officer | CaRoles.Read;
            await session.DenyAsync(requestId, Ct);
            h.IssuingCa.Roles = roles;
        }

        return h.IssuingCa.Records.Single(r => r.RequestId == requestId).Disposition;
    }

    private static Task B2HarnessWait(Func<bool> condition) => Dialogs.B2Harness.WaitUntilAsync(condition);
}
