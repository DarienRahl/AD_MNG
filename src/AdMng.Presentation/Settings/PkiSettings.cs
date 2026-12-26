using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Presentation.Settings;

/// <summary>
/// AD CS (P1, docs/dev/p-certificate-services.md decision 2 and 2.5): the tree visibility and the two expiry warning
/// thresholds; P2a (3.4, 3.12): the root folder of the key files, the last template and agent certificate used, the length of
/// generated key-file passwords and the default of the <c>.sig</c> flag. Settings only – never PKI data (rule 1): a folder the
/// operator chose, a template's <c>cn</c> and a thumbprint of the operator's own certificate.
/// </summary>
public sealed class PkiSettings
{
    /// <summary>Smallest threshold in days.</summary>
    public const int MinWarningDays = 1;

    /// <summary>Largest threshold in days.</summary>
    public const int MaxWarningDays = 3650;

    /// <summary>"Widok → Usługi kluczy publicznych w drzewie": the PKI node under the domain (default on).</summary>
    public bool ShowInTree { get; set; } = true;

    /// <summary><i>Próg ostrzeżenia o wygasaniu certyfikatów</i> for end-entity certificates (DC LDAPS, KRA, published): 30 days.</summary>
    public int CertificateExpiryWarningDays { get; set; } = 30;

    /// <summary>The threshold of CA certificates (renewing a CA has to be planned): 180 days.</summary>
    public int CaCertificateExpiryWarningDays { get; set; } = 180;

    /// <summary>
    /// The root folder of the key files (3.3; none until the first run asks): a path the operator chose – computer-specific, never
    /// exported.
    /// </summary>
    public string? KeyFileRoot { get; set; }

    /// <summary>The <c>cn</c> of the template the last run used (decision 4); none before the first run.</summary>
    public string? SigningTemplate { get; set; }

    /// <summary>
    /// The thumbprint of the agent certificate the operator chose last (3.3: the automatic choice tries it first) – operator- and
    /// computer-specific, never exported.
    /// </summary>
    public string? EnrollmentAgentThumbprint { get; set; }

    /// <summary>
    /// The length of generated key-file passwords (the <c>KeyFilePasswordLength</c> of docs/dev/p-certificate-services.md 3.4): 12
    /// (<see cref="KeyFilePassword.DefaultLength"/>), clamped to 12–64 (<see cref="KeyFilePassword.MinimumLength"/>–<see cref="KeyFilePassword.MaximumLength"/>;
    /// 3.2: 12 is the minimum). A number, never a password – named without the word, which no persisted setting may carry.
    /// </summary>
    public int KeyFilePassphraseLength { get; set; } = KeyFilePassword.DefaultLength;

    /// <summary>
    /// The default of the per-run switch <i>Wymuś zmianę hasła przy pierwszym użyciu</i> (the <c>SigForcePasswordChange</c> of 3.4: the
    /// <c>.sig</c> flag <c>00</c>; off: <c>01</c>) – named without the word "password", which no persisted setting may carry.
    /// </summary>
    public bool SigForceChangeAtFirstUse { get; set; }

    /// <summary>
    /// Repairs a hand-edited or older settings file: both thresholds clamped to 1–3650 days, the password length to 12–64, blank
    /// texts to none (the folder, the template and the thumbprint trimmed).
    /// </summary>
    public void Normalize()
    {
        CertificateExpiryWarningDays = Math.Clamp(CertificateExpiryWarningDays, MinWarningDays, MaxWarningDays);
        CaCertificateExpiryWarningDays = Math.Clamp(CaCertificateExpiryWarningDays, MinWarningDays, MaxWarningDays);
        KeyFilePassphraseLength = Math.Clamp(KeyFilePassphraseLength, KeyFilePassword.MinimumLength, KeyFilePassword.MaximumLength);
        KeyFileRoot = Trimmed(KeyFileRoot);
        SigningTemplate = Trimmed(SigningTemplate);
        EnrollmentAgentThumbprint = Trimmed(EnrollmentAgentThumbprint);
    }

    /// <summary>The thresholds as the Core health rules take them.</summary>
    public Core.Pki.PkiHealthThresholds Thresholds() => new(CertificateExpiryWarningDays, CaCertificateExpiryWarningDays);

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
