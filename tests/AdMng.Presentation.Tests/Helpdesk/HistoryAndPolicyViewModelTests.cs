using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Presentation.Helpdesk;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Helpdesk;

/// <summary>The History page, the password policy page and the password policies window (p5-helpdesk.md 4).</summary>
public class HistoryAndPolicyViewModelTests
{
    private static readonly Guid Invocation = new("11111111-2222-3333-4444-555555555555");
    private static readonly DateTimeOffset Changed = new(2026, 9, 3, 7, 34, 1, TimeSpan.Zero);

    private static async Task<HelpdeskHarness> CreateDirectoryAsync(string culture = "en-US")
    {
        var harness = await HelpdeskHarness.CreateAsync(culture);
        harness.B2.Builder.AddWatchdogInfrastructure();
        return harness;
    }

    [Fact]
    public async Task History_ShowsAttributesAndRemovedMembers_WithTheDc()
    {
        var harness = await CreateDirectoryAsync();
        var company = harness.B2.Company;
        var dsa = harness.B2.Builder.AddDomainController("dc02.contoso.test", Invocation);
        harness.Session.SetValues(
            company.GroupIt,
            LinkValueReplicationMetadata.AttributeName,
            FakeDirectoryBuilder.LinkValueMetadataXml("member", company.JanKowalski, 1, Changed, dsa, Invocation),
            FakeDirectoryBuilder.LinkValueMetadataXml("member", company.LukaszWisniewski, 2, Changed.AddDays(1), dsa, deleted: Changed.AddDays(1)));
        harness.Session.SetValues(company.GroupIt, Attr.Description, "Dział IT");
        var page = await harness.LoadAsync(new ObjectHistoryPageViewModel(harness.Context()), company.GroupIt);

        await page.ActivateAsync();

        Assert.Null(page.Error);
        Assert.Null(page.NotAvailableNote);
        Assert.Null(page.TruncatedNote);
        Assert.Contains("no old values and no author", page.Explanation, StringComparison.Ordinal);
        Assert.Equal(2, page.LinkedValues.Count);
        var removed = page.LinkedValues[0];
        Assert.True(removed.IsRemoved);
        Assert.Equal("Removed", removed.StateText);
        Assert.Equal("Łukasz Wiśniewski", removed.ObjectName);
        Assert.NotEmpty(removed.RemovedText);
        Assert.Equal("DC02 (site Default-First-Site-Name)", removed.DomainController);
        var present = page.LinkedValues[1];
        Assert.False(present.IsRemoved);
        Assert.Empty(present.RemovedText);
        var description = Assert.Single(page.Attributes, a => a.Attribute == Attr.Description);
        Assert.Equal("Description", description.Name);
        Assert.StartsWith("DC01", description.DomainController, StringComparison.Ordinal);
        Assert.Equal(page.Attributes.OrderByDescending(a => a.Changed).Select(a => a.Changed), page.Attributes.Select(a => a.Changed));
        Assert.StartsWith("Attributes: ", page.Status.Current.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Wiśniewski", removed.ToString(), StringComparison.Ordinal);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task History_ThatTheDcDoesNotGive_SaysSo()
    {
        var harness = await CreateDirectoryAsync("pl-PL");
        var jan = harness.B2.Company.JanKowalski;
        harness.Session.HideAttributes(jan, AttributeReplicationMetadata.AttributeName);
        var page = await harness.LoadAsync(new ObjectHistoryPageViewModel(harness.Context()), jan);

        await page.ActivateAsync();

        Assert.Empty(page.Attributes);
        Assert.StartsWith("Ten kontroler domeny nie zwraca", page.NotAvailableNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task History_AFailedRead_CanBeRetried()
    {
        var harness = await CreateDirectoryAsync();
        var jan = harness.B2.Company.JanKowalski;
        var page = await harness.LoadAsync(new ObjectHistoryPageViewModel(harness.Context()), jan);
        harness.Session.FailNext(FakeOperationKind.Get, jan, DirectoryErrorKind.ServerUnavailable);

        await page.ActivateAsync();

        Assert.NotNull(page.Error);
        Assert.Empty(page.Attributes);

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Null(page.Error);
        Assert.NotEmpty(page.Attributes);
    }

    [Fact]
    public async Task History_OfMetadataThatCannotBeRead_SaysThat_NotThatThereIsNone()
    {
        var harness = await CreateDirectoryAsync();
        var group = harness.B2.Company.GroupIt;
        harness.Session.HideAttributes(group, AttributeReplicationMetadata.AttributeName);
        harness.Session.SetValues(group, LinkValueReplicationMetadata.AttributeName, "not xml");
        var page = await harness.LoadAsync(new ObjectHistoryPageViewModel(harness.Context()), group);

        await page.ActivateAsync();

        Assert.Null(page.NotAvailableNote);
        Assert.Equal("Values of the metadata that could not be read: 1", page.UnreadableNote);
    }

    [Theory]
    [InlineData("en-US", "Jan Kowalski (deleted object)")]
    [InlineData("pl-PL", "Jan Kowalski (obiekt usunięty)")]
    public async Task History_ADeletedLinkedObject_ShowsTheNameItHad(string culture, string expected)
    {
        var harness = await CreateDirectoryAsync(culture);
        var group = harness.B2.Company.GroupIt;
        var deleted = $"CN=Jan Kowalski\\0ADEL:5a1b0c2d-1111-2222-3333-444455556666,CN=Deleted Objects,{harness.Session.Info.DefaultNamingContext}";
        harness.Session.SetValues(
            group,
            LinkValueReplicationMetadata.AttributeName,
            FakeDirectoryBuilder.LinkValueMetadataXml("member", deleted, 2, Changed, null, deleted: Changed));
        var page = await harness.LoadAsync(new ObjectHistoryPageViewModel(harness.Context()), group);

        await page.ActivateAsync();

        var row = Assert.Single(page.LinkedValues);
        Assert.True(row.IsObjectDeleted);
        Assert.Equal(expected, row.ObjectName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HistoryAndPolicyPages_ReadNothing_AfterTheirSessionChanged(bool ended)
    {
        var harness = await HelpdeskHarness.CreateAsync(onDomainController: true);
        harness.B2.Builder.AddWatchdogInfrastructure();
        var jan = harness.B2.Company.JanKowalski;
        var history = await harness.LoadAsync(new ObjectHistoryPageViewModel(harness.Context()), jan);
        var policy = await harness.LoadAsync(new PasswordPolicyPageViewModel(harness.Context()), jan);
        await history.ActivateAsync();
        await policy.ActivateAsync();

        // With and without the sheet telling its pages: after "Change domain controller" nothing reads either way.
        await harness.ReplaceSessionAsync();
        if (ended)
        {
            history.EndSession();
            policy.EndSession();
            Assert.False(history.RefreshCommand.CanExecute(null));
            Assert.False(policy.RefreshCommand.CanExecute(null));
        }

        harness.Session.ClearOperations();
        await history.RefreshCommand.ExecuteAsync(null);
        await policy.RefreshCommand.ExecuteAsync(null);

        Assert.Empty(harness.Session.Operations);
        Assert.Null(history.Error);
        Assert.Null(policy.Error);
        Assert.NotEmpty(history.Attributes);
    }

    [Fact]
    public async Task AReadThatIsRunningWhenTheSessionEnds_EndsWithoutAnError()
    {
        var harness = await CreateDirectoryAsync();
        var jan = harness.B2.Company.JanKowalski;
        var page = await harness.LoadAsync(new ObjectHistoryPageViewModel(harness.Context()), jan);
        var gate = new TaskCompletionSource();
        harness.Session.BeforeOperationAsync = _ => gate.Task;
        var read = page.ActivateAsync();

        page.EndSession();
        gate.SetException(new ObjectDisposedException("session"));
        await read;

        Assert.Null(page.Error);
        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task PolicyPage_ShowsTheDomainPolicy()
    {
        var harness = await CreateDirectoryAsync();
        var page = await harness.LoadAsync(new PasswordPolicyPageViewModel(harness.Context()), harness.B2.Company.JanKowalski);

        await page.ActivateAsync();

        Assert.Equal("Domain policy", page.SourceText);
        var settings = page.Settings.ToDictionary(s => s.Label, s => s.Value);
        Assert.Equal("7 characters", settings["Minimum password length"]);
        Assert.Equal("24 passwords", settings["Passwords remembered"]);
        Assert.Equal("Enabled", settings["Complexity requirements"]);
        Assert.Equal("Disabled", settings["Reversible encryption"]);
        Assert.Equal("1 day", settings["Minimum password age"]);
        Assert.Equal("42 days", settings["Maximum password age"]);
        Assert.Equal("5 invalid attempts", settings["Account lockout threshold"]);
        Assert.Equal("30 minutes", settings["Lockout duration"]);
    }

    [Fact]
    public async Task PolicyPage_ShowsAFineGrainedPolicy_InPolishPlurals()
    {
        var harness = await CreateDirectoryAsync("pl-PL");
        var jan = harness.B2.Company.JanKowalski;
        var pso = harness.B2.Builder.AddPasswordSettings("Administratorzy", 10, TimeSpan.FromHours(2), [jan]);
        harness.Session.SetResultantPso(jan, pso);
        var page = await harness.LoadAsync(new PasswordPolicyPageViewModel(harness.Context()), jan);

        await page.ActivateAsync();

        Assert.Equal("Szczegółowe zasady haseł „Administratorzy” (pierwszeństwo 10)", page.SourceText);
        var values = page.Settings.Select(s => s.Value).ToList();
        Assert.Contains("14 znaków", values);
        Assert.Contains("24 hasła", values);
        Assert.Contains("3 nieudane próby", values);
        Assert.Contains("2 godziny", values);
    }

    [Fact]
    public async Task PolicyPage_AnUnreadablePso_IsUnknown_AndNoDomainSettingsAreShown()
    {
        var harness = await CreateDirectoryAsync();
        var jan = harness.B2.Company.JanKowalski;
        var pso = harness.B2.Builder.AddPasswordSettings("Administratorzy", 10, TimeSpan.FromHours(1), [jan]);
        harness.Session.SetResultantPso(jan, pso);
        harness.Session.FailNext(FakeOperationKind.Get, pso, DirectoryErrorKind.AccessDenied);
        var page = await harness.LoadAsync(new PasswordPolicyPageViewModel(harness.Context()), jan);

        await page.ActivateAsync();

        Assert.Contains("Administratorzy", page.SourceText, StringComparison.Ordinal);
        Assert.Contains("cannot read it", page.SourceText, StringComparison.Ordinal);
        Assert.Empty(page.Settings);
    }

    [Fact]
    public async Task PoliciesWindow_ListsTheDomainAndFineGrainedPolicies()
    {
        var harness = await CreateDirectoryAsync();
        var company = harness.B2.Company;
        harness.B2.Builder.AddPasswordSettings("Zarząd", 5, TimeSpan.FromMinutes(15), [company.PawelLewandowski, company.JanKowalski]);
        harness.B2.Builder.AddPasswordSettings("Archiwum", 10, TimeSpan.FromMinutes(15));
        using var window = new PasswordPoliciesViewModel(harness.B2.Services);

        await window.InitializeAsync();

        Assert.Equal("Password policies – contoso.test", window.WindowTitle);
        Assert.Equal(9, window.DomainSettings.Count);
        Assert.Null(window.DomainNote);
        Assert.Equal(["Zarząd", "Archiwum"], window.Policies.Select(p => p.Name));
        Assert.Equal("5", window.Policies[0].PrecedenceText);
        Assert.Equal(["Jan Kowalski", "Paweł Lewandowski"], window.Policies[0].AppliesTo.Select(s => s.Name));
        Assert.Same(window.Policies[0], window.SelectedPolicy);
        Assert.Null(window.PoliciesNote);
        Assert.Equal("Fine-grained policies: 2", window.Status.Current.Message);
        Assert.DoesNotContain("Zarząd", window.Policies[0].ToString(), StringComparison.Ordinal);

        window.SelectedPolicy = window.Policies[1];
        await window.RefreshCommand.ExecuteAsync(null);

        Assert.Equal("Archiwum", window.SelectedPolicy!.Name);
    }

    [Fact]
    public async Task PoliciesWindow_WhenTheContainerCannotBeRead_SaysSo()
    {
        var harness = await CreateDirectoryAsync();
        harness.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);
        using var window = new PasswordPoliciesViewModel(harness.B2.Services);

        await window.InitializeAsync();

        Assert.Empty(window.Policies);
        Assert.StartsWith("There are no fine-grained policies", window.PoliciesNote, StringComparison.Ordinal);
        Assert.NotEmpty(window.DomainSettings);
    }

    [Fact]
    public async Task PoliciesWindow_AfterTheSessionEnded_CannotRefresh()
    {
        var harness = await CreateDirectoryAsync();
        using var window = new PasswordPoliciesViewModel(harness.B2.Services);
        await window.InitializeAsync();

        await harness.B2.Sessions.DisconnectAsync();

        Assert.False(window.RefreshCommand.CanExecute(null));
    }
}
