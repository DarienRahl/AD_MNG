using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// <i>W bazie urzędu</i> (docs/dev/p-certificate-services.md 3.5) against the fake CA: the views and filters applied on the CA and
/// streamed, the roles and the reachability that drive the actions, the actions as change plans (preview, warnings, audit, re-read,
/// rollback), the retrieval after the window's own approval, what other pages ask it to show, the language switch and a clean page
/// after the session changed.
/// </summary>
public sealed class CertificatesCaDatabasePageTests
{
    /// <summary>A request the fake CA can issue on approval (a real PKCS#10).</summary>
    private static readonly Lazy<byte[]> Csr = new(() =>
    {
        using var key = RSA.Create(2048);
        return new CertificateRequest("CN=Jan", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1).CreateSigningRequest();
    });

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record Setup(
        CertificatesHarness H, CertificatesCaDatabasePageViewModel Page, List<PkiPageRequest> Navigated,
        FakeCaRecord Issued, FakeCaRecord Pending, string Serial, string TemplateOid) : IDisposable
    {
        /// <summary>Shows the page with the issuing CA chosen (the forest has a second enterprise CA, listed first).</summary>
        public Task OpenAsync(PkiPageRequest? request = null)
        {
            request ??= new PkiPageRequest(PkiPageKind.CaDatabase);
            return Page.ActivateAsync(request with { CaDn = request.CaDn ?? H.Pki.Sample.IssuingCa });
        }

        public void Dispose()
        {
            Page.Dispose();
            H.Dispose();
        }
    }

