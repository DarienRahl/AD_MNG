using System.Globalization;
using System.Resources;

namespace AdMng.PowerShell.Reading;

/// <summary>
/// The texts of Sternik AD's commands (<c>Resources/CommandStrings(.pl).resx</c>) in the window's language - the culture of the
/// session's host (audit ps-commands-8: about 28 errors and warnings were English in a Polish window). The help of the commands
/// (<c>Get-Help</c>) stays English like the help of PowerShell itself, and so do the messages of the engine and of the window's own
/// refusals of the session (the guide says so). A missing key comes back as itself in brackets (a test keeps every key present).
/// </summary>
internal static class AdmText
{
    private static readonly ResourceManager Resources = new("AdMng.PowerShell.Resources.CommandStrings", typeof(AdmText).Assembly);

    /// <summary>The text of <paramref name="key"/> in <paramref name="culture"/>.</summary>
    public static string Get(CultureInfo culture, string key) => Resources.GetString(key, culture) ?? "[" + key + "]";

    /// <summary>The text of <paramref name="key"/> formatted with <paramref name="args"/> in <paramref name="culture"/>.</summary>
    public static string Format(CultureInfo culture, string key, params object?[] args) => string.Format(culture, Get(culture, key), args);

    /// <summary>The plural form of <paramref name="keyBase"/> for <paramref name="count"/> (<c>.One</c> / <c>.Few</c> / <c>.Many</c>, the Polish rules), with the count as <c>{0}</c>.</summary>
    public static string Plural(CultureInfo culture, string keyBase, long count, params object?[] more) =>
        Format(culture, keyBase + "." + PluralForm(count), [count, .. more]);

    /// <summary>One (1), Few (2-4, 22-24, ..., not 12-14), Many; the English texts repeat one form for Few and Many.</summary>
    public static string PluralForm(long count)
    {
        var n = Math.Abs(count);
        if (n == 1)
        {
            return "One";
        }

        var lastDigit = n % 10;
        var lastTwo = n % 100;
        return lastDigit is >= 2 and <= 4 && lastTwo is < 12 or > 14 ? "Few" : "Many";
    }

    /// <summary>The keys of the texts.</summary>
    internal static class Keys
    {
        public const string NotFoundUser = "NotFound.User";
        public const string NotFoundUserUnder = "NotFound.User.Under";
        public const string NotFoundGroup = "NotFound.Group";
        public const string NotFoundGroupUnder = "NotFound.Group.Under";
        public const string NotFoundComputer = "NotFound.Computer";
        public const string NotFoundComputerUnder = "NotFound.Computer.Under";
        public const string NotFoundObject = "NotFound.Object";
        public const string NotFoundObjectUnder = "NotFound.Object.Under";
        public const string IdentityEmpty = "Identity.Empty";
        public const string DirectoryAccessDenied = "Directory.AccessDenied";
        public const string DirectoryAccessDeniedAt = "Directory.AccessDenied.At";
        public const string DirectoryNoSuchObject = "Directory.NoSuchObject";
        public const string DirectoryNoSuchObjectAt = "Directory.NoSuchObject.At";
        public const string DirectoryRefused = "Directory.Refused";
        public const string DirectoryRefusedAt = "Directory.Refused.At";
        public const string DirectoryNoAnswer = "Directory.NoAnswer";
        public const string DirectoryNoAnswerAt = "Directory.NoAnswer.At";
        public const string DirectoryLimited = "Directory.Limited";
        public const string DirectoryLimitedAt = "Directory.Limited.At";
        public const string DirectoryFailed = "Directory.Failed";
        public const string DirectoryFailedAt = "Directory.Failed.At";
        public const string AttributeHidden = "Attribute.Hidden";
        public const string PropertiesNotAName = "Properties.NotAName";
        public const string PropertiesUnknown = "Properties.Unknown";
        public const string LdapFilterInvalid = "LdapFilter.Invalid";
        public const string SearchBaseInvalid = "SearchBase.Invalid";
        public const string OpenTooMany = "Open.TooMany";
        public const string OpenNotOpened = "Open.NotOpened";
        public const string GridNoObjects = "Grid.NoObjects";

