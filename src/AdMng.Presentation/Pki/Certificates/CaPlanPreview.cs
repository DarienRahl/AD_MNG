using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The preview of a CA plan the window runs outside the wizard (docs/dev/p-certificate-services.md 3.5): what is irreversible or
/// large asks to type its number before it runs, like the wizard and the batch editor.
/// </summary>
internal static class CaPlanPreview
{
    /// <summary>
    /// The preview request of <paramref name="plan"/>: a revocation for a final reason (any but <i>certificateHold</i>), or more
    /// objects than the confirmation threshold of the settings, asks to type their number.
    /// </summary>
    public static ChangePlanPreviewRequest Request(CertificatesServices services, ChangePlan plan, string title)
    {
        var objects = plan.Objects.Where(o => !o.HasErrors && !o.IsNoOp).ToList();
        var final = objects.SelectMany(o => o.Changes)
            .Any(c => c.Action == ChangeAction.RevokeCertificate && c.CertificateAuthority?.Reason != CaRevocationReason.CertificateHold);
        if (objects.Count == 0 || (!final && objects.Count <= services.Settings.Current.ConfirmationThreshold)
            || services.Sessions.Current is not { } session)
        {
            return new ChangePlanPreviewRequest(plan, title);
        }

        var expected = objects.Count.ToString(CultureInfo.InvariantCulture);
        return new ChangePlanPreviewRequest(plan, title)
        {
            ConfirmationText = expected,
            ConfirmationMessage = services.Localizer.Format(L.CertificatesCa.ConfirmExecute, objects.Count, title, expected, ConfirmationText.Domain(session)),
        };
    }

    /// <summary>A revocation of the preview's run succeeded.</summary>
    public static bool Revoked(BatchResult? result) => result is not null
        && result.Objects.SelectMany(o => o.Changes).Any(c => c.Succeeded && c.Change.Action == ChangeAction.RevokeCertificate);
}
