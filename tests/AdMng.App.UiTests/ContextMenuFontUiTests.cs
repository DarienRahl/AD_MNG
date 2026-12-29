using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using AdMng.App.Behaviors;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.UiTests.PowerShell;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Navigation;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// The font of the context menus (Themes/Menus.xaml): a menu shows the text font of its window - the font the main menu and
/// the lists' context menus have always had - never the font of the element it belongs to. A menu is the child of a popup
/// whose parent is the menu's placement target, and the Fluent theme's menu styles set no font, so before a menu inherited
/// that element's font: the toolbar's "Kopiuj jako…" took the icon font of its icon button and drew rectangles, the link
/// menu of the PowerShell output and the editing menu of a code box took the monospace font. The toolbar's menu is opened
/// through its button; the sweeps open every context menu of the windows they show, placed on its element as a right-click
/// places it. The editing menu of a text box comes in two kinds, both swept: a box with the Fluent style (also a combo box
/// and a date picker) shows the theme's shared menu (DefaultControlContextMenu, or DefaultPasswordBoxContextMenu for a
/// password box), set as its ContextMenu; a box whose style is not based on the theme's (Ad.SelectableText) has no menu, and
/// WPF builds its editing menu when it opens - the sweep opens a probe in its place. Neither menu has a style of its own (WPF
/// asks for the style by the key of the context menu's type), so both take the implicit style.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class ContextMenuFontUiTests
{
    /// <summary>The icon font of the icon buttons (Ad.IconFont).</summary>
    private const string IconFont = AdMng.App.Controls.Glyphs.FontFamilyName;

    [Fact]
    public Task TheContextMenuStyle_IsTheThemesStyle_WithTheFontOfAWindowsText() => WpfTestHost.RunAsync(() =>
    {
        // The implicit style of a context menu in the application resources (WPF's editing menu asks for it by this key).
        var style = Assert.IsType<Style>(Application.Current.FindResource(typeof(ContextMenu)));
        Assert.Equal(typeof(ContextMenu), style.TargetType);

        // The look stays the Fluent theme's: the style is based on the theme's context menu style, which sets no font.
        var theme = Assert.IsType<Style>(style.BasedOn);
        Assert.Contains(theme.Setters.OfType<Setter>(), setter => setter.Property == Control.TemplateProperty);
        Assert.DoesNotContain(theme.Setters.OfType<Setter>(), setter => IsFontProperty(setter.Property));

        // Only the font: family, style and weight of the system message font as dynamic resources (a window follows a change
        // of the system font too), and the size of a window's text - the default a window has, as no window sets one.
        var setters = style.Setters.OfType<Setter>().ToDictionary(setter => setter.Property);
        Assert.Equal(4, setters.Count);
        Assert.Equal(SystemFonts.MessageFontFamilyKey, DynamicKey(setters, TextElement.FontFamilyProperty));
        Assert.Equal(SystemFonts.MessageFontStyleKey, DynamicKey(setters, TextElement.FontStyleProperty));
        Assert.Equal(SystemFonts.MessageFontWeightKey, DynamicKey(setters, TextElement.FontWeightProperty));
        var sizeSetter = Assert.Single(setters, entry => entry.Key == TextElement.FontSizeProperty).Value;
        Assert.Equal(WindowTextSize, Assert.IsType<double>(sizeSetter.Value));

        // The Fluent theme's shared editing menus - what a text box with the theme's style shows - set no style of their own,
        // so they take this one too.
        foreach (var key in new[] { "DefaultControlContextMenu", "DefaultPasswordBoxContextMenu" })
        {
            var shared = Assert.IsType<ContextMenu>(Application.Current.FindResource(key));
            Assert.Same(style, shared.Style);
        }

        return Task.CompletedTask;
    });

    [Fact]
    public Task TheToolbarsCopyAsMenu_ShowsItsItemsInTheTextFontOfTheWindow_NotInTheIconFontOfItsButton() => WpfTestHost.RunAsync(async () =>
    {
        // The owner's case: the Polish interface, a selection, "Kopiuj jako…" opened from the toolbar.
        await using var context = await UiTestContext.CreateAsync("pl");
        await context.ConnectAsync();
        var window = await OpenMainWindowAsync(context);
        window.SelectedListView!.ListControl.SelectAll();
        await UiTestSupport.WaitForIdleAsync();

        // The button draws glyphs: its font is the icon font at 16 (Ad.IconButton). The window shows its text in another
        // font, at the default size (no window sets a font): the size the menus take.
        var button = window.CopyAsButton;
        Assert.Equal(IconFont, button.FontFamily.Source);
        Assert.Equal(16d, button.FontSize);
        Assert.NotEqual(IconFont, window.FontFamily.Source);
        Assert.Equal(WindowTextSize, window.FontSize, 2);

        // Opened as the operator opens it: the click handler places the menu below the button.
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await UiTestSupport.WaitForIdleAsync();
        var menu = button.ContextMenu!;
        try
        {
            Assert.True(menu.IsOpen);
            Assert.Same(button, menu.PlacementTarget);
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.Contains(items, item => CommandMenu.GetId(item) == "copyAs.mail");
            await UiWait.UntilAsync(() => items.All(item => item.Header is string { Length: > 0 } && item.Command is not null), "the menu's items wired");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);

            AssertTextFontOf(window, menu, "the menu");
            Assert.Equal(window.FontWeight, menu.FontWeight);
            Assert.Equal(window.FontStyle, menu.FontStyle);
            foreach (var item in items)
            {
                var header = (string)item.Header;
                AssertTextFontOf(window, item, header);

                // What is drawn: the text elements of the item's header (an AccessText and its TextBlock).
                var texts = HeaderTexts(item).ToList();
                Assert.True(texts.Count > 0, $"'{header}' draws no text");
                foreach (var text in texts)
                {
                    AssertTextFontOf(window, text, $"the text of '{header}'");
                }
            }
        }
        finally
        {
            menu.IsOpen = false;
            await UiTestSupport.WaitForIdleAsync();
        }

        context.AssertHealthy();
    });

    [Fact]
    public Task EveryContextMenu_OfTheMainWindowAndItsToolWindows_ShowsTheTextFontOfItsWindow() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync();
        await context.ConnectAsync();

        // One change, so that the PowerShell history shows a script in its monospace box.
        var outcome = await context.Services.GetRequiredService<IChangeCoordinator>().ApplyAsync(
            new ChangeRequest([context.Company.GrazynaDabrowska], [new SetAttributeOperation(Attr.Department, "Finanse")], "Zmiana atrybutu"));
        Assert.Equal(ChangeOutcome.Executed, outcome);

        // The main window with a person selected (the values of the details pane are text boxes) and the connection
        // badge's drop-down built (it is created by the click).
        var main = await OpenMainWindowAsync(context);
        main.SelectedListView!.ListControl.SelectedItem = main.Shell.SelectedDocument!.Items[0];
        await UiWait.UntilAsync(() => main.DetailsContent.Visibility == Visibility.Visible, "details pane shown");
        main.ConnectionBadge.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await UiTestSupport.WaitForIdleAsync();
        main.ConnectionBadge.ContextMenu!.IsOpen = false;
        await UiTestSupport.WaitForIdleAsync();

        // The tree's menu is empty until it opens: a right-click fills it with the actions of the node under the pointer. Here
        // the domain's, with the submenu New among them, as a right-click on the domain's item fills it; the sweep then opens
        // the menu with them.
        var treeMenu = await FillTreeMenuAsync(main, main.Shell.Tree.DomainNode!);
        Assert.Contains(treeMenu, item => item.Items.OfType<MenuItem>().Any());

        // Tool windows: the session log, the PowerShell history and the Find window with results.
        var factory = context.Services.GetRequiredService<IDialogViewModelFactory>();
        var windows = context.Services.GetRequiredService<IWindowService>();
        var log = (SessionLogWindow)windows.CreateWindow(factory.CreateSessionLog());
        UiTestSupport.ShowOffScreen(log);
        await UiWait.InitializedAsync(log.Initialization);
        var history = (PowerShellHistoryWindow)windows.CreateWindow(factory.CreatePowerShellHistory());
        UiTestSupport.ShowOffScreen(history);
        await UiWait.InitializedAsync(history.Initialization);
        var find = factory.CreateFind(context.Company.EmployeesOu);
        var findWindow = (FindWindow)windows.CreateWindow(find);
        UiTestSupport.ShowOffScreen(findWindow);
        await UiWait.InitializedAsync(findWindow.Initialization);
        findWindow.NameBox.Text = "Kowalski";
        ControlHost.Press(findWindow.FindNowButton);
        await UiWait.UntilAsync(() => find.HasSearched && !find.Results.IsLoading && find.Results.Items.Count > 0, "search results");
        await UiTestSupport.WaitForIdleAsync();

        var sweep = new MenuSweep();
        foreach (var window in new Window[] { main, log, history, findWindow })
        {
            await sweep.CheckAsync(window);
        }

        // What the sweep found: the toolbar's drop-down on an icon button (its own font is the icon font), the connection
        // badge's drop-down, the tree's menu with the domain's actions, the lists' menus (set in markup and in code; the Find
        // window's with its default action in bold), the editing menu of the history's monospace script box (the Fluent
        // theme's shared menu) and the one of the details pane's distinguished name in the caption size (a box in
        // Ad.SelectableText: the menu WPF builds, a probe here).
        AssertChecked(sweep, main.CopyAsButton, MenuKind.Own, ownFont: true);
        AssertChecked(sweep, main.ConnectionBadge, MenuKind.Own);
        AssertChecked(sweep, main.NavigationTree, MenuKind.Own);
        AssertChecked(sweep, main.SelectedListView!.ListControl, MenuKind.Own);
        AssertChecked(sweep, log.EntriesList, MenuKind.Own);
        AssertChecked(sweep, findWindow.ResultsView.ListControl, MenuKind.Own);
        AssertChecked(sweep, history.ScriptBox, MenuKind.ThemeEditing, ownFont: true);
        AssertChecked(sweep, main.DetailsDnText, MenuKind.EditingProbe, ownFont: true);
        Assert.True(sweep.Checked.Count(host => host.Kind != MenuKind.Own) >= 5, "fewer than 5 text boxes were found");
        Assert.Equal([], sweep.Failures);
        context.AssertHealthy();
    });

    [Fact]
    public Task ThePowerShellWindow_ItsLinkMenuAndTheEditingMenuOfItsEditor_ShowTheTextFontOfTheWindow() => WpfTestHost.RunAsync(async () =>
    {
        var (context, _, _, window) = await PowerShellUiSupport.OpenAsync();
        await using var _c = context;

        // A distinguished name in the output is a link with a menu of its own, in a line of code (the monospace font).
        await PowerShellUiSupport.RunAsync(window, $"Write-Output '{context.Company.JanKowalski}'");
        window.Output.UpdateLayout();

        var sweep = new MenuSweep();
        await sweep.CheckAsync(window);

        var link = Assert.Single(sweep.Checked, host => host.Element is Hyperlink);
        Assert.True(link.HasOwnFont, "the link's line is not in a font of its own");
        Assert.Equal(((FontFamily)Application.Current.FindResource("Ad.Font.Mono")).Source, ((TextBlock)link.Target).FontFamily.Source);
        AssertChecked(sweep, window.Output, MenuKind.Own);
        AssertChecked(sweep, window.EditorControl.Box, MenuKind.ThemeEditing, ownFont: true);
        Assert.Equal([], sweep.Failures);
        context.AssertHealthy();
    });

    /// <summary>The size of a window's text: the default of the font size on a window (no window of the application sets one).</summary>
    private static double WindowTextSize => (double)Control.FontSizeProperty.GetMetadata(typeof(Window)).DefaultValue;

    private static async Task<MainWindow> OpenMainWindowAsync(UiTestContext context)
    {
        var window = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(window);
        await window.Shell.InitializeAsync();
        await window.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
        await UiTestSupport.WaitForIdleAsync();
        return window;
    }

    /// <summary>
    /// Fills the tree's menu as a right-click on <paramref name="node"/>'s item fills it: the menu's opening event, raised on the
    /// item, reaches the tree, whose handler puts the node's actions in the menu. Opening the menu (as the sweep does) raises no
    /// event; WPF raises it for a right-click or the menu key, with arguments only WPF can create.
    /// </summary>
    private static async Task<List<MenuItem>> FillTreeMenuAsync(MainWindow window, TreeNodeViewModel node)
    {
        TreeViewItem? Item() => UiWait.Descendants<TreeViewItem>(window.NavigationTree).FirstOrDefault(i => ReferenceEquals(i.DataContext, node));
        await UiWait.UntilAsync(() => Item() is not null, "the node's tree item realized");
        var item = Item()!;
        var opening = (ContextMenuEventArgs)Activator.CreateInstance(
            typeof(ContextMenuEventArgs), BindingFlags.Instance | BindingFlags.NonPublic, binder: null, args: [item, true], culture: null)!;
        Assert.Same(ContextMenuService.ContextMenuOpeningEvent, opening.RoutedEvent);
        item.RaiseEvent(opening);
        Assert.False(opening.Handled, "the tree's menu stays empty");
        return window.NavigationTree.ContextMenu.Items.OfType<MenuItem>().ToList();
    }

    private static bool IsFontProperty(DependencyProperty property) =>
        property == TextElement.FontFamilyProperty || property == TextElement.FontSizeProperty
        || property == TextElement.FontStyleProperty || property == TextElement.FontWeightProperty;

    private static object DynamicKey(Dictionary<DependencyProperty, Setter> setters, DependencyProperty property)
    {
        var setter = Assert.Single(setters, entry => entry.Key == property).Value;
        return Assert.IsType<DynamicResourceExtension>(setter.Value).ResourceKey;
    }

    /// <summary>The family and size of <paramref name="element"/>'s text are the window's - not the icon font.</summary>
    private static void AssertTextFontOf(Window window, DependencyObject element, string what)
    {
        var family = TextElement.GetFontFamily(element).Source;
        var size = TextElement.GetFontSize(element);
        Assert.False(family == IconFont, $"{what}: the icon font");
        Assert.True(family == window.FontFamily.Source, $"{what}: {family}, the window's text: {window.FontFamily.Source}");
        Assert.True(Math.Abs(size - window.FontSize) < 0.01, $"{what}: {size} px, the window's text: {window.FontSize} px");
    }

    /// <summary>The text elements that draw a menu item's header (the content of its header presenter).</summary>
    private static IEnumerable<FrameworkElement> HeaderTexts(MenuItem item) =>
        UiWait.Descendants<ContentPresenter>(item)
            .Where(presenter => Equals(presenter.Content, item.Header))
            .SelectMany(presenter => UiWait.Descendants<FrameworkElement>(presenter))
            .Where(element => element is TextBlock or AccessText);

    /// <summary>The sweep opened a menu of <paramref name="kind"/> on <paramref name="element"/>.</summary>
    private static void AssertChecked(MenuSweep sweep, DependencyObject element, MenuKind kind, bool ownFont = false)
    {
        var host = sweep.Checked.FirstOrDefault(h => ReferenceEquals(h.Element, element));
        Assert.True(host is not null, $"the sweep did not open a menu on {element}");
        Assert.True(host!.Kind == kind, $"{host.Name}: {host.Kind}, expected {kind}");
        if (ownFont)
        {
            // An element whose text has a font of its own: what its menu took before.
            Assert.True(host.HasOwnFont, $"{host.Name} has the window's font");
        }
    }

    /// <summary>Which menu the sweep opened on an element.</summary>
    private enum MenuKind
    {
        /// <summary>A menu of the application: set in markup or in code, or a button's drop-down.</summary>
        Own,

        /// <summary>
        /// The editing menu of a text box (also a combo box or a date picker) with the Fluent style: the theme's shared menu
        /// (DefaultControlContextMenu, or DefaultPasswordBoxContextMenu for a password box), set by the style as its ContextMenu.
        /// </summary>
        ThemeEditing,

        /// <summary>
        /// A probe in place of the editing menu WPF builds when it opens on a text box with no menu - a box whose style is not
        /// based on the theme's (Ad.SelectableText). WPF's menu asks for its style by the key of the context menu's type.
        /// </summary>
        EditingProbe,
    }

    /// <summary>A menu the sweep opened: the element it belongs to, the element it is placed on, whether that has a font of its own.</summary>
    private sealed record MenuHost(string Name, DependencyObject Element, UIElement Target, ContextMenu Menu, MenuKind Kind, bool HasOwnFont);

    /// <summary>
    /// Opens, one at a time, every context menu of a window's visible elements and of the links in their text, placed on its
    /// element as a right-click places it (a link's menu on the text that holds the link) - the Fluent theme's shared editing
    /// menu on every text box that shows it - and a probe on every visible text box without a menu (WPF builds the editing menu
    /// when it opens, with the same style); records each menu whose font - or the font of one of its items - is not the window's.
    /// </summary>
    private sealed class MenuSweep
    {
        public List<MenuHost> Checked { get; } = [];

        public List<string> Failures { get; } = [];

        public async Task CheckAsync(Window window)
        {
            foreach (var host in Hosts(window).ToList())
            {
                var menu = host.Menu;
                var placement = menu.ReadLocalValue(ContextMenu.PlacementTargetProperty);
                try
                {
                    menu.PlacementTarget = host.Target;
                    menu.IsOpen = true;
                    await UiTestSupport.WaitForIdleAsync(rounds: 1);
                    Checked.Add(host);
                    if (!menu.IsOpen)
                    {
                        Failures.Add($"{host.Name}: the menu did not open");
                        continue;
                    }

                    Record(window, host.Name, menu);
                    if (menu.FontWeight != window.FontWeight || menu.FontStyle != window.FontStyle)
                    {
                        Failures.Add($"{host.Name}: {menu.FontWeight} {menu.FontStyle}, the window's text: {window.FontWeight} {window.FontStyle}");
                    }

                    foreach (var item in MenuItems(menu))
                    {
                        Record(window, $"{host.Name} > {item.Header}", item);
                    }
                }
                finally
                {
                    menu.IsOpen = false;
                    if (placement == DependencyProperty.UnsetValue)
                    {
                        menu.ClearValue(ContextMenu.PlacementTargetProperty);
                    }
                    else if (placement is UIElement target)
                    {
                        menu.PlacementTarget = target;
                    }

                    await UiTestSupport.WaitForIdleAsync(rounds: 1);
                }
            }
        }

        private void Record(Window window, string what, DependencyObject element)
        {
            var family = TextElement.GetFontFamily(element).Source;
            var size = TextElement.GetFontSize(element);
            if (family != window.FontFamily.Source || Math.Abs(size - window.FontSize) >= 0.01)
            {
                Failures.Add($"{what}: {family} {size} px, the window's text: {window.FontFamily.Source} {window.FontSize} px");
            }
        }

        private static IEnumerable<MenuHost> Hosts(Window window)
        {
            foreach (var element in UiWait.Descendants<FrameworkElement>(window))
            {
                if (!element.IsVisible || !ContextMenuService.GetIsEnabled(element))
                {
                    continue;
                }

                var name = Describe(window, element);
                if (element.ContextMenu is { } menu)
                {
                    var kind = IsThemeEditingMenu(element, menu) ? MenuKind.ThemeEditing : MenuKind.Own;
                    yield return new MenuHost(kind == MenuKind.Own ? name : name + " (the theme's editing menu)", element, element, menu, kind, HasOwnFont(window, element));
                }
                else if (element is TextBoxBase or PasswordBox)
                {
                    yield return new MenuHost(name + " (editing menu)", element, element, Probe(), MenuKind.EditingProbe, HasOwnFont(window, element));
                }

                if (element is TextBlock block)
                {
                    foreach (var content in ContentElements(block))
                    {
                        if (content.ContextMenu is { } contentMenu && ContextMenuService.GetIsEnabled(content))
                        {
                            yield return new MenuHost($"{name} > {content.GetType().Name}", content, block, contentMenu, MenuKind.Own, HasOwnFont(window, block));
                        }
                    }
                }
            }
        }

        /// <summary>The links and spans in a text block (its logical children; a plain text has none).</summary>
        private static IEnumerable<FrameworkContentElement> ContentElements(DependencyObject parent)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<FrameworkContentElement>())
            {
                yield return child;
                foreach (var nested in ContentElements(child))
                {
                    yield return nested;
                }
            }
        }

        private static IEnumerable<MenuItem> MenuItems(ItemsControl menu)
        {
            foreach (var item in menu.Items.OfType<MenuItem>())
            {
                yield return item;
                foreach (var nested in MenuItems(item))
                {
                    yield return nested;
                }
            }
        }

        /// <summary>A menu in place of the editing menu WPF builds on a text box when it opens.</summary>
        private static ContextMenu Probe() => new() { Items = { new MenuItem { Header = "Probe" } } };

        /// <summary>
        /// The menu of a text-editing element is one of the Fluent theme's shared editing menus (the keys of its Fluent.xaml),
        /// found from the element as the style's DynamicResource finds it.
        /// </summary>
        private static bool IsThemeEditingMenu(FrameworkElement element, ContextMenu menu) =>
            element is TextBoxBase or PasswordBox or ComboBox or DatePicker
            && (ReferenceEquals(menu, element.TryFindResource("DefaultControlContextMenu"))
                || ReferenceEquals(menu, element.TryFindResource("DefaultPasswordBoxContextMenu")));

        private static bool HasOwnFont(Window window, DependencyObject element) =>
            TextElement.GetFontFamily(element).Source != window.FontFamily.Source
            || Math.Abs(TextElement.GetFontSize(element) - window.FontSize) >= 0.01;

        private static string Describe(Window window, FrameworkElement element) =>
            $"{window.GetType().Name}: {element.GetType().Name}{(element.Name.Length > 0 ? " " + element.Name : string.Empty)}";
    }
}
