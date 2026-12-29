using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Comparison;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Presentation.Comparison;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Comparison;

/// <summary>"Compare OUs…" (design note docs/dev/p4-compare.md 3.5) on the fake directory with Polish names.</summary>
public sealed class OuComparisonViewModelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Two OUs below Firma: "Wzorzec" (A) and "Kopia" (B). Anna differs (description, a group), Ewa is only in A, Piotr
    /// only in B, Jan and the OU "Łódź" with its computer are the same.
    /// </summary>
    private sealed class Bed
    {
        private Bed(B2Harness harness)
        {
            Harness = harness;
            var builder = harness.Builder;
            A = builder.AddOu("Wzorzec", harness.Company.CompanyOu);
            B = builder.AddOu("Kopia", harness.Company.CompanyOu);
            var group = builder.AddGroup("GG_Raporty", harness.Company.GroupsOu);
            AnnaA = builder.AddUser("Anna", "Nowak", A, Attributes("Kadry"));
            AnnaB = builder.AddUser("Anna", "Nowak", B, Attributes("=HYPERLINK(1)"));
            builder.AddMembers(group, AnnaA);
            builder.AddUser("Ewa", "Zielińska", A);
            builder.AddUser("Piotr", "Mazur", B);
            JanA = builder.AddUser("Jan", "Lis", A, Attributes("Bez zmian"));
            builder.AddUser("Jan", "Lis", B, Attributes("Bez zmian"));
            var sharedA = builder.AddOu("Łódź", A);
            var sharedB = builder.AddOu("Łódź", B);
            builder.AddComputer("LDZ-PC01", sharedA);
            builder.AddComputer("LDZ-PC01", sharedB);
        }

        public B2Harness Harness { get; }

        public string A { get; }

        public string B { get; }

        public string AnnaA { get; }

        public string AnnaB { get; }

        public string JanA { get; }

        public RecordingComparisonLauncher Launcher { get; } = new();

        public static async Task<Bed> CreateAsync(CultureInfo? culture = null)
        {
            var bed = new Bed(await B2Harness.CreateAsync(culture));
            bed.Harness.Session.ClearOperations();
            return bed;
        }

        public OuComparisonViewModel Create(string? baseDnA = null) => new(Harness.Services, new CsvCodec(), Launcher, baseDnA);

        public async Task<OuComparisonViewModel> RunAsync(string? a = null, string? b = null)
        {
            var viewModel = Create(a ?? A);
            viewModel.BaseDnB = b ?? B;
            await viewModel.CompareCommand.ExecuteAsync(null);
            return viewModel;
        }

        private static Dictionary<string, object?> Attributes(string description) => new() { [Attr.Description] = description };
    }

    private static string[] Names(OuComparisonViewModel viewModel) => [.. viewModel.Rows.Select(r => r.Name)];

    [Fact]
    public async Task ARun_ShowsTheDifferencesInOrder_WithCounts_AndTheSameRowsOnDemand()
    {
        var bed = await Bed.CreateAsync();
        using var viewModel = await bed.RunAsync();

        Assert.True(viewModel.HasResult);
        Assert.False(viewModel.IsIncomplete);
        Assert.False(viewModel.IsBusy);
        Assert.Null(viewModel.IncompleteMessage);
        Assert.Equal("Comparison of OUs: Wzorzec and Kopia", viewModel.WindowTitle);
        Assert.Equal("Wzorzec", viewModel.ColumnHeaderA);
        Assert.Equal("Kopia", viewModel.ColumnHeaderB);
        Assert.Equal((1, 1, 1, 3), (viewModel.OnlyACount, viewModel.OnlyBCount, viewModel.DifferentCount, viewModel.SameCount));
        Assert.Equal("Only in A (1)", viewModel.OnlyAText);
        Assert.Equal("Same (3)", viewModel.SameText);

        // "Same" is off: the differences, by sub-OU path and name.
        Assert.Equal(["Anna Nowak", "Ewa Zielińska", "Piotr Mazur"], Names(viewModel));
        var anna = viewModel.Rows[0];
        Assert.Equal(OuComparisonState.Different, anna.State);
        Assert.Equal("Different", anna.StateText);
        Assert.Equal("≠", anna.Glyph);
        Assert.Equal("User", anna.TypeText);
        Assert.Equal("contoso.test/Firma/Wzorzec", anna.PathA);
        Assert.Equal("contoso.test/Firma/Kopia", anna.PathB);
        Assert.Contains("Member Of", anna.DifferencesText, StringComparison.OrdinalIgnoreCase);
        var onlyA = viewModel.Rows[1];
        Assert.Equal("contoso.test/Firma/Wzorzec", onlyA.PathA);
        Assert.Equal(string.Empty, onlyA.PathB);

        viewModel.ShowSame = true;
        Assert.Equal(["Anna Nowak", "Ewa Zielińska", "Jan Lis", "Łódź", "Piotr Mazur", "LDZ-PC01"], Names(viewModel));
        viewModel.ShowOnlyA = viewModel.ShowOnlyB = viewModel.ShowSame = false;
        Assert.Equal(["Anna Nowak"], Names(viewModel));
        Assert.Equal(
            "Only in A: 1; only in B: 1; different: 1; same: 3.", viewModel.Status.Current.Message);
        Assert.Empty(bed.Harness.Session.Writes);
    }

    [Fact]
    public async Task ADifferentRow_ListsItsAttributes_AndOpensTheTwoObjects()
    {
        var bed = await Bed.CreateAsync();
        using var viewModel = await bed.RunAsync();
        viewModel.ShowSame = true;
        var anna = viewModel.Rows.Single(r => r.Name == "Anna Nowak");
        Assert.Null(viewModel.DetailHeader);
        Assert.Equal("Differences of the selected object", viewModel.DetailListName);

        viewModel.SelectedRow = anna;

        Assert.Equal("Differences: Anna Nowak", viewModel.DetailHeader);
        Assert.Equal(viewModel.DetailHeader, viewModel.DetailListName);
        Assert.Equal(
            [Attr.Description, Attr.MemberOf],
            viewModel.DetailRows.Select(r => r.LdapName).Order(StringComparer.Ordinal));
        var description = viewModel.DetailRows.Single(r => r.LdapName == Attr.Description);
        Assert.Equal("Kadry", description.ValueTextA);
        Assert.Equal("=HYPERLINK(1)", description.ValueTextB);
        var memberOf = viewModel.DetailRows.Single(r => r.LdapName == Attr.MemberOf);
        Assert.Equal("contoso.test/Firma/Grupy/GG_Raporty", memberOf.ValueTextA);
        Assert.Equal("no value (or no read permission)", memberOf.ValueTextB);

        Assert.True(viewModel.OpenPairCommand.CanExecute(null));
        await viewModel.OpenPairCommand.ExecuteAsync(anna);
        Assert.Equal([(bed.AnnaA, bed.AnnaB)], bed.Launcher.Pairs);

        // Not for a row of one side, nor for an OU.
        var only = viewModel.Rows.Single(r => r.Name == "Ewa Zielińska");
        var ou = viewModel.Rows.Single(r => r.Name == "Łódź");
        Assert.False(viewModel.OpenPairCommand.CanExecute(only));
        Assert.False(viewModel.OpenPairCommand.CanExecute(ou));
        viewModel.SelectedRow = only;
        Assert.Null(viewModel.DetailHeader);
        Assert.Empty(viewModel.DetailRows);
        Assert.False(viewModel.OpenPairCommand.CanExecute(null));
    }

    [Fact]
    public async Task CopyAndCsv_TakeTheRowsShown_OneLinePerDifference_ProtectedAgainstFormulas()
    {
        var bed = await Bed.CreateAsync();
        using var viewModel = await bed.RunAsync();

        viewModel.CopyCommand.Execute(null);
        var lines = bed.Harness.Clipboard.Text!.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("State\tType\tName\tPath in A\tPath in B\tAttribute\tLDAP name\tWzorzec\tKopia", lines[0]);
        Assert.Equal(5, lines.Length);
        Assert.Contains($"\tdescription\tKadry\t'=HYPERLINK(1)", lines.Single(l => l.Contains("\tdescription\t", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.Equal("Only in A\tUser\tEwa Zielińska\tcontoso.test/Firma/Wzorzec\t\t\t\t\t", lines.Single(l => l.StartsWith("Only in A", StringComparison.Ordinal)));
        Assert.Equal("Copied rows: 4.", bed.Harness.Notifications.Items[^1].Message);

        var path = Path.Combine(Path.GetTempPath(), $"admng-ou-{Guid.NewGuid():N}.csv");
        bed.Harness.Files.NextSavePath = path;
        try
        {
            viewModel.ShowDifferent = false;
            await viewModel.ExportCsvCommand.ExecuteAsync(null);
            var csv = File.ReadAllLines(path);
            Assert.Equal(3, csv.Length);
            Assert.DoesNotContain(csv, l => l.Contains("Anna Nowak", StringComparison.Ordinal));
            Assert.StartsWith("comparison-of-OUs_", bed.Harness.Files.LastDefaultFileName!, StringComparison.Ordinal);
        }
        finally
        {
            TempFile.Delete(path);
        }

        viewModel.ShowOnlyA = viewModel.ShowOnlyB = false;
        Assert.False(viewModel.CopyCommand.CanExecute(null));
        Assert.False(viewModel.ExportCsvCommand.CanExecute(null));
        Assert.Equal("No row is shown: turn on another state above the list.", viewModel.EmptyMessage);
    }

    [Fact]
    public async Task TheBases_AreChosenWithTheContainerPicker_AndRefusedBeforeAnySearch()
    {
        var bed = await Bed.CreateAsync();
        using var viewModel = bed.Create();
        Assert.Equal("Not chosen", viewModel.BaseTextA);
        Assert.Equal("Comparison of OUs", viewModel.WindowTitle);
        Assert.Equal("Choose two OUs and select “Compare”.", viewModel.EmptyMessage);
        Assert.False(viewModel.CompareCommand.CanExecute(null));

        bed.Harness.Dialogs.PickedContainers.Enqueue(bed.A);
        await viewModel.ChooseACommand.ExecuteAsync(null);
        Assert.Equal("contoso.test/Firma/Wzorzec", viewModel.BaseTextA);
        Assert.False(viewModel.CompareCommand.CanExecute(null));

        bed.Harness.Dialogs.PickedContainers.Enqueue(null);
        await viewModel.ChooseBCommand.ExecuteAsync(null);
        Assert.Null(viewModel.BaseDnB);

        bed.Harness.Dialogs.PickedContainers.Enqueue(bed.A);
        await viewModel.ChooseBCommand.ExecuteAsync(null);
        Assert.Equal("Choose two different OUs.", viewModel.RefusalText);
        Assert.False(viewModel.CompareCommand.CanExecute(null));

        viewModel.BaseDnB = bed.Harness.Company.CompanyOu;
        Assert.Contains("One OU is inside the other", viewModel.RefusalText, StringComparison.Ordinal);
        Assert.False(viewModel.CompareCommand.CanExecute(null));
        viewModel.IncludeSubOus = false;
        Assert.Null(viewModel.RefusalText);
        Assert.True(viewModel.CompareCommand.CanExecute(null));

        viewModel.BaseDnB = "OU=Obce,DC=fabrikam,DC=test";
        Assert.Equal("Both OUs must be in the domain of this connection.", viewModel.RefusalText);
        Assert.False(viewModel.CompareCommand.CanExecute(null));
        Assert.DoesNotContain(bed.Harness.Session.Operations, o => o.Kind == FakeOperationKind.Search);

        viewModel.BaseDnB = bed.B;
        Assert.Null(viewModel.RefusalText);
        await viewModel.CompareCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasResult);
    }

    [Fact]
    public async Task ScopeAndChecklist_AreRemembered_AsNamesAndASwitchOnly()
    {
        var bed = await Bed.CreateAsync();
        using (var first = bed.Create(bed.A))
        {
            Assert.True(first.IncludeSubOus);
            Assert.Equal(4, first.AttributeGroups.Count);
            Assert.Equal(
                OuComparisonAttributes.Defaults,
                first.AttributeGroups.SelectMany(g => g.Items).Where(i => i.IsChecked).Select(i => i.Name));
            first.IncludeSubOus = false;
            first.AttributeGroups.SelectMany(g => g.Items).Single(i => i.Name == Attr.Description).IsChecked = false;
        }

        var settings = bed.Harness.Settings.Current.Comparison;
        Assert.False(settings.OuSubtree);
        Assert.DoesNotContain(Attr.Description, settings.OuAttributes);
        var json = JsonSettingsStore.Serialize(bed.Harness.Settings.Current);
        Assert.DoesNotContain("DC=contoso", json, StringComparison.OrdinalIgnoreCase);

        using var second = bed.Create(bed.A);
        Assert.False(second.IncludeSubOus);
        Assert.False(second.AttributeGroups.SelectMany(g => g.Items).Single(i => i.Name == Attr.Description).IsChecked);

        // One level, without the description: Anna differs only by her group, Jan stays the same.
        second.BaseDnB = bed.B;
        await second.CompareCommand.ExecuteAsync(null);
        second.ShowSame = true;
        Assert.Equal(["Anna Nowak", "Ewa Zielińska", "Jan Lis", "Łódź", "Piotr Mazur"], Names(second));
        second.SelectedRow = second.Rows[0];
        Assert.Equal([Attr.MemberOf], second.DetailRows.Select(r => r.LdapName));
    }

    [Fact]
    public async Task Stop_KeepsTheRowsFound_MarksTheResultIncomplete_AndTurnsCopyAndExportOff()
    {
        var bed = await Bed.CreateAsync();
        var session = bed.Harness.Session;
        session.MaxValueRange = 1;
        bed.Harness.Builder.AddMembers(bed.Harness.Company.GroupSales, bed.AnnaA, bed.AnnaB);
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        session.BeforeOperationAsync = async operation =>
        {
            // Anna's partial memberOf is completed only after B's search: the other rows are there by then.
            if (operation.Kind == FakeOperationKind.GetAllValues)
            {
                reached.TrySetResult();
                await release.Task.ConfigureAwait(false);
            }
        };

        using var viewModel = bed.Create(bed.A);
        viewModel.BaseDnB = bed.B;
        var run = viewModel.CompareCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        Assert.True(viewModel.IsBusy);
        Assert.Equal("Only in A", viewModel.OnlyAText);
        Assert.False(viewModel.ChooseACommand.CanExecute(null));
        Assert.False(viewModel.CompareCommand.CanExecute(null));
        viewModel.Status.CancelCommand.Execute(null);
        release.SetResult();
        await run.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.False(viewModel.IsBusy);
        Assert.False(viewModel.HasResult);
        Assert.True(viewModel.IsIncomplete);
        Assert.Equal(["Piotr Mazur"], Names(viewModel));
        Assert.Equal(0, viewModel.OnlyACount);
        Assert.Contains("not complete", viewModel.IncompleteMessage, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, viewModel.Status.Current.Kind);
        Assert.Equal("Comparison.OuStopped", viewModel.Status.Current.Log.ToString());
        Assert.Same(viewModel.CompareCommand, Assert.IsType<PageStatusAction>(viewModel.Status.Current.Action).Command);
        Assert.False(viewModel.CopyCommand.CanExecute(null));
        Assert.False(viewModel.ExportCsvCommand.CanExecute(null));
        AssertNoCountOfOnlyA(viewModel, onlyB: 1, same: 3);

        // A new run drops the old rows first and runs to the end.
        session.BeforeOperationAsync = null;
        await viewModel.CompareCommand.ExecuteAsync(null);
        Assert.True(viewModel.HasResult);
        Assert.False(viewModel.IsIncomplete);
        Assert.Equal(["Anna Nowak", "Ewa Zielińska", "Piotr Mazur"], Names(viewModel));
        Assert.True(viewModel.CopyCommand.CanExecute(null));
        Assert.Equal("Only in A (1)", viewModel.OnlyAText);
    }

    [Fact]
    public async Task AFailedRead_IsAnError_AndAlsoLeavesTheResultIncomplete()
    {
        var bed = await Bed.CreateAsync();
        var session = bed.Harness.Session;
        session.MaxValueRange = 1;
        bed.Harness.Builder.AddMembers(bed.Harness.Company.GroupSales, bed.AnnaA, bed.AnnaB);
        session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.GetAllValues)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The domain controller is gone.");
            }
        };

        using var viewModel = await bed.RunAsync();

        Assert.True(viewModel.IsIncomplete);
        Assert.False(viewModel.HasResult);
        Assert.Equal(PageStatusKind.Error, viewModel.Status.Current.Kind);
        Assert.Contains("Could not compare the OUs", viewModel.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal(["Piotr Mazur"], Names(viewModel));
        Assert.False(viewModel.CopyCommand.CanExecute(null));
        AssertNoCountOfOnlyA(viewModel, onlyB: 1, same: 3);
    }

    [Fact]
    public async Task AFailedFirstSearch_DoesNotRestAtZeroDifferences()
    {
        var bed = await Bed.CreateAsync();
        bed.Harness.Session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The domain controller is gone.");
            }
        };

        using var viewModel = await bed.RunAsync();

        Assert.True(viewModel.IsIncomplete);
        Assert.Empty(viewModel.Rows);
        AssertNoCountOfOnlyA(viewModel, onlyB: 0, same: 0);
    }

    /// <summary>
    /// An incomplete result, once its outcome was closed: the toggle and the status line at rest give no number of the
    /// objects only in A (they are not known) and the line says that the comparison is not complete.
    /// </summary>
    private static void AssertNoCountOfOnlyA(OuComparisonViewModel viewModel, int onlyB, int same)
    {
        Assert.Equal("Only in A", viewModel.OnlyAText);
        Assert.Equal($"Only in B ({onlyB})", viewModel.OnlyBText);
        viewModel.Status.CloseCommand.Execute(null);
        Assert.Equal(
            $"The comparison is not complete. Found so far – only in B: {onlyB}; different: 0; same: {same}.",
            viewModel.Status.Current.Message);
        Assert.Equal(viewModel.Summary, viewModel.Status.Current.Message);
    }

    [Fact]
    public async Task ASessionEnd_DropsTheResult()
    {
        var bed = await Bed.CreateAsync();
        using var viewModel = await bed.RunAsync();
        viewModel.SelectedRow = viewModel.Rows[0];

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(viewModel.IsSessionEnded);
        Assert.Empty(viewModel.Rows);
        Assert.Empty(viewModel.DetailRows);
        Assert.Null(viewModel.SelectedRow);
        Assert.False(viewModel.HasResult);
        Assert.Equal((0, 0, 0, 0), (viewModel.OnlyACount, viewModel.OnlyBCount, viewModel.DifferentCount, viewModel.SameCount));
        Assert.False(viewModel.CompareCommand.CanExecute(null));
        Assert.False(viewModel.ChooseACommand.CanExecute(null));
        Assert.False(viewModel.CopyCommand.CanExecute(null));
        Assert.False(viewModel.ExportCsvCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, viewModel.Status.Current.Kind);
    }

    [Fact]
    public async Task InPolish_TheRowsAndTheToggles_ArePolish_AlsoAfterALanguageChange()
    {
        var bed = await Bed.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        using var viewModel = await bed.RunAsync();
        viewModel.SelectedRow = viewModel.Rows[0];

        Assert.Equal("Porównanie jednostek organizacyjnych: Wzorzec i Kopia", viewModel.WindowTitle);
        Assert.Equal("Tylko w A (1)", viewModel.OnlyAText);
        Assert.Equal("Różne", viewModel.Rows[0].StateText);
        Assert.Equal("Różnice: Anna Nowak", viewModel.DetailHeader);
        Assert.Equal("Opcje kont i grup", viewModel.AttributeGroups[0].Header);

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Only in A (1)", viewModel.OnlyAText);
        Assert.Equal("Different", viewModel.Rows[0].StateText);
        Assert.Equal("Differences: Anna Nowak", viewModel.DetailHeader);
        Assert.Equal("Account and group options", viewModel.AttributeGroups[0].Header);
        Assert.Equal(["Anna Nowak", "Ewa Zielińska", "Piotr Mazur"], Names(viewModel));
    }

    [Fact]
    public async Task OusOfTheSameName_AreNamedWithTheirParent()
    {
        var bed = await Bed.CreateAsync();
        using var viewModel = bed.Create("OU=Łódź," + bed.A);
        viewModel.BaseDnB = "OU=Łódź," + bed.B;

        await viewModel.CompareCommand.ExecuteAsync(null);

        Assert.Equal("Łódź (contoso.test/Firma/Wzorzec)", viewModel.ColumnHeaderA);
        Assert.Equal("Łódź (contoso.test/Firma/Kopia)", viewModel.ColumnHeaderB);
        Assert.Equal((0, 0, 0, 1), (viewModel.OnlyACount, viewModel.OnlyBCount, viewModel.DifferentCount, viewModel.SameCount));
    }

    [Fact]
    public async Task TheFactory_OpensTheWindowWithOuAChosen_WithoutALauncherNoPairIsOffered()
    {
        var bed = await Bed.CreateAsync();

        using var viewModel = bed.Harness.Factory.CreateOuComparison(bed.A);

        Assert.Equal(bed.A, viewModel.BaseDnA);
        Assert.False(viewModel.IsOpenPairAvailable);
    }
}
