using AdMng.Presentation.BatchEditing.Cards;

namespace AdMng.Presentation.Tests.BatchEditing.Cards;

/// <summary>
/// The walk as a card window of the keyboard (design note docs/dev/phase3-card-lookup.md L3: <see cref="ICardScanTarget"/>,
/// implemented by the walk unchanged) and the walk opened by <em>Assign a new card…</em> of <em>Find card owner</em> (L9:
/// <see cref="CardAssignmentRequest.Reissue"/>).
/// </summary>
public class CardWalkScanTargetTests
{
    private const string CardA = "04A1B2C3";

    [Fact]
    public async Task TheWalk_IsACardScanTarget_ThatTakesLinesOnlyOnItsScanningStep()
    {
        using var w = await CardWalkHarness.CreateAsync();
        ICardScanTarget target = w.Walk;

        Assert.True(target.TakesLines);
        Assert.Same(w.Walk.UndoLastScanCommand, target.UndoCommand);
        Assert.Same(w.Walk.Classifier, target.Classifier);
        Assert.Equal(w.Walk.EndLinesAfterPause, target.EndLinesAfterPause);

        w.Walk.OpenSettingsCommand.Execute(null);
        Assert.False(target.TakesLines);
        w.Walk.CancelSettingsCommand.Execute(null);
        w.Walk.OpenTypedEntryCommand.Execute(null);
        Assert.False(target.TakesLines);
        w.Walk.CloseTypedEntryCommand.Execute(null);
        w.Walk.IsShown = false;
        Assert.False(target.TakesLines);
        w.Walk.IsShown = true;
        Assert.True(target.TakesLines);

        target.SubmitLine(CardA, CardWalkHarness.ScanTiming(CardA));
        Assert.Equal(CardA, w.Jan.Scan?.Value);

        w.Walk.Dispose();
        Assert.False(target.TakesLines);
    }

    [Fact]
    public async Task AReissueWindow_TakesAPersonWithACard_ForThisWindowOnly()
    {
        using var w = await CardWalkHarness.CreateAsync(
            people: c => [c.JanKowalski], reissue: true, seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));

        Assert.Same(w.Jan, w.Walk.CurrentRow);
        Assert.False(w.Settings.IncludePeopleWithCard);

        w.Scan(CardA);
        Assert.Contains("Replaces 0A0B0C0D", w.Jan.MarkerTexts);
        Assert.Equal(Core.Batch.ValueAssignmentKind.Replace, Assert.Single(w.Walk.BuildAssignmentRequest().Assignments).Kind);

        // Apply of the pane without touching the option does not save it.
        w.Walk.OpenSettingsCommand.Execute(null);
        Assert.True(w.Walk.SettingsPane!.IncludePeopleWithCard);
        w.Walk.SettingsPane.Sounds = false;
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);
        Assert.False(w.Settings.IncludePeopleWithCard);
        Assert.False(w.Settings.Sounds);
        Assert.Same(w.Jan, w.Walk.Rows.Single());
        Assert.Equal(CardA, w.Jan.Scan?.Value);
    }

    [Fact]
    public async Task AReissueWindow_SavesTheOption_WhenTheOperatorTurnsItOffThere()
    {
        // The setting is on: a reissue window shows it on too, and turning it off in that window is the operator's choice.
        using var w = await CardWalkHarness.CreateAsync(
            people: c => [c.JanKowalski],
            reissue: true,
            settings: s => s.IncludePeopleWithCard = true,
            seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));

        w.Walk.OpenSettingsCommand.Execute(null);
        Assert.True(w.Walk.SettingsPane!.IncludePeopleWithCard);
        w.Walk.SettingsPane.IncludePeopleWithCard = false;
        await w.Walk.ApplySettingsCommand.ExecuteAsync(null);

        Assert.False(w.Settings.IncludePeopleWithCard);
    }

    [Fact]
    public async Task WithoutReissue_APersonWithACard_IsSkipped()
    {
        using var w = await CardWalkHarness.CreateAsync(
            people: c => [c.JanKowalski], seed: h => CardWalkHarness.Cards(h, h.Company.JanKowalski, "0A0B0C0D"));

        Assert.Null(w.Walk.CurrentRow);
    }
}
