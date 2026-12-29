using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Cards;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Testing;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.App.UiTests;

/// <summary>
/// The keyboard of a card window and the process-wide guard (docs/dev/phase3-card-assignment.md D4, D5, unit 4b), through the
/// real windows over the fake directory with the card schema. A reader in keyboard emulation is simulated as Windows sends its
/// keys - to the element that has the keyboard focus, through the input manager, so the program's one input hook sees them first
/// (<see cref="SimulatedKeyboard"/>, on a clock the test moves: a line at reader speed is one on any runner). The windows are
/// activated and the element is focused for real, so a key the hook let through would really press the button, toggle the box
/// or open the row.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class CardScanInputTests
{
    [Fact]
    public Task ALineAtReaderSpeed_AimedAtAnyControlOfTheWindow_IsAssigned_TheSpaceStaysInTheLine_AndNothingIsPressed() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var company = context.Company;
        var (window, walk, view) = await OpenAsync(context,
            [company.JanKowalski, company.LukaszWisniewski, company.MalgorzataWojcik, company.GrazynaDabrowska, company.ZbigniewKazmierczak, company.PawelLewandowski]);
        var tones = Tones(context);
        using var keyboard = new SimulatedKeyboard();
        ContextMenu? menu = null;
        try
        {
            await ActivateAsync(window);
            var input = Assert.IsType<CardScanInput>(CardScanInput.Of(window));
            Assert.True(input.TakesLines);

            // The window's behaviour takes any card window of the keyboard (docs/dev/phase3-card-lookup.md L3): the walk is its
            // target and the card step its view.
            Assert.Same(walk, CardScanInput.GetTarget(window));
            Assert.Same(walk, input.Target);
            Assert.Same(view, Assert.IsAssignableFrom<ICardScanView>(input.View));
            Assert.True(CardScanGuard.IsHooked);
            Assert.Contains(input, CardScanGuard.Windows);
            var (jan, lukasz, malgorzata, grazyna, zbigniew, pawel) = (walk.Rows[0], walk.Rows[1], walk.Rows[2], walk.Rows[3], walk.Rows[4], walk.Rows[5]);
            var played = new List<ScanTone>();
            tones.Played += (_, tone) => played.Add(tone);

            // The footer's Close, outside the step: the characters go to the scan box, the Enter ends the line - the window stays.
            await FocusAsync(window.CloseButton);
            var enter = keyboard.Line("04 A1 B2 C3");
            Assert.True(enter.Handled);
            AssertAssigned(jan, "04 A1 B2 C3", "04A1B2C3");
            Assert.Equal(ScanTone.Accepted, view.Flashing);
            Assert.True(view.IsHighlighting);
            Assert.True(jan.IsHighlighted);
            Assert.Equal([ScanTone.Accepted], played);
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(window.IsVisible);
            Assert.Same(lukasz, walk.CurrentRow);
            Assert.True(view.ScanBox.IsKeyboardFocused);

            // The brief highlight of the row the Last line names (D3) ends: the step makes it brief.
            view.EndHighlight();
            Assert.False(jan.IsHighlighted);
            Assert.False(view.IsHighlighting);

            // Skip: its Space is not a press - nobody is skipped.
            keyboard.Wait(1_000);
            await FocusAsync(view.SkipButton);
            keyboard.Line("05 A1 B2 C3");
            AssertAssigned(lukasz, "05 A1 B2 C3", "05A1B2C3");
            await UiTestSupport.WaitForIdleAsync();
            Assert.DoesNotContain(walk.Rows, r => r.Skipped);
            Assert.Same(malgorzata, walk.CurrentRow);

            // The people list, a row selected that is not the next: neither its type-ahead nor its Enter (Make current) runs.
            keyboard.Wait(1_000);
            walk.SelectedRow = pawel;
            await UiTestSupport.WaitForIdleAsync();
            var container = Assert.IsType<ListViewItem>(view.PeopleList.ItemContainerGenerator.ContainerFromItem(pawel));
            await FocusAsync(container);
            keyboard.Line("06 A1 B2 C3");
            AssertAssigned(malgorzata, "06 A1 B2 C3", "06A1B2C3");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Same(pawel, walk.SelectedRow);
            Assert.Same(grazyna, walk.CurrentRow);

            // The footer's Preview: the editor stays on the Edit step.
            keyboard.Wait(1_000);
            Assert.True(window.PreviewButton.IsEnabled);
            await FocusAsync(window.PreviewButton);
            keyboard.Line("07 A1 B2 C3");
            AssertAssigned(grazyna, "07 A1 B2 C3", "07A1B2C3");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(BatchEditorStep.Edit, window.ViewModel.Step);

            // An open context menu of the window: no item of it is invoked.
            keyboard.Wait(1_000);
            var invoked = 0;
            var item = new MenuItem { Header = "Test item", Command = new RelayCommand(() => invoked++) };
            menu = new ContextMenu { PlacementTarget = view.PeopleList, Placement = PlacementMode.Bottom };
            menu.Items.Add(item);
            menu.IsOpen = true;
            await UiWait.UntilAsync(() => item.IsVisible, "the context menu");
            await FocusAsync(item);
            keyboard.Line("08 A1 B2 C3");
            AssertAssigned(zbigniew, "08 A1 B2 C3", "08A1B2C3");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(0, invoked);
            Assert.Same(pawel, walk.CurrentRow);
            menu.IsOpen = false;

            // An isolated Space on a focused button still presses it: Skip skips Paweł.
            keyboard.Wait(1_000);
            await FocusAsync(view.SkipButton);
            var space = keyboard.Press(Key.Space);
            Assert.False(space.Handled);
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(pawel.Skipped);
            Assert.Null(walk.CurrentRow);

            // A line that is rejected flashes in the error colour (the visual twin of the low tone).
            keyboard.Wait(1_000);
            await FocusAsync(view.ScanBox);
            keyboard.Line("4294967295");
            Assert.Equal(ScanTone.Rejected, view.Flashing);
            Assert.Equal(ScanTone.Rejected, played[^1]);
            Assert.True(window.IsVisible);
            context.AssertHealthy();
        }
        finally
        {
            if (menu is not null)
            {
                menu.IsOpen = false;
            }

            DropTheCards(walk);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task AReaderSuffix_IsDropped_ALaterTabIsNot_CtrlZ_UndoesTheLastScan_AndTheScanBoxTakesNoIme() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [context.Company.JanKowalski, context.Company.LukaszWisniewski]);
        using var keyboard = new SimulatedKeyboard();
        try
        {
            Assert.False(InputMethod.GetIsInputMethodEnabled(view.ScanBox));
            Assert.False(InputMethod.GetIsInputMethodEnabled(view.TypedBox));
            await ActivateAsync(window);
            var jan = walk.Rows[0];

            // Enter, then Tab 20 ms later (a reader set to end its lines with both): the Tab is dropped, the focus stays.
            await FocusAsync(view.ScanBox);
            Assert.True(keyboard.Line("04A1B2C3").Handled);
            keyboard.Wait(20);
            var suffix = keyboard.Press(Key.Tab);
            Assert.True(suffix.Handled);
            AssertAssigned(jan, "04A1B2C3", "04A1B2C3");
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(view.ScanBox.IsKeyboardFocused);

            // Ctrl+Z with the focus on the footer's Close: Undo last scan, before anything else sees it - the window stays.
            keyboard.Wait(1_000);
            await FocusAsync(window.CloseButton);
            var undo = keyboard.Press(Key.Z, ModifierKeys.Control);
            Assert.True(undo.Handled);
            Assert.False(jan.HasScan);
            Assert.Same(jan, walk.CurrentRow);
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(window.IsVisible);

            // A Tab with an empty box long after the last line end goes to the focused control (a keyboard user moves on).
            await FocusAsync(view.ScanBox);
            keyboard.Wait(400);
            var tab = keyboard.Press(Key.Tab);
            Assert.False(tab.Handled);
            context.AssertHealthy();
        }
        finally
        {
            DropTheCards(walk);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task OnThePreview_ALineWithExecuteFocused_ExecutesNothing_AndTheWindowSaysSo() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var company = context.Company;
        var (window, walk, view) = await OpenAsync(context, [company.JanKowalski, company.LukaszWisniewski]);
        var editor = window.ViewModel;
        var tones = Tones(context);
        var played = new List<ScanTone>();
        tones.Played += (_, tone) => played.Add(tone);
        var writes = 0;
        context.Directory.Session.BeforeOperation = operation =>
        {
            if (operation.Kind is FakeOperationKind.Modify)
            {
                Interlocked.Increment(ref writes);
            }
        };
        using var keyboard = new SimulatedKeyboard();
        try
        {
            await ActivateAsync(window);
            await FocusAsync(view.ScanBox);
            keyboard.Line("04A1B2C3");
            Assert.True(walk.Rows[0].HasScan);
            await editor.PreviewCommand.ExecuteAsync(null);
            await UiWait.UntilAsync(() => editor.Step == BatchEditorStep.Preview && editor.ExecuteCommand.CanExecute(null), "the preview");
            Assert.False(walk.IsShown);
            Assert.Null(walk.Note);
            Assert.Equal(Visibility.Collapsed, window.CardsStepNoteHost.Visibility);
            var input = CardScanInput.Of(window)!;
            Assert.False(input.TakesLines);

            // A line at reader speed while Execute has the focus: its Space presses nothing, its Enter is handled - nothing runs.
            keyboard.Wait(1_000);
            await FocusAsync(window.ExecuteButton);
            var enter = keyboard.Line("05 A1 B2 C3");
            Assert.True(enter.Handled);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(BatchEditorStep.Preview, editor.Step);
            Assert.Equal(0, Volatile.Read(ref writes));
            Assert.Empty(context.Directory.Session.GetValues(company.JanKowalski, Attr.SerialNumber));
            Assert.False(walk.Rows[1].HasScan);

            // The note says it on this step, as an assertive live region, with the attention tone.
            Assert.Equal(L.Cards.StrayOnPreview, walk.Note?.Key);
            Assert.Equal(Visibility.Visible, window.CardsStepNoteHost.Visibility);
            Assert.Equal(walk.Note!.Text, window.CardsStepNoteText.Text);
            Assert.Equal(AutomationLiveSetting.Assertive, AutomationProperties.GetLiveSetting(window.CardsStepNoteText));
            await UiWait.UntilAsync(() => window.CardsNoteAnnouncements > 0, "the note is announced");
            Assert.Equal(ScanTone.Attention, played[^1]);

            // Back: the note of the Preview does not come back with the step.
            editor.BackToEditCommand.Execute(null);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Null(walk.Note);
            Assert.Equal(Visibility.Collapsed, window.CardsStepNoteHost.Visibility);
            Assert.True(input.TakesLines);
            context.AssertHealthy();
        }
        finally
        {
            context.Directory.Session.BeforeOperation = null;
            DropTheCards(walk);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task WithTheSettingsOpen_AScansFieldsAreRestored_AndApplyIsNotPressed() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [context.Company.JanKowalski, context.Company.LukaszWisniewski]);
        using var keyboard = new SimulatedKeyboard();
        try
        {
            await ActivateAsync(window);
            walk.OpenSettingsCommand.Execute(null);
            await UiTestSupport.WaitForIdleAsync();
            var pane = Assert.Single(UiWait.Descendants<CardSettingsView>(view));
            var draft = walk.SettingsPane!;
            Assert.False(CardScanInput.Of(window)!.TakesLines);

            // A text field of the pane: the characters go in (the guard lets them), the Enter is handled and the field - and the
            // draft it is bound to - get back what they held.
            await FocusAsync(pane.PrefixBox);
            Assert.Equal(string.Empty, pane.PrefixBox.Text);
            keyboard.Chars("04A1B2C3");
            Assert.Equal("04A1B2C3", pane.PrefixBox.Text);
            keyboard.Wait(10);
            Assert.True(keyboard.Press(Key.Enter).Handled);
            Assert.Equal(string.Empty, pane.PrefixBox.Text);
            Assert.Equal(string.Empty, draft.Prefix);
            Assert.NotNull(BindingOperations.GetBindingExpression(pane.PrefixBox, TextBox.TextProperty));
            Assert.Equal(L.Cards.StrayNotReady, walk.Note?.Key);
            Assert.True(walk.IsSettingsOpen);

            // A list of the pane: its type-ahead moves the selection ("D…" names the other input), and the selection goes back.
            keyboard.Wait(1_000);
            var encoding = pane.InputEncodingBox.SelectedIndex;
            await FocusAsync(pane.InputEncodingBox);
            keyboard.Chars("DEADBEEF");
            Assert.NotEqual(encoding, pane.InputEncodingBox.SelectedIndex);
            keyboard.Wait(10);
            Assert.True(keyboard.Press(Key.Enter).Handled);
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(encoding, pane.InputEncodingBox.SelectedIndex);

            // Apply with the focus: the scan's Enter does not press it - the pane stays open with the draft as it was.
            keyboard.Wait(1_000);
            Assert.True(view.ApplySettingsButton.IsEnabled);
            await FocusAsync(view.ApplySettingsButton);
            Assert.True(keyboard.Line("0CC3D4E5").Handled);
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(walk.IsSettingsOpen);
            Assert.Same(draft, walk.SettingsPane);
            Assert.False(walk.Rows[0].HasScan);
            walk.CancelSettingsCommand.Execute(null);
            context.AssertHealthy();
        }
        finally
        {
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task TheGuard_AScanIntoAPropertySheetField_IsUndone_OkIsNotPressed_AndTheCardWindowComesToTheFront() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var company = context.Company;
        var (window, walk, _) = await OpenAsync(context, [company.JanKowalski, company.LukaszWisniewski]);
        var tones = Tones(context);
        var played = new List<ScanTone>();
        tones.Played += (_, tone) => played.Add(tone);
        var writes = 0;
        context.Directory.Session.BeforeOperation = operation =>
        {
            if (operation.Kind is FakeOperationKind.Modify)
            {
                Interlocked.Increment(ref writes);
            }
        };
        using var keyboard = new SimulatedKeyboard();
        TextBox? field = null;
        var before = string.Empty;
        try
        {
            var sheet = (PropertiesWindow)context.Services.GetRequiredService<IWindowService>()
                .CreateWindow(context.Services.GetRequiredService<IDialogViewModelFactory>().CreatePropertySheet(company.ZbigniewKazmierczak));
            UiTestSupport.ShowOffScreen(sheet);
            await UiWait.InitializedAsync(sheet.Initialization);
            await UiTestSupport.WaitForIdleAsync();
            field = UiWait.Descendants<TextBox>(sheet).First(t => t is { IsVisible: true, IsEnabled: true, IsReadOnly: false, Focusable: true }
                && t.TemplatedParent is not ComboBox);
            before = field.Text;

            await ActivateAsync(sheet);
            await FocusAsync(field);
            Assert.False(window.IsActive);
            keyboard.Chars("04A1B2C3");
            Assert.Contains("04A1B2C3", field.Text, StringComparison.Ordinal);
            keyboard.Wait(10);
            var enter = keyboard.Press(Key.Enter);

            // The line end is handled (OK, the default button, is not pressed) and the field gets back what it held.
            Assert.True(enter.Handled);
            Assert.Equal(before, field.Text);
            Assert.Null(CardScanGuard.OtherWindowRuns.Field);
            await UiWait.UntilAsync(() => window.IsActive, "the card window comes to the front");
            Assert.True(sheet.IsVisible);
            Assert.Equal(0, Volatile.Read(ref writes));

            // The card window says where the card went and that the field was restored, with the attention tone; no row changed.
            Assert.Equal(L.Cards.StrayOtherWindow, walk.Note?.Key);
            Assert.Contains(sheet.Title, walk.Note!.Text, StringComparison.Ordinal);
            Assert.EndsWith(Text(context, L.Cards.StrayRestored), walk.Note.Text, StringComparison.Ordinal);
            Assert.Equal(ScanTone.Attention, played[^1]);
            Assert.DoesNotContain(walk.Rows, r => r.HasScan);

            // A second line end of the reader right after the stopped one is dropped too.
            keyboard.Wait(1_000);
            await ActivateAsync(sheet);
            await FocusAsync(field);
            Assert.True(keyboard.Line("0DD4E5F6").Handled);
            keyboard.Wait(20);
            Assert.True(keyboard.Press(Key.Tab).Handled);
            Assert.Equal(before, field.Text);
            await UiWait.UntilAsync(() => window.IsActive, "the card window comes to the front again");
            Assert.True(sheet.IsVisible);
            Assert.Equal(0, Volatile.Read(ref writes));
            context.AssertHealthy();
        }
        finally
        {
            // A field left changed would make the sheet ask before it closes, and a test must never wait in that question.
            if (field is not null && field.Text != before)
            {
                field.Text = before;
            }

            context.Directory.Session.BeforeOperation = null;
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task TheGuard_AScanIntoTheMainList_OpensNoPropertySheet() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var company = context.Company;
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();
        await main.Shell.NavigateAsync(ListLocation.ForContainer(company.ItOu));
        await UiWait.UntilAsync(() => main.Shell.SelectedDocument?.IsFullyLoaded == true, "the IT list");
        var (window, walk, _) = await OpenAsync(context, [company.JanKowalski, company.LukaszWisniewski]);
        using var keyboard = new SimulatedKeyboard();
        try
        {
            var list = main.SelectedListView!.ListControl;
            list.SelectedIndex = 0;
            await UiTestSupport.WaitForIdleAsync();
            var container = Assert.IsType<ListViewItem>(list.ItemContainerGenerator.ContainerFromIndex(0));
            await ActivateAsync(main);
            await FocusAsync(container);

            var enter = keyboard.Line("04A1B2C3");

            Assert.True(enter.Handled);
            await UiWait.UntilAsync(() => window.IsActive, "the card window comes to the front");
            await UiTestSupport.WaitForIdleAsync();
            Assert.Empty(Application.Current.Windows.OfType<PropertiesWindow>());
            Assert.Equal(L.Cards.StrayOtherWindow, walk.Note?.Key);
            Assert.Contains(main.Title, walk.Note!.Text, StringComparison.Ordinal);
            Assert.EndsWith(Text(context, L.Cards.StrayListSelection), walk.Note.Text, StringComparison.Ordinal);
            context.AssertHealthy();
        }
        finally
        {
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task TheGuard_ForgetsARunThatEndedNoScan_AlsoTheRunOfAWindowThatClosed() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, _) = await OpenAsync(context, [context.Company.JanKowalski, context.Company.LukaszWisniewski]);
        var box = new TextBox { Text = "Kraków" };
        var other = new Window { Title = "Another window", Width = 200, Height = 100, Content = box };
        using var keyboard = new SimulatedKeyboard();
        try
        {
            UiTestSupport.ShowOffScreen(other);
            await ActivateAsync(other);
            await FocusAsync(box);

            // Characters at reader speed and no line end: the guard follows the run - its field and what the field held.
            keyboard.Chars("04A1");
            Assert.Contains("04A1", box.Text, StringComparison.Ordinal);
            Assert.Same(box, CardScanGuard.OtherWindowRuns.Field);
            Assert.Equal(4, CardScanGuard.OtherWindowRuns.Count);
            Assert.True(CardScanGuard.IsWaitingForExpiry);

            // The window closes: once the run can no longer end a scan, the guard lets go of it - of the field, its window and
            // the text it held.
            other.Close();
            var lifetime = StrayScanRuns.Lifetime(walk.Classifier);
            CardScanGuard.ExpireRuns(keyboard.Now + lifetime - 1);
            Assert.Same(box, CardScanGuard.OtherWindowRuns.Field);
            CardScanGuard.ExpireRuns(keyboard.Now + lifetime);
            Assert.Null(CardScanGuard.OtherWindowRuns.Field);
            Assert.Equal(0, CardScanGuard.OtherWindowRuns.Count);
            await UiTestSupport.WaitForIdleAsync();
            Assert.False(CardScanGuard.IsWaitingForExpiry);
            Assert.DoesNotContain(walk.Rows, r => r.HasScan);
            context.AssertHealthy();
        }
        finally
        {
            other.Close();
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task OpenHolder_LeavesTheKeyboardWithTheHoldersPropertySheet_AndTheWalkIsPaused() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        var company = context.Company;
        context.Directory.Session.SetValues(company.GrazynaDabrowska, Attr.SerialNumber, "0CC3D4E5");
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [company.JanKowalski, company.LukaszWisniewski]);
        using var keyboard = new SimulatedKeyboard();
        try
        {
            // Grażyna's card for Jan: In use; his row selected shows the holder and Open holder.
            await ActivateAsync(window);
            await FocusAsync(view.ScanBox);
            var jan = walk.Rows[0];
            keyboard.Line("0CC3D4E5");
            await UiWait.UntilAsync(() => jan.State == CardRowState.InUse, "the card in use");
            walk.SelectedRow = jan;
            await UiTestSupport.WaitForIdleAsync();
            Assert.Equal(Visibility.Visible, view.OpenHolderButton.Visibility);
            Assert.True(walk.HasKeyboard);

            // A click on Open holder, as the operator clicks (the Click event, then the command): the holder's sheet opens and
            // keeps the keyboard - the card window does not take it back after the click (D3).
            var invoke = (IInvokeProvider)new ButtonAutomationPeer(view.OpenHolderButton).GetPattern(PatternInterface.Invoke)!;
            invoke.Invoke();
            await UiWait.UntilAsync(() => Application.Current.Windows.OfType<PropertiesWindow>().Any(), "the holder's property sheet");
            var sheet = Application.Current.Windows.OfType<PropertiesWindow>().Single();
            sheet.Left = -10000;
            sheet.Top = -10000;
            await UiWait.InitializedAsync(sheet.Initialization);
            Assert.True(sheet.ViewModel.Shows(company.GrazynaDabrowska));
            await UiWait.UntilAsync(() => sheet.IsActive, "the holder's sheet has the keyboard");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(sheet.IsActive);
            Assert.False(window.IsActive);
            Assert.False(view.ScanBox.IsKeyboardFocused);

            // The walk is paused and says why.
            Assert.False(walk.HasKeyboard);
            Assert.Equal("Paused – this window does not have the keyboard", walk.ReadyText);
            context.AssertHealthy();
        }
        finally
        {
            DropTheCards(walk);
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task AnInputShownWhileAnotherWindowHasTheKeyboard_DoesNotBringTheCardWindowToTheFront() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [context.Company.JanKowalski, context.Company.LukaszWisniewski]);
        var box = new TextBox();
        var other = new Window { Title = "Another window", Width = 200, Height = 100, Content = box };
        try
        {
            await ActivateAsync(window);
            await UiWait.UntilAsync(() => view.ScanBox.IsKeyboardFocused, "the focus in the scan box");
            Assert.False(view.IsFocusWaitingForActivation);
            UiTestSupport.ShowOffScreen(other);
            await ActivateAsync(other);
            await FocusAsync(box);

            // The typed entry opens while the operator works in the other window: the entry gets the card window's logical focus,
            // the keyboard stays where it is.
            walk.OpenTypedEntryCommand.Execute(null);
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.Equal(Visibility.Visible, view.TypedEntryPanel.Visibility);
            Assert.True(other.IsActive);
            Assert.False(window.IsActive);
            Assert.True(box.IsKeyboardFocused);
            Assert.True(view.IsFocusWaitingForActivation);
            Assert.Same(view.TypedBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.TypedBox)));

            // Back in the card window: the keyboard is in the typed entry.
            await ActivateAsync(window);
            await UiWait.UntilAsync(() => view.TypedBox.IsKeyboardFocused, "the focus in the typed entry");
            Assert.False(view.IsFocusWaitingForActivation);
            context.AssertHealthy();
        }
        finally
        {
            other.Close();
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task TheReadyNote_FollowsTheActivationOfTheWindow_AndIsAnnounced() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [context.Company.JanKowalski, context.Company.LukaszWisniewski]);
        var other = new Window { Title = "Another window", Width = 200, Height = 100 };
        try
        {
            // Shown without the keyboard (the window is not active): the walk is paused and says why. Its focus did not activate
            // the window (on Windows focusing an element of an inactive window activates it): the scan box has the window's logical
            // focus, the keyboard focus waits for the activation.
            Assert.False(window.IsActive);
            Assert.False(walk.HasKeyboard);
            Assert.Equal("Paused – this window does not have the keyboard", walk.ReadyText);
            Assert.True(view.IsFocusWaitingForActivation);
            Assert.Same(view.ScanBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.ScanBox)));
            var told = new List<FrameworkElement>();
            view.Announced += (_, region) => told.Add(region);

            // Activated: ready, the scan box has the focus, the note is announced (polite).
            await ActivateAsync(window);
            await UiWait.UntilAsync(() => walk.HasKeyboard && told.Any(r => r.Name == "ReadyNoteText"), "the ready note is announced");
            Assert.Equal("Ready – scan the card of Jan Kowalski", walk.ReadyText);
            Assert.Equal(walk.ReadyText, view.ReadyNoteText.Text);
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(view.ReadyNoteText));
            await UiWait.UntilAsync(() => view.ScanBox.IsKeyboardFocused, "the focus in the scan box");
            Assert.False(view.IsFocusWaitingForActivation);

            // Another window takes the keyboard: paused again.
            told.Clear();
            UiTestSupport.ShowOffScreen(other);
            await ActivateAsync(other);
            await UiWait.UntilAsync(() => !walk.HasKeyboard && told.Any(r => r.Name == "ReadyNoteText"), "the paused note is announced");
            Assert.Equal("Paused – this window does not have the keyboard", walk.ReadyText);
            context.AssertHealthy();
        }
        finally
        {
            other.Close();
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task AReaderThatSendsNoLineEnd_IsReported_AndWithEndLinesAfterAPause_TheSilenceEndsTheLine() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [context.Company.JanKowalski, context.Company.LukaszWisniewski]);
        using var keyboard = new SimulatedKeyboard();
        try
        {
            await ActivateAsync(window);
            await FocusAsync(view.ScanBox);
            var input = CardScanInput.Of(window)!;
            var jan = walk.Rows[0];

            // Eight characters at reader speed and no line end: after 1 s of silence the note says so, the line is dropped.
            keyboard.Chars("04A1B2C3");
            Assert.True(input.IsWaitingForSilence);
            Assert.Equal("04A1B2C3", view.ScanBox.Text);
            input.CheckSilence(keyboard.Now + 999);
            Assert.Null(walk.Note);
            input.CheckSilence(keyboard.Now + 1_000);
            Assert.Equal(L.Cards.NoLineEnd, walk.Note?.Key);
            Assert.Equal(string.Empty, view.ScanBox.Text);
            Assert.False(jan.HasScan);

            // The note's offer: End lines after a pause - then 300 ms of silence end a line.
            var offer = Assert.Single(walk.Note!.Actions);
            offer.Command.Execute(offer.Parameter);
            await UiWait.UntilAsync(() => walk.EndLinesAfterPause, "the option is on");
            keyboard.Wait(2_000);
            keyboard.Chars("04A1B2C3");
            input.CheckSilence(keyboard.Now + 299);
            Assert.False(jan.HasScan);
            input.CheckSilence(keyboard.Now + 300);
            AssertAssigned(jan, "04A1B2C3", "04A1B2C3");
            Assert.Equal(string.Empty, view.ScanBox.Text);
            context.AssertHealthy();
        }
        finally
        {
            DropTheCards(walk);
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    [Fact]
    public Task TheGuard_IsOnWhileACardWindowIsOpen_AndLetsGoOfTheLastOneThatCloses() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        Assert.False(CardScanGuard.IsHooked);
        Assert.Empty(CardScanGuard.Windows);
        var (first, _, _) = await OpenAsync(context, [context.Company.JanKowalski]);
        var (second, _, _) = await OpenAsync(context, [context.Company.LukaszWisniewski]);
        try
        {
            Assert.True(CardScanGuard.IsHooked);
            Assert.Equal(2, CardScanGuard.Windows.Count);

            first.Close();
            await UiTestSupport.WaitForIdleAsync();
            Assert.True(CardScanGuard.IsHooked);
            Assert.Same(second, Assert.Single(CardScanGuard.Windows).Window);

            second.Close();
            await UiTestSupport.WaitForIdleAsync();
            Assert.False(CardScanGuard.IsHooked);
            Assert.Empty(CardScanGuard.Windows);
            Assert.Equal(0, CardScanGuard.OtherWindowRuns.Count);
            context.AssertHealthy();
        }
        finally
        {
            UiTestSupport.CloseAllWindows();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>
    /// Two kinds of card windows (docs/dev/phase3-card-lookup.md L3): with a walk and a lookup both open each takes its own lines,
    /// and a scan typed into another window of the program is stopped and reported by the card window activated last.
    /// </summary>
    [Fact]
    public Task AWalkAndALookup_BothOpen_EachTakeTheirOwnLines_AndAStrayGoesToTheOneActivatedLast() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(schema: FakeSchema.Create(cards: true));
        var company = context.Company;
        context.Directory.Session.SetValues(company.GrazynaDabrowska, Attr.SerialNumber, "0CC3D4E5");
        await context.ConnectAsync();
        await ConfirmTheReaderAsync(context);
        var (window, walk, view) = await OpenAsync(context, [company.JanKowalski, company.LukaszWisniewski]);
        var lookupWindow = await CardOwnerWindowTests.OpenAsync(context);
        var lookup = lookupWindow.ViewModel;
        var box = new TextBox { Text = "Kraków" };
        var other = new Window { Title = "Another window", Width = 200, Height = 100, Content = box };
        using var keyboard = new SimulatedKeyboard();
        try
        {
            Assert.Equal(2, CardScanGuard.Windows.Count);
            Assert.Same(lookup, CardScanInput.GetTarget(lookupWindow));
            Assert.Same(walk, CardScanInput.GetTarget(window));

            // The walk takes its line: Jan gets the card, the lookup looks nothing up.
            await ActivateAsync(window);
            await FocusAsync(view.ScanBox);
            keyboard.Line("04A1B2C3");
            AssertAssigned(walk.Rows[0], "04A1B2C3", "04A1B2C3");
            Assert.Empty(lookup.History);

            // The lookup takes its line: Grażyna is found, Łukasz gets no card.
            keyboard.Wait(1_000);
            await ActivateAsync(lookupWindow);
            await FocusAsync(lookupWindow.ScanBox);
            keyboard.Line("0CC3D4E5");
            await UiWait.UntilAsync(() => lookup.Results.Count == 1, "Grażyna's result card");
            Assert.Equal("Grażyna Dąbrowska", lookup.Results[0].Name);
            Assert.False(walk.Rows[1].HasScan);

            // A scan into another window after the lookup was activated last: the lookup says so, the walk does not.
            UiTestSupport.ShowOffScreen(other);
            keyboard.Wait(1_000);
            await ActivateAsync(other);
            await FocusAsync(box);
            Assert.True(keyboard.Line("0DD4E5F6").Handled);
            Assert.Equal(L.Cards.StrayOtherWindow, lookup.Note?.Key);
            Assert.Null(walk.Note);
            await UiWait.UntilAsync(() => lookupWindow.IsActive, "the lookup comes to the front");

            // The walk activated last: the next stray is the walk's.
            keyboard.Wait(1_000);
            await ActivateAsync(window);
            await ActivateAsync(other);
            await FocusAsync(box);
            Assert.True(keyboard.Line("0EE5F6A7").Handled);
            Assert.Equal(L.Cards.StrayOtherWindow, walk.Note?.Key);
            await UiWait.UntilAsync(() => window.IsActive, "the walk comes to the front");
            Assert.Equal("Kraków", box.Text);
            context.AssertHealthy();
        }
        finally
        {
            other.Close();
            DropTheCards(walk);
            lookupWindow.Close();
            window.Close();
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
        }
    });

    /// <summary>The window in Cards mode over <paramref name="people"/>, shown off-screen (not activated), the people and their cards read.</summary>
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
        Assert.Null(walk.CheckScan);
        return (window, walk, Assert.Single(UiWait.Descendants<CardWalkView>(window)));
    }

    /// <summary>Activates <paramref name="window"/> and lets the focus it moves on activation settle.</summary>
    private static async Task ActivateAsync(Window window)
    {
        window.Activate();
        await UiWait.UntilAsync(() => window.IsActive, $"{window.GetType().Name} to be active");
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
    }

    /// <summary>The keyboard focus on <paramref name="element"/>, once what the windows queued has run.</summary>
    private static async Task FocusAsync(IInputElement element)
    {
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Keyboard.Focus(element);
        await UiWait.UntilAsync(() => element.IsKeyboardFocused, $"the keyboard focus on {element.GetType().Name}");
    }

    private static void AssertAssigned(CardPersonRowViewModel row, string rawText, string value)
    {
        Assert.True(row.HasScan, $"row {row.Number} has no card");
        Assert.Equal(rawText, row.Scan!.RawText);
        Assert.Equal(value, row.Scan.Value);
        Assert.False(row.Scan.IsTyped);
    }

    /// <summary>The format is confirmed (D6): the walk starts without a check scan.</summary>
    private static Task ConfirmTheReaderAsync(UiTestContext context) =>
        context.Services.GetRequiredService<ISettingsStore>().UpdateAsync(s => s.CardAssignment.Confirm());

    /// <summary>The application's tones (muted in a UI test, still told).</summary>
    private static ScanFeedback Tones(UiTestContext context) =>
        Assert.IsType<ScanFeedback>(context.Services.GetRequiredService<CardServices>().Feedback);

    /// <summary>No card is left to write, so closing the window asks nothing (D14).</summary>
    private static void DropTheCards(CardAssignmentViewModel walk)
    {
        foreach (var row in walk.Rows.Where(r => r.HasScan).ToList())
        {
            walk.RemoveCardCommand.Execute(row);
        }
    }

    private static string Text(UiTestContext context, string key) => context.Services.GetRequiredService<ILocalizer>()[key];
}
