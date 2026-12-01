using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.App.UiTests;

/// <summary>
/// The runs the guard follows in a field (docs/dev/phase3-card-assignment.md D5), without a window: a run at reader speed ended by
/// Enter or Tab within the scan gap is stopped - 6 characters in another window, 4 in the card window - and its field gets back
/// what it held; a person's typing, a short run and a late line end are left alone; a Space inside a run is no press outside a
/// text field; the rest of a stopped run (a second line end) is dropped; a password box is never read and a list's selection is
/// not restored. Every time here is a number: nothing waits.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class StrayScanRunsTests
{
    private static readonly KeyboardLineClassifier Gap50 = KeyboardLineClassifier.Default;

    [Fact]
    public Task ARunAtReaderSpeed_EndedByEnter_IsStopped_AndTheTextBoxGetsBackWhatItHeld() => WpfTestHost.RunAsync(() =>
    {
        var box = new TextBox { Text = "Kraków" };
        box.Select(2, 3);
        var runs = new StrayScanRuns(KeyboardLineClassifier.GuardRunLength);

        Type(runs, box, "04A1B2C3", start: 1_000, gap: 10);
        Assert.Equal("Kr04A1B2C3w", box.Text);
        var verdict = runs.OnKeyDown(box, Key.Enter, ModifierKeys.None, 1_080, Gap50, out var outcome);

        Assert.Equal(StrayKeyVerdict.Stop, verdict);
        Assert.Equal(CardStrayOutcome.Restored, outcome);
        Assert.Equal("Kraków", box.Text);
        Assert.Equal(2, box.SelectionStart);
        Assert.Equal(3, box.SelectionLength);
        Assert.Null(runs.Field);

        // The rest of the stopped run - a Tab the reader sends after the Enter - is dropped; a key long after is not.
        Assert.Equal(StrayKeyVerdict.Drop, runs.OnKeyDown(box, Key.Tab, ModifierKeys.None, 1_100, Gap50, out _));
        Assert.Equal(StrayKeyVerdict.Pass, runs.OnKeyDown(box, Key.Tab, ModifierKeys.None, 2_000, Gap50, out _));
        return Task.CompletedTask;
    });

    [Fact]
    public Task APersonsTyping_AShortRun_ALateLineEnd_AndAModifier_AreLeftAlone() => WpfTestHost.RunAsync(() =>
    {
        var box = new TextBox();
        var runs = new StrayScanRuns(KeyboardLineClassifier.GuardRunLength);

        // 120 ms between the keys: a person.
        Type(runs, box, "jkowalski", start: 1_000, gap: 120);
        Assert.Equal(StrayKeyVerdict.Pass, runs.OnKeyDown(box, Key.Enter, ModifierKeys.None, 2_060, Gap50, out _));

        // Five characters at reader speed: not enough in another window (6), enough in the card window (4).
        Type(runs, box, "04A1B", start: 5_000, gap: 10);
        Assert.Equal(StrayKeyVerdict.Pass, runs.OnKeyDown(box, Key.Enter, ModifierKeys.None, 5_050, Gap50, out _));
        var card = new StrayScanRuns(KeyboardLineClassifier.MinScanLength);
        Type(card, box, "04A1", start: 6_000, gap: 10);
        Assert.Equal(StrayKeyVerdict.Stop, card.OnKeyDown(box, Key.Enter, ModifierKeys.None, 6_040, Gap50, out _));

        // The line end comes later than the scan gap after the last character: a person pressed it.
        Type(runs, box, "04A1B2C3", start: 8_000, gap: 10);
        Assert.Equal(StrayKeyVerdict.Pass, runs.OnKeyDown(box, Key.Enter, ModifierKeys.None, 8_070 + 51, Gap50, out _));

        // Ctrl+Enter is no reader's line end.
        Type(runs, box, "04A1B2C3", start: 10_000, gap: 10);
        Assert.Equal(StrayKeyVerdict.Pass, runs.OnKeyDown(box, Key.Enter, ModifierKeys.Control, 10_080, Gap50, out _));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ASpaceInsideARun_IsNoPressOutsideATextField_AnIsolatedSpaceIs() => WpfTestHost.RunAsync(() =>
    {
        var button = new Button();
        var box = new TextBox();
        var runs = new StrayScanRuns(KeyboardLineClassifier.MinScanLength);

        Assert.Equal(StrayKeyVerdict.Pass, runs.OnKeyDown(button, Key.Space, ModifierKeys.None, 500, Gap50, out _));
        Type(runs, button, "04", start: 1_000, gap: 10);
        Assert.Equal(StrayKeyVerdict.Cancel, runs.OnKeyDown(button, Key.Space, ModifierKeys.None, 1_020, Gap50, out _));
        Assert.Equal(StrayKeyVerdict.Pass, runs.OnKeyDown(button, Key.Space, ModifierKeys.None, 1_200, Gap50, out _));

        Type(runs, box, "04", start: 3_000, gap: 10);
        Assert.Equal(StrayKeyVerdict.Pass, runs.OnKeyDown(box, Key.Space, ModifierKeys.None, 3_020, Gap50, out _));

        // A run into a button is stopped too; nothing of it is a field to restore.
        Type(runs, button, "04 A1 B2", start: 5_000, gap: 10);
        Assert.Equal(StrayKeyVerdict.Stop, runs.OnKeyDown(button, Key.Enter, ModifierKeys.None, 5_080, Gap50, out var outcome));
        Assert.Equal(CardStrayOutcome.NotRestored, outcome);
        return Task.CompletedTask;
    });

    [Fact]
    public Task APasswordBox_IsNeverRead_AListIsOneField_AndAComboBoxGetsItsSelectionBack() => WpfTestHost.RunAsync(() =>
    {
        var runs = new StrayScanRuns(KeyboardLineClassifier.GuardRunLength);

        var password = new PasswordBox();
        Type(runs, password, "04A1B2C3", start: 1_000, gap: 10);
        Assert.Equal(StrayKeyVerdict.Stop, runs.OnKeyDown(password, Key.Enter, ModifierKeys.None, 1_080, Gap50, out var outcome));
        Assert.Equal(CardStrayOutcome.PasswordField, outcome);

        // Type-ahead moves the focus from item to item: the list is the field, its selection is not restored.
        var list = new ListBox();
        var first = new ListBoxItem { Content = "Jan" };
        var second = new ListBoxItem { Content = "Łukasz" };
        list.Items.Add(first);
        list.Items.Add(second);
        var window = new Window { Content = list, Width = 200, Height = 200 };
        UiTestSupport.ShowOffScreen(window);
        try
        {
            window.UpdateLayout();
            Assert.Same(list, StrayScanRuns.FieldOf(first));
            Assert.Same(window, StrayScanRuns.WindowOf(second));
            Type(runs, first, "04A", start: 3_000, gap: 10);
            Type(runs, second, "1B2C3", start: 3_030, gap: 10);
            Assert.Equal(StrayKeyVerdict.Stop, runs.OnKeyDown(second, Key.Enter, ModifierKeys.None, 3_080, Gap50, out outcome));
            Assert.Equal(CardStrayOutcome.ListSelection, outcome);
        }
        finally
        {
            window.Close();
        }

        var combo = new ComboBox();
        combo.Items.Add("Hex");
        combo.Items.Add("Decimal");
        combo.SelectedIndex = 0;
        runs.OnText(combo, "D", 5_000, Gap50);
        combo.SelectedIndex = 1;
        Type(runs, combo, "EADBEEF", start: 5_010, gap: 10);
        Assert.Equal(StrayKeyVerdict.Stop, runs.OnKeyDown(combo, Key.Enter, ModifierKeys.None, 5_080, Gap50, out outcome));
        Assert.Equal(CardStrayOutcome.Restored, outcome);
        Assert.Equal(0, combo.SelectedIndex);
        return Task.CompletedTask;
    });

    /// <summary>The characters of <paramref name="text"/> into <paramref name="target"/>, as the guard sees them, then put in a text box (as it would take them).</summary>
    private static void Type(StrayScanRuns runs, DependencyObject target, string text, int start, int gap)
    {
        for (var i = 0; i < text.Length; i++)
        {
            Assert.False(runs.OnText(target, text[i].ToString(), start + (i * gap), Gap50));
            if (target is TextBox box)
            {
                box.SelectedText = text[i].ToString();
                box.Select(box.SelectionStart + 1, 0);
            }
        }
    }
}
