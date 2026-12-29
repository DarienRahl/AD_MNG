using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.Changes;

/// <summary>
/// The warning of a delete without the AD Recycle Bin in the change plan preview (a note whenever the plan shown deletes, undo
/// plans too, and before the typed confirmation; docs/dev/p3-inactive-delete.md 6), and the preview request's
/// <c>OfferUndo</c> and <c>BeforeExecute</c>.
/// </summary>
public sealed class RecycleBinWarningTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(B2Harness Harness, ChangePlan Plan)> DeletePlanAsync(bool recycleBin, CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        harness.Session.Info = harness.Session.Info with { RecycleBinEnabled = recycleBin };
        var request = new BatchRequest([harness.Company.GrazynaDabrowska], [new DeleteOperation()]) { Title = "Usuń" };
        var plan = await harness.Planner.PlanAsync(harness.Session, request, null, null, Ct);
        return (harness, plan);
    }

    private static ChangePlan CreatePlan(B2Harness harness) => new()
    {
        Server = harness.Session.Info.Server,
        Objects =
        [
            new ObjectPlan
            {
                DistinguishedName = $"OU=Nowa,{harness.Company.CompanyOu}",
                DisplayName = "Nowa",
                Kind = ObjectKind.OrganizationalUnit,
                Changes =
                [
                    new PlannedChange
                    {
                        Action = ChangeAction.Create,
                        Attributes =
                        [
                            new AttributeChange(Attr.ObjectClass, AttributeChangeKind.Replace, [], ["top", "organizationalUnit"]),
                        ],
                    },
                ],
            },
        ],
    };

    private static ChangePlanPreviewViewModel Preview(B2Harness harness, ChangePlanPreviewRequest request) =>
        new(harness.Services, harness.Engines, request);

    [Theory]
    [InlineData("en-US", "Warning: the AD Recycle Bin is not enabled")]
    [InlineData("pl-PL", "Uwaga: Kosz usługi Active Directory nie jest włączony")]
    public async Task APlanThatDeletes_WarnsInTheNotesAndBeforeTheTypedConfirmation(string culture, string warning)
    {
        var (harness, plan) = await DeletePlanAsync(recycleBin: false, CultureInfo.GetCultureInfo(culture));
        using var preview = Preview(harness, new ChangePlanPreviewRequest(plan, "Usuń")
        {
            Notes = ["Notatka"],
            ConfirmationText = "1",
            ConfirmationMessage = "Potwierdź.",
        });

        Assert.Equal(2, preview.Notes.Count);
        Assert.StartsWith(warning, preview.Notes[0], StringComparison.Ordinal);
        Assert.Equal("Notatka", preview.Notes[1]);
        Assert.True(preview.HasNotes);

        await preview.ExecuteCommand.ExecuteAsync(null);

        var typed = Assert.Single(harness.Dialogs.TypedConfirmations);
        Assert.StartsWith(warning, typed.Message, StringComparison.Ordinal);
        Assert.EndsWith(Environment.NewLine + "Potwierdź.", typed.Message, StringComparison.Ordinal);
        Assert.Equal("1", typed.Expected);
    }

    [Fact]
    public async Task APlanThatDeletesWithoutATypedConfirmation_HasTheNote_WhichFollowsTheLanguage()
    {
        // Like the delete of a WMI filter: only the note warns.
        var (harness, plan) = await DeletePlanAsync(recycleBin: false);
        using var preview = Preview(harness, new ChangePlanPreviewRequest(plan, "Usuń"));
        Assert.StartsWith("Warning:", Assert.Single(preview.Notes), StringComparison.Ordinal);

        harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.StartsWith("Uwaga:", Assert.Single(preview.Notes), StringComparison.Ordinal);
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.Empty(harness.Dialogs.TypedConfirmations);
        Assert.False(harness.Session.Exists(harness.Company.GrazynaDabrowska));
    }

    [Fact]
    public async Task WithTheRecycleBin_TheTextsStayAsTheyAre()
    {
        var (harness, plan) = await DeletePlanAsync(recycleBin: true);
        using var preview = Preview(harness, new ChangePlanPreviewRequest(plan, "Usuń")
        {
            Notes = ["Notatka"],
            ConfirmationText = "1",
            ConfirmationMessage = "Potwierdź.",
        });

        Assert.Equal(["Notatka"], preview.Notes);
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal("Potwierdź.", Assert.Single(harness.Dialogs.TypedConfirmations).Message);
    }

    [Fact]
    public async Task APlanThatDeletesNothing_HasNoWarning_AndAnUndoThatDeletesDoes()
    {
        var harness = await B2Harness.CreateAsync();
        harness.Session.Info = harness.Session.Info with { RecycleBinEnabled = false };
        var undo = new PlanConfirmation("1", "Cofnąć?");
        using var preview = Preview(harness, new ChangePlanPreviewRequest(CreatePlan(harness), "Nowa OU") { UndoConfirmation = _ => undo });
        Assert.Empty(preview.Notes);
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.True(preview.IsResultsStep);
        Assert.Empty(preview.Notes);

        preview.UndoCommand.Execute(null);

        Assert.True(preview.IsRollbackPreview);
        Assert.StartsWith("Warning:", Assert.Single(preview.Notes), StringComparison.Ordinal);
        await preview.ExecuteCommand.ExecuteAsync(null);
        var typed = Assert.Single(harness.Dialogs.TypedConfirmations);
        Assert.StartsWith(harness.Localizer[L.Quarantine.Delete.RecycleBinOff], typed.Message, StringComparison.Ordinal);
        Assert.EndsWith("Cofnąć?", typed.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OfferUndoOff_NoUndoAfterTheExecution()
    {
        var harness = await B2Harness.CreateAsync();
        using var preview = Preview(harness, new ChangePlanPreviewRequest(CreatePlan(harness), "Nowa OU") { OfferUndo = false });

        await preview.ExecuteCommand.ExecuteAsync(null);

        Assert.True(preview.IsResultsStep);
        Assert.False(preview.UndoCommand.CanExecute(null));
        Assert.Null(preview.Status.Current.Action);
    }

    [Fact]
    public async Task BeforeExecute_ComesAfterTheTypedConfirmation_AndFalseRunsNothing()
    {
        var (harness, plan) = await DeletePlanAsync(recycleBin: true);
        var asked = new List<int>();
        var answer = false;
        using var preview = Preview(harness, new ChangePlanPreviewRequest(plan, "Usuń")
        {
            ConfirmationText = "1",
            BeforeExecute = () =>
            {
                asked.Add(harness.Dialogs.TypedConfirmations.Count);
                return Task.FromResult(answer);
            },
        });

        // Not asked when the typed confirmation was declined.
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.Empty(asked);

        harness.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal([2], asked);
        Assert.True(preview.IsPreviewStep);
        Assert.True(harness.Session.Exists(harness.Company.GrazynaDabrowska));

        answer = true;
        harness.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.True(preview.IsResultsStep);
        Assert.False(harness.Session.Exists(harness.Company.GrazynaDabrowska));
    }

    [Fact]
    public async Task BeforeExecute_NothingRuns_WhenThePreviewClosedOrThePlanWasInvalidatedMeanwhile()
    {
        var (harness, plan) = await DeletePlanAsync(recycleBin: true);
        ChangePlanPreviewViewModel? closed = null;
        closed = Preview(harness, new ChangePlanPreviewRequest(plan, "Usuń")
        {
            BeforeExecute = () =>
            {
                closed!.Dispose();
                return Task.FromResult(true);
            },
        });
        await closed.ExecuteCommand.ExecuteAsync(null);
        Assert.True(harness.Session.Exists(harness.Company.GrazynaDabrowska));

        ChangePlanPreviewViewModel? outdated = null;
        using (outdated = Preview(harness, new ChangePlanPreviewRequest(plan, "Usuń")
        {
            BeforeExecute = () =>
            {
                outdated!.Invalidate();
                return Task.FromResult(true);
            },
        }))
        {
            await outdated.ExecuteCommand.ExecuteAsync(null);
            Assert.True(outdated.IsPreviewStep);
            Assert.False(outdated.ExecuteCommand.CanExecute(null));
        }

        Assert.True(harness.Session.Exists(harness.Company.GrazynaDabrowska));
    }

    [Fact]
    public async Task BeforeExecute_IsNotAskedForTheUndo()
    {
        var harness = await B2Harness.CreateAsync();
        var asked = 0;
        using var preview = Preview(harness, new ChangePlanPreviewRequest(CreatePlan(harness), "Nowa OU")
        {
            BeforeExecute = () =>
            {
                asked++;
                return Task.FromResult(true);
            },
        });
        await preview.ExecuteCommand.ExecuteAsync(null);
        preview.UndoCommand.Execute(null);
        await preview.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(1, asked);
        Assert.True(preview.IsResultsStep);
        Assert.False(harness.Session.Exists($"OU=Nowa,{harness.Company.CompanyOu}"));
    }
}
