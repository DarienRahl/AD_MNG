using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The steps of <i>Wystaw dla wielu osób…</i> (docs/dev/p-certificate-services.md 3.4).</summary>
public enum IssueStep
{
    /// <summary><i>Osoby</i>.</summary>
    People,

    /// <summary><i>Urząd i szablon</i>.</summary>
    Template,

    /// <summary><i>Agent</i>.</summary>
    Agent,

    /// <summary><i>Pliki i hasła</i>.</summary>
    Files,

    /// <summary><i>Podgląd</i> (and the run).</summary>
    Preview,

    /// <summary><i>Wyniki</i>.</summary>
    Results,
}

/// <summary>One step of the wizard's step indicator.</summary>
public sealed partial class IssueStepViewModel : ObservableObject
{
    internal IssueStepViewModel(IssueStep step) => Step = step;

    public IssueStep Step { get; }

    /// <summary>1 to 6.</summary>
    public int Number => (int)Step + 1;

    /// <summary>"Osoby", "Urząd i szablon"…</summary>
    [ObservableProperty]
    public partial string Title { get; set; } = string.Empty;

    /// <summary>The step shown now.</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>The step lies before the current one.</summary>
    [ObservableProperty]
    public partial bool IsDone { get; set; }
}

/// <summary>A certification authority that publishes the chosen template, with the health of its certificate and CRLs (P1).</summary>
public sealed class IssueCaViewModel
{
    internal IssueCaViewModel(CaTarget target, PkiHealthStatus health, string healthText)
    {
        Target = target;
        Health = health;
        HealthText = healthText;
    }

    internal CaTarget Target { get; }

    /// <summary>The CA's common name.</summary>
    public string Name => Target.CaName;

    /// <summary>The server it runs on.</summary>
    public string Server => Target.HostName;

    /// <summary>The worst state of the CA's certificate and CRLs (the status glyph).</summary>
    public PkiHealthStatus Health { get; }

    /// <summary>"OK", "Wygasa", "Wygasło"…</summary>
    public string HealthText { get; }

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(IssueCaViewModel);
}

/// <summary>
/// One template of the step <i>Urząd i szablon</i>: its name, why it cannot be chosen (<see cref="BlockerText"/>) and what to
/// know when it can (<see cref="WarningText"/>).
/// </summary>
public sealed class IssueTemplateViewModel
{
    internal IssueTemplateViewModel(CertificateTemplate template, SigningTemplateFitResult fit, string details, string blockers, string warnings)
    {
        Template = template;
        Fit = fit;
        DetailText = details;
        BlockerText = blockers;
        WarningText = warnings;
    }

    internal CertificateTemplate Template { get; }

    internal SigningTemplateFitResult Fit { get; }

    /// <summary>The template's <c>cn</c>.</summary>
    public string Cn => Template.Cn;

    /// <summary>The display name, else the <c>cn</c>.</summary>
    public string Name => string.IsNullOrWhiteSpace(Template.DisplayName) ? Template.Cn : Template.DisplayName;

    public bool IsSelectable => Fit.IsSelectable;

    /// <summary>What it asks for: "Ważność: 2 lata; klucz: 3072 bitów".</summary>
    public string DetailText { get; }

    /// <summary>Why it cannot be chosen; empty when it can.</summary>
    public string BlockerText { get; }

    /// <summary>What to know about it; empty when nothing.</summary>
    public string WarningText { get; }

    public bool HasWarnings => WarningText.Length > 0;

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(IssueTemplateViewModel);
}

/// <summary>One enrollment-agent certificate of the step <i>Agent</i>.</summary>
public sealed class IssueAgentViewModel
{
    internal IssueAgentViewModel(EnrollmentAgentCandidate candidate) => Candidate = candidate;

    internal EnrollmentAgentCandidate Candidate { get; }

    internal EnrollmentAgentRef Agent => Candidate.Agent;

    public required string Subject { get; init; }

    public required string Issuer { get; init; }

    /// <summary>The first and the last day.</summary>
    public required string PeriodText { get; init; }

    /// <summary>"ważny", "wygasł", "jeszcze nieważny".</summary>
    public required string ValidityText { get; init; }

    /// <summary>The chain to a CA in AD.</summary>
    public required string ChainText { get; init; }

    /// <summary>What the CRL lists of AD say.</summary>
    public required string RevocationText { get; init; }

    /// <summary>"Osobisty magazyn użytkownika" / "Magazyn komputera" with the card and elevation notes.</summary>
    public required string StoreText { get; init; }

    /// <summary>Only a usable certificate can be chosen (valid, chaining to AD, not revoked, no elevation needed).</summary>
    public bool IsUsable => EnrollmentAgentSelection.IsUsable(Candidate);

    /// <summary>The key is on a smart card or another hardware provider (Windows asks for a PIN).</summary>
    public bool IsHardwareKey => Candidate.IsHardwareKey;

    public bool NeedsElevation => Candidate.NeedsElevation;

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(IssueAgentViewModel);
}

/// <summary>Where the files of one person go (step <i>Pliki i hasła</i>).</summary>
public sealed class IssueLayoutViewModel
{
    internal IssueLayoutViewModel(string person, string paths)
    {
        Person = person;
        Paths = paths;
    }

    public string Person { get; }

    /// <summary>The full paths of the files, one per line.</summary>
    public string Paths { get; }

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(IssueLayoutViewModel);
}
