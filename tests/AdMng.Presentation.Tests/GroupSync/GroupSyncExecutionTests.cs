using System.Reflection;
using AdMng.Core.Directory;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.GroupSync;
using AdMng.Presentation.Lists;
using AdMng.Testing;
using static AdMng.Presentation.Tests.GroupSync.GroupSyncTestBed;

namespace AdMng.Presentation.Tests.GroupSync;

/// <summary>
/// The preview with its typed confirmation, execution and undo, Stop and failed reads, the end of the session and what must
/// never be logged (docs/dev/p3-group-sync.md 8, 9, 11 and 12).
/// </summary>
public sealed class GroupSyncExecutionTests
{
    [Fact]
    public async Task APrivilegedGroup_AsksForItsName()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var admins = bed.Harness.Builder.DomainAdminsDn;
        using var window = await bed.ComparedAsync("jan.kowalski", admins);
        var preview = await NextAsync(window);
        Assert.Equal([window.PrivilegeWarning!], preview.Notes);

        await preview.ExecuteCommand.ExecuteAsync(null);

        var (_, message, expected) = Assert.Single(bed.Harness.Dialogs.TypedConfirmations);
        Assert.Equal("Domain Admins", expected);
        Assert.Contains("contoso.test", message, StringComparison.Ordinal);
        Assert.Contains("1 added, 0 removed", message, StringComparison.Ordinal);
        Assert.True(preview.IsPreviewStep);
        Assert.Empty(bed.Session.Writes);

