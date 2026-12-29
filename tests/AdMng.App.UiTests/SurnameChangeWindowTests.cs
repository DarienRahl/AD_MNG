using System.Windows.Automation;
using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Renaming;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// "Surname change" (docs/dev/p3-wizards.md 3, 9) through the real window over the fake directory: the account's values and
/// the proposals of a new surname, the change plan executed and undone in the window, an account that cannot be changed and
/// the entry points. The binding-error listener of the host is part of every assertion; the logic is covered by the view
/// model tests.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class SurnameChangeWindowTests
{
    private const string Address = "anna.kowalska@contoso.test";

    [Fact]
    public Task TheWindow_ShowsTheValuesOfTheAccount_AndWhatANewSurnameProposes() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync("pl");
        var window = await OpenAsync(context, Anna(context));
        var viewModel = window.ViewModel;
        var line = window.PageStatus;

        // One status line over the status of the window; the Details step is shown and the preview is not.
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(viewModel.Status.Current, line.Status);
        Assert.Same(viewModel.Status.CloseCommand, line.CloseCommand);
        Assert.Equal("Zmiana nazwiska: Anna Kowalska – contoso.test", window.Title);
        Assert.True(window.DetailsPanel.IsVisible);
        Assert.False(window.PreviewPanel.IsVisible);
        Assert.Same(viewModel.NextCommand, window.NextButton.Command);
        Assert.Same(viewModel.Status.CancelCommand, window.NextButton.CancelCommand);
        Assert.True(window.NextButton.IsDefault);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.BackButton.IsVisible);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.CloseButton.IsCancel);
        Assert.Equal("Anuluj", window.CloseButton.Content);
        Assert.False(window.ReadingRing.IsVisible);
        Assert.True(window.ValuesHeader.IsVisible);

        // One row per value: the current value, the box of the new one, and a box that cannot be checked without a change.
        Assert.Equal(Enum.GetValues<NameChangeField>().Length, window.ValuesList.Items.Count);
        var applied = Parts<CheckBox>(window, "ApplyBox");
        var values = Parts<TextBox>(window, "ValueBox");
        var current = Parts<TextBox>(window, "CurrentBox");
        Assert.Equal(7, applied.Count);
        Assert.Equal(7, values.Count);
        Assert.All(applied, box => Assert.False(box.IsChecked));
        Assert.All(applied, box => Assert.False(box.IsEnabled));
        Assert.Equal("Kowalska", current[(int)NameChangeField.Surname].Text);
        Assert.Equal(Address, current[(int)NameChangeField.Mail].Text);
        Assert.Contains("Zapisz: ", AutomationProperties.GetName(applied[0]), StringComparison.Ordinal);
        Assert.Contains("Nowa wartość: ", AutomationProperties.GetName(values[0]), StringComparison.Ordinal);
        Assert.False(window.NextButton.IsEnabled);
        Assert.Equal(2, window.ModeBox.Items.Count);
        Assert.Equal(NameChangeMode.KeepFormat, window.ModeBox.SelectedValue);
        Assert.False(window.ProfileText.IsVisible);
        Assert.True(window.KeepOldBox.IsVisible);
        Assert.True(window.KeepOldBox.IsChecked);
        Assert.False(window.ErrorNote.IsVisible);

        // A new surname is proposed everywhere; the logon name before Windows 2000 stays unchecked.
        window.NewSurnameBox.Text = "Nowak";
        Assert.Equal("Nowak", viewModel.NewSurname);
        await UiWait.UntilAsync(() => window.NextButton.IsEnabled && window.ScopeNote.IsVisible, "the proposals are shown");
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("Nowak", values[(int)NameChangeField.Surname].Text);
        Assert.Equal("anna.nowak@contoso.test", values[(int)NameChangeField.Mail].Text);
        Assert.Equal("anna.nowak", values[(int)NameChangeField.SamAccountName].Text);
        Assert.True(applied[(int)NameChangeField.Mail].IsChecked);
        Assert.True(applied[(int)NameChangeField.SamAccountName].IsEnabled);
        Assert.False(applied[(int)NameChangeField.SamAccountName].IsChecked);
        Assert.False(applied[(int)NameChangeField.GivenName].IsEnabled);

        // A typed value goes to the view model and stays; a box leaves its value out.
        values[(int)NameChangeField.Mail].Text = "a.nowak@contoso.test";
        var mail = viewModel.Fields.Single(f => f.Field == NameChangeField.Mail);
        Assert.True(mail.IsTyped);
        applied[(int)NameChangeField.FullName].IsChecked = false;
        Assert.False(viewModel.Fields.Single(f => f.Field == NameChangeField.FullName).IsApplied);
        window.NewSurnameBox.Text = "Wójcik";
        Assert.Equal("a.nowak@contoso.test", values[(int)NameChangeField.Mail].Text);
        Assert.Equal("Wójcik", values[(int)NameChangeField.Surname].Text);

        // The naming rules say which profile they come from.
        window.ModeBox.SelectedValue = NameChangeMode.NamingRules;
        Assert.Equal(NameChangeMode.NamingRules, viewModel.Mode);
        await UiWait.UntilAsync(() => window.ProfileText.IsVisible, "the profile is named");
        Assert.StartsWith("Profil nazw: ", window.ProfileText.Text, StringComparison.Ordinal);

        // A typed logon name needs its suffix: said in a note, and nothing is planned.
        values[(int)NameChangeField.UserPrincipalName].Text = "a.wojcik";
        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => window.ErrorNote.IsVisible, "the missing suffix is said");
        Assert.Equal("Wpisz nazwę logowania w postaci nazwa@sufiks; obecny sufiks to @contoso.test.", window.ErrorText.Text);
        Assert.True(viewModel.IsDetailsStep);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
        context.AssertHealthy();
    });

    [Fact]
    public Task Next_ShowsThePlanInTheWindow_ExecuteRenamesTheAccount_UndoPutsItBack() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var anna = Anna(context);
        var renamed = $"CN=Anna Nowak,{context.Company.ItOu}";
        var window = await OpenAsync(context, anna);
        var viewModel = window.ViewModel;
        var line = window.PageStatus;
        var session = context.Directory.Session;
        window.NewSurnameBox.Text = "Nowak";

        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        // The window's one line is the preview's, and the body of the preview shows the plan of the view model.
        Assert.False(window.DetailsPanel.IsVisible);
        Assert.True(window.PreviewPanel.IsVisible);
        Assert.Same(line, Assert.Single(UiWait.Descendants<StatusLine>(window)));
        Assert.Same(preview.Status.Current, line.Status);
        Assert.Equal(preview.ChangeTitle, window.ChangeTitleText.Text);
        Assert.Equal(preview.Rows.Count, window.PreviewBody.RowsList.Items.Count);
        Assert.Equal(preview.Notes.Count, window.PreviewBody.NotesList.Items.Count);
        Assert.False(window.NextButton.IsVisible);
        Assert.True(window.BackButton.IsVisible);
        Assert.True(window.ExecuteButton.IsVisible);
        Assert.False(window.ExecuteButton.IsDefault);
        Assert.False(window.NextButton.IsDefault);
        Assert.Same(preview.ExecuteCommand, window.ExecuteButton.Command);
        Assert.Same(preview.Status.CancelCommand, window.ExecuteButton.CancelCommand);
        Assert.False(window.UndoButton.IsVisible);
        Assert.Equal("Close", window.CloseButton.Content);

        // Back keeps the names; Next plans again.
        ControlHost.Press(window.BackButton);
        await UiWait.UntilAsync(() => viewModel.IsDetailsStep && window.DetailsPanel.IsVisible, "the fields again");
        Assert.Equal("Nowak", window.NewSurnameBox.Text);
        ControlHost.Press(window.NextButton);
        await UiWait.UntilAsync(() => viewModel.IsPreviewStep && window.PreviewBody.RowsList.Items.Count > 0, "the plan again");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        preview = Assert.IsType<ChangePlanPreviewViewModel>(viewModel.Preview);

        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep, "the name was changed");
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Equal(["Nowak"], session.GetValues(renamed, Attr.Sn));
        Assert.Equal(["anna.nowak@contoso.test"], session.GetValues(renamed, Attr.UserPrincipalName));
        Assert.Contains("smtp:" + Address, session.GetValues(renamed, Attr.ProxyAddresses));
        Assert.Same(window.PreviewBody.ResultsTab, window.PreviewBody.PreviewTabs.SelectedItem);
        Assert.NotEmpty(window.PreviewBody.ResultsList.Items);
        Assert.False(window.ExecuteButton.IsVisible);
        Assert.True(window.UndoButton.IsVisible);
        Assert.False(window.BackButton.IsEnabled);
        Assert.Equal(PageStatusKind.Done, line.Kind);

        ControlHost.Press(window.UndoButton);
        await UiWait.UntilAsync(() => preview.IsRollbackPreview && preview.IsPreviewStep, "the undo plan is shown");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.PreviewBody.RollbackNote.IsVisible);
        ControlHost.Press(window.ExecuteButton);
        await UiWait.UntilAsync(() => preview.IsResultsStep && window.BackButton.IsEnabled, "the old name is back");
        Assert.Equal(["Kowalska"], session.GetValues(anna, Attr.Sn));

        var closed = false;
        window.Closed += (_, _) => closed = true;
        ControlHost.Press(window.CloseButton);
        await UiWait.UntilAsync(() => closed, "the window closed");
        context.AssertHealthy();
    });

    [Fact]
    public Task AnAccountThatCannotBeChanged_IsSaid_AndNothingCanBeTyped() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var window = await OpenAsync(context, context.Company.Computer1);

        Assert.Equal(PageStatusKind.Error, window.PageStatus.Kind);
        Assert.False(window.Inputs.IsEnabled);
        Assert.False(window.NextButton.IsEnabled);
        Assert.True(window.CloseButton.IsEnabled);
        Assert.False(window.ValuesHeader.IsVisible);
        context.AssertHealthy();

        window.Close();
        await UiTestSupport.WaitForIdleAsync();
    });

    [Fact]
    public Task TheCommand_IsInTheMenus_AndOpensTheWindowForTheAccount() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        var shell = main.Shell;
        var document = shell.SelectedDocument!;
        document.SelectedItem = document.Items.Single(r => r.Dn == Anna(context));

        // The context menu of the list and the Action menu have it, under "Copy...".
        var list = main.SelectedListView!.ListControl;
        var menu = list.ContextMenu!;
        menu.PlacementTarget = list;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync();
        var item = Assert.Single(menu.Items.OfType<MenuItem>(), i => CommandMenu.GetId(i) == "object.changeSurname");
        Assert.Same(shell.ChangeSurnameCommand, item.Command);
        Assert.Equal("Change surname...", item.Header);
        Assert.True(item.IsEnabled);
        var ids = menu.Items.OfType<MenuItem>().Select(CommandMenu.GetId).ToList();
        Assert.Equal(ids.IndexOf("object.copyUser") + 1, ids.IndexOf("object.changeSurname"));
        menu.IsOpen = false;

        // Asked through its command: while its submenu is closed, WPF reports the item as enabled.
        var action = Assert.Single(AllMenuItems(main.MainMenu), i => CommandMenu.GetId(i) == "object.changeSurname");
        Assert.Same(shell.ChangeSurnameCommand, action.Command);

        var opened = false;
        var drive = UiWait.DriveModalAsync<SurnameChangeWindow>(async window =>
        {
            opened = true;
            await UiWait.InitializedAsync(window.Initialization);
            Assert.Equal("Surname change: Anna Kowalska – contoso.test", window.Title);
            window.Close();
        });
        await shell.ChangeSurnameCommand.ExecuteAsync(null);
        await drive;
        Assert.True(opened, "the command opened no window");
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static string Anna(UiTestContext context) => $"CN=Anna Kowalska,{context.Company.ItOu}";

    /// <summary>
    /// The sample company over the schema with the mail attributes, a forest of one domain, and <em>Anna Kowalska</em> of OU
    /// IT with a primary address. Connects the default window.
    /// </summary>
    private static async Task<UiTestContext> CreateAsync(string language = "en")
    {
        var context = await UiTestContext.CreateAsync(language, schema: FakeSchema.CreateForMail());
        var builder = context.Directory;
        var configuration = builder.Session.Info.ConfigurationNamingContext;
        builder.AddContainer("Configuration", builder.DomainDn);
        builder.AddContainer("Partitions", configuration, new Dictionary<string, object?> { ["uPNSuffixes"] = new[] { "firma.example" } });
        builder.Session.Seed($"CN=CONTOSO,CN=Partitions,{configuration}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "crossRef" },
            ["systemFlags"] = 3,
            ["dnsRoot"] = "contoso.test",
            ["nCName"] = builder.DomainDn,
        });
        builder.AddUser("Anna", "Kowalska", context.Company.ItOu, new Dictionary<string, object?>
        {
            [Attr.Mail] = Address,
            [Attr.ProxyAddresses] = new[] { "SMTP:" + Address },
        });
        await context.ConnectAsync();
        return context;
    }

    private static async Task<SurnameChangeWindow> OpenAsync(UiTestContext context, string dn)
    {
        var viewModel = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSurnameChange(dn);
        var window = (SurnameChangeWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        return window;
    }

    /// <summary>The named parts of the value rows, in the order of the rows (the order of <see cref="NameChangeField"/>).</summary>
    private static List<T> Parts<T>(SurnameChangeWindow window, string name)
        where T : System.Windows.FrameworkElement =>
        UiWait.Descendants<T>(window.ValuesList).Where(part => part.Name == name).ToList();

    private static IEnumerable<MenuItem> AllMenuItems(ItemsControl root)
    {
        foreach (var item in root.Items.OfType<MenuItem>())
        {
            yield return item;
            foreach (var child in AllMenuItems(item))
            {
                yield return child;
            }
        }
    }
}
