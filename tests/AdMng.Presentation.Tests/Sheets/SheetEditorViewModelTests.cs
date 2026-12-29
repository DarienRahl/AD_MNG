using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Sheets;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Sheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Sheets;

/// <summary>
/// The sheet editor window (docs/dev/p3-sheet-editor.md 3, 4, 9, 11) over the real engines and the fake directory: what it
/// reads and shows, stopping and failures, the session, the language and closing.
/// </summary>
public sealed class SheetEditorViewModelTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static readonly string[] DefaultHeaders =
        [Attr.DisplayName, Attr.Title, Attr.Department, Attr.Company, Attr.TelephoneNumber, Attr.Office, Attr.Description];

    // ---- Reading --------------------------------------------------------------------------------------------

    [Fact]
    public async Task TheSelection_IsReadIntoRowsWithTheDefaultColumns()
    {
        var bed = await SheetTestBed.CreateAsync();
        var settings = bed.Harness.Settings.SaveCount;
        using var window = bed.Create();
        Assert.Equal("Edit in a sheet", window.WindowTitle);
        Assert.False(window.HasSheet);
        Assert.False(window.CanEdit);
        Assert.False(window.ReloadCommand.CanExecute(null));
        Assert.Empty(window.Rows);

        await window.InitializeAsync();

        Assert.True(window.HasSheet);
        Assert.True(window.CanEdit);
        Assert.False(window.IsLoading);
        Assert.True(window.IsSheetStep);
        Assert.Equal(["Jan Kowalski", "Łukasz Wiśniewski"], window.Rows.Select(r => r.Name));
        Assert.Equal([1, 2], window.Rows.Select(r => r.Number));
        Assert.Equal(bed.Jan, window.Rows[0].DistinguishedName);
        Assert.Equal(DefaultHeaders, window.Columns.Select(c => c.Attribute));
        Assert.Equal("Name", window.NameHeader);
        Assert.All(window.Rows, r => Assert.Equal(window.Columns.Count, r.Cells.Count));
        Assert.Equal("Jan Kowalski", SheetTestBed.Cell(window, "Jan Kowalski", Attr.DisplayName).Text);
        Assert.Equal("Programista", SheetTestBed.Cell(window, "Łukasz Wiśniewski", Attr.Title).Text);
        var empty = SheetTestBed.Cell(window, "Jan Kowalski", Attr.TelephoneNumber);
        Assert.Empty(empty.Text);
        Assert.Equal(SheetCellState.None, empty.State);
        Assert.Equal(SheetCellMark.None, empty.Mark);
        Assert.Null(empty.ToolTip);
        Assert.Equal("Rows: 2.", window.Status.Current.Message);
        Assert.Empty(window.EmptyText);
        Assert.Equal(default, window.Counts);

        // Nothing is written by reading, and nothing of it reaches the settings.
        Assert.Empty(bed.Session.Writes);
        Assert.Equal(settings, bed.Harness.Settings.SaveCount);

        // The commands of a clean sheet.
        Assert.True(window.PasteCommand.CanExecute(null));
        Assert.True(window.CopyCommand.CanExecute(null));
        Assert.True(window.ReloadCommand.CanExecute(null));
        Assert.False(window.UndoCommand.CanExecute(null));
        Assert.False(window.RedoCommand.CanExecute(null));
        Assert.False(window.RevertCommand.CanExecute(null));
        Assert.False(window.KeepMineCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.BackCommand.CanExecute(null));
        Assert.False(window.AddColumnCommand.CanExecute(null));
        Assert.Contains(window.AttributeChoices, c => c.LdapName == Attr.Mail);
        Assert.DoesNotContain(window.AttributeChoices, c => window.Columns.Any(col => col.Attribute == c.LdapName));
    }

    [Fact]
    public async Task OtherKindsAndGoneObjects_AreLeftOutAndCounted()
    {
        var bed = await SheetTestBed.CreateAsync();

        using var window = await bed.OpenAsync(
            bed.Jan, bed.Sample.ItOu, bed.Sample.Computer1, "CN=Nobody," + bed.Sample.ItOu, bed.Sample.GroupIt, bed.Jan);

        Assert.Equal(["Jan Kowalski", "WAW-PC001", "GG_IT"], window.Rows.Select(r => r.Name));
        Assert.Equal("Rows: 3. Left out (another type, or gone): 2.", window.Status.Current.Message);

        // A group has no title: the cell says why it cannot be edited.
        var title = SheetTestBed.Cell(window, "GG_IT", Attr.Title);
        Assert.True(title.IsReadOnly);
        Assert.Equal("This kind of object has no such attribute.", title.ToolTip);
        Assert.False(SheetTestBed.Cell(window, "GG_IT", Attr.Description).IsReadOnly);
    }

    [Fact]
    public async Task ASelectionWithoutRows_SaysSo()
    {
        var bed = await SheetTestBed.CreateAsync();

        using var window = await bed.OpenAsync(bed.Sample.ItOu);

        Assert.True(window.HasSheet);
        Assert.Empty(window.Rows);
        Assert.Empty(window.Columns);
        Assert.Empty(window.AttributeChoices);
        Assert.StartsWith("None of the selected objects", window.EmptyText, StringComparison.Ordinal);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.AddColumnCommand.CanExecute(null));
    }

    [Fact]
    public async Task ALargeSelection_IsReportedWhileItIsRead_AndTheRowLimitIsSaid()
    {
        var bed = await SheetTestBed.CreateAsync();
        var names = new List<string> { bed.Jan };
        for (var i = 0; i < SheetAttributes.MaxRows + 3; i++)
        {
            names.Add($"CN=Nikt {i},{bed.Sample.ItOu}");
        }

        var ou = bed.Harness.Builder.AddOu("Duża", bed.Sample.CompanyOu);
        for (var i = 0; i < SheetEditorViewModel.ProgressStep * 2 + 5; i++)
        {
            names.Insert(1 + i, bed.Harness.Builder.AddUser("Jan", i.ToString("000", CultureInfo.InvariantCulture), ou));
        }

        using var window = bed.Create([.. names]);
        var messages = new List<string>();
        window.Status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PageStatusHolder.Current))
            {
                messages.Add(window.Status.Current.Message);
            }
        };

        await window.InitializeAsync();

        Assert.Equal(SheetEditorViewModel.ProgressStep * 2 + 6, window.Rows.Count);
        Assert.Contains("Reading the objects: 100 of 5,000…", messages);
        Assert.Contains("Reading the objects: 200 of 5,000…", messages);
        Assert.Equal(
            $"Rows: 206. Left out (another type, or gone): {SheetAttributes.MaxRows - 206}. " +
            $"Not read, as a sheet holds at most {SheetAttributes.MaxRows} rows: {names.Count - SheetAttributes.MaxRows}.",
            window.Status.Current.Message);
    }

    [Fact]
    public async Task Stop_ShowsNoSheet_AndItCanBeReadAgain()
    {
        var bed = await SheetTestBed.CreateAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = operation => operation.Kind == FakeOperationKind.Search ? gate.Task : Task.CompletedTask;
        using var window = bed.Create();

        var opening = window.InitializeAsync();
        await B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        Assert.True(window.IsLoading);
        Assert.False(window.ReloadCommand.CanExecute(null));
        Assert.True(window.StopCommand.CanExecute(null));

        window.StopCommand.Execute(null);
        gate.SetResult();
        await opening;

        Assert.False(window.HasSheet);
        Assert.Empty(window.Rows);
        Assert.Equal("Reading was stopped. Read the objects again to edit them.", window.Status.Current.Message);
        Assert.Equal("Read again", window.Status.Current.Action!.Label);
        Assert.False(window.PasteCommand.CanExecute(null));

        bed.Session.BeforeOperationAsync = null;
        await window.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(2, window.Rows.Count);
        Assert.Equal("Rows: 2.", window.Status.Current.Message);
    }

    [Fact]
    public async Task AFailedRead_SaysWhy_AndOffersToReadAgain()
    {
        var bed = await SheetTestBed.CreateAsync();
        bed.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.AccessDenied);

        using var window = await bed.OpenAsync();

        Assert.False(window.HasSheet);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("Could not read the objects", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.False(window.CanEdit);

        await window.ReloadCommand.ExecuteAsync(null);

        Assert.Equal(2, window.Rows.Count);
    }

    // ---- The session and the language ------------------------------------------------------------------------

    [Fact]
    public async Task WhenTheSessionEnds_NothingIsReadEditedOrPlanned()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        SheetTestBed.Cell(window, "Jan Kowalski", Attr.Title).EditText = "Kierownik";
        Assert.True(window.NextCommand.CanExecute(null));

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.ReloadCommand.CanExecute(null));
        Assert.False(window.PasteCommand.CanExecute(null));
        Assert.False(window.UndoCommand.CanExecute(null));
        Assert.False(window.AddColumnCommand.CanExecute(null));
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);

        // What is there can still be copied; typing changes nothing.
        Assert.True(window.CopyCommand.CanExecute(null));
        var cell = SheetTestBed.Cell(window, "Łukasz Wiśniewski", Attr.Title);
        cell.EditText = "Tester";
        Assert.Equal("Programista", cell.Text);
    }

    [Fact]
    public async Task AWindowWithoutASession_ReadsNothing()
    {
        var bed = await SheetTestBed.CreateAsync();
        await bed.Harness.Sessions.DisconnectAsync();

        using var window = await bed.OpenAsync();

        Assert.False(window.HasSheet);
        Assert.False(window.ReloadCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.Empty(bed.Session.Operations);
    }

    [Fact]
    public async Task ALanguageChange_RebuildsTheTexts_AndKeepsTheValuesAndMarks()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var cell = SheetTestBed.Cell(window, "Jan Kowalski", Attr.Title);
        cell.EditText = "Kierownik";
        window.SelectedAttribute = Attr.Mail;
        var headers = window.Columns.Select(c => c.Header).ToList();
        var refreshed = new List<string?>();
        cell.PropertyChanged += (_, e) => refreshed.Add(e.PropertyName);
        var selected = new List<string?>();
        window.PropertyChanged += (_, e) => selected.Add(e.PropertyName);

        bed.Harness.Localizer.SetCulture(Polish);

        Assert.Equal("Edycja w arkuszu", window.WindowTitle);
        Assert.Equal("Nazwa", window.NameHeader);
        Assert.NotEqual(headers, window.Columns.Select(c => c.Header));
        Assert.Equal("Kierownik", cell.Text);
        Assert.True(cell.IsChanged);
        Assert.Equal("Wartość odczytana: Administrator systemów", cell.ToolTip);
        Assert.Contains(string.Empty, refreshed);
        Assert.Equal(Attr.Mail, window.SelectedAttribute);
        Assert.Contains(nameof(SheetEditorViewModel.SelectedAttribute), selected);
        Assert.Equal("Wiersze: 2. Zmienione komórki: 1, obiekty: 1.", window.Status.Current.Message);
    }

    // ---- Closing ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Closing_AsksOnlyAboutChangesThatWereNotWritten()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);

        Assert.True(await window.CanCloseAsync());
        Assert.Empty(bed.Harness.Dialogs.Shown);

        SheetTestBed.Cell(window, "Jan Kowalski", Attr.Title).EditText = "Kierownik";
        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await window.CancelCommand.ExecuteAsync(null);

        Assert.Empty(closed);
        Assert.Equal(["confirm:Close the sheet? Changes not written are lost: 1."], bed.Harness.Dialogs.Shown);
        Assert.Equal([true], bed.Harness.Dialogs.ConfirmDestructive);

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(true);
        await window.CancelCommand.ExecuteAsync(null);
        Assert.Equal([false], closed);
    }

    [Fact]
    public async Task Dispose_DropsTheValues()
    {
        var bed = await SheetTestBed.CreateAsync();
        var window = await bed.OpenAsync();
        var cell = SheetTestBed.Cell(window, "Jan Kowalski", Attr.Title);
        var row = window.Rows[0];

        window.Dispose();

        Assert.Empty(window.Rows);
        Assert.Empty(window.Columns);
        Assert.False(window.HasSheet);
        Assert.Empty(cell.Text);
        Assert.Null(cell.ToolTip);
        Assert.Empty(row.Name);
    }

    [Fact]
    public void TheStart_HoldsEachNameOnce_AndSaysOnlyHowMany()
    {
        var start = new SheetStart(["CN=Jan Kowalski,OU=IT,DC=contoso,DC=test", "cn=jan kowalski,ou=IT,dc=contoso,dc=test"]);

        Assert.Single(start.DistinguishedNames);
        Assert.Equal("SheetStart(1 objects)", start.ToString());
    }

    [Fact]
    public async Task NoTextOfTheWindow_NamesAValueOrAnObject()
    {
        var bed = await SheetTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        SheetTestBed.Cell(window, "Jan Kowalski", Attr.Title).EditText = "Kierownik";

        var texts = new[]
        {
            window.ToString(),
            window.Rows[0].ToString(),
            window.Rows[0].Cells[0].ToString(),
            window.Status.Current.ToString(),
            window.Columns[0].ToString(),
        };

        Assert.All(texts, text =>
        {
            Assert.DoesNotContain("Kowalski", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Kierownik", text, StringComparison.Ordinal);
        });
    }
}
