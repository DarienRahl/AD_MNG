using System.Globalization;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// <em>Find card owner</em> (design note docs/dev/phase3-card-lookup.md L1–L14) over the real presentation services and the
/// fake directory with the Polish sample company, serialNumber on person and the custom card attributes (<see cref="B2Harness"/>
/// with the cards schema): the lookup view model, the tones it played, the locator it asks, and helpers that feed lines as the
/// scan box would – at reader speed or at typing speed – and wait for the lookup they start.
/// </summary>
internal sealed class CardOwnerLookupHarness : IDisposable
{
    /// <summary>The time limit of a lookup the tests wait for.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private CardOwnerLookupHarness(B2Harness harness, CardOwnerLookupViewModel lookup, RecordingScanFeedback feedback, ObjectLocator locator)
    {
        Harness = harness;
        Lookup = lookup;
        Feedback = feedback;
        Locator = locator;
    }

    public B2Harness Harness { get; }

    public CardOwnerLookupViewModel Lookup { get; }

    public RecordingScanFeedback Feedback { get; }

    public ObjectLocator Locator { get; }

    public SampleCompany Company => Harness.Company;

    public FakeDirectorySession Session => Harness.Session;

    public CardAssignmentSettings Settings => Harness.Settings.Current.CardAssignment;

    /// <summary>The searches the lookup sent so far.</summary>
    public IReadOnlyList<FakeOperation> Searches => [.. Session.Operations.Where(o => o.Kind == FakeOperationKind.Search)];

    /// <param name="culture">The UI language (default en-US).</param>
    /// <param name="settings">Changes the card settings before the window opens.</param>
    /// <param name="seed">Changes the directory before the window opens.</param>
    /// <param name="confirmed">The card settings are confirmed by a check scan (the default).</param>
    public static async Task<CardOwnerLookupHarness> CreateAsync(
        CultureInfo? culture = null,
        Action<CardAssignmentSettings>? settings = null,
        Action<B2Harness>? seed = null,
        bool confirmed = true)
    {
        var harness = await B2Harness.CreateAsync(culture, cardsSchema: true, cardAttributes: true);
        seed?.Invoke(harness);
        await harness.Settings.UpdateAsync(s =>
        {
            settings?.Invoke(s.CardAssignment);
            if (confirmed)
            {
                s.CardAssignment.Confirm();
            }
        });
        harness.Session.ClearOperations();
        var feedback = new RecordingScanFeedback();
        var locator = new ObjectLocator();
        var lookup = new CardOwnerLookupViewModel(harness.Services, new CardServices(feedback), locator);
        return new CardOwnerLookupHarness(harness, lookup, feedback, locator);
    }

    /// <summary>A line from the reader into the scan box, then the lookup it started.</summary>
    public Task ScanAsync(string line, int gap = 10)
    {
        Lookup.SubmitLine(line, CardWalkHarness.ScanTiming(line, gap));
        return WaitAsync();
    }

    /// <summary>A line typed by hand into the scan box, then the lookup it started.</summary>
    public Task TypeAsync(string line)
    {
        Lookup.SubmitLine(line, CardWalkHarness.TypedTiming(line));
        return WaitAsync();
    }

    /// <summary>Waits for the lookup that runs (or ran last) and for its photos.</summary>
    public async Task WaitAsync()
    {
        await Lookup.Lookup.WaitAsync(Limit, TestContext.Current.CancellationToken);
        await Lookup.PhotoRead.WaitAsync(Limit, TestContext.Current.CancellationToken);
    }

    /// <summary>Seeds the values of a card attribute of a person.</summary>
    public static void Cards(B2Harness harness, string dn, string attribute, params string[] values) =>
        harness.Session.SetValues(dn, attribute, [.. values]);

    /// <summary>The result of a person.</summary>
    public CardOwnerResultViewModel Result(string dn) =>
        Lookup.Results.Single(r => string.Equals(r.DistinguishedName, dn, StringComparison.OrdinalIgnoreCase));

    public void Dispose() => Lookup.Dispose();
}
