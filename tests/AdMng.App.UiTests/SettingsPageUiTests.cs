using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// The window of the settings renewal (docs/dev/v5-settings.md D1-D6, D8, D11, D18; unit 2), through the real window: the
/// categories on the left reach every page by id - from the list and by Ctrl+Tab with the focus in the list - and fit the
/// smallest window without scrolling; the search opens a card on Enter without saving and Esc clears it before it cancels; every
/// card names its control by its title, a click on a switch card toggles it, the cards carry the marks of the view model, a result
/// highlights its card; no tab item is an element for a screen reader; and the window renders without a binding error in light,
/// dark and High Contrast. What the pages hold is covered by the tests of each area (messages, computers, certificates).
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class SettingsPageUiTests
{
    [Fact]
    public Task TheWindow_HasTheSizeOfD1_AndOpensOnGeneral_WithTheFocusInTheList() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var (window, settings) = await OpenAsync(context);

        Assert.Equal(760d, window.MinWidth);
        Assert.Equal(560d, window.MinHeight);
        Assert.Equal(960d, window.Width);
        Assert.Equal(Math.Min(680d, Math.Max(560d, SystemParameters.WorkArea.Height)), window.Height);
        Assert.Equal(ResizeMode.CanResize, window.ResizeMode);
        Assert.True(window.MaxHeight <= Math.Max(560d, SystemParameters.WorkArea.Height));

        // General is shown; the window is not active, so the list item of General has the window's focus, not the keyboard (0.17.0).
        Assert.Equal(SettingsViewModel.GeneralCategory, settings.SelectedCategoryId);
        Assert.Same(window.GeneralTab, window.SettingsTabs.SelectedItem);
        Assert.True(window.LanguageBox.IsVisible);
        var general = window.CategoryList.ItemContainerGenerator.ContainerFromItem(window.CategoryList.SelectedItem);
        Assert.Same(general, FocusManager.GetFocusedElement(window));
        Assert.False(window.IsActive);

        // Search, list, page, Save, Cancel: the status line is above both columns, the footer below.
        Assert.True(TopOf(window.PageStatus, window) < TopOf(window.SettingsSearchBox, window));
        Assert.True(TopOf(window.SettingsSearchBox, window) < TopOf(window.CategoryList, window));
        Assert.True(LeftOf(window.CategoryList, window) < LeftOf(window.SettingsTabs, window));
        Assert.True(TopOf(window.SettingsTabs, window) < TopOf(window.SaveButton, window));
        Assert.True(window.SaveButton.IsDefault);
        Assert.True(window.CancelButton.IsCancel);
        Assert.False(window.UnsavedChangesText.IsVisible);
        context.AssertHealthy();
    });

    [Fact]
    public Task EveryCategory_IsReachableFromTheList_AndByCtrlTab_WithTheFocusInTheList() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var (window, settings) = await OpenAsync(context);
        var ids = settings.Categories.Select(c => c.Id).ToList();
        Assert.Equal(SettingsCatalog.Categories.Select(c => c.Id), ids);
        var pages = window.SettingsTabs.Items.OfType<TabItem>().ToDictionary(t => (string)t.Tag, StringComparer.Ordinal);
        Assert.Equal([.. ids, SettingsViewModel.SearchPage], window.SettingsTabs.Items.OfType<TabItem>().Select(t => (string)t.Tag));

        // From the list: each item selects its page by id, and the page is shown.
        foreach (var item in settings.Categories)
        {
            window.CategoryList.SelectedItem = item;
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            Assert.Equal(item.Id, settings.SelectedCategoryId);
            Assert.Same(pages[item.Id], window.SettingsTabs.SelectedItem);
            Assert.True(((FrameworkElement)pages[item.Id].Content).IsVisible, $"the page of {item.Id} is not shown");
        }

        // Ctrl+Tab and Ctrl+Shift+Tab are the window's (D2), so they work with the focus in the list: round the categories.
        var next = Assert.Single(window.InputBindings.OfType<KeyBinding>(), b => b.Key == Key.Tab && b.Modifiers == ModifierKeys.Control);
        var previous = Assert.Single(window.InputBindings.OfType<KeyBinding>(), b => b.Key == Key.Tab && b.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
        Assert.Same(settings.NextCategoryCommand, next.Command);
        Assert.Same(settings.PreviousCategoryCommand, previous.Command);
        await ActivateAsync(window);
        settings.SelectedCategoryId = SettingsViewModel.GeneralCategory;
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        var first = (ListBoxItem)window.CategoryList.ItemContainerGenerator.ContainerFromItem(window.CategoryList.SelectedItem);
        await FocusAsync(first);
        var visited = new List<string>();
        for (var i = 0; i < ids.Count; i++)
        {
            next.Command.Execute(null);
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            visited.Add(settings.SelectedCategoryId);
            Assert.Equal(settings.SelectedCategoryId, window.CategoryList.SelectedValue);
            Assert.Same(pages[settings.SelectedCategoryId], window.SettingsTabs.SelectedItem);
            Assert.True(window.CategoryList.IsKeyboardFocusWithin, "the focus left the list");
        }

        Assert.Equal([.. ids.Skip(1), ids[0]], visited);
        previous.Command.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.Equal(ids[^1], settings.SelectedCategoryId);
        context.AssertHealthy();
    });

    [Fact]
    public Task CategoryList_NeedsNoScrolling_AtMinHeight() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var (window, settings) = await OpenAsync(context);
        window.Height = window.MinHeight;
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        // Eleven categories, two group lines (D1, D3): every item is inside the list, the list has nothing to scroll.
        Assert.Equal(11, settings.Categories.Count);
        var viewer = UiWait.Descendants<ScrollViewer>(window.CategoryList).First();
        Assert.True(viewer.ExtentHeight <= viewer.ViewportHeight + 0.5, $"the list scrolls: {viewer.ExtentHeight} in {viewer.ViewportHeight}");
        var last = (FrameworkElement)window.CategoryList.ItemContainerGenerator.ContainerFromItem(settings.Categories[^1]);
        Assert.True(TopOf(last, window.CategoryList) + last.ActualHeight <= window.CategoryList.ActualHeight + 0.5, "the last category is cut");
        Assert.Equal(2, settings.Categories.Count(c => c.StartsGroup));
        context.AssertHealthy();
    });

    [Fact]
    public Task EnterInSearch_OpensTheFirstResult_AndDoesNotSave() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var (window, settings) = await OpenAsync(context);
        var store = context.Services.GetRequiredService<ISettingsStore>();
        await ActivateAsync(window);
        using var keyboard = new SimulatedKeyboard();

        // An unsaved change, so a Save would write and close: Enter in the box must not be Save (D8).
        settings.InactiveDays = 120;
        Assert.True(window.HandleShortcut(Key.F, ModifierKeys.Control));
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.True(window.SettingsSearchBox.IsKeyboardFocused);
        window.SettingsSearchBox.Text = "SMTP";
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.Same(window.SearchResultsTab, window.SettingsTabs.SelectedItem);
        Assert.True(window.SearchResultsText.IsVisible);
        Assert.StartsWith("Results for “SMTP”: ", window.SearchResultsText.Text, StringComparison.Ordinal);
        Assert.Equal(settings.Results.Count, window.SearchResultsList.Items.Count);
        var firstResult = settings.Results[0];

        var enter = keyboard.Press(Key.Enter);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.True(enter.Handled);
        Assert.True(window.IsVisible);
        Assert.Null(window.Result);
        Assert.Equal(90, store.Current.InactiveDays);
        Assert.Equal(1, settings.UnsavedCount);

        // The first result is open: its category, the card scrolled in, its control focused and the card highlighted.
        Assert.Equal(string.Empty, settings.SearchText);
        Assert.Equal(firstResult.Category.Id, settings.SelectedCategoryId);
        Assert.NotEqual(window.SearchResultsTab, window.SettingsTabs.SelectedItem);
        if (firstResult.Card is { } card)
        {
            var element = Assert.IsAssignableFrom<ISettingsCard>(window.CardElement(card.Id));
            Assert.True(((FrameworkElement)element).IsVisible);
            Assert.True(IsHighlighted(element), $"{card.Id} is not highlighted");
            if (element.PrimaryControl() is { IsVisible: true } control)
            {
                Assert.True(control.IsKeyboardFocusWithin, $"the control of {card.Id} has no focus");
            }
        }

        // F3 goes back to the box; Enter with no result opens nothing and saves nothing either.
        Assert.True(window.HandleShortcut(Key.F3, ModifierKeys.None));
        window.SettingsSearchBox.Text = "qqqzzz";
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.True(window.SearchEmptyState.IsVisible);
        Assert.Equal("No setting matches “qqqzzz”.", window.SearchEmptyState.Message);
        Assert.True(keyboard.Press(Key.Enter).Handled);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.IsVisible);
        Assert.Same(window.SearchResultsTab, window.SettingsTabs.SelectedItem);
        Assert.Equal(90, store.Current.InactiveDays);
        context.AssertHealthy();
    });

    [Fact]
    public Task Esc_ClearsTheSearchFirst_ThenAsksWhenThereAreUnsavedChanges() => WpfTestHost.RunAsync(async () =>
    {
        var dialogs = new ScriptedDialogService { ConfirmAnswer = false };
        await using var context = await CreateAsync(dialogs);
        var (window, settings) = await OpenAsync(context);
        await ActivateAsync(window);
        using var keyboard = new SimulatedKeyboard();

        settings.ShowAdvancedFeatures = true;
        window.SettingsSearchBox.Text = "theme";
        await FocusAsync(window.SettingsSearchBox);

        // Esc with text clears the box (handled: Cancel never sees it).
        Assert.True(keyboard.Press(Key.Escape).Handled);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(string.Empty, window.SettingsSearchBox.Text);
        Assert.False(settings.IsSearching);
        Assert.Empty(dialogs.ConfirmationMessages);
        Assert.True(window.IsVisible);

        // Esc again is Cancel: with an unsaved change it asks; declined, the window stays with its change.
        keyboard.Press(Key.Escape);
        await UiWait.UntilAsync(() => dialogs.ConfirmationMessages.Count == 1, "the close question");
        Assert.Equal(["Discard unsaved changes (1)?"], dialogs.ConfirmationMessages);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.IsVisible);
        Assert.True(settings.ShowAdvancedFeatures);
        Assert.False(context.Services.GetRequiredService<ISettingsStore>().Current.ShowAdvancedFeatures);
        context.AssertHealthy();
    });

    [Fact]
    public Task EveryCard_NamesItsControl_ByItsTitle() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var (window, settings) = await OpenAsync(context);
        var named = 0;
        foreach (var category in settings.Categories)
        {
            settings.SelectedCategoryId = category.Id;
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            foreach (var expander in window.Cards.OfType<Expander>().Where(e => ((FrameworkElement)e).IsVisible))
            {
                expander.IsExpanded = true;
            }

            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            foreach (var card in window.Cards.Where(c => ((FrameworkElement)c).IsVisible))
            {
                // Every card of a page is in the catalog (or is a section), and its control has a name a screen reader says.
                if (card.CardId is { } id)
                {
                    Assert.Equal(category.Id, SettingsCatalog.Card(id).CategoryId);
                }

                if (card.PrimaryControl() is not { } control)
                {
                    continue;
                }

                // What a screen reader hears: the name the card gave, or the words on a button or a check box.
                var name = UIElementAutomationPeer.CreatePeerForElement(control)?.GetName();

                Assert.False(string.IsNullOrWhiteSpace(name), $"the control of {card.CardId ?? ((HeaderedContentControl)card).Header} has no name");
                named++;
            }
        }

        Assert.True(named > 60, $"only {named} named controls");

        // A control named by its card: the title, the description as its help text, Custom as its item status (D11).
        settings.SelectedCategoryId = SettingsCatalog.ListsCategory;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("Inactive after (days)", AutomationProperties.GetName(window.InactiveDaysBox));
        Assert.StartsWith("Used by the quick filter", AutomationProperties.GetHelpText(window.InactiveDaysBox), StringComparison.Ordinal);
        Assert.Equal(string.Empty, AutomationProperties.GetItemStatus(window.InactiveDaysBox));
        window.InactiveDaysBox.Text = "120";
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.Equal("Custom", AutomationProperties.GetItemStatus(window.InactiveDaysBox));
        Assert.Equal("Refresh lists automatically", AutomationProperties.GetName(window.LiveUpdatesBox));
        context.AssertHealthy();
    });

    [Fact]
    public Task AClickOnASwitchCard_TogglesIt_AndTheCardCarriesTheMarksOfTheViewModel() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var (window, settings) = await OpenAsync(context);
        settings.SelectedCategoryId = SettingsCatalog.ListsCategory;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        var card = Assert.IsType<SettingsCard>(window.CardElement("lists.liveUpdates"));
        var description = ControlHost.Part<TextBlock>(card, "DescriptionText");
        var pill = ControlHost.Part<StatusPill>(card, "CustomPill");
        var restore = ControlHost.Part<Button>(card, "RestoreButton");
        Assert.Same(settings.Cards["lists.liveUpdates"], card.State);
        Assert.Equal("Refresh lists automatically", card.Header);
        Assert.True(settings.LiveUpdates);
        Assert.Equal(Visibility.Collapsed, pill.Visibility);
        Assert.Equal(Visibility.Collapsed, restore.Visibility);

        // A click on the card's text: the switch toggles and has the window's focus; the card shows Custom and its restore.
        description.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.False(settings.LiveUpdates);
        Assert.False(window.LiveUpdatesBox.IsChecked);
        Assert.Same(window.LiveUpdatesBox, FocusManager.GetFocusedElement(window));
        Assert.Equal(Visibility.Visible, pill.Visibility);
        Assert.Equal("Custom", pill.Text);
        Assert.Equal("Default: On", pill.ToolTip);
        Assert.Equal(Visibility.Visible, restore.Visibility);
        Assert.Equal("Restore the default: Refresh lists automatically", AutomationProperties.GetName(restore));
        Assert.Equal(1, settings.UnsavedCount);
        Assert.True(window.UnsavedChangesText.IsVisible);
        Assert.Equal("Unsaved changes: 1", window.UnsavedChangesText.Text);
        Assert.Same(window.UnsavedChangesText, window.LiveRegionFor(nameof(SettingsViewModel.UnsavedText)));

        // The category item says it too (never colour alone: its automation name).
        var lists = settings.Categories.Single(c => c.Id == SettingsCatalog.ListsCategory);
        var item = (ListBoxItem)window.CategoryList.ItemContainerGenerator.ContainerFromItem(lists);
        Assert.Equal("Lists and export, unsaved changes: 1", AutomationProperties.GetName(item));

        // The card's restore puts the default back: no change any more.
        ControlHost.Press(restore);
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.True(settings.LiveUpdates);
        Assert.Equal(0, settings.UnsavedCount);
        Assert.False(window.UnsavedChangesText.IsVisible);
        Assert.Equal(Visibility.Collapsed, pill.Visibility);
        context.AssertHealthy();
    });

    [Fact]
    public Task OpeningAResult_ExpandsItsExpander_AndHighlightsTheCardForTheTimeOfTheToken() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var (window, settings) = await OpenAsync(context);
        Assert.False(Motion.IsEnabled);
        Assert.False(window.ConnectionsAdvancedExpander.IsExpanded);

        settings.SearchText = "Time limit of one request";
        var result = settings.Results.First(r => r.Card?.Id == "connections.requestTimeout");
        settings.OpenResultCommand.Execute(result);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        // Without motion the card shows its outline for the time of Motion.Highlight (2 s), then nothing.
        var card = Assert.IsType<SettingsCard>(window.CardElement("connections.requestTimeout"));
        Assert.True(window.ConnectionsAdvancedExpander.IsExpanded);
        Assert.True(card.IsVisible);
        Assert.True(card.IsHighlighted);
        Assert.True(card.ShowsHighlightOutline);
        Assert.Equal(Visibility.Visible, ControlHost.Part<Border>(card, "Outline").Visibility);
        Assert.Same(window.RequestTimeoutBox, FocusManager.GetFocusedElement(window));
        await UiWait.UntilAsync(() => !card.IsHighlighted, "the end of the highlight", timeoutSeconds: 10);
        Assert.False(card.ShowsHighlightOutline);
        Assert.Equal(Visibility.Collapsed, ControlHost.Part<Border>(card, "Outline").Visibility);
        var tint = ControlHost.Part<Border>(card, SettingsCard.TintPartName);
        Assert.False(Motion.IsRunning(tint));
        Assert.False(tint.HasAnimatedProperties);
        Assert.Equal(0d, tint.Opacity);
        context.AssertHealthy();
    });

    [Fact]
    public Task NoTabItem_IsAnElementOfThePagesForAScreenReader() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        var (window, settings) = await OpenAsync(context);
        foreach (var id in new[] { SettingsViewModel.GeneralCategory, SettingsViewModel.MessagesCategory, SettingsCatalog.DataCategory })
        {
            settings.SelectedCategoryId = id;
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            var peer = UIElementAutomationPeer.CreatePeerForElement(window.SettingsTabs);
            Assert.Equal(AutomationControlType.Pane, peer.GetAutomationControlType());
            var all = Flatten(peer).ToList();
            Assert.NotEmpty(all);
            Assert.DoesNotContain(all, p => p.GetAutomationControlType() == AutomationControlType.TabItem);
            Assert.DoesNotContain(all, p => p.GetAutomationControlType() == AutomationControlType.Tab);
        }

        // The list is the list of the categories, with their names; the page header is a heading of level 1.
        var list = UIElementAutomationPeer.CreatePeerForElement(window.CategoryList);
        Assert.Equal(AutomationControlType.List, list.GetAutomationControlType());
        Assert.Equal("Categories of the settings", list.GetName());
        context.AssertHealthy();
    });

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public Task EveryPage_RendersWithoutABindingError_InLightDarkAndHighContrast(string theme) => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await CreateAsync();
        context.Services.GetRequiredService<IThemeService>().Apply(theme == "Dark" ? ThemePreference.Dark : ThemePreference.Light);
        var (window, settings) = await OpenAsync(context);
        if (theme == "HC")
        {
            window.Resources.MergedDictionaries.Add(new ResourceDictionary
            {
                Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Resources/Theme/HC.xaml", UriKind.Absolute),
            });
        }

        foreach (var category in settings.Categories)
        {
            settings.SelectedCategoryId = category.Id;
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            foreach (var expander in window.Cards.OfType<Expander>())
            {
                expander.IsExpanded = true;
            }

            window.UpdateLayout();
            await UiTestSupport.WaitForIdleAsync(rounds: 1);
            Assert.True(((FrameworkElement)window.SettingsTabs.SelectedContent).IsVisible, $"the page of {category.Id}");
        }

        // The marks and the notes that appear: an unsaved change, a value that is not valid, a highlighted card, the results.
        settings.WindowBackground = settings.WindowBackgrounds.Single(b => b.Value == WindowBackgroundPreference.Solid);
        settings.PageSize = 1;
        settings.SelectedCategoryId = SettingsViewModel.GeneralCategory;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.RestartNote.IsVisible);
        Assert.True(window.ErrorNote.IsVisible);
        Assert.True(window.ShowErrorButton.IsVisible);
        window.ShowErrorButton.Command.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        Assert.Equal(SettingsCatalog.ListsCategory, settings.SelectedCategoryId);
        settings.PageSize = 500;
        settings.SearchText = "csv";
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.True(window.SearchResultsList.Items.Count > 0);
        settings.SearchText = string.Empty;
        settings.WindowBackground = settings.WindowBackgrounds.Single(b => b.Value == WindowBackgroundPreference.Theme);
        await UiTestSupport.WaitForIdleAsync(rounds: 1);
        context.AssertHealthy();
    });

    // ---- Helpers ------------------------------------------------------------------------------------------------

    /// <summary>A context whose close question is answered, never shown (a test may leave unsaved settings, D10).</summary>
    private static Task<UiTestContext> CreateAsync(ScriptedDialogService? dialogs = null) =>
        UiTestContext.CreateAsync(configure: services =>
            services.Replace(ServiceDescriptor.Singleton<IDialogService>(dialogs ?? new ScriptedDialogService { ConfirmAnswer = true })));

    private static async Task<(SettingsWindow Window, SettingsViewModel Settings)> OpenAsync(UiTestContext context)
    {
        var settings = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateSettings();
        var window = (SettingsWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(settings);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.NotNull(settings.Messages);
        return (window, settings);
    }

    private static bool IsHighlighted(ISettingsCard card) => card switch
    {
        SettingsCard c => c.IsHighlighted,
        SettingsExpander e => e.IsHighlighted,
        _ => false,
    };

    private static IEnumerable<AutomationPeer> Flatten(AutomationPeer peer)
    {
        foreach (var child in peer.GetChildren() ?? [])
        {
            yield return child;
            foreach (var nested in Flatten(child))
            {
                yield return nested;
            }
        }
    }

    private static async Task ActivateAsync(Window window)
    {
        window.Activate();
        await UiWait.UntilAsync(() => window.IsActive, $"{window.GetType().Name} to be active");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
    }

    private static async Task FocusAsync(IInputElement element)
    {
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Keyboard.Focus(element);
        await UiWait.UntilAsync(() => element.IsKeyboardFocused, $"the keyboard focus on {element.GetType().Name}");
    }

    private static double TopOf(FrameworkElement element, UIElement relativeTo) => element.TranslatePoint(new Point(0, 0), relativeTo).Y;

    private static double LeftOf(FrameworkElement element, UIElement relativeTo) => element.TranslatePoint(new Point(0, 0), relativeTo).X;
}
