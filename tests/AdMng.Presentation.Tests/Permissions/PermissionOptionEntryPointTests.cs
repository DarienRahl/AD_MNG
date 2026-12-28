using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Security;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Permissions;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Services;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Permissions;

/// <summary>
/// Where the permission options are offered (docs/dev/p5-acl.md): the check boxes of the property sheets, the command of
/// the list and the palette, and the operation of the bulk editor.
/// </summary>
public sealed class PermissionOptionEntryPointTests
{
    private static FieldsPageViewModel Page(PropertySheetViewModel sheet, string key) =>
        Assert.IsType<FieldsPageViewModel>(Assert.Single(sheet.Pages, p => p.Key == key));

    private static IEnumerable<PermissionOption> Boxes(PropertySheetViewModel sheet, string key) =>
        Page(sheet, key).Fields.OfType<PermissionOptionFieldViewModel>().Select(f => f.Option);

    private static async Task<PropertySheetViewModel> SheetAsync(PermissionHarness harness, string dn)
    {
        var sheet = harness.B2.Factory.CreatePropertySheet(dn);
        await sheet.InitializeAsync();
        return sheet;
    }

    [Fact]
    public async Task TheSheetOfAUser_HasTheBoxesOfItsAccountAndObjectTabs()
    {
        var harness = await PermissionHarness.CreateAsync();
        using var sheet = await SheetAsync(harness, harness.Company.JanKowalski);

        Assert.Equal([PermissionOption.CannotChangePassword], Boxes(sheet, L.Pages.Account));
        Assert.Equal([PermissionOption.ProtectFromDeletion], Boxes(sheet, L.Pages.Object));
        Assert.Empty(Boxes(sheet, L.Pages.Organization));

        // ADUC's order: right after "User must change password at next logon", among the account options.
        var options = Page(sheet, L.Pages.Account).Sections.Single(s => s.Fields.OfType<PermissionOptionFieldViewModel>().Any());
        Assert.IsType<CheckFieldViewModel>(options.Fields[0]);
        Assert.IsType<PermissionOptionFieldViewModel>(options.Fields[1]);
        Assert.IsType<PermissionOptionFieldViewModel>(Page(sheet, L.Pages.Object).Fields[^1]);

        // Read by themselves, from the DACL.
        var box = Page(sheet, L.Pages.Object).Fields.OfType<PermissionOptionFieldViewModel>().Single();
        Assert.False(box.IsChecked);
        Assert.True(box.IsEditable);
        Assert.False(box.IsThreeState);
    }

    [Fact]
    public async Task TheManagerBox_IsOnTheManagedByTabOfGroupsOnly()
    {
        var harness = await PermissionHarness.CreateAsync();
        using var group = await SheetAsync(harness, harness.Sample.ManagedGroup);
        using var computer = await SheetAsync(harness, harness.Company.Computer1);
        using var container = await SheetAsync(harness, harness.Company.ItOu);

        Assert.Equal([PermissionOption.ManagerCanUpdateMembership], Boxes(group, L.Pages.ManagedBy));
        Assert.Empty(Boxes(computer, L.Pages.ManagedBy));
        Assert.Empty(Boxes(container, L.Pages.ManagedBy));
        Assert.Equal([PermissionOption.ProtectFromDeletion], Boxes(computer, L.Pages.Object));
        Assert.Equal([PermissionOption.ProtectFromDeletion], Boxes(container, L.Pages.Object));

        var box = Page(group, L.Pages.ManagedBy).Fields.OfType<PermissionOptionFieldViewModel>().Single();
        Assert.True(box.IsEditable);
        Assert.False(box.IsChecked);
    }

    [Fact]
    public async Task TheSheet_AppliesABoxOfItsAccountTab_AndAChangedManagerMovesTheEntry()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        using var user = await SheetAsync(harness, jan);
        var cannot = Page(user, L.Pages.Account).Fields.OfType<PermissionOptionFieldViewModel>().Single();

        cannot.IsChecked = true;

        Assert.True(user.HasChanges);
        Assert.True(await user.ApplyChangesAsync());
        Assert.Equal(PermissionOptionValue.On, await harness.StateAsync(jan, PermissionOption.CannotChangePassword));

