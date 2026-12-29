namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>The rarer ADUC property tabs: Dial-in, UNIX Attributes, Password Replication Policy (docs/dev/p6-aduc-tabs.md).</summary>
    public static class RareTabs
    {
        // ---- Dial-in ----

        /// <summary>ADUC's "Network Access Permission" (msNPAllowDialin).</summary>
        public const string AccessTitle = "RareTabs.Access.Title";
        public const string AccessAllow = "RareTabs.Access.Allow";
        public const string AccessDeny = "RareTabs.Access.Deny";
        public const string AccessPolicy = "RareTabs.Access.Policy";

        public const string CallbackTitle = "RareTabs.Callback.Title";
        public const string CallbackNone = "RareTabs.Callback.None";
        public const string CallbackByCaller = "RareTabs.Callback.ByCaller";
        public const string CallbackAlways = "RareTabs.Callback.Always";
        public const string CallbackNumber = "RareTabs.Callback.Number";

        public const string AddressTitle = "RareTabs.Address.Title";
        public const string AddressAssign = "RareTabs.Address.Assign";
        public const string AddressInvalid = "RareTabs.Address.Invalid";

        public const string RoutesTitle = "RareTabs.Routes.Title";
        public const string RouteDestination = "RareTabs.Routes.Destination";
        public const string RoutePrefixLength = "RareTabs.Routes.PrefixLength";
        public const string RouteGateway = "RareTabs.Routes.Gateway";
        public const string RouteMetric = "RareTabs.Routes.Metric";
        public const string RouteNotRead = "RareTabs.Routes.NotRead";
        public const string RouteInvalidDestination = "RareTabs.Routes.InvalidDestination";
        public const string RouteInvalidPrefixLength = "RareTabs.Routes.InvalidPrefixLength";
        public const string RouteInvalidGateway = "RareTabs.Routes.InvalidGateway";
        public const string RouteInvalidMetric = "RareTabs.Routes.InvalidMetric";

        // ---- UNIX Attributes ----

        public const string UnixTitle = "RareTabs.Unix.Title";
        public const string UidNumber = "RareTabs.Unix.UidNumber";

        /// <summary>The GID of a user's primary group.</summary>
        public const string PrimaryGid = "RareTabs.Unix.PrimaryGid";

        /// <summary>The GID of a group object.</summary>
        public const string GroupGid = "RareTabs.Unix.GroupGid";
        public const string HomeDirectory = "RareTabs.Unix.HomeDirectory";
        public const string LoginShell = "RareTabs.Unix.LoginShell";
        public const string NumberInvalid = "RareTabs.Unix.NumberInvalid";
        public const string ChooseGroup = "RareTabs.Unix.ChooseGroup";
        public const string NoGroupWithGid = "RareTabs.Unix.NoGroupWithGid";

        /// <summary>{0} = the name of the picked group.</summary>
        public const string GroupWithoutGid = "RareTabs.Unix.GroupWithoutGid";

        /// <summary>{0} = why.</summary>
        public const string GroupReadFailed = "RareTabs.Unix.GroupReadFailed";
        public const string GroupsTitle = "RareTabs.Unix.Groups";
        public const string NoGroupsWithGid = "RareTabs.Unix.NoGroups";
        public const string PrimaryGroup = "RareTabs.Unix.PrimaryGroupMark";

        // ---- Password Replication Policy ----

        /// <summary>The first part of the tab: the allowed and denied lists.</summary>
        public const string PolicyTab = "RareTabs.Replication.Policy";
        public const string Allowed = "RareTabs.Replication.Allowed";
        public const string Denied = "RareTabs.Replication.Denied";

        /// <summary>That the deny list wins and nested members are not expanded.</summary>
        public const string Explanation = "RareTabs.Replication.Explanation";
        public const string AlsoDenied = "RareTabs.Replication.AlsoDenied";
        public const string AlsoAllowed = "RareTabs.Replication.AlsoAllowed";
        public const string PendingAdd = "RareTabs.Replication.PendingAdd";
        public const string PendingRemove = "RareTabs.Replication.PendingRemove";

        /// <summary>{0} = allowed entries, {1} = denied entries.</summary>
        public const string Summary = "RareTabs.Replication.Summary";

        /// <summary>{0} = the names of the privileged or very broad principals.</summary>
        public const string ConfirmCache = "RareTabs.Replication.ConfirmCache";

        /// <summary>{0} = the names of the default entries.</summary>
        public const string ConfirmRemoveDeny = "RareTabs.Replication.ConfirmRemoveDeny";
        public const string Revealed = "RareTabs.Replication.Revealed";

        /// <summary>{0} = number of accounts.</summary>
        public const string RevealedCount = "RareTabs.Replication.RevealedCount";
        public const string RevealedEmpty = "RareTabs.Replication.RevealedEmpty";

        /// <summary>The column of the pre-Windows 2000 name of a revealed account.</summary>
        public const string LogonNameColumn = "RareTabs.Replication.LogonName";
    }
}
