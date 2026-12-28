using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Changes;
using AdMng.Presentation.DnsZones;

namespace AdMng.Presentation.Tests.DnsZones;

/// <summary>What a previewed plan showed (the view model is gone when the test looks).</summary>
internal sealed class DnsPreviewSeen
{
    public required string Title { get; init; }

    public required IReadOnlyList<string> Notes { get; init; }

    public required IReadOnlyList<PreviewRowViewModel> Rows { get; init; }

    public required string PowerShell { get; init; }

    /// <summary>Execute was available.</summary>
    public required bool CouldExecute { get; init; }

    /// <summary>Execute is the default button (Enter presses it).</summary>
    public required bool ExecutesByEnter { get; init; }

    public IReadOnlyList<PreviewRowViewModel> UndoRows { get; set; } = [];

    public IReadOnlyList<ResultRowViewModel> Results { get; set; } = [];

    public IReadOnlyList<ResultRowViewModel> UndoResults { get; set; } = [];
}

/// <summary>
/// <see cref="IDnsDialogs"/> with scripted answers: the editor is filled by <see cref="FillEditor"/> and confirmed with OK
/// (without it, cancelled); the preview executes the plan by default (Execute, as the operator would, typed confirmation and
/// all) and can play Undo.
/// </summary>
internal sealed class ScriptedDnsDialogs : IDnsDialogs
{
    public Action<DnsRecordEditorViewModel>? FillEditor { get; set; }

    /// <summary>Runs after the editor closed, before the document goes on (the session ends while the editor is open).</summary>
    public Func<Task>? AfterEditor { get; set; }

    /// <summary>Runs before the preview is executed (a change from elsewhere, what the document looks like meanwhile).</summary>
    public Func<ChangePlanPreviewViewModel, Task>? BeforeExecute { get; set; }

    public bool ExecutePreviews { get; set; } = true;

    /// <summary>After a run that succeeded: press Undo and execute the undo plan.</summary>
    public bool UndoAfterExecute { get; set; }

    public List<DnsRecordEditorViewModel> Editors { get; } = [];

    public List<DnsPreviewSeen> Previews { get; } = [];

    public async Task<bool> ShowRecordEditorAsync(DnsRecordEditorViewModel editor)
    {
        Editors.Add(editor);
        if (FillEditor is not { } fill)
        {
            return false;
        }

        fill(editor);
        if (!editor.OkCommand.CanExecute(null))
        {
            return false;
        }

        editor.OkCommand.Execute(null);
        if (AfterEditor is { } after)
        {
            await after();
        }

        return editor.Result is not null;
    }

    public async Task<bool> ShowPlanPreviewAsync(ChangePlanPreviewViewModel preview)
    {
        var seen = new DnsPreviewSeen
        {
            Title = preview.ChangeTitle,
            Notes = preview.Notes,
            Rows = preview.Rows,
            PowerShell = preview.PowerShellScript,
            CouldExecute = preview.ExecuteCommand.CanExecute(null),
            ExecutesByEnter = preview.IsExecuteDefault,
        };
        Previews.Add(seen);
        if (BeforeExecute is { } before)
        {
            await before(preview);
        }

        if (ExecutePreviews && preview.ExecuteCommand.CanExecute(null))
        {
            await preview.ExecuteCommand.ExecuteAsync(null);
            seen.Results = preview.ResultRows;
            if (UndoAfterExecute && preview.UndoCommand.CanExecute(null))
            {
                preview.UndoCommand.Execute(null);
                seen.UndoRows = preview.Rows;
                await preview.ExecuteCommand.ExecuteAsync(null);
                seen.UndoResults = preview.ResultRows;
            }
        }

        return preview.ChangedDirectory;
    }
}
