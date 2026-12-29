using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// <i>Start</i> of the <i>Certyfikaty</i> window (docs/dev/p-certificate-services.md 3.4): the enterprise CAs with health and roles,
/// the pending requests, what expires (not read yet for what no page has read), the checks' summary, the agent certificate and the
/// links to the other pages.
/// </summary>
public sealed class CertificatesStartPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void AddPending(CertificatesHarness h) =>
        h.IssuingCa.AddPending([0x30, 0x03, 0x02, 0x01, 0x01], @"CONTOSO\lucja.zolc", IssuanceSamples.Template.Oid, PkiSamples.Now.AddDays(-2));

    private static async Task<(CertificatesHarness Harness, CertificatesStartPageViewModel Page, List<PkiPageRequest> Navigated)> CreateAsync()
    {
        var h = await CertificatesHarness.CreateAsync();
        AddPending(h);
        var navigated = new List<PkiPageRequest>();
        return (h, new CertificatesStartPageViewModel(h.WindowServices(), navigated.Add), navigated);
    }

    [Fact]
    public async Task ItShowsTheCasWithTheirRolesAndPendingRequests_AndWhatWasNotRead()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;

        await page.ActivateAsync(null);

        Assert.True(page.HasLoaded);
        Assert.Null(page.Error);
        Assert.False(page.HasNoAuthorities);
        var authority = Assert.Single(page.Authorities, a => a.Name.Contains("Wystawiający", StringComparison.Ordinal));
        Assert.Equal(PkiSamples.IssuingCaHost, authority.Host);
        Assert.StartsWith("Twoje role: ", authority.RolesText, StringComparison.Ordinal);
        Assert.Equal(1, authority.PendingCount);
        Assert.True(authority.HasPending);
        Assert.Equal("Oczekujące żądania: 1", authority.PendingText);

        Assert.Equal("Wygasające w ciągu 30 dni", page.ExpiringHeading);
        Assert.Equal("W katalogu: jeszcze nie odczytano", page.ExpiringDirectoryText);
        Assert.Equal("W folderze: jeszcze nie odczytano", page.ExpiringFolderText);
        Assert.StartsWith("W bazie urzędu: ", page.ExpiringCaText, StringComparison.Ordinal);
        Assert.DoesNotContain("jeszcze nie", page.ExpiringCaText, StringComparison.Ordinal);
        Assert.StartsWith("Błędy: ", page.ChecksText, StringComparison.Ordinal);
        Assert.Contains("Urzędy certyfikacji: " + page.Authorities.Count, page.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheAgentCertificate_IsListedWithItsExpiry_AndTheOneTheWizardChoosesMarked()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;

        await page.ActivateAsync(null);

        // The certificate's e-mail is not the window account's and nothing is remembered: the wizard would ask.
        var agent = Assert.Single(page.Agents);
        Assert.Contains("ważny do", agent.Text, StringComparison.Ordinal);
        Assert.False(agent.IsChosen);
        Assert.Empty(agent.ChosenText);
        Assert.Empty(page.AgentNote);

        // The wizard remembered it: the page reads again when it is shown next and marks it.
        await h.B2.Settings.UpdateAsync(s => s.Pki.EnrollmentAgentThumbprint = KeyFileSamples.AgentCandidate.Agent.Thumbprint, Ct);
        await page.ActivateAsync(null);

        agent = Assert.Single(page.Agents);
        Assert.True(agent.IsChosen);
        Assert.Equal("wybierany automatycznie", agent.ChosenText);
        Assert.Equal("StartAgentRow(chosen True, expiring " + agent.IsExpiring + ")", agent.ToString());
    }

    [Fact]
    public async Task WithoutAnAgentCertificate_ThePageSaysSo()
    {
        using var h = await CertificatesHarness.CreateAsync(withAgents: false);
        using var page = new CertificatesStartPageViewModel(h.WindowServices());

        await page.ActivateAsync(null);

        Assert.Empty(page.Agents);
        Assert.Equal("W Twoich magazynach certyfikatów nie ma certyfikatu agenta rejestracji.", page.AgentNote);
    }

    [Fact]
    public async Task ACaThatCannotBeReachedFromTheWindow_SaysWhy_AndIsAskedNothing()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.Ca.Availability = new CaClientAvailability(CaClientState.NeedsWindowsAccount) { AccountName = @"CONTOSO\adm.jan" };

        await page.ActivateAsync(null);

        Assert.All(page.Authorities, a => Assert.Contains(@"CONTOSO\adm.jan", a.RolesText, StringComparison.Ordinal));
        Assert.All(page.Authorities, a => Assert.Null(a.PendingCount));
        Assert.Empty(h.Ca.Calls);
        Assert.Equal("W bazie urzędu: jeszcze nie odczytano", page.ExpiringCaText);
    }

    [Fact]
    public async Task ACaThatRefusesTheCaller_SaysSoInItsRow_AndTheRestOfThePageIsThere()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var cas = (await h.Snapshot.GetAsync(false, null, Ct)).EnterpriseCas.Select(CaTarget.Of).OfType<CaTarget>().ToList();
        foreach (var ca in cas)
        {
            h.Ca.ConnectFailures[ca] = CaErrorKind.AccessDenied;
        }

        await page.ActivateAsync(null);

        var authority = Assert.Single(page.Authorities, a => a.Name.Contains("Wystawiający", StringComparison.Ordinal));
        Assert.StartsWith("Nie udało się odczytać Twoich ról: ", authority.RolesText, StringComparison.Ordinal);
        Assert.Null(authority.PendingCount);
        Assert.Equal("W bazie urzędu: jeszcze nie odczytano", page.ExpiringCaText);
        Assert.Single(page.Agents);
        Assert.Null(page.Error);
    }

    [Fact]
    public async Task WhatOtherPagesRead_IsCountedWhenStartIsShownAgain()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.Pki.Builder.AddCertificateInventorySample(h.Pki.Company, h.Pki.Sample);
        await page.ActivateAsync(null);
        Assert.Equal("W katalogu: jeszcze nie odczytano", page.ExpiringDirectoryText);

        await foreach (var _ in h.Inventory.ReadDirectoryAsync(null, Ct))
        {
        }

        await page.ActivateAsync(null);

        Assert.DoesNotContain("jeszcze nie", page.ExpiringDirectoryText, StringComparison.Ordinal);
        Assert.StartsWith("W katalogu: ", page.ExpiringDirectoryText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AContainerRead_IsNotTheDomainsCount()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var sample = h.Pki.Builder.AddCertificateInventorySample(h.Pki.Company, h.Pki.Sample);
        await foreach (var _ in h.Inventory.ReadDirectoryAsync(sample.Ou, Ct))
        {
        }

        await page.ActivateAsync(null);

        Assert.Equal("W katalogu: jeszcze nie odczytano", page.ExpiringDirectoryText);
    }

    [Fact]
    public async Task TheLinks_ShowTheOtherPages()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var authority = page.Authorities.First(a => a.HasPending);

        page.IssueCommand.Execute(null);
        page.RequestCertificateCommand.Execute(null);
        page.SigFromPfxCommand.Execute(null);
        page.OpenChecksCommand.Execute(null);
        page.OpenDirectoryCommand.Execute(null);
        page.OpenFolderCommand.Execute(null);
        page.OpenCaDatabaseCommand.Execute(null);
        page.OpenAuthorityCommand.Execute(authority);
        page.OpenPendingCommand.Execute(authority);
        page.OpenAuthorityCommand.Execute(null);
        page.OpenPendingCommand.Execute(null);

        Assert.Equal(
            [
                PkiPageKind.Issue, PkiPageKind.Request, PkiPageKind.SigFromPfx, PkiPageKind.Checks, PkiPageKind.InDirectory, PkiPageKind.InFolder, PkiPageKind.CaDatabase,
                PkiPageKind.Overview, PkiPageKind.CaDatabase,
            ],
            navigated.Select(r => r.Kind));
        Assert.Equal(CaView.Issued, navigated[6].View);
        Assert.Equal(authority.CaDn, navigated[7].CaDn);
        Assert.Equal(authority.CaDn, navigated[8].CaDn);
        Assert.Equal(CaView.Pending, navigated[8].View);
    }

    [Fact]
    public async Task F5_AsksTheCaForItsRolesAgain()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var roles = h.Ca.Calls.Count(c => c.Operation == "Roles");
        Assert.True(roles > 0);

        await page.ActivateAsync(null);
        await page.LoadAsync();
        Assert.Equal(roles, h.Ca.Calls.Count(c => c.Operation == "Roles"));

        await page.RefreshCommand.ExecuteAsync(null);
        Assert.True(h.Ca.Calls.Count(c => c.Operation == "Roles") > roles);
    }

    [Fact]
    public async Task TheExpiryThreshold_ChangesTheHeadingAndReadsAgain()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var views = h.Ca.Calls.Count(c => c.Operation == "View");

        await h.B2.Settings.UpdateAsync(s => s.Pki.CertificateExpiryWarningDays = 3650, Ct);
        await B2Harness.WaitUntilAsync(() => !page.IsLoading && h.Ca.Calls.Count(c => c.Operation == "View") > views);

        Assert.Equal("Wygasające w ciągu 3650 dni", page.ExpiringHeading);
        Assert.True(page.Agents[0].IsExpiring);
    }

    [Fact]
    public async Task ADisconnect_ClearsThePage_AndAReconnectDoesNotShowTheOldData()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);

        await h.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => !page.HasSession && page.Authorities.Count == 0);

        Assert.False(page.HasLoaded);
        Assert.False(page.HasNoAuthorities);
        Assert.Empty(page.Agents);
        Assert.Empty(page.ChecksText);
        Assert.Empty(page.ExpiringCaText);
    }

    [Fact]
    public async Task ALanguageSwitch_BuildsTheTextsAgain()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await h.B2.Settings.UpdateAsync(s => s.Pki.EnrollmentAgentThumbprint = KeyFileSamples.AgentCandidate.Agent.Thumbprint, Ct);
        await page.ActivateAsync(null);

        h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.StartsWith("Expiring within ", page.ExpiringHeading, StringComparison.Ordinal);
        Assert.StartsWith("In the directory: ", page.ExpiringDirectoryText, StringComparison.Ordinal);
        Assert.All(page.Authorities, a => Assert.DoesNotContain("Twoje", a.RolesText, StringComparison.Ordinal));
        Assert.Equal("chosen automatically", page.Agents[0].ChosenText);
        Assert.StartsWith("Certification authorities: ", page.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ToStringOfARow_SaysTheHealthOnly()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);

        var row = page.Authorities.First(a => a.HasPending);

        Assert.Equal($"StartAuthorityRow({row.Health}, pending 1)", row.ToString());
    }
}
