using System.Collections.Concurrent;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Services;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Tests.TestDoubles;

/// <summary>
/// Planner double: records requests and builds one executable object plan per target (a Modify step), unless a
/// custom <see cref="PlanFactory"/> is set (e.g. to return validation errors).
/// </summary>
internal sealed class RecordingChangePlanner : IChangePlanner
{
    private readonly ConcurrentQueue<BatchRequest> _requests = new();

    public IReadOnlyList<BatchRequest> Requests => [.. _requests];

    public Func<BatchRequest, ChangePlan>? PlanFactory { get; set; }

    /// <summary>Awaited before the plan is built (on the planning thread) - lets a test change the session meanwhile.</summary>
    public Func<CancellationToken, Task>? BeforePlan { get; set; }

    public async Task<ChangePlan> PlanAsync(IDirectorySession session, BatchRequest request, PlanningOptions? options, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        _requests.Enqueue(request);
        if (BeforePlan is { } before)
        {
            await before(cancellationToken);
        }

        return PlanFactory?.Invoke(request) ?? DefaultPlan(request);
    }

    public static ChangePlan DefaultPlan(BatchRequest request) => new()
    {
        Title = request.Title,
        Objects = [.. request.TargetDns.Select(dn => new ObjectPlan
        {
            DistinguishedName = dn,
            DisplayName = DistinguishedName.Parse(dn).Name,
            Changes = [.. request.Operations.Select(ToChange)],
        })],
    };

    public static ObjectPlan WithIssue(string dn, IssueSeverity severity, string code, string? attribute = null) => new()
    {
        DistinguishedName = dn,
        DisplayName = DistinguishedName.Parse(dn).Name,
        Changes = [new PlannedChange { Action = ChangeAction.Modify, Attributes = [new AttributeChange("description", AttributeChangeKind.Replace, [], ["x"])] }],
        Issues = [new ValidationIssue(severity, code, $"English detail for {code}", attribute)],
    };

    private static PlannedChange ToChange(BatchOperation operation) => operation switch
    {
        MoveOperation move => new PlannedChange { Action = ChangeAction.Move, TargetDn = move.TargetContainerDn },
        RenameOperation rename => new PlannedChange { Action = ChangeAction.Rename, TargetDn = "CN=" + DistinguishedName.EscapeValue(rename.NameTemplate) },
        DeleteOperation delete => new PlannedChange { Action = ChangeAction.Delete, DeleteSubtree = delete.IncludeSubtree },
        AddToGroupsOperation add => new PlannedChange { Action = ChangeAction.AddMember, TargetDn = add.GroupDns[0] },
        _ => new PlannedChange
        {
            Action = ChangeAction.Modify,
            Attributes = [new AttributeChange("userAccountControl", AttributeChangeKind.Replace, ["512"], ["514"])],
        },
    };
}

/// <summary>
/// Executor double: records plans and reports every executable object as succeeded. <see cref="OnExecute"/> lets a
/// test apply the effect to the in-memory directory (so refreshed rows show the new state).
/// </summary>
internal sealed class RecordingBatchExecutor : IBatchExecutor
{
    private readonly ConcurrentQueue<ChangePlan> _plans = new();

    public IReadOnlyList<ChangePlan> Plans => [.. _plans];

    public Action<ChangePlan>? OnExecute { get; set; }

    public TaskCompletionSource? Gate { get; set; }

    /// <summary>How an object ends (null: succeeded): a failed object fails its every change, one changed in part its later ones.</summary>
    public Func<ObjectPlan, ObjectResultStatus>? StatusOf { get; set; }

    /// <summary>Thrown instead of a result: the execution failed as a whole.</summary>
    public Exception? Failure { get; set; }

