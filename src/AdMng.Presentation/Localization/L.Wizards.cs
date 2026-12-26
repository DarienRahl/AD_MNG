using AdMng.Core.Batch;
using AdMng.Core.Batch.Renaming;
using AdMng.Core.Batch.UpnSuffixes;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The guided operations (docs/dev/p3-wizards.md 9): surname change, UPN suffix change and copying memberships. The
    /// findings of their plans are <c>Issue.&lt;code&gt;</c> for <see cref="WizardIssueCodes"/> (and the codes of the
    /// planner and of <em>copy user</em>); field names are the attributes' display names.
    /// </summary>
    public static class Wizards
    {
        // Shared by the three windows.
        public const string ReadStopped = "Wizards.ReadStopped";

        /// <summary>The lead of why the data of the window could not be read.</summary>
        public const string ReadFailed = "Wizards.ReadFailed";

        public const string ReadAgain = "Wizards.ReadAgain";
        public const string Checking = "Wizards.Checking";

        /// <summary>– {0} "12 z 40".</summary>
        public const string CheckingProgress = "Wizards.CheckingProgress";

        public const string CheckStopped = "Wizards.CheckStopped";

        /// <summary>The lead of why the changes could not be checked.</summary>
        public const string CheckFailed = "Wizards.CheckFailed";

        public const string NothingToChange = "Wizards.NothingToChange";

        /// <summary><em>Obiekty z błędami zostaną bez zmian: {0}.</em></summary>
        public const string ErrorsNote = "Wizards.ErrorsNote";

        public const string ScopeConnecting = "Wizards.Scope.Connecting";
        public const string ScopeDomain = "Wizards.Scope.Domain";
        public const string ScopeForestSingleDomain = "Wizards.Scope.ForestSingleDomain";

        /// <summary>– {0} the domain controller.</summary>
        public const string ScopeForest = "Wizards.Scope.Forest";

        // Surname change.
        public const string SurnameTitle = "Wizards.Surname.Title";

        /// <summary><em>Zmiana nazwiska: {0}</em> – {0} the account's name; also the title of the change.</summary>
        public const string SurnameWindowTitle = "Wizards.Surname.WindowTitle";

        public const string SurnameReading = "Wizards.Surname.Reading";

        /// <summary>– {0} the account's name.</summary>
        public const string SurnameCannotChange = "Wizards.Surname.CannotChange";

        public const string SurnameAccountChanged = "Wizards.Surname.AccountChanged";
        public const string SurnameEnterName = "Wizards.Surname.EnterName";

        /// <summary><em>Wartości do zapisania: {0}.</em></summary>
        public const string SurnameSummary = "Wizards.Surname.Summary";

        public const string ModeKeepFormat = "Wizards.Surname.Mode.KeepFormat";
        public const string ModeNamingRules = "Wizards.Surname.Mode.NamingRules";

        /// <summary>– {0} the profile's name.</summary>
        public const string SurnameProfile = "Wizards.Surname.Profile";

        public const string NoteNoOldName = "Wizards.Surname.Note.NoOldName";
        public const string NoteAlreadyNew = "Wizards.Surname.Note.AlreadyNew";
        public const string NoteFromRules = "Wizards.Surname.Note.FromRules";
        public const string NoteNoCurrent = "Wizards.Surname.Note.NoCurrent";
        public const string NoteMailDiffers = "Wizards.Surname.Note.MailDiffers";
        public const string NoteSamOff = "Wizards.Surname.Note.SamOff";

        /// <summary>A typed logon name without a suffix – {0} the current suffix.</summary>
        public const string SurnameUpnNeedsSuffix = "Wizards.Surname.UpnNeedsSuffix";

        /// <summary>A typed logon name without a suffix for an account that has no logon name.</summary>
        public const string SurnameUpnNeedsAt = "Wizards.Surname.UpnNeedsAt";

        // UPN suffix change.
        public const string UpnTitle = "Wizards.Upn.Title";

        /// <summary><em>Zmiana sufiksu UPN na @{0}</em>.</summary>
        public const string UpnChangeTitle = "Wizards.Upn.ChangeTitle";

        public const string UpnReading = "Wizards.Upn.Reading";

        /// <summary>– {0} the number read so far.</summary>
        public const string UpnReadingCount = "Wizards.Upn.ReadingCount";

        /// <summary>– {0} "12 z 40".</summary>
        public const string UpnReadingProgress = "Wizards.Upn.ReadingProgress";

        public const string UpnChooseSuffix = "Wizards.Upn.ChooseSuffix";

        /// <summary>– {0} the typed text.</summary>
        public const string UpnSuffixInvalid = "Wizards.Upn.SuffixInvalid";

        public const string UpnSuffixesNotRead = "Wizards.Upn.SuffixesNotRead";

        /// <summary><em>{0} ({1})</em> – a suffix and the number of accounts with it.</summary>
        public const string UpnSuffixChoice = "Wizards.Upn.SuffixChoice";

        public const string UpnAnySuffix = "Wizards.Upn.AnySuffix";

        /// <summary>What can depend on the old logon name.</summary>
        public const string UpnDependencyNote = "Wizards.Upn.DependencyNote";

        public const string UpnDisabled = "Wizards.Upn.Disabled";

        // The counts of the list.
        public const string UpnAccounts = "Wizards.Upn.Accounts";
        public const string UpnWillChange = "Wizards.Upn.WillChange";
        public const string UpnLeftOut = "Wizards.Upn.LeftOut";
        public const string UpnSkipped = "Wizards.Upn.Skipped";
        public const string UpnConflicts = "Wizards.Upn.Conflicts";
        public const string UpnDisabledCount = "Wizards.Upn.DisabledCount";
        public const string UpnNotIncluded = "Wizards.Upn.NotIncluded";

        /// <summary>What the change does with an account (<see cref="UpnAccountState"/>).</summary>
        public static string UpnStateKey(UpnAccountState state) => $"Wizards.Upn.State.{state}";

        // Copying memberships.
        public const string MembershipsTitle = "Wizards.Memberships.Title";

        /// <summary>– {0} the source's name.</summary>
        public const string MembershipsWindowTitle = "Wizards.Memberships.WindowTitle";

        /// <summary><em>Kopiowanie członkostw z konta {0}</em>.</summary>
        public const string MembershipsChangeTitle = "Wizards.Memberships.ChangeTitle";

        public const string MembershipsReading = "Wizards.Memberships.Reading";
        public const string MembershipsReadingTargets = "Wizards.Memberships.ReadingTargets";

        /// <summary>– {0} the source's name.</summary>
        public const string MembershipsCannotCopy = "Wizards.Memberships.CannotCopy";

        /// <summary><em>Grupy: {0}, wybrane: {1}. Konta docelowe: {2}.</em></summary>
        public const string MembershipsSummary = "Wizards.Memberships.Summary";

        /// <summary><em>Należy już: {0} z {1}</em>.</summary>
        public const string MembershipsAlreadyIn = "Wizards.Memberships.AlreadyIn";

        public const string MembershipsPrimaryGroup = "Wizards.Memberships.PrimaryGroup";
        public const string MembershipsDomainUsers = "Wizards.Memberships.DomainUsers";
        public const string MembershipsPrivileged = "Wizards.Memberships.Privileged";
        public const string MembershipsSourceIsTarget = "Wizards.Memberships.SourceIsTarget";
        public const string MembershipsNoGroups = "Wizards.Memberships.NoGroups";

        /// <summary>The proposal modes of the surname change.</summary>
        public static string ModeKey(NameChangeMode mode) => mode == NameChangeMode.NamingRules ? ModeNamingRules : ModeKeepFormat;
    }
}
