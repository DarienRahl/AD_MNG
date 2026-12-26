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
    }
}