    public async Task<BatchResult> ExecuteAsync(IDirectorySession session, ChangePlan plan, BatchOptions? options, IProgress<BatchProgress>? progress, CancellationToken cancellationToken)
    {
        _plans.Enqueue(plan);
        if (Gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        OnExecute?.Invoke(plan);
        if (Failure is { } failure)
        {
            throw failure;
        }

        var now = DateTimeOffset.UtcNow;
        var results = new List<ObjectResult>();
        var completed = 0;
        foreach (var obj in plan.Objects)
        {
            if (obj.HasErrors || obj.IsNoOp)
            {
                results.Add(new ObjectResult(obj, ObjectResultStatus.Skipped, [], obj.DistinguishedName, now, now));
                continue;
            }

            var finalDn = obj.DistinguishedName;
            foreach (var change in obj.Changes)
            {
                if (change.Action == ChangeAction.Move && change.TargetDn is not null)
                {
                    finalDn = DistinguishedName.Parse(finalDn).WithParent(DistinguishedName.Parse(change.TargetDn)).ToString();
                }
            }

            var status = StatusOf?.Invoke(obj) ?? ObjectResultStatus.Succeeded;
            var changes = obj.Changes.Select((c, i) => status switch
            {
                ObjectResultStatus.Failed => new ChangeResult(c, false, DirectoryErrorKind.AccessDenied, "denied"),
                ObjectResultStatus.PartiallySucceeded when i > 0 => new ChangeResult(c, false, DirectoryErrorKind.AccessDenied, "denied"),
                _ => new ChangeResult(c, true),
            });
            var result = new ObjectResult(obj, status, [.. changes], finalDn, now, now);
            results.Add(result);
            completed++;
            progress?.Report(new BatchProgress(completed, plan.ExecutableCount, status == ObjectResultStatus.Succeeded ? 0 : 1, result));
        }

        return new BatchResult(plan, results, session.Info.Server, session.Info.BoundIdentity, now, now, cancellationToken.IsCancellationRequested);
    }
}

/// <summary>Dialog double with scripted answers; records what was shown.</summary>
internal sealed partial class ScriptedDialogService : IDialogService
{
    public Queue<bool> ConfirmAnswers { get; } = new();

    public Queue<bool> TypedConfirmAnswers { get; } = new();

    public Queue<string?> PickedContainers { get; } = new();

    public Queue<IReadOnlyList<string>> PickedObjects { get; } = new();

    public List<string> Shown { get; } = [];

    public List<(string Title, string Message)> Errors { get; } = [];

    public List<(string Title, string Message, string Expected)> TypedConfirmations { get; } = [];

    public List<BatchEditorRequest> BatchEditorRequests { get; } = [];

    public List<string> PropertiesShown { get; } = [];

    public List<IReadOnlyList<string>> ResetPasswordRequests { get; } = [];

    public Func<SavedViewEditorViewModel, bool>? ViewEditorHandler { get; set; }

    public Func<ColumnChooserViewModel, bool>? ColumnChooserHandler { get; set; }

    /// <summary>Plays the Logon Hours dialog (null: Cancel).</summary>
    public Func<Presentation.Dialogs.LogonHoursViewModel, bool>? LogonHoursHandler { get; set; }

    public string? NewObjectResult { get; set; }

    public Task ShowInfoAsync(string title, string message)
    {
        Shown.Add($"info:{message}");
        return Task.CompletedTask;
    }

    /// <summary>Called with every error dialog as it is shown - e.g. to see whether a window was closed by then.</summary>
    public Action<string, string>? OnError { get; set; }

    public Task ShowErrorAsync(string title, string message)
    {
        Errors.Add((title, message));
        OnError?.Invoke(title, message);
        return Task.CompletedTask;
    }

    /// <summary>Awaited before a question is answered (null: answered at once) – an operator who takes a while.</summary>
    public Func<Task>? BeforeConfirmAnswer { get; set; }

    /// <summary>
    /// The <c>destructive</c> flag of each <see cref="ConfirmAsync"/> asked so far, in order: true makes Enter and Esc decline
    /// in the real dialog.
    /// </summary>
    public List<bool> ConfirmDestructive { get; } = [];

    public async Task<bool> ConfirmAsync(string title, string message, bool destructive)
    {
        Shown.Add($"confirm:{message}");
        ConfirmDestructive.Add(destructive);
        if (BeforeConfirmAnswer is { } wait)
        {
            await wait();
        }

        return ConfirmAnswers.Count > 0 && ConfirmAnswers.Dequeue();
    }

    /// <summary>The answers of <see cref="ConfirmWithAlternativeAsync"/>, in order; without one the answer is No.</summary>
    public Queue<ConfirmAnswer> AlternativeAnswers { get; } = new();

    /// <summary>The questions of <see cref="ConfirmWithAlternativeAsync"/> asked so far.</summary>
    public List<(string Title, string Message, string Alternative, bool Destructive)> AlternativeQuestions { get; } = [];

    public async Task<ConfirmAnswer> ConfirmWithAlternativeAsync(string title, string message, string alternative, bool destructive)
    {
        Shown.Add($"confirm:{message}");
        AlternativeQuestions.Add((title, message, alternative, destructive));
        if (BeforeConfirmAnswer is { } wait)
        {
            await wait();
        }

        return AlternativeAnswers.Count > 0 ? AlternativeAnswers.Dequeue() : ConfirmAnswer.No;
    }

