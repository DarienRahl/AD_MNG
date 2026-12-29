using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.CopyUser;

/// <summary>
/// <em>Kopiuj…</em> (docs/dev/p3-copy-user.md): <c>object.copyUser</c>, category Object, no shortcut, enabled for exactly one
/// user or inetOrgPerson; the account the window created is selected afterwards, in its container.
/// </summary>
public sealed class CopyUserCommandTests
{
    [Fact]
    public async Task TheCommand_IsAnObjectCommand_WithNoShortcut_AndAShorterTitleInTheMenus()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();

        var descriptor = shell.CommandPalette.Find("object.copyUser")!;

        Assert.Equal(L.CopyUser.Command, descriptor.TitleKey);
        Assert.Equal(L.CopyUser.MenuCommand, descriptor.MenuTitleKey);
        Assert.Equal(L.CommandCategories.Object, descriptor.CategoryKey);
        Assert.Equal(string.Empty, descriptor.Shortcut);
        Assert.Same(shell.CopyUserCommand, descriptor.Command);
        Assert.Equal("Copy User...", harness.Localizer[descriptor.TitleKey]);
        Assert.Equal("Copy...", harness.Localizer[descriptor.MenuTitleKey!]);
        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("object.resetPassword") + 1, ids.IndexOf("object.copyUser"));
    }

    [Theory]
    [InlineData("pl-PL", "kopiuj użytk")]
    [InlineData("en-US", "copy user")]
    public async Task ThePalette_FindsTheCommand(string culture, string query)
    {
        var harness = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo(culture));
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.JanKowalski);

        // The palette offers only what can run.
        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == "object.copyUser");
    }

    [Fact]
    public async Task TheCommand_IsEnabledForOneUser_Only()
    {
        var harness = await B2Harness.CreateAsync();
        var inetOrgPerson = harness.Builder.AddUser("Piotr", "Wiśniewski", harness.Company.ItOu,
            new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user", "inetOrgPerson" } });
        var computer = harness.Builder.AddComputer("WAW-PC100", harness.Company.ItOu);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var document = shell.SelectedDocument!;
        ObjectRowViewModel Row(string dn) => document.Items.Single(r => r.Dn == dn);

        Assert.False(shell.CopyUserCommand.CanExecute(null));

        document.SelectedItem = Row(harness.Company.JanKowalski);
        Assert.True(shell.CopyUserCommand.CanExecute(null));

        Assert.Equal(ObjectKind.InetOrgPerson, Row(inetOrgPerson).Kind);
        document.SelectedItem = Row(inetOrgPerson);
        Assert.True(shell.CopyUserCommand.CanExecute(null));

        document.SelectedItem = Row(computer);
        Assert.False(shell.CopyUserCommand.CanExecute(null));

        document.SelectedItems = new ObservableCollection<object> { Row(harness.Company.JanKowalski), Row(inetOrgPerson) };
        Assert.False(shell.CopyUserCommand.CanExecute(null));

        await shell.DisconnectCommand.ExecuteAsync(null);
        Assert.False(shell.CopyUserCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheCreatedAccount_IsSelectedInItsContainer_AndNothingWithoutOne()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var document = shell.SelectedDocument!;
        var template = document.Items.Single(r => r.Dn == harness.Company.JanKowalski);
        document.SelectedItem = template;

        // Nothing was created (or it was undone): the selection stays.
        await shell.CopyUserCommand.ExecuteAsync(null);
        Assert.Equal([$"copy:{harness.Company.JanKowalski}"], harness.Dialogs.Shown);
        Assert.Same(template, document.SelectedItem);

        // Created in the shown container.
        var sameContainer = harness.Builder.AddUser("Zofia", "Żak", harness.Company.ItOu);
        await document.LoadAsync();
        template = document.Items.Single(r => r.Dn == harness.Company.JanKowalski);
        document.SelectedItem = template;
        harness.Dialogs.CopyUserResult = sameContainer;
        await shell.CopyUserCommand.ExecuteAsync(null);
        Assert.Equal(sameContainer, document.SelectedItem?.Dn);

        // Created somewhere else: that container is opened.
        var elsewhere = harness.Builder.AddUser("Ewa", "Zielińska", harness.Company.AccountingOu);
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.JanKowalski);
        harness.Dialogs.CopyUserResult = elsewhere;
        await shell.CopyUserCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => shell.SelectedDocument?.SelectedItem?.Dn == elsewhere);
        Assert.Equal(harness.Company.AccountingOu, shell.SelectedDocument!.Location!.BaseDn, ignoreCase: true);
    }
}
