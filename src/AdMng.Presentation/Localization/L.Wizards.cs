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
        /// <summary>The command of the list, the Action menu and the palette.</summary>
        public const string SurnameCommand = "Wizards.Surname.Command";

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

        // The window of the surname change (App only).
        public const string SurnameViewSectionNewName = "Wizards.Surname.View.SectionNewName";
        public const string SurnameViewNewSurname = "Wizards.Surname.View.NewSurname";
        public const string SurnameViewNewGivenName = "Wizards.Surname.View.NewGivenName";
        public const string SurnameViewEmptyKeeps = "Wizards.Surname.View.EmptyKeeps";
        public const string SurnameViewMode = "Wizards.Surname.View.Mode";
        public const string SurnameViewKeepOldAddress = "Wizards.Surname.View.KeepOldAddress";
        public const string SurnameViewSectionValues = "Wizards.Surname.View.SectionValues";
        public const string SurnameViewColumnWrite = "Wizards.Surname.View.ColumnWrite";
        public const string SurnameViewColumnValue = "Wizards.Surname.View.ColumnValue";
        public const string SurnameViewColumnCurrent = "Wizards.Surname.View.ColumnCurrent";
        public const string SurnameViewColumnNew = "Wizards.Surname.View.ColumnNew";

        /// <summary>The name of a check box for a screen reader - {0} the value's name.</summary>
        public const string SurnameViewWriteName = "Wizards.Surname.View.WriteName";

        /// <summary>– {0} the value's name.</summary>
        public const string SurnameViewCurrentName = "Wizards.Surname.View.CurrentName";

        /// <summary>– {0} the value's name.</summary>
        public const string SurnameViewNewName = "Wizards.Surname.View.NewName";

        // UPN suffix change.
        /// <summary>The command of the list, the tree, the Action menu and the palette.</summary>
        public const string UpnCommand = "Wizards.Upn.Command";

        /// <summary>The command of the members of a group, as the palette names it.</summary>
        public const string UpnMembersCommand = "Wizards.Upn.MembersCommand";

        /// <summary>The same command, shorter, as the menus name it.</summary>
        public const string UpnMembersMenuCommand = "Wizards.Upn.MembersMenuCommand";

        /// <summary>Selected rows that are still loading were left out - {0} their number.</summary>
        public const string UpnSkippedLoading = "Wizards.Upn.SkippedLoading";

        public const string UpnTitle = "Wizards.Upn.Title";

        // Where the accounts come from.
        /// <summary>– {0} the number of selected objects.</summary>
        public const string UpnSourceSelection = "Wizards.Upn.Source.Selection";

        /// <summary>– {0} the path of the container; its sub-OUs are read too.</summary>
        public const string UpnSourceSubtree = "Wizards.Upn.Source.Subtree";

        /// <summary>– {0} the path of the container; its own accounts only.</summary>
        public const string UpnSourceLevel = "Wizards.Upn.Source.Level";

        /// <summary>– {0} the group's name; members of nested groups too.</summary>
        public const string UpnSourceGroup = "Wizards.Upn.Source.Group";

        /// <summary>– {0} the group's name; direct members only.</summary>
        public const string UpnSourceGroupDirect = "Wizards.Upn.Source.GroupDirect";

        /// <summary>A source that was read whole and holds no user or inetOrgPerson.</summary>
        public const string UpnNoAccounts = "Wizards.Upn.NoAccounts";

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

        // The window of the UPN suffix change (App only).
        public const string UpnViewSectionSuffix = "Wizards.Upn.View.SectionSuffix";
        public const string UpnViewNewSuffix = "Wizards.Upn.View.NewSuffix";
        public const string UpnViewFromSuffix = "Wizards.Upn.View.FromSuffix";
        public const string UpnViewSectionAccounts = "Wizards.Upn.View.SectionAccounts";
        public const string UpnViewColumnChange = "Wizards.Upn.View.ColumnChange";
        public const string UpnViewColumnCurrent = "Wizards.Upn.View.ColumnCurrent";
        public const string UpnViewColumnNew = "Wizards.Upn.View.ColumnNew";
        public const string UpnViewColumnState = "Wizards.Upn.View.ColumnState";
        public const string UpnViewColumnNote = "Wizards.Upn.View.ColumnNote";
        public const string UpnViewColumnLocation = "Wizards.Upn.View.ColumnLocation";

        /// <summary>The name of a check box for a screen reader - {0} the account's name.</summary>
        public const string UpnViewChangeName = "Wizards.Upn.View.ChangeName";

        // Copying memberships.
        /// <summary>The command of the list, the Action menu and the palette.</summary>
        public const string MembershipsCommand = "Wizards.Memberships.Command";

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

        // The window of copying memberships (App only).
        public const string MembershipsViewSectionSource = "Wizards.Memberships.View.SectionSource";
        public const string MembershipsViewSectionTargets = "Wizards.Memberships.View.SectionTargets";
        public const string MembershipsViewAddTargets = "Wizards.Memberships.View.AddTargets";
        public const string MembershipsViewNoTargets = "Wizards.Memberships.View.NoTargets";

        /// <summary>The name of a Remove button for a screen reader - {0} the account's name.</summary>
        public const string MembershipsViewRemoveName = "Wizards.Memberships.View.RemoveName";

        public const string MembershipsViewSectionGroups = "Wizards.Memberships.View.SectionGroups";
        public const string MembershipsViewSectionNotCopied = "Wizards.Memberships.View.SectionNotCopied";
        public const string MembershipsViewColumnAdd = "Wizards.Memberships.View.ColumnAdd";
        public const string MembershipsViewColumnGroup = "Wizards.Memberships.View.ColumnGroup";
        public const string MembershipsViewColumnMembership = "Wizards.Memberships.View.ColumnMembership";
        public const string MembershipsViewColumnNote = "Wizards.Memberships.View.ColumnNote";
        public const string MembershipsViewColumnLocation = "Wizards.Memberships.View.ColumnLocation";
        public const string MembershipsViewColumnType = "Wizards.Memberships.View.ColumnType";

        /// <summary>The proposal modes of the surname change.</summary>
        public static string ModeKey(NameChangeMode mode) => mode == NameChangeMode.NamingRules ? ModeNamingRules : ModeKeepFormat;
    }
}
