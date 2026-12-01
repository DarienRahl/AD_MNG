using System.Globalization;
using AdMng.Core.Audit;
using AdMng.Core.Csv;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.BatchEditing.Cards;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The batch editor in Cards mode (design note docs/dev/phase3-card-assignment.md D2, D14) over the real presentation services,
/// the real Core engines and the fake directory with serialNumber on person (<see cref="B2Harness"/> with the cards schema). The
/// editor is created by a <see cref="DialogViewModelFactory"/> that has the <see cref="CardServices"/> of the window – as the App
/// will register them – so the tones of the walk are those of <see cref="Feedback"/>.
/// </summary>
internal sealed class CardEditorHarness : IDisposable
{
    private CardEditorHarness(B2Harness harness, BatchEditorViewModel editor, RecordingScanFeedback feedback)
    {
        Harness = harness;
        Editor = editor;
        Feedback = feedback;
    }

    public B2Harness Harness { get; }

    public BatchEditorViewModel Editor { get; }

    public CardAssignmentViewModel Walk => Editor.Cards!;

    public RecordingScanFeedback Feedback { get; }

    public SampleCompany Company => Harness.Company;

    public FakeDirectorySession Session => Harness.Session;

    public ScriptedDialogService Dialogs => Harness.Dialogs;

    /// <param name="people">The people of the walk in list order (default <see cref="CardWalkHarness.DefaultPeople"/>).</param>
    /// <param name="settings">Changes the settings before the window opens (they are confirmed: no check scan at the start).</param>
    /// <param name="seed">Changes the directory before the window opens.</param>
    /// <param name="culture">The UI language (default en-US).</param>
    public static async Task<CardEditorHarness> CreateAsync(
        Func<SampleCompany, IReadOnlyList<string>>? people = null,
        Action<CardAssignmentSettings>? settings = null,
        Action<B2Harness>? seed = null,
        CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture, cardsSchema: true);
        seed?.Invoke(harness);
        await harness.Settings.UpdateAsync(s =>
        {
            settings?.Invoke(s.CardAssignment);
            s.CardAssignment.Confirm();
        });
        var feedback = new RecordingScanFeedback();
        var factory = new DialogViewModelFactory(
            harness.Services, harness.Engines, harness.Views, harness.AuditLog, new AuditLogExporter(new CsvCodec()), harness.PowerShell, harness.Theme,
            cards: new CardServices(feedback));
        var request = new BatchEditorRequest([]) { Cards = new CardAssignmentRequest((people ?? CardWalkHarness.DefaultPeople)(harness.Company)) };
        var editor = factory.CreateBatchEditor(request);
        await editor.InitializeAsync().WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await editor.Cards!.IndexRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        return new CardEditorHarness(harness, editor, feedback);
    }

    /// <summary>A line from the reader into the scan box.</summary>
    public void Scan(string line) => Walk.SubmitLine(line, CardWalkHarness.ScanTiming(line));

    /// <summary>A line typed by hand into the scan box.</summary>
    public void Type(string line) => Walk.SubmitLine(line, CardWalkHarness.TypedTiming(line));

    /// <summary>The row of a person.</summary>
    public CardPersonRowViewModel Row(string dn) => Walk.Rows.Single(r => string.Equals(r.DistinguishedName, dn, StringComparison.OrdinalIgnoreCase));

    public CardPersonRowViewModel Jan => Row(Company.JanKowalski);

    public CardPersonRowViewModel Lukasz => Row(Company.LukaszWisniewski);

    public CardPersonRowViewModel Malgorzata => Row(Company.MalgorzataWojcik);

    /// <summary>Waits until the walk read the people and the cards already assigned again (Back from the results).</summary>
    public async Task ReadAgainAsync()
    {
        await Editor.SourceRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
        await Walk.IndexRead.WaitAsync(CardWalkHarness.Limit, TestContext.Current.CancellationToken);
    }

    /// <summary>The message of the close question of the scans not written, answered No (the window stays); null when none was asked.</summary>
    public async Task<string?> DiscardQuestionAsync()
    {
        var asked = Dialogs.AlternativeQuestions.Count;
        Dialogs.AlternativeAnswers.Clear();
        Dialogs.AlternativeAnswers.Enqueue(ConfirmAnswer.No);
        var closes = await Editor.CanCloseAsync();
        Dialogs.AlternativeAnswers.Clear();
        if (Dialogs.AlternativeQuestions.Count == asked)
        {
            Assert.True(closes);
            return null;
        }

        Assert.False(closes);
        return Dialogs.AlternativeQuestions[^1].Message;
    }

    public void Dispose() => Editor.Dispose();
}
