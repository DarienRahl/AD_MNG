using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Core.PowerShell;
using AdMng.Presentation.Changes;
using AdMng.Presentation.PowerShell;
using AdMng.Testing;
using static AdMng.Presentation.Tests.PowerShell.PowerShellWindowTestSupport;

namespace AdMng.Presentation.Tests.PowerShell;

/// <summary>
/// The pending change plan of the PowerShell window (track R, stage R2; docs/dev/r2-powershell-writes.md 6): what its view model
/// shows, what it plans for the engine, its preview and confirmation, what leaves it after an execution and when the window asks
/// before it is closed - over the real planner, executor and rollback of the fake directory.
/// </summary>
public sealed partial class PendingPlanTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Fixture
    {
        private Fixture(PowerShellHarness harness, PowerShellWindowViewModel window, FakePendingPlanDialogs dialogs)
        {
            Harness = harness;
            Window = window;
            Dialogs = dialogs;
        }

        public PowerShellHarness Harness { get; }

        public PowerShellWindowViewModel Window { get; }

        public FakePendingPlanDialogs Dialogs { get; }

        public PendingPlanViewModel Plan => Window.PendingPlan;

        public FakeDirectorySession Directory => Harness.Directory.Session;

        public SampleCompany Company => Harness.Directory.Company;

        public static async Task<Fixture> CreateAsync(CultureInfo? culture = null)
        {
            var harness = await PowerShellHarness.CreateAsync(culture);
            var dialogs = new FakePendingPlanDialogs();
            var window = await harness.OpenAsync(harness.WithPlan(dialogs));
            return new Fixture(harness, window, dialogs);
        }

        /// <summary>What a command of the plan does: the object and its operations go into the set.</summary>
        public async Task<PendingTarget> AddAsync(string dn, params BatchOperation[] operations)
        {
            var obj = await Directory.GetAsync(dn, [Attr.ObjectClass, Attr.Name, Attr.ObjectGuid], Ct);
            Assert.NotNull(obj);
            var target = new PendingTarget(obj.ObjectGuid!.Value, obj.DistinguishedName, obj.Name, obj.Kind);
            var previous = Plan.Changes.Snapshot().FirstOrDefault(c => c.Target.ObjectGuid == target.ObjectGuid)?.Operations ?? [];
            var outcome = Plan.Changes.TryUpdate([new PendingUpdate(target, previous, PendingOperations.Append(previous, operations))]);
            Assert.Equal(PendingUpdateOutcome.Applied, outcome);
            return target;
        }

        /// <summary>Runs Preview and waits until the preview window closed.</summary>
        public Task PreviewAsync() => Plan.PreviewCommand.ExecuteAsync(null);

        /// <summary>The operator presses Execute in the preview.</summary>
        public static async Task ExecuteAsync(ChangePlanPreviewViewModel preview) => await preview.ExecuteCommand.ExecuteAsync(null);
    }

    private static BatchOperation Description(string text) => new SetAttributeOperation(Attr.Description, text);

    // ---- What the window shows -----------------------------------------------------------------------------------

    [Fact]
    public async Task TheSetShowsItsCountsAndSummary_AlsoFromAnotherThread_AndInPolish()
    {
        var f = await Fixture.CreateAsync();
        Assert.False(f.Plan.IsVisible);
        Assert.Equal(string.Empty, f.Plan.Summary);
        Assert.False(f.Plan.PreviewCommand.CanExecute(null));
        Assert.False(f.Plan.ClearCommand.CanExecute(null));

        // The engine fills the set on the pipeline thread.
        var invocations = f.Harness.Directory.Dispatcher.InvokeCount;
        await Task.Run(() => f.AddAsync(f.Company.JanKowalski, Description("a"), new SetAttributeOperation(Attr.Department, "IT")), Ct);
        await Task.Run(() => f.AddAsync(f.Company.LukaszWisniewski, Description("b")), Ct);

        Assert.True(f.Harness.Directory.Dispatcher.InvokeCount >= invocations + 2, "the change did not go through the UI thread");
        Assert.True(f.Plan.IsVisible);
        Assert.Equal(3, f.Plan.OperationCount);
        Assert.Equal(2, f.Plan.ObjectCount);
        Assert.Equal("Pending plan: 3 changes, 2 objects.", f.Plan.Summary);
        Assert.True(f.Plan.PreviewCommand.CanExecute(null));
        Assert.True(f.Plan.ClearCommand.CanExecute(null));

        f.Harness.Directory.Localizer.SetCulture(Polish);
        Assert.Equal("Plan zmian: 3 zmiany, 2 obiekty.", f.Plan.Summary);

        f.Plan.ClearCommand.Execute(null);

        Assert.Equal(0, f.Plan.Changes.Count);
        Assert.False(f.Plan.IsVisible);
        Assert.Equal(0, f.Plan.ObjectCount);
        Assert.False(f.Plan.ClearCommand.CanExecute(null));
        Assert.False(f.Plan.PreviewCommand.CanExecute(null));
        Assert.Empty(f.Directory.Writes);
    }

    // ---- The engine's host ---------------------------------------------------------------------------------------

    [Fact]
    public async Task TheSessionGetsTheWindowsPlanAsItsPlanHost_OnlyWhenThereIsAPreviewWindow()
    {
        var with = await Fixture.CreateAsync();
        Assert.True(with.Plan.CanHost);
        Assert.Same(with.Plan, with.Harness.Factory.Requests.Single().PlanHost);

        var without = await PowerShellHarness.CreateAsync();
        using var window = await without.OpenAsync();
        Assert.False(window.PendingPlan.CanHost);
        Assert.Null(without.Factory.Requests.Single().PlanHost);
        Assert.False(window.PendingPlan.RequestPreview());
    }

    [Fact]
    public async Task PlanAsync_PlansTheGivenObjectsOnTheWindowsSession_ReadingOnly()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        await f.AddAsync(f.Company.LukaszWisniewski, Description("other"));
        IPowerShellPlanHost host = f.Plan;

        var plan = await Task.Run(() => host.PlanAsync([host.Changes.Snapshot()[1]], Ct), Ct);

        Assert.Equal(f.Directory.Info.Server, plan.Server);
        Assert.Equal(f.Company.LukaszWisniewski, Assert.Single(plan.Objects).DistinguishedName);
        Assert.Empty(f.Directory.Writes);
    }

    [Fact]
    public async Task PlanAsync_RefusesAfterTheSessionEnded()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        var changes = f.Plan.Changes.Snapshot();

        await f.Harness.Directory.Sessions.DisconnectAsync();

        var error = await Assert.ThrowsAsync<DirectoryException>(() => f.Plan.PlanAsync(changes, Ct));
        Assert.Equal(f.Harness.Directory.Localizer[Presentation.Localization.L.WindowSession.Ended], error.Message);
    }

    [Fact]
    public async Task Describe_IsTheLocalizedTextOfTheIssue()
    {
        var f = await Fixture.CreateAsync(Polish);

        var text = f.Plan.Describe(new ValidationIssue(IssueSeverity.Error, IssueCodes.PendingPlanConflict, "english"));

        Assert.StartsWith("Ta zmiana potrzebuje obiektu", text, StringComparison.Ordinal);
    }

    // ---- The panel: the objects and the warnings -----------------------------------------------------------------

    [Fact]
    public async Task ThePanelListsTheObjectsAndTheirChanges_InTheOrderOfTheCommands_InTheWindowsLanguage()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, new SetValuesOperation(Attr.Description, ["a"]), new SetAccountEnabledOperation(false),
            new AddToGroupsOperation([f.Company.GroupAccounting]));
        await f.AddAsync(f.Company.LukaszWisniewski, new RemoveFromGroupsOperation([f.Company.GroupIt]), new RenameOperation("Łukasz {{W}}"),
            new ClearAttributeOperation(Attr.Title), new UnlockAccountOperation());

        var first = f.Plan.Items[0];
        Assert.Equal("Jan Kowalski", first.Name);
        Assert.Equal(f.Company.JanKowalski, first.DistinguishedName);
        Assert.Equal("Set description, Disable account, Add to group GG_Ksiegowosc", first.Changes);
        Assert.Equal(PendingPlanItemState.Ready, first.State);
        Assert.Null(first.Note);
        Assert.Equal("Remove from group GG_IT, Rename to Łukasz {W}, Clear title, Unlock account", f.Plan.Items[1].Changes);
        Assert.Empty(f.Plan.Warnings);
        Assert.False(f.Plan.HasWarnings);

        // Nothing of a row goes into a log.
        Assert.DoesNotContain("Kowalski", first.ToString(), StringComparison.Ordinal);

        f.Harness.Directory.Localizer.SetCulture(Polish);
        f.Window.PendingPlan.Refresh();
        Assert.Equal("Ustawienie atrybutu description, Wyłączenie konta, Dodanie do grupy GG_Ksiegowosc", f.Plan.Items[0].Changes);

        f.Plan.ClearCommand.Execute(null);
        Assert.Empty(f.Plan.Items);
        Assert.Empty(f.Directory.Writes);
    }

    [Fact]
    public async Task ThePanelSaysWhatWillBeDeletedAndMoved()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, new MoveOperation(f.Company.AccountingOu));
        await f.AddAsync(f.Company.LukaszWisniewski, new DeleteOperation());

        Assert.Equal(["The plan deletes 1 object.", "The plan moves 1 object."], f.Plan.Warnings);
        Assert.True(f.Plan.HasWarnings);
        Assert.Equal("Move to Księgowość", f.Plan.Items[0].Changes);
        Assert.Equal("Delete", f.Plan.Items[1].Changes);

        f.Plan.ClearCommand.Execute(null);
        Assert.Empty(f.Plan.Warnings);
        Assert.False(f.Plan.HasWarnings);
    }

    [Fact]
    public async Task WhatAPlanningFoundIsSaidOnItsRow_UntilTheOperationsOfTheObjectChange()
    {
        var f = await Fixture.CreateAsync();
        var missing = "CN=Brak,OU=Grupy,OU=Firma,DC=contoso,DC=test";
        await f.AddAsync(f.Company.JanKowalski, new AddToGroupsOperation([missing]));
        Assert.Equal(PendingPlanItemState.Ready, Assert.Single(f.Plan.Items).State);

        await f.PreviewAsync();

        var item = Assert.Single(f.Plan.Items);
        Assert.Equal(PendingPlanItemState.Error, item.State);
        Assert.False(string.IsNullOrEmpty(item.Note));
        Assert.Contains(item.Note!, item.AccessibleName, StringComparison.Ordinal);
        Assert.Equal(["Will not run: 1 object. The preview shows why."], f.Plan.Warnings);

        // A later command changes the operations: what was found before says nothing about them.
        await f.AddAsync(f.Company.JanKowalski, new SetValuesOperation(Attr.Description, ["x"]));

        Assert.Equal(PendingPlanItemState.Ready, Assert.Single(f.Plan.Items).State);
        Assert.Empty(f.Plan.Warnings);
    }

    [Fact]
    public async Task ThePlanningOfACommandIsKeptForItsRow_AlsoWhenARefusedCommandPlannedOtherOperationsSince()
    {
        var f = await Fixture.CreateAsync();
        var missing = "CN=Brak,OU=Grupy,OU=Firma,DC=contoso,DC=test";
        var target = await f.AddAsync(f.Company.JanKowalski, new AddToGroupsOperation([missing]));
        IPowerShellPlanHost host = f.Plan;
        await host.PlanAsync(host.Changes.Snapshot(), Ct);
        await host.PlanAsync([new PendingChange(target, [new DeleteOperation()])], Ct);

        f.Plan.Refresh();

        Assert.Equal(PendingPlanItemState.Error, Assert.Single(f.Plan.Items).State);
        Assert.Empty(f.Directory.Writes);
    }

    [Fact]
    public async Task TheWelcomeSaysWhatTheWriteCommandsDo_OnlyWhereThereAreSuch()
    {
        var with = await Fixture.CreateAsync();
        Assert.Contains(with.Window.Output.Lines, line => line.Text.StartsWith("Commands that change objects", StringComparison.Ordinal));

        var without = await PowerShellHarness.CreateAsync();
        using var window = await without.OpenAsync();
        Assert.DoesNotContain(window.Output.Lines, line => line.Text.StartsWith("Commands that change objects", StringComparison.Ordinal));
    }

    // ---- Preview and execution -----------------------------------------------------------------------------------

    [Fact]
    public async Task Preview_ShowsTheWholePlanWithFreshValues_AndNothingRunsUntilExecute()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        await f.AddAsync(f.Company.LukaszWisniewski, Description("other"));
        string? title = null;
        f.Dialogs.Operator = preview =>
        {
            title = preview.ChangeTitle;
            Assert.Equal(2, preview.Plan.Objects.Count);
            Assert.Equal(f.Directory.Info.Server, preview.Plan.Server);
            Assert.NotEmpty(preview.Rows);
            return Task.CompletedTask;
        };

        await f.PreviewAsync();

        // A command can open this preview while the operator types: Enter does not execute it.
        Assert.False(f.Dialogs.Shown[0].IsExecuteDefault);
        Assert.True(new ChangePlanPreviewRequest(f.Dialogs.Shown[0].Plan, "t").ExecuteByEnter);
        Assert.Equal("PowerShell change plan", title);
        Assert.Empty(f.Directory.Writes);
        Assert.Equal(2, f.Plan.Changes.Count);
        Assert.False(f.Plan.IsPreviewing);
        Assert.True(f.Dialogs.Shown[0].IsDisposed);
    }

    [Fact]
    public async Task AfterExecution_SucceededObjectsLeaveTheSet_FailedOnesStay()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        await f.AddAsync(f.Company.LukaszWisniewski, Description("other"));
        f.Directory.FailNext(FakeOperationKind.Modify, f.Company.LukaszWisniewski, DirectoryErrorKind.AccessDenied);
        f.Dialogs.Operator = Fixture.ExecuteAsync;

        await f.PreviewAsync();

        Assert.Equal("new", f.Harness.Directory.Value(f.Company.JanKowalski, Attr.Description));
        var left = Assert.Single(f.Plan.Changes.Snapshot());
        Assert.Equal(f.Company.LukaszWisniewski, left.Target.DistinguishedName);
        Assert.Equal(1, f.Plan.ObjectCount);
        Assert.Equal(1, f.Plan.OperationCount);

        // A small change of attributes is not confirmed by typing.
        Assert.Empty(f.Harness.Directory.Dialogs.TypedConfirmations);
    }

    [Fact]
    public async Task AnOperationAddedWhileThePreviewIsOpen_Stays()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        f.Dialogs.Operator = async preview =>
        {
            await f.AddAsync(f.Company.JanKowalski, new SetAttributeOperation(Attr.Department, "IT"));
            await Fixture.ExecuteAsync(preview);
        };

        await f.PreviewAsync();

        var left = Assert.Single(f.Plan.Changes.Snapshot());
        var operation = Assert.IsType<SetAttributeOperation>(Assert.Single(left.Operations));
        Assert.Equal(Attr.Department, operation.Attribute);
    }

    [Fact]
    public async Task UndoingInThePreview_DoesNotBringTheChangesBack_AndUsesTheFirstExecution()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        await f.AddAsync(f.Company.LukaszWisniewski, Description("other"));
        f.Directory.FailNext(FakeOperationKind.Modify, f.Company.LukaszWisniewski, DirectoryErrorKind.AccessDenied);
        var before = f.Harness.Directory.Value(f.Company.JanKowalski, Attr.Description);
        f.Dialogs.Operator = async preview =>
        {
            await Fixture.ExecuteAsync(preview);
            preview.UndoCommand.Execute(null);
            Assert.True(preview.IsRollbackPreview);
            await Fixture.ExecuteAsync(preview);
        };

        await f.PreviewAsync();

        Assert.Equal(before, f.Harness.Directory.Value(f.Company.JanKowalski, Attr.Description));

        // Jan's change was applied once, so it left the set although it was undone; Łukasz's never ran and stays.
        Assert.Equal(f.Company.LukaszWisniewski, Assert.Single(f.Plan.Changes.Snapshot()).Target.DistinguishedName);
    }

    [Fact]
    public async Task APlanThatMovesAnObject_IsConfirmedByTypingItsCount_AndDecliningRunsNothing()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, new MoveOperation(f.Company.AccountingOu));
        f.Harness.Directory.Dialogs.TypedConfirmAnswers.Enqueue(false);
        f.Dialogs.Operator = Fixture.ExecuteAsync;

        await f.PreviewAsync();

        var asked = Assert.Single(f.Harness.Directory.Dialogs.TypedConfirmations);
        Assert.Equal("1", asked.Expected);
        Assert.Equal("PowerShell change plan", asked.Title);
        Assert.Contains("contoso.test", asked.Message, StringComparison.Ordinal);
        Assert.Contains("PowerShell change plan", asked.Message, StringComparison.Ordinal);
        Assert.Empty(f.Directory.Writes);
        Assert.Equal(1, f.Plan.Changes.Count);
    }

    [Fact]
    public async Task MoreObjectsThanTheThreshold_AreConfirmedByTyping_AndAcceptingRunsThem()
    {
        var f = await Fixture.CreateAsync();
        await f.Harness.Directory.Settings.UpdateAsync(s => s.ConfirmationThreshold = 1, Ct);
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        await f.AddAsync(f.Company.LukaszWisniewski, Description("other"));
        f.Harness.Directory.Dialogs.TypedConfirmAnswers.Enqueue(true);
        f.Dialogs.Operator = Fixture.ExecuteAsync;

        await f.PreviewAsync();

        Assert.Equal("2", Assert.Single(f.Harness.Directory.Dialogs.TypedConfirmations).Expected);
        Assert.Equal(0, f.Plan.Changes.Count);
        Assert.False(f.Plan.IsVisible);
        Assert.Equal("other", f.Harness.Directory.Value(f.Company.LukaszWisniewski, Attr.Description));
    }

    [Fact]
    public async Task APlanThatCannotBeMade_IsSaid_AndNoPreviewOpens()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        f.Directory.FailNext(FakeOperationKind.Get, f.Company.JanKowalski, DirectoryErrorKind.ServerUnavailable);

        await f.PreviewAsync();

        Assert.Empty(f.Dialogs.Shown);
        var error = Assert.Single(f.Harness.Directory.Dialogs.Errors);
        Assert.Equal("PowerShell change plan", error.Title);
        Assert.Equal(1, f.Plan.Changes.Count);
        Assert.False(f.Plan.IsPreviewing);
    }

    [Fact]
    public async Task PlanningThePreview_SaysHowFarItIs_AlsoInPolish()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        await f.AddAsync(f.Company.LukaszWisniewski, Description("other"));
        var texts = new List<string>();
        f.Plan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PendingPlanViewModel.PlanningText))
            {
                texts.Add(f.Plan.PlanningText);
            }
        };

        await f.PreviewAsync();

        Assert.Contains("Checking the changes…", texts);
        Assert.Contains("Checking the changes: 2 of 2…", texts);
        Assert.Equal(string.Empty, f.Plan.PlanningText);
        Assert.False(f.Plan.IsPlanning);

        f.Harness.Directory.Localizer.SetCulture(Polish);
        texts.Clear();
        await f.PreviewAsync();

        Assert.Contains("Sprawdzanie zmian: 2 z 2…", texts);
    }

    [Fact]
    public async Task ThePlanningOfAPreview_CanBeStopped_AndThenNothingOpens()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        Assert.False(f.Plan.CancelPreviewCommand.CanExecute(null));
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Directory.BeforeOperationAsync = operation =>
        {
            reading.TrySetResult();
            return release.Task;
        };

        var preview = f.PreviewAsync();
        await reading.Task.WaitAsync(Limit, Ct);
        Assert.True(f.Plan.IsPlanning);
        Assert.True(f.Plan.CancelPreviewCommand.CanExecute(null));

        f.Plan.CancelPreviewCommand.Execute(null);
        release.SetResult();
        await preview.WaitAsync(Limit, Ct);

        Assert.Empty(f.Dialogs.Shown);
        Assert.Empty(f.Harness.Directory.Dialogs.Errors);
        Assert.Equal(1, f.Plan.Changes.Count);
        Assert.False(f.Plan.IsPlanning);
        Assert.False(f.Plan.IsPreviewing);
        Assert.False(f.Plan.CancelPreviewCommand.CanExecute(null));
        Assert.True(f.Plan.PreviewCommand.CanExecute(null));
    }

    [Fact]
    public async Task ClosingTheWindowWhileThePreviewIsPlanned_OpensNothing()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Directory.BeforeOperationAsync = operation =>
        {
            reading.TrySetResult();
            return release.Task;
        };

        var preview = f.PreviewAsync();
        await reading.Task.WaitAsync(Limit, Ct);
        f.Window.Dispose();
        release.SetResult();
        await preview.WaitAsync(Limit, Ct);

        Assert.Empty(f.Dialogs.Shown);
        Assert.Empty(f.Harness.Directory.Dialogs.Errors);
    }

    [Fact]
    public async Task RequestPreview_IsFalseWithoutAnything_AndOpensThePreviewWithoutWaiting()
    {
        var f = await Fixture.CreateAsync();
        Assert.False(f.Plan.RequestPreview());

        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Dialogs.Operator = _ => release.Task;

        // Called on the pipeline thread, it returns while the preview is still open.
        Assert.True(await Task.Run(f.Plan.RequestPreview, Ct));
        var preview = await f.Dialogs.Opened.WaitAsync(Limit, Ct);
        Assert.True(f.Plan.IsPreviewing);
        Assert.False(f.Plan.PreviewCommand.CanExecute(null));
        Assert.Single(preview.Plan.Objects);

        release.SetResult();
        await UntilAsync(f.Plan, () => !f.Plan.IsPreviewing);
        Assert.Single(f.Dialogs.Shown);
    }

    // ---- The end of the window and of the session ----------------------------------------------------------------

    [Fact]
    public async Task ClosingAWindowWithAPlan_AsksFirst_AndAnEmptyPlanAsksNothing()
    {
        var f = await Fixture.CreateAsync();
        Assert.True(await f.Window.CanCloseAsync());
        Assert.DoesNotContain(f.Harness.Directory.Dialogs.Shown, s => s.StartsWith("confirm:", StringComparison.Ordinal));

        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        f.Harness.Directory.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await f.Window.CanCloseAsync());

        var question = f.Harness.Directory.Dialogs.Shown[^1];
        Assert.Contains("Pending plan: 1 change, 1 object.", question, StringComparison.Ordinal);
        Assert.Contains("discards it", question, StringComparison.Ordinal);
        Assert.True(f.Harness.Directory.Dialogs.ConfirmDestructive[^1]);

        f.Harness.Directory.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await f.Window.CanCloseAsync());
        Assert.Empty(f.Directory.Writes);
    }

    [Fact]
    public async Task AfterTheSessionEnded_PreviewIsDisabled()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));
        Assert.True(f.Plan.PreviewCommand.CanExecute(null));

        await f.Harness.Directory.Sessions.DisconnectAsync();

        Assert.True(f.Window.IsSessionEnded);
        Assert.False(f.Plan.PreviewCommand.CanExecute(null));
        Assert.False(f.Plan.RequestPreview());
        await f.PreviewAsync();
        Assert.Empty(f.Dialogs.Shown);
        Assert.True(f.Plan.ClearCommand.CanExecute(null));
    }

    [Fact]
    public async Task ADisposedWindow_IgnoresWhatStillComes()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, Description("new"));

        f.Window.Dispose();

        Assert.False(f.Plan.RequestPreview());
        f.Plan.Changes.Clear();
        Assert.Equal(1, f.Plan.ObjectCount);
    }
}
