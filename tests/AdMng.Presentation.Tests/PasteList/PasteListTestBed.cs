using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Presentation.Correspondence;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Tests.AccountReview;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.PasteList;

/// <summary>
/// The fixture of the paste list and basket tests: the real services of <see cref="B2Harness"/> over the sample company
/// (Polish names), the connection window's <see cref="BasketService"/> and recording launchers.
/// </summary>
internal sealed class PasteListTestBed : IDisposable
{
    private PasteListTestBed(B2Harness harness)
    {
        Harness = harness;
        Basket = new BasketService(harness.Sessions, harness.Changes, harness.Dispatcher);
    }

    public B2Harness Harness { get; }

    public BasketService Basket { get; }

    public RecordingMessageLauncher Messages { get; } = new();

    public RecordingCorrespondence Correspondence { get; } = new();

    public FakeDirectorySession Session => Harness.Session;

    public SampleCompany Company => Harness.Company;

    public string Jan => Company.JanKowalski;

    public string Lukasz => Company.LukaszWisniewski;

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <param name="culture">UI language (default en-US).</param>
    /// <param name="onDomainController">Connected to a session that "Change domain controller" may close.</param>
    public static async Task<PasteListTestBed> CreateAsync(CultureInfo? culture = null, bool onDomainController = false)
    {
        var bed = new PasteListTestBed(onDomainController
            ? await B2Harness.CreateOnDomainControllerAsync(culture: culture)
            : await B2Harness.CreateAsync(culture));
        bed.Session.ClearOperations();
        return bed;
    }

    public PasteListViewModel CreatePaste() => new(Harness.Services, Basket);

    public BasketViewModel CreateBasket(bool launchers = true) =>
        new(Harness.Services, Basket, launchers ? Messages : null, launchers ? Correspondence : null);

    /// <summary>A paste window with <paramref name="text"/> typed in and read.</summary>
    public async Task<PasteListViewModel> TypeAsync(string text)
    {
        var window = CreatePaste();
        await ChangeTextAsync(window, text);
        return window;
    }

    public static async Task ChangeTextAsync(PasteListViewModel window, string text)
    {
        window.Text = text;
        await window.PendingRead;
    }

    public static async Task<PasteListViewModel> FindAsync(PasteListViewModel window)
    {
        Assert.True(window.FindCommand.CanExecute(null));
        await window.FindCommand.ExecuteAsync(null);
        return window;
    }

    public async Task<PasteListViewModel> FoundAsync(string text) => await FindAsync(await TypeAsync(text));

    /// <summary>A second user of the same name in OU "Poczta", so that the name matches two objects.</summary>
    public string AddNamesake()
    {
        var ou = Harness.Builder.AddOu("Poczta", Company.CompanyOu);
        return Harness.Builder.AddUser("Jan", "Kowalski", ou, new Dictionary<string, object?>
        {
            [Attr.SamAccountName] = "jan.kowalski2",
            [Attr.UserPrincipalName] = "jan.kowalski2@contoso.test",
        });
    }

    public async Task AddToBasketAsync(params string[] dns) => await Basket.AddAsync(dns, Token);

    /// <summary>Waits for a search to be started by the window and keeps it on its way until <paramref name="release"/> is set.</summary>
    public void HoldSearch(int number, TaskCompletionSource reached, TaskCompletionSource release)
    {
        var count = 0;
        Session.BeforeOperationAsync = async operation =>
        {
            if (operation.Kind == FakeOperationKind.Search && Interlocked.Increment(ref count) == number)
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

    /// <summary>Records what the basket hands to correspondence.</summary>
    internal sealed class RecordingCorrespondence : ICorrespondenceLauncher
    {
        public List<CorrespondenceRequest> Requests { get; } = [];

        public Task ShowCorrespondenceAsync(CorrespondenceRequest request)
        {
            Requests.Add(request);
            return Task.CompletedTask;
        }
    }
}
