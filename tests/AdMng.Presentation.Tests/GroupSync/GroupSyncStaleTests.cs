using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Filters;
using AdMng.Core.PasteList;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Filters;
using AdMng.Presentation.GroupSync;
using AdMng.Testing;
using static AdMng.Presentation.Tests.GroupSync.GroupSyncTestBed;

namespace AdMng.Presentation.Tests.GroupSync;

/// <summary>
/// What becomes old while something runs: a list that is being replaced, a choice that changes during a comparison or a check,
/// Stop and the type boxes during a lookup (docs/dev/p3-group-sync.md 11).
/// </summary>
public sealed class GroupSyncStaleTests
{
    [Fact]
    public async Task AFileBeingLoaded_DropsTheComparison_AndNothingCanBeMadeFromTheOldList()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("malgorzata.wojcik");
        window.RemoveMissing = true;
        Assert.True(window.NextCommand.CanExecute(null));
        using var file = new HeldFile(bed, window, "grazyna.dabrowska");

        var load = window.List.LoadFileCommand.ExecuteAsync(null);
        await file.Reached;

        Assert.False(window.HasComparison);
        Assert.True(window.IsSetupStep);
        Assert.False(window.RemoveMissing);
        Assert.False(window.CompareCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));

        file.Release();
        await load;

        // The file is the list now: it has to be looked up.
        Assert.False(window.CompareCommand.CanExecute(null));
        await window.List.FindCommand.ExecuteAsync(null);
        await CompareAsync(window);
        Assert.Equal(["Grażyna Dąbrowska"], Names(window, GroupSyncRowResult.Add));
    }

    [Fact]
    public async Task AFileLoadThatIsStopped_LeavesTheList_AndCompareComesBack()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("malgorzata.wojcik");
        using var file = new HeldFile(bed, window, "grazyna.dabrowska");
        var load = window.List.LoadFileCommand.ExecuteAsync(null);
        await file.Reached;
        var asked = 0;
        window.CompareCommand.CanExecuteChanged += (_, _) => asked++;

        window.List.Status.CancelCommand.Execute(null);
        await load;

        Assert.True(asked > 0);
        Assert.False(window.HasComparison);
        await CompareAsync(window);
        Assert.Equal(["Małgorzata Wójcik"], Names(window, GroupSyncRowResult.Add));
    }

    [Fact]
    public async Task AComparisonOfATextTypedWhileAFileIsRead_Stays()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await ListAsync(window, "malgorzata.wojcik");
        using var file = new HeldFile(bed, window, "grazyna.dabrowska");
        var load = window.List.LoadFileCommand.ExecuteAsync(null);
        await file.Reached;

        // The file will not replace this list any more.
        await ListAsync(window, "jan.kowalski");
        await CompareAsync(window);
        file.Release();
        await load;

        Assert.True(window.HasComparison);
        Assert.True(window.IsComparisonStep);
    }

    [Fact]
    public async Task ATypedList_DropsTheComparison_BeforeItIsRead()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("malgorzata.wojcik");
        var former = window.List.ReadEntries;
        ListEntries? atDrop = null;
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GroupSyncViewModel.HasComparison) && !window.HasComparison)
            {
                atDrop ??= window.List.ReadEntries;
            }
        };

        window.List.Text = "grazyna.dabrowska";

        Assert.False(window.HasComparison);
        Assert.Same(former, atDrop);
        await window.List.PendingRead;
    }

    [Theory]
    [InlineData("filter")]
    [InlineData("list")]
    public async Task AChoiceThatChangesWhileComparing_ShowsNothing_AndSaysSo(string change)
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        if (change == "list")
        {
            await ListAsync(window, "malgorzata.wojcik");
        }
        else
        {
            window.SourceKind = GroupSyncSourceKind.Container;
            window.ContainerDn = bed.Company.AccountingOu;
        }

        var (reached, release) = (Signal(), Signal());
        bed.HoldSearch(1, reached, release);
        var compare = window.CompareCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(Token);

        if (change == "list")
        {
            window.List.Text = "jan.kowalski";
            await window.List.PendingRead;
        }
        else
        {
            window.TypedFilter = "(department=IT)";
        }

        release.SetResult();
        await compare;

        Assert.False(window.HasComparison);
        Assert.Empty(window.Rows);
        Assert.True(window.IsSetupStep);
        Assert.Equal("The choices changed while comparing. Compare again.", window.Status.Current.Message);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
    }

    [Theory]
    [InlineData("filter")]
    [InlineData("file")]
    public async Task AChoiceThatChangesWhileChecking_GivesNoPlan_AndSaysSo(string change)
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var filter = new SavedFilter
        {
            Id = "ksg",
            Name = "Księgowość",
            Definition = FilterDefinition.Of(new FilterCondition(Attr.Department, FilterOperator.Equals, "Księgowość")),
        };
        await bed.Filters.SaveAsync(filter);
        using var window = await bed.OpenAsync();
        if (change == "filter")
        {
            window.SourceKind = GroupSyncSourceKind.Container;
            window.ContainerDn = bed.Company.EmployeesOu;
            window.SavedFilterChoices.Single().IsSelected = true;
        }
        else
        {
            await ListAsync(window, "malgorzata.wojcik");
        }

        await CompareAsync(window);
        var (reached, release) = (Signal(), Signal());
        bed.Hold(FakeOperationKind.Get, 1, reached, release);
        var next = window.NextCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(Token);
        using var file = new HeldFile(bed, window, "grazyna.dabrowska");
        var load = Task.CompletedTask;

        if (change == "filter")
        {
            // Another window of the connection edits the saved filter.
            await bed.Filters.SaveAsync(filter with
            {
                Definition = FilterDefinition.Of(new FilterCondition(Attr.Department, FilterOperator.Equals, "IT")),
            });
        }
        else
        {
            load = window.List.LoadFileCommand.ExecuteAsync(null);
            await file.Reached;
        }

        release.SetResult();
        await next;

        Assert.Null(window.Preview);
        Assert.True(window.IsSetupStep);
        Assert.False(window.HasComparison);
        Assert.Equal("The choices changed while checking the changes. Compare again.", window.Status.Current.Message);
        file.Release();
        await load;
    }

    [Fact]
    public async Task Stop_WhileChecking_LeavesTheComparison()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("malgorzata.wojcik");
        var (reached, release) = (Signal(), Signal());
        bed.Hold(FakeOperationKind.Get, 1, reached, release);
        var next = window.NextCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(Token);
        Assert.True(window.IsPlanning);

        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await next;

        Assert.False(window.IsPlanning);
        Assert.Null(window.Preview);
        Assert.True(window.IsComparisonStep);
        Assert.True(window.HasComparison);
        Assert.Equal("Stopped. Nothing was changed.", window.Status.Current.Message);
        Assert.True(window.NextCommand.CanExecute(null));
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task TheTypeBoxes_AreOff_WhileTheListIsLookedUp()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        window.List.Text = "malgorzata.wojcik";
        await window.List.PendingRead;
        Assert.True(window.CanChangeTypes);
        var told = new List<bool>();
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GroupSyncViewModel.CanChangeTypes))
            {
                told.Add(window.CanChangeTypes);
            }
        };
        var (reached, release) = (Signal(), Signal());
        bed.HoldSearch(1, reached, release);

        var find = window.List.FindCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(Token);

        Assert.False(window.CanChangeTypes);
        Assert.True(window.CanEdit);
        Assert.Equal([false], told);

        release.SetResult();
        await find;

        Assert.True(window.CanChangeTypes);
        Assert.Equal([false, true], told);
    }

    [Fact]
    public async Task TheSource_CannotBeChanged_WhileTheListIsLookedUp()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        window.List.Text = "malgorzata.wojcik";
        await window.List.PendingRead;
        Assert.True(window.CanChangeSource);
        var told = new List<bool>();
        window.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GroupSyncViewModel.CanChangeSource))
            {
                told.Add(window.CanChangeSource);
            }
        };
        var (reached, release) = (Signal(), Signal());
        bed.HoldSearch(1, reached, release);

        var find = window.List.FindCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(Token);

        // The lookup and its Stop stay on the line, because the source that would take them off cannot be chosen.
        Assert.False(window.CanChangeSource);
        Assert.True(window.Status.Current.IsWorking);

        release.SetResult();
        await find;

        Assert.True(window.CanChangeSource);
        Assert.Equal([false, true], told);
    }

    [Fact]
    public async Task TheSource_CannotBeChanged_WhileAFileIsRead()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        using var file = new HeldFile(bed, window, "grazyna.dabrowska");

        var load = window.List.LoadFileCommand.ExecuteAsync(null);
        await file.Reached;

        Assert.False(window.CanChangeSource);
        Assert.True(window.Status.Current.IsWorking);

        file.Release();
        await load;

        Assert.True(window.CanChangeSource);
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A text file the next <em>Load file…</em> opens, whose read waits until it is released.</summary>
    private sealed class HeldFile : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"admng-groupsync-{Guid.NewGuid():N}.txt");
        private readonly TaskCompletionSource _reached = Signal();
        private readonly TaskCompletionSource _release = Signal();

        public HeldFile(GroupSyncTestBed bed, GroupSyncViewModel window, string text)
        {
            File.WriteAllText(_path, text);
            window.List.BeforeFileRead = () =>
            {
                _reached.TrySetResult();
                return _release.Task;
            };

            bed.Harness.Files.NextOpenPath = _path;
        }

        public Task Reached => _reached.Task.WaitAsync(Token);

        public void Release() => _release.TrySetResult();

        public void Dispose()
        {
            Release();
            TempFile.Delete(_path);
        }
    }
}
