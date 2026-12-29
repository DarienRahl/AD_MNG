using AdMng.CertificateAuthority.Tests.FakeCertSrv;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>
/// <c>ICertView</c> streaming (docs/dev/p-certificate-services.md 3.5, <i>Views</i>): the result columns, the restrictions the CA
/// applies, rows in batches enumerated on the worker, the column, disposition and time mapping, the view objects released, and
/// cancellation between batches.
/// </summary>
public sealed class CaViewTests
{
    private static CancellationToken Ct => CaHarness.Ct;

    [Fact]
    public async Task AView_StreamsItsRowsInBatches_WithTheViewColumns_AndTheDispositionRestriction()
    {
        var harness = CaHarness.Create();
        for (var i = 0; i < 5; i++)
        {
            harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, i, 0));
        }

        harness.Server.AddPending(@"CONTOSO\anna.nowak", new DateTime(2026, 12, 2, 8, 0, 0));
        await using var session = await harness.ConnectAsync();

        var batches = await ReadAsync(session, new CaViewQuery(CaView.Issued) { BatchSize = 2 });

        Assert.Equal([2, 2, 1], batches.Select(batch => batch.Count));
        Assert.All(batches.SelectMany(batch => batch), row => Assert.Equal(CaRowDisposition.Issued, row.Disposition));
        var view = Assert.Single(harness.Server.Views);
        Assert.Equal(harness.Server.Config, view.Connection);
        Assert.Equal(CaColumns.ViewColumns, view.ResultColumns);
        Assert.Equal([("Request.Disposition", 0x1, 0, (object)20)], view.Restrictions);
        Assert.Equal(6, harness.Server.CountOf("Rows.Next"));
    }

    [Fact]
    public async Task ARow_IsMapped_UpperCaseSerialAndHash_UtcTimes_AndNoRevocationOnAnIssuedRow()
    {
        var harness = CaHarness.Create();
        var record = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, 30, 0), notAfter: new DateTime(2027, 12, 1, 8, 30, 0));
        record.RevokedReason = 0;
        await using var session = await harness.ConnectAsync();

        var row = Assert.Single(Assert.Single(await ReadAsync(session, new CaViewQuery(CaView.Issued))));

        Assert.Equal(record.RequestId, row.RequestId);
        Assert.Equal(record.Serial!.ToUpperInvariant(), row.SerialNumber);
        Assert.Equal("ABCDEF0123", row.CertificateHash);
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero), row.SubmittedWhen);
        Assert.Equal(new DateTimeOffset(2027, 12, 1, 8, 30, 0, TimeSpan.Zero), row.NotAfter);
        Assert.Equal(@"CONTOSO\lucja.zolc", row.RequesterName);
        Assert.Equal(@"CONTOSO\lucja.zolc", row.CallerName);
        Assert.Equal("Łucja Żółć", row.CommonName);
        Assert.Equal("lucja.zolc@contoso.test", row.Email);
        Assert.Equal("1.3.6.1.4.1.311.21.8.1.2", row.Template);
        Assert.Equal("Issued", row.DispositionMessage);
        Assert.Null(row.RevokedReason);
        Assert.Null(row.RevokedWhen);
        Assert.Null(row.CertificateDer);
        Assert.Equal("CaRow(Issued)", row.ToString());
    }

    [Fact]
    public async Task ARevokedRow_CarriesItsReasonAndTimes_AndAnEmptyColumnIsNoValue()
    {
        var harness = CaHarness.Create();
        var record = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, 30, 0));
        var pending = harness.Server.AddPending(@"CONTOSO\anna.nowak", new DateTime(2026, 12, 2, 8, 0, 0));
        await using var session = await harness.ConnectAsync();
        await session.RevokeAsync(record.Serial!, CaRevocationReason.KeyCompromise, null, Ct);

        var rows = (await ReadAsync(session, new CaViewQuery(null))).SelectMany(batch => batch).ToList();

        var revoked = Assert.Single(rows, row => row.RequestId == record.RequestId);
        Assert.Equal(CaRowDisposition.Revoked, revoked.Disposition);
        Assert.Equal(CaRevocationReason.KeyCompromise, revoked.RevokedReason);
        Assert.Equal(new DateTimeOffset(2026, 12, 15, 11, 0, 0, TimeSpan.Zero), revoked.RevokedWhen);
        Assert.Equal(revoked.RevokedWhen, revoked.RevokedEffectiveWhen);
        var waiting = Assert.Single(rows, row => row.RequestId == pending.RequestId);
        Assert.Equal(CaRowDisposition.Pending, waiting.Disposition);
        Assert.Null(waiting.SerialNumber);
        Assert.Null(waiting.ResolvedWhen);
        Assert.Null(waiting.NotAfter);
    }

    [Fact]
    public async Task AQueryWithoutAView_ReadsEveryDisposition_AndTheFailedViewIsARange()
    {
        var harness = CaHarness.Create();
        var issued = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, 0, 0));
        var denied = harness.Server.AddPending(@"CONTOSO\anna.nowak", new DateTime(2026, 12, 2, 8, 0, 0));
        denied.Disposition = 31;
        var error = harness.Server.AddPending(@"CONTOSO\anna.nowak", new DateTime(2026, 12, 2, 9, 0, 0));
        error.Disposition = 30;
        await using var session = await harness.ConnectAsync();

        var byId = (await ReadAsync(session, new CaViewQuery(null) { RequestId = denied.RequestId })).SelectMany(b => b).ToList();
        var failed = (await ReadAsync(session, new CaViewQuery(CaView.Failed))).SelectMany(b => b).ToList();
        var everything = (await ReadAsync(session, new CaViewQuery(null))).SelectMany(b => b).ToList();

        Assert.Equal([("Request.RequestID", 0x1, 0, (object)denied.RequestId)], harness.Server.Views[0].Restrictions);
        Assert.Equal(CaRowDisposition.Denied, Assert.Single(byId).Disposition);
        Assert.Equal([("Request.Disposition", 0x8, 0, (object)30), ("Request.Disposition", 0x4, 0, (object)31)], harness.Server.Views[1].Restrictions);
        Assert.Equal([denied.RequestId, error.RequestId], failed.Select(row => row.RequestId).Order());
        Assert.Empty(harness.Server.Views[2].Restrictions);
        Assert.Equal([issued.RequestId, denied.RequestId, error.RequestId], everything.Select(row => row.RequestId));
    }

    [Fact]
    public async Task TheFilters_AreRestrictionsTheCaApplies()
    {
        var harness = CaHarness.Create();
        var match = harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, 0, 0), notAfter: new DateTime(2027, 1, 10));
        harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, 0, 0), notAfter: new DateTime(2027, 6, 10));
        harness.Server.AddIssued(@"CONTOSO\anna.nowak", new DateTime(2026, 12, 1, 8, 0, 0), notAfter: new DateTime(2027, 1, 10));
        await using var session = await harness.ConnectAsync();
        var query = new CaViewQuery(CaView.Issued)
        {
            Template = "1.3.6.1.4.1.311.21.8.1.2",
            RequesterName = @"CONTOSO\lucja.zolc",
            NotAfterFrom = new DateTimeOffset(2027, 1, 1, 1, 0, 0, TimeSpan.FromHours(1)),
            NotAfterTo = new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero),
            SubmittedFrom = new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero),
            SubmittedTo = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero),
            SerialNumber = match.Serial!.ToUpperInvariant(),
        };

        var rows = (await ReadAsync(session, query)).SelectMany(b => b).ToList();

        Assert.Equal(match.RequestId, Assert.Single(rows).RequestId);
        Assert.Equal(
            [
                ("Request.Disposition", 0x1, 0, (object)20),
                ("SerialNumber", 0x1, 0, match.Serial!),
                ("Request.RequesterName", 0x1, 0, @"CONTOSO\lucja.zolc"),
                ("CertificateTemplate", 0x1, 0, "1.3.6.1.4.1.311.21.8.1.2"),
                ("NotAfter", 0x8, 0, new DateTime(2027, 1, 1, 0, 0, 0)),
                ("NotAfter", 0x2, 0, new DateTime(2027, 2, 1, 0, 0, 0)),
                ("Request.SubmittedWhen", 0x8, 0, new DateTime(2026, 11, 1, 0, 0, 0)),
                ("Request.SubmittedWhen", 0x2, 0, new DateTime(2026, 12, 2, 0, 0, 0)),
            ],
            Assert.Single(harness.Server.Views).Restrictions);
    }

    [Fact]
    public async Task TheRawCertificate_IsReadOnlyOnRequest_AsBase64_AndArrivesWhole()
    {
        var harness = CaHarness.Create();
        harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, 0, 0));
        await using var session = await harness.ConnectAsync();

        var row = Assert.Single(Assert.Single(await ReadAsync(session, new CaViewQuery(CaView.Issued) { IncludeCertificate = true })));

        Assert.Equal("RawCertificate", Assert.Single(harness.Server.Views).ResultColumns[^1]);
        Assert.Equal(harness.Server.IssuedDer, row.CertificateDer);
    }

    [Fact]
    public async Task EveryViewObject_IsReleasedOnTheWorker_WhenTheReadEnds()
    {
        var harness = CaHarness.Create();
        for (var i = 0; i < 3; i++)
        {
            harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, i, 0));
        }

        await using var session = await harness.ConnectAsync();
        await ReadAsync(session, new CaViewQuery(CaView.Issued) { BatchSize = 2 });
        await session.GetMyRolesAsync(Ct);

        Assert.Equal(0, harness.Server.Outstanding<FakeCertView>());
        Assert.Equal(0, harness.Server.Outstanding<FakeViewRows>());
        Assert.Equal(0, harness.Server.Outstanding<FakeViewColumns>());
        Assert.Equal(3, harness.Server.HandedOut.Count(value => value is FakeViewColumns));
    }

    [Fact]
    public async Task Cancellation_EndsTheEnumerationBetweenBatches_AndTheViewIsReleased()
    {
        var harness = CaHarness.Create();
        for (var i = 0; i < 6; i++)
        {
            harness.Server.AddIssued(@"CONTOSO\lucja.zolc", new DateTime(2026, 12, 1, 8, i, 0));
        }

        await using var session = await harness.ConnectAsync();
        using var cancellation = new CancellationTokenSource();
        var enumerator = session.ReadViewAsync(new CaViewQuery(CaView.Issued) { BatchSize = 2 }, cancellation.Token).GetAsyncEnumerator(Ct);
        try
        {
            Assert.True(await enumerator.MoveNextAsync());
            Assert.Equal(2, enumerator.Current.Count);
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await enumerator.MoveNextAsync());
        }
        finally
        {
            await enumerator.DisposeAsync();
        }

        await session.GetMyRolesAsync(Ct);
        Assert.Equal(2, harness.Server.CountOf("Rows.Next"));
        Assert.Equal(0, harness.Server.Outstanding<FakeCertView>());
        Assert.Equal(0, harness.Server.Outstanding<FakeViewRows>());
    }

    [Fact]
    public async Task AViewTheOperatorMayNotRead_FailsAccessDenied_NotAsAnOfficerCase()
    {
        var harness = CaHarness.Create();
        await using var session = await harness.ConnectAsync();
        harness.Server.Fail("View.OpenConnection", CaStatusCodes.AccessDenied);

        var failure = await Assert.ThrowsAsync<CertificateAuthorityException>(() => ReadAsync(session, new CaViewQuery(CaView.Pending)));

        Assert.Equal(CaErrorKind.AccessDenied, failure.Kind);
        await session.GetMyRolesAsync(Ct);
        Assert.Equal(0, harness.Server.Outstanding<FakeCertView>());
    }

    private static async Task<List<IReadOnlyList<CaRow>>> ReadAsync(ICertificateAuthoritySession session, CaViewQuery query)
    {
        var batches = new List<IReadOnlyList<CaRow>>();
        await foreach (var batch in session.ReadViewAsync(query, Ct))
        {
            batches.Add(batch);
        }

        return batches;
    }
}
