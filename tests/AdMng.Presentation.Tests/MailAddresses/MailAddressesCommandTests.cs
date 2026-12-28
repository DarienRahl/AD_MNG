using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.MailAddresses;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.MailAddresses;

/// <summary>
/// <em>Adresy e-mail…</em> (docs/dev/p3-mail-addresses.md 9): the commands <c>object.mailAddresses</c> and
/// <c>object.memberMailAddresses</c> (no shortcut) and the recipients the window is opened with from where it was asked for.
/// </summary>
public sealed class MailAddressesCommandTests
{
    [Fact]
    public async Task TheCommands_AreObjectCommands_WithNoShortcut()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();

        var recipients = shell.CommandPalette.Find("object.mailAddresses")!;
        var members = shell.CommandPalette.Find("object.memberMailAddresses")!;

        Assert.Equal(L.CommandCategories.Object, recipients.CategoryKey);
        Assert.Equal(L.CommandCategories.Object, members.CategoryKey);
        Assert.Equal(string.Empty, recipients.Shortcut);
        Assert.Equal(string.Empty, members.Shortcut);
        Assert.Same(shell.ShowMailAddressesCommand, recipients.Command);
        Assert.Same(shell.ShowMemberMailAddressesCommand, members.Command);
        Assert.Equal("E-mail addresses...", harness.Localizer[recipients.TitleKey]);
        Assert.Equal("E-mail addresses of group members...", harness.Localizer[members.TitleKey]);
        Assert.Equal("E-mail addresses of members...", harness.Localizer[members.MenuTitleKey!]);
    }

    [Theory]
    [InlineData("pl-PL", "adresy e-mail")]
    [InlineData("en-US", "e-mail addresses")]
    public async Task ThePalette_FindsTheCommand(string culture, string query)
    {
        var (_, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == "object.mailAddresses");
    }

    [Fact]
    public async Task WithNothingSelected_TheContainerShown_IsTheSource_AndATreeNodeSaysItsOwn()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        Assert.True(shell.ShowMailAddressesCommand.CanExecute(null));

        await shell.ShowMailAddressesCommand.ExecuteAsync(null);
        await shell.ShowMailAddressesCommand.ExecuteAsync(harness.Company.SalesOu);

        var sources = harness.Dialogs.MailStarts.Select(s => Assert.IsType<ExtractionSource.Query>(s.Source)).ToList();
        Assert.Equal(harness.Company.ItOu, sources[0].BaseDn, ignoreCase: true);
        Assert.Equal(harness.Company.SalesOu, sources[1].BaseDn);
        Assert.All(sources, s => Assert.Equal(SearchScope.Subtree, s.Scope));
        Assert.All(harness.Dialogs.MailStarts, s => Assert.Equal(MailAddressesStart.Recipients, s.Types));
    }

    [Fact]
    public async Task ASelectionWithRecipients_IsTheList_InItsOrder_AndOneContainerStandsForItself()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.EmployeesOu));
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.SalesOu);

        await shell.ShowMailAddressesCommand.ExecuteAsync(null);

        var container = Assert.IsType<ExtractionSource.Query>(Assert.Single(harness.Dialogs.MailStarts).Source);
        Assert.Equal(harness.Company.SalesOu, container.BaseDn);

        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        document = shell.SelectedDocument!;
        var first = document.Items[0];
        var second = document.Items[1];
        document.SelectedItems = new ObservableCollection<object> { second, first };

        await shell.ShowMailAddressesCommand.ExecuteAsync(null);

        var selection = Assert.IsType<ExtractionSource.Objects>(harness.Dialogs.MailStarts[^1].Source);
        Assert.Equal([first.Dn, second.Dn], selection.DistinguishedNames);
    }

    [Fact]
    public async Task ASelectionWithoutRecipients_CannotRun()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ComputersOu));
        var document = shell.SelectedDocument!;

        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.Computer1);
        Assert.False(shell.ShowMailAddressesCommand.CanExecute(null));

        document.SelectedItems = new ObservableCollection<object>
        {
            document.Items.Single(r => r.Dn == harness.Company.Computer1),
            document.Items.Single(r => r.Dn == harness.Company.Computer2),
        };
        Assert.False(shell.ShowMailAddressesCommand.CanExecute(null));

        // A container of the tree is its own source all the same.
        Assert.True(shell.ShowMailAddressesCommand.CanExecute(harness.Company.ItOu));
    }

    [Fact]
    public async Task ForAGroup_TheGeneralCommandTakesTheGroup_AndTheOtherItsMembers()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.GroupsOu));
        var document = shell.SelectedDocument!;
        Assert.False(shell.ShowMemberMailAddressesCommand.CanExecute(null));
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.GroupIt);
        Assert.True(shell.ShowMemberMailAddressesCommand.CanExecute(null));

        await shell.ShowMailAddressesCommand.ExecuteAsync(null);
        await shell.ShowMemberMailAddressesCommand.ExecuteAsync(null);

        var starts = harness.Dialogs.MailStarts;
        Assert.Equal([harness.Company.GroupIt], Assert.IsType<ExtractionSource.Objects>(starts[0].Source).DistinguishedNames);
        var members = Assert.IsType<ExtractionSource.GroupMembers>(starts[1].Source);
        Assert.Equal(harness.Company.GroupIt, members.GroupDn);
        Assert.True(members.Nested);

        // Not for two groups, and not for a user.
        document.SelectedItems = new ObservableCollection<object>
        {
            document.Items.Single(r => r.Dn == harness.Company.GroupIt),
            document.Items.Single(r => r.Dn == harness.Company.GroupSales),
        };
        Assert.False(shell.ShowMemberMailAddressesCommand.CanExecute(null));
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.JanKowalski);
        Assert.False(shell.ShowMemberMailAddressesCommand.CanExecute(null));
    }

    [Fact]
    public async Task AViewThatShowsNoContainer_IsNoSourceWithoutASelection()
    {
        var (harness, shell) = await ConnectedAsync();
        var domain = harness.Session.Info.DefaultNamingContext;
        var builtIn = BuiltInViews.All[0];
        await shell.NavigateAsync(builtIn.ToLocation(harness.Localizer, domain, harness.Time.GetUtcNow(), QuickFilterDays.From(harness.Settings.Current)));

        Assert.False(shell.ShowMailAddressesCommand.CanExecute(null));
    }

    [Fact]
    public async Task WithoutAConnection_NeitherCommandCanRun()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.GroupsOu));
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.GroupIt);
        Assert.True(shell.ShowMailAddressesCommand.CanExecute(null));

        await shell.DisconnectCommand.ExecuteAsync(null);

        Assert.False(shell.ShowMailAddressesCommand.CanExecute(null));
        Assert.False(shell.ShowMailAddressesCommand.CanExecute(harness.Company.ItOu));
        Assert.False(shell.ShowMemberMailAddressesCommand.CanExecute(null));
    }

    private static async Task<(B2Harness Harness, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (harness, shell);
    }
}
