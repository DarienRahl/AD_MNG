using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Requests;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// What the last request sent from <i>Wystaw certyfikat…</i> ended with (docs/dev/p2b-certificate-issuance.md 6): the state and
/// the reason, the request ID and serial, the file, and what can still be done – <i>Zapisz certyfikat…</i>, <i>Zapisz plik .pfx
/// ponownie…</i> (only the sealed bytes are kept, in memory) and <i>Otwórz w bazie urzędu</i>. The page builds the texts (also
/// after a language switch). <see cref="ToString"/> prints the status kind only.
/// </summary>
public sealed partial class RequestResultViewModel : ObservableObject
{
    internal RequestResultViewModel(ChangeResult change, CaTarget ca, CertificateRequestKind kind, DateTimeOffset sentAt, string? suggestedName, string? pfxPath)
    {
        // The typed .pfx password is not kept with the result: nothing after the send needs it (the sealed bytes are written as
        // they are).
        Change = change.Change.Password is null ? change : change with { Change = change.Change with { Password = null } };
        Ca = ca;
        RequestKind = kind;
        SentAt = sentAt;
        SuggestedName = suggestedName;
        PfxPath = pfxPath;
        Server = change.CertificateAuthority?.ServerCertificate;
    }

    internal ChangeResult Change { get; }

    internal CaTarget Ca { get; }

    internal CertificateRequestKind RequestKind { get; }

    internal DateTimeOffset SentAt { get; }

    /// <summary>The name offered for the certificate file (the common name).</summary>
    internal string? SuggestedName { get; }

    /// <summary>The chosen <c>.pfx</c> path (the name offered again after a failed write).</summary>
    internal string? PfxPath { get; }

    /// <summary>The server certificate's outcome, replaced by <i>Zapisz plik .pfx ponownie…</i>.</summary>
    internal ServerCertificateOutcome? Server { get; set; }

    /// <summary>The undo of the preview revoked the certificate.</summary>
    internal bool Revoked { get; set; }

    /// <summary>The undo of the preview denied the pending request.</summary>
    internal bool RequestDenied { get; set; }

    /// <summary>The window's session changed since the request was sent: the CA may belong to another forest.</summary>
    internal bool FromAnotherSession { get; set; }

    /// <summary>The certificate's DER when the CA returned it.</summary>
    internal byte[]? CertificateDer => Server?.CertificateDer ?? Change.CertificateAuthority?.CertificateDer;

    internal int? RequestId => Change.CertificateAuthority?.RequestId;

    /// <summary>"Certyfikat wystawiony", "Żądanie czeka na zatwierdzenie"…</summary>
    [ObservableProperty]
    public partial string StatusText { get; internal set; } = string.Empty;

    /// <summary>Why it failed, or what to do next; empty when nothing is to be said.</summary>
    [ObservableProperty]
    public partial string Message { get; internal set; } = string.Empty;

    /// <summary>"Odpowiedź urzędu: …" (the CA's own disposition message), else empty.</summary>
    [ObservableProperty]
    public partial string CaMessage { get; internal set; } = string.Empty;

    [ObservableProperty]
    public partial string RequestIdText { get; internal set; } = string.Empty;

    [ObservableProperty]
    public partial string SerialText { get; internal set; } = string.Empty;

    /// <summary>The <c>.pfx</c> written (its file name), else empty.</summary>
    [ObservableProperty]
    public partial string FileText { get; internal set; } = string.Empty;

    /// <summary>The request did not end as asked (failed, denied, not written).</summary>
    [ObservableProperty]
    public partial bool IsFailure { get; internal set; }

    [ObservableProperty]
    public partial bool CanSaveCertificate { get; internal set; }

    [ObservableProperty]
    public partial bool CanSavePfxAgain { get; internal set; }

    [ObservableProperty]
    public partial bool CanOpenInCa { get; internal set; }

    [ObservableProperty]
    public partial bool CanShowFolder { get; internal set; }

    /// <summary>The kind and state only (never a name, path or serial).</summary>
    public override string ToString() => $"{nameof(RequestResultViewModel)}({RequestKind}, {Server?.Status.ToString() ?? Change.CertificateAuthority?.Disposition?.ToString() ?? "no answer"})";
}