    public Task<bool> ConfirmTypedAsync(string title, string message, string expectedText)
    {
        TypedConfirmations.Add((title, message, expectedText));
        return Task.FromResult(TypedConfirmAnswers.Count > 0 && TypedConfirmAnswers.Dequeue());
    }

    /// <summary>The answers of the close question, in order; without one the window is kept ("Don't close").</summary>
    public Queue<CloseAnswer> CloseAnswers { get; } = new();

    /// <summary>The close questions asked so far: the message and whether "Close and continue in the background" was offered.</summary>
    public List<(string Title, string Message, bool CanContinue)> CloseQuestions { get; } = [];

    /// <summary>Awaited before a close question is answered (null: answered at once) – an operator who takes a while.</summary>
    public Func<Task>? BeforeCloseAnswer { get; set; }

    public async Task<CloseAnswer> AskCloseAsync(string title, string message, bool canContinue)
    {
        Shown.Add($"close:{message}");
        CloseQuestions.Add((title, message, canContinue));
        if (BeforeCloseAnswer is { } wait)
        {
            await wait();
        }

        return CloseAnswers.Count > 0 ? CloseAnswers.Dequeue() : CloseAnswer.KeepOpen;
    }

    public Task<string?> PickContainerAsync(IDirectorySession session, string? startDn) =>
        Task.FromResult(PickedContainers.Count > 0 ? PickedContainers.Dequeue() : null);

    /// <summary>
    /// Awaited before the object picker answers (null: at once) - an operator who takes a while, while the session ends; or it
    /// throws, as a picker that cannot read the directory would.
    /// </summary>
    public Func<Task>? BeforePick { get; set; }

    public async Task<IReadOnlyList<string>> PickObjectsAsync(IDirectorySession session, IReadOnlyList<Core.Model.ObjectKind> kinds, bool multiSelect)
    {
        if (BeforePick is { } wait)
        {
            await wait();
        }

        return PickedObjects.Count > 0 ? PickedObjects.Dequeue() : [];
    }

    public Task ShowPropertiesAsync(string distinguishedName)
    {
        PropertiesShown.Add(distinguishedName);
        return Task.CompletedTask;
    }

