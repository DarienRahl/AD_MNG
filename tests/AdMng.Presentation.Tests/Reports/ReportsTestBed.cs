using System.Globalization;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Lists;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Reports;
using AdMng.Presentation.Services;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Reports;

/// <summary>
/// The fixture of the report view model tests: the real services of <see cref="B2Harness"/> over the sample company (Polish
/// names), the window's basket, a recording <em>Show in the tree</em> and a diagnostic log that keeps what the status lines
/// write.
/// </summary>
internal sealed class ReportsTestBed : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "admng-reports-" + Guid.NewGuid().ToString("N"));

    private ReportsTestBed(B2Harness harness)
    {
        Harness = harness;
        Basket = new BasketService(harness.Sessions, harness.Changes, harness.Dispatcher);
        Locator.Requested += (_, dn) => Located.Add(dn);
        var lists = new ObjectListServices(
            harness.Sessions, harness.Localizer, harness.Dispatcher, harness.Settings, harness.Errors, harness.Changes, harness.Time, Log);
        Services = new DialogServices(
            harness.Sessions, harness.Localizer, harness.Dispatcher, harness.Settings, harness.Errors, harness.Changes, harness.Time,
            harness.Dialogs, harness.Files, harness.Clipboard, harness.Notifications, harness.Coordinator, harness.Activities, lists,
            harness.Regional);
    }

    public B2Harness Harness { get; }

    public DialogServices Services { get; }

    public BasketService Basket { get; }

    public ObjectLocator Locator { get; } = new();

    public List<string> Located { get; } = [];

    /// <summary>What the status lines wrote to the diagnostic log.</summary>
    public ListLogger<PageStatusHolder> Log { get; } = new();

    public FakeDirectorySession Session => Harness.Session;

    public FakeDirectoryBuilder Builder => Harness.Builder;

    public SampleCompany Company => Harness.Company;

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    public static async Task<ReportsTestBed> CreateAsync(CultureInfo? culture = null)
    {
        var bed = new ReportsTestBed(await B2Harness.CreateAsync(culture));
        bed.Session.ClearOperations();
        return bed;
    }

    public LargeGroupsViewModel CreateLargeGroups(bool locator = true) => new(Services, new CsvCodec(), Basket, locator ? Locator : null);

    public ContainerCountsViewModel CreateContainers(bool locator = true) => new(Services, new CsvCodec(), locator ? Locator : null);

    public MembershipReportViewModel CreateMembership(params string[] selection) =>
        new(Services, new CsvCodec(), Basket, selection.Length == 0 ? null : MembershipReportStart.ForSelection(Selected(selection)));

    /// <summary>The DNs as a list hands them over, with the kind of each object (a DN unknown here is a user).</summary>
    public IReadOnlyList<(string DistinguishedName, ObjectKind Kind)> Selected(params string[] dns) => [.. dns.Select(dn => (dn, KindOf(dn)))];

    private ObjectKind KindOf(string dn) =>
        dn == Company.Computer1 || dn == Company.Computer2 || dn == Company.Laptop ? ObjectKind.Computer
        : dn == Company.GroupIt || dn == Company.GroupAccounting || dn == Company.GroupSales || dn == Company.GroupAll ? ObjectKind.Group
        : ObjectKind.User;

    public async Task AddToBasketAsync(params string[] dns) => await Basket.AddAsync(dns, Token);

    public int Searches => Session.Operations.Count(o => o.Kind == FakeOperationKind.Search);

    /// <summary>A file of the test's own temporary folder, the next one the "save" dialog gives back.</summary>
    public string SaveTo(string name)
    {
        Directory.CreateDirectory(_folder);
        return Harness.Files.NextSavePath = Path.Combine(_folder, name);
    }

    /// <summary>The lines of an exported file (without the byte order mark).</summary>
    public static IReadOnlyList<string> Lines(string path) =>
        File.ReadAllText(path).TrimStart('\uFEFF').Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Waits for the <paramref name="number"/>th call of a kind and keeps it on its way until <paramref name="release"/> is set.</summary>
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

    public void Dispose()
    {
        Basket.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }
}
