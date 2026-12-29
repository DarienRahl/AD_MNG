using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.GroupPolicy;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.GroupPolicy;
using AdMng.Presentation.Tests.Pki;
using AdMng.Presentation.Tests.UserMessages;
using AdMng.Presentation.UserMessages;
using TreeNodes = AdMng.Presentation.Navigation;

namespace AdMng.Presentation.Tests.Settings;

/// <summary>
/// D20 of the settings renewal (docs/dev/v5-settings.md): every new setting reaches every open window after Save - through
/// <c>Changed</c>, or because it is read when it is used. One test per setting that an open window shows; the settings read
/// at use have theirs next to their consumer (<c>ExpiringDaysSettingTests</c>, <c>ExportSettingsTests</c>,
/// <c>ConnectSettingsTests</c>, <c>StartLocationTests</c>, the downloads pattern in <c>RecipientsImportTests</c>, the
/// Correspondence threshold in <c>SendPageTests.Send_TakesTheThresholdSavedWhileTheWindowIsOpen</c>, the journal retention
/// in <c>RecipientsListTests.ShowJournal_ReportsIt_ThenPrunesAfterAConfirmation</c>, the notifications in the Windows UI
/// tests).
/// </summary>
public sealed class SettingsReachEveryWindowTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- N6: the quick filter row ----------------------------------------------------------------------------------

    [Fact]
    public async Task FilterRow_TheToggleOfOneWindow_HidesItInEveryWindow_AndTheSettingsSwitchShowsItAgain()
    {
        var h = await B2Harness.CreateAsync();
        using var first = h.CreateShell();
        using var second = h.CreateShell();
        Assert.True(first.ShowFilterChips);
        var told = new List<string?>();
        second.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        // The toolbar toggle (and View → Show filters) of one window writes the setting; every window follows, as the
        // details pane does.
        await first.ToggleFilterChipsCommand.ExecuteAsync(null);

        Assert.False(h.Settings.Current.ShowFilterChips);
        Assert.False(first.ShowFilterChips);
        Assert.False(second.ShowFilterChips);
        Assert.Contains(nameof(ShellViewModel.ShowFilterChips), told);

        // The switch of the settings window, on Save.
        using var settings = h.Factory.CreateSettings();
        Assert.False(settings.ShowFilterChips);
        settings.ShowFilterChips = true;
        await settings.SaveCommand.ExecuteAsync(null);

        Assert.True(first.ShowFilterChips);
        Assert.True(second.ShowFilterChips);
    }

    [Fact]
    public async Task FilterRow_TheToolbarToggleWritesTheShellProperty_WhichSavesTheSettingForEveryWindow()
    {
        // The toolbar toggle binds IsChecked two ways (a screen reader's Toggle flips it without a click, so it never runs a
        // command): setting the property is what saves the setting.
        var h = await B2Harness.CreateAsync();
        using var first = h.CreateShell();
        using var second = h.CreateShell();
        var told = new List<string?>();
        second.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        var saves = 0;
        h.Settings.Changed += (_, _) => saves++;

        first.ShowFilterChips = false;

        Assert.False(h.Settings.Current.ShowFilterChips);
        Assert.False(first.ShowFilterChips);
        Assert.False(second.ShowFilterChips);
        Assert.Contains(nameof(ShellViewModel.ShowFilterChips), told);
        Assert.Equal(1, saves);

        // The value it already has (the binding writing back what it just read) saves nothing.
        second.ShowFilterChips = false;
        Assert.Equal(1, saves);

        second.ShowFilterChips = true;
        Assert.True(h.Settings.Current.ShowFilterChips);
        Assert.True(first.ShowFilterChips);
        Assert.Equal(2, saves);
    }

    [Fact]
    public async Task FilterRow_TheResultsOfAnOpenFindWindowFollowTheSetting()
    {
        // The Find window's results are an object list outside the main window: it follows the same setting.
        var h = await B2Harness.CreateAsync();
        using var shell = h.CreateShell();
        var find = h.Factory.CreateFind(h.Company.EmployeesOu);
        Assert.True(find.ShowFilterChips);
        var told = new List<string?>();
        find.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        shell.ShowFilterChips = false;

        Assert.False(find.ShowFilterChips);
        Assert.Single(told, nameof(FindViewModel.ShowFilterChips));

        // Another change of the settings says nothing about the row; a closed window hears nothing more.
        told.Clear();
        await SaveAsync(h, s => s.InactiveDays = 45);
        Assert.DoesNotContain(nameof(FindViewModel.ShowFilterChips), told);
        find.Dispose();
        shell.ShowFilterChips = true;
        Assert.DoesNotContain(nameof(FindViewModel.ShowFilterChips), told);
    }

    // ---- N13: restore default columns, clear recent locations -------------------------------------------------------

    [Fact]
    public async Task RestoreDefaultColumns_OnSave_BringsOpenListsBackToTheirDefaultColumns()
    {
        var h = await B2Harness.CreateAsync();
        var first = h.Lists.CreateList();
        var second = h.Lists.CreateList();
        await first.NavigateAsync(ListLocation.ForContainer(h.Company.ItOu));
        var defaults = first.Columns.Select(c => c.Attribute).ToList();

        // Columns of the operator's own: stored for every container, so a list opened afterwards shows them too.
        string[] chosen = [Attr.Name, Attr.Department, Attr.Title];
        await first.ApplyColumnsAsync(chosen);
        await second.NavigateAsync(ListLocation.ForContainer(h.Company.SalesOu));
        Assert.Equal(chosen, first.Columns.Select(c => c.Attribute));
        Assert.Equal(chosen, second.Columns.Select(c => c.Attribute));

        // "Restore default columns" waits for Save.
        using var settings = h.Factory.CreateSettings();
        Assert.Equal(1, settings.ColumnLayoutsCount);
        settings.ClearColumnLayoutsCommand.Execute(null);
        Assert.Equal(chosen, first.Columns.Select(c => c.Attribute));
        await settings.SaveCommand.ExecuteAsync(null);
        await first.CurrentLoad;
        await second.CurrentLoad;

        Assert.Empty(h.Settings.Current.ColumnLayouts);
        Assert.Equal(defaults, first.Columns.Select(c => c.Attribute));
        Assert.Equal(defaults, second.Columns.Select(c => c.Attribute));
        Assert.Contains(first.Items, r => r.Dn == h.Company.JanKowalski);

        // A settings change that is not about columns leaves the list as it is; columns chosen afterwards are kept again.
        await first.ApplyColumnsAsync(chosen);
        await h.Settings.UpdateAsync(s => s.AddRecentContainer(h.Company.ItOu), Ct);
        Assert.Equal(chosen, first.Columns.Select(c => c.Attribute));
        Assert.NotEmpty(h.Settings.Current.ColumnLayouts);
    }

    [Fact]
    public async Task RestoreDefaultColumns_DropsALayoutSaveThatWasStillWaiting()
    {
        // A column width changed a moment before Save waits for the debounce delay of its layout save; once the layout is gone
        // that save must not write the (by then default) columns back as the operator's own.
        var h = await B2Harness.CreateAsync();
        var list = h.Lists.CreateList();
        await list.NavigateAsync(ListLocation.ForContainer(h.Company.ItOu));
        var defaults = list.Columns.Select(c => c.Attribute).ToList();
        await list.ApplyColumnsAsync([Attr.Name, Attr.Department, Attr.Title]);
        list.Columns[1].Width = 180;

        await SaveAsync(h, s => s.ColumnLayouts.Clear());
        await list.CurrentLoad;

        // The debounce timer runs in real time (ManualTimeProvider moves only the clock): wait past its second.
        await Task.Delay(TimeSpan.FromSeconds(1.5), Ct);

        Assert.Equal(defaults, list.Columns.Select(c => c.Attribute));
        Assert.Empty(h.Settings.Current.ColumnLayouts);
    }

    [Fact]
    public async Task ClearRecentLocations_OnSave_EmptiesTheAddressListOfEveryWindow()
    {
        var h = await B2Harness.CreateAsync();
        await h.Settings.UpdateAsync(s =>
        {
            s.AddRecentContainer(h.Company.ItOu);
            s.AddRecentContainer(h.Company.SalesOu);
        }, Ct);
        using var first = h.CreateShell();
        using var second = h.CreateShell();
        Assert.Equal(2, second.RecentContainers.Count);
        var told = new List<string?>();
        second.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        using var settings = h.Factory.CreateSettings();
        settings.ClearRecentContainersCommand.Execute(null);
        Assert.Equal(2, second.RecentContainers.Count);
        await settings.SaveCommand.ExecuteAsync(null);

        Assert.Empty(first.RecentContainers);
        Assert.Empty(second.RecentContainers);
        Assert.Contains(nameof(ShellViewModel.RecentContainers), told);
    }

    // ---- N12: the Group Policy and certificate nodes, the backup before a delete -----------------------------------

    [Fact]
    public async Task GroupPolicyNodes_SavedInTheSettings_EveryTreeFollows()
    {
        var h = await GroupPolicyHarness.CreateAsync(Polish);
        using var first = h.CreateShell();
        using var second = h.CreateShell();
        await first.InitializeAsync();
        await second.InitializeAsync();
        Assert.True(second.Tree.IsGroupPolicyShown);

        await SaveAsync(h.B2, s => s.GroupPolicy.ShowInTree = false);
        await B2Harness.WaitUntilAsync(() => !first.Tree.IsGroupPolicyShown && !second.Tree.IsGroupPolicyShown);
        Assert.Empty(second.Tree.DomainNode!.Children.OfType<TreeNodes.GroupPolicyNodeViewModel>());

        await SaveAsync(h.B2, s => s.GroupPolicy.ShowInTree = true);
        await B2Harness.WaitUntilAsync(() => first.Tree.IsGroupPolicyShown && second.Tree.IsGroupPolicyShown);
    }

    [Fact]
    public async Task CertificateNodes_SavedInTheSettings_EveryTreeFollows()
    {
        var h = await PkiHarness.CreateAsync();
        using var first = h.CreateShell();
        using var second = h.CreateShell();
        await first.InitializeAsync();
        await second.InitializeAsync();
        Assert.True(second.Tree.IsPkiShown);

        await SaveAsync(h.B2, s => s.Pki.ShowInTree = false);
        await B2Harness.WaitUntilAsync(() => !first.Tree.IsPkiShown && !second.Tree.IsPkiShown);
        Assert.Null(second.Tree.PkiNode);

        await SaveAsync(h.B2, s => s.Pki.ShowInTree = true);
        await B2Harness.WaitUntilAsync(() => first.Tree.IsPkiShown && second.Tree.IsPkiShown);
    }

    [Fact]
    public async Task BackupBeforeDeleteAndItsComment_TheNextBackupWindowTakesTheSavedValues()
    {
        var h = await GroupPolicyHarness.CreateAsync(Polish);
        using (var before = new GpoBackupViewModel(h.Services, GpoBackupMode.BeforeDelete, []))
        {
            Assert.True(before.BackupFirst);
            Assert.Equal(string.Empty, before.Comment);
        }

        await SaveAsync(h.B2, s =>
        {
            s.GroupPolicy.BackupBeforeDelete = false;
            s.GroupPolicy.BackupCommentTemplate = "Kopia przed porządkami";
        });

        using var after = new GpoBackupViewModel(h.Services, GpoBackupMode.BeforeDelete, []);
        Assert.False(after.BackupFirst);
        Assert.Equal("Kopia przed porządkami", after.Comment);
    }

    // ---- N11: the formatted preview of the message window ------------------------------------------------------------

    [Fact]
    public async Task FormattedPreview_SavedInTheSettings_TheOpenMessageWindowFollows()
    {
        var scenario = await MessageScenario.CreateAsync();
        using var composer = await scenario.OpenAsync([scenario.Company.JanKowalski]);
        Assert.True(composer.RenderedPreviewEnabled);
        var told = new List<string?>();
        composer.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        await SaveAsync(scenario.Harness, s => s.UserMessages.RenderedPreview = false);

        Assert.False(composer.RenderedPreviewEnabled);
        Assert.Contains(nameof(UserMessageComposerViewModel.RenderedPreviewEnabled), told);

        // Another change of the settings says nothing about the preview; a closed window hears nothing more.
        told.Clear();
        await SaveAsync(scenario.Harness, s => s.InactiveDays = 45);
        Assert.DoesNotContain(nameof(UserMessageComposerViewModel.RenderedPreviewEnabled), told);
        composer.Dispose();
        await SaveAsync(scenario.Harness, s => s.UserMessages.RenderedPreview = true);
        Assert.DoesNotContain(nameof(UserMessageComposerViewModel.RenderedPreviewEnabled), told);
    }

    // ---- N11: the time zone of dates -----------------------------------------------------------------------------------

    [Fact]
    public async Task TimeZone_SavedInTheSettings_IsTheOneTheNextPlanAndTheNextReadOfCorrespondenceUse()
    {
        // Read when used: a message window builds its sender when it plans, a Correspondence window its row context when it
        // reads the directory - so a zone saved while they are open counts from their next plan or read.
        var h = await B2Harness.CreateAsync();
        var domain = h.Session.Info.DomainDnsName;
        Assert.Equal("Europe/Warsaw", UserMessageSenders.From(h.Settings.Current.UserMessages, domain).TimeZone.Id);

        await SaveAsync(h, s => s.UserMessages.TimeZone = "America/New_York");

        Assert.Equal("America/New_York", UserMessageSenders.From(h.Settings.Current.UserMessages, domain).TimeZone.Id);
        Assert.Equal("America/New_York", AdMng.Presentation.Correspondence.DirectoryRowBuilder.ContextFor(h.Services, h.Session).TimeZone.Id);
    }

    /// <summary>What Save of the settings window does: one update of the store, which raises <c>Changed</c>.</summary>
    private static Task SaveAsync(B2Harness h, Action<AppSettings> change) => h.Settings.UpdateAsync(change, Ct);
}