        /// <summary>{0} = the most grid windows open at a time.</summary>
        public const string GridTooMany = "Grid.TooMany";
        public const string ContextMissing = "Context.Missing";
        public const string ServicesUnavailable = "Services.Unavailable";
        public const string ExportInvalidDelimiter = "Export.InvalidDelimiter";
        public const string ExportNoObjects = "Export.NoObjects";
        public const string ExportNoFile = "Export.NoFile";
        public const string ExportFileExists = "Export.FileExists";
        public const string ExportNotFileSystem = "Export.NotFileSystem";
        public const string SearchNotAName = "Search.NotAName";
        public const string SearchUnknown = "Search.Unknown";
        public const string SearchSecret = "Search.Secret";
        public const string SearchEmptyValue = "Search.EmptyValue";
        public const string CellSecureString = "Cell.SecureString";

        /// <summary>Plural: {0} = how many members, {1} = the group, {2} = examples.</summary>
        public const string MembersMissing = "Members.Missing";

        /// <summary>Plural: {0} = the size of a binary value in bytes.</summary>
        public const string CellBinary = "Cell.Binary";

        // The pending plan (R2a, docs/dev/r2-powershell-writes.md).
        public const string PlanMissing = "Plan.Missing";
        public const string PlanTooManyObjects = "Plan.TooManyObjects";
        public const string PlanAmbiguous = "Plan.Ambiguous";
        public const string PlanNoGuid = "Plan.NoGuid";
        public const string PlanShouldProcess = "Plan.ShouldProcess";
        public const string PlanRefused = "Plan.Refused";
        public const string PlanRefusedConflict = "Plan.Refused.Conflict";
        public const string PlanDeleteCombined = "Plan.DeleteCombined";
        public const string PlanChanged = "Plan.Changed";
        public const string PlanFull = "Plan.Full";
        /// <summary>Plural: {0} = how many objects, {1} = examples.</summary>
        public const string PlanNoChange = "Plan.NoChange";
        public const string PlanEmpty = "Plan.Empty";
        public const string PlanPreviewUnavailable = "Plan.Preview.Unavailable";
        /// <summary>Plural: {0} = how many objects the plan holds.</summary>
        public const string PlanClearTarget = "Plan.Clear.Target";
        public const string PlanClearAction = "Plan.Clear.Action";
        public const string PlanNoteSkipped = "Plan.Note.Skipped";
        public const string PlanChangeNone = "Plan.Change.None";
        public const string PlanChangeAddMember = "Plan.Change.AddMember";
        public const string PlanChangeRemoveMember = "Plan.Change.RemoveMember";
        public const string PlanChangeRename = "Plan.Change.Rename";
        public const string PlanChangeMove = "Plan.Change.Move";
        public const string PlanChangeDelete = "Plan.Change.Delete";
        public const string PlanChangeDeleteSubtree = "Plan.Change.DeleteSubtree";
        public const string PlanChangeValueAdd = "Plan.Change.ValueAdd";
        public const string PlanChangeValueRemove = "Plan.Change.ValueRemove";
        public const string PlanChangeUnlock = "Plan.Change.Unlock";
        public const string PlanChangeAccount = "Plan.Change.Account";
        public const string PlanAccountLocked = "Plan.Account.Locked";
        public const string PlanAccountUnlocked = "Plan.Account.Unlocked";
        public const string PlanAccountEnabled = "Plan.Account.Enabled";
        public const string PlanAccountDisabled = "Plan.Account.Disabled";
        public const string PlanValueBytes = "Plan.Value.Bytes";
        public const string PlanValueDate = "Plan.Value.Date";
        public const string PlanValueEmpty = "Plan.Value.Empty";
        public const string PlanValueType = "Plan.Value.Type";
        public const string PlanValueTwice = "Plan.Value.Twice";
        public const string PlanNothing = "Plan.Nothing";
        public const string PlanAttributeInvalid = "Plan.Attribute.Invalid";
        public const string PlanAttributeSecret = "Plan.Attribute.Secret";
        public const string PlanTargetInvalid = "Plan.Target.Invalid";
        public const string PlanNameEmpty = "Plan.Name.Empty";
        public const string PlanRenameOne = "Plan.Rename.One";

