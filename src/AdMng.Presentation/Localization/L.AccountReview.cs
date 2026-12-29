namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The account review window (<see cref="AdMng.Presentation.AccountReview.AccountReviewViewModel"/>). Dynamic families:
    /// <c>AccountReview.Check.{AccountCheck}</c>, <c>AccountReview.Hint.{AccountCheck}</c>,
    /// <c>AccountReview.Area.{AccountCheckArea}</c>, <c>AccountReview.Column.{column id}</c> and
    /// <c>AccountReview.Scope.{AccountReviewScopeKind}</c>.
    /// </summary>
    public static class AccountReview
    {
        public const string WindowTitle = "AccountReview.WindowTitle";
        public const string WindowTitleDomain = "AccountReview.WindowTitleDomain";
        public const string Scope = "AccountReview.ScopeLabel";
        public const string ChooseScope = "AccountReview.ChooseScope";
        public const string ScopeNotChosen = "AccountReview.ScopeNotChosen";
        public const string SavedViewLabel = "AccountReview.SavedViewLabel";
        public const string ViewNotFound = "AccountReview.ViewNotFound";
        public const string GroupNotFound = "AccountReview.GroupNotFound";
        public const string CheckSet = "AccountReview.CheckSet";
        public const string CheckSetName = "AccountReview.CheckSetName";
        public const string SaveCheckSet = "AccountReview.SaveCheckSet";
        public const string CheckSetSaved = "AccountReview.CheckSetSaved";
        public const string DeleteCheckSet = "AccountReview.DeleteCheckSet";
        public const string DeleteCheckSetConfirm = "AccountReview.DeleteCheckSetConfirm";
        public const string Parameters = "AccountReview.Parameters";
        public const string Checks = "AccountReview.Checks";
        public const string PasswordExpiringDays = "AccountReview.PasswordExpiringDays";
        public const string AccountExpiringDays = "AccountReview.AccountExpiringDays";
        public const string InactiveDays = "AccountReview.InactiveDays";
        public const string PasswordAgeDays = "AccountReview.PasswordAgeDays";
        public const string Run = "AccountReview.Run";
        public const string NotRun = "AccountReview.NotRun";
        public const string Empty = "AccountReview.Empty";
        public const string Status = "AccountReview.Status";
        public const string StatusRunning = "AccountReview.StatusRunning";
        public const string StatusStopped = "AccountReview.StatusStopped";
        public const string Selected = "AccountReview.Selected";
        public const string ExportCsv = "AccountReview.ExportCsv";
        public const string RequirePasswordChange = "AccountReview.RequirePasswordChange";
        public const string Extend = "AccountReview.Extend";
        public const string ClearFlag = "AccountReview.ClearFlag";
        public const string RemoveFromGroups = "AccountReview.RemoveFromGroups";
        public const string HideFromGal = "AccountReview.HideFromGal";
        public const string ExactLastLogon = "AccountReview.ExactLastLogon";
        public const string ReadingDomainControllers = "AccountReview.ReadingDomainControllers";
        public const string SendMessage = "AccountReview.SendMessage";
        public const string Never = "AccountReview.Never";
        public const string EndOfDay = "AccountReview.EndOfDay";
        public const string Estimated = "AccountReview.Estimated";
        public const string MustChangeValue = "AccountReview.MustChangeValue";
        public const string PasswordExpiredValue = "AccountReview.PasswordExpiredValue";
        public const string ExactOn = "AccountReview.ExactOn";

        /// <summary>The newest logon of the one DC asked (the DC list was not read); {0} = the time, {1} = the DC.</summary>
        public const string ExactOnAskedOnly = "AccountReview.ExactOnAskedOnly";

        /// <summary>No logon on the one DC asked (the DC list was not read); {0} = the DC.</summary>
        public const string NeverOnAskedOnly = "AccountReview.NeverOnAskedOnly";
        public const string ManagerDisabledValue = "AccountReview.ManagerDisabledValue";
        public const string Today = "AccountReview.Today";
        public const string Tomorrow = "AccountReview.Tomorrow";
        public const string Yesterday = "AccountReview.Yesterday";
        public const string InDays = "AccountReview.InDays";
        public const string DaysAgo = "AccountReview.DaysAgo";
        public const string OneDay = "AccountReview.OneDay";
        public const string DayCount = "AccountReview.DayCount";
    }

    /// <summary>The "Stan konta" section of the Account tab (<see cref="PropertySheets.AccountStatusFieldViewModel"/>).</summary>
    public static class AccountStatus
    {
        public const string Title = "AccountStatus.Title";
        public const string State = "AccountStatus.State";
        public const string Password = "AccountStatus.Password";
        public const string Account = "AccountStatus.Account";
        public const string LastLogon = "AccountStatus.LastLogon";
        public const string Active = "AccountStatus.Active";
        public const string Disabled = "AccountStatus.Disabled";
        public const string LockedSince = "AccountStatus.LockedSince";
        public const string PasswordExpires = "AccountStatus.PasswordExpires";
        public const string PasswordExpired = "AccountStatus.PasswordExpired";
        public const string PasswordEstimate = "AccountStatus.PasswordEstimate";
        public const string PasswordNever = "AccountStatus.PasswordNever";
        public const string PasswordMustChange = "AccountStatus.PasswordMustChange";
        public const string AccountNever = "AccountStatus.AccountNever";
        public const string AccountExpires = "AccountStatus.AccountExpires";
        public const string AccountExpired = "AccountStatus.AccountExpired";
        public const string LastLogonApproximate = "AccountStatus.LastLogonApproximate";
        public const string CheckDomainControllers = "AccountStatus.CheckDomainControllers";
        public const string ReadingDomainControllers = "AccountStatus.ReadingDomainControllers";
        public const string LockedOn = "AccountStatus.LockedOn";
        public const string NotLockedOn = "AccountStatus.NotLockedOn";
        public const string ExactLastLogon = "AccountStatus.ExactLastLogon";
        public const string ExactNever = "AccountStatus.ExactNever";

        /// <summary>No logon on the DCs that answered, some did not.</summary>
        public const string ExactNeverOnAnswered = "AccountStatus.ExactNeverOnAnswered";

        /// <summary>The DC list could not be read; {0} = the one DC asked.</summary>
        public const string DcListNotRead = "AccountStatus.DcListNotRead";

        /// <summary>{0} = the one DC asked.</summary>
        public const string NotLockedOnAsked = "AccountStatus.NotLockedOnAsked";

        /// <summary>{0} = the one DC asked.</summary>
        public const string ExactNeverOnAsked = "AccountStatus.ExactNeverOnAsked";
        public const string DomainControllerFailed = "AccountStatus.DomainControllerFailed";
    }
}
