using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The CA of P4a (docs/dev/p-certificate-services.md 3.5): the CA errors (<c>CertCa.Error.&lt;CaErrorKind&gt;</c>, the
    /// <c>NotOfficer</c> text of 3.14.1), the operator's roles, whether the CA can be reached from the window, the revocation reasons,
    /// the views and dispositions of the database, the titles of the CA plans and the preview's texts of the six CA steps. Dynamic
    /// families: <see cref="AllKeys"/>.
    /// </summary>
    public static class CertificatesCa
    {
        /// <summary>{0} = the text of the error, {1} = the status code (<c>0x80094009</c>).</summary>
        public const string ErrorWithCode = "CertCa.ErrorWithCode";

        /// <summary>{0} = the Windows account the CA calls would use (<c>CaClientAvailability.AccountName</c>, never the window's).</summary>
        public const string NeedsWindowsAccountNamed = "CertCa.NeedsWindowsAccountNamed";

        /// <summary>{0} = the request ID.</summary>
        public const string PreviewRequest = "CertCa.Preview.Request";

        /// <summary>{0} = the serial number.</summary>
        public const string PreviewCertificate = "CertCa.Preview.Certificate";

        /// <summary>The CRL publication's row.</summary>
        public const string PreviewCrl = "CertCa.Preview.Crl";

        /// <summary>{0} = the revocation reason.</summary>
        public const string PreviewRevoked = "CertCa.Preview.Revoked";

        /// <summary>{0} = the revocation reason, {1} = when it takes effect (the operator's local time).</summary>
        public const string PreviewRevokedFrom = "CertCa.Preview.RevokedFrom";

        /// <summary>The base CRL.</summary>
        public const string PreviewCrlBase = "CertCa.Preview.CrlBase";

        /// <summary>The delta CRL.</summary>
        public const string PreviewCrlDelta = "CertCa.Preview.CrlDelta";

        /// <summary>The base and the delta CRL.</summary>
        public const string PreviewCrlBaseAndDelta = "CertCa.Preview.CrlBaseAndDelta";

        /// <summary>The view with every disposition.</summary>
        public const string PageAllRequests = "CertCa.Page.AllRequests";

        /// <summary>The first choice of the template filter.</summary>
        public const string AllTemplates = "CertCa.Page.AllTemplates";

        /// <summary>{0} = the requests read.</summary>
        public const string PageSummary = "CertCa.Page.Summary";

        /// <summary>{0} = the requests read so far (the read's stage).</summary>
        public const string PageStage = "CertCa.Page.Stage";

        /// <summary>{0} = the operator's roles (they allow no read of the database).</summary>
        public const string PageNoReadRole = "CertCa.Page.NoReadRole";

        /// <summary>A request named a row the view does not hold.</summary>
        public const string PageNotFound = "CertCa.Page.NotFound";

        /// <summary>
        /// The typed confirmation of an irreversible or large CA plan: {0} = the objects, {1} = the title, {2} = the number to
        /// type, {3} = the domain.
        /// </summary>
        public const string ConfirmExecute = "CertCa.ConfirmExecute";

        /// <summary>Why an action is disabled: no CA is chosen.</summary>
        public const string PageSelectAuthority = "CertCa.Page.SelectAuthority";

        /// <summary>Why an action is disabled: the roles are not read.</summary>
        public const string PageRolesNotRead = "CertCa.Page.RolesNotRead";

        /// <summary>Why an action is disabled: {0} = the role it needs.</summary>
        public const string PageNeedsRole = "CertCa.Page.NeedsRole";

        /// <summary>Why approve and deny are disabled: no pending request is selected.</summary>
        public const string PageSelectPending = "CertCa.Page.SelectPending";

        /// <summary>Why revoke is disabled: no issued or held certificate is selected.</summary>
        public const string PageSelectIssued = "CertCa.Page.SelectIssued";

        /// <summary>Why releasing a hold is disabled: no held certificate is selected.</summary>
        public const string PageSelectOnHold = "CertCa.Page.SelectOnHold";

        /// <summary>{0} = the certificates retrieved after the window's approval.</summary>
        public const string PageRetrieved = "CertCa.Page.Retrieved";

        /// <summary>{0} = the request ID, {1} = why its certificate was not retrieved.</summary>
        public const string PageRetrieveFailed = "CertCa.Page.RetrieveFailed";

        /// <summary>The CA returned no certificate for the row.</summary>
        public const string PageNoCertificate = "CertCa.Page.NoCertificate";

        /// <summary>An action or a read on the CA failed (the log's key).</summary>
        public const string PageActionFailed = "CertCa.Page.ActionFailed";

        /// <summary>The request ID filter is not a positive number.</summary>
        public const string FilterBadRequestId = "CertCa.Filter.BadRequestId";

        /// <summary>The expiry filter is not a number of days.</summary>
        public const string FilterBadDays = "CertCa.Filter.BadDays";

        /// <summary>The first date of the submission range is after the last.</summary>
        public const string FilterBadDates = "CertCa.Filter.BadDates";

        /// <summary>{0} = the number of certificates.</summary>
        public const string RevocationTitle = "CertCa.Revocation.Title";

        /// <summary>The chosen date or time of a revocation cannot be read.</summary>
        public const string RevocationBadTime = "CertCa.Revocation.BadTime";

        /// <summary>Column headers of the grid (the others are the inventory's).</summary>
        public const string ColumnRequestId = "CertCa.Column.RequestId";

        public const string ColumnDisposition = "CertCa.Column.Disposition";

        public const string ColumnSubmitted = "CertCa.Column.Submitted";

        public const string ColumnResolved = "CertCa.Column.Resolved";

        public const string ColumnRequester = "CertCa.Column.Requester";

        public const string ColumnCaller = "CertCa.Column.Caller";

        public const string ColumnStatusCode = "CertCa.Column.StatusCode";

        public const string ColumnMessage = "CertCa.Column.Message";

        public const string ColumnRevoked = "CertCa.Column.Revoked";

        public const string ColumnRevokedEffective = "CertCa.Column.RevokedEffective";

        public const string ColumnRevokedReason = "CertCa.Column.RevokedReason";

        public const string ColumnCommonName = "CertCa.Column.CommonName";

        /// <summary>Labels of the page's choices, filters, commands and revocation panel.</summary>
        public const string LabelAuthority = "CertCa.Label.Authority";

        public const string LabelView = "CertCa.Label.View";

        public const string LabelRequester = "CertCa.Label.Requester";

        /// <summary>The form of a requester (<c>DOMENA\nazwa</c>).</summary>
        public const string LabelRequesterHint = "CertCa.Label.RequesterHint";

        public const string LabelTemplate = "CertCa.Label.Template";

        public const string LabelExpiresInDays = "CertCa.Label.ExpiresInDays";

        public const string LabelSubmittedFrom = "CertCa.Label.SubmittedFrom";

        public const string LabelSubmittedTo = "CertCa.Label.SubmittedTo";

        public const string LabelRequestId = "CertCa.Label.RequestId";

        public const string LabelSerialNumber = "CertCa.Label.SerialNumber";

        /// <summary>The hint of the text filter over the loaded rows.</summary>
        public const string LabelFilterHint = "CertCa.Label.FilterHint";

        public const string CommandApply = "CertCa.Command.Apply";

        public const string CommandClear = "CertCa.Command.Clear";

        public const string CommandApprove = "CertCa.Command.Approve";

        public const string CommandDeny = "CertCa.Command.Deny";

        public const string CommandRevoke = "CertCa.Command.Revoke";

        public const string CommandUnrevoke = "CertCa.Command.Unrevoke";

        public const string CommandPublishCrl = "CertCa.Command.PublishCrl";

        public const string CommandPublishDeltaCrl = "CertCa.Command.PublishDeltaCrl";

        public const string CommandShowCertificate = "CertCa.Command.ShowCertificate";

        public const string CommandContinue = "CertCa.Command.Continue";

        public const string RevocationReason = "CertCa.Revocation.Reason";

        public const string RevocationNow = "CertCa.Revocation.Now";

        public const string RevocationLater = "CertCa.Revocation.Later";

        public const string RevocationDate = "CertCa.Revocation.Date";

        public const string RevocationTime = "CertCa.Revocation.Time";

        /// <summary>The five CA actions of the database page (<see cref="ActionTitleKey"/>).</summary>
        public static IReadOnlyList<ChangeAction> Actions { get; } =
        [
            ChangeAction.ApproveCertificateRequest, ChangeAction.DenyCertificateRequest, ChangeAction.RevokeCertificate,
            ChangeAction.UnrevokeCertificate, ChangeAction.PublishCrl,
        ];

        /// <summary>The single roles of <c>GetMyRoles</c> (<see cref="RoleKey"/>).</summary>
        public static IReadOnlyList<CaRoles> Roles { get; } =
            [CaRoles.Administrator, CaRoles.Officer, CaRoles.Auditor, CaRoles.Operator, CaRoles.Read, CaRoles.Enroll];

        /// <summary><c>CertCa.Error.&lt;CaErrorKind&gt;</c>.</summary>
        public static string ErrorKey(CaErrorKind kind) => "CertCa.Error." + kind;

        /// <summary><c>CertCa.Role.&lt;CaRoles&gt;</c> of a single role (<see cref="Roles"/>).</summary>
        public static string RoleKey(CaRoles role) => "CertCa.Role." + role;

        /// <summary><c>CertCa.ClientState.&lt;CaClientState&gt;</c>: whether the CA can be reached from this window.</summary>
        public static string ClientStateKey(CaClientState state) => "CertCa.ClientState." + state;

        /// <summary><c>CertCa.Reason.&lt;CaRevocationReason&gt;</c>.</summary>
        public static string ReasonKey(CaRevocationReason reason) => "CertCa.Reason." + reason;

        /// <summary><c>CertCa.View.&lt;CaView&gt;</c>: <i>Wystawione</i>, <i>Oczekujące</i>, <i>Nieudane</i>, <i>Odwołane</i>.</summary>
        public static string ViewKey(CaView view) => "CertCa.View." + view;

        /// <summary><c>CertCa.Disposition.&lt;CaRowDisposition&gt;</c>: the state of a database row.</summary>
        public static string DispositionKey(CaRowDisposition disposition) => "CertCa.Disposition." + disposition;

        /// <summary><c>CertCa.Title.&lt;ChangeAction&gt;</c>: the title of a CA plan (<see cref="Actions"/>).</summary>
        public static string ActionTitleKey(ChangeAction action) => "CertCa.Title." + action;

        /// <summary>Every key of the dynamic families (the localization tests check both languages).</summary>
        public static IEnumerable<string> AllKeys() =>
        [
            .. Enum.GetValues<CaErrorKind>().Select(ErrorKey),
            .. Roles.Select(RoleKey),
            .. Enum.GetValues<CaClientState>().Select(ClientStateKey),
            .. Enum.GetValues<CaRevocationReason>().Select(ReasonKey),
            .. Enum.GetValues<CaView>().Select(ViewKey),
            .. Enum.GetValues<CaRowDisposition>().Select(DispositionKey),
            .. Actions.Select(ActionTitleKey),
        ];
    }
}
