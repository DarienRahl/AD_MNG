using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.Extraction;

/// <summary>
/// <em>Wyciągnij wartości…</em> (docs/dev/p4-extract-values.md): the commands <c>object.extractValues</c> and
/// <c>object.extractMemberValues</c> (no shortcut) and the source the window gets from where it was asked for.
/// </summary>
public sealed class ExtractValuesCommandTests
{
    [Fact]
    public async Task TheCommands_AreObjectCommands_WithNoShortcut()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = harness.CreateShell();

        var values = shell.CommandPalette.Find("object.extractValues")!;
        var members = shell.CommandPalette.Find("object.extractMemberValues")!;

        Assert.Equal(L.CommandCategories.Object, values.CategoryKey);
        Assert.Equal(L.CommandCategories.Object, members.CategoryKey);
        Assert.Equal(string.Empty, values.Shortcut);
        Assert.Equal(string.Empty, members.Shortcut);
        Assert.Same(shell.ExtractValuesCommand, values.Command);
        Assert.Same(shell.ExtractMemberValuesCommand, members.Command);
        Assert.Equal("Extract values...", harness.Localizer[values.TitleKey]);
        Assert.Equal("Extract values from group members...", harness.Localizer[members.TitleKey]);
        Assert.Equal("Extract values from members...", harness.Localizer[members.MenuTitleKey!]);
    }

    [Theory]
    [InlineData("pl-PL", "wyciagnij wartosci")]
    [InlineData("en-US", "extract values")]
    public async Task ThePalette_FindsTheCommand(string culture, string query)
    {
        var (harness, shell) = await ConnectedAsync(CultureInfo.GetCultureInfo(culture));

        shell.CommandPalette.FilterText = query;
        shell.CommandPalette.Refresh();

        Assert.Contains(shell.CommandPalette.Results, r => r.Descriptor.Id == "object.extractValues");
    }

    [Fact]
    public async Task WithNothingSelected_TheContainerShown_IsTheSource_AndTheTreeNodesSayTheirOwn()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));

        await shell.ExtractValuesCommand.ExecuteAsync(null);
        await shell.ExtractValuesCommand.ExecuteAsync(harness.Company.SalesOu);

        var starts = harness.Dialogs.ExtractionStarts;
        Assert.Equal([ExtractionSourceKind.Container, ExtractionSourceKind.Container], starts.Select(s => s.Kind));
        Assert.Equal(harness.Company.ItOu, starts[0].Dn, ignoreCase: true);
        Assert.Equal(harness.Company.SalesOu, starts[1].Dn);
    }

    [Fact]
    public async Task TheSelection_IsTheSource_InTheOrderOfTheList_AndOneContainerStandsForItself()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.EmployeesOu));
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.SalesOu);

        await shell.ExtractValuesCommand.ExecuteAsync(null);

        var container = Assert.Single(harness.Dialogs.ExtractionStarts);
        Assert.Equal(ExtractionSourceKind.Container, container.Kind);
        Assert.Equal(harness.Company.SalesOu, container.Dn);

        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        document = shell.SelectedDocument!;
        var first = document.Items[0];
        var second = document.Items[1];
        document.SelectedItems = new ObservableCollection<object> { second, first };

        await shell.ExtractValuesCommand.ExecuteAsync(null);

        var selection = harness.Dialogs.ExtractionStarts[^1];
        Assert.Equal(ExtractionSourceKind.Selection, selection.Kind);
        Assert.Equal([first.Dn, second.Dn], selection.Selection);
    }

    [Fact]
    public async Task ForAGroup_TheGeneralCommandTakesTheSelection_AndTheOtherItsMembers()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.GroupsOu));
        var document = shell.SelectedDocument!;
        Assert.False(shell.ExtractMemberValuesCommand.CanExecute(null));
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.GroupIt);

        Assert.True(shell.ExtractMemberValuesCommand.CanExecute(null));
        await shell.ExtractValuesCommand.ExecuteAsync(null);
        await shell.ExtractMemberValuesCommand.ExecuteAsync(null);

        var starts = harness.Dialogs.ExtractionStarts;
        Assert.Equal([ExtractionSourceKind.Selection, ExtractionSourceKind.Group], starts.Select(s => s.Kind));
        Assert.Equal([harness.Company.GroupIt], starts[0].Selection);
        Assert.Equal(harness.Company.GroupIt, starts[1].Dn);

        // Not for two groups, and not for a user.
        document.SelectedItems = new ObservableCollection<object>
        {
            document.Items.Single(r => r.Dn == harness.Company.GroupIt),
            document.Items.Single(r => r.Dn == harness.Company.GroupSales),
        };
        Assert.False(shell.ExtractMemberValuesCommand.CanExecute(null));
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.JanKowalski);
        Assert.False(shell.ExtractMemberValuesCommand.CanExecute(null));
    }

    [Fact]
    public async Task ASavedViewShown_OrItsNodeInTheTree_IsTheSource_AndABuiltInViewIsNot()
    {
        var (harness, shell) = await ConnectedAsync();
        var domain = harness.Session.Info.DefaultNamingContext;
        var view = new SavedView { Id = "sales", Name = "Sprzedaż", BaseDn = SavedView.ToPortableDn(harness.Company.SalesOu, domain) };
        await harness.Views.SaveViewAsync(view);
        await shell.NavigateAsync(view.ToLocation(domain));

        await shell.ExtractValuesCommand.ExecuteAsync(null);
        var node = shell.Tree.ViewsNode.Children.OfType<ViewNodeViewModel>().Single(n => n.SavedView?.Id == "sales");
        await shell.ExtractValuesCommand.ExecuteAsync(node);

        Assert.All(harness.Dialogs.ExtractionStarts, s =>
        {
            Assert.Equal(ExtractionSourceKind.SavedView, s.Kind);
            Assert.Equal("sales", s.ViewId);
        });
        Assert.Equal(2, harness.Dialogs.ExtractionStarts.Count);

        // A view of the program (not saved) is not a source: the window starts with the domain, which it shows as it is.
        var builtIn = BuiltInViews.All[0];
        await shell.NavigateAsync(builtIn.ToLocation(harness.Localizer, domain, harness.Time.GetUtcNow(), QuickFilterDays.From(harness.Settings.Current)));
        await shell.ExtractValuesCommand.ExecuteAsync(null);

        var fallback = harness.Dialogs.ExtractionStarts[^1];
        Assert.Equal(ExtractionSourceKind.Container, fallback.Kind);
        Assert.Equal(domain, fallback.Dn, ignoreCase: true);
    }

    [Fact]
    public async Task WithoutAConnection_NeitherCommandCanRun()
    {
        var (harness, shell) = await ConnectedAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.GroupsOu));
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == harness.Company.GroupIt);
        Assert.True(shell.ExtractValuesCommand.CanExecute(null));

        await shell.DisconnectCommand.ExecuteAsync(null);

        Assert.False(shell.ExtractValuesCommand.CanExecute(null));
        Assert.False(shell.ExtractMemberValuesCommand.CanExecute(null));
    }

    private static async Task<(B2Harness Harness, ShellViewModel Shell)> ConnectedAsync(CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        return (harness, shell);
    }
}
