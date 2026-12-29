using System.Globalization;
using AdMng.Core.Ldap;
using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// <i>W katalogu</i> (docs/dev/p-certificate-services.md 3.6): the rows of the accounts' certificates streamed from the session DC, problems
/// first with totals per state, the filters, the scope, the certificate a <i>Kontrole</i> row names, the row commands, and a clean page
/// after the session changed.
/// </summary>
public sealed class CertificatesDirectoryPageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(CertificatesHarness Harness, CertificateInventorySample Sample, CertificatesDirectoryPageViewModel Page, List<PkiPageRequest> Navigated)> CreateAsync()
    {
        var h = await CertificatesHarness.CreateAsync();
        var sample = h.Pki.Builder.AddCertificateInventorySample(h.Pki.Company, h.Pki.Sample);
        var navigated = new List<PkiPageRequest>();
        var page = new CertificatesDirectoryPageViewModel(h.WindowServices(), navigated.Add);
        return (h, sample, page, navigated);
    }

    [Fact]
    public async Task ItReadsTheDomainWhenFirstShown_OneRowPerCertificate_ProblemsFirst()
    {
        var (h, sample, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;

        await page.ActivateAsync(null);

        Assert.True(page.HasLoaded);
        Assert.Null(page.Error);
        Assert.NotEmpty(page.AllRows);
        Assert.Equal(page.AllRows, page.Rows);
        Assert.Contains(page.Rows, r => r.State == CertificateState.Revoked && r.RevocationText.StartsWith("Odwołany", StringComparison.Ordinal));
        Assert.Contains(page.Rows, r => r.State == CertificateState.Expiring && r.DaysText.StartsWith("pozostało dni", StringComparison.Ordinal));
        Assert.Contains(page.Rows, r => r.AccountDn == sample.Disabled && r.AccountDisabled && r.IsProblem && r.AccountStateText.Length > 0);

        // The problems come first: a revoked or an expired one is never below a valid one.
        var ranks = page.Rows.Select(r => r.State).ToList();
        Assert.True(ranks.IndexOf(CertificateState.Revoked) < ranks.IndexOf(CertificateState.Valid));
        Assert.True(ranks.IndexOf(CertificateState.Expiring) < ranks.IndexOf(CertificateState.Valid));

        Assert.Equal(page.AllRows.Count, page.Totals.Sum(t => t.Count));
        Assert.Contains("Certyfikaty:", page.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Cała domena contoso.test", page.ScopeText);
        Assert.Equal("„Wygasa” oznacza: w ciągu 30 dni (ustawienie).", page.ThresholdText);
    }

    [Fact]
    public async Task TheFilters_NarrowTheList_AndTheShownCountSaysSo()
    {
        var (h, _, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var all = page.AllRows.Count;
        var revoked = page.Totals.Single(t => t.State == CertificateState.Revoked);
        Assert.False(page.IsFiltered);
        Assert.Empty(page.ShownText);

        page.ShowStateCommand.Execute(CertificateState.Revoked);
        Assert.Equal(revoked.Count, page.Rows.Count);
        Assert.All(page.Rows, r => Assert.Equal(CertificateState.Revoked, r.State));
        Assert.True(page.IsFiltered);
        Assert.Equal($"pokazano {revoked.Count} z {all}", page.ShownText);
        Assert.True(page.Totals.Single(t => t.State == CertificateState.Revoked).IsSelected);

        // The same total again: every state.
        page.ShowStateCommand.Execute(CertificateState.Revoked);
        Assert.Equal(all, page.Rows.Count);

        page.OnlyProblems = true;
        Assert.All(page.Rows, r => Assert.True(r.IsProblem));
        Assert.True(page.Rows.Count < all);

        var account = page.Rows[0].Account;
        page.OnlyProblems = false;
        page.FilterText = account;
        Assert.All(page.Rows, r => Assert.Equal(account, r.Account));

        page.FilterText = "nie ma takiego";
        Assert.Empty(page.Rows);
        Assert.Equal($"pokazano 0 z {all}", page.ShownText);

        page.ClearFilterCommand.Execute(null);
        Assert.Equal(all, page.Rows.Count);
        Assert.Empty(page.ShownText);
    }

    [Fact]
    public async Task ASelectedRow_OffersItsAccount_ItsHistoryAndAReissue()
    {
        var (h, sample, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        Assert.False(page.OpenAccountCommand.CanExecute(null));
        Assert.False(page.ReissueCommand.CanExecute(null));

        page.SelectedRow = page.Rows.First(r => r.AccountDn == sample.Valid);
        Assert.True(page.OpenAccountCommand.CanExecute(null));

        await page.OpenAccountCommand.ExecuteAsync(null);
        Assert.Equal(sample.Valid, Assert.Single(h.B2.Dialogs.PropertiesShown));

        page.ReissueCommand.Execute(null);
        var issue = Assert.Single(navigated);
        Assert.Equal(PkiPageKind.Issue, issue.Kind);
        Assert.Equal([sample.Valid], issue.People);

        navigated.Clear();
        await page.ShowHistoryCommand.ExecuteAsync(null);
        var history = Assert.Single(navigated);
        Assert.Equal(PkiPageKind.CaDatabase, history.Kind);
        Assert.StartsWith(@"CONTOSO\", history.RequesterName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheScopeIsAContainer_OrTheDomain()
    {
        var (h, sample, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var domainRows = page.AllRows.Count;
        Assert.False(page.WholeDomainCommand.CanExecute(null));

        h.B2.Dialogs.PickedContainers.Enqueue(sample.Ou);
        await page.ChooseScopeCommand.ExecuteAsync(null);

        Assert.Equal(sample.Ou, page.BaseDn);
        Assert.Equal("Kontener: " + sample.Ou, page.ScopeText);
        Assert.True(page.AllRows.Count < domainRows);
        Assert.All(page.AllRows, r => Assert.True(DistinguishedName.Parse(r.AccountDn).IsDescendantOf(DistinguishedName.Parse(sample.Ou))));

        // The inventory keeps which container the rows were read from.
        Assert.Equal(sample.Ou, h.Inventory.DirectoryBaseDn);

        await page.WholeDomainCommand.ExecuteAsync(null);
        Assert.Null(page.BaseDn);
        Assert.Null(h.Inventory.DirectoryBaseDn);
        Assert.Equal(domainRows, page.AllRows.Count);

        // Choosing the domain root is choosing the whole domain.
        h.B2.Dialogs.PickedContainers.Enqueue(h.B2.Session.Info.DefaultNamingContext);
        await page.ChooseScopeCommand.ExecuteAsync(null);
        Assert.Null(page.BaseDn);

        // A cancelled picker changes nothing.
        await page.ChooseScopeCommand.ExecuteAsync(null);
        Assert.Equal(domainRows, page.AllRows.Count);
    }

    [Fact]
    public async Task ARowOfTheChecks_SelectsItsCertificate_AlsoThroughAFilter()
    {
        var (h, _, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var revoked = page.Rows.First(r => r.State == CertificateState.Revoked);
        var valid = page.Rows.First(r => r.State == CertificateState.Valid);
        page.SelectedRow = valid;
        page.ShowStateCommand.Execute(CertificateState.Valid);

        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.InDirectory) { SerialNumber = "00" + revoked.SerialNumber.ToLowerInvariant() });

        Assert.Same(revoked, page.SelectedRow);
        Assert.False(page.IsFiltered);
    }

    [Fact]
    public async Task ARequestBeforeTheRead_SelectsItsRowWhenTheReadEnds()
    {
        var (h, _, first, _) = await CreateAsync();
        using var __ = h;
        await first.ActivateAsync(null);
        var serial = first.Rows.First(r => r.State == CertificateState.Revoked).SerialNumber;
        first.Dispose();

        using var page = new CertificatesDirectoryPageViewModel(h.WindowServices());
        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.InDirectory) { SerialNumber = serial });

        Assert.Equal(serial, page.SelectedRow?.SerialNumber);
    }

    [Fact]
    public async Task TheExpiryThreshold_IsTheSettings_AndAChangeReadsTheStatesAgain()
    {
        var (h, _, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var expiring = page.AllRows.Count(r => r.State == CertificateState.Expiring);
        Assert.Contains(page.AllRows, r => r.State == CertificateState.Valid);

        await h.B2.Settings.UpdateAsync(s => s.Pki.CertificateExpiryWarningDays = 3650, Ct);
        await B2Harness.WaitUntilAsync(() => page.ThresholdText.Contains("3650", StringComparison.Ordinal) && !page.IsLoading);

        Assert.True(page.AllRows.Count(r => r.State == CertificateState.Expiring) > expiring);
        Assert.DoesNotContain(page.AllRows, r => r.State == CertificateState.Valid);
    }

    [Fact]
    public async Task ASettingThatDoesNotChangeTheThreshold_ReadsNothingAgain()
    {
        var (h, _, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var rows = page.AllRows.ToList();

        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFilePassphraseLength = 24, Ct);

        Assert.Equal(rows, page.AllRows);
        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task F5_ReadsTheCrlListsAgain_AndTheRowsKeepTheirPlace()
    {
        var (h, _, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var index = await h.Inventory.GetRevocationIndexAsync(false, Ct);
        var count = page.AllRows.Count;

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.NotSame(index, await h.Inventory.GetRevocationIndexAsync(false, Ct));
        Assert.Equal(count, page.AllRows.Count);
    }

    [Fact]
    public async Task ADisconnect_ClearsTheRows_AndAReconnectReadsTheNewSession()
    {
        var (h, _, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        page.SelectedRow = page.Rows[0];

        await h.B2.Sessions.DisconnectAsync();
        await B2Harness.WaitUntilAsync(() => !page.HasSession && page.AllRows.Count == 0);

        Assert.Empty(page.Rows);
        Assert.Empty(page.Totals);
        Assert.Null(page.SelectedRow);
        Assert.False(page.HasLoaded);
        Assert.False(page.OpenAccountCommand.CanExecute(null));
    }

    [Fact]
    public async Task ALanguageSwitch_BuildsTheTextsAgain()
    {
        var (h, _, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var row = page.Rows.First(r => r.State == CertificateState.Revoked);
        Assert.Equal("Odwołany", row.StateText);
        page.ShowStateCommand.Execute(CertificateState.Revoked);
        // As a combo box does: while its list is replaced it writes null back into the choice.
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(page.StateOptions))
            {
                page.SelectedState = null!;
            }
        };

        h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal(CertificateState.Revoked, page.SelectedState.Value);
        Assert.All(page.Rows, r => Assert.Equal(CertificateState.Revoked, r.State));
        Assert.Equal("Revoked", row.StateText);
        Assert.Equal("The whole domain contoso.test", page.ScopeText);
        Assert.StartsWith("“Expiring” means within 30 days", page.ThresholdText, StringComparison.Ordinal);
        Assert.Contains(page.StateOptions, o => o.Text == "Expiring");
        Assert.All(page.Totals, t => Assert.DoesNotContain("Odwołany", t.Text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ToStringOfARow_SaysTheStateOnly()
    {
        var (h, _, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await page.ActivateAsync(null);
        var row = page.Rows.First(r => r.State == CertificateState.Revoked);

        Assert.Equal("DirectoryCertificateRowViewModel(Revoked)", row.ToString());
        Assert.Equal("CertificateStateTotal(Revoked, " + page.Totals.Single(t => t.State == CertificateState.Revoked).Count + ")",
            page.Totals.Single(t => t.State == CertificateState.Revoked).ToString());
        Assert.Equal("CertificatesDirectoryPageViewModel(InDirectory, loaded True)", page.ToString());
    }
}
