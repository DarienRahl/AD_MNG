using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Presentation.Services;
using AdMng.Presentation.Sheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Sheets;

/// <summary>
/// <em>Next</em>, the preview, <em>Back</em> and closing of the sheet editor (docs/dev/p3-sheet-editor.md 6, 7): only the
/// changed cells are written, through the change plan, and a reload follows an execution.
/// </summary>
public sealed class SheetEditorPlanTests
{
    private const string JanName = "Jan Kowalski";
    private const string LukaszName = "Łukasz Wiśniewski";

    private static void Type(SheetEditorViewModel window, string name, string attribute, string value) =>
        SheetTestBed.Cell(window, name, attribute).EditText = value;

    [Fact]
    public async Task Next_PlansTheChangedCellsOnly_AndWritesNothing()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        Type(window, JanName, Attr.TelephoneNumber, "600 100 200");

        var preview = await SheetTestBed.NextAsync(window);

        var plan = Assert.Single(preview.Plan.Objects);
        Assert.Equal(bed.Jan, plan.DistinguishedName);
        Assert.Equal([Attr.TelephoneNumber, Attr.Title], plan.Changes.SelectMany(c => c.Attributes).Select(a => a.Attribute).Order(StringComparer.Ordinal));
        Assert.Equal("Sheet: changes to objects: 1", preview.ChangeTitle);
        Assert.Empty(preview.Notes);
        Assert.False(preview.IsExecuteDefault);
        Assert.Same(preview.Status, window.Status.Front);
        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.ReloadCommand.CanExecute(null));
        Assert.False(window.CopyCommand.CanExecute(null));
        Assert.True(window.BackCommand.CanExecute(null));
        Assert.Empty(bed.Session.Writes);

        // Back before anything ran: the sheet as it was, without a read.
        var reads = bed.Session.Operations.Count;
        await window.BackCommand.ExecuteAsync(null);

        Assert.True(window.IsSheetStep);
        Assert.Null(window.Preview);
        Assert.Null(window.Status.Front);
        Assert.True(window.CanEdit);
        Assert.Equal(reads, bed.Session.Operations.Count);
        Assert.Equal(2, window.Counts.ChangedCells);
        Assert.True(window.UndoCommand.CanExecute(null));
        Assert.Equal("Rows: 2. Changed cells: 2, objects: 1.", window.Status.Current.Message);
    }

    [Fact]
    public async Task WhileACellIsBeingEdited_NextStaysOn_AndPlansOnlyWhatIsInTheSheet()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Assert.False(window.NextCommand.CanExecute(null));

        // The typed value is not in the sheet yet: Next can be pressed (the view commits the editor first).
        window.IsCellBeingEdited = true;
        Assert.True(window.NextCommand.CanExecute(null));

        // Nothing changed after all: nothing is planned or said.
        await window.NextCommand.ExecuteAsync(null);
        Assert.True(window.IsSheetStep);
        Assert.Null(window.Preview);
        Assert.Equal("Rows: 2.", window.Status.Current.Message);

        window.IsCellBeingEdited = false;
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task Execute_ThenBack_ReadsTheSheetAgain_AndTheWrittenCellsAreClean()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        Type(window, LukaszName, Attr.Department, string.Empty);
        var preview = await SheetTestBed.NextAsync(window);

        await SheetTestBed.ExecuteAsync(preview);

        Assert.Equal("Kierownik", bed.Value(bed.Jan, Attr.Title));
        Assert.Null(bed.Value(bed.Lukasz, Attr.Department));
        Assert.True(window.ChangedDirectory);

        await window.BackCommand.ExecuteAsync(null);

        Assert.Equal(default, window.Counts);
        Assert.False(SheetTestBed.Cell(window, JanName, Attr.Title).IsChanged);
        Assert.Equal("Kierownik", SheetTestBed.Cell(window, JanName, Attr.Title).Text);
        Assert.False(window.UndoCommand.CanExecute(null));
        Assert.StartsWith("Read again from the directory.", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.True(await window.CanCloseAsync());
        Assert.Empty(bed.Harness.Dialogs.Shown);
    }

    [Fact]
    public async Task AFailedObject_StaysChanged_AndClosingAsksAboutItOnly()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        Type(window, LukaszName, Attr.Title, "Tester");
        var preview = await SheetTestBed.NextAsync(window);
        bed.Session.FailNext(FakeOperationKind.Modify, bed.Lukasz, DirectoryErrorKind.AccessDenied);

        await SheetTestBed.ExecuteAsync(preview);

        // Without going back: the question knows what was written.
        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await window.CanCloseAsync());
        Assert.Equal("confirm:Close the sheet? Changes not written are lost: 1.", bed.Harness.Dialogs.Shown[^1]);

        await window.BackCommand.ExecuteAsync(null);

        Assert.False(SheetTestBed.Cell(window, JanName, Attr.Title).IsChanged);
        Assert.True(SheetTestBed.Cell(window, LukaszName, Attr.Title).IsChanged);
        Assert.Equal(1, window.Counts.ChangedCells);
    }

    [Fact]
    public async Task Undo_PutsBackWhatWasWritten_AndTheEditsStayInTheSheet()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        var preview = await SheetTestBed.NextAsync(window);
        await SheetTestBed.ExecuteAsync(preview);

        preview.UndoCommand.Execute(null);
        await SheetTestBed.ExecuteAsync(preview);
        Assert.Equal("Administrator systemów", bed.Value(bed.Jan, Attr.Title));

        // The undo put the value back: the edit is unwritten again.
        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await window.CanCloseAsync());
        Assert.Equal("confirm:Close the sheet? Changes not written are lost: 1.", bed.Harness.Dialogs.Shown[^1]);

        // The undo of the undo writes it again.
        preview.UndoCommand.Execute(null);
        await SheetTestBed.ExecuteAsync(preview);
        Assert.Equal("Kierownik", bed.Value(bed.Jan, Attr.Title));
        var asked = bed.Harness.Dialogs.Shown.Count;
        Assert.True(await window.CanCloseAsync());
        Assert.Equal(asked, bed.Harness.Dialogs.Shown.Count);

        preview.UndoCommand.Execute(null);
        await SheetTestBed.ExecuteAsync(preview);
        await window.BackCommand.ExecuteAsync(null);

        Assert.True(SheetTestBed.Cell(window, JanName, Attr.Title).IsChanged);
        Assert.False(SheetTestBed.Cell(window, JanName, Attr.Title).IsConflict);
        Assert.Equal(1, window.Counts.ChangedCells);
    }

    [Fact]
    public async Task AValueChangedSinceTheRead_IsAnErrorOfThePlan_AndAReloadShowsTheConflict()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        Type(window, LukaszName, Attr.Title, "Tester");
        bed.Session.SetValues(bed.Jan, Attr.Title, "Dyrektor");

        var preview = await SheetTestBed.NextAsync(window);

        Assert.Equal(1, preview.Plan.ErrorCount);
        Assert.Contains("Objects with errors are skipped: 1.", preview.Notes);
        Assert.Contains(preview.Notes, n => n.StartsWith("Some values were changed", StringComparison.Ordinal));

        await window.BackCommand.ExecuteAsync(null);
        await window.ReloadCommand.ExecuteAsync(null);

        Assert.True(SheetTestBed.Cell(window, JanName, Attr.Title).IsConflict);
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task AMailChange_SaysThatTheAliasesStay()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        window.SelectedAttribute = Attr.Mail;
        await window.AddColumnCommand.ExecuteAsync(null);
        Type(window, JanName, Attr.Mail, "j.kowalski@contoso.test");

        var preview = await SheetTestBed.NextAsync(window);

        Assert.Equal(["proxyAddresses are not changed. For addresses use “E-mail addresses...”."], preview.Notes);
    }

    [Fact]
    public async Task ManyObjects_AreConfirmedByTyping()
    {
        var bed = await SheetTestBed.CreateAsync();
        await bed.Harness.Settings.UpdateAsync(s => s.ConfirmationThreshold = 1, TestContext.Current.CancellationToken);
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        Type(window, LukaszName, Attr.Title, "Tester");
        var preview = await SheetTestBed.NextAsync(window);

        bed.Harness.Dialogs.TypedConfirmAnswers.Enqueue(false);
        await preview.ExecuteCommand.ExecuteAsync(null);

        var question = Assert.Single(bed.Harness.Dialogs.TypedConfirmations);
        Assert.Equal("2", question.Expected);
        Assert.Contains("contoso.test", question.Message, StringComparison.Ordinal);
        Assert.Empty(bed.Session.Writes);

        bed.Harness.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await SheetTestBed.ExecuteAsync(preview);
        Assert.Equal("Kierownik", bed.Value(bed.Jan, Attr.Title));
    }

    [Fact]
    public async Task NothingToChange_StaysOnTheSheet_AndOffersAReload()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        bed.Session.SetValues(bed.Jan, Attr.Title, "Kierownik");

        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsSheetStep);
        Assert.Null(window.Preview);
        Assert.StartsWith("Nothing to change", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Read again", window.Status.Current.Action!.Label);
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task Stop_DuringTheCheck_PlansNothing()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = _ => gate.Task;

        var next = window.NextCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        Assert.True(window.IsBusy);
        Assert.False(window.CanEdit);
        window.StopCommand.Execute(null);
        gate.SetResult();
        await next;

        Assert.True(window.IsSheetStep);
        Assert.Null(window.Preview);
        Assert.Equal("The check was stopped.", window.Status.Current.Message);
        Assert.False(window.IsBusy);
        Assert.Empty(bed.Session.Writes);

        bed.Session.BeforeOperationAsync = null;
        await SheetTestBed.NextAsync(window);
    }

    [Fact]
    public async Task ThePreviewsClose_AsksAboutTheSheet_AndTheResultSaysWhetherSomethingWasWritten()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);
        Type(window, JanName, Attr.Title, "Kierownik");
        var preview = await SheetTestBed.NextAsync(window);

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await preview.CloseCommand.ExecuteAsync(null);
        Assert.Empty(closed);

        await SheetTestBed.ExecuteAsync(preview);
        await preview.CloseCommand.ExecuteAsync(null);

        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task ClosingDuringTheExecution_AsksAboutTheRunningOperationFirst_ThenAboutWhatWasNotWritten()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        var preview = await SheetTestBed.NextAsync(window);
        using var hold = new ManualResetEventSlim();
        bed.Harness.BeforeExecution = _ => hold.Wait(TimeSpan.FromSeconds(30));
        var running = preview.ExecuteCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => preview.Status.IsWorking);
        Assert.False(window.BackCommand.CanExecute(null));

        bed.Harness.Dialogs.CloseAnswers.Enqueue(CloseAnswer.KeepOpen);
        Assert.False(await window.CanCloseAsync());
        Assert.StartsWith("close:", Assert.Single(bed.Harness.Dialogs.Shown), StringComparison.Ordinal);

        // Stop and close: the execution ends first, then the sheet asks about what was not written.
        bed.Harness.Dialogs.CloseAnswers.Enqueue(CloseAnswer.StopAndClose);
        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(true);
        var closing = window.CanCloseAsync();
        hold.Set();
        await running;

        Assert.True(await closing);
        Assert.Equal("confirm:Close the sheet? Changes not written are lost: 1.", bed.Harness.Dialogs.Shown[^1]);
        Assert.Equal("Administrator systemów", bed.Value(bed.Jan, Attr.Title));
    }

    [Fact]
    public async Task TheSessionEndingOnThePreview_StopsIt()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        var preview = await SheetTestBed.NextAsync(window);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.False(preview.ExecuteCommand.CanExecute(null));
        Assert.False(window.BackCommand.CanExecute(null));
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);
    }

    [Fact]
    public async Task ARenamedObject_IsStillWritten()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        Type(window, JanName, Attr.Title, "Kierownik");
        await bed.Session.MoveAsync(bed.Jan, null, "CN=Jan Kowalski-Nowak", TestContext.Current.CancellationToken);

        var preview = await SheetTestBed.NextAsync(window);
        await SheetTestBed.ExecuteAsync(preview);
        await window.BackCommand.ExecuteAsync(null);

        Assert.Equal("Jan Kowalski-Nowak", window.Rows[0].Name);
        Assert.Equal("Kierownik", window.Rows[0].Cells[SheetTestBed.Column(window, Attr.Title)].Text);
        Assert.Equal(default, window.Counts);
    }
}
