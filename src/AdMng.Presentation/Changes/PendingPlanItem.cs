using AdMng.Presentation.Icons;

namespace AdMng.Presentation.Changes;

/// <summary>How the last planning saw an object of the pending plan (the glyph of its row in the panel).</summary>
public enum PendingPlanItemState
{
    /// <summary>No warning, or not planned since its operations changed.</summary>
    Ready,

    /// <summary>The planning warned about its changes.</summary>
    Warning,

    /// <summary>The planning found that its changes will not run.</summary>
    Error,
}

/// <summary>
/// One object of the pending change plan as the panel of the PowerShell window lists it (track R, stage R2;
/// docs/dev/r2-powershell-writes.md 6). Memory only: it holds a name and a distinguished name of the directory.
/// </summary>
/// <param name="Icon">The icon of the object's kind.</param>
/// <param name="Name">The object's name, as the command that added it read it.</param>
/// <param name="DistinguishedName">Its DN then.</param>
/// <param name="Changes">What the commands gave it, in the window's language ("Disable account, Add to group GG_IT").</param>
/// <param name="State">What the last planning of these changes said.</param>
/// <param name="Note">The warnings or the reasons why they will not run, in the window's language; null when there are none.</param>
public sealed record PendingPlanItem(
    ObjectIcon Icon, string Name, string DistinguishedName, string Changes, PendingPlanItemState State, string? Note)
{
    /// <summary>
    /// The object is not in the directory yet (the plan creates it): there is nothing to open, and its
    /// <see cref="DistinguishedName"/> is the one it is to get.
    /// </summary>
    public bool IsNew { get; init; }

    /// <summary>The row's text for a screen reader.</summary>
    public string AccessibleName => Note is null ? $"{Name}: {Changes}" : $"{Name}: {Changes}. {Note}";

    /// <summary>The kind and the state only: no name and no DN (CLAUDE.md rule 1).</summary>
    public override string ToString() => $"{nameof(PendingPlanItem)} {{ Icon = {Icon}, State = {State} }}";
}
