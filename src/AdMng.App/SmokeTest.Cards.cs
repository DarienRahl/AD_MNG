using AdMng.App.Behaviors;
using AdMng.App.Cards;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Services;

namespace AdMng.App;

/// <summary>
/// <em>Assign cards…</em> (docs/dev/phase3-card-assignment.md, unit 4) and <em>Find card owner…</em> (docs/dev/phase3-card-lookup.md,
/// unit 4) in the smoke test.
/// </summary>
internal static partial class SmokeTest
{
    /// <summary>
    /// Disconnected, no directory: the batch editor in Cards mode with two people (they cannot be read without a session, so the
    /// status line says "not connected" and the rows show the names of their DNs). The check scan - open at the start while the
    /// reader's format was never confirmed, else opened by <em>Check the reader…</em> - with two equal reads of a card and its
    /// readings; then <em>Keep my settings</em> and <em>Confirm and start</em> close it (the choices go to the smoke test's
    /// temporary settings), and the settings pane is opened over the step. The window has its keyboard behaviour and the
    /// process-wide guard is on while it is open (D4, D5). The scans, the typed entry and the questions need people that were
    /// read: the UI tests render them over the fake directory (CardAssignmentWindowTests, CardScanInputTests).
    /// </summary>
    private static async Task RenderCardsAsync(IDialogViewModelFactory factory, IWindowService windows)
    {
        var request = new CardAssignmentRequest(["CN=Jan Kowalski,OU=IT,DC=contoso,DC=test", "CN=Żaneta Szymańska,OU=Sprzedaż,DC=contoso,DC=test"]);
        var editor = factory.CreateBatchEditor(new BatchEditorRequest([]) { Cards = request });
        if (!editor.IsCardsMode || editor.Cards is not { } walk || walk.Rows.Count != 2)
        {
            throw new InvalidOperationException("The batch editor did not open in Cards mode with two people.");
        }

        var window = windows.CreateWindow(editor);
        UiTestSupport.ShowOffScreen(window);
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        if (CardScanInput.Of(window) is not { View: not null } || !CardScanGuard.IsHooked)
        {
            throw new InvalidOperationException("The card window has no keyboard behaviour, or the guard of stray scans is off.");
        }

        if (walk.CheckScan is null)
        {
            walk.CheckReaderCommand.Execute(null);
        }

        walk.SubmitLine("04A1B2C3", KeyTiming.None);
        walk.SubmitLine("04A1B2C3", KeyTiming.None);
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        if (walk.CheckScan is not { Stage: CardCheckStage.Answer, Readings.Count: > 0 })
        {
            throw new InvalidOperationException("The check scan did not show the readings of two equal reads.");
        }

        walk.KeepMySettingsCommand.Execute(null);
        await walk.ConfirmCheckCommand.ExecuteAsync(null).ConfigureAwait(true);
        walk.OpenSettingsCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        if (walk.CheckScan is not null || walk.SettingsPane is null)
        {
            throw new InvalidOperationException("The settings pane of the card walk did not open after the check scan.");
        }

        await RenderCardOwnerAsync(factory, windows).ConfigureAwait(true);
    }

    /// <summary>
    /// Disconnected, no directory: the window of <em>Find card owner</em> with its status line ("not connected"), the scan card and
    /// the note a line gets while the window has no session (L13). The window has its keyboard behaviour and the guard is on while it
    /// is open (L3). The result cards, the empty state, the history and the settings pane need a session and a directory: the UI tests
    /// render them over the fake directory (CardOwnerWindowTests); the settings pane's Find card owner section is rendered by the
    /// walk's pane above.
    /// </summary>
    private static async Task RenderCardOwnerAsync(IDialogViewModelFactory factory, IWindowService windows)
    {
        var lookup = factory.CreateCardOwnerLookup();
        var window = (CardOwnerWindow)windows.CreateWindow(lookup);
        UiTestSupport.ShowOffScreen(window);
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        if (CardScanInput.Of(window) is not { View: not null } || !CardScanGuard.IsHooked)
        {
            throw new InvalidOperationException("The lookup window has no keyboard behaviour, or the guard of stray scans is off.");
        }

        lookup.SubmitLine("04A1B2C3", KeyTiming.None);
        await UiTestSupport.WaitForIdleAsync().ConfigureAwait(true);
        if (lookup.Note is null || window.NoteHost.Visibility != System.Windows.Visibility.Visible)
        {
            throw new InvalidOperationException("The lookup window without a session did not say that it is paused.");
        }
    }
}
