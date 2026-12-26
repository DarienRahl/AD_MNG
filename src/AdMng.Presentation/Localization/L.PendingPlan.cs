namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The pending change plan of a PowerShell window (track R, stage R2): its title (the preview window, the activity, the
    /// audit log and the PowerShell history), its count and the close question. A text names no object and no value.
    /// </summary>
    public static class PendingPlan
    {
        public const string Title = "PendingPlan.Title";

        /// <summary>{0} = the changes ("3 changes"), {1} = the objects ("2 objects").</summary>
        public const string Summary = "PendingPlan.Summary";

        public const string ChangesOne = "PendingPlan.Changes.One";
        public const string ChangesFew = "PendingPlan.Changes.Few";
        public const string ChangesMany = "PendingPlan.Changes.Many";

        /// <summary>The question before the window with a plan is closed; {0} = the summary.</summary>
        public const string Discard = "PendingPlan.Discard";

        // The panel of the PowerShell window.
        public const string Preview = "PendingPlan.Preview";
        public const string PreviewTip = "PendingPlan.Preview.Tip";
        public const string Clear = "PendingPlan.Clear";
        public const string ClearTip = "PendingPlan.Clear.Tip";
        public const string Note = "PendingPlan.Note";
        public const string ListName = "PendingPlan.List.Name";
        public const string ColumnObject = "PendingPlan.Column.Object";
        public const string ColumnChanges = "PendingPlan.Column.Changes";

        // The changes of one object in its row; {0} = an attribute, a group, a container or a new name.
        public const string OpSet = "PendingPlan.Op.Set";
        public const string OpAddValues = "PendingPlan.Op.AddValues";
        public const string OpRemoveValues = "PendingPlan.Op.RemoveValues";
        public const string OpClear = "PendingPlan.Op.Clear";
        public const string OpEnable = "PendingPlan.Op.Enable";
        public const string OpDisable = "PendingPlan.Op.Disable";
        public const string OpUnlock = "PendingPlan.Op.Unlock";
        public const string OpAddToGroup = "PendingPlan.Op.AddToGroup";
        public const string OpRemoveFromGroup = "PendingPlan.Op.RemoveFromGroup";
        public const string OpMove = "PendingPlan.Op.Move";
        public const string OpRename = "PendingPlan.Op.Rename";
        public const string OpDelete = "PendingPlan.Op.Delete";
        public const string OpDeleteSubtree = "PendingPlan.Op.DeleteSubtree";
        public const string OpOther = "PendingPlan.Op.Other";

        // Warnings of the panel; {0} = the objects ("2 objects").
        public const string WarningDelete = "PendingPlan.Warning.Delete";
        public const string WarningMove = "PendingPlan.Warning.Move";
        public const string WarningWillNotRun = "PendingPlan.Warning.WillNotRun";
    }
}
