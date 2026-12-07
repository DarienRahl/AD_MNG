using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Cards;
using AdMng.App.Connections;
using AdMng.App.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests;

/// <summary>
/// <em>Find card owner</em> through the real window over the fake directory with the card schema (design note
/// docs/dev/phase3-card-lookup.md L1–L14, section 8, unit 4): the shell command opens the window over its main window with the
/// focus in the scan box, a reader line looks up the owner wherever the focus is and presses nothing, the result cards, the
/// empty state and the history render in light, dark and High Contrast without a binding error, Tab reaches the buttons of every
/// result card, <em>Copy</em> ▾ opens the menu of its own card and keeps the keyboard there, the summary is an assertive live
/// region, <em>Show in the tree</em> brings the main window to the front, and the guard's side effect: with only the lookup open,
/// a fast run ended by Enter in a password box of another window is stopped. A walk and a lookup open together are
/// <see cref="CardScanInputTests"/>.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class CardOwnerWindowTests
{
    private const string CardA = "04A1B2C3";
    private const string CardB = "0DD4E5F6";

    [Fact]
    public Task TheCommand_OpensTheWindowOverItsMainWindow_OnePerConnection_WithTheFocusInTheScanBox_AndAScanFindsTheOwner() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        context.Directory.Session.SetValues(context.Company.JanKowalski, Attr.SerialNumber, CardA);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        try
        {
            // Tools: Find card owner… right after PowerShell…, with Ctrl+Shift+K (L1).
            var menu = MenuIds(main);
            Assert.Equal(menu.IndexOf("tools.powershell") + 1, menu.IndexOf("tools.cardOwner"));
            Assert.Equal("Ctrl+Shift+K", main.Shell.CommandDescriptors.Single(d => d.Id == "tools.cardOwner").Shortcut);

            Assert.True(main.Shell.ShowCardOwnerCommand.CanExecute(null));
            await main.Shell.ShowCardOwnerCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => Application.Current.Windows.OfType<CardOwnerWindow>().Any(w => w.IsVisible), "the lookup window");
            var window = Application.Current.Windows.OfType<CardOwnerWindow>().Single();
            window.Left = -10000;
            window.Top = -10000;
            await UiWait.InitializedAsync(window.Initialization);
            await UiTestSupport.WaitForIdleAsync();

            // Over this connection's main window, in its chrome; the window is a card window of the keyboard and its own view.
            Assert.Same(main, window.Owner);
            Assert.True(ConnectionChrome.BelongsTo(window, context.Connection.Id));
            Assert.Equal("Find card owner", window.ViewModel.WindowTitle);
            Assert.Same(window.ViewModel, CardScanInput.GetTarget(window));
            var input = Assert.IsType<CardScanInput>(CardScanInput.Of(window));
            Assert.Same(window, input.View);
            Assert.True(CardScanGuard.IsHooked);
            Assert.Contains(input, CardScanGuard.Windows);
            Assert.Same(context.Services.GetRequiredService<CardServices>().Feedback, window.ViewModel.Feedback);
            await UiWait.UntilAsync(() => ReferenceEquals(FocusManager.GetFocusedElement(FocusManager.GetFocusScope(window.ScanBox)), window.ScanBox), "the focus in the scan box");
            Assert.Equal("Looking up cards in serialNumber (contoso.test)", window.ViewModel.Status.Current.Message);

            // One window per connection window: the command again activates it.
            await main.Shell.ShowCardOwnerCommand.ExecuteAsync(null);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(window, Assert.Single(Application.Current.Windows.OfType<CardOwnerWindow>()));

            // A line at reader speed, ended with Enter: Jan's result card, the box emptied, the history.
            Scan(window.ScanBox, CardA);
            await UiWait.UntilAsync(() => window.ViewModel.Results.Count == 1, "Jan's result card");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(string.Empty, window.ScanBox.Text);
            var jan = window.ViewModel.Results[0];
            Assert.Equal("Jan Kowalski", jan.Name);
            Assert.Same(jan, window.ResultsList.SelectedItem);
            var card = Card(window, jan);
            Assert.Equal("Jan Kowalski", Named<TextBlock>(card, "OwnerNameText").Text);
            Assert.Equal(jan.CardLine, Named<TextBlock>(card, "CardLineText").Text);
            Assert.Equal(Visibility.Visible, window.HistoryPanel.Visibility);
            Assert.Single(window.HistoryList.Items);
            Assert.Equal(Visibility.Collapsed, window.OwnerEmptyState.Visibility);
            context.AssertHealthy();
        }
        finally
        {
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task AReaderLine_WithTheFocusOnAResultButton_IsLookedUp_AndPressesNothing_AnIsolatedSpaceStillPresses() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        var company = context.Company;
        context.Directory.Session.SetValues(company.JanKowalski, Attr.SerialNumber, CardA);
        context.Directory.Session.SetValues(company.LukaszWisniewski, Attr.SerialNumber, CardB);
        await context.ConnectAsync();
        var window = await OpenAsync(context);
        var lookup = window.ViewModel;
        using var keyboard = new SimulatedKeyboard();
        try
        {
            await ActivateAsync(window);
            await FocusAsync(window.ScanBox);
            Assert.True(keyboard.Line(CardA).Handled);
            await UiWait.UntilAsync(() => lookup.Results.Count == 1 && lookup.Results[0].Name == "Jan Kowalski", "Jan's result card");
            await UiTestSupport.WaitForIdleAsync();

            // Open properties of Jan's card has the focus: the reader's characters go to the scan box, its Space presses nothing,
            // its Enter ends the line - Łukasz is looked up and no property sheet opens.
            keyboard.Wait(2_000);
            await FocusAsync(Named<Button>(Card(window, lookup.Results[0]), "OpenPropertiesButton"));
            Assert.True(keyboard.Line("0D D4 E5 F6").Handled);
            await UiWait.UntilAsync(() => lookup.Results.Count == 1 && lookup.Results[0].Name == "Łukasz Wiśniewski", "Łukasz's result card");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Empty(Application.Current.Windows.OfType<PropertiesWindow>());
            Assert.Equal(2, lookup.History.Count);
            Assert.Equal(string.Empty, window.ScanBox.Text);

            // An isolated Space on a focused button still presses it: Clear empties the history.
            keyboard.Wait(2_000);
            await FocusAsync(window.ClearHistoryButton);
            Assert.False(keyboard.Press(Key.Space).Handled);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Empty(lookup.History);

            // Down in the scan box moves the selected result card; Alt+Enter opens the selected one (L9). The key binding's command is
            // run here: a key gesture reads the real modifier keys, which a simulated key does not hold (only the guard sees its
            // modifiers), so this proves the binding, its command and its target - the selected card - not the key's way through
            // the window's keyboard behaviour (which leaves every key with Alt alone).
            keyboard.Wait(2_000);
            context.Directory.Session.SetValues(company.JanKowalski, Attr.SerialNumber, CardB);
            await FocusAsync(window.ScanBox);
            keyboard.Line(CardB);
            await UiWait.UntilAsync(() => lookup.Results.Count == 2, "two result cards");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(lookup.Results[0], lookup.SelectedResult);
            await FocusAsync(window.ScanBox);
            Assert.True(keyboard.Press(Key.Down).Handled);
            Assert.Same(lookup.Results[1], lookup.SelectedResult);
            var open = window.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.Enter && k.Modifiers == ModifierKeys.Alt);
            Assert.Same(lookup.OpenPropertiesCommand, open.Command);
            open.Command.Execute(open.CommandParameter);
            await UiWait.UntilAsync(() => Application.Current.Windows.OfType<PropertiesWindow>().Any(), "the property sheet");
            var sheet = Application.Current.Windows.OfType<PropertiesWindow>().Single();
            sheet.Left = -10000;
            sheet.Top = -10000;
            await UiWait.InitializedAsync(sheet.Initialization);
            Assert.True(sheet.ViewModel.Shows(lookup.Results[1].DistinguishedName));
            context.AssertHealthy();
        }
        finally
        {
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// Every part of the window in one theme: two result cards (one with a photo, pills, the attention note of several owners), a
    /// contact, the empty state with <em>What was searched</em>, a line that is no card number, the history and the settings pane
    /// with the <em>Find card owner</em> section - no exception and no binding error (High Contrast is the Fluent contrast
    /// dictionary over the window, as the walk's test does).
    /// </summary>
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public Task TheResultCards_TheEmptyState_TheHistory_AndTheSettingsPane_RenderInLightDarkAndHighContrast(string theme) => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        var company = context.Company;
        context.Directory.Session.SetValues(company.JanKowalski, Attr.SerialNumber, CardA);
        context.Directory.Session.SetValues(company.JanKowalski, Attr.ThumbnailPhoto, MessageImageSamples.Png(8, 8));
        context.Directory.Session.SetValues(company.ZbigniewKazmierczak, Attr.SerialNumber, "04:a1:b2:c3");
        var contact = context.Directory.AddContact("Zofia", "Kontaktowa", company.ItOu);
        context.Directory.Session.SetValues(contact, Attr.SerialNumber, CardB);
        await context.ConnectAsync();
        var themes = context.Services.GetRequiredService<IThemeService>();
        themes.Apply(theme == "Dark" ? ThemePreference.Dark : ThemePreference.Light);
        var window = await OpenAsync(context);
        var lookup = window.ViewModel;
        try
        {
            if (theme == "HC")
            {
                window.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Resources/Theme/HC.xaml", UriKind.Absolute),
                });
            }

            // Two owners: the attention note, the pills, Jan's photo, Zbigniew's picture of a disabled account.
            Scan(window.ScanBox, CardA);
            await UiWait.UntilAsync(() => lookup.Results.Count == 2, "two owners");
            await lookup.PhotoRead.WaitAsync(TimeSpan.FromSeconds(30));
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, window.SeveralOwnersNoteHost.Visibility);
            var jan = lookup.Results.Single(r => r.Name == "Jan Kowalski");
            Assert.NotNull(jan.Photo);
            Assert.Equal(Visibility.Visible, Named<Image>(Card(window, jan), "PhotoImage").Visibility);
            Assert.NotEmpty(UiWait.Descendants<StatusPill>(Card(window, jan)));
            var zbigniew = lookup.Results.Single(r => r.Name != "Jan Kowalski");
            Assert.Equal(Visibility.Visible, Named<ObjectIconView>(Card(window, zbigniew), "KindIcon").Visibility);

            // A contact: its pill, Assign a new card… off with its reason.
            Scan(window.ScanBox, CardB);
            await UiWait.UntilAsync(() => lookup.Results.Count == 1 && lookup.Results[0].IsContact, "the contact");
            await ShowAsync(window);
            Assert.False(Named<Button>(Card(window, lookup.Results[0]), "AssignNewCardButton").IsEnabled);

            // No owner: the empty state with its action and What was searched.
            Scan(window.ScanBox, "0A0B0C0D");
            await UiWait.UntilAsync(() => lookup.IsEmpty, "no owner");
            window.WhatWasSearchedExpander.IsExpanded = true;
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, window.OwnerEmptyState.Visibility);
            Assert.Equal(lookup.EmptyText, window.OwnerEmptyState.Message);
            Assert.Equal(Visibility.Visible, window.WhatWasSearchedExpander.Visibility);
            Assert.Equal(Visibility.Collapsed, window.ResultsList.Visibility);

            // Not a card number: the error note; the history keeps every line.
            Scan(window.ScanBox, "Łódź");
            await UiWait.UntilAsync(() => lookup.Note is not null, "the rejection");
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, window.NoteHost.Visibility);
            Assert.Equal(Visibility.Collapsed, window.OwnerEmptyState.Visibility);
            Assert.Equal(4, window.HistoryList.Items.Count);

            // The settings pane over the window, with the Find card owner section of the walk's view.
            lookup.OpenSettingsCommand.Execute(null);
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, window.SettingsPanel.Visibility);
            Assert.False(window.LookupPanel.IsEnabled);
            var pane = Assert.Single(UiWait.Descendants<CardSettingsView>(window));
            Assert.Equal(Visibility.Visible, pane.LookupSection.Visibility);
            Assert.Same(lookup.SettingsPane!.LookupChoices, pane.LookupAttribute1Box.ItemsSource);
            Assert.Same(lookup.SettingsPane.LookupChoices, pane.LookupAttribute2Box.ItemsSource);
            Assert.Equal("Also look in – first attribute", AutomationProperties.GetName(pane.LookupAttribute1Box));
            Assert.Equal("Also look in – second attribute", AutomationProperties.GetName(pane.LookupAttribute2Box));
            lookup.CancelSettingsCommand.Execute(null);
            await ShowAsync(window);
            Assert.Equal(Visibility.Collapsed, window.SettingsPanel.Visibility);
            Assert.True(window.LookupPanel.IsEnabled);
            context.AssertHealthy();
        }
        finally
        {
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            themes.Apply(ThemePreference.System);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task TheSummary_IsAnAssertiveLiveRegion_TheReadyNoteAPoliteOne_AndBothAreAnnounced() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        context.Directory.Session.SetValues(context.Company.JanKowalski, Attr.SerialNumber, CardA);
        await context.ConnectAsync();
        var window = await OpenAsync(context);
        var lookup = window.ViewModel;
        var other = new Window { Title = "Another window", Width = 200, Height = 100 };
        try
        {
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(window.AnnouncementText));
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(window.ReadyNoteText));
            Assert.Equal(lookup.GuardNote, window.ReadyNoteHost.ToolTip);
            var told = new List<FrameworkElement>();
            window.Announced += (_, region) => told.Add(region);

            // Activated: ready, announced; the focus in the scan box.
            await ActivateAsync(window);
            await UiWait.UntilAsync(() => lookup.HasKeyboard && told.Any(r => r.Name == "ReadyNoteText"), "the ready note is announced");
            Assert.Equal("Ready – scan a card", window.ReadyNoteText.Text);
            await UiWait.UntilAsync(() => window.ScanBox.IsKeyboardFocused, "the focus in the scan box");

            // A scan: the one-sentence summary is announced, assertive.
            told.Clear();
            Scan(window.ScanBox, CardA);
            await UiWait.UntilAsync(() => told.Any(r => r.Name == "AnnouncementText"), "the summary is announced");
            Assert.Equal("Jan Kowalski – Enabled", window.AnnouncementText.Text);
            Assert.Same(window.AnnouncementText, window.LastAnnounced);

            // Another window takes the keyboard: paused, said politely.
            told.Clear();
            UiTestSupport.ShowOffScreen(other);
            await ActivateAsync(other);
            await UiWait.UntilAsync(() => !lookup.HasKeyboard && told.Any(r => r.Name == "ReadyNoteText"), "the paused note is announced");
            Assert.Equal("Paused – this window does not have the keyboard", window.ReadyNoteText.Text);
            context.AssertHealthy();
        }
        finally
        {
            other.Close();
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task ShowInTheTree_BringsTheMainWindowToTheFront_AndSelectsThePersonInItsList() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        context.Directory.Session.SetValues(context.Company.JanKowalski, Attr.SerialNumber, CardA);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        try
        {
            await main.Shell.ShowCardOwnerCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => Application.Current.Windows.OfType<CardOwnerWindow>().Any(w => w.IsVisible), "the lookup window");
            var window = Application.Current.Windows.OfType<CardOwnerWindow>().Single();
            window.Left = -10000;
            window.Top = -10000;
            await UiWait.InitializedAsync(window.Initialization);
            Scan(window.ScanBox, CardA);
            await UiWait.UntilAsync(() => window.ViewModel.Results.Count == 1, "Jan's result card");
            await UiTestSupport.WaitForIdleAsync();

            // The lookup has the keyboard (its owner, the main window, is behind it); Show in the tree as the operator clicks it.
            await ActivateAsync(window);
            Assert.False(main.IsActive);
            var button = Named<Button>(Card(window, window.ViewModel.Results[0]), "ShowInTreeButton");
            var invoke = (IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!;
            invoke.Invoke();

            // The main window of this connection is restored, comes to the front and selects Jan in his container's list.
            await UiWait.UntilAsync(() => main.IsActive, "the main window comes to the front");
            await UiWait.UntilAsync(
                () => main.Shell.SelectedDocument is { IsFullyLoaded: true } list && list.SelectedItem?.Dn is { } dn
                    && string.Equals(dn, context.Company.JanKowalski, StringComparison.OrdinalIgnoreCase),
                "Jan selected in the IT list");
            context.AssertHealthy();
        }
        finally
        {
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// The guard's side effect, said openly (L3): while the lookup is the only card window open, a run of 8 characters at 10 ms
    /// and Enter into a password box of another window - a password manager's auto-type - is stopped (its Enter presses no default
    /// button) and the lookup says where it went, with the attention tone.
    /// </summary>
    [Fact]
    public Task TheGuard_WithOnlyTheLookupOpen_StopsAFastRunEndedByEnterInAPasswordBox_AndTheLookupSaysSo() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        var window = await OpenAsync(context);
        var lookup = window.ViewModel;
        var tones = Assert.IsType<ScanFeedback>(context.Services.GetRequiredService<CardServices>().Feedback);
        var played = new List<ScanTone>();
        tones.Played += (_, tone) => played.Add(tone);
        var pressed = 0;
        var password = new PasswordBox();
        var ok = new Button { Content = "OK", IsDefault = true };
        ok.Click += (_, _) => pressed++;
        var other = new Window { Title = "Sign in", Width = 300, Height = 120, Content = new StackPanel { Children = { password, ok } } };
        using var keyboard = new SimulatedKeyboard();
        try
        {
            Assert.True(CardScanGuard.IsHooked);
            Assert.Same(window, Assert.Single(CardScanGuard.Windows).Window);
            UiTestSupport.ShowOffScreen(other);
            await ActivateAsync(other);
            await FocusAsync(password);
            keyboard.Chars("Haslo202", gap: 10);
            keyboard.Wait(10);
            var enter = keyboard.Press(Key.Enter);

            Assert.True(enter.Handled);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(0, pressed);
            Assert.True(other.IsVisible);
            Assert.Equal(L.Cards.StrayOtherWindow, lookup.Note?.Key);
            Assert.Contains("Sign in", lookup.Note!.Text, StringComparison.Ordinal);
            Assert.EndsWith(Text(context, L.Cards.StrayPasswordField), lookup.Note.Text, StringComparison.Ordinal);
            Assert.Equal(ScanTone.Attention, played[^1]);
            await UiWait.UntilAsync(() => window.IsActive, "the lookup window comes to the front");
            Assert.Empty(lookup.History);
            context.AssertHealthy();
        }
        finally
        {
            other.Close();
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// The result cards are no list of one Tab stop (a list box is one by default, KeyboardNavigation.TabNavigation Once): Tab
    /// goes from the selected card through its buttons - Open properties, Show in the tree, Copy ▾ - and on to the next card and
    /// its buttons; Space on a focused Copy ▾ opens its menu, which keeps the keyboard; Down on a result card selects the next one
    /// (L9, D4: an isolated Space still presses a focused button).
    /// </summary>
    [Fact]
    public Task Tab_GoesThroughTheButtonsOfEveryResultCard_SpaceOnCopyOpensItsMenu_AndDownSelectsTheNextCard() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        var company = context.Company;
        context.Directory.Session.SetValues(company.JanKowalski, Attr.SerialNumber, CardA);
        context.Directory.Session.SetValues(company.LukaszWisniewski, Attr.SerialNumber, CardA);
        await context.ConnectAsync();
        var window = await OpenAsync(context);
        var lookup = window.ViewModel;
        using var keyboard = new SimulatedKeyboard();
        ContextMenu? menu = null;
        try
        {
            Assert.Equal(KeyboardNavigationMode.Continue, KeyboardNavigation.GetTabNavigation(window.ResultsList));
            await ActivateAsync(window);
            await FocusAsync(window.ScanBox);
            Assert.True(keyboard.Line(CardA).Handled);
            await UiWait.UntilAsync(() => lookup.Results.Count == 2, "two owners");
            await UiTestSupport.WaitForIdleAsync();
            var (first, second) = (lookup.Results[0], lookup.Results[1]);
            Assert.Same(first, lookup.SelectedResult);

            // From the selected card, Tab reaches its buttons in turn.
            var firstCard = Card(window, first);
            await FocusAsync(firstCard);
            Assert.Same(Named<Button>(firstCard, "OpenPropertiesButton"), Tab());
            Assert.Same(Named<Button>(firstCard, "ShowInTreeButton"), Tab());
            var copy = Named<Button>(firstCard, "CopyButton");
            Assert.Same(copy, Tab());

            // Space on Copy ▾ presses it: its menu opens under it and keeps the keyboard - the scan box does not take it back.
            menu = copy.ContextMenu!;
            Assert.False(keyboard.Press(Key.Space).Handled);
            await UiWait.UntilAsync(() => menu.IsOpen && menu.IsKeyboardFocusWithin, "the copy menu with the keyboard");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(copy, menu.PlacementTarget);
            Assert.True(menu.IsKeyboardFocusWithin);
            Assert.False(window.ScanBox.IsKeyboardFocused);
            menu.IsOpen = false;
            await UiWait.UntilAsync(() => !menu.IsOpen, "the copy menu closed");

            // Tab goes on to the next card and its buttons: the list is not left after the first card.
            await FocusAsync(copy);
            var secondCard = Card(window, second);
            var secondOpen = Named<Button>(secondCard, "OpenPropertiesButton");
            for (var i = 0; i < 10 && !secondOpen.IsKeyboardFocused; i++)
            {
                Tab();
            }

            Assert.True(secondOpen.IsKeyboardFocused);

            // Down on a result card selects the next one, as in any list (Down in the scan box is the reader line test's).
            await FocusAsync(firstCard);
            keyboard.Press(Key.Down);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(second, lookup.SelectedResult);
            Assert.True(secondCard.IsKeyboardFocused);
            context.AssertHealthy();
        }
        finally
        {
            if (menu is not null)
            {
                menu.IsOpen = false;
            }

            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// <em>Copy</em> ▾ of a result card (L9): clicked, its menu opens under the button and keeps the keyboard (after any other
    /// click the scan box takes it back, CardScanInput), its items act on the card the menu belongs to - the second card here,
    /// not the selected first one -, and a reader line typed into the open menu goes to the scan box and is looked up, with no
    /// item of the menu run (D4 b).
    /// </summary>
    [Fact]
    public Task CopyOfAResultCard_OpensTheMenuOfItsOwnCard_WhichKeepsTheKeyboard_AndAReaderLineTypedIntoItIsLookedUp() => WpfTestHost.RunAsync(async () =>
    {
        var clipboard = new RecordingClipboard();
        await using var context = await UiTestContext.CreateAsync(
            configure: services => services.Replace(ServiceDescriptor.Singleton<IClipboardService>(clipboard)),
            schema: FakeSchema.Create(cards: true));
        var company = context.Company;
        context.Directory.Session.SetValues(company.JanKowalski, Attr.SerialNumber, CardA);
        context.Directory.Session.SetValues(company.LukaszWisniewski, Attr.SerialNumber, CardA);
        context.Directory.Session.SetValues(company.GrazynaDabrowska, Attr.SerialNumber, CardB);
        await context.ConnectAsync();
        var window = await OpenAsync(context);
        var lookup = window.ViewModel;
        using var keyboard = new SimulatedKeyboard();
        ContextMenu? menu = null;
        try
        {
            await ActivateAsync(window);
            await FocusAsync(window.ScanBox);
            Assert.True(keyboard.Line(CardA).Handled);
            await UiWait.UntilAsync(() => lookup.Results.Count == 2, "two owners");
            await UiTestSupport.WaitForIdleAsync();
            var (first, second) = (lookup.Results[0], lookup.Results[1]);
            Assert.Same(first, lookup.SelectedResult);

            // Copy ▾ of the second card, as the operator clicks it: the menu under it, with the keyboard.
            var copy = Named<Button>(Card(window, second), "CopyButton");
            menu = copy.ContextMenu!;
            Invoke(copy);
            await UiWait.UntilAsync(() => menu.IsOpen && menu.IsKeyboardFocusWithin, "the copy menu with the keyboard");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(copy, menu.PlacementTarget);
            Assert.True(menu.IsOpen);
            Assert.True(menu.IsKeyboardFocusWithin);
            Assert.False(window.ScanBox.IsKeyboardFocused);

            // Name, Logon name, Distinguished name, the card value - each of the card the menu belongs to.
            var items = menu.Items.OfType<MenuItem>().ToList();
            Assert.Equal(4, items.Count);
            Assert.Same(lookup.CopyNameCommand, items[0].Command);
            Assert.Same(lookup.CopyLoginCommand, items[1].Command);
            Assert.Same(lookup.CopyDnCommand, items[2].Command);
            Assert.Same(lookup.CopyCardValueCommand, items[3].Command);
            Assert.All(items, item => Assert.Same(second, item.CommandParameter));
            ((IInvokeProvider)new MenuItemAutomationPeer(items[0]).GetPattern(PatternInterface.Invoke)!).Invoke();
            await UiWait.UntilAsync(() => clipboard.Writes == 1, "the name on the clipboard");
            Assert.Equal(second.Name, clipboard.Text);
            await UiWait.UntilAsync(() => !menu.IsOpen, "the copy menu closed");

            // Open again: a reader line typed into the open menu goes to the scan box and is looked up; no item runs.
            keyboard.Wait(2_000);
            Invoke(copy);
            await UiWait.UntilAsync(() => menu.IsOpen && menu.IsKeyboardFocusWithin, "the copy menu again");
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(keyboard.Line(CardB).Handled);
            await UiWait.UntilAsync(
                () => lookup.Results.Count == 1
                    && string.Equals(lookup.Results[0].DistinguishedName, company.GrazynaDabrowska, StringComparison.OrdinalIgnoreCase),
                "Grażyna's result card");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(1, clipboard.Writes);
            Assert.Equal(2, lookup.History.Count);
            Assert.Equal(string.Empty, window.ScanBox.Text);
            context.AssertHealthy();
        }
        finally
        {
            if (menu is not null)
            {
                menu.IsOpen = false;
            }

            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>The lookup window of the connection, shown off-screen (not activated).</summary>
    internal static async Task<CardOwnerWindow> OpenAsync(UiTestContext context)
    {
        var lookup = context.Services.GetRequiredService<IDialogViewModelFactory>().CreateCardOwnerLookup();
        var window = (CardOwnerWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(lookup);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        await UiTestSupport.WaitForIdleAsync();
        return window;
    }

    /// <summary>The result card of <paramref name="result"/> (its container in the list).</summary>
    internal static FrameworkElement Card(CardOwnerWindow window, CardOwnerResultViewModel result)
    {
        window.ResultsList.UpdateLayout();
        return Assert.IsAssignableFrom<FrameworkElement>(window.ResultsList.ItemContainerGenerator.ContainerFromItem(result));
    }

    /// <summary>The element named <paramref name="name"/> in the visual tree of <paramref name="root"/>.</summary>
    internal static T Named<T>(DependencyObject root, string name)
        where T : FrameworkElement =>
        Assert.Single(UiWait.Descendants<T>(root), element => element.Name == name);

    /// <summary>A line at reader speed: every character a text input of its own at once, then Enter (D4).</summary>
    private static void Scan(TextBox box, string line)
    {
        foreach (var character in line)
        {
            var composition = new TextComposition(InputManager.Current, box, character.ToString());
            box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition) { RoutedEvent = TextCompositionManager.PreviewTextInputEvent });
        }

        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
    }

    /// <summary>Tab, as <see cref="KeyboardNavigation"/> moves it: the next tab stop after the element with the keyboard.</summary>
    private static FrameworkElement Tab()
    {
        var focused = Assert.IsAssignableFrom<UIElement>(Keyboard.FocusedElement);
        Assert.True(focused.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)), "Tab found no next element");
        return Assert.IsAssignableFrom<FrameworkElement>(Keyboard.FocusedElement);
    }

    /// <summary>A button pressed as the operator clicks it (UI Automation's invoke: a click, the focus left where it is).</summary>
    private static void Invoke(Button button) =>
        ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)!).Invoke();

    private static async Task ActivateAsync(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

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

    /// <summary>Lays the window out in the theme of the moment.</summary>
    private static async Task ShowAsync(Window window)
    {
        await UiTestSupport.WaitForIdleAsync();
        window.UpdateLayout();
    }

    private static List<string> MenuIds(DependencyObject root)
    {
        var ids = new List<string>();
        Collect(root);
        return ids;

        void Collect(object node)
        {
            if (node is not DependencyObject element)
            {
                return;
            }

            if (element is MenuItem item && CommandMenu.GetId(item) is { } id)
            {
                ids.Add(id);
            }

            foreach (var child in LogicalTreeHelper.GetChildren(element))
            {
                Collect(child);
            }
        }
    }

    private static string Text(UiTestContext context, string key) => context.Services.GetRequiredService<ILocalizer>()[key];

    /// <summary>The clipboard of the test: what was put on it last, and how often (nothing leaves the process).</summary>
    private sealed class RecordingClipboard : IClipboardService
    {
        public string? Text { get; private set; }

        public int Writes { get; private set; }

        public bool SetText(string text)
        {
            Text = text;
            Writes++;
            return true;
        }

        public bool SetSecret(string secret) => SetText(secret);
    }
}