        // New objects and passwords (R2b, docs/dev/r2b-powershell-create.md).
        public const string PlanNewNameEmpty = "Plan.New.Name.Empty";
        public const string PlanNewPathInvalid = "Plan.New.Path.Invalid";
        public const string PlanNewNoDefaultContainer = "Plan.New.NoDefaultContainer";
        public const string PlanNewManagerKind = "Plan.New.Manager.Kind";
        public const string PlanNewManagedByKind = "Plan.New.ManagedBy.Kind";
        public const string PlanNewAttributeSecret = "Plan.New.Attribute.Secret";
        public const string PlanNewAttributeTwice = "Plan.New.Attribute.Twice";
        public const string PlanNewAttributeBlocked = "Plan.New.Attribute.Blocked";
        public const string PlanNewAttributeEmpty = "Plan.New.Attribute.Empty";
        public const string PlanCellYesNo = "Plan.Cell.YesNo";
        public const string PlanCellNumber = "Plan.Cell.Number";
        public const string PlanCellGroupCategory = "Plan.Cell.GroupCategory";
        public const string PlanCellTable = "Plan.Cell.Table";
        public const string PlanOuUnprotectedHint = "Plan.New.Ou.UnprotectedHint";
        public const string PlanChangeProtection = "Plan.Change.Protection";
        public const string PlanChangeChildDeletion = "Plan.Change.ChildDeletion";
        public const string PlanProtectionOn = "Plan.Protection.On";
        public const string PlanDenied = "Plan.Protection.Denied";
        public const string PlanPasswordNotSecure = "Plan.Password.NotSecure";
        public const string PlanPasswordEmpty = "Plan.Password.Empty";
        public const string PlanPasswordBoth = "Plan.Password.Both";
        public const string PlanPasswordNone = "Plan.Password.None";
        public const string PlanPasswordLengthAlone = "Plan.Password.LengthAlone";
        public const string PlanPasswordLength = "Plan.Password.Length";
        public const string PlanPasswordPositional = "Plan.Password.Positional";
        public const string PlanPasswordNotAUser = "Plan.Password.NotAUser";
        public const string PlanEnabledWithoutPassword = "Plan.Password.EnabledWithout";
        public const string PlanChangeAtLogonWithoutPassword = "Plan.Password.ChangeAtLogonWithout";
        public const string PlanChangeNewUser = "Plan.Change.New.User";
        public const string PlanChangeNewGroup = "Plan.Change.New.Group";
        public const string PlanChangeNewContact = "Plan.Change.New.Contact";
        public const string PlanChangeNewOrganizationalUnit = "Plan.Change.New.OrganizationalUnit";
        public const string PlanChangeGroupType = "Plan.Change.GroupType";
        public const string PlanChangePassword = "Plan.Change.Password";
        public const string PlanChangeAtLogon = "Plan.Change.ChangeAtLogon";
        public const string PlanRequired = "Plan.Required";
        public const string PlanPasswordGenerated = "Plan.Password.Generated";
        public const string PlanPasswordTyped = "Plan.Password.Typed";
        public const string PlanScopeDomainLocal = "Plan.Scope.DomainLocal";
        public const string PlanScopeGlobal = "Plan.Scope.Global";
        public const string PlanScopeUniversal = "Plan.Scope.Universal";
        public const string PlanCategorySecurity = "Plan.Category.Security";
        public const string PlanCategoryDistribution = "Plan.Category.Distribution";
    }
}
