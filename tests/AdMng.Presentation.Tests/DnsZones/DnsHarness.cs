using System.Collections.Specialized;
using System.Globalization;
using AdMng.Core.Csv;
using AdMng.Core.DnsZones.Changes;
using AdMng.Presentation.DnsZones;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>
/// The DNS services of one connection window over the fake directory with the sample zones
/// (<see cref="FakeDirectoryBuilder.AddSampleDns"/>): the real Core readers and the window's UI services of
/// <see cref="B2Harness"/> (en-US by default), the clock at the sample's "now".
/// </summary>
internal sealed class DnsHarness
{
    private DnsHarness(B2Harness b2, bool review)
    {
        B2 = b2;
        ReviewSample = review ? b2.Builder.AddSampleDnsReview() : null;
        Sample = ReviewSample?.Dns ?? b2.Builder.AddSampleDns();
        b2.Time.SetUtcNow(FakeDirectoryBuilder.DnsSampleNow);
        Services = new DnsZonesServices(b2.Services, new CsvCodec(), b2.Engines, Dialogs, new DnsRecordPlanner(b2.Time));
        Factory = new DnsViewModelFactory(Services);
        Services.DocumentRequested += (_, request) => Requests.Add(request);
    }

    public B2Harness B2 { get; }

    public SampleDns Sample { get; }

    /// <summary>The DNs and SIDs of the review sample (only a harness created for the review).</summary>
    public SampleDnsReview? ReviewSample { get; }

    public DnsZonesServices Services { get; }

    public DnsViewModelFactory Factory { get; }

    /// <summary>The record editor and the change plan preview, with scripted answers.</summary>
    public ScriptedDnsDialogs Dialogs { get; } = new();

    /// <summary>The records documents the views asked for.</summary>
    public List<DnsRecordsRequest> Requests { get; } = [];

    public FakeDirectorySession Session => B2.Session;

    public FakeDirectoryBuilder Builder => B2.Builder;

    public static async Task<DnsHarness> CreateAsync(CultureInfo? culture = null) =>
        new(await B2Harness.CreateAsync(culture ?? CultureInfo.GetCultureInfo("en-US")), review: false);

    /// <summary>The sample with the access lists and weak settings of the security review.</summary>
    public static async Task<DnsHarness> CreateForReviewAsync(CultureInfo? culture = null) =>
        new(await B2Harness.CreateAsync(culture ?? CultureInfo.GetCultureInfo("en-US")), review: true);

    /// <summary>A security review that has run.</summary>
    public async Task<DnsReviewDocumentViewModel> OpenReviewAsync()
    {
        var document = Factory.CreateReview();
        await document.LoadAsync();
        return document;
    }

    /// <summary>A loaded zone list.</summary>
    public async Task<DnsZonesDocumentViewModel> OpenZonesAsync()
    {
        var document = Factory.CreateZones();
        await document.LoadAsync();
        return document;
    }

    /// <summary>A loaded records document.</summary>
    public async Task<DnsRecordsDocumentViewModel> OpenRecordsAsync(DnsRecordsRequest request)
    {
        var document = Factory.CreateRecords(request);
        await document.LoadAsync();
        return document;
    }

    public Task<DnsRecordsDocumentViewModel> OpenZoneAsync(string zoneDn, string name) =>
        OpenRecordsAsync(DnsRecordsRequest.ForZone(zoneDn, name));

    /// <summary>The notifications of a collection while <paramref name="action"/> runs.</summary>
    public static async Task<List<NotifyCollectionChangedAction>> NotificationsAsync(INotifyCollectionChanged collection, Func<Task> action)
    {
        var actions = new List<NotifyCollectionChangedAction>();
        NotifyCollectionChangedEventHandler handler = (_, e) => actions.Add(e.Action);
        collection.CollectionChanged += handler;
        try
        {
            await action();
        }
        finally
        {
            collection.CollectionChanged -= handler;
        }

        return actions;
    }

    /// <summary>A temporary CSV file, removed when disposed.</summary>
    public static TempCsv CsvFile() => new();

    internal sealed class TempCsv : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"admng-dns-{Guid.NewGuid():N}.csv");

        public void Dispose() => File.Delete(Path);
    }
}
