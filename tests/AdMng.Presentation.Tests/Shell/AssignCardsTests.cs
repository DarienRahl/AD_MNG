using System.Globalization;
using AdMng.Core.Model;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Shell;

/// <summary>
/// <em>Assign cards…</em> (design note docs/dev/phase3-card-assignment.md D1, unit 4): the shell command <c>object.assignCards</c>
/// opens the batch editor in Cards mode with the selected users and inetOrgPersons in the list's order, and counts the other
/// selected objects.
/// </summary>
public class AssignCardsTests
{
    [Fact]
    public async Task AssignCards_IsEnabledOnlyWithAUserSelected_AndSaysWhyNot()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = await OpenAsync(harness, harness.Company.ComputersOu);
        var descriptor = shell.CommandPalette.Find("object.assignCards")!;

        // Nothing selected, then computers only: disabled, with the reason of D1.
        Assert.False(shell.AssignCardsCommand.CanExecute(null));
        Assert.Equal("Select one or more user accounts", descriptor.DisabledReason!(null));
        SelectAll(shell);
        Assert.False(shell.AssignCardsCommand.CanExecute(null));

        // One user is enough (a single card goes through the same window).
        await shell.NavigateAsync(ListLocation.ForContainer(harness.Company.ItOu));
        Select(shell, "Jan Kowalski");
        Assert.True(shell.AssignCardsCommand.CanExecute(null));
        Assert.Null(descriptor.DisabledReason!(null));
    }

    [Fact]
    public async Task AssignCards_IsDisabledWithoutASession()
    {
        var harness = TestHarness.Disconnected();
        var shell = harness.CreateShell();

        Assert.False(shell.AssignCardsCommand.CanExecute(null));
        await shell.AssignCardsCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.BatchEditorRequests);
    }

    [Fact]
    public async Task AssignCards_OpensTheBatchEditorInCardsMode_WithThePeopleInListOrder_AndCountsTheOthers()
    {
        var harness = await B2Harness.CreateAsync();
        var it = harness.Company.ItOu;
        harness.Builder.AddComputer("IT-PC01", it);
        harness.Builder.AddContact("Zofia", "Kontaktowa", it);
        var shell = await OpenAsync(harness, it);
        var rows = SelectReversed(shell);
        Assert.Equal(4, rows.Count);

        Assert.True(shell.AssignCardsCommand.CanExecute(null));
        await shell.AssignCardsCommand.ExecuteAsync(null);

        var request = Assert.Single(harness.Dialogs.BatchEditorRequests);
        var cards = Assert.IsType<CardAssignmentRequest>(request.Cards);
        Assert.Null(request.Create);
        Assert.Empty(request.Operations);
        Assert.Equal(rows.Where(r => r.Kind is ObjectKind.User or ObjectKind.InetOrgPerson).Select(r => r.Dn), cards.DistinguishedNames);
        Assert.Equal(2, cards.DistinguishedNames.Count);
        Assert.Equal(2, cards.LeftOut);
    }

    [Fact]
    public async Task AssignCards_IsInThePalette_AfterBatchEdit_InTheObjectCategory()
    {
        var harness = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        var shell = await OpenAsync(harness, harness.Company.ItOu);

        var descriptor = shell.CommandPalette.Find("object.assignCards")!;
        Assert.Equal(L.Cards.Command, descriptor.TitleKey);
        Assert.Equal(L.CommandCategories.Object, descriptor.CategoryKey);
        Assert.Equal(string.Empty, descriptor.Shortcut);
        Assert.Same(shell.AssignCardsCommand, descriptor.Command);
        Assert.Equal("Przypisz karty…", harness.Localizer[descriptor.TitleKey]);
        Assert.Equal("Zaznacz co najmniej jedno konto użytkownika", descriptor.DisabledReason!(null));

        var ids = shell.CommandDescriptors.Select(d => d.Id).ToList();
        Assert.Equal(ids.IndexOf("object.batchEdit") + 1, ids.IndexOf("object.assignCards"));
    }

    [Fact]
    public async Task AssignCards_FollowsTheSelection()
    {
        var harness = await B2Harness.CreateAsync();
        var shell = await OpenAsync(harness, harness.Company.ItOu);
        var changes = 0;
        shell.AssignCardsCommand.CanExecuteChanged += (_, _) => changes++;

        Select(shell, "Jan Kowalski");

        Assert.True(changes > 0);
        Assert.True(shell.AssignCardsCommand.CanExecute(null));
    }

    private static async Task<ShellViewModel> OpenAsync(B2Harness harness, string container)
    {
        var shell = harness.CreateShell();
        await shell.InitializeAsync();
        await shell.NavigateAsync(ListLocation.ForContainer(container));
        return shell;
    }

    private static void Select(ShellViewModel shell, string name)
    {
        var document = shell.SelectedDocument!;
        document.SelectedItems = null;
        document.SelectedItem = document.Items.Single(r => r.Name == name);
    }

    private static void SelectAll(ShellViewModel shell)
    {
        var document = shell.SelectedDocument!;
        var rows = document.Items.ToList();
        Assert.NotEmpty(rows);
        document.SelectedItem = rows[0];
        document.SelectedItems = rows;
    }

    /// <summary>Selects every row, last one first (the people must follow the list order); returns the rows in list order.</summary>
    private static List<ObjectRowViewModel> SelectReversed(ShellViewModel shell)
    {
        var document = shell.SelectedDocument!;
        var rows = document.Items.ToList();
        Assert.True(rows.Count > 1);
        document.SelectedItem = rows[^1];
        document.SelectedItems = Enumerable.Reverse(rows).ToList();
        return rows;
    }
}