        bed.Harness.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await ExecuteAsync(preview);
        Assert.Contains(bed.Jan, bed.Members(admins));
    }

    [Fact]
    public async Task RemovingEveryMemberOfTheTypes_AsksForTheName()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("malgorzata.wojcik");
        window.RemoveMissing = true;
        Assert.Equal("Removing takes out every member of the chosen types.", window.RemovesAllWarning);

        var preview = await NextAsync(window);
        await preview.ExecuteCommand.ExecuteAsync(null);

        var (_, message, expected) = Assert.Single(bed.Harness.Dialogs.TypedConfirmations);
        Assert.Equal("GG_IT", expected);
        Assert.Contains("1 added, 2 removed", message, StringComparison.Ordinal);
        Assert.Empty(bed.Session.Writes);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public async Task MoreChangesThanTheThreshold_AskForTheName(int threshold, bool asked)
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        await bed.Harness.Settings.UpdateAsync(s => s.ConfirmationThreshold = threshold, Token);
        using var window = await bed.ComparedAsync("malgorzata.wojcik\ngrazyna.dabrowska");

        var preview = await NextAsync(window);
        await preview.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(asked ? 1 : 0, bed.Harness.Dialogs.TypedConfirmations.Count);
        Assert.Equal(asked, preview.IsPreviewStep);
    }

    [Fact]
    public async Task AfterTheExecution_TheComparisonIsOld_AndUndoPutsTheMembersBack()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var before = bed.Members(bed.Company.GroupIt);
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");
        window.RemoveMissing = true;
        var preview = await NextAsync(window);

        await ExecuteAsync(preview);

        Assert.True(window.ChangedDirectory);
        Assert.False(window.HasComparison);
        Assert.Empty(window.Rows);
        Assert.False(window.RemoveMissing);
        Assert.True(window.IsPreviewStep);
        Assert.Equal(preview.Status.Current.Message, window.Status.Current.Message);
        Assert.True(preview.UndoCommand.CanExecute(null));

        preview.UndoCommand.Execute(null);
        await ExecuteAsync(preview);

        Assert.Equal(before, bed.Members(bed.Company.GroupIt));
        Assert.True(window.ChangedDirectory);

        // Going on needs a new comparison.
        window.BackCommand.Execute(null);
        Assert.True(window.IsSetupStep);
        Assert.Null(window.Preview);
        Assert.True(window.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task ANewComparisonAfterAnExecution_FindsTheGroupInSync()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");
        window.RemoveMissing = true;
        await ExecuteAsync(await NextAsync(window));
        window.BackCommand.Execute(null);

        await CompareAsync(window);

        Assert.Equal(0, window.AddCount);
        Assert.Equal(0, window.RemoveCount);
        Assert.Equal("There is nothing to add or remove.", window.Status.Current.Message);
    }

    [Fact]
    public async Task ClosingWhileThePlanRuns_AsksFirst()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("malgorzata.wojcik");
        var preview = await NextAsync(window);
        using var held = new SemaphoreSlim(0);
        using var release = new ManualResetEventSlim();
        bed.Harness.BeforeExecution = _ =>
        {
            held.Release();
            release.Wait(Token);
        };
        var closes = new List<bool?>();
        window.CloseRequested += (_, result) => closes.Add(result);
        Task execution;
        try
        {
            execution = preview.ExecuteCommand.ExecuteAsync(null);
            Assert.True(await held.WaitAsync(TimeSpan.FromSeconds(20), Token));
            Assert.False(window.BackCommand.CanExecute(null));

            // "Don't close" (the scripted answer).
            await window.CancelCommand.ExecuteAsync(null);

            Assert.Single(bed.Harness.Dialogs.CloseQuestions);
            Assert.Empty(closes);
        }
        finally
        {
            release.Set();
        }

        await execution.WaitAsync(TimeSpan.FromSeconds(20), Token);
        await window.CancelCommand.ExecuteAsync(null);
        Assert.Equal([true], closes);
    }

    [Fact]
    public async Task Stop_LeavesNoComparison()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await ListAsync(window, "malgorzata.wojcik");
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.HoldSearch(1, reached, release);

        var comparing = window.CompareCommand.ExecuteAsync(null);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(20), Token);
        Assert.True(window.Status.IsWorking);
        Assert.True(window.IsComparing);
        Assert.False(window.CanEdit);
        Assert.False(window.PickGroupCommand.CanExecute(null));
        window.Status.CancelCommand.Execute(null);
        release.SetResult();
        await comparing.WaitAsync(TimeSpan.FromSeconds(20), Token);

        Assert.False(window.HasComparison);
        Assert.False(window.IsComparing);
        Assert.True(window.IsSetupStep);
        Assert.Equal("Stopped. Nothing was compared.", window.Status.Current.Message);
        Assert.True(window.CompareCommand.CanExecute(null));
    }

    [Fact]
    public async Task AFailedRead_LeavesNoComparison_AndCanBeTriedAgain()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await ListAsync(window, "malgorzata.wojcik");
        bed.FailSearches();

        await window.CompareCommand.ExecuteAsync(null);

        Assert.False(window.HasComparison);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("Could not compare", window.Status.Current.Message, StringComparison.Ordinal);

        bed.Session.BeforeOperation = null;
        var retry = window.Status.Current.Action!;
        Assert.True(retry.Command.CanExecute(retry.Parameter));
        await window.CompareCommand.ExecuteAsync(null);
        Assert.True(window.IsComparisonStep);
    }

    [Fact]
    public async Task AFailedGroupRead_LeavesNoGroup()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = bed.Create();
        bed.FailSearches();
        bed.Session.BeforeOperation = _ => throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "gone");

        await window.SelectGroupAsync(bed.Company.GroupIt);

        Assert.False(window.HasGroup);
        Assert.Null(window.GroupDn);
        Assert.False(window.IsReadingGroup);
        Assert.StartsWith("Could not read the group", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AGroupReadThatIsStopped_OrLosesItsSession_LeavesNoGroup(bool sessionEnds)
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = bed.Create();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.HoldSearch(1, reached, release);

        var reading = window.SelectGroupAsync(bed.Company.GroupIt);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(20), Token);
        Assert.True(window.IsReadingGroup);
        Assert.False(window.CompareCommand.CanExecute(null));
        if (sessionEnds)
        {
            await bed.Harness.Sessions.DisconnectAsync();
        }
        else
        {
            window.Status.CancelCommand.Execute(null);
        }

        release.SetResult();
        await reading.WaitAsync(TimeSpan.FromSeconds(20), Token);

        Assert.False(window.IsReadingGroup);
        Assert.False(window.HasGroup);
        Assert.Null(window.GroupDn);
        Assert.Equal(sessionEnds ? PageStatusKind.Error : PageStatusKind.Attention, window.Status.Current.Kind);
        if (!sessionEnds)
        {
            Assert.Equal("Stopped. The group was not read.", window.Status.Current.Message);
        }
    }

    [Fact]
    public async Task ALaterGroup_ReplacesAReadThatStillRuns()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = bed.Create();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.HoldSearch(1, reached, release);
        var first = window.SelectGroupAsync(bed.Company.GroupIt);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(20), Token);

        var second = window.SelectGroupAsync(bed.Company.GroupSales);
        release.SetResult();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(20), Token);

        Assert.Equal("GG_Sprzedaz", window.GroupText);
        Assert.False(window.IsReadingGroup);
    }

    [Fact]
    public async Task TheEndOfTheSession_DropsEverythingAndDisablesTheWindow()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");
        window.ContainerDn = bed.Company.SalesOu;
        await CompareAsync(window);
        var preview = await NextAsync(window);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.False(window.CanEdit);
        Assert.False(window.HasGroup);
        Assert.Null(window.GroupDn);
        Assert.Null(window.ContainerDn);
        Assert.Null(window.PrivilegeWarning);
        Assert.False(window.HasComparison);
        Assert.Empty(window.Rows);
        Assert.Null(window.Preview);
        Assert.True(preview.IsDisposed);
        Assert.True(window.IsSetupStep);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.Contains("session", window.Status.Current.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(window.CompareCommand.CanExecute(null));
        Assert.False(window.PickGroupCommand.CanExecute(null));
        Assert.False(window.PickContainerCommand.CanExecute(null));
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.BackCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheEndOfTheSession_KeepsTheResultsOfAnExecution()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        using var window = await bed.ComparedAsync("jan.kowalski\nmalgorzata.wojcik");
        var preview = await NextAsync(window);
        await ExecuteAsync(preview);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsPreviewStep);
        Assert.Same(preview, window.Preview);
        Assert.False(window.HasGroup);
        Assert.False(window.CanEdit);
        Assert.False(window.BackCommand.CanExecute(null));
        Assert.False(preview.UndoCommand.CanExecute(null));
    }

    [Fact]
    public async Task Disposing_DropsTheList_AndStopsFollowingTheLibraries()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var window = await bed.ComparedAsync("jan.kowalski");
        Assert.Equal(1, Followers(bed.Harness.Views, window));
        Assert.Equal(1, Followers(bed.Filters, window));

        window.Dispose();

        Assert.True(window.List.IsDisposed);
        Assert.Empty(window.Rows);
        Assert.Empty(window.List.Rows);
        Assert.False(window.HasComparison);
        Assert.Equal(0, Followers(bed.Harness.Views, window));
        Assert.Equal(0, Followers(bed.Filters, window));
    }

    // The libraries live as long as the connection: what they hold for the window keeps it alive and working.
    private static int Followers(object library, object window) =>
        ((Delegate?)library.GetType().GetField("Changed", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(library))
            ?.GetInvocationList().Count(handler => ReferenceEquals(handler.Target, window)) ?? 0;

    [Fact]
    public async Task NothingButKeysAndCounts_ReachesTheLog_AndToStringNamesNoValue()
    {
        using var bed = await GroupSyncTestBed.CreateAsync();
        var h = bed.Harness;
        var log = new ListLogger<PageStatusHolder>();
        var lists = new ObjectListServices(h.Sessions, h.Localizer, h.Dispatcher, h.Settings, h.Errors, h.Changes, h.Time, log);
        var services = new DialogServices(
            h.Sessions, h.Localizer, h.Dispatcher, h.Settings, h.Errors, h.Changes, h.Time, h.Dialogs, h.Files, h.Clipboard,
            h.Notifications, h.Coordinator, h.Activities, lists, h.Regional);
        using var window = await bed.OpenAsync(services: services);
        window.SourceKind = GroupSyncSourceKind.Container;
        window.ContainerDn = bed.Company.AccountingOu;
        window.TypedFilter = "(department=Księgowość)";
        await CompareAsync(window);
        window.TypedFilter = string.Empty;
        window.SourceKind = GroupSyncSourceKind.List;
        await ListAsync(window, "jan.kowalski\nsekretny.wpis");
        await CompareAsync(window);
        window.RemoveMissing = true;
        window.AcknowledgeGaps = true;
        await ExecuteAsync(await NextAsync(window));
        await window.SelectGroupAsync(bed.Jan);

        string[] values =
        [
            "kowalski", "Kowalski", "Wiśniewski", "Małgorzata", "Księgowo", "sekretny", "GG_IT", "OU=", "DC=", "department=",
        ];
        Assert.NotEmpty(log.Entries);
        Assert.All(values, value => Assert.DoesNotContain(value, log.AllText, StringComparison.Ordinal));
        var texts = new[] { window.ToString(), window.List.ToString() }.Concat(window.Rows.Select(r => r.ToString()));
        Assert.All(texts, text => Assert.All(values, value => Assert.DoesNotContain(value, text, StringComparison.Ordinal)));
    }
}
