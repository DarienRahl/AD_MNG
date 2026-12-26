using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Filters;
using AdMng.Presentation.GroupSync;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.GroupSync;

/// <summary>
/// The fixture of the group synchronisation tests: the real services and engines of <see cref="B2Harness"/> over the sample
/// company (Polish names). GG_IT has Jan Kowalski and Łukasz Wiśniewski.
/// </summary>
internal sealed class GroupSyncTestBed : IDisposable
{
    private GroupSyncTestBed(B2Harness harness)
    {
        Harness = harness;
        Basket = new BasketService(harness.Sessions, harness.Changes, harness.Dispatcher);
        Filters = new FilterLibrary(harness.Settings);
    }

    public B2Harness Harness { get; }

    public BasketService Basket { get; }

    public FilterLibrary Filters { get; }

    public FakeDirectorySession Session => Harness.Session;

    public SampleCompany Company => Harness.Company;

    public string Jan => Company.JanKowalski;

    public string Lukasz => Company.LukaszWisniewski;

    public string Malgorzata => Company.MalgorzataWojcik;

    public string Grazyna => Company.GrazynaDabrowska;

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<GroupSyncTestBed> CreateAsync(CultureInfo? culture = null)
    {
        var bed = new GroupSyncTestBed(await B2Harness.CreateAsync(culture));
        bed.Session.ClearOperations();
        return bed;
    }

    public GroupSyncViewModel Create(DialogServices? services = null) =>
        new(services ?? Harness.Services, Harness.Engines, Harness.Views, Filters, Basket);

    /// <summary>A window with the group chosen and read (GG_IT by default).</summary>
    public async Task<GroupSyncViewModel> OpenAsync(string? groupDn = null, DialogServices? services = null)
    {
        var window = Create(services);
        await window.SelectGroupAsync(groupDn ?? Company.GroupIt);
        Assert.True(window.HasGroup, window.Status.Current.Message);
        return window;
    }

    /// <summary>Types the list and looks it up.</summary>
    public static async Task ListAsync(GroupSyncViewModel window, string text)
    {
        window.List.Text = text;
        await window.List.PendingRead;
        Assert.True(window.List.FindCommand.CanExecute(null));
        await window.List.FindCommand.ExecuteAsync(null);
    }

    public static async Task<GroupSyncViewModel> CompareAsync(GroupSyncViewModel window)
    {
        Assert.True(window.CompareCommand.CanExecute(null), window.Status.Current.Message);
        await window.CompareCommand.ExecuteAsync(null);
        Assert.True(window.IsComparisonStep, window.Status.Current.Message);
        return window;
    }

    /// <summary>A window on a list source that has compared <paramref name="list"/> with the group.</summary>
    public async Task<GroupSyncViewModel> ComparedAsync(string list, string? groupDn = null)
    {
        var window = await OpenAsync(groupDn);
        await ListAsync(window, list);
        return await CompareAsync(window);
    }

    public static async Task<ChangePlanPreviewViewModel> NextAsync(GroupSyncViewModel window)
    {
        Assert.True(window.NextCommand.CanExecute(null), window.Status.Current.Message);
        await window.NextCommand.ExecuteAsync(null);
        Assert.True(window.IsPreviewStep, window.Status.Current.Message);
        return Assert.IsType<ChangePlanPreviewViewModel>(window.Preview);
    }

    public static async Task ExecuteAsync(ChangePlanPreviewViewModel preview)
    {
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.True(preview.IsResultsStep);
        Assert.Equal(0, preview.Result!.FailedCount);
    }

    /// <summary>The <c>member</c> values of a group as the directory holds them.</summary>
    public string[] Members(string groupDn) => [.. Session.GetValues(groupDn, Attr.Member).Order(StringComparer.Ordinal)];

    public static string[] Ordered(params string[] values) => [.. values.Order(StringComparer.Ordinal)];

    /// <summary>The names of the rows of one result, in the order shown.</summary>
    public static string[] Names(GroupSyncViewModel window, GroupSyncRowResult result) =>
        [.. window.Rows.Where(r => r.Result == result).Select(r => r.Name)];

    public static GroupSyncRowViewModel Row(GroupSyncViewModel window, string name) => window.Rows.Single(r => r.Name == name);

    /// <summary>Keeps the <paramref name="number"/>th search on its way until <paramref name="release"/> is set.</summary>
    public void HoldSearch(int number, TaskCompletionSource reached, TaskCompletionSource release) =>
        Hold(FakeOperationKind.Search, number, reached, release);

    /// <summary>Keeps the <paramref name="number"/>th operation of the kind on its way until <paramref name="release"/> is set.</summary>
    public void Hold(FakeOperationKind kind, int number, TaskCompletionSource reached, TaskCompletionSource release)
    {
        var count = 0;
        Session.BeforeOperationAsync = async operation =>
        {
            if (operation.Kind == kind && Interlocked.Increment(ref count) == number)
            {
                reached.TrySetResult();
                await release.Task.ConfigureAwait(false);
            }
        };
    }

    public void FailSearches() => Session.BeforeOperation = operation =>
    {
        if (operation.Kind == FakeOperationKind.Search)
        {
            throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "The domain controller is gone.");
        }
    };

    public void Dispose() => Basket.Dispose();
}
