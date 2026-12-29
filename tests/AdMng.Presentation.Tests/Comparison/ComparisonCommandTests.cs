using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Presentation.Comparison;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.Presentation.Tests.Comparison;

/// <summary>
/// Where "Compare…" and "Compare OUs…" start (design note docs/dev/p4-compare.md 4): the list's commands and the palette,
/// the Find window, the connection's factory, and the remembered settings of the OU comparison.
/// </summary>
public sealed class ComparisonCommandTests
{
    private static async Task<(B2Harness Harness, ShellViewModel Shell, RecordingComparisonLauncher Launcher)> OpenShellAsync(string? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture is null ? null : CultureInfo.GetCultureInfo(culture));
        var launcher = new RecordingComparisonLauncher();
        var shell = harness.CreateShell(comparison: launcher);
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        return (harness, shell, launcher);
    }

    private static void Select(ShellViewModel shell, params string[] names)
    {
        var document = shell.SelectedDocument!;
        document.SelectedItems = names.Select(n => document.Items.Single(r => r.Name == n)).ToList();
    }

    [Fact]
    public async Task CompareTwo_NeedsExactlyTwoComparableObjects_AndTakesAFromTheOrderOfTheList()
    {
        var (harness, shell, launcher) = await OpenShellAsync();
        using var _ = shell;
        var descriptor = Assert.Single(shell.CommandDescriptors, c => c.Id == "object.compareTwo");
        const string reason = "Select two objects: users, groups, computers or contacts";

        Assert.False(shell.CompareTwoCommand.CanExecute(null));
        Assert.Equal(reason, descriptor.DisabledReason!(null));

        Select(shell, "Jan Kowalski");
        Assert.False(shell.CompareTwoCommand.CanExecute(null));

        // Selected the other way round: the first in the order of the list is A.
        var changes = 0;
        shell.CompareTwoCommand.CanExecuteChanged += (_, _) => changes++;
        Select(shell, "Łukasz Wiśniewski", "Jan Kowalski");
        Assert.True(changes > 0);
        Assert.True(shell.CompareTwoCommand.CanExecute(null));
        Assert.Null(descriptor.DisabledReason!(null));
        await shell.CompareTwoCommand.ExecuteAsync(null);
        var order = shell.SelectedDocument!.Items.Select(r => r.Dn).ToList();
        var pair = Assert.Single(launcher.Pairs);
        Assert.Equal(
            order.Where(dn => dn == harness.Company.JanKowalski || dn == harness.Company.LukaszWisniewski),
            [pair.A, pair.B]);

        // A user and a group may be compared; a container may not.
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.CompanyOu));
        Select(shell, "Grupy", "Komputery");
        Assert.False(shell.CompareTwoCommand.CanExecute(null));
        Assert.Equal(reason, descriptor.DisabledReason!(null));

        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.GroupsOu));
        Select(shell, "GG_IT", "GG_Sprzedaz");
        Assert.True(shell.CompareTwoCommand.CanExecute(null));
    }

    [Fact]
    public async Task CompareOus_TakesAFromTheTreeDn_ThenTheSelectedContainer_ThenTheShownOne()
    {
        var (harness, shell, launcher) = await OpenShellAsync();
        using var _ = shell;
        Assert.True(shell.CompareOusCommand.CanExecute(null));

        // The container shown (a selection of users does not stand for a container).
        Select(shell, "Jan Kowalski");
        await shell.CompareOusCommand.ExecuteAsync(null);

        // The one selected container.
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.EmployeesOu));
        Select(shell, "IT");
        await shell.CompareOusCommand.ExecuteAsync(null);

        // The DN of the tree's context menu wins.
        await shell.CompareOusCommand.ExecuteAsync(harness.Company.SalesOu);

        Assert.Equal([harness.Company.ItOu, harness.Company.ItOu, harness.Company.SalesOu], launcher.OuRequests);
    }

    [Fact]
    public async Task WithoutTheWindows_OrDisconnected_TheCommandsAreOff()
    {
        var harness = await B2Harness.CreateAsync();
        using var without = harness.CreateShell();
        await without.InitializeAsync();
        await without.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        Select(without, "Jan Kowalski", "Łukasz Wiśniewski");
        Assert.False(without.CompareTwoCommand.CanExecute(null));
        Assert.False(without.CompareOusCommand.CanExecute(null));

        using var shell = harness.CreateShell(comparison: new RecordingComparisonLauncher());
        await shell.InitializeAsync();
        await harness.Sessions.DisconnectAsync();
        Assert.False(shell.CompareOusCommand.CanExecute(null));
        Assert.False(shell.CompareTwoCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("en-US", "compare two", "object.compareTwo")]
    [InlineData("pl-PL", "porównaj dwa", "object.compareTwo")]
    [InlineData("en-US", "compare ous", "object.compareOus")]
    [InlineData("pl-PL", "porównaj jednostki", "object.compareOus")]
    public async Task ThePalette_FindsTheCommands(string culture, string query, string id)
    {
        var (harness, shell, _) = await OpenShellAsync(culture);
        using var disposable = shell;
        Select(shell, "Jan Kowalski", "Łukasz Wiśniewski");

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == id);
        var menu = harness.Localizer[shell.CommandPalette.Find(id)!.MenuTitleKey!];
        Assert.EndsWith("…", menu, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFindWindow_ComparesTwoSelectedResults()
    {
        var harness = await B2Harness.CreateAsync();
        var launcher = new RecordingComparisonLauncher();
        using var find = new FindViewModel(harness.Services, harness.Company.EmployeesOu, comparison: launcher);
        Assert.True(find.IsCompareAvailable);
        find.Kind = find.Kinds.Single(k => k.Value == FindKind.Users);
        await find.FindNowCommand.ExecuteAsync(null);
        var users = find.Results.Items.Where(r => r.Kind == ObjectKind.User).Take(3).ToList();
        Assert.Equal(3, users.Count);
        Assert.False(find.CompareCommand.CanExecute(null));
        Assert.Equal("Select two objects: users, groups, computers or contacts", find.CompareDisabledReason);

        find.Results.SelectedItems = new List<ObjectRowViewModel> { users[1], users[0] };
        Assert.True(find.CompareCommand.CanExecute(null));
        Assert.Null(find.CompareDisabledReason);
        await find.CompareCommand.ExecuteAsync(null);
        Assert.Equal([(users[0].Dn, users[1].Dn)], launcher.Pairs);

        find.Results.SelectedItems = users;
        Assert.False(find.CompareCommand.CanExecute(null));

        await harness.Sessions.DisconnectAsync();
        Assert.False(find.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheConnectionsFactory_HandsTheLauncherToTheFindWindow_AndBuildsThePair()
    {
        var domains = await ComparisonDomains.CreateAsync();
        var (host, a, _) = await domains.OpenAsync(s => s.AddScoped<RecordingComparisonLauncher>()
            .AddScoped<IObjectComparisonLauncher>(sp => sp.GetRequiredService<RecordingComparisonLauncher>()));
        await using var _ = host;
        var factory = a.Get<IDialogViewModelFactory>();

        using var find = factory.CreateFind(null);
        Assert.True(find.IsCompareAvailable);

        using var pair = factory.CreateObjectComparisonPair(domains.Contoso.Company.JanKowalski, domains.Contoso.Company.LukaszWisniewski);
        await pair.InitializeAsync();
        await pair.Pending;
        Assert.True(pair.HasResult);

        // Both sides of a pair read through this window's pinned session, never the other connection's.
        Assert.Equal(pair.SideA.Label, pair.SideB.Label);
        Assert.Contains("contoso.test", pair.SideB.Label, StringComparison.Ordinal);
        Assert.Empty(domains.FabrikamDomain.Session.Operations);
        Assert.Empty(domains.Contoso.Session.Writes);

        using var ous = factory.CreateOuComparison(domains.Contoso.Company.ItOu);
        Assert.True(ous.IsOpenPairAvailable);
    }

    [Fact]
    public void TheOuChoices_ArePersistedByName_UnknownNamesDropped_AnEmptyChoiceKept()
    {
        var settings = new AppSettings();
        Assert.True(settings.Comparison.OuSubtree);
        Assert.Equal(Core.Comparison.OuComparisonAttributes.Defaults, settings.Comparison.OuAttributes);

        settings.Comparison.OuSubtree = false;
        settings.Comparison.OuAttributes = [Attr.Manager.ToUpperInvariant(), "objectSid", "somethingElse", Attr.Manager];
        var read = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(JsonSettingsStore.Serialize(settings), JsonSettingsStore.SerializerOptions)!;
        read.Normalize();
        Assert.False(read.Comparison.OuSubtree);
        Assert.Equal([Attr.Manager], read.Comparison.OuAttributes);

        read.Comparison.OuAttributes = [];
        var again = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(JsonSettingsStore.Serialize(read), JsonSettingsStore.SerializerOptions)!;
        again.Normalize();
        Assert.Empty(again.Comparison.OuAttributes);

        again.Comparison.OuAttributes = null!;
        again.Normalize();
        Assert.Equal(Core.Comparison.OuComparisonAttributes.Defaults, again.Comparison.OuAttributes);
    }
}
