using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using AdMng.App.Behaviors;
using AdMng.App.Infrastructure;
using AdMng.App.Permissions;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.Security;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests.Permissions;

/// <summary>
/// The permission options in the views (design note docs/dev/p5-acl.md) over the sample company with its class default
/// DACLs: the check boxes of the property sheet tabs, the window of the selected objects with the preview of the change
/// plan, and the command in the menus. Every test ends without a binding error.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class PermissionOptionUiTests
{
    private static async Task<UiTestContext> CreateContextAsync(string language = "en", Action<UiTestContext>? prepare = null)
    {
        var context = await UiTestContext.CreateAsync(language);
        context.Directory.AddPermissionOptionSample(context.Company);
        prepare?.Invoke(context);
        await context.ConnectAsync();
        return context;
    }

    private static async Task<PermissionOptionValue> StateAsync(UiTestContext context, string distinguishedName, PermissionOption option) =>
        (await new PermissionOptionReader(context.Directory.Session).ReadAsync(distinguishedName, CancellationToken.None))[option];

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public Task UserSheet_HasTheBoxesOnItsAccountAndObjectTabs_AndAppliesThem(string language) => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync(language);
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var jan = context.Company.JanKowalski;
        var window = await OpenSheetAsync(context, jan);

        var box = await ShowBoxAsync(window, L.Pages.Account);
        Assert.Equal(localizer[L.PermissionOptions.OptionCannotChangePassword], Caption(box));
        Assert.True(box.IsEnabled);
        Assert.False(box.IsChecked);
        Assert.False(box.IsThreeState);
        Assert.False(window.ViewModel.HasChanges);
        Toggle(box);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.ViewModel.HasChanges);

        var protect = await ShowBoxAsync(window, L.Pages.Object);
        Assert.Equal(localizer[L.PermissionOptions.OptionProtectFromDeletion], Caption(protect));
        Assert.False(protect.IsChecked);
        Toggle(protect);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        Assert.True(await window.ViewModel.ApplyChangesAsync());
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal(PermissionOptionValue.On, await StateAsync(context, jan, PermissionOption.CannotChangePassword));
        Assert.Equal(PermissionOptionValue.On, await StateAsync(context, jan, PermissionOption.ProtectFromDeletion));
        Assert.True((await ShowBoxAsync(window, L.Pages.Object)).IsChecked);
        Assert.True((await ShowBoxAsync(window, L.Pages.Account)).IsChecked);
        Assert.False(window.ViewModel.HasChanges);
        context.AssertHealthy();
    });

    [Fact]
    public Task GroupSheet_HasTheManagerBoxUnderTheManager_WhichFollowsIt() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        var group = context.Company.GroupIt; // the sample makes Jan Kowalski its manager
        var window = await OpenSheetAsync(context, group);

        var box = await ShowBoxAsync(window, L.Pages.ManagedBy);
        Assert.Equal("Manager can update membership list", Caption(box));
        Assert.True(box.IsEnabled);
        Assert.False(box.IsChecked);
        Toggle(box);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(await window.ViewModel.ApplyChangesAsync());
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(PermissionOptionValue.On, await StateAsync(context, group, PermissionOption.ManagerCanUpdateMembership));

        // Clearing the manager unticks and locks the box: the old manager loses the permission with Apply.
        var page = (FieldsPageViewModel)window.ViewModel.Pages.Single(p => p.Key == L.Pages.ManagedBy);
        page.Fields.OfType<DnFieldViewModel>().Single().ClearCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        box = await ShowBoxAsync(window, L.Pages.ManagedBy);
        Assert.False(box.IsChecked);
        Assert.False(box.IsEnabled);
        Assert.True(await window.ViewModel.ApplyChangesAsync());
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(
            PermissionOptionValue.NotApplicable(PermissionOptionReason.NoManager),
            await StateAsync(context, group, PermissionOption.ManagerCanUpdateMembership));
        context.AssertHealthy();
    });

    [Fact]
    public Task APartlySetOption_IsAThreeStateBox_WithItsReason() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync(prepare: c =>
        {
            // Everyone is denied "delete" but not "delete subtree": partly set.
            var builder = c.Directory;
            builder.SetSecurityDescriptor(c.Company.JanKowalski, $"{builder.DomainSid}-512",
                [new FakeAce(FakeAce.AccessDenied, 0, 0x10000, PermissionOptionRules.EveryoneSid), .. builder.DefaultDacl(Core.Model.ObjectKind.User)]);
        });
        var window = await OpenSheetAsync(context, context.Company.JanKowalski);

        var box = await ShowBoxAsync(window, L.Pages.Object);

        Assert.Null(box.IsChecked);
        Assert.True(box.IsThreeState);
        var note = Assert.Single(UiWait.Descendants<TextBlock>(window), t => t.Name == "PermissionNote" && t.IsVisible);
        Assert.Contains("Everyone", note.Text, StringComparison.Ordinal);

        // Off, on and back to as read.
        foreach (var expected in new bool?[] { false, true, null })
        {
            Toggle(box);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.Equal(expected, box.IsChecked);
        }

        Assert.False(window.ViewModel.HasChanges);
        context.AssertHealthy();
    });

    [Fact]
    public Task TheCommand_OpensTheWindowOfTheSelection_AndApplyGoesThroughThePreview() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateContextAsync();
        var localizer = context.Services.GetRequiredService<ILocalizer>();
        var jan = context.Company.JanKowalski;
        var lukasz = context.Company.LukaszWisniewski;
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiWait.UntilAsync(() => main.Shell.SelectedDocument?.IsFullyLoaded == true, "the IT list");
        var list = main.SelectedListView!.ListControl;
        list.SelectedItems.Clear();
        foreach (var row in main.Shell.SelectedDocument!.Items.ToList())
        {
            list.SelectedItems.Add(row);
        }

        await UiWait.UntilAsync(() => main.Shell.ShowPermissionOptionsCommand.CanExecute(null), "the selection reaches the shell");

        // The Action menu and the list's context menu carry the command, after the certificate command.
        foreach (var menu in new[] { MenuIds(main), MenuIds(list.ContextMenu) })
        {
            Assert.Equal(menu.IndexOf("object.issueCertificates") + 1, menu.IndexOf("object.permissionOptions"));
        }

        await main.Shell.ShowPermissionOptionsCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<PermissionOptionsWindow>().Any(), "the window");
        var window = Assert.Single(Application.Current.Windows.OfType<PermissionOptionsWindow>());
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal("Permission options – 2 objects – contoso.test", window.Title);
        Assert.Equal(3, window.OptionList.Items.Count);
        Assert.Contains(UiWait.Descendants<TextBlock>(window), t => t.Name == "OptionCounts" && t.Text == "Off: 2");
        Assert.False(window.ApplyButton.IsEnabled);
        var choices = UiWait.Descendants<ComboBox>(window).Where(c => c.Name == "ChoiceBox").ToList();
        Assert.Equal(3, choices.Count);
        Assert.All(choices, c => Assert.Equal((3, 0), (c.Items.Count, c.SelectedIndex)));
        Assert.False(choices[2].IsEnabled); // neither object is a group
        choices[0].SelectedIndex = 1; // protect: turn on
        choices[1].SelectedIndex = 1; // cannot change password: turn on
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.ApplyButton.IsEnabled);

        // A language switch while the window is open keeps the choices.
        localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal("Opcje uprawnień – 2 obiekty – contoso.test", window.Title);
        Assert.Equal([1, 1, 0], choices.Select(c => c.SelectedIndex));
        localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
        await UiTestSupport.WaitForIdleAsync();

        await window.ViewModel.ApplyCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => Application.Current.Windows.OfType<BatchEditorWindow>().Any(), "the preview");
        var editor = Assert.Single(Application.Current.Windows.OfType<BatchEditorWindow>());
        await UiWait.InitializedAsync(editor.Initialization);
        await UiTestSupport.WaitForIdleAsync();

        // The bulk editor took over: the preview names the users and the parent container, and the window is gone.
        Assert.False(window.IsVisible);
        Assert.Equal(BatchEditorStep.Preview, editor.ViewModel.Step);
        Assert.Contains(editor.ViewModel.PreviewRows, r => r.Name == "Jan Kowalski");
        Assert.Contains(editor.ViewModel.PreviewRows, r => r.Name == "IT");
        Assert.Equal(editor.ViewModel.PreviewRows.Count, editor.PreviewList.Items.Count);

        // Its first step shows the two operations, each with its option and "on".
        editor.ViewModel.BackToEditCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(2, editor.ViewModel.Operations.Count);
        Assert.Equal(
            [PermissionOption.ProtectFromDeletion, PermissionOption.CannotChangePassword],
            UiWait.Descendants<ComboBox>(editor.OperationsList).Select(c => ((Option<PermissionOption>)c.SelectedItem).Value));
        Assert.Equal(2, UiWait.Descendants<RadioButton>(editor.OperationsList)
            .Count(r => r.IsChecked == true && Equals(r.Content, localizer[L.PermissionOptions.ChoiceOn])));

        await editor.ViewModel.PreviewCommand.ExecuteAsync(null);
        await editor.ViewModel.ExecuteCommand.ExecuteAsync(null);
        await UiTestSupport.WaitForIdleAsync();

        foreach (var dn in new[] { jan, lukasz })
        {
            Assert.Equal(PermissionOptionValue.On, await StateAsync(context, dn, PermissionOption.ProtectFromDeletion));
            Assert.Equal(PermissionOptionValue.On, await StateAsync(context, dn, PermissionOption.CannotChangePassword));
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task WithoutASession_TheWindowSaysSo() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        var factory = context.Services.GetRequiredService<IDialogViewModelFactory>();
        var windows = context.Services.GetRequiredService<IWindowService>();
        var window = (PermissionOptionsWindow)windows.CreateWindow(factory.CreatePermissionOptions([context.Company.JanKowalski]));
        UiTestSupport.ShowOffScreen(window);
        await UiTestSupport.WaitForIdleAsync();

        Assert.Equal(window.ViewModel.Status.Current.Message, window.PageStatus.Message);
        Assert.False(window.ApplyButton.IsEnabled);
        Assert.False(window.RefreshButton.IsEnabled);
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private static async Task<PropertiesWindow> OpenSheetAsync(UiTestContext context, string distinguishedName)
    {
        var factory = context.Services.GetRequiredService<IDialogViewModelFactory>();
        var window = (PropertiesWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(factory.CreatePropertySheet(distinguishedName));
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        Assert.Null(window.ViewModel.LoadError);
        return window;
    }

    /// <summary>Brings the tab to the front and returns its one permission box.</summary>
    private static async Task<CheckBox> ShowBoxAsync(PropertiesWindow window, string page)
    {
        window.ViewModel.SelectedPage = window.ViewModel.Pages.Single(p => p.Key == page);
        await UiTestSupport.WaitForIdleAsync();
        return Assert.Single(UiWait.Descendants<CheckBox>(window), c => c.Name == "PermissionBox" && c.IsVisible);
    }

    private static string Caption(CheckBox box) => ((TextBlock)box.Content).Text;

    /// <summary>Clicks the box as the operator does.</summary>
    private static void Toggle(CheckBox box) =>
        ((IToggleProvider)new CheckBoxAutomationPeer(box).GetPattern(PatternInterface.Toggle)!).Toggle();

    private static List<string> MenuIds(object? root) =>
        [.. LogicalDescendants(root).OfType<MenuItem>().Select(CommandMenu.GetId).OfType<string>()];

    private static IEnumerable<object> LogicalDescendants(object? root)
    {
        if (root is not DependencyObject element)
        {
            yield break;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(element))
        {
            yield return child;
            foreach (var descendant in LogicalDescendants(child))
            {
                yield return descendant;
            }
        }
    }
}
