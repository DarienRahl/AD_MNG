using AdMng.Core.Pki;
using AdMng.Core.Pki.Requests;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One template of the chosen CA on <i>Wystaw certyfikat…</i> (docs/dev/p2b-certificate-issuance.md 4): its name, what it asks for
/// and, when it cannot take the request, why (<see cref="BlockerText"/>, every reason). A template that does not fit stays listed
/// and cannot be chosen (<see cref="IsSelectable"/>); none can while the request itself is refused (the page's notice says so).
/// <see cref="ToString"/> prints the type only.
/// </summary>
public sealed class RequestTemplateChoiceViewModel
{
    private readonly bool _requestRefused;

    internal RequestTemplateChoiceViewModel(RequestTemplateFitResult fit, string details, string blockers, bool requestRefused)
    {
        _requestRefused = requestRefused;
        Fit = fit;
        DetailText = details;
        BlockerText = blockers;
    }

    internal RequestTemplateFitResult Fit { get; }

    internal CertificateTemplate Template => Fit.Template;

    /// <summary>The template's <c>cn</c>.</summary>
    public string Cn => Template.Cn;

    /// <summary>The display name, else the <c>cn</c>.</summary>
    public string Name => string.IsNullOrWhiteSpace(Template.DisplayName) ? Template.Cn : Template.DisplayName;

    public bool IsSelectable => !_requestRefused && Fit.IsSelectable;

    /// <summary>"Ważność: 2 lata; klucz: RSA, co najmniej 2048 bitów".</summary>
    public string DetailText { get; }

    /// <summary>"Nie można użyć: …", empty for a template that can be chosen.</summary>
    public string BlockerText { get; }

    /// <summary>The type only (the name is directory data).</summary>
    public override string ToString() => nameof(RequestTemplateChoiceViewModel);
}
