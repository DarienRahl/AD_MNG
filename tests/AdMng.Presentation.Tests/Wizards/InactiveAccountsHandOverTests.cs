using System.Globalization;
using System.Text.Json;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Wizards;
using AdMng.Testing;
using static AdMng.Presentation.Tests.Wizards.InactiveAccountsTestBed;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The inactive accounts wizard opened with accounts from the account review (docs/dev/p3-daily-small.md 4): only the handed
/// accounts, read and judged by the wizard's own search and rules, with the number of those that are not listed.
/// </summary>
public class InactiveAccountsHandOverTests
{
    private const string NotListed =
        " – they do not match the search (days without logon, disabled accounts), are never offered, are in the quarantine OU or no longer exist.";

    [Fact]
    public async Task OnlyTheHandedAccountsAreSearched_ByTheWizardsOwnRules_AndTheOthersAreCounted()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var adam = bed.AddUser("Adam", "Nowak");
        bed.AddUser("Ewa", "Zielińska");
        var piotr = bed.AddUser("Piotr", "Wróbel", logonDaysAgo: 5);
        var disabled = bed.AddUser(
            "Aleksandra", "Sójka", values: (Attr.UserAccountControl, (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable)));
        var computer = bed.AddComputer("WAW-STARY01");
        var gone = $"CN=Nikt Taki,{bed.Company.ItOu}";
        using var window = Open(bed, false, adam, piotr, disabled, gone, computer, adam.ToUpperInvariant());

        Assert.True(window.IsHandedOver);
        Assert.True(window.IncludeUsers);
        Assert.False(window.IncludeComputers);
        Assert.False(window.IncludeDisabled);
        Assert.False(window.HasContainer);
        Assert.Equal("Accounts from the account review: 5.", window.HandedOverText);

        // Nothing is read until Find.
        await window.InitializeAsync();
        Assert.DoesNotContain(bed.Session.Operations, o => o.Search?.Filter.Contains("distinguishedName", StringComparison.Ordinal) == true);
        Assert.Empty(window.Rows);

        await FindAsync(window);

        Assert.Equal(["Adam Nowak"], Names(window));
        Assert.Equal(["Adam Nowak"], Checked(window));
        Assert.Equal($"Accounts from the account review: 5. Not listed: 4{NotListed}", window.HandedOverText);
        Assert.DoesNotContain("Nowak", window.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Nowak", JsonSerializer.Serialize(bed.Harness.Settings.Current), StringComparison.Ordinal);
    }

    [Fact]
    public async Task FromTheDisabledList_DisabledAccountsAreSearchedToo()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var adam = bed.AddUser("Adam", "Nowak");
        var disabled = bed.AddUser(
            "Aleksandra", "Sójka", values: (Attr.UserAccountControl, (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable)));
        using var window = Open(bed, true, adam, disabled);
        await window.InitializeAsync();

        await FindAsync(window);

        Assert.True(window.IncludeDisabled);
        Assert.Equal(["Adam Nowak", "Aleksandra Sójka"], Names(window));
        Assert.Equal("Accounts from the account review: 2.", window.HandedOverText);
    }

    [Fact]
    public async Task AHandedAccountIsNotCheckedJustBecauseItWasHandedOver()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var admin = bed.AddUser("Beata", "Admin");
        bed.Builder.AddMembers(bed.Builder.DomainAdminsDn, admin);
        using var window = Open(bed, false, admin);
        await window.InitializeAsync();

        await FindAsync(window);

        Assert.Equal(["Beata Admin"], Names(window));
        Assert.Empty(Checked(window));
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task SearchAll_ForgetsTheHandOver_AndDropsTheList()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var adam = bed.AddUser("Adam", "Nowak");
        bed.AddUser("Ewa", "Zielińska");
        using var window = Open(bed, false, adam);
        await window.InitializeAsync();
        await FindAsync(window);
        Assert.Equal(["Adam Nowak"], Names(window));
        Assert.True(window.SearchAllCommand.CanExecute(null));

        window.SearchAllCommand.Execute(null);

        Assert.False(window.IsHandedOver);
        Assert.Equal(string.Empty, window.HandedOverText);
        Assert.Empty(window.Rows);
        Assert.False(window.IsComplete);
        Assert.False(window.SearchAllCommand.CanExecute(null));

        await FindAsync(window);
        Assert.Contains("Ewa Zielińska", Names(window));
    }

    [Fact]
    public async Task ChoosingTheQuarantine_CountsTheAccountsInItAsNotListed_AndNextPlansTheRest()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        var adam = bed.AddUser("Adam", "Nowak");
        var quarantined = bed.AddUser("Celina", "Mazur", parentDn: bed.Quarantine);
        using var window = Open(bed, false, adam, quarantined);
        await window.InitializeAsync();
        await FindAsync(window);
        Assert.Equal(["Adam Nowak", "Celina Mazur"], Names(window));

        await bed.ChooseQuarantineAsync(window);

        Assert.Equal(["Adam Nowak"], Names(window));
        Assert.Equal($"Accounts from the account review: 2. Not listed: 1{NotListed}", window.HandedOverText);

        var preview = await NextAsync(window);
        Assert.Equal([adam], preview.Plan.Objects.Select(o => o.DistinguishedName));
        Assert.DoesNotContain(bed.Session.Operations, o => o.Kind == FakeOperationKind.Modify);
    }

    [Fact]
    public async Task Polish_TheNoteOfTheHandOver()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        var adam = bed.AddUser("Adam", "Nowak");
        var piotr = bed.AddUser("Piotr", "Wróbel", logonDaysAgo: 5);
        using var window = Open(bed, false, adam, piotr);
        await window.InitializeAsync();

        await FindAsync(window);

        Assert.StartsWith("Konta z przeglądu kont: 2. Nie ma na liście: 1 – ", window.HandedOverText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenedWithoutAHandOver_NothingIsLimited()
    {
        var bed = await InactiveAccountsTestBed.CreateAsync();
        using var window = bed.Open();

        Assert.False(window.IsHandedOver);
        Assert.Equal(string.Empty, window.HandedOverText);
        Assert.True(window.IncludeComputers);
        Assert.False(window.SearchAllCommand.CanExecute(null));
    }

    private static InactiveAccountsViewModel Open(InactiveAccountsTestBed bed, bool includeDisabled, params string[] accounts) =>
        bed.Factory.CreateInactiveAccounts(new InactiveAccountsStart { AccountDns = accounts, IncludeDisabled = includeDisabled });
}
