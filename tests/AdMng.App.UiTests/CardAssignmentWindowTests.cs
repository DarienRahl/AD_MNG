using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Cards;
using AdMng.App.Connections;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// <em>Assign cards…</em> through the real window over the fake directory with the card schema (design note
/// docs/dev/phase3-card-assignment.md, unit 4, first half): the shell command opens the batch editor in Cards mode over its
/// main window, the scan box has the focus, a line typed into it at reader speed and ended with Enter assigns the card, Ctrl+Z
/// undoes it, the typed entry reads with its own format, and every part of the step renders in light, dark and High Contrast
/// without a binding error. The keyboard behaviour of D4 and the guard of D5 through the input manager are
/// <see cref="CardScanInputTests"/>, the tones <see cref="ScanFeedbackTests"/> (unit 4b).
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class CardAssignmentWindowTests
{
    private const string CardA = "04A1B2C3";
    private const string CardB = "0DD4E5F6";

    [Fact]
    public Task TheCommand_OpensTheCardWindowOverItsMainWindow_TheScanBoxHasTheFocus_AScanAssigns_AndItsCtrlZBindingUndoesIt() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        BatchEditorWindow? window = null;
        try
        {
            // The IT unit, every row selected last one first: the people follow the list, not the clicks.
            await main.Shell.NavigateAsync(ListLocation.ForContainer(context.Company.ItOu));
            await UiWait.UntilAsync(() => main.Shell.SelectedDocument?.IsFullyLoaded == true, "the IT list");
            var document = main.Shell.SelectedDocument!;
            var rows = document.Items.ToList();
            Assert.Equal(2, rows.Count);
            var list = main.SelectedListView!.ListControl;
            list.SelectedItems.Clear();
            foreach (var row in Enumerable.Reverse(rows))
            {
                list.SelectedItems.Add(row);
            }

            await UiWait.UntilAsync(() => main.Shell.AssignCardsCommand.CanExecute(null), "the selection reaches the shell");

            // The Action menu and the list's context menu carry the command directly after the batch editor (D1).
            Assert.Contains(main.Shell.CommandDescriptors, d => d.Id == "object.assignCards");
            var menu = MenuIds(main);
            Assert.Equal(menu.IndexOf("object.batchEdit") + 1, menu.IndexOf("object.assignCards"));
            var contextMenu = MenuIds(list.ContextMenu);
            Assert.Equal(contextMenu.IndexOf("object.batchEdit") + 1, contextMenu.IndexOf("object.assignCards"));

            Assert.True(main.Shell.AssignCardsCommand.CanExecute(null));
            await main.Shell.AssignCardsCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => Application.Current.Windows.OfType<BatchEditorWindow>().Any(w => w.IsVisible && w.ViewModel.IsCardsMode), "the card window");
            window = Application.Current.Windows.OfType<BatchEditorWindow>().Single(w => w.ViewModel.IsCardsMode);
            await UiWait.InitializedAsync(window.Initialization);
            var walk = window.ViewModel.Cards!;
            await walk.IndexRead.WaitAsync(TimeSpan.FromSeconds(30));
            await UiTestSupport.WaitForIdleAsync();

            // Over this connection's main window, in its chrome; the people in list order; the walk's tones are the window's.
            Assert.Same(main, window.Owner);
            Assert.True(ConnectionChrome.BelongsTo(window, context.Connection.Id));
            Assert.Equal("Assign cards – 2 people", window.ViewModel.WindowTitle);
            Assert.Equal("Assign cards – 2 people – contoso.test", window.Title);
            Assert.Equal(rows.Select(r => r.Dn), walk.Request.DistinguishedNames);
            Assert.Same(context.Services.GetRequiredService<CardServices>().Feedback, walk.Feedback);
            Assert.Equal(Visibility.Visible, window.CardsEditPanel.Visibility);
            Assert.Equal(Visibility.Visible, window.ExportCardListButton.Visibility);
            var view = Assert.Single(UiWait.Descendants<CardWalkView>(window));
            Assert.Same(walk, view.Walk);
            Assert.True(walk.ArePeopleRead);
            await UiWait.UntilAsync(() => ReferenceEquals(FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.ScanBox)), view.ScanBox), "the focus in the scan box");

            // A line at reader speed, ended with Enter: the card goes to the current person, the box is emptied, the walk moves on.
            var first = Assert.IsType<CardPersonRowViewModel>(walk.CurrentRow);
            Assert.Equal(rows[0].Dn, first.DistinguishedName, ignoreCase: true);
            Scan(view.ScanBox, CardA);
            await UiWait.UntilAsync(() => first.HasScan, "the scan is assigned");
            Assert.Equal(CardA, first.Scan!.Value);
            Assert.False(first.Scan.IsTyped);
            Assert.Equal(string.Empty, view.ScanBox.Text);
            Assert.NotSame(first, walk.CurrentRow);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(Visibility.Visible, view.LastLinePanel.Visibility);
            Assert.Contains(CardA, view.LastLineText.Text, StringComparison.Ordinal);

            // Ctrl+Z is Undo last scan - a binding of the scan box itself (the key press through it is unit 4b's input test).
            var undo = view.ScanBox.InputBindings.OfType<KeyBinding>().Single(k => k.Key == Key.Z && k.Modifiers == ModifierKeys.Control);
            Assert.Same(walk.UndoLastScanCommand, undo.Command);
            Assert.True(undo.Command.CanExecute(undo.CommandParameter));
            undo.Command.Execute(undo.CommandParameter);
            await UiTestSupport.WaitForIdleAsync();
            Assert.False(first.HasScan);
            Assert.Same(first, walk.CurrentRow);
            Assert.Equal(Visibility.Collapsed, view.LastLinePanel.Visibility);

            // serialNumber, the remembered attribute, is used: no note about it (docs/dev/phase3-card-lookup.md T6).
            Assert.Null(walk.AttributeWarning);
            Assert.Equal(Visibility.Collapsed, view.AttributeWarningNote.Visibility);
            context.AssertHealthy();
        }
        finally
        {
            DropTheCards(window?.ViewModel.Cards);
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task TheTypedEntry_ReadsWithItsOwnFormat_AndALineAtReaderSpeed_IsRejectedThere() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [context.Company.JanKowalski, context.Company.LukaszWisniewski]);
        try
        {
            var jan = walk.Rows[0];
            walk.OpenTypedEntryCommand.Execute(null);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(Visibility.Visible, view.TypedEntryPanel.Visibility);
            Assert.Equal(Visibility.Collapsed, view.ScanPanel.Visibility);
            await UiWait.UntilAsync(() => ReferenceEquals(FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.TypedBox)), view.TypedBox), "the focus in the typed entry");

            // A line from the reader (all its characters at once) does not belong here (D4).
            Scan(view.TypedBox, CardA);
            await UiTestSupport.WaitForIdleAsync();
            Assert.False(jan.HasScan);
            Assert.True(walk.IsTypedEntryOpen);
            Assert.Equal(Text(context, Presentation.Localization.L.Cards.TypedFromReader), walk.Note?.Text);

            // The number printed on the card, typed by hand in the entry's own format (decimal by default): 77705923 is 04 A1 B2 C3.
            Assert.Equal(Core.Cards.CardInputEncoding.Decimal, walk.TypedEncoding);
            Assert.Equal(2, view.TypedEncodingBox.Items.Count);
            await TypeAsync(view.TypedBox, "77705923");
            await UiWait.UntilAsync(() => jan.HasScan, "the typed number is assigned");
            Assert.Equal(CardA, jan.Scan!.Value);
            Assert.True(jan.Scan.IsTyped);
            Assert.False(walk.IsTypedEntryOpen);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(Visibility.Visible, view.ScanPanel.Visibility);
            context.AssertHealthy();
        }
        finally
        {
            DropTheCards(walk);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// A change of the scan box that did not come key by key makes the line typed (D4), also when the box still holds as many
    /// timestamps as characters: a reader that sends no line end left eight characters at reader speed, and the operator
    /// pastes another number of the same length over all of them. The next line at reader speed is a scan again.
    /// </summary>
    [Fact]
    public Task ANumberPastedOverALineAtReaderSpeed_IsTyped_AndTheNextScanIsAScanAgain() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [context.Company.JanKowalski, context.Company.LukaszWisniewski]);
        try
        {
            var (jan, lukasz) = (walk.Rows[0], walk.Rows[1]);
            foreach (var character in CardA)
            {
                Input(view.ScanBox, character);
            }

            Assert.Equal(CardA.Length, view.ScanLine.TimedCount);
            view.ScanBox.SelectAll();
            view.ScanBox.SelectedText = CardB;
            Assert.Equal(CardB, view.ScanBox.Text);
            Enter(view.ScanBox);
            await UiWait.UntilAsync(() => jan.HasScan, "the pasted number is assigned");
            Assert.Equal(CardB, jan.Scan!.Value);
            Assert.True(jan.Scan.IsTyped);
            Assert.Contains("Typed by hand", jan.MarkerTexts);

            Scan(view.ScanBox, CardA);
            await UiWait.UntilAsync(() => lukasz.HasScan, "the card of Łukasz");
            Assert.Equal(CardA, lukasz.Scan!.Value);
            Assert.False(lukasz.Scan.IsTyped);
            context.AssertHealthy();
        }
        finally
        {
            DropTheCards(walk);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// The notes are live regions the view announces once the layout has run (D15), also when no screen reader listens (the
    /// view's <c>Announced</c>): the first note of a window - its host was collapsed and empty until then - announces the text
    /// of the note, assertive for a rejection, not its host; a late conflict announces its own text.
    /// </summary>
    [Fact]
    public Task TheFirstNoteOfAWindow_AndALateConflict_AnnounceTheirText() => WpfTestHost.RunAsync(async () =>
    {
        const string GrazynasCard = "0CC3D4E5";
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        var company = context.Company;
        var session = context.Directory.Session;
        session.SetValues(company.GrazynaDabrowska, Attr.SerialNumber, GrazynasCard);
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);

        // The read of the cards already assigned, (&(objectCategory=person)(serialNumber=*)), waits for the test, so a card
        // scanned meanwhile is checked late (D3).
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var hold = 1;
        session.BeforeOperation = operation =>
        {
            if (operation is { Kind: FakeOperationKind.Search, Search: { } search }
                && search.Filter.Contains("(serialNumber=*)", StringComparison.OrdinalIgnoreCase)
                && Interlocked.Exchange(ref hold, 0) == 1)
            {
                held.Set();
                release.Wait(TimeSpan.FromSeconds(60));
            }
        };
        BatchEditorWindow? window = null;
        CardAssignmentViewModel? walk = null;
        try
        {
            var editor = context.Services.GetRequiredService<IDialogViewModelFactory>()
                .CreateBatchEditor(new BatchEditorRequest([]) { Cards = new CardAssignmentRequest([company.JanKowalski, company.LukaszWisniewski]) });
            window = (BatchEditorWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(editor);
            UiTestSupport.ShowOffScreen(window);
            await UiWait.InitializedAsync(window.Initialization);
            walk = editor.Cards!;
            var cards = walk;
            await UiWait.UntilAsync(() => cards.ArePeopleRead && held.IsSet, "the people read, the cards being read");
            await UiTestSupport.WaitForIdleAsync();
            var view = Assert.Single(UiWait.Descendants<CardWalkView>(window));
            var told = new List<FrameworkElement>();
            view.Announced += (_, region) => told.Add(region);
            var jan = walk.Rows[0];

            // The first note of the window: a decimal number read in Hex mode is rejected.
            Assert.Null(walk.Note);
            Scan(view.ScanBox, "4294967295");
            await UiWait.UntilAsync(() => cards.Note is not null && told.Any(r => r.Name == "NoteText"), "the rejection is announced");
            var note = Assert.IsType<TextBlock>(told.First(r => r.Name == "NoteText"));
            Assert.True(note.IsDescendantOf(view.NoteHost));
            Assert.Equal(walk.Note!.Text, note.Text);
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(note));
            Assert.DoesNotContain(view.NoteHost, told);

            // Grażyna's card for Jan while the cards are read: Checking; when they arrive, the late conflict says its text.
            Scan(view.ScanBox, GrazynasCard);
            await UiWait.UntilAsync(() => jan.HasScan, "the card of Jan");
            Assert.Equal(CardRowState.Checking, jan.State);
            release.Set();
            await walk.IndexRead.WaitAsync(TimeSpan.FromSeconds(30));
            await UiWait.UntilAsync(() => cards.LateConflicts.Count == 1 && told.Any(r => r.Name == "ConflictText"), "the late conflict is announced");
            var conflict = Assert.IsType<TextBlock>(told.Single(r => r.Name == "ConflictText"));
            Assert.True(conflict.IsDescendantOf(view.LateConflictsList));
            Assert.Equal(Assert.Single(walk.LateConflicts).Text, conflict.Text);
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(conflict));
            Assert.NotNull(view.LastAnnounced);
            context.AssertHealthy();
        }
        finally
        {
            release.Set();
            session.BeforeOperation = null;
            DropTheCards(walk);
            window?.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// Every part of the step in one theme: the current person, a card In use with its details, the Replace question, a
    /// rejection with its offer, the typed entry, the check scan with its readings, the settings pane - no exception and no
    /// binding error (light and dark are the themes of the application; High Contrast is the Fluent contrast dictionary over
    /// the window, as the skeleton's test does).
    /// </summary>
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HC")]
    public Task TheCardStep_RendersEachOfItsParts_InLightDarkAndHighContrast(string theme) => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        var company = context.Company;
        context.Directory.Session.SetValues(company.MalgorzataWojcik, Attr.SerialNumber, "0A0B0C0D");
        context.Directory.Session.SetValues(company.GrazynaDabrowska, Attr.SerialNumber, "0CC3D4E5");
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var themes = context.Services.GetRequiredService<IThemeService>();
        themes.Apply(theme == "Dark" ? ThemePreference.Dark : ThemePreference.Light);
        var (window, walk, view) = await OpenAsync(context, [company.JanKowalski, company.LukaszWisniewski, company.MalgorzataWojcik]);
        try
        {
            if (theme == "HC")
            {
                window.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/PresentationFramework.Fluent;component/Resources/Theme/HC.xaml", UriKind.Absolute),
                });
            }

            var (jan, lukasz, malgorzata) = (walk.Rows[0], walk.Rows[1], walk.Rows[2]);
            Assert.Equal(CardRowState.HasCard, malgorzata.State);
            await ShowAsync(window);

            // Grażyna's card for Jan: In use, the error note; then a card for Łukasz; nobody waits any more.
            Scan(view.ScanBox, "0CC3D4E5");
            await UiWait.UntilAsync(() => jan.State == CardRowState.InUse, "the card in use");
            Scan(view.ScanBox, CardA);
            await UiWait.UntilAsync(() => lukasz.HasScan, "the card of Łukasz");
            Assert.Null(walk.CurrentRow);
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, view.NobodyCurrentText.Visibility);

            // Łukasz current again, another card: the Replace question with its two buttons; Keep.
            walk.MakeCurrentCommand.Execute(lukasz);
            Scan(view.ScanBox, CardB);
            await UiWait.UntilAsync(() => walk.Question is not null, "the Replace question");
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, view.QuestionHost.Visibility);
            walk.KeepCommand.Execute(null);

            // A decimal number read in Hex mode: the rejection with its offer; Jan's row selected: the holder of his card.
            Scan(view.ScanBox, "4294967295");
            await UiWait.UntilAsync(() => walk.Note is { Actions.Count: 1 }, "the rejection with its offer");
            walk.SelectedRow = jan;
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, view.NoteHost.Visibility);
            Assert.Equal(Visibility.Visible, view.DetailsPanel.Visibility);
            Assert.Equal(Visibility.Visible, view.OpenHolderButton.Visibility);

            // The typed entry, then the check scan with two equal reads and its readings, then the settings pane.
            walk.OpenTypedEntryCommand.Execute(null);
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, view.TypedEntryPanel.Visibility);
            walk.CloseTypedEntryCommand.Execute(null);
            walk.CheckReaderCommand.Execute(null);
            Scan(view.ScanBox, CardA);
            Scan(view.ScanBox, CardA);
            await UiWait.UntilAsync(() => walk.CheckScan is { Stage: CardCheckStage.Answer }, "the readings of the check");
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, view.CheckPanel.Visibility);
            Assert.Equal(Visibility.Collapsed, view.CurrentPersonPanel.Visibility);
            Assert.NotEmpty(view.ReadingsList.Items);
            walk.KeepMySettingsCommand.Execute(null);
            await walk.ConfirmCheckCommand.ExecuteAsync(null);
            walk.OpenSettingsCommand.Execute(null);
            await ShowAsync(window);
            Assert.Equal(Visibility.Visible, view.SettingsPanel.Visibility);
            Assert.False(view.WalkPanel.IsEnabled);
            Assert.Single(UiWait.Descendants<CardSettingsView>(view));
            walk.CancelSettingsCommand.Execute(null);
            await ShowAsync(window);
            Assert.Equal(Visibility.Collapsed, view.SettingsPanel.Visibility);
            context.AssertHealthy();
        }
        finally
        {
            DropTheCards(walk);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            themes.Apply(ThemePreference.System);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// A remembered card attribute the walk cannot use (docs/dev/phase3-card-lookup.md T6): the step says so in an attention
    /// note at the top of the walk – never a silent fallback to serialNumber – with no binding error.
    /// </summary>
    [Fact]
    public Task ARememberedAttributeThatCannotBeUsed_IsSaidInAnAttentionNoteOfTheStep() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await context.Services.GetRequiredService<ISettingsStore>().UpdateAsync(s =>
        {
            s.CardAssignment.Attribute = "numerKarty";
            s.CardAssignment.Confirm();
        });
        var (window, walk, view) = await OpenAsync(context, [context.Company.JanKowalski]);
        try
        {
            Assert.Equal(Attr.SerialNumber, walk.Attribute);
            Assert.Equal(Visibility.Visible, view.AttributeWarningNote.Visibility);
            Assert.Same(Application.Current.FindResource("Ad.Note.Attention"), view.AttributeWarningNote.Style);
            Assert.Equal(walk.AttributeWarning, view.AttributeWarningText.Text);
            Assert.Equal(
                "numerKarty cannot be used here: it is not in the schema of contoso.test. serialNumber is used instead – choose another attribute in Settings",
                view.AttributeWarningText.Text);
            context.AssertHealthy();
        }
        finally
        {
            DropTheCards(walk);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>The window in Cards mode over <paramref name="people"/>, shown off-screen, the people and their cards read.</summary>
    private static async Task<(BatchEditorWindow Window, CardAssignmentViewModel Walk, CardWalkView View)> OpenAsync(UiTestContext context, IReadOnlyList<string> people)
    {
        var editor = context.Services.GetRequiredService<IDialogViewModelFactory>()
            .CreateBatchEditor(new BatchEditorRequest([]) { Cards = new CardAssignmentRequest(people) });
        var window = (BatchEditorWindow)context.Services.GetRequiredService<IWindowService>().CreateWindow(editor);
        UiTestSupport.ShowOffScreen(window);
        await UiWait.InitializedAsync(window.Initialization);
        var walk = editor.Cards!;
        await walk.IndexRead.WaitAsync(TimeSpan.FromSeconds(30));
        await UiTestSupport.WaitForIdleAsync();
        Assert.Equal(BatchSourceMode.Cards, editor.Mode);
        Assert.Null(walk.CheckScan);
        return (window, walk, Assert.Single(UiWait.Descendants<CardWalkView>(window)));
    }

    /// <summary>The format is confirmed (D6): the walk starts without a check scan.</summary>
    private static Task ConfirmTheReaderAsync(UiTestContext context) =>
        context.Services.GetRequiredService<ISettingsStore>().UpdateAsync(s => s.CardAssignment.Confirm());

    /// <summary>A line at reader speed: every character a text input of its own at once, then Enter (D4).</summary>
    private static void Scan(TextBox box, string line)
    {
        foreach (var character in line)
        {
            Input(box, character);
        }

        Enter(box);
    }

    /// <summary>A line typed by hand: a pause between the characters longer than any scan gap, then Enter.</summary>
    private static async Task TypeAsync(TextBox box, string line)
    {
        foreach (var character in line)
        {
            Input(box, character);
            await Task.Delay(120);
        }

        Enter(box);
    }

    private static void Input(TextBox box, char character)
    {
        var composition = new TextComposition(InputManager.Current, box, character.ToString());
        box.RaiseEvent(new TextCompositionEventArgs(Keyboard.PrimaryDevice, composition) { RoutedEvent = TextCompositionManager.PreviewTextInputEvent });
    }

    private static void Enter(TextBox box) =>
        box.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(box)!, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    /// <summary>Lays the window out in the theme of the moment.</summary>
    private static async Task ShowAsync(Window window)
    {
        await UiTestSupport.WaitForIdleAsync();
        window.UpdateLayout();
    }

    /// <summary>No card is left to write, so closing the window asks nothing (D14).</summary>
    private static void DropTheCards(CardAssignmentViewModel? walk)
    {
        if (walk is null)
        {
            return;
        }

        foreach (var row in walk.Rows.Where(r => r.HasScan).ToList())
        {
            walk.RemoveCardCommand.Execute(row);
        }
    }

    private static string Text(UiTestContext context, string key) => context.Services.GetRequiredService<Presentation.Localization.ILocalizer>()[key];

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
