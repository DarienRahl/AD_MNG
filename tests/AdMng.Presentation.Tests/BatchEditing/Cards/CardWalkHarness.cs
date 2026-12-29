using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The card walk (design note docs/dev/phase3-card-assignment.md D3–D15) over the real presentation services and the fake
/// directory with the Polish sample company and serialNumber on person (<see cref="B2Harness"/> with the cards schema): the
/// walk view model, the tones it played (<see cref="RecordingScanFeedback"/>) and helpers that feed lines as the scan box
/// would – at reader speed or at typing speed.
/// </summary>
internal sealed class CardWalkHarness : IDisposable
{
    /// <summary>The time limit of a background read the tests wait for.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private CardWalkHarness(B2Harness harness, CardAssignmentViewModel walk, RecordingScanFeedback feedback)
    {
        Harness = harness;
        Walk = walk;
        Feedback = feedback;
    }

    public B2Harness Harness { get; }

    public CardAssignmentViewModel Walk { get; }

    public RecordingScanFeedback Feedback { get; }

    public SampleCompany Company => Harness.Company;

    public FakeDirectorySession Session => Harness.Session;

    public CardAssignmentSettings Settings => Harness.Settings.Current.CardAssignment;

    /// <summary>The default people: Jan, Łukasz, Małgorzata and Grażyna, in that order.</summary>
    public static IReadOnlyList<string> DefaultPeople(SampleCompany company) =>
        [company.JanKowalski, company.LukaszWisniewski, company.MalgorzataWojcik, company.GrazynaDabrowska];

    /// <param name="people">The people of the walk in list order (default <see cref="DefaultPeople"/>).</param>
    /// <param name="culture">The UI language (default en-US).</param>
    /// <param name="settings">Changes the settings before the window opens.</param>
    /// <param name="confirmed">The settings are confirmed (no check scan at the start) – the default.</param>
    /// <param name="seed">Changes the directory before the window opens.</param>
    /// <param name="leftOut">Selected objects of other kinds.</param>
    /// <param name="initialize">Reads the people and waits for the assigned cards (the default).</param>
    /// <param name="caseExactSerialNumber">The fake matches serialNumber case-exactly.</param>
    /// <param name="cardAttributes">The fake's schema has the custom card attributes (docs/dev/phase3-card-lookup.md, FakeSchema.Cards.cs).</param>
    /// <param name="reissue">The window was opened by <em>Assign a new card…</em> of <em>Find card owner</em> (<see cref="CardAssignmentRequest.Reissue"/>).</param>
    public static async Task<CardWalkHarness> CreateAsync(
        Func<SampleCompany, IReadOnlyList<string>>? people = null,
        CultureInfo? culture = null,
        Action<CardAssignmentSettings>? settings = null,
        bool confirmed = true,
        Action<B2Harness>? seed = null,
        int leftOut = 0,
        bool initialize = true,
        bool caseExactSerialNumber = false,
        bool cardAttributes = false,
        bool reissue = false)
    {
        var harness = await B2Harness.CreateAsync(culture, cardsSchema: true, caseExactSerialNumber: caseExactSerialNumber, cardAttributes: cardAttributes);
        seed?.Invoke(harness);
        await harness.Settings.UpdateAsync(s =>
        {
            settings?.Invoke(s.CardAssignment);
            if (confirmed)
            {
                s.CardAssignment.Confirm();
            }
        });
        var feedback = new RecordingScanFeedback();
        var request = new CardAssignmentRequest((people ?? DefaultPeople)(harness.Company)) { LeftOut = leftOut, Reissue = reissue };
        var walk = new CardAssignmentViewModel(harness.Services, request, new CardServices(feedback));
        var result = new CardWalkHarness(harness, walk, feedback);
        if (initialize)
        {
            await result.InitializeAsync();
        }

        return result;
    }

    /// <summary>Reads the people and waits until the cards already assigned are read.</summary>
    public async Task InitializeAsync()
    {
        await Walk.InitializeAsync().WaitAsync(Limit, TestContext.Current.CancellationToken);
        await IndexReadAsync();
    }

    /// <summary>Waits for the read of the cards already assigned that runs (or ran last).</summary>
    public Task IndexReadAsync() => Walk.IndexRead.WaitAsync(Limit, TestContext.Current.CancellationToken);

    /// <summary>A timing at reader speed: one character every <paramref name="gap"/> ms.</summary>
    public static KeyTiming ScanTiming(string line, int gap = 10) => new(Enumerable.Range(0, line.Length).Select(i => 1_000 + (i * gap)));

    /// <summary>A timing at typing speed: one character every 180 ms.</summary>
    public static KeyTiming TypedTiming(string line) => ScanTiming(line, 180);

    /// <summary>A line from the reader into the scan box.</summary>
    public void Scan(string line, int gap = 10) => Walk.SubmitLine(line, ScanTiming(line, gap));

    /// <summary>A line typed by hand into the scan box.</summary>
    public void Type(string line) => Walk.SubmitLine(line, TypedTiming(line));

    /// <summary>The row of a person.</summary>
    public CardPersonRowViewModel Row(string dn) => Walk.Rows.Single(r => string.Equals(r.DistinguishedName, dn, StringComparison.OrdinalIgnoreCase));

    public CardPersonRowViewModel Jan => Row(Company.JanKowalski);

    public CardPersonRowViewModel Lukasz => Row(Company.LukaszWisniewski);

    public CardPersonRowViewModel Malgorzata => Row(Company.MalgorzataWojcik);

    public CardPersonRowViewModel Grazyna => Row(Company.GrazynaDabrowska);

    /// <summary>The objectGUID of a person in the fake directory.</summary>
    public Guid GuidOf(string dn) => Session.Snapshot(dn)!.ObjectGuid!.Value;

    /// <summary>Seeds serialNumber values of a person.</summary>
    public static void Cards(B2Harness harness, string dn, params string[] values) =>
        harness.Session.SetValues(dn, Attr.SerialNumber, [.. values]);

    public void Dispose() => Walk.Dispose();
}
