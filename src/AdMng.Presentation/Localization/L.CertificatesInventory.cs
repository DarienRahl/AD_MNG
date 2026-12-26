using AdMng.Core.Pki;
using AdMng.Core.Pki.Inventory;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The inventory of P2a (docs/dev/p-certificate-services.md 3.6): the state of a certificate in AD, in the folder and in the CA
    /// database (<c>CertInventory.State.&lt;CertificateState&gt;</c> – <i>jeszcze nieważny</i>, <i>ważny</i>, <i>wygasa</i>,
    /// <i>wygasł</i>, <i>odwołany</i>, <i>nieznany</i>) and what the CRL index of AD knows of it
    /// (<c>CertInventory.Revocation.&lt;RevocationState&gt;</c> – <i>nie wiadomo, czy odwołany</i>, with
    /// <c>CertInventory.UnknownReason.&lt;RevocationUnknownReason&gt;</c>), and the texts of the pages <i>W katalogu</i>,
    /// <i>W folderze</i> (<c>CertInventory.Owner.&lt;KeyFolderOwnerState&gt;</c>, <c>CertInventory.Kind.&lt;KeyFileRowKind&gt;</c>) and
    /// <i>Kontrole</i> (<c>CertInventory.Check.&lt;PkiCheckKind&gt;</c>). Dynamic families: <see cref="AllKeys"/>.
    /// </summary>
    public static class CertificatesInventory
    {
        // ---- Columns (the views' headers) ------------------------------------------------------------------------------------

        public const string ColumnAccount = "CertInventory.Column.Account";

        public const string ColumnSubject = "CertInventory.Column.Subject";

        public const string ColumnTemplate = "CertInventory.Column.Template";

        public const string ColumnIssuer = "CertInventory.Column.Issuer";

        public const string ColumnSerial = "CertInventory.Column.Serial";

        public const string ColumnValidFrom = "CertInventory.Column.ValidFrom";

        public const string ColumnValidTo = "CertInventory.Column.ValidTo";

        public const string ColumnDaysLeft = "CertInventory.Column.DaysLeft";

        public const string ColumnPurpose = "CertInventory.Column.Purpose";

        public const string ColumnThumbprint = "CertInventory.Column.Thumbprint";

        public const string ColumnState = "CertInventory.Column.State";

        public const string ColumnRevocation = "CertInventory.Column.Revocation";

        public const string ColumnSource = "CertInventory.Column.Source";

        public const string ColumnPerson = "CertInventory.Column.Person";

        public const string ColumnFile = "CertInventory.Column.File";

        public const string ColumnKind = "CertInventory.Column.Kind";

        public const string ColumnOwner = "CertInventory.Column.Owner";

        public const string ColumnEmail = "CertInventory.Column.Email";

        public const string ColumnBackups = "CertInventory.Column.Backups";

        public const string ColumnSeverity = "CertInventory.Column.Severity";

        public const string ColumnCheck = "CertInventory.Column.Check";

        public const string ColumnDetails = "CertInventory.Column.Details";

        public const string ColumnPage = "CertInventory.Column.Page";

        // ---- Filters, totals and row commands (both lists) -------------------------------------------------------------------

        /// <summary><i>Tylko problemy</i>.</summary>
        public const string OnlyProblems = "CertInventory.OnlyProblems";

        /// <summary>The state filter without a state.</summary>
        public const string AllStates = "CertInventory.AllStates";

        /// <summary>{0} = a state, {1} = its count (the totals per state).</summary>
        public const string StateTotal = "CertInventory.StateTotal";

        /// <summary>{0} = the expiry threshold in days (<c>CertificateExpiryWarningDays</c>).</summary>
        public const string Threshold = "CertInventory.Threshold";

        /// <summary>{0} = the rows shown, {1} = all rows (a filter is on).</summary>
        public const string Shown = "CertInventory.Shown";

        /// <summary>The account is disabled (a column's mark).</summary>
        public const string AccountDisabled = "CertInventory.AccountDisabled";

        /// <summary>{0} = when, {1} = the reason: the revocation of a certificate.</summary>
        public const string RevokedOn = "CertInventory.RevokedOn";

        /// <summary>{0} = why the CRL index cannot tell (a <c>CertInventory.UnknownReason.*</c> text).</summary>
        public const string RevocationUnknownBecause = "CertInventory.RevocationUnknownBecause";

        /// <summary>A value or file whose certificate cannot be read.</summary>
        public const string Unreadable = "CertInventory.Unreadable";

        /// <summary><i>Otwórz konto</i>: the account's properties.</summary>
        public const string OpenAccount = "CertInventory.OpenAccount";

        /// <summary><i>Historia w bazie urzędu</i>: the person's requests on the CA database page.</summary>
        public const string ShowHistory = "CertInventory.ShowHistory";

        /// <summary>The history needs a user account (a computer or a contact has no requester name).</summary>
        public const string HistoryNotAvailable = "CertInventory.HistoryNotAvailable";

        /// <summary><i>Wystaw ponownie…</i>: the wizard with the row's account.</summary>
        public const string Reissue = "CertInventory.Reissue";

        // ---- W katalogu ------------------------------------------------------------------------------------------------------

        /// <summary>The filter's hint of <i>W katalogu</i>.</summary>
        public const string DirectoryFilterHint = "CertInventory.Directory.FilterHint";

        /// <summary>{0} = the certificates, {1} = the accounts.</summary>
        public const string DirectorySummary = "CertInventory.Directory.Summary";

        /// <summary>{0} = the certificates read so far (a stage of the read).</summary>
        public const string DirectoryStage = "CertInventory.Directory.Stage";

        /// <summary>{0} = the domain: the page reads the whole domain.</summary>
        public const string DirectoryScopeDomain = "CertInventory.Directory.ScopeDomain";

        /// <summary>{0} = the container's DN the page reads.</summary>
        public const string DirectoryScopeContainer = "CertInventory.Directory.ScopeContainer";

        /// <summary><i>Wybierz kontener…</i>.</summary>
        public const string DirectoryChooseScope = "CertInventory.Directory.ChooseScope";

        /// <summary><i>Cała domena</i>.</summary>
        public const string DirectoryWholeDomain = "CertInventory.Directory.WholeDomain";

        /// <summary>The certificate is in <c>userSMIMECertificate</c> as well (Outlook's <i>Publish to GAL</i>).</summary>
        public const string AlsoInSmime = "CertInventory.Directory.AlsoInSmime";

        // ---- W folderze ------------------------------------------------------------------------------------------------------

        /// <summary>The filter's hint of <i>W folderze</i>.</summary>
        public const string FolderFilterHint = "CertInventory.Folder.FilterHint";

        /// <summary>{0} = the root folder the page scans.</summary>
        public const string FolderRoot = "CertInventory.Folder.Root";

        /// <summary>The root folder is the one of the settings.</summary>
        public const string FolderRootFromSettings = "CertInventory.Folder.RootFromSettings";

        /// <summary><i>Wybierz folder…</i>.</summary>
        public const string FolderChoose = "CertInventory.Folder.Choose";

        /// <summary>The title of the folder picker.</summary>
        public const string FolderPickTitle = "CertInventory.Folder.PickTitle";

        /// <summary><i>Folder z ustawień</i>: back to the setting's folder.</summary>
        public const string FolderUseSettings = "CertInventory.Folder.UseSettings";

        /// <summary><i>Pokaż kopie .bak</i>.</summary>
        public const string FolderShowBackups = "CertInventory.Folder.ShowBackups";

        /// <summary>No root folder: the page's state that lasts.</summary>
        public const string FolderNoRoot = "CertInventory.Folder.NoRoot";

        /// <summary>The host has no key-file store: the page's state that lasts.</summary>
        public const string FolderNoStore = "CertInventory.Folder.NoStore";

        /// <summary>{0} = the files, {1} = the person folders.</summary>
        public const string FolderSummary = "CertInventory.Folder.Summary";

        /// <summary>{0} = the files read so far (a stage of the scan).</summary>
        public const string FolderStage = "CertInventory.Folder.Stage";

        /// <summary>A <c>.sig</c> file that cannot be read.</summary>
        public const string SigUnreadable = "CertInventory.Folder.SigUnreadable";

        /// <summary>A <c>.sig</c> file whose first line is not the known header (<i>nieznany nagłówek</i>).</summary>
        public const string SigUnknownHeader = "CertInventory.Folder.SigUnknownHeader";

        /// <summary>{0} = the <c>.bak</c> copies, {1} = the oldest one's date.</summary>
        public const string FolderBackups = "CertInventory.Folder.Backups";

        /// <summary><i>Otwórz folder</i> (Explorer with the file selected).</summary>
        public const string OpenFolder = "CertInventory.Folder.OpenFolder";

        /// <summary>The folder could not be shown.</summary>
        public const string OpenFolderFailed = "CertInventory.Folder.OpenFolderFailed";

        /// <summary><i>Utwórz .sig…</i> of a <c>.pfx</c> without a <c>.sig</c>.</summary>
        public const string CreateSig = "CertInventory.Folder.CreateSig";

        // ---- Kontrole --------------------------------------------------------------------------------------------------------

        /// <summary>The filter's hint of <i>Kontrole</i>.</summary>
        public const string ChecksFilterHint = "CertInventory.Checks.FilterHint";

        /// <summary>{0} = errors, {1} = warnings, {2} = notes (the checks' summary on <i>Kontrole</i> and <i>Start</i>).</summary>
        public const string CheckCounts = "CertInventory.Checks.Counts";

        /// <summary>No check found anything.</summary>
        public const string ChecksNone = "CertInventory.Checks.None";

        /// <summary>{0} = the sources the checks did not read, {1} = the label of <see cref="ChecksAll"/>.</summary>
        public const string ChecksMissing = "CertInventory.Checks.Missing";

        /// <summary>A source of <see cref="ChecksMissing"/> read in part: {0} = its page, {1} = the one container it read.</summary>
        public const string ChecksOtherContainers = "CertInventory.Checks.OtherContainers";

        /// <summary><i>Sprawdź wszystko</i>: reads the sources that were not read, then checks.</summary>
        public const string ChecksAll = "CertInventory.Checks.All";

        /// <summary><i>Sprawdź</i>: the checks again over what was read.</summary>
        public const string ChecksRun = "CertInventory.Checks.Run";

        /// <summary>{0} = the certificates read so far: the stage of the directory.</summary>
        public const string ChecksStageDirectory = "CertInventory.Checks.StageDirectory";

        /// <summary>{0} = the files read so far: the stage of the folder.</summary>
        public const string ChecksStageFolder = "CertInventory.Checks.StageFolder";

        /// <summary>The stage of the CA databases and the rules.</summary>
        public const string ChecksStageRules = "CertInventory.Checks.StageRules";

        /// <summary>The severity filter without a severity.</summary>
        public const string AllSeverities = "CertInventory.Checks.AllSeverities";

        /// <summary><i>Przejdź do strony</i>: the row's page.</summary>
        public const string GoTo = "CertInventory.Checks.GoTo";

        /// <summary><i>Odwołaj…</i>: the certificate on the CA database page, with its revocation.</summary>
        public const string Revoke = "CertInventory.Checks.Revoke";

        /// <summary>{0} = the CA (its configuration string).</summary>
        public const string DetailCa = "CertInventory.Checks.DetailCa";

        /// <summary>{0} = the request ID.</summary>
        public const string DetailRequest = "CertInventory.Checks.DetailRequest";

        /// <summary>{0} = the serial number.</summary>
        public const string DetailSerial = "CertInventory.Checks.DetailSerial";

        /// <summary>{0} = the template.</summary>
        public const string DetailTemplate = "CertInventory.Checks.DetailTemplate";

        /// <summary>{0} = the P1 finding code.</summary>
        public const string DetailFinding = "CertInventory.Checks.DetailFinding";

        /// <summary>{0} = how many items the row stands for.</summary>
        public const string DetailCount = "CertInventory.Checks.DetailCount";

        /// <summary>{0} = the days a pending request has waited.</summary>
        public const string DetailWaiting = "CertInventory.Checks.DetailWaiting";

        /// <summary>{0} = the age of the oldest <c>.bak</c> copy in days.</summary>
        public const string DetailOldest = "CertInventory.Checks.DetailOldest";

        /// <summary>{0} = the days a CRL has left to its <c>nextUpdate</c>.</summary>
        public const string DetailNextUpdate = "CertInventory.Checks.DetailNextUpdate";

        /// <summary><c>CertInventory.State.&lt;CertificateState&gt;</c>.</summary>
        public static string StateKey(CertificateState state) => "CertInventory.State." + state;

        /// <summary><c>CertInventory.Revocation.&lt;RevocationState&gt;</c>.</summary>
        public static string RevocationKey(RevocationState state) => "CertInventory.Revocation." + state;

        /// <summary><c>CertInventory.UnknownReason.&lt;RevocationUnknownReason&gt;</c>: why the CRL index cannot tell.</summary>
        public static string UnknownReasonKey(RevocationUnknownReason reason) => "CertInventory.UnknownReason." + reason;

        /// <summary><c>CertInventory.Owner.&lt;KeyFolderOwnerState&gt;</c>: the owner check of a person folder.</summary>
        public static string OwnerKey(KeyFolderOwnerState state) => "CertInventory.Owner." + state;

        /// <summary><c>CertInventory.Kind.&lt;KeyFileRowKind&gt;</c>: what a row of <i>W folderze</i> is.</summary>
        public static string KindKey(KeyFileRowKind kind) => "CertInventory.Kind." + kind;

        /// <summary>
        /// A lone <c>.pfx</c> (<see cref="KeyFileRowKind.PfxWithoutSig"/>) while the program offers no <c>.sig</c> files: the
        /// file is not opened.
        /// </summary>
        public const string KindPfxNotOpened = "CertInventory.Kind.PfxNotOpened";

        /// <summary><c>CertInventory.Check.&lt;PkiCheckKind&gt;</c>: the title of a check.</summary>
        public static string CheckKey(PkiCheckKind kind) => "CertInventory.Check." + kind;

        /// <summary>Every key of the dynamic families (the localization tests check both languages).</summary>
        public static IEnumerable<string> AllKeys() =>
        [
            .. Enum.GetValues<CertificateState>().Select(StateKey),
            .. Enum.GetValues<RevocationState>().Select(RevocationKey),
            .. Enum.GetValues<RevocationUnknownReason>().Select(UnknownReasonKey),
            .. Enum.GetValues<KeyFolderOwnerState>().Select(OwnerKey),
            .. Enum.GetValues<KeyFileRowKind>().Select(KindKey),
            .. Enum.GetValues<PkiCheckKind>().Select(CheckKey),
        ];
    }
}
