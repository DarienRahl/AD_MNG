using AdMng.Core.Pki;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// Issuance on behalf of many people (P2a, docs/dev/p-certificate-services.md 3.3, 3.12): the plan's titles, the texts of the
    /// steps that did not end as planned, the close question of the connection window and of <i>Rozłącz</i> (passwords neither shown
    /// nor copied, held keys, <i>Odrzuć te żądania</i>), and the dynamic families (<see cref="AllKeys"/>) – the outcome states
    /// <c>CertIssue.Status.&lt;IssuanceStatus&gt;</c>, the program's own failures <c>CertIssue.Failure.&lt;IssuanceFailure&gt;</c>, and
    /// the arguments of the issue texts <c>Issue.&lt;KeyFileIssueCodes&gt;</c>: <c>CertIssue.Blocker.&lt;SigningTemplateBlocker&gt;</c>,
    /// <c>CertIssue.PathProblem.&lt;KeyFilePathProblem&gt;</c>, <c>CertIssue.PasswordProblem.&lt;…&gt;</c>,
    /// <c>CertIssue.AgentProblem.&lt;…&gt;</c> and <c>CertIssue.KeyFileError.&lt;KeyFileErrorKind&gt;</c>; also the texts of the
    /// wizard <i>Wystaw dla wielu osób…</i> and of <i>Utwórz .sig z pliku .pfx…</i>, with the labels, commands and column titles
    /// their views use.
    /// </summary>
    public static class CertificatesIssue
    {
        /// <summary>The title of an issuance plan (its preview, the activity, the audit's run).</summary>
        public const string PlanTitle = "CertIssue.PlanTitle";

        /// <summary>The prefix of the <c>.pfx</c> friendly name (<c>EOBO - &lt;displayName&gt;</c>, as the scripts set it).</summary>
        public const string FriendlyNamePrefix = "CertIssue.FriendlyNamePrefix";

        /// <summary>The title of the deferred <i>zastąpiony</i> revocation after <i>Odbierz</i> or <i>Zapisz ponownie…</i>.</summary>
        public const string PreviousRevocationTitle = "CertIssue.PreviousRevocationTitle";

        /// <summary>A pending row whose request the CA already issued (<c>IssuanceOutcome.IssuedNotRetrieved</c>).</summary>
        public const string IssuedNotRetrieved = "CertIssue.IssuedNotRetrieved";

        /// <summary>The step's text: the CA issued, the key files were not written.</summary>
        public const string KeyFilesNotWritten = "CertIssue.KeyFilesNotWritten";

        /// <summary>{0} = why the files were not written (a <c>CertIssue.KeyFileError.*</c> text).</summary>
        public const string KeyFilesNotWrittenBecause = "CertIssue.KeyFilesNotWrittenBecause";

        /// <summary>The step's text: the re-check right before the write found the folder of another person.</summary>
        public const string KeyFilesOwnerMismatch = "CertIssue.KeyFilesOwnerMismatch";

        /// <summary>The step's text: no answer to the submit – the CA may have issued (<i>Sprawdź w bazie urzędu</i>).</summary>
        public const string MayHaveIssued = "CertIssue.MayHaveIssued";

        /// <summary>The step's text: an <c>AfterIssuance</c> revocation whose issuance issued nothing.</summary>
        public const string NotAfterIssuance = "CertIssue.NotAfterIssuance";

        /// <summary>The step's text: the revocation waits until the pending request is retrieved.</summary>
        public const string Deferred = "CertIssue.Deferred";

        /// <summary>The title of the close question of the connection window.</summary>
        public const string CloseConnectionTitle = "CertIssue.Close.ConnectionTitle";

        /// <summary>{0} = the number of generated passwords neither shown nor copied.</summary>
        public const string CloseUnhandedPasswords = "CertIssue.Close.UnhandedPasswords";

        /// <summary>{0} = the number of pending requests whose keys are held.</summary>
        public const string ClosePending = "CertIssue.Close.Pending";

        /// <summary>{0} = the number of requests the CA issued whose certificates did not come back (no denial possible).</summary>
        public const string CloseIssuedNotRetrieved = "CertIssue.Close.IssuedNotRetrieved";

        /// <summary>{0} = the number of issued certificates whose key files were not written.</summary>
        public const string CloseFilesNotWritten = "CertIssue.Close.FilesNotWritten";

        /// <summary>The end of the question of <i>Rozłącz</i>.</summary>
        public const string CloseConfirmDisconnect = "CertIssue.Close.ConfirmDisconnect";

        /// <summary>The end of the question of the connection window's close.</summary>
        public const string CloseConfirmConnection = "CertIssue.Close.ConfirmConnection";

        /// <summary><i>Odrzuć te żądania</i>: the third answer of the question (the deny plan runs before the session closes).</summary>
        public const string DenyAlternative = "CertIssue.Close.DenyAlternative";

        /// <summary>The title of the plan that denies the held requests.</summary>
        public const string DenyPlanTitle = "CertIssue.Close.DenyPlanTitle";

        /// <summary>{0} = the requests not denied, {1} = the requests of the plan.</summary>
        public const string DenyFailed = "CertIssue.Close.DenyFailed";

        /// <summary>The preview's text of a new certificate (the action column names the step).</summary>
        public const string PreviewNewCertificate = "CertIssue.Preview.NewCertificate";

        /// <summary>{0} = the template, {1} = the CA's configuration string.</summary>
        public const string PreviewTemplateOnCa = "CertIssue.Preview.TemplateOnCa";

        /// <summary>The <c>.pfx</c> is written with a password the operator typed (never shown back).</summary>
        public const string PreviewTypedPassword = "CertIssue.Preview.TypedPassword";

        /// <summary>The password is generated at execution.</summary>
        public const string PreviewGeneratedPassword = "CertIssue.Preview.GeneratedPassword";

        // The wizard's steps, people, template, agent and files
        public const string NotAvailable = "CertIssue.NotAvailable";
        public const string StageTemplates = "CertIssue.Stage.Templates";
        public const string StageAgents = "CertIssue.Stage.Agents";
        /// <summary>{0} = the accounts read so far.</summary>
        public const string StagePeople = "CertIssue.Stage.People";
        /// <summary>{0} = the number of people.</summary>
        public const string PeopleSummary = "CertIssue.People.Summary";
        /// <summary>{0} = the number of people, {1} = the ticked ones.</summary>
        public const string PeopleSummaryTicked = "CertIssue.People.SummaryTicked";
        public const string ScopeForest = "CertIssue.People.ScopeForest";
        public const string ScopeDomain = "CertIssue.People.ScopeDomain";
        public const string AddressAmbiguous = "CertIssue.People.AddressAmbiguous";
        public const string AddressInvalid = "CertIssue.People.AddressInvalid";
        public const string AddressNotFound = "CertIssue.People.AddressNotFound";
        public const string Adding = "CertIssue.People.Adding";
        /// <summary>{0} = the objects that are not people.</summary>
        public const string SkippedNotUsers = "CertIssue.People.SkippedNotUsers";
        public const string NoteDisabled = "CertIssue.People.NoteDisabled";
        public const string NoteNoAddress = "CertIssue.People.NoteNoAddress";
        public const string NoteTier0 = "CertIssue.People.NoteTier0";
        public const string NoteNoDomain = "CertIssue.People.NoteNoDomain";
        /// <summary>{0} = the name, {1} = the logon name.</summary>
        public const string AddressMatch = "CertIssue.People.AddressMatch";
        public const string PickRootTitle = "CertIssue.Files.PickRootTitle";
        public const string EncryptionAes = "CertIssue.Files.EncryptionAes";
        public const string EncryptionTripleDes = "CertIssue.Files.EncryptionTripleDes";
        public const string ThreeDesWarning = "CertIssue.Files.ThreeDesWarning";
        public const string RootMissing = "CertIssue.Files.RootMissing";
        /// <summary>{0} = the length.</summary>
        public const string GeneratedPasswords = "CertIssue.Files.GeneratedPasswords";
        /// <summary>{0} = the people not listed in the preview of the folders.</summary>
        public const string LayoutMore = "CertIssue.Files.LayoutMore";
        public const string PasswordMismatch = "CertIssue.Files.PasswordMismatch";
        public const string NoPublishingAuthority = "CertIssue.Template.NoPublishingAuthority";
        public const string NoSelectableTemplate = "CertIssue.Template.NoSelectableTemplate";
        /// <summary>{0} = the validity period, {1} = the smallest key.</summary>
        public const string TemplateDetails = "CertIssue.Template.Details";
        /// <summary>{0} = the reasons (<c>CertIssue.Blocker.*</c>).</summary>
        public const string TemplateBlocked = "CertIssue.Template.Blocked";
        public const string NoAgent = "CertIssue.Agent.None";
        public const string NoUsableAgent = "CertIssue.Agent.NoneUsable";
        public const string PickAgent = "CertIssue.Agent.Pick";
        public const string AgentRemembered = "CertIssue.Agent.Remembered";
        public const string AgentMatched = "CertIssue.Agent.Matched";
        public const string AgentHardwareKey = "CertIssue.Agent.HardwareKey";
        public const string AgentNeedsElevation = "CertIssue.Agent.NeedsElevation";
        /// <summary>{0} = from, {1} = to.</summary>
        public const string Period = "CertIssue.Period";

        // The preview and the run
        public const string Planning = "CertIssue.Preview.Planning";
        /// <summary>{0} = to run, {1} = with errors, {2} = excluded.</summary>
        public const string PreviewSummary = "CertIssue.Preview.Summary";
        /// <summary>{0} = the number of people.</summary>
        public const string RunButton = "CertIssue.Preview.Run";
        /// <summary>{0} = the people the CA's restrictions exclude.</summary>
        public const string RestrictionsExclude = "CertIssue.Preview.RestrictionsExclude";
        public const string RestrictionsNotChecked = "CertIssue.Preview.RestrictionsNotChecked";
        public const string RestrictionsNone = "CertIssue.Preview.RestrictionsNone";
        public const string RestrictionsAllow = "CertIssue.Preview.RestrictionsAllow";
        public const string ScriptCopied = "CertIssue.Preview.ScriptCopied";

        /// <summary>A tick changed and no plan matches it (a replan runs, was stopped or failed): nothing runs until one does.</summary>
        public const string PlanOutOfDate = "CertIssue.Preview.OutOfDate";
        public const string ReplanAction = "CertIssue.Preview.Replan";

        /// <summary>The fields the CA takes from the request (a template whose subject is supplied in it).</summary>
        public const string CaFieldsFromRequest = "CertIssue.Preview.CaFieldsFromRequest";

        /// <summary>The fields the CA replaces with the person's data in Active Directory.</summary>
        public const string CaFieldsFromAd = "CertIssue.Preview.CaFieldsFromAd";
        public const string CaFieldsSid = "CertIssue.Preview.CaFieldsSid";

        /// <summary>
        /// The run changed no person completely although the CA issued, or may have issued, a certificate (files not written, no
        /// answer): said instead of "nothing was changed". {0} = the people that failed.
        /// </summary>
        public const string IssuedNotCompleted = "CertIssue.Run.IssuedNotCompleted";

        /// <summary><i>Odbierz</i> of a request that is no longer held, or is being retrieved.</summary>
        public const string RequestNotHeld = "CertIssue.RequestNotHeld";

        /// <summary><i>Zapisz ponownie…</i> of a key that is no longer held, or whose files are being written.</summary>
        public const string KeyNotHeld = "CertIssue.KeyNotHeld";

        // The results, the QR code and the report
        /// <summary>{0} = issued, {1} = pending, {2} = not issued.</summary>
        public const string ResultsSummary = "CertIssue.Results.Summary";
        /// <summary>{0} = issued without key files; a clause joined to the summary with a semicolon.</summary>
        public const string ResultsWithoutFiles = "CertIssue.Results.WithoutFiles";
        /// <summary>{0} = the people of the run not issued for.</summary>
        public const string ResultsSkipped = "CertIssue.Results.Skipped";
        public const string RowDropped = "CertIssue.Results.RowDropped";
        public const string RowDroppedHint = "CertIssue.Results.RowDroppedHint";
        public const string RowGivenUp = "CertIssue.Results.RowGivenUp";
        public const string RowPreviousOwed = "CertIssue.Results.RowPreviousOwed";
        /// <summary>{0} = the written files, {1} = the number of earlier files kept.</summary>
        public const string RowFilesWithBackups = "CertIssue.Results.RowFilesWithBackups";
        public const string PasswordCleared = "CertIssue.Results.PasswordCleared";
        public const string PasswordTyped = "CertIssue.Results.PasswordTyped";
        public const string PasswordCopied = "CertIssue.Results.PasswordCopied";
        public const string Retrieving = "CertIssue.Results.Retrieving";
        public const string Retrieved = "CertIssue.Results.Retrieved";
        public const string StillPending = "CertIssue.Results.StillPending";
        public const string Writing = "CertIssue.Results.Writing";
        public const string Rewritten = "CertIssue.Results.Rewritten";
        public const string GiveUpTitle = "CertIssue.Results.GiveUpTitle";
        public const string GiveUpMessage = "CertIssue.Results.GiveUpMessage";
        public const string PreparingRevocation = "CertIssue.Results.PreparingRevocation";
        public const string RevokeNothing = "CertIssue.Results.RevokeNothing";
        public const string SmsNumberInvalid = "CertIssue.Sms.NumberInvalid";
        /// <summary>The SMS itself, {0} = the password; no diacritics (GSM 7-bit, one segment).</summary>
        public const string SmsText = "CertIssue.Sms.Text";
        public const string SmsTooLong = "CertIssue.Sms.TooLong";
        public const string ReportTitle = "CertIssue.Report.Title";
        public const string ColumnName = "CertIssue.Column.Name";
        public const string ColumnAccount = "CertIssue.Column.Account";
        public const string ColumnStatus = "CertIssue.Column.Status";
        public const string ColumnRequestId = "CertIssue.Column.RequestId";
        public const string ColumnSerial = "CertIssue.Column.Serial";
        public const string ColumnValidity = "CertIssue.Column.Validity";
        public const string ColumnFiles = "CertIssue.Column.Files";
        public const string ColumnMessage = "CertIssue.Column.Message";

        // Utwórz .sig z pliku .pfx…
        public const string SigNotAvailable = "CertIssue.Sig.NotAvailable";
        public const string SigPickTitle = "CertIssue.Sig.PickTitle";
        public const string SigPasswordNotOpenable = "CertIssue.Sig.PasswordNotOpenable";
        public const string SigReading = "CertIssue.Sig.Reading";
        public const string SigWriting = "CertIssue.Sig.Writing";
        public const string SigWritten = "CertIssue.Sig.Written";
        public const string SigExpired = "CertIssue.Sig.Expired";
        public const string SigNotYetValid = "CertIssue.Sig.NotYetValid";
        public const string SigAccountNotFound = "CertIssue.Sig.AccountNotFound";
        public const string SigOwnerMatches = "CertIssue.Sig.OwnerMatches";
        public const string SigOwnerEmpty = "CertIssue.Sig.OwnerEmpty";
        public const string SigOwnerMismatch = "CertIssue.Sig.OwnerMismatch";
        public const string SigOwnerNoProof = "CertIssue.Sig.OwnerNoProof";
        /// <summary>{0} = the written files.</summary>
        public const string SigResultWritten = "CertIssue.Sig.ResultWritten";
        /// <summary>{0} = the earlier files renamed.</summary>
        public const string SigResultBackups = "CertIssue.Sig.ResultBackups";
        public const string SigPfxKeepsPassword = "CertIssue.Sig.PfxKeepsPassword";

        // Labels, commands and column titles of the views (item E)
        public const string CommandNext = "CertIssue.Command.Next";
        public const string CommandBack = "CertIssue.Command.Back";
        public const string CommandShowResults = "CertIssue.Command.ShowResults";
        public const string CommandAddObjects = "CertIssue.Command.AddObjects";
        public const string CommandAddAddresses = "CertIssue.Command.AddAddresses";
        public const string CommandRemovePerson = "CertIssue.Command.RemovePerson";
        public const string CommandClearPeople = "CertIssue.Command.ClearPeople";
        public const string CommandDismissProblem = "CertIssue.Command.DismissProblem";
        public const string CommandChooseMatch = "CertIssue.Command.ChooseMatch";
        public const string CommandBrowseRoot = "CertIssue.Command.BrowseRoot";
        public const string CommandCopyScript = "CertIssue.Command.CopyScript";
        public const string CommandRun = "CertIssue.Command.Run";
        public const string CommandStop = "CertIssue.Command.Stop";
        public const string CommandRunInBackground = "CertIssue.Command.RunInBackground";
        public const string CommandShowPassword = "CertIssue.Command.ShowPassword";
        public const string CommandHidePassword = "CertIssue.Command.HidePassword";
        public const string CommandCopyPassword = "CertIssue.Command.CopyPassword";
        public const string CommandClearPasswords = "CertIssue.Command.ClearPasswords";
        public const string CommandRetrieve = "CertIssue.Command.Retrieve";
        public const string CommandWriteAgain = "CertIssue.Command.WriteAgain";
        public const string CommandGiveUp = "CertIssue.Command.GiveUp";
        public const string CommandRevokeNew = "CertIssue.Command.RevokeNew";
        public const string CommandCheckInCa = "CertIssue.Command.CheckInCa";
        public const string CommandRevokePrevious = "CertIssue.Command.RevokePrevious";
        public const string CommandShowSms = "CertIssue.Command.ShowSms";
        public const string CommandHideSms = "CertIssue.Command.HideSms";
        public const string CommandShowFolder = "CertIssue.Command.ShowFolder";
        public const string CommandSaveReport = "CertIssue.Command.SaveReport";
        public const string CommandNewIssuance = "CertIssue.Command.NewIssuance";
        public const string CommandChoosePfx = "CertIssue.Command.ChoosePfx";
        public const string CommandReadPfx = "CertIssue.Command.ReadPfx";
        public const string CommandWriteSig = "CertIssue.Command.WriteSig";
        public const string CommandNextPfx = "CertIssue.Command.NextPfx";
        public const string LabelAddresses = "CertIssue.Label.Addresses";
        public const string LabelAuthority = "CertIssue.Label.Authority";
        public const string LabelTemplate = "CertIssue.Label.Template";
        public const string LabelAgent = "CertIssue.Label.Agent";
        public const string LabelRootFolder = "CertIssue.Label.RootFolder";
        public const string LabelEncryption = "CertIssue.Label.Encryption";
        public const string LabelWriteSig = "CertIssue.Label.WriteSig";
        public const string LabelForcePasswordChange = "CertIssue.Label.ForcePasswordChange";
        public const string LabelUseTypedPassword = "CertIssue.Label.UseTypedPassword";
        public const string LabelPassword = "CertIssue.Label.Password";
        public const string LabelRepeatPassword = "CertIssue.Label.RepeatPassword";
        public const string LabelSmsNumber = "CertIssue.Label.SmsNumber";
        public const string LabelSmsHint = "CertIssue.Label.SmsHint";
        public const string LabelRestrictions = "CertIssue.Label.Restrictions";
        public const string LabelConfirmOwner = "CertIssue.Label.ConfirmOwner";
        public const string LabelRevokePrevious = "CertIssue.Label.RevokePrevious";
        public const string LabelPfxFile = "CertIssue.Label.PfxFile";
        public const string LabelPfxPassword = "CertIssue.Label.PfxPassword";
        public const string LabelNewPassword = "CertIssue.Label.NewPassword";
        public const string LabelPasswordChoice = "CertIssue.Label.PasswordChoice";
        public const string LabelWritePfx = "CertIssue.Label.WritePfx";
        public const string LabelHeldPasswords = "CertIssue.Label.HeldPasswords";
        public const string LabelSubject = "CertIssue.Label.Subject";
        public const string LabelValidity = "CertIssue.Label.Validity";
        public const string LabelSerial = "CertIssue.Label.Serial";
        public const string LabelIssuer = "CertIssue.Label.Issuer";
        public const string LabelAccount = "CertIssue.Label.Account";
        public const string LabelOwner = "CertIssue.Label.Owner";
        public const string ColumnPerson = "CertIssue.Column.Person";
        public const string ColumnNotes = "CertIssue.Column.Notes";
        public const string ColumnFolder = "CertIssue.Column.Folder";
        public const string ColumnPassword = "CertIssue.Column.Password";

        /// <summary>
        /// The argument of <c>Issue.KeyFileTypedPasswordRefused</c> besides the password problems: a run with several people (a value of
        /// the planner, not a resource key – hence no constant of this class).
        /// </summary>
        public static string SeveralPeople => "SeveralPeople";

        /// <summary>The arguments of <c>Issue.KeyFileAgentNotUsable</c> (3.14.1).</summary>
        public static IReadOnlyList<string> AgentProblems { get; } = ["NotYetValid", "Expired", "Untrusted", "Revoked", "NeedsElevation"];

        /// <summary><c>CertIssue.Step.&lt;IssueStep&gt;</c>: the title of a wizard step.</summary>
        public static string StepKey(IssueStep step) => "CertIssue.Step." + step;

        /// <summary>The template warnings the picker shows (every flag of <see cref="SigningTemplateWarnings"/> but <c>None</c>).</summary>
        public static IReadOnlyList<SigningTemplateWarnings> TemplateWarnings { get; } =
            [.. Enum.GetValues<SigningTemplateWarnings>().Where(w => w != SigningTemplateWarnings.None)];

        /// <summary><c>CertIssue.TemplateWarning.&lt;SigningTemplateWarnings&gt;</c>: a warning of a template in the picker.</summary>
        public static string TemplateWarningKey(SigningTemplateWarnings warning) => "CertIssue.TemplateWarning." + warning;

        /// <summary><c>CertIssue.Agent.Store.&lt;EnrollmentAgentLocation&gt;</c>.</summary>
        public static string AgentStoreKey(EnrollmentAgentLocation location) => "CertIssue.Agent.Store." + location;

        /// <summary><c>CertIssue.Agent.Validity.&lt;EnrollmentAgentValidity&gt;</c>.</summary>
        public static string AgentValidityKey(EnrollmentAgentValidity validity) => "CertIssue.Agent.Validity." + validity;

        /// <summary><c>CertIssue.Agent.Chain.&lt;EnrollmentAgentChain&gt;</c>.</summary>
        public static string AgentChainKey(EnrollmentAgentChain chain) => "CertIssue.Agent.Chain." + chain;

        /// <summary><c>CertIssue.TypedPassword.&lt;KeyFilePasswordProblem&gt;</c>: the line under a typed password's boxes.</summary>
        public static string TypedPasswordKey(KeyFilePasswordProblem problem) => "CertIssue.TypedPassword." + problem;

        /// <summary><c>CertIssue.PfxStatus.&lt;PfxReadStatus&gt;</c>: why a <c>.pfx</c> was not used (<c>Ok</c>: read without a usable key or certificate).</summary>
        public static string PfxStatusKey(PfxReadStatus status) => "CertIssue.PfxStatus." + status;

        /// <summary><c>CertIssue.Sig.Password.&lt;SigPasswordChoice&gt;</c>.</summary>
        public static string SigPasswordChoiceKey(SigPasswordChoice choice) => "CertIssue.Sig.Password." + choice;

        /// <summary><c>CertIssue.Status.&lt;IssuanceStatus&gt;</c>: the state of a result row.</summary>
        public static string StatusKey(IssuanceStatus status) => "CertIssue.Status." + status;

        /// <summary><c>CertIssue.Failure.&lt;IssuanceFailure&gt;</c>: why an issuance failed on the program's side.</summary>
        public static string FailureKey(IssuanceFailure failure) => "CertIssue.Failure." + failure;

        /// <summary><c>CertIssue.Blocker.&lt;SigningTemplateBlocker&gt;</c>: why a template cannot be used.</summary>
        public static string BlockerKey(SigningTemplateBlocker blocker) => "CertIssue.Blocker." + blocker;

        /// <summary><c>CertIssue.PathProblem.&lt;KeyFilePathProblem&gt;</c>: why a folder or file name cannot be used.</summary>
        public static string PathProblemKey(KeyFilePathProblem problem) => "CertIssue.PathProblem." + problem;

        /// <summary><c>CertIssue.PasswordProblem.&lt;KeyFilePasswordProblem or SeveralPeople&gt;</c>: why a typed password is refused.</summary>
        public static string PasswordProblemKey(string problem) => "CertIssue.PasswordProblem." + problem;

        /// <summary><c>CertIssue.AgentProblem.&lt;…&gt;</c> (<see cref="AgentProblems"/>): why the agent certificate cannot sign.</summary>
        public static string AgentProblemKey(string problem) => "CertIssue.AgentProblem." + problem;

        /// <summary><c>CertIssue.KeyFileError.&lt;KeyFileErrorKind&gt;</c>: why a key file or folder could not be read or written.</summary>
        public static string KeyFileErrorKey(KeyFileErrorKind kind) => "CertIssue.KeyFileError." + kind;

        /// <summary>The password problems a typed password can have (every <see cref="KeyFilePasswordProblem"/> but <c>None</c>, and <see cref="SeveralPeople"/>).</summary>
        public static IEnumerable<string> PasswordProblems() =>
            [.. Enum.GetValues<KeyFilePasswordProblem>().Where(p => p != KeyFilePasswordProblem.None).Select(p => p.ToString()), SeveralPeople];

        /// <summary>Every key of the dynamic families (the localization tests check both languages).</summary>
        public static IEnumerable<string> AllKeys() =>
        [
            .. Enum.GetValues<IssuanceStatus>().Select(StatusKey),
            .. Enum.GetValues<IssuanceFailure>().Select(FailureKey),
            .. Enum.GetValues<SigningTemplateBlocker>().Select(BlockerKey),
            .. Enum.GetValues<KeyFilePathProblem>().Where(p => p != KeyFilePathProblem.None).Select(PathProblemKey),
            .. PasswordProblems().Select(PasswordProblemKey),
            .. AgentProblems.Select(AgentProblemKey),
            .. Enum.GetValues<KeyFileErrorKind>().Select(KeyFileErrorKey),
            .. Enum.GetValues<IssueStep>().Select(StepKey),
            .. TemplateWarnings.Select(TemplateWarningKey),
            .. Enum.GetValues<EnrollmentAgentLocation>().Select(AgentStoreKey),
            .. Enum.GetValues<EnrollmentAgentValidity>().Select(AgentValidityKey),
            .. Enum.GetValues<EnrollmentAgentChain>().Select(AgentChainKey),
            .. Enum.GetValues<KeyFilePasswordProblem>().Where(p => p != KeyFilePasswordProblem.None).Select(TypedPasswordKey),
            .. Enum.GetValues<PfxReadStatus>().Select(PfxStatusKey),
            .. Enum.GetValues<SigPasswordChoice>().Select(SigPasswordChoiceKey),
        ];
    }
}