    /// <summary>Łucja's certificate issued 40 days ago by the operator, Jan's request pending since 5 minutes.</summary>
    private static async Task<Setup> CreateAsync(CultureInfo? culture = null)
    {
        var h = await CertificatesHarness.CreateAsync(culture);
        var template = (await h.Snapshot.GetAsync(false, null, Ct)).Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A01);
        key.Dispose();
        var serial = FakeCertificateAuthorityExtensions.SerialOf(certificate);
        var issued = h.IssuingCa.AddIssued(certificate, KeyFileSamples.Lucja.RequesterName, template.Oid, PkiSamples.Now.AddDays(-40), callerName: @"CONTOSO\operator.it");
        var pending = h.IssuingCa.AddPending(Csr.Value, KeyFileSamples.Jan.RequesterName, template.Oid, PkiSamples.Now.AddMinutes(-5));
        var navigated = new List<PkiPageRequest>();
        var page = new CertificatesCaDatabasePageViewModel(h.WindowServices(), navigated.Add);
        return new Setup(h, page, navigated, issued, pending, serial, template.Oid!);
    }

    /// <summary>Runs the plan of every preview and keeps the plans (and the results) it showed.</summary>
    private static List<ChangePlan> RunPreviews(CertificatesHarness h, Func<ChangePlanPreviewViewModel, Task>? before = null, Func<ChangePlanPreviewViewModel, Task>? after = null)
    {
        var plans = new List<ChangePlan>();
        h.CertificateDialogs.Preview = async preview =>
        {
            plans.Add(preview.Plan);
            if (before is not null)
            {
                await before(preview);
            }

            await preview.ExecuteCommand.ExecuteAsync(null);
            if (after is not null)
            {
                await after(preview);
            }
        };
        return plans;
    }

    private static Task Loaded(CertificatesCaDatabasePageViewModel page) => B2Harness.WaitUntilAsync(() => !page.IsLoading && page.HasLoaded);

    private static CaRequestRowViewModel Row(CertificatesCaDatabasePageViewModel page, FakeCaRecord record) =>
        page.Rows.Single(r => r.RequestId == record.RequestId);

    private static async Task<CaRequestRowViewModel> SelectAsync(CertificatesCaDatabasePageViewModel page, FakeCaRecord record, CaView view)
    {
        if (page.SelectedView?.View != view)
        {
            page.SelectedView = page.Views.Single(v => v.View == view);
            await Loaded(page);
        }

        var row = Row(page, record);
        page.SelectedRow = row;
        return row;
    }

    [Fact]
    public async Task FirstShown_ItReadsTheIssuedView_WithTheRoles_TheColumns_AndTheRequestersAccounts()
    {
        using var s = await CreateAsync();

        await s.OpenAsync();

        Assert.True(s.Page.HasLoaded);
        Assert.Null(s.Page.Error);
        Assert.Equal(KeyFileSamples.IssuingCa, s.Page.SelectedAuthority!.Ca);
        Assert.Equal(CaView.Issued, s.Page.SelectedView!.View);
        Assert.Equal([null, CaView.Issued, CaView.Revoked, CaView.Pending, CaView.Failed], s.Page.Views.Select(v => v.View));
        Assert.StartsWith("Twoje role: ", s.Page.RolesText, StringComparison.Ordinal);

        var row = Assert.Single(s.Page.Rows);
        Assert.Equal(s.Issued.RequestId, row.RequestId);
        Assert.Equal(KeyFileSamples.Lucja.RequesterName, row.RequesterName);
        Assert.Equal(@"CONTOSO\operator.it", row.CallerName);
        Assert.Equal(s.Serial, row.SerialNumber);
        Assert.Equal("Wystawiony", row.DispositionText);
        Assert.NotEqual(s.TemplateOid, row.TemplateText);
        Assert.NotEmpty(row.TemplateText);
        Assert.StartsWith("pozostało dni", row.DaysLeftText, StringComparison.Ordinal);
        Assert.Equal(s.H.Sample.Lucja, row.AccountDn, StringComparer.OrdinalIgnoreCase);
        Assert.True(row.HasAccount);

        // Nothing is chosen for the operator: the actions wait for a selection.
        Assert.Null(s.Page.SelectedRow);
        Assert.False(s.Page.RevokeCommand.CanExecute(null));
        Assert.Equal("Zaznacz wystawiony albo wstrzymany certyfikat.", s.Page.RevokeDisabledReason);
        Assert.Equal("Zaznacz oczekujące żądanie.", s.Page.ApproveDisabledReason);
        Assert.True(s.Page.PublishCrlCommand.CanExecute(null));

        s.Page.SelectedRow = row;
        Assert.True(s.Page.RevokeCommand.CanExecute(null));
        Assert.Null(s.Page.RevokeDisabledReason);
        Assert.False(s.Page.ApproveCommand.CanExecute(null));
        Assert.Contains("Żądania: 1", s.Page.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCaPicker_ListsEveryEnterpriseCa_AndChoosingAnotherReadsIt()
    {
        using var s = await CreateAsync();

        await s.Page.ActivateAsync(null);

        Assert.Equal(2, s.Page.Authorities.Count);
        Assert.NotEqual(KeyFileSamples.IssuingCa, s.Page.SelectedAuthority!.Ca);
        Assert.Empty(s.Page.Rows);

        s.Page.SelectedAuthority = s.Page.Authorities.Single(a => a.Ca == KeyFileSamples.IssuingCa);
        await Loaded(s.Page);

        Assert.Equal(s.Issued.RequestId, Assert.Single(s.Page.Rows).RequestId);
        Assert.Contains(KeyFileSamples.IssuingCa.CaName, s.Page.SelectedAuthority!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheViewsAndTheFilters_AreAppliedByTheCa()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();

        s.Page.SelectedView = s.Page.Views.Single(v => v.View == CaView.Pending);
        await Loaded(s.Page);
        Assert.Equal(s.Pending.RequestId, Assert.Single(s.Page.Rows).RequestId);
        Assert.False(s.Page.CanFilterByExpiry);

        s.Page.SelectedView = s.Page.Views.Single(v => v.View is null);
        await Loaded(s.Page);
        Assert.Equal(2, s.Page.Rows.Count);

        s.Page.RequesterFilter = KeyFileSamples.Jan.RequesterName!;
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Equal(s.Pending.RequestId, Assert.Single(s.Page.Rows).RequestId);

        await s.Page.ClearFiltersCommand.ExecuteAsync(null);
        Assert.Empty(s.Page.RequesterFilter);
        Assert.Equal(2, s.Page.Rows.Count);

        s.Page.RequestIdFilter = s.Issued.RequestId.ToString(CultureInfo.InvariantCulture);
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Equal(s.Issued.RequestId, Assert.Single(s.Page.Rows).RequestId);

        s.Page.RequestIdFilter = string.Empty;
        s.Page.ExpiresInDaysFilter = "0";
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Empty(s.Page.Rows);

        s.Page.ExpiresInDaysFilter = "36500";
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Equal(s.Issued.RequestId, Assert.Single(s.Page.Rows).RequestId);

        s.Page.SubmittedFromDate = PkiSamples.Now.AddDays(-1).UtcDateTime.Date;
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Empty(s.Page.Rows);

        s.Page.ExpiresInDaysFilter = string.Empty;
        s.Page.SubmittedFromDate = PkiSamples.Now.AddDays(-40).UtcDateTime.Date;
        s.Page.SubmittedToDate = PkiSamples.Now.AddDays(-40).UtcDateTime.Date;
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Equal(s.Issued.RequestId, Assert.Single(s.Page.Rows).RequestId);

        var views = s.H.Ca.Calls.Count(c => c.Operation == "View");
        s.Page.SubmittedFromDate = PkiSamples.Now.UtcDateTime.Date;
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Equal("Data „od” jest późniejsza niż data „do”.", s.Page.FilterError);
        Assert.Equal(s.Page.FilterError, s.Page.Status.Current.Message);
        Assert.Equal(views, s.H.Ca.Calls.Count(c => c.Operation == "View"));

        await s.Page.ClearFiltersCommand.ExecuteAsync(null);
        s.Page.RequestIdFilter = "x";
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Equal("Numer żądania to liczba większa od zera.", s.Page.FilterError);

        s.Page.RequestIdFilter = string.Empty;
        s.Page.ExpiresInDaysFilter = "-3";
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Equal("Liczba dni to liczba od 0 do 36500.", s.Page.FilterError);

        s.Page.ExpiresInDaysFilter = string.Empty;
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Empty(s.Page.FilterError);
        Assert.Equal(2, s.Page.Rows.Count);
    }

    [Fact]
    public async Task TheTemplateFilter_ListsTheTemplatesByName_AndIsAppliedByTheCa()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();

        Assert.Null(s.Page.Templates[0].Value);
        Assert.Equal("Wszystkie szablony", s.Page.Templates[0].Text);
        var signing = s.Page.Templates.Single(t => t.Value == s.TemplateOid);
        var other = s.Page.Templates.First(t => t.Value is not null && t.Value != s.TemplateOid);

        s.Page.SelectedTemplate = other;
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Empty(s.Page.Rows);

        s.Page.SelectedTemplate = s.Page.Templates.Single(t => t.Value == signing.Value);
        await s.Page.ApplyFiltersCommand.ExecuteAsync(null);
        Assert.Equal(s.Issued.RequestId, Assert.Single(s.Page.Rows).RequestId);
    }

    [Fact]
    public async Task TheTextFilter_HidesRows_WithoutAskingTheCa()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        s.Page.SelectedView = s.Page.Views.Single(v => v.View is null);
        await Loaded(s.Page);
        var calls = s.H.Ca.Calls.Count;
        s.Page.SelectedRow = Row(s.Page, s.Pending);

        s.Page.FilterText = "operator.it";

        Assert.Equal(s.Issued.RequestId, Assert.Single(s.Page.Rows).RequestId);
        Assert.Equal("pokazano 1 z 2", s.Page.ShownText);
        Assert.Contains("pokazano 1 z 2", s.Page.Status.Current.Message, StringComparison.Ordinal);
        Assert.Null(s.Page.SelectedRow);
        Assert.False(s.Page.ApproveCommand.CanExecute(null));
        Assert.Equal(calls, s.H.Ca.Calls.Count);

        s.Page.FilterText = string.Empty;
        Assert.Equal(2, s.Page.Rows.Count);
        Assert.Empty(s.Page.ShownText);
    }

    [Fact]
    public async Task ALargeView_ArrivesInBatches_WithEveryRow()
    {
        using var s = await CreateAsync();
        for (var i = 0; i < 1_200; i++)
        {
            s.H.IssuingCa.AddPending(Csr.Value, KeyFileSamples.Jan.RequesterName, s.TemplateOid, PkiSamples.Now.AddMinutes(-1));
        }

        await s.OpenAsync(new PkiPageRequest(PkiPageKind.CaDatabase) { View = CaView.Pending });

        Assert.Equal(1_201, s.Page.Rows.Count);
        Assert.All(s.Page.Rows, r => Assert.True(r.HasAccount));
        Assert.Contains("Żądania: 1", s.Page.Status.Current.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CaClientState.NeedsWindowsAccount, "Z urzędu certyfikacji można korzystać tylko przez konto Windows CONTOSO\\operator, na którym działa program; to okno połączono innym kontem.")]
    [InlineData(CaClientState.NoWindowsLogon, "Dostęp do urzędu: okno połączono prostym powiązaniem, bez logowania Windows")]
    [InlineData(CaClientState.NotSupported, "Dostęp do urzędu: niemożliwe na tym komputerze")]
    public async Task ACaThatCannotBeUsedFromThisWindow_IsSaidInTheStatusLine_AndNotAsked(CaClientState state, string expected)
    {
        using var s = await CreateAsync();
        s.H.Ca.Availability = new CaClientAvailability(state)
        {
            AccountName = state == CaClientState.NeedsWindowsAccount ? @"CONTOSO\operator" : null,
        };

        await s.OpenAsync();

        Assert.True(s.Page.HasLoaded);
        Assert.Null(s.Page.Error);
        Assert.Equal(expected, s.Page.Status.Current.Message);
        Assert.Equal(PageStatusKind.Attention, s.Page.Status.Current.Kind);
        Assert.Empty(s.Page.Rows);
        Assert.Empty(s.H.Ca.Calls);
        Assert.False(s.Page.PublishCrlCommand.CanExecute(null));
        Assert.Equal(expected, s.Page.PublishCrlDisabledReason);
        Assert.Equal(expected, s.Page.ApproveDisabledReason);
    }

    [Fact]
    public async Task ACaThatCannotBeReached_IsAFailedRead_WithRetry()
    {
        using var s = await CreateAsync();
        s.H.Ca.ConnectFailures[KeyFileSamples.IssuingCa] = CaErrorKind.Unreachable;

        await s.OpenAsync();

        Assert.Equal("Urząd certyfikacji nie odpowiada.", s.Page.Error);
        Assert.Equal(PageStatusKind.Error, s.Page.Status.Current.Kind);
        Assert.NotNull(s.Page.Status.Current.Action);
        Assert.Empty(s.Page.Rows);
        Assert.False(s.Page.PublishCrlCommand.CanExecute(null));
        Assert.Equal("Nie odczytano Twoich ról na tym urzędzie certyfikacji.", s.Page.PublishCrlDisabledReason);
        Assert.Equal(2, s.Page.Authorities.Count);

        s.H.Ca.ConnectFailures.Clear();
        await s.Page.RefreshCommand.ExecuteAsync(null);

        Assert.Null(s.Page.Error);
        Assert.NotEmpty(s.Page.Rows);
    }

    [Fact]
    public async Task ACaThatDoesNotAnswerInTime_SaysSo()
    {
        using var s = await CreateAsync();
        s.H.IssuingCa.FailNext = CaErrorKind.Timeout;

        await s.OpenAsync();

        Assert.Equal("Urząd certyfikacji nie odpowiedział na czas.", s.Page.Error);
        await s.Page.RefreshCommand.ExecuteAsync(null);
        Assert.Null(s.Page.Error);
        Assert.NotEmpty(s.Page.Rows);
    }

    [Fact]
    public async Task WithoutAReadRole_ThePageSaysSo_AndReadsNothing()
    {
        using var s = await CreateAsync();
        s.H.IssuingCa.Roles = CaRoles.None;

        await s.OpenAsync();

        Assert.Empty(s.Page.Rows);
        Assert.Equal(PageStatusKind.Attention, s.Page.Status.Current.Kind);
        Assert.StartsWith("Twoje role na tym urzędzie certyfikacji nie pozwalają odczytać jego bazy: ", s.Page.Status.Current.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(s.H.Ca.Calls, c => c.Operation == "View");
        Assert.StartsWith("Potrzebna rola:", s.Page.PublishCrlDisabledReason!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithoutTheOfficerOrManagerRole_TheActionsAreDisabledWithTheReason()
    {
        using var s = await CreateAsync();
        s.H.IssuingCa.Roles = CaRoles.Read | CaRoles.Enroll;
        await s.OpenAsync();
        await SelectAsync(s.Page, s.Pending, CaView.Pending);

        Assert.False(s.Page.ApproveCommand.CanExecute(null));
        Assert.False(s.Page.DenyCommand.CanExecute(null));
        Assert.False(s.Page.PublishCrlCommand.CanExecute(null));
        Assert.Equal("Potrzebna rola: Wystawianie certyfikatów i zarządzanie nimi", s.Page.ApproveDisabledReason);
        Assert.Equal("Potrzebna rola: Wystawianie certyfikatów i zarządzanie nimi", s.Page.RevokeDisabledReason);
        Assert.Equal("Potrzebna rola: Zarządzanie urzędem certyfikacji", s.Page.PublishCrlDisabledReason);
    }

    [Fact]
    public async Task Approve_ShowsThePlan_RunsItAfterConfirmation_AuditsIt_AndReadsTheRowAgain()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        var row = await SelectAsync(s.Page, s.Pending, CaView.Pending);
        var plans = RunPreviews(s.H);

        await s.Page.ApproveCommand.ExecuteAsync(null);

        var plan = Assert.Single(plans);
        Assert.Equal("Zatwierdzenie żądań", plan.Title);
        Assert.Equal("Zatwierdzenie żądań", Assert.Single(s.H.CertificateDialogs.Previews));
        var step = Assert.Single(Assert.Single(plan.Objects).Changes);
        Assert.Equal(ChangeAction.ApproveCertificateRequest, step.Action);
        Assert.Equal(s.Pending.RequestId, step.CertificateAuthority!.RequestId);
        Assert.Contains(step.Issues, i => i.Code == IssueCodes.NotReversible);
        Assert.Equal(s.H.Sample.Jan, plan.Objects[0].DistinguishedName, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(CaRowDisposition.Issued, s.Pending.Disposition);
        Assert.Contains(s.H.Ca.Calls, c => c.Operation == "Approve");

        // The row is read again by its ID and shown as issued; the selection stays.
        Assert.Same(row, s.Page.SelectedRow);
        Assert.Equal(CaRowDisposition.Issued, row.Disposition);
        Assert.False(s.Page.ApproveCommand.CanExecute(null));

        var entry = Assert.Single(s.H.B2.AuditLog.Entries, e => e.Action == nameof(ChangeAction.ApproveCertificateRequest));
        Assert.True(entry.Succeeded);
        Assert.Equal(KeyFileSamples.IssuingCa.ConfigString, entry.Server);
        Assert.Equal(s.H.Sample.Jan, entry.DistinguishedName, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ClosingThePreview_WithoutRunningIt_ChangesNothing()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        await SelectAsync(s.Page, s.Pending, CaView.Pending);

        await s.Page.DenyCommand.ExecuteAsync(null);

        Assert.Equal("Odrzucenie żądań", Assert.Single(s.H.CertificateDialogs.Previews));
        Assert.Equal(CaRowDisposition.Pending, s.Pending.Disposition);
        Assert.DoesNotContain(s.H.Ca.Calls, c => c.Operation == "Deny");
        Assert.False(s.Page.IsBusy);
        Assert.True(s.Page.DenyCommand.CanExecute(null));
    }

    [Fact]
    public async Task ACaThatRefusesAsNotOfficer_IsSaidInTheResults_AndTheRowStays()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        var row = await SelectAsync(s.Page, s.Pending, CaView.Pending);
        var messages = new List<string>();

        // The role is there when the plan is made and gone when it runs (the certificate manager restrictions).
        RunPreviews(
            s.H,
            before: _ =>
            {
                s.H.IssuingCa.Roles = CaRoles.Read | CaRoles.Enroll;
                return Task.CompletedTask;
            },
            after: preview =>
            {
                messages.AddRange(preview.ResultRows.Select(r => r.Message));
                return Task.CompletedTask;
            });

        await s.Page.DenyCommand.ExecuteAsync(null);

        Assert.Contains("Nie jesteś menedżerem certyfikatów tego urzędu", Assert.Single(messages), StringComparison.Ordinal);
        Assert.Equal(CaRowDisposition.Pending, row.Disposition);
        var entry = Assert.Single(s.H.B2.AuditLog.Entries, e => e.Action == nameof(ChangeAction.DenyCertificateRequest));
        Assert.False(entry.Succeeded);
    }

    [Fact]
    public async Task AFailedRead_BeforeThePlan_IsSaidOnThePage()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        await SelectAsync(s.Page, s.Pending, CaView.Pending);
        s.H.IssuingCa.FailNext = CaErrorKind.Unreachable;

        await s.Page.ApproveCommand.ExecuteAsync(null);

        Assert.Empty(s.H.CertificateDialogs.Previews);
        Assert.Equal(PageStatusKind.Error, s.Page.Status.Current.Kind);
        Assert.Equal("Urząd certyfikacji nie odpowiada.", s.Page.Status.Current.Message);
        Assert.False(s.Page.IsBusy);
    }

    [Fact]
    public async Task Revoke_AsksForTheReasonAndTheTime_AndAHoldCanBeReleasedAgain()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        var row = await SelectAsync(s.Page, s.Issued, CaView.Issued);

        s.Page.RevokeCommand.Execute(null);

        var panel = s.Page.Revocation!;
        Assert.Equal("Certyfikaty do odwołania: 1", panel.Title);
        Assert.Equal(CaViews.OfferedReasons, panel.Reasons.Select(r => r.Reason));
        Assert.Equal(CaRevocationReason.Unspecified, panel.SelectedReason!.Reason);
        Assert.True(panel.IsEffectiveNow);
        Assert.Empty(s.H.CertificateDialogs.Previews);
        s.Page.CancelRevocationCommand.Execute(null);
        Assert.Null(s.Page.Revocation);

        s.Page.RevokeCommand.Execute(null);
        panel = s.Page.Revocation!;
        panel.SelectedReason = panel.Reasons.Single(r => r.Reason == CaRevocationReason.CertificateHold);
        panel.IsEffectiveLater = true;
        panel.EffectiveTimeText = "25:00";
        await s.Page.ConfirmRevocationCommand.ExecuteAsync(null);
        Assert.Equal("Podaj datę i godzinę w postaci GG:mm.", panel.Error);
        Assert.Empty(s.H.CertificateDialogs.Previews);

        panel.EffectiveDate = new DateTime(2026, 10, 12);
        panel.EffectiveTimeText = "08:30";
        var plans = RunPreviews(s.H);
        await s.Page.ConfirmRevocationCommand.ExecuteAsync(null);

        var step = Assert.Single(Assert.Single(plans).Objects[0].Changes);
        Assert.Equal(CaRevocationReason.CertificateHold, step.CertificateAuthority!.Reason);
        Assert.Equal(new DateTimeOffset(2026, 10, 12, 8, 30, 0, TimeSpan.Zero), step.CertificateAuthority.EffectiveAt);
        Assert.DoesNotContain(step.Issues, i => i.Code == IssueCodes.NotReversible);
        Assert.Null(s.Page.Revocation);
        Assert.Equal(CaRowDisposition.Revoked, s.Issued.Disposition);
        Assert.Equal(CaRevocationReason.CertificateHold, s.Issued.RevokedReason);
        Assert.Equal("Odwołany", row.DispositionText);
        Assert.Equal("Wstrzymanie", row.RevokedReasonText);
        Assert.True(row.IsOnHold);

        Assert.True(s.Page.UnrevokeCommand.CanExecute(null));
        await s.Page.UnrevokeCommand.ExecuteAsync(null);

        Assert.Equal(CaRowDisposition.Issued, s.Issued.Disposition);
        Assert.Equal(CaRowDisposition.Issued, row.Disposition);
        Assert.False(s.Page.UnrevokeCommand.CanExecute(null));
        Assert.Equal("Zaznacz wstrzymany certyfikat.", s.Page.UnrevokeDisabledReason);
    }

    [Fact]
    public async Task Revoke_WithAFinalReason_WarnsThatItCannotBeUndone_AndTheRollbackOfAHoldReleasesIt()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        var row = await SelectAsync(s.Page, s.Issued, CaView.Issued);
        s.Page.RevokeCommand.Execute(null);
        s.Page.Revocation!.SelectedReason = s.Page.Revocation.Reasons.Single(r => r.Reason == CaRevocationReason.CertificateHold);

        // The preview's Undo of the revocation with certificateHold releases it again.
        RunPreviews(s.H, after: async preview =>
        {
            Assert.True(preview.UndoCommand.CanExecute(null));
            preview.UndoCommand.Execute(null);
            await preview.ExecuteCommand.ExecuteAsync(null);
        });
        await s.Page.ConfirmRevocationCommand.ExecuteAsync(null);
        Assert.Equal(CaRowDisposition.Issued, s.Issued.Disposition);
        Assert.Equal(CaRowDisposition.Issued, row.Disposition);
        Assert.Contains(s.H.Ca.Calls, c => c.Operation == "Unrevoke");

        // A final reason: the preview warns, and its Undo has nothing to send.
        var plans = RunPreviews(s.H, after: preview =>
        {
            preview.UndoCommand.Execute(null);
            Assert.False(preview.IsRollbackPreview);
            return Task.CompletedTask;
        });
        s.Page.SelectedRow = row;
        s.Page.RevokeCommand.Execute(null);
        s.Page.Revocation!.SelectedReason = s.Page.Revocation.Reasons.Single(r => r.Reason == CaRevocationReason.KeyCompromise);
        Assert.Empty(s.H.B2.Dialogs.TypedConfirmations);
        s.H.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await s.Page.ConfirmRevocationCommand.ExecuteAsync(null);
        Assert.Equal("1", Assert.Single(s.H.B2.Dialogs.TypedConfirmations).Expected);

        Assert.Contains(Assert.Single(plans).Objects[0].Changes[0].Issues, i => i.Code == IssueCodes.NotReversible);
        Assert.Equal(CaRevocationReason.KeyCompromise, s.Issued.RevokedReason);
        Assert.False(s.Page.UnrevokeCommand.CanExecute(null));
    }

    [Fact]
    public async Task PublishCrl_PublishesTheBaseOrTheDeltaCrl_ThroughThePlan()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        var plans = RunPreviews(s.H);

        await s.Page.PublishCrlCommand.ExecuteAsync(null);
        await s.Page.PublishDeltaCrlCommand.ExecuteAsync(null);

        Assert.Equal(["Publikacja listy CRL", "Publikacja listy CRL"], plans.Select(p => p.Title));
        Assert.Equal([CaCrlPublish.Base, CaCrlPublish.Delta], s.H.IssuingCa.PublishedCrls);
        Assert.Equal(2, s.H.B2.AuditLog.Entries.Count(e => e.Action == nameof(ChangeAction.PublishCrl) && e.Succeeded));
    }

    [Fact]
    public async Task ApprovingTheWindowsPendingRequest_RetrievesItsFiles_AndOffersToRevokeThePreviousCertificate()
    {
        using var s = await CreateAsync();
        var h = s.H;

        // An earlier certificate of Łucja in her folder, then a re-issue that pends.
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A02);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            h.Files.AddFile(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".sig"),
                SigContainer.Write(certificate, key.Pkcs8, password, forcePasswordChange: false));
        }

        h.Files.AddFile(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx"), [1, 2, 3]);
        var previous = h.IssuingCa.AddIssued(certificate, KeyFileSamples.Lucja.RequesterName, s.TemplateOid, PkiSamples.Now.AddDays(-30));
        h.IssuingCa.TemplateDispositions[KeyFileTemplates.Signing] = CaSubmitDisposition.UnderSubmission;
        await h.IssueAsync(h.Sample.Lucja);
        var pending = Assert.Single(h.Session.Pending);
        var record = h.IssuingCa.Records.Single(r => r.RequestId == pending.RequestId);

        await s.OpenAsync(new PkiPageRequest(PkiPageKind.CaDatabase) { View = CaView.Pending });
        s.Page.SelectedRow = Row(s.Page, record);
        var plans = RunPreviews(h);
        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);

        await s.Page.ApproveCommand.ExecuteAsync(null);

        Assert.Equal(["Zatwierdzenie żądań", "Odwołanie poprzedniego certyfikatu"], plans.Select(p => p.Title));
        var outcome = Assert.Single(h.Session.Outcomes);
        Assert.Equal(IssuanceStatus.Issued, outcome.Status);
        Assert.Empty(h.Session.Pending);
        using (var pfx = await h.Writer.ReadPfxAsync(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx"), outcome.Password!, Ct))
        {
            Assert.Equal(PfxReadStatus.Ok, pfx.Status);
        }

        Assert.Equal(CaRowDisposition.Revoked, previous.Disposition);
        Assert.Equal(CaRevocationReason.Superseded, previous.RevokedReason);
        Assert.False(h.Session.OwesPreviousRevocation(outcome));
        Assert.Equal("Odebrane certyfikaty z zapisanymi plikami: 1", s.Page.Status.Current.Message);
        Assert.Equal(PageStatusKind.Done, s.Page.Status.Current.Kind);
    }

    [Fact]
    public async Task AFinalRevocation_ThatIsNotConfirmedByItsNumber_SendsNothing()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        await SelectAsync(s.Page, s.Issued, CaView.Issued);
        RunPreviews(s.H);
        s.Page.RevokeCommand.Execute(null);
        s.Page.Revocation!.SelectedReason = s.Page.Revocation.Reasons.Single(r => r.Reason == CaRevocationReason.KeyCompromise);

        await s.Page.ConfirmRevocationCommand.ExecuteAsync(null);

        var question = Assert.Single(s.H.B2.Dialogs.TypedConfirmations);
        Assert.Equal("1", question.Expected);
        Assert.Contains("nie można cofnąć", question.Message, StringComparison.Ordinal);
        Assert.Contains("contoso.test", question.Message, StringComparison.Ordinal);
        Assert.Equal(CaRowDisposition.Issued, s.Issued.Disposition);
        Assert.DoesNotContain(s.H.Ca.Calls, c => c.Operation == "Revoke");
    }

    [Fact]
    public async Task ManyDenials_AskForTheNumber_AboveTheConfirmationThreshold()
    {
        using var s = await CreateAsync();
        var second = s.H.IssuingCa.AddPending(Csr.Value, KeyFileSamples.Lucja.RequesterName, s.TemplateOid, PkiSamples.Now.AddMinutes(-4));
        await s.H.B2.Settings.UpdateAsync(settings => settings.ConfirmationThreshold = 1, Ct);
        await s.OpenAsync();
        await SelectAsync(s.Page, s.Pending, CaView.Pending);
        s.Page.SetSelection([Row(s.Page, s.Pending), Row(s.Page, second)]);
        RunPreviews(s.H);

        await s.Page.DenyCommand.ExecuteAsync(null);

        Assert.Equal("2", Assert.Single(s.H.B2.Dialogs.TypedConfirmations).Expected);
        Assert.Equal(CaRowDisposition.Pending, second.Disposition);
        Assert.DoesNotContain(s.H.Ca.Calls, c => c.Operation == "Deny");
    }

    [Fact]
    public async Task TheRevocationPanel_ClosesWhenTheSelectionChanges_AndStaysWhileItDoesNot()
    {
        using var s = await CreateAsync();
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Jan, 0x6A03);
        key.Dispose();
        var second = s.H.IssuingCa.AddIssued(certificate, KeyFileSamples.Jan.RequesterName, s.TemplateOid, PkiSamples.Now.AddDays(-2));
        await s.OpenAsync();
        var row = await SelectAsync(s.Page, s.Issued, CaView.Issued);
        var other = Row(s.Page, second);

        s.Page.RevokeCommand.Execute(null);
        s.Page.SetSelection([row]);
        Assert.NotNull(s.Page.Revocation);

        s.Page.SetSelection([row, other]);
        Assert.Null(s.Page.Revocation);

        // A multi-selection opens the panel for all of it; taking one away closes it.
        s.Page.RevokeCommand.Execute(null);
        Assert.Equal(2, s.Page.Revocation!.Rows.Count);
        s.Page.SetSelection([other, row]);
        Assert.NotNull(s.Page.Revocation);
        s.Page.SetSelection([row]);
        Assert.Null(s.Page.Revocation);

        s.Page.SetSelection([]);
        s.Page.SelectedRow = row;
        s.Page.RevokeCommand.Execute(null);
        s.Page.SelectedRow = other;
        Assert.Null(s.Page.Revocation);

        s.Page.RevokeCommand.Execute(null);
        s.Page.FilterText = "nikt taki";
        Assert.Null(s.Page.Revocation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePreviousRevocationAfterAnApproval_StaysOwedWhenItIsNotRun_AndIsSettledWhenThereIsNothingLeft(bool alreadyRevoked)
    {
        using var s = await CreateAsync();
        var h = s.H;
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6A02);
        using (key)
        using (var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength))
        {
            h.Files.AddFile(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".sig"),
                SigContainer.Write(certificate, key.Pkcs8, password, forcePasswordChange: false));
        }

        h.Files.AddFile(CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx"), [1, 2, 3]);
        var previous = h.IssuingCa.AddIssued(certificate, KeyFileSamples.Lucja.RequesterName, s.TemplateOid, PkiSamples.Now.AddDays(-30));
        h.IssuingCa.TemplateDispositions[KeyFileTemplates.Signing] = CaSubmitDisposition.UnderSubmission;
        await h.IssueAsync(h.Sample.Lucja);
        var record = h.IssuingCa.Records.Single(r => r.RequestId == Assert.Single(h.Session.Pending).RequestId);
        await s.OpenAsync(new PkiPageRequest(PkiPageKind.CaDatabase) { View = CaView.Pending });
        s.Page.SelectedRow = Row(s.Page, record);

        // Only the approval runs; the revocation's preview is closed, or there is nothing to revoke any more.
        var plans = new List<string>();
        h.CertificateDialogs.Preview = async preview =>
        {
            plans.Add(preview.Plan.Title);
            if (plans.Count == 1)
            {
                await preview.ExecuteCommand.ExecuteAsync(null);
                if (alreadyRevoked)
                {
                    await using var session = await h.Ca.ConnectAsync(KeyFileSamples.IssuingCa, h.B2.Sessions.Current!, Ct);
                    await session.RevokeAsync(previous.Certificate!.SerialNumber, CaRevocationReason.KeyCompromise, null, Ct);
                }
            }
        };

        await s.Page.ApproveCommand.ExecuteAsync(null);

        var outcome = Assert.Single(h.Session.Outcomes);
        Assert.Equal(IssuanceStatus.Issued, outcome.Status);
        Assert.Equal(alreadyRevoked ? 1 : 2, plans.Count);
        Assert.Equal(!alreadyRevoked, h.Session.OwesPreviousRevocation(outcome));
    }

    [Fact]
    public async Task ARequestOfKontrole_SelectsItsRow_AndOpensTheRevocationWithTheSuggestedReason()
    {
        using var s = await CreateAsync();

        await s.OpenAsync(new PkiPageRequest(PkiPageKind.CaDatabase)
        {
            CaDn = KeyFileSamples.IssuingCa.EnrollmentServiceDn,
            View = CaView.Issued,
            RequestId = s.Issued.RequestId,
            SerialNumber = s.Serial,
            Revoke = CaRevocationReason.CessationOfOperation,
        });

        Assert.Equal(s.Issued.RequestId, s.Page.SelectedRow!.RequestId);
        Assert.Equal(CaRevocationReason.CessationOfOperation, s.Page.Revocation!.SelectedReason!.Reason);
        Assert.Empty(s.H.CertificateDialogs.Previews);
        Assert.Equal(CaRowDisposition.Issued, s.Issued.Disposition);

        // The same request again reads again and shows the panel again.
        s.Page.CancelRevocationCommand.Execute(null);
        await s.OpenAsync(new PkiPageRequest(PkiPageKind.CaDatabase) { RequestId = 999, View = CaView.Issued });
        Assert.Null(s.Page.SelectedRow);
        Assert.Null(s.Page.Revocation);
        Assert.Equal("Wskazanego żądania nie ma w tym widoku bazy urzędu.", s.Page.Status.Current.Message);
    }

    [Fact]
    public async Task SprawdzWBazie_WithoutARequestId_ListsTheRequestersRequestsSinceTheRun_InEveryDisposition()
    {
        using var s = await CreateAsync();
        var run = PkiSamples.Now.AddMinutes(-3);
        var before = s.H.IssuingCa.AddPending(Csr.Value, KeyFileSamples.Jan.RequesterName, s.TemplateOid, run - CertificatesCaDatabasePageViewModel.ClockMargin - TimeSpan.FromMinutes(1));
        var within = s.H.IssuingCa.AddPending(Csr.Value, KeyFileSamples.Jan.RequesterName, s.TemplateOid, run - TimeSpan.FromMinutes(4));

        await s.OpenAsync(new PkiPageRequest(PkiPageKind.CaDatabase)
        {
            CaDn = KeyFileSamples.IssuingCa.EnrollmentServiceDn,
            RequesterName = KeyFileSamples.Jan.RequesterName,
            SubmittedFrom = run,
        });

        Assert.Null(s.Page.SelectedView!.View);
        Assert.Equal(KeyFileSamples.Jan.RequesterName, s.Page.RequesterFilter);
        Assert.Equal(new[] { s.Pending.RequestId, within.RequestId }.Order(), s.Page.Rows.Select(r => r.RequestId).Order());
        Assert.DoesNotContain(s.Page.Rows, r => r.RequestId == before.RequestId);
    }

    [Fact]
    public async Task SprawdzWBazie_WithARequestId_SelectsThatRequest_WhateverTheRequesterText()
    {
        using var s = await CreateAsync();

        await s.OpenAsync(new PkiPageRequest(PkiPageKind.CaDatabase)
        {
            RequestId = s.Pending.RequestId,
            RequesterName = "CONTOSO\\Jan.DeLaCruz.stary",
        });

        Assert.Null(s.Page.SelectedView!.View);
        Assert.Empty(s.Page.RequesterFilter);
        Assert.Equal(s.Pending.RequestId, Assert.Single(s.Page.Rows).RequestId);
        Assert.Equal(s.Pending.RequestId, s.Page.SelectedRow!.RequestId);
    }

    [Fact]
    public async Task TheHistoryOfARow_ListsEveryRequestOfItsRequester_AndTheAccountOpens()
    {
        using var s = await CreateAsync();
        var older = s.H.IssuingCa.AddPending(Csr.Value, KeyFileSamples.Lucja.RequesterName, s.TemplateOid, PkiSamples.Now.AddDays(-50));
        await s.OpenAsync();
        await SelectAsync(s.Page, s.Issued, CaView.Issued);

        await s.Page.OpenAccountCommand.ExecuteAsync(null);
        Assert.Equal(s.H.Sample.Lucja, Assert.Single(s.H.B2.Dialogs.PropertiesShown), StringComparer.OrdinalIgnoreCase);

        var located = new List<string>();
        s.H.Locator.Requested += (_, dn) => located.Add(dn);
        s.Page.ShowInTreeCommand.Execute(null);
        Assert.Equal(s.H.Sample.Lucja, Assert.Single(located), StringComparer.OrdinalIgnoreCase);

        await s.Page.ShowHistoryCommand.ExecuteAsync(null);

        Assert.Null(s.Page.SelectedView!.View);
        Assert.Equal(KeyFileSamples.Lucja.RequesterName, s.Page.RequesterFilter);
        Assert.Equal(new[] { older.RequestId, s.Issued.RequestId }.Order(), s.Page.Rows.Select(r => r.RequestId).Order());
    }

    [Fact]
    public async Task TheCertificateOfARow_IsReadWhenAsked_AndShownByField()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        await SelectAsync(s.Page, s.Issued, CaView.Issued);
        Assert.Empty(s.Page.CertificateDetails);

        await s.Page.ShowCertificateCommand.ExecuteAsync(null);

        Assert.Contains(s.Page.CertificateDetails, d => d.Value == s.Serial);
        Assert.Contains(s.Page.CertificateDetails, d => d.Value.Length == 64);
        s.Page.SelectedRow = null;
        Assert.Empty(s.Page.CertificateDetails);
    }

    [Fact]
    public async Task TheLanguageSwitch_RebuildsTheTexts()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        var row = await SelectAsync(s.Page, s.Issued, CaView.Issued);
        s.Page.RevokeCommand.Execute(null);
        Assert.Equal("Wystawiony", row.DispositionText);
        var view = s.Page.SelectedView!.View;

        s.H.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await B2Harness.WaitUntilAsync(() => row.DispositionText == "Issued");

        Assert.Equal("In the CA database", s.Page.Title);
        Assert.Equal(view, s.Page.SelectedView!.View);
        Assert.Equal("All templates", s.Page.Templates[0].Text);
        Assert.StartsWith("Your roles: ", s.Page.RolesText, StringComparison.Ordinal);
        Assert.Equal("Key compromise", s.Page.Revocation!.Reasons.Single(r => r.Reason == CaRevocationReason.KeyCompromise).Text);
        Assert.Contains("Requests: 1", s.Page.Status.Current.Message, StringComparison.Ordinal);
        Assert.StartsWith("Select a pending", s.Page.ApproveDisabledReason!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AfterADisconnect_ThePageIsEmpty_AndSaysNotConnected()
    {
        using var s = await CreateAsync();
        await s.OpenAsync();
        Assert.NotEmpty(s.Page.Rows);

        await s.H.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => s.Page.Rows.Count == 0 && !s.Page.IsLoading);

        Assert.Empty(s.Page.Authorities);
        Assert.Null(s.Page.SelectedAuthority);
        Assert.Empty(s.Page.RolesText);
        Assert.Equal(PageStatusKind.Error, s.Page.Status.Current.Kind);
        Assert.False(s.Page.ApplyFiltersCommand.CanExecute(null));
        Assert.False(s.Page.PublishCrlCommand.CanExecute(null));
    }
}
