using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The entry points of the guided operations of one account (docs/dev/p3-wizards.md 9): <c>object.changeSurname</c> (one user
/// or inetOrgPerson) and <c>object.copyMemberships</c> (one user, inetOrgPerson or computer as the source), category Object,
/// no shortcut; each opens its window for the selected account.
/// </summary>
public sealed class WizardCommandTests
{
    private const string Masowe = "OU=Masowe,DC=contoso,DC=test";

    [Fact]
    public async Task TheCommands_AreObjectCommands_WithNoShortcut()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();

        var surname = shell.CommandPalette.Find("object.changeSurname")!;
        var memberships = shell.CommandPalette.Find("object.copyMemberships")!;

        Assert.Equal(L.Wizards.SurnameCommand, surname.TitleKey);
        Assert.Equal(L.Wizards.MembershipsCommand, memberships.TitleKey);
        Assert.All([surname, memberships], d =>
        {
            Assert.Equal(L.CommandCategories.Object, d.CategoryKey);
            Assert.Equal(string.Empty, d.Shortcut);
        });
        Assert.Same(shell.ChangeSurnameCommand, surname.Command);
        Assert.Same(shell.CopyMembershipsCommand, memberships.Command);
        Assert.Equal("Change surname...", harness.Localizer[surname.TitleKey]);
        Assert.Equal("Copy memberships...", harness.Localizer[memberships.TitleKey]);
        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("object.copyUser") + 1, ids.IndexOf("object.changeSurname"));
        Assert.Equal(ids.IndexOf("object.addToGroup") + 1, ids.IndexOf("object.copyMemberships"));
    }

    [Theory]
    [InlineData("pl-PL", "zmień nazw", "object.changeSurname")]
    [InlineData("pl-PL", "kopiuj członk", "object.copyMemberships")]
    [InlineData("en-US", "change surname", "object.changeSurname")]
    [InlineData("en-US", "copy memberships", "object.copyMemberships")]
    public async Task ThePalette_FindsTheCommand(string culture, string query, string id)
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

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == id);
    }

    [Fact]
    public async Task TheCommands_AreEnabledForOneAccountOfTheirKinds_Only()
    {
        var harness = await B2Harness.CreateAsync();
        var inetOrgPerson = harness.Builder.AddUser("Piotr", "Wiśniewski", harness.Company.ItOu,
            new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user", "inetOrgPerson" } });
        var computer = harness.Builder.AddComputer("WAW-PC100", harness.Company.ItOu);
        var group = harness.Builder.AddGroup("GG_Test", harness.Company.ItOu);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var document = shell.SelectedDocument!;
        ObjectRowViewModel Row(string dn) => document.Items.Single(r => r.Dn == dn);
        void Expect(bool surname, bool memberships)
        {
            Assert.Equal(surname, shell.ChangeSurnameCommand.CanExecute(null));
            Assert.Equal(memberships, shell.CopyMembershipsCommand.CanExecute(null));
        }

        Expect(false, false);

        document.SelectedItem = Row(harness.Company.JanKowalski);
        Expect(true, true);

        Assert.Equal(ObjectKind.InetOrgPerson, Row(inetOrgPerson).Kind);
        document.SelectedItem = Row(inetOrgPerson);
        Expect(true, true);

        // A computer has memberships but no surname.
        document.SelectedItem = Row(computer);
        Expect(false, true);

        document.SelectedItem = Row(group);
        Expect(false, false);

        document.SelectedItems = new ObservableCollection<object> { Row(harness.Company.JanKowalski), Row(inetOrgPerson) };
        Expect(false, false);

        await shell.DisconnectCommand.ExecuteAsync(null);
        Expect(false, false);
    }

    [Fact]
    public async Task EachCommand_OpensItsWindowForTheSelectedAccount()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var document = shell.SelectedDocument!;

        // Nothing selected: nothing opens.
        await shell.ChangeSurnameCommand.ExecuteAsync(null);
        await shell.CopyMembershipsCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.Shown);

        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.JanKowalski);
        await shell.ChangeSurnameCommand.ExecuteAsync(null);
        await shell.CopyMembershipsCommand.ExecuteAsync(null);

        Assert.Equal([$"surname:{harness.Company.JanKowalski}", $"memberships:{harness.Company.JanKowalski}"], harness.Dialogs.Shown);
    }

    /// <summary>In a very large container a selection of one loaded row and one still loading is two objects, not one.</summary>
    [Fact]
    public async Task ARowStillLoadingSelectedToo_IsNotOneAccount()
    {
        var harness = await TestHarness.ConnectedAsync(bulkUsers: 120);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var document = shell.SelectedDocument!;
        document.VirtualThreshold = 50;
        document.VirtualPageSize = 10;
        await shell.NavigateAsync(ListLocation.ForContainer(Masowe));
        Assert.True(document.IsVirtual);
        var rows = document.VirtualRows!;
        harness.Directory.HoldVirtualList = _ => new TaskCompletionSource().Task;
        var loaded = rows[0];
        var placeholder = rows[95];
        Assert.False(loaded.IsPlaceholder);
        Assert.True(placeholder.IsPlaceholder);

        document.SelectedItem = loaded;
        Assert.True(shell.ChangeSurnameCommand.CanExecute(null));
        Assert.True(shell.CopyMembershipsCommand.CanExecute(null));
        Assert.True(shell.CopyUserCommand.CanExecute(null));

        document.SelectedItems = new List<ObjectRowViewModel> { loaded, placeholder };

        Assert.False(shell.ChangeSurnameCommand.CanExecute(null));
        Assert.False(shell.CopyMembershipsCommand.CanExecute(null));
        Assert.False(shell.CopyUserCommand.CanExecute(null));

        // Run all the same (a command held by a view): no window opens.
        await shell.CopyUserCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.Shown);
    }
}