    public Task ShowBatchEditorAsync(BatchEditorRequest request)
    {
        BatchEditorRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task ShowResetPasswordAsync(IReadOnlyList<string> distinguishedNames)
    {
        ResetPasswordRequests.Add(distinguishedNames);
        return Task.CompletedTask;
    }

    public Task<string?> ShowNewObjectAsync(Core.Model.ObjectKind kind, string parentDn)
    {
        Shown.Add($"new:{kind}:{parentDn}");
        return Task.FromResult(NewObjectResult);
    }

    /// <summary>What the "copy user" window leaves behind: the DN of the created account.</summary>
    public string? CopyUserResult { get; set; }

    public Task<string?> ShowCopyUserAsync(string templateDn)
    {
        Shown.Add($"copy:{templateDn}");
        return Task.FromResult(CopyUserResult);
    }

    public Task ShowSurnameChangeAsync(string distinguishedName)
    {
        Shown.Add($"surname:{distinguishedName}");
        return Task.CompletedTask;
    }

    /// <summary>The source and the preset targets "Copy memberships" was opened with, in the order of the calls.</summary>
    public List<(string Source, IReadOnlyList<string> Targets)> MembershipRequests { get; } = [];

    /// <summary>What the "Copy memberships" window does while it is open (e.g. change the directory), or null.</summary>
    public Func<Task>? WhileMembershipsOpen { get; set; }

    public Task ShowCopyMembershipsAsync(string sourceDn, IReadOnlyList<string>? targetDns = null)
    {
        Shown.Add($"memberships:{sourceDn}");
        MembershipRequests.Add((sourceDn, targetDns ?? []));
        return WhileMembershipsOpen?.Invoke() ?? Task.CompletedTask;
    }

    /// <summary>What the UPN suffix change was opened with, in the order of the calls.</summary>
    public List<Presentation.Wizards.UpnSuffixStart> UpnStarts { get; } = [];

    public Task ShowUpnSuffixChangeAsync(Presentation.Wizards.UpnSuffixStart start)
    {
        UpnStarts.Add(start);
        Shown.Add("upnSuffix");
        return Task.CompletedTask;
    }

    /// <summary>Where the inactive accounts wizard was opened from, in the order of the calls.</summary>
    public List<Presentation.Wizards.InactiveAccountsStart> InactiveStarts { get; } = [];

    public Task ShowInactiveAccountsAsync(Presentation.Wizards.InactiveAccountsStart start)
    {
        InactiveStarts.Add(start);
        Shown.Add("inactiveAccounts");
        return Task.CompletedTask;
    }

    public Task ShowQuarantineDeleteAsync()
    {
        Shown.Add("quarantineDelete");
        return Task.CompletedTask;
    }

    /// <summary>What the mail addresses window was opened with, in the order of the calls.</summary>
    public List<Presentation.MailAddresses.MailAddressesStart> MailStarts { get; } = [];

    public Task ShowMailAddressesAsync(Presentation.MailAddresses.MailAddressesStart start)
    {
        MailStarts.Add(start);
        Shown.Add("mailAddresses");
        return Task.CompletedTask;
    }

    /// <summary>What the sheet editor was opened with, in the order of the calls.</summary>
    public List<Presentation.Sheets.SheetStart> SheetStarts { get; } = [];

    public Task ShowSheetEditorAsync(Presentation.Sheets.SheetStart start)
    {
        SheetStarts.Add(start);
        Shown.Add("sheetEditor");
        return Task.CompletedTask;
    }

    /// <summary>Where "Extract values" was opened from, in the order of the calls.</summary>
    public List<Presentation.Extraction.ExtractValuesStart> ExtractionStarts { get; } = [];

    public Task ShowExtractValuesAsync(Presentation.Extraction.ExtractValuesStart start)
    {
        ExtractionStarts.Add(start);
        Shown.Add("extractValues");
        return Task.CompletedTask;
    }

    public Task ShowFindAsync(string? startDn)
    {
        Shown.Add($"find:{startDn}");
        return Task.CompletedTask;
    }

    public Task ShowSessionLogAsync()
    {
        Shown.Add("sessionLog");
        return Task.CompletedTask;
    }

    public Task ShowPowerShellAsync()
    {
        Shown.Add("powerShell");
        return Task.CompletedTask;
    }

    public Task ShowCardOwnerAsync()
    {
        Shown.Add("cardOwner");
        return Task.CompletedTask;
    }

    public Task ShowBitLockerSearchAsync()
    {
        Shown.Add("bitLockerSearch");
        return Task.CompletedTask;
    }

    public Task ShowPasswordPoliciesAsync()
    {
        Shown.Add("passwordPolicies");
        return Task.CompletedTask;
    }

    /// <summary>The group each "Synchronise group members" window was asked for (null: none chosen yet).</summary>
    public List<string?> GroupSyncRequests { get; } = [];

    public Task ShowGroupSyncAsync(string? groupDn)
    {
        GroupSyncRequests.Add(groupDn);
        Shown.Add("groupSync");
        return Task.CompletedTask;
    }

    public Task ShowLargeGroupsAsync()
    {
        Shown.Add("largeGroups");
        return Task.CompletedTask;
    }

    /// <summary>The container each "Object counts…" window was asked for (null: the window's own choice).</summary>
    public List<string?> ContainerCountRequests { get; } = [];

    public Task ShowContainerCountsAsync(string? containerDn)
    {
        ContainerCountRequests.Add(containerDn);
        Shown.Add("containerCounts");
        return Task.CompletedTask;
    }

    public List<Presentation.Reports.MembershipReportStart> MembershipStarts { get; } = [];

    public Task ShowMembershipReportAsync(Presentation.Reports.MembershipReportStart start)
    {
        MembershipStarts.Add(start);
        Shown.Add("membershipReport");
        return Task.CompletedTask;
    }

    public Task ShowPasteListAsync()
    {
        Shown.Add("pasteList");
        return Task.CompletedTask;
    }

    public Task ShowBasketAsync()
    {
        Shown.Add("basket");
        return Task.CompletedTask;
    }

    /// <summary>The objects each "Permission options…" window was asked for.</summary>
    public List<IReadOnlyList<string>> PermissionOptionRequests { get; } = [];

    public Task ShowPermissionOptionsAsync(IReadOnlyList<string> distinguishedNames)
    {
        Shown.Add("permissionOptions");
        PermissionOptionRequests.Add(distinguishedNames);
        return Task.CompletedTask;
    }

    /// <summary>The tables the grids were asked to show.</summary>
    public List<AdMng.Core.PowerShell.PowerShellGridTable> PowerShellGrids { get; } = [];

    /// <summary>What closes each grid that was shown, in the order of <see cref="PowerShellGrids"/>: a test calls it as the operator closes the window.</summary>
    public List<Action> PowerShellGridClosers { get; } = [];

    /// <summary>The next grid fails to show with this (then cleared).</summary>
    public Exception? FailNextPowerShellGrid { get; set; }

    public Task ShowPowerShellGridAsync(AdMng.Core.PowerShell.PowerShellGridTable table, Action? closed = null)
    {
        if (FailNextPowerShellGrid is { } failure)
        {
            FailNextPowerShellGrid = null;
            return Task.FromException(failure);
        }

        PowerShellGrids.Add(table);
        PowerShellGridClosers.Add(closed ?? (() => { }));
        return Task.CompletedTask;
    }

    public Task ShowProblemReportAsync()
    {
        Shown.Add("problemReport");
        return Task.CompletedTask;
    }

    public Task ShowRecycleBinAsync(Guid? select = null)
    {
        Shown.Add(select is { } guid ? $"recycleBin:{guid:D}" : "recycleBin");
        return Task.CompletedTask;
    }

    public Task ShowAccountReviewAsync()
    {
        Shown.Add("accountReview");
        return Task.CompletedTask;
    }

    /// <summary>What the settings window returns: the palette command of a link card it closed for, or null.</summary>
    public string? SettingsLink { get; set; }

    public Task<string?> ShowSettingsAsync(string? categoryId = null)
    {
        Shown.Add(categoryId is null ? "settings" : "settings:" + categoryId);
        return Task.FromResult(SettingsLink);
    }

    public Task ShowConnectAsync()
    {
        Shown.Add("connect");
        return Task.CompletedTask;
    }

    public Task<bool> ShowChangeDomainControllerAsync()
    {
        Shown.Add("changeDc");
        return Task.FromResult(false);
    }

    public Task<bool> ShowSavedViewEditorAsync(SavedViewEditorViewModel editor) =>
        Task.FromResult(ViewEditorHandler?.Invoke(editor) ?? false);

    /// <summary>Answers of <see cref="AskNameAsync"/>, in order; null (or none left) is Cancel.</summary>
    public Queue<string?> Names { get; } = new();

    public List<NamePrompt> NamePrompts { get; } = [];

    /// <summary>Why the real dialog would have kept OK disabled for a scripted name.</summary>
    public List<string> RefusedNames { get; } = [];

    public Task<string?> AskNameAsync(NamePrompt prompt)
    {
        NamePrompts.Add(prompt);
        var name = Names.Count > 0 ? Names.Dequeue()?.Trim() : null;
        if (name is null)
        {
            return Task.FromResult<string?>(null);
        }

        var error = name.Length == 0 ? "empty" : prompt.Validate?.Invoke(name);
        if (error is null)
        {
            return Task.FromResult<string?>(name);
        }

        RefusedNames.Add(error);
        return Task.FromResult<string?>(null);
    }

    /// <summary>Plays the filter builder (null: Cancel); every editor shown is recorded.</summary>
    public Func<Presentation.Filters.FilterEditorViewModel, bool>? FilterEditorHandler { get; set; }

    public List<Presentation.Filters.FilterEditorViewModel> FilterEditors { get; } = [];

    public Task<bool> ShowFilterEditorAsync(Presentation.Filters.FilterEditorViewModel editor)
    {
        FilterEditors.Add(editor);
        return Task.FromResult(FilterEditorHandler?.Invoke(editor) ?? false);
    }

    public Task ShowSavedFiltersAsync()
    {
        Shown.Add("savedFilters");
        return Task.CompletedTask;
    }

    public Task<bool> ShowColumnChooserAsync(ColumnChooserViewModel chooser) =>
        Task.FromResult(ColumnChooserHandler?.Invoke(chooser) ?? false);

    public Task<bool> ShowLogonHoursAsync(Presentation.Dialogs.LogonHoursViewModel editor) =>
        Task.FromResult(LogonHoursHandler?.Invoke(editor) ?? false);

    /// <summary>Plays the Watchdog certificate confirmation (null: Cancel); every dialog shown is recorded.</summary>
    public Func<Presentation.Watchdog.WatchdogCertificateTrustViewModel, bool>? CertificateTrustHandler { get; set; }

    public List<Presentation.Watchdog.WatchdogCertificateTrustViewModel> CertificateDialogs { get; } = [];

    public Task<bool> ShowWatchdogCertificateTrustAsync(Presentation.Watchdog.WatchdogCertificateTrustViewModel dialog)
    {
        CertificateDialogs.Add(dialog);
        return Task.FromResult(CertificateTrustHandler?.Invoke(dialog) ?? false);
    }
}
