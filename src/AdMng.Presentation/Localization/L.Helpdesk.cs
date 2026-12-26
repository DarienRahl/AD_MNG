namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Phase 5, first stage (docs/dev/p5-helpdesk.md): the History, LAPS, BitLocker and password policy pages, the
    /// BitLocker key search and the password policies window.
    /// </summary>
    public static class Helpdesk
    {
        public const string HistoryPage = "Helpdesk.Page.History";
        public const string LapsPage = "Helpdesk.Page.Laps";
        public const string BitLockerPage = "Helpdesk.Page.BitLocker";
        public const string PasswordPolicyPage = "Helpdesk.Page.PasswordPolicy";

        /// <summary>The menu, palette and context menu commands of the two windows.</summary>
        public const string BitLockerSearchCommand = "Helpdesk.Command.BitLockerSearch";
        public const string PoliciesCommand = "Helpdesk.Command.PasswordPolicies";

        public const string HistoryExplanation = "Helpdesk.History.Explanation";
        public const string HistoryNotAvailable = "Helpdesk.History.NotAvailable";

        /// <summary>{0} = the number of linked values read.</summary>
        public const string HistoryTruncated = "Helpdesk.History.Truncated";

        /// <summary>{0} = the number of values.</summary>
        public const string HistoryUnreadable = "Helpdesk.History.Unreadable";

        /// <summary>{0} = attributes, {1} = linked values.</summary>
        public const string HistorySummary = "Helpdesk.History.Summary";
        public const string HistoryPresent = "Helpdesk.History.Present";
        public const string HistoryRemoved = "Helpdesk.History.Removed";

        /// <summary>{0} = the name the deleted object had.</summary>
        public const string HistoryDeletedObject = "Helpdesk.History.DeletedObject";
        public const string HistoryUnknownDc = "Helpdesk.History.UnknownDc";

        /// <summary>{0} = the DC, {1} = its site.</summary>
        public const string HistoryDcWithSite = "Helpdesk.History.DcWithSite";
        public const string HistoryAttributesHeader = "Helpdesk.History.AttributesHeader";
        public const string HistoryLinkedHeader = "Helpdesk.History.LinkedHeader";
        public const string HistoryColumnAttribute = "Helpdesk.History.ColumnAttribute";
        public const string HistoryColumnLdapName = "Helpdesk.History.ColumnLdapName";
        public const string HistoryColumnObject = "Helpdesk.History.ColumnObject";
        public const string HistoryColumnState = "Helpdesk.History.ColumnState";
        public const string HistoryColumnChanged = "Helpdesk.History.ColumnChanged";
        public const string HistoryColumnCreated = "Helpdesk.History.ColumnCreated";
        public const string HistoryColumnRemoved = "Helpdesk.History.ColumnRemoved";
        public const string HistoryColumnVersion = "Helpdesk.History.ColumnVersion";
        public const string HistoryColumnDc = "Helpdesk.History.ColumnDc";

        /// <summary>The buttons of a secret value.</summary>
        public const string Show = "Helpdesk.Secret.Show";
        public const string Hide = "Helpdesk.Secret.Hide";
        public const string CopyPassword = "Helpdesk.Secret.Copy";

        public const string LapsSourceWindows = "Helpdesk.Laps.SourceWindows";
        public const string LapsSourceLegacy = "Helpdesk.Laps.SourceLegacy";
        public const string LapsAccount = "Helpdesk.Laps.Account";
        public const string LapsPassword = "Helpdesk.Laps.Password";
        public const string LapsNotInSchema = "Helpdesk.Laps.NotInSchema";

        /// <summary>{0} = the time.</summary>
        public const string LapsExpires = "Helpdesk.Laps.Expires";

        /// <summary>{0} = the time.</summary>
        public const string LapsExpired = "Helpdesk.Laps.Expired";
        public const string LapsNoExpiry = "Helpdesk.Laps.NoExpiry";

        /// <summary>{0} = the time.</summary>
        public const string LapsUpdated = "Helpdesk.Laps.Updated";
        public const string LapsEncrypted = "Helpdesk.Laps.Encrypted";
        public const string LapsEncryptedFailed = "Helpdesk.Laps.EncryptedFailed";
        public const string LapsNotReadable = "Helpdesk.Laps.NotReadable";
        public const string LapsNotStored = "Helpdesk.Laps.NotStored";
        public const string LapsUnknownFormat = "Helpdesk.Laps.UnknownFormat";

        /// <summary>{0} = the computer.</summary>
        public const string LapsReadingPassword = "Helpdesk.Laps.ReadingPassword";
        public const string LapsReadFailed = "Helpdesk.Laps.ReadFailed";
        public const string LapsReadStopped = "Helpdesk.Laps.ReadStopped";
        public const string LapsPasswordCopied = "Helpdesk.Laps.PasswordCopied";
        public const string LapsExpireNow = "Helpdesk.Laps.ExpireNow";
        public const string LapsExpireTitle = "Helpdesk.Laps.ExpireTitle";

        /// <summary>{0} = the computer, {1} = the domain.</summary>
        public const string LapsExpireConfirm = "Helpdesk.Laps.ExpireConfirm";
        public const string LapsExpireExplanation = "Helpdesk.Laps.ExpireExplanation";
        public const string LapsExpireNoExpiry = "Helpdesk.Laps.ExpireNoExpiry";

        /// <summary>{0} = the LAPS whose expiry time is not changed.</summary>
        public const string LapsExpireLeftOut = "Helpdesk.Laps.ExpireLeftOut";

        /// <summary>{0} = the number of keys.</summary>
        public const string BitLockerCount = "Helpdesk.BitLocker.Count";
        public const string BitLockerEmpty = "Helpdesk.BitLocker.Empty";
        public const string BitLockerKeyId = "Helpdesk.BitLocker.KeyId";
        public const string BitLockerCopyKeyId = "Helpdesk.BitLocker.CopyKeyId";
        public const string BitLockerCreated = "Helpdesk.BitLocker.Created";
        public const string BitLockerVolumeId = "Helpdesk.BitLocker.VolumeId";
        public const string BitLockerComputer = "Helpdesk.BitLocker.Computer";
        public const string BitLockerPassword = "Helpdesk.BitLocker.Password";
        public const string BitLockerNotReadable = "Helpdesk.BitLocker.NotReadable";
        public const string BitLockerReadingPassword = "Helpdesk.BitLocker.ReadingPassword";
        public const string BitLockerReadFailed = "Helpdesk.BitLocker.ReadFailed";
        public const string BitLockerReadStopped = "Helpdesk.BitLocker.ReadStopped";
        public const string BitLockerPasswordCopied = "Helpdesk.BitLocker.PasswordCopied";

        public const string BitLockerSearchTitle = "Helpdesk.BitLocker.SearchTitle";
        public const string BitLockerSearchLabel = "Helpdesk.BitLocker.SearchLabel";
        public const string BitLockerSearchButton = "Helpdesk.BitLocker.SearchButton";
        public const string BitLockerOpenComputer = "Helpdesk.BitLocker.OpenComputer";
        public const string BitLockerInvalidKeyId = "Helpdesk.BitLocker.InvalidKeyId";

        /// <summary>{0} = the domain.</summary>
        public const string BitLockerSearching = "Helpdesk.BitLocker.Searching";

        /// <summary>{0} = the number of keys.</summary>
        public const string BitLockerFound = "Helpdesk.BitLocker.Found";

        /// <summary>{0} = the domain.</summary>
        public const string BitLockerNotFound = "Helpdesk.BitLocker.NotFound";

        /// <summary>{0} = the number of keys shown.</summary>
        public const string BitLockerTruncated = "Helpdesk.BitLocker.Truncated";
        public const string BitLockerSearchFailed = "Helpdesk.BitLocker.SearchFailed";
        public const string BitLockerSearchStopped = "Helpdesk.BitLocker.SearchStopped";

        public const string PolicyDomain = "Helpdesk.Policy.Domain";

        /// <summary>{0} = the policy, {1} = its precedence.</summary>
        public const string PolicyFineGrained = "Helpdesk.Policy.FineGrained";

        /// <summary>{0} = the policy.</summary>
        public const string PolicyFineGrainedNoPrecedence = "Helpdesk.Policy.FineGrainedNoPrecedence";

        /// <summary>{0} = the policy.</summary>
        public const string PolicyUnreadable = "Helpdesk.Policy.Unreadable";
        public const string PolicyDomainUnreadable = "Helpdesk.Policy.DomainUnreadable";
        public const string PolicyMinimumLength = "Helpdesk.Policy.MinimumLength";
        public const string PolicyHistory = "Helpdesk.Policy.History";
        public const string PolicyComplexity = "Helpdesk.Policy.Complexity";
        public const string PolicyReversible = "Helpdesk.Policy.Reversible";
        public const string PolicyMinimumAge = "Helpdesk.Policy.MinimumAge";
        public const string PolicyMaximumAge = "Helpdesk.Policy.MaximumAge";
        public const string PolicyThreshold = "Helpdesk.Policy.Threshold";
        public const string PolicyDuration = "Helpdesk.Policy.Duration";
        public const string PolicyWindow = "Helpdesk.Policy.Window";
        public const string PolicyEnabled = "Helpdesk.Policy.Enabled";
        public const string PolicyDisabled = "Helpdesk.Policy.Disabled";
        public const string PolicyNoMinimumAge = "Helpdesk.Policy.NoMinimumAge";
        public const string PolicyNeverExpires = "Helpdesk.Policy.NeverExpires";
        public const string PolicyNeverLocked = "Helpdesk.Policy.NeverLocked";
        public const string PolicyUntilUnlocked = "Helpdesk.Policy.UntilUnlocked";

        /// <summary>{0} = the number of characters (one, few, many).</summary>
        public const string PolicyCharactersOne = "Helpdesk.Policy.Characters.One";
        public const string PolicyCharactersFew = "Helpdesk.Policy.Characters.Few";
        public const string PolicyCharactersMany = "Helpdesk.Policy.Characters.Many";

        /// <summary>{0} = the number of passwords (one, few, many).</summary>
        public const string PolicyPasswordsOne = "Helpdesk.Policy.Passwords.One";
        public const string PolicyPasswordsFew = "Helpdesk.Policy.Passwords.Few";
        public const string PolicyPasswordsMany = "Helpdesk.Policy.Passwords.Many";

        /// <summary>{0} = the number of attempts (one, few, many).</summary>
        public const string PolicyAttemptsOne = "Helpdesk.Policy.Attempts.One";
        public const string PolicyAttemptsFew = "Helpdesk.Policy.Attempts.Few";
        public const string PolicyAttemptsMany = "Helpdesk.Policy.Attempts.Many";

        /// <summary>{0} = the number of days (one, few, many).</summary>
        public const string DaysOne = "Helpdesk.Duration.Days.One";
        public const string DaysFew = "Helpdesk.Duration.Days.Few";
        public const string DaysMany = "Helpdesk.Duration.Days.Many";

        /// <summary>{0} = the number of hours (one, few, many).</summary>
        public const string HoursOne = "Helpdesk.Duration.Hours.One";
        public const string HoursFew = "Helpdesk.Duration.Hours.Few";
        public const string HoursMany = "Helpdesk.Duration.Hours.Many";

        /// <summary>{0} = the number of minutes (one, few, many).</summary>
        public const string MinutesOne = "Helpdesk.Duration.Minutes.One";
        public const string MinutesFew = "Helpdesk.Duration.Minutes.Few";
        public const string MinutesMany = "Helpdesk.Duration.Minutes.Many";

        /// <summary>{0} = the domain.</summary>
        public const string PoliciesTitle = "Helpdesk.Policies.Title";
        public const string PoliciesTitleDisconnected = "Helpdesk.Policies.TitleDisconnected";
        public const string PoliciesDomainHeader = "Helpdesk.Policies.DomainHeader";
        public const string PoliciesFineGrainedHeader = "Helpdesk.Policies.FineGrainedHeader";
        public const string PoliciesColumnName = "Helpdesk.Policies.ColumnName";
        public const string PoliciesColumnPrecedence = "Helpdesk.Policies.ColumnPrecedence";
        public const string PoliciesAppliesTo = "Helpdesk.Policies.AppliesTo";
        public const string PoliciesNone = "Helpdesk.Policies.None";
        public const string PoliciesSettingsUnreadable = "Helpdesk.Policies.SettingsUnreadable";

        /// <summary>{0} = the domain.</summary>
        public const string PoliciesReading = "Helpdesk.Policies.Reading";

        /// <summary>{0} = the number of policies.</summary>
        public const string PoliciesCount = "Helpdesk.Policies.Count";
        public const string PoliciesStopped = "Helpdesk.Policies.Stopped";
        public const string PoliciesFailed = "Helpdesk.Policies.Failed";
    }
}
