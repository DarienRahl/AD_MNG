namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>The read-only reports of phase 4: large groups, object counts per OU, membership of several users.</summary>
    public static class Reports
    {
        public const string ExportTitle = "Reports.ExportTitle";

        /// <summary>– shown while objects are added to the basket.</summary>
        public const string AddingToBasket = "Reports.AddingToBasket";

        public const string AddStopped = "Reports.AddStopped";
        public const string AddFailed = "Reports.AddFailed";

        /// <summary>A base outside the domain of the connection was chosen.</summary>
        public const string BaseOutsideDomain = "Reports.BaseOutsideDomain";

        /// <summary>A read found no group at all (large groups, membership): there is nothing a filter could hide.</summary>
        public const string NoGroups = "Reports.NoGroups";

        /// <summary>Texts of the report windows that several of them show.</summary>
        public static class View
        {
            public const string Scope = "Reports.View.Scope";
            public const string PickContainer = "Reports.View.PickContainer";
            public const string WholeDomain = "Reports.View.WholeDomain";
            public const string Read = "Reports.View.Read";
            public const string ExportCsv = "Reports.View.ExportCsv";
            public const string ShowInTree = "Reports.View.ShowInTree";
            public const string Path = "Reports.View.Path";
        }

        /// <summary>The <em>large groups</em> report.</summary>
        public static class LargeGroups
        {
            public const string Title = "Reports.LargeGroups.Title";

            /// <summary>The menu item and palette entry that open the window.</summary>
            public const string Command = "Reports.LargeGroups.Command";

            public const string CountNested = "Reports.LargeGroups.CountNested";

            /// <summary>Label of the minimum number of direct members.</summary>
            public const string MinimumMembers = "Reports.LargeGroups.MinimumMembers";

            /// <summary>Hint of an empty minimum: no minimum.</summary>
            public const string NoMinimum = "Reports.LargeGroups.NoMinimum";

            public const string Show = "Reports.LargeGroups.Show";
            public const string Filter = "Reports.LargeGroups.Filter";

            /// <summary>– {0} the domain.</summary>
            public const string WindowTitle = "Reports.LargeGroups.WindowTitle";

            /// <summary>– {0} the accounts read so far.</summary>
            public const string ReadingPrimary = "Reports.LargeGroups.ReadingPrimary";

            /// <summary>– {0} the groups read so far.</summary>
            public const string ReadingGroups = "Reports.LargeGroups.ReadingGroups";

            /// <summary>– {0} the number of groups.</summary>
            public const string ReadDone = "Reports.LargeGroups.ReadDone";

            /// <summary>– {0} the number of groups read.</summary>
            public const string Stopped = "Reports.LargeGroups.Stopped";

            /// <summary>Stopped before any group was read.</summary>
            public const string StoppedEmpty = "Reports.LargeGroups.StoppedEmpty";

            public const string ReadFailed = "Reports.LargeGroups.ReadFailed";

            /// <summary>– {0} "2 of 5".</summary>
            public const string Counting = "Reports.LargeGroups.Counting";

            /// <summary>– {0} the number of groups.</summary>
            public const string CountDone = "Reports.LargeGroups.CountDone";

            /// <summary>– {0} the number of groups counted, {1} the number asked for.</summary>
            public const string CountStopped = "Reports.LargeGroups.CountStopped";

            public const string CountFailed = "Reports.LargeGroups.CountFailed";
            public const string CountAgain = "Reports.LargeGroups.CountAgain";

            /// <summary>Why a nested count can be lower than the direct one.</summary>
            public const string NestedNote = "Reports.LargeGroups.NestedNote";

            /// <summary>– {0} the groups read, {1} the groups shown, {2} the base they were read under.</summary>
            public const string Summary = "Reports.LargeGroups.Summary";

            /// <summary>– as <see cref="Summary"/>, for a list that is not complete.</summary>
            public const string SummaryIncomplete = "Reports.LargeGroups.SummaryIncomplete";

            public const string NotRead = "Reports.LargeGroups.NotRead";
            public const string NoMatch = "Reports.LargeGroups.NoMatch";
            public const string KindAll = "Reports.LargeGroups.Kind.All";
            public const string KindSecurity = "Reports.LargeGroups.Kind.Security";
            public const string KindDistribution = "Reports.LargeGroups.Kind.Distribution";

            // Columns of the CSV file.
            public const string ColumnName = "Reports.LargeGroups.Column.Name";
            public const string ColumnLogonName = "Reports.LargeGroups.Column.LogonName";
            public const string ColumnType = "Reports.LargeGroups.Column.Type";
            public const string ColumnDirect = "Reports.LargeGroups.Column.Direct";
            public const string ColumnMemberValues = "Reports.LargeGroups.Column.MemberValues";
            public const string ColumnPrimaryMembers = "Reports.LargeGroups.Column.PrimaryMembers";
            public const string ColumnNestedUsers = "Reports.LargeGroups.Column.NestedUsers";
            public const string ColumnNestedComputers = "Reports.LargeGroups.Column.NestedComputers";
            public const string ColumnNestedGroups = "Reports.LargeGroups.Column.NestedGroups";
            public const string ColumnNestedContacts = "Reports.LargeGroups.Column.NestedContacts";
            public const string ColumnNestedOther = "Reports.LargeGroups.Column.NestedOther";
            public const string ColumnNestedTotal = "Reports.LargeGroups.Column.NestedTotal";
        }

        /// <summary>The <em>object counts per OU</em> report.</summary>
        public static class Containers
        {
            public const string Title = "Reports.Containers.Title";

            /// <summary>The menu item, the context menu of a tree node and the menu title of <see cref="SelectedCommand"/>.</summary>
            public const string Command = "Reports.Containers.Command";

            /// <summary>The palette entry of the selected container of a list.</summary>
            public const string SelectedCommand = "Reports.Containers.SelectedCommand";

            /// <summary>Why the command of the selected container is off.</summary>
            public const string SelectOneContainer = "Reports.Containers.SelectOneContainer";

            public const string HideEmpty = "Reports.Containers.HideEmpty";

            /// <summary>– {0} the domain.</summary>
            public const string WindowTitle = "Reports.Containers.WindowTitle";

            /// <summary>– {0} the objects counted so far.</summary>
            public const string Reading = "Reports.Containers.Reading";

            /// <summary>– {0} the objects counted, {1} the rows.</summary>
            public const string ReadDone = "Reports.Containers.ReadDone";

            public const string Stopped = "Reports.Containers.Stopped";
            public const string ReadFailed = "Reports.Containers.ReadFailed";

            /// <summary>– {0} the rows shown, {1} the objects counted, {2} the base they were read under.</summary>
            public const string Summary = "Reports.Containers.Summary";

            public const string NotRead = "Reports.Containers.NotRead";
            public const string AllHidden = "Reports.Containers.AllHidden";

            // Columns of the CSV file.
            public const string ColumnPath = "Reports.Containers.Column.Path";
            public const string ColumnType = "Reports.Containers.Column.Type";
            public const string ColumnUsers = "Reports.Containers.Column.Users";
            public const string ColumnComputers = "Reports.Containers.Column.Computers";
            public const string ColumnGroups = "Reports.Containers.Column.Groups";
            public const string ColumnContacts = "Reports.Containers.Column.Contacts";
            public const string ColumnTotal = "Reports.Containers.Column.Total";
            public const string ColumnAllUsers = "Reports.Containers.Column.AllUsers";
            public const string ColumnAllComputers = "Reports.Containers.Column.AllComputers";
            public const string ColumnAllGroups = "Reports.Containers.Column.AllGroups";
            public const string ColumnAllContacts = "Reports.Containers.Column.AllContacts";
            public const string ColumnAllTotal = "Reports.Containers.Column.AllTotal";
        }

        /// <summary>The <em>effective membership of several users</em> report.</summary>
        public static class Membership
        {
            public const string Title = "Reports.Membership.Title";

            /// <summary>The menu item of the <em>Tools</em> menu and the palette entry that open the window with no account.</summary>
            public const string Command = "Reports.Membership.Command";

            /// <summary>The palette entry of the selected users of a list.</summary>
            public const string SelectedCommand = "Reports.Membership.SelectedCommand";

            /// <summary>The menu title of <see cref="SelectedCommand"/>.</summary>
            public const string SelectedMenuCommand = "Reports.Membership.SelectedMenuCommand";

            /// <summary>Why the command of the selection is off.</summary>
            public const string SelectUsers = "Reports.Membership.SelectUsers";

            /// <summary>– {0} the rows of the selection that are still loading.</summary>
            public const string SkippedLoading = "Reports.Membership.SkippedLoading";

            /// <summary>Texts only the window shows.</summary>
            public static class View
            {
                /// <summary>The heading of the list of accounts.</summary>
                public const string Accounts = "Reports.Membership.View.Accounts";

                public const string FromBasket = "Reports.Membership.View.FromBasket";

                /// <summary>Label of the box of pasted entries.</summary>
                public const string PasteLabel = "Reports.Membership.View.PasteLabel";

                public const string PasteHint = "Reports.Membership.View.PasteHint";
                public const string FromList = "Reports.Membership.View.FromList";

                /// <summary>Heading of the entries of a pasted list that were not added.</summary>
                public const string NotAdded = "Reports.Membership.View.NotAdded";

                /// <summary>Label of the choice of the groups shown.</summary>
                public const string Groups = "Reports.Membership.View.Groups";

                public const string SecurityOnly = "Reports.Membership.View.SecurityOnly";
                public const string Matrix = "Reports.Membership.View.Matrix";
                public const string List = "Reports.Membership.View.List";
                public const string ExportMatrix = "Reports.Membership.View.ExportMatrix";
                public const string ExportList = "Reports.Membership.View.ExportList";
                public const string EditUsers = "Reports.Membership.View.EditUsers";
                public const string EditGroups = "Reports.Membership.View.EditGroups";
                public const string UsersToBasket = "Reports.Membership.View.UsersToBasket";
                public const string GroupsToBasket = "Reports.Membership.View.GroupsToBasket";
            }

            public const string MatrixFileName = "Reports.Membership.MatrixFileName";
            public const string ListFileName = "Reports.Membership.ListFileName";

            /// <summary>– {0} the accounts listed, {1} the largest number.</summary>
            public const string AccountsText = "Reports.Membership.AccountsText";

            /// <summary>– {0} the accounts added.</summary>
            public const string Added = "Reports.Membership.Added";

            /// <summary>– {0} the accounts added from a pasted list.</summary>
            public const string AddedFromList = "Reports.Membership.AddedFromList";

            /// <summary>– {0} the accounts added from the basket.</summary>
            public const string AddedFromBasket = "Reports.Membership.AddedFromBasket";

            /// <summary>– {0} the accounts that are listed already.</summary>
            public const string AlreadyListed = "Reports.Membership.AlreadyListed";

            /// <summary>– {0} the largest number, {1} the accounts that did not fit.</summary>
            public const string DidNotFit = "Reports.Membership.DidNotFit";

            /// <summary>– {0} the objects of a selection or of the basket that are no users.</summary>
            public const string LeftOutNotUsers = "Reports.Membership.LeftOutNotUsers";

            /// <summary>– {0} the entries of a pasted list that were not added.</summary>
            public const string Unresolved = "Reports.Membership.Unresolved";

            public const string EmptyList = "Reports.Membership.EmptyList";
            public const string LookupStopped = "Reports.Membership.LookupStopped";

            /// <summary>– {0} the accounts that match.</summary>
            public const string EntryAmbiguous = "Reports.Membership.Entry.Ambiguous";

            public const string EntryNotFound = "Reports.Membership.Entry.NotFound";
            public const string EntryNotValid = "Reports.Membership.Entry.NotValid";
            public const string EntryOtherDomain = "Reports.Membership.Entry.OtherDomain";
            public const string EntryNotChecked = "Reports.Membership.Entry.NotChecked";

            public const string StatePending = "Reports.Membership.State.Pending";
            public const string StateLeftOut = "Reports.Membership.State.LeftOut";
            public const string StateRead = "Reports.Membership.State.Read";
            public const string StateDisabled = "Reports.Membership.State.Disabled";

            /// <summary>– {0} the accounts and groups read so far.</summary>
            public const string Reading = "Reports.Membership.Reading";

            /// <summary>– {0} the users, {1} the groups.</summary>
            public const string ReadDone = "Reports.Membership.ReadDone";

            /// <summary>– {0} the accounts that are no user of the domain.</summary>
            public const string LeftOut = "Reports.Membership.LeftOut";

            /// <summary>– {0} the groups the DC did not return.</summary>
            public const string NotRead = "Reports.Membership.NotRead";

            public const string Stopped = "Reports.Membership.Stopped";
            public const string ReadFailed = "Reports.Membership.ReadFailed";
            public const string Outdated = "Reports.Membership.Outdated";

            /// <summary>– {0} the users, {1} the groups shown, {2} the groups of the report.</summary>
            public const string Summary = "Reports.Membership.Summary";

            public const string NoAccounts = "Reports.Membership.NoAccounts";
            public const string NotReadYet = "Reports.Membership.NotReadYet";
            public const string NoMatch = "Reports.Membership.NoMatch";

            public const string FilterAll = "Reports.Membership.Filter.All";
            public const string FilterCommon = "Reports.Membership.Filter.Common";
            public const string FilterDifferences = "Reports.Membership.Filter.Differences";

            // How an account is a member (cells of the matrix and the list).
            public const string Direct = "Reports.Membership.How.Direct";
            public const string Primary = "Reports.Membership.How.Primary";
            public const string Nested = "Reports.Membership.How.Nested";

            // Columns of the CSV files.
            public const string ColumnAccount = "Reports.Membership.Column.Account";
            public const string ColumnGroup = "Reports.Membership.Column.Group";
            public const string ColumnType = "Reports.Membership.Column.Type";
            public const string ColumnHow = "Reports.Membership.Column.How";
            public const string ColumnPath = "Reports.Membership.Column.Path";
            public const string ColumnGroupDn = "Reports.Membership.Column.GroupDn";
        }
    }
}
