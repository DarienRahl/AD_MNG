using AdMng.Core.Pki.Requests;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// <i>Wystaw certyfikat…</i> of the <i>Certyfikaty</i> window (docs/dev/p2b-certificate-issuance.md): a certificate from a
    /// request file or with a new key for a server – the form, the template and its requirements, the preview cells, the result
    /// panel, the save of an issued certificate (also used by the CA database page) and the program's own failures. The
    /// refusals and blockers of a plan are <c>Issue.&lt;code&gt;</c> of <see cref="RequestIssueCodes"/>; the dynamic families
    /// are listed by <see cref="AllKeys"/>.
    /// </summary>
    public static class CertificatesRequest
    {
        public const string KindFile = "CertReq.Kind.File";

        public const string KindServer = "CertReq.Kind.Server";

        public const string KindFileHint = "CertReq.Kind.FileHint";

        public const string KindServerHint = "CertReq.Kind.ServerHint";

        /// <summary>The host cannot read request files or make server keys.</summary>
        public const string NotAvailable = "CertReq.NotAvailable";

        public const string RequestFile = "CertReq.RequestFile";

        public const string OpenTitle = "CertReq.OpenTitle";

        public const string RequestFilter = "CertReq.Filter.Request";

        public const string AllFilesFilter = "CertReq.Filter.All";

        /// <summary>{0} = why the file could not be read.</summary>
        public const string ReadFailed = "CertReq.ReadFailed";

        public const string CommandRead = "CertReq.Command.Read";

        public const string LabelSubject = "CertReq.Label.Subject";

        public const string LabelNames = "CertReq.Label.Names";

        public const string LabelKey = "CertReq.Label.Key";

        public const string LabelSignature = "CertReq.Label.Signature";

        public const string LabelNamedTemplate = "CertReq.Label.NamedTemplate";

        public const string LabelPurposes = "CertReq.Label.Purposes";

        public const string LabelExtensions = "CertReq.Label.Extensions";

        public const string LabelChallenge = "CertReq.Label.Challenge";

        public const string KeyUnsupported = "CertReq.Request.KeyUnsupported";

        public const string SignatureValid = "CertReq.Request.SignatureValid";

        public const string SignatureInvalid = "CertReq.Request.SignatureInvalid";

        public const string ChallengePresent = "CertReq.Request.ChallengePresent";

        /// <summary>The request has no subject, or no alternative name.</summary>
        public const string None = "CertReq.Request.None";

        public const string LabelAuthority = "CertReq.Label.Authority";

        public const string LabelTemplate = "CertReq.Label.Template";

        public const string TemplateOpenRequestFirst = "CertReq.Template.OpenRequestFirst";

        public const string TemplateNonePublished = "CertReq.Template.NonePublished";

        public const string TemplateNoneFits = "CertReq.Template.NoneFits";

        /// <summary>The request is refused whatever the template is, so none is selectable.</summary>
        public const string TemplateRequestRefused = "CertReq.Template.RequestRefused";

        /// <summary>{0} = the reasons, joined.</summary>
        public const string TemplateBlocked = "CertReq.Template.Blocked";

        /// <summary>{0} = the validity period, {1} = the key.</summary>
        public const string TemplateDetails = "CertReq.Template.Details";

        /// <summary>{0} = the key algorithm, {1} = the minimum size in bits.</summary>
        public const string KeyAtLeast = "CertReq.Template.KeyAtLeast";

        /// <summary>{0} = how many of {1} templates take the request.</summary>
        public const string TemplatesSummary = "CertReq.Template.Summary";

        public const string RequirementNamesFromRequest = "CertReq.Requirement.NamesFromRequest";

        public const string RequirementNamesFromDirectory = "CertReq.Requirement.NamesFromDirectory";

        public const string RequirementCaSets = "CertReq.Requirement.CaSets";

        /// <summary>{0} = the purposes.</summary>
        public const string RequirementPurposes = "CertReq.Requirement.Purposes";

        /// <summary>{0} = the key algorithm, {1} = the minimum size in bits.</summary>
        public const string RequirementKey = "CertReq.Requirement.Key";

        public const string RequirementExportAllowed = "CertReq.Requirement.ExportAllowed";

        public const string RequirementExportForbidden = "CertReq.Requirement.ExportForbidden";

        public const string RequirementApproval = "CertReq.Requirement.Approval";

        public const string RequirementNoApproval = "CertReq.Requirement.NoApproval";

        /// <summary>{0} = the number of authorized signatures.</summary>
        public const string RequirementSignatures = "CertReq.Requirement.Signatures";

        /// <summary>{0} = the validity period.</summary>
        public const string RequirementValidity = "CertReq.Requirement.Validity";

        public const string Names = "CertReq.Server.Names";

        public const string NameInputHint = "CertReq.Server.NameInputHint";

        /// <summary>{0} = the name as it will be sent (punycode).</summary>
        public const string SentAs = "CertReq.Server.SentAs";

        /// <summary>{0} = the common name used when the field is empty.</summary>
        public const string CommonNameDefault = "CertReq.Server.CommonNameDefault";

        public const string PfxFile = "CertReq.Server.PfxFile";

        public const string PfxTitle = "CertReq.Server.PfxTitle";

        public const string PfxFilter = "CertReq.Server.PfxFilter";

        public const string Preview = "CertReq.Command.Preview";

        public const string PlanTitleFile = "CertReq.PlanTitle.File";

        public const string PlanTitleServer = "CertReq.PlanTitle.Server";

        public const string Planning = "CertReq.Planning";

        /// <summary>{0} = the wildcard name to type, {1} = the domain.</summary>
        public const string ConfirmWildcard = "CertReq.ConfirmWildcard";

        public const string DisabledTemplate = "CertReq.Disabled.Template";

        public const string DisabledRequest = "CertReq.Disabled.Request";

        public const string DisabledRefused = "CertReq.Disabled.Refused";

        public const string DisabledNames = "CertReq.Disabled.Names";

        public const string DisabledSubject = "CertReq.Disabled.Subject";

        public const string DisabledPfx = "CertReq.Disabled.Pfx";

        public const string DisabledUnwritten = "CertReq.Disabled.Unwritten";

        /// <summary>{0} = the RSA key size.</summary>
        public const string PreviewNewKey = "CertReq.Preview.NewKey";

        /// <summary>{0} = the key of the request.</summary>
        public const string PreviewKeyFromRequest = "CertReq.Preview.KeyFromRequest";

        /// <summary>{0} = the file name of the .pfx.</summary>
        public const string PreviewPfx = "CertReq.Preview.Pfx";

        public const string PreviewPassword = "CertReq.Preview.Password";

        public const string PreviewNewCertificate = "CertReq.Preview.NewCertificate";

        public const string StatusIssued = "CertReq.Status.Issued";

        public const string StatusIssuedPfx = "CertReq.Status.IssuedPfx";

        public const string StatusNotReturned = "CertReq.Status.NotReturned";

        public const string StatusPending = "CertReq.Status.Pending";

        public const string StatusPfxNotWritten = "CertReq.Status.PfxNotWritten";

        /// <summary>Server kind: the CA issued, but the certificate did not come back or is not of the key.</summary>
        public const string StatusIssuedNoPfx = "CertReq.Status.IssuedNoPfx";

        public const string StatusDenied = "CertReq.Status.Denied";

        public const string StatusFailed = "CertReq.Status.Failed";

        public const string StatusMayHaveIssued = "CertReq.Status.MayHaveIssued";

        public const string StatusRevoked = "CertReq.Status.Revoked";

        public const string StatusRequestDenied = "CertReq.Status.RequestDenied";

        public const string HintPending = "CertReq.Hint.Pending";

        public const string HintNotReturned = "CertReq.Hint.NotReturned";

        /// <summary>{0} = the request ID.</summary>
        public const string ResultRequestId = "CertReq.Result.RequestId";

        /// <summary>{0} = the serial number.</summary>
        public const string ResultSerial = "CertReq.Result.Serial";

        /// <summary>{0} = the file name.</summary>
        public const string ResultFile = "CertReq.Result.File";

        /// <summary>{0} = the file name, {1} = how many earlier files were renamed to .bak.</summary>
        public const string ResultFileRenamed = "CertReq.Result.FileRenamed";

        /// <summary>{0} = the CA's disposition message.</summary>
        public const string ResultCaAnswer = "CertReq.Result.CaAnswer";

        public const string CommandSaveCertificate = "CertReq.Command.SaveCertificate";

        public const string CommandSavePfxAgain = "CertReq.Command.SavePfxAgain";

        public const string CommandOpenInCa = "CertReq.Command.OpenInCa";

        public const string CommandShowFolder = "CertReq.Command.ShowFolder";

        public const string CommandNew = "CertReq.Command.New";

        public const string DiscardTitle = "CertReq.Discard.Title";

        public const string DiscardMessage = "CertReq.Discard.Message";

        public const string Writing = "CertReq.Writing";

        public const string Rewritten = "CertReq.Rewritten";

        /// <summary>The lasting state of the page while a .pfx is unwritten.</summary>
        public const string UnwrittenLasting = "CertReq.UnwrittenLasting";

        /// <summary><i>Zapisz certyfikat…</i>: the title of the save dialog and of the action.</summary>
        public const string SaveTitle = "CertReq.Save.Title";

        public const string SavePemFilter = "CertReq.Save.PemFilter";

        public const string SaveP7bFilter = "CertReq.Save.P7bFilter";

        public const string SaveCerFilter = "CertReq.Save.CerFilter";

        /// <summary>{0} = the file name.</summary>
        public const string SaveDone = "CertReq.Save.Done";

        /// <summary>{0} = the file name: AD does not hold the whole chain.</summary>
        public const string SaveDoneChainIncomplete = "CertReq.Save.DoneChainIncomplete";

        public const string FailureServerPending = "CertReq.Failure.ServerPending";

        public const string FailurePfxNotWritten = "CertReq.Failure.PfxNotWritten";

        /// <summary>{0} = why.</summary>
        public const string FailurePfxNotWrittenBecause = "CertReq.Failure.PfxNotWrittenBecause";

        /// <summary>{0} = why.</summary>
        public const string FailureFileNotWritableBecause = "CertReq.Failure.FileNotWritableBecause";

        /// <summary><c>CertReq.Failure.&lt;ServerCertificateFailure&gt;</c>.</summary>
        public static string FailureKey(ServerCertificateFailure failure) => "CertReq.Failure." + failure;

        /// <summary><c>CertReq.Blocker.&lt;RequestTemplateBlocker&gt;</c>: why a template cannot take the request.</summary>
        public static string BlockerKey(RequestTemplateBlocker blocker) => "CertReq.Blocker." + blocker;

        /// <summary><c>CertReq.Warning.&lt;RequestTemplateWarnings&gt;</c> of a single flag.</summary>
        public static string WarningKey(RequestTemplateWarnings warning) => "CertReq.Warning." + warning;

        /// <summary><c>CertReq.NameKind.&lt;RequestNameKind&gt;</c>: one name of a request ({0} = the name).</summary>
        public static string NameKindKey(RequestNameKind kind) => "CertReq.NameKind." + kind;

        /// <summary><c>CertReq.ServerName.&lt;ServerNameKind&gt;</c>.</summary>
        public static string ServerNameKindKey(ServerNameKind kind) => "CertReq.ServerName." + kind;

        /// <summary><c>CertReq.NameProblem.&lt;ServerNameProblem&gt;</c>.</summary>
        public static string NameProblemKey(ServerNameProblem problem) => "CertReq.NameProblem." + problem;

        /// <summary><c>CertReq.Field.&lt;ServerSubjectField&gt;</c>: the label of a subject field.</summary>
        public static string FieldKey(ServerSubjectField field) => "CertReq.Field." + field;

        /// <summary><c>CertReq.SubjectProblem.&lt;ServerSubjectProblemKind&gt;</c> ({0} = the field's label).</summary>
        public static string SubjectProblemKey(ServerSubjectProblemKind kind) => "CertReq.SubjectProblem." + kind;

        /// <summary>The warning flags a template fit can have (<c>None</c> excluded).</summary>
        public static IReadOnlyList<RequestTemplateWarnings> Warnings { get; } =
            [.. Enum.GetValues<RequestTemplateWarnings>().Where(w => w != RequestTemplateWarnings.None)];

        /// <summary>Every key of the dynamic families (the localization tests check both languages).</summary>
        public static IEnumerable<string> AllKeys() =>
        [
            .. Enum.GetValues<ServerCertificateFailure>().Select(FailureKey),
            .. Enum.GetValues<RequestTemplateBlocker>().Select(BlockerKey),
            .. Warnings.Select(WarningKey),
            .. Enum.GetValues<RequestNameKind>().Select(NameKindKey),
            .. Enum.GetValues<ServerNameKind>().Select(ServerNameKindKey),
            .. Enum.GetValues<ServerNameProblem>().Where(p => p != ServerNameProblem.None).Select(NameProblemKey),
            .. Enum.GetValues<ServerSubjectField>().Select(FieldKey),
            .. Enum.GetValues<ServerSubjectProblemKind>().Select(SubjectProblemKey),
        ];
    }
}