        using var group = await SheetAsync(harness, harness.Sample.ManagedGroup);
        var manager = Page(group, L.Pages.ManagedBy).Fields.OfType<PermissionOptionFieldViewModel>().Single();
        manager.IsChecked = true;
        Assert.True(await group.ApplyChangesAsync());
        Assert.Equal(PermissionOptionValue.On, await harness.StateAsync(harness.Sample.ManagedGroup, PermissionOption.ManagerCanUpdateMembership));
    }

    [Fact]
    public async Task APartlySetOption_GivesABoxWithThreeStates()
    {
        var harness = await PermissionHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        harness.B2.Builder.SetSecurityDescriptor(jan, $"{harness.B2.Builder.DomainSid}-512",
            [new Testing.FakeAce(Testing.FakeAce.AccessDenied, 0, 0x10000, PermissionOptionRules.EveryoneSid),
                .. harness.B2.Builder.DefaultDacl(Core.Model.ObjectKind.User)]);
        using var sheet = await SheetAsync(harness, jan);

        var box = Page(sheet, L.Pages.Object).Fields.OfType<PermissionOptionFieldViewModel>().Single();

        Assert.Null(box.IsChecked);
        Assert.True(box.IsThreeState);
        Assert.NotNull(box.Note);
        Assert.False(box.IsDirty);
    }

    [Theory]
    [InlineData("en-US", "Permission options…")]
    [InlineData("pl-PL", "Opcje uprawnień…")]
    public async Task TheCommand_IsAnObjectCommand_WithoutAShortcut_AndOpensItsWindowForTheSelection(string culture, string title)
    {
        var harness = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo(culture));
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        var descriptor = shell.CommandPalette.Find("object.permissionOptions")!;

        Assert.Equal(L.CommandCategories.Object, descriptor.CategoryKey);
        Assert.Equal(string.Empty, descriptor.Shortcut);
        Assert.Equal(title, harness.Localizer[descriptor.TitleKey]);
        Assert.Same(shell.ShowPermissionOptionsCommand, descriptor.Command);

        var document = shell.SelectedDocument!;
        document.SelectedItems = null;
        document.SelectedItem = document.Items.Single(r => r.Name == "Jan Kowalski");
        Assert.True(shell.ShowPermissionOptionsCommand.CanExecute(null));

        await shell.ShowPermissionOptionsCommand.ExecuteAsync(null);

        Assert.Equal([harness.Company.JanKowalski], Assert.Single(harness.Dialogs.PermissionOptionRequests));
    }

    /// <summary>In a very large container the rows that are still loading are no objects yet: they get no option, and it is said.</summary>
    [Fact]
    public async Task RowsStillLoading_AreLeftOut_WithAWarning()
    {
        var harness = await TestHarness.ConnectedAsync(bulkUsers: 120);
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        var document = shell.SelectedDocument!;
        document.VirtualThreshold = 50;
        document.VirtualPageSize = 10;
        await shell.NavigateAsync(ListLocation.ForContainer("OU=Masowe,DC=contoso,DC=test"));
        Assert.True(document.IsVirtual);
        var rows = document.VirtualRows!;
        harness.Directory.HoldVirtualList = _ => new TaskCompletionSource().Task;
        var loaded = rows[0];
        var placeholder = rows[95];
        Assert.False(loaded.IsPlaceholder);
        Assert.True(placeholder.IsPlaceholder);

        document.SelectedItem = placeholder;
        Assert.False(shell.ShowPermissionOptionsCommand.CanExecute(null));

        document.SelectedItem = loaded;
        await shell.ShowPermissionOptionsCommand.ExecuteAsync(null);
        Assert.DoesNotContain(harness.Notifications.Items, n => n.Message.StartsWith("Rows still loading", StringComparison.Ordinal));

        document.SelectedItems = new List<ObjectRowViewModel> { loaded, placeholder };
        await shell.ShowPermissionOptionsCommand.ExecuteAsync(null);

        Assert.Equal([loaded.Dn], harness.Dialogs.PermissionOptionRequests[^1]);
        Assert.Contains(harness.Notifications.Items, n => n.Message == "Rows still loading were not included: 1.");
    }

    [Fact]
    public async Task TheCommand_IsDisabledWithoutASelection()
    {
        var harness = TestHarness.Disconnected();
        var shell = harness.CreateShell();

        Assert.False(shell.ShowPermissionOptionsCommand.CanExecute(null));
        await shell.ShowPermissionOptionsCommand.ExecuteAsync(null);

        Assert.Empty(harness.Dialogs.PermissionOptionRequests);
    }

    [Fact]
    public async Task TheFactory_BuildsTheWindow_ForTheObjects()
    {
        var harness = await PermissionHarness.CreateAsync();

        using var options = harness.B2.Factory.CreatePermissionOptions([harness.Company.JanKowalski, harness.Company.GroupIt]);
        await options.InitializeAsync();

        Assert.Equal("Permission options – 2 objects", options.WindowTitle);
        Assert.Equal(2, options.ReadCount);
        Assert.False(options.ApplyCommand.CanExecute(null));

        // The drop-down of each option shows the choice and keeps it when the list is replaced (a language change).
        var protect = options.Options[0];
        Assert.Equal(PermissionChoice.Leave, protect.SelectedChoice!.Value);
        protect.SelectedChoice = protect.Choices.Single(c => c.Value == PermissionChoice.On);
        Assert.Equal(PermissionChoice.On, protect.Choice);
        protect.SelectedChoice = null;
        Assert.Equal(PermissionChoice.On, protect.Choice);
        Assert.True(options.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheBulkEditor_OffersTheOperation_AndPreviewsAndRunsIt()
    {
        var harness = await PermissionHarness.CreateAsync("pl-PL");
        var editor = harness.B2.Factory.CreateBatchEditor(new BatchEditorRequest([harness.Company.JanKowalski]));
        await editor.InitializeAsync();
        var entry = Assert.Single(editor.OperationTypes, t => t.Type == OperationType.PermissionOption);
        Assert.Equal("Opcja uprawnień", entry.Text);

        editor.AddOperationCommand.Execute(OperationType.PermissionOption);
        var operation = Assert.IsType<PermissionOptionEditorViewModel>(Assert.Single(editor.Operations));
        operation.SelectedOption = operation.Options.Single(o => o.Value == PermissionOption.CannotChangePassword);
        Assert.True(operation.IsValid);

        await editor.PreviewCommand.ExecuteAsync(null);
        Assert.Equal(BatchEditorStep.Preview, editor.Step);
        Assert.NotEmpty(editor.PreviewRows);
        await editor.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(PermissionOptionValue.On, await harness.StateAsync(harness.Company.JanKowalski, PermissionOption.CannotChangePassword));

        // Turning it off again: the same operation with the other radio button.
        editor.BackToEditCommand.Execute(null);
        operation.Disable = true;
        Assert.Equal(new SetPermissionOptionOperation(PermissionOption.CannotChangePassword, false), operation.Build());
    }
}
