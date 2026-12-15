using System.Globalization;
using System.Security.Cryptography.X509Certificates;

namespace AdMng.Core.Pki.Issuance;

/// <summary>Where an enrollment-agent certificate is (docs/dev/p-certificate-services.md 3.3, <i>The agent certificate</i>).</summary>
public enum EnrollmentAgentLocation
{
    /// <summary><c>CurrentUser\My</c> (smart-card certificates appear here; Windows asks for the PIN when the key is used).</summary>
    CurrentUser,

    /// <summary><c>LocalMachine\My</c> (the key may need an elevated program – the row says so).</summary>
    LocalMachine,
}

/// <summary>The chain of an agent certificate built like P1 (the roots from the snapshot, no downloads).</summary>
public enum EnrollmentAgentChain
{
    /// <summary>Chains to a CA in AD.</summary>
    Trusted,

    /// <summary>Does not chain to a CA in AD.</summary>
    Untrusted,

    /// <summary>Not built (no snapshot yet).</summary>
    NotChecked,
}

/// <summary>Which agent certificate signs the requests: its thumbprint and store. <see cref="ToString"/> prints the store only.</summary>
/// <param name="Thumbprint">The SHA-1 thumbprint, upper-case hex (the <c>EnrollmentAgentThumbprint</c> setting).</param>
/// <param name="Location">The store.</param>
public sealed record EnrollmentAgentRef(string Thumbprint, EnrollmentAgentLocation Location)
{
    /// <summary>The store only (never the thumbprint).</summary>
    public override string ToString() => $"{nameof(EnrollmentAgentRef)}({Location})";
}

/// <summary>
/// A certificate of the operator's stores that may sign EOBO requests (3.3): EKU <i>Certificate Request Agent</i>, a private
/// key, valid now, with its chain and revocation state. <see cref="ToString"/> prints flags only.
/// </summary>
/// <param name="Agent">The reference (thumbprint and store).</param>
/// <param name="Certificate">The certificate's fields.</param>
public sealed record EnrollmentAgentCandidate(EnrollmentAgentRef Agent, CertificateSummary Certificate)
{
    /// <summary>The subject's <c>E=</c> value, null without one.</summary>
    public string? SubjectEmail { get; init; }

    /// <summary>The key is on a smart card or another hardware provider (Windows asks for a PIN).</summary>
    public bool IsHardwareKey { get; init; }

    /// <summary>A <c>LocalMachine</c> key the program cannot open without elevation.</summary>
    public bool NeedsElevation { get; init; }

    /// <summary>The chain to a CA in AD.</summary>
    public EnrollmentAgentChain Chain { get; init; } = EnrollmentAgentChain.NotChecked;

    /// <summary>The revocation state from the CRL index (3.6), null when not checked.</summary>
    public RevocationStatus? Revocation { get; init; }

    /// <summary>Flags only (never a subject, e-mail or thumbprint).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(EnrollmentAgentCandidate)}({Agent.Location}, chain {Chain}, hardware {IsHardwareKey}, elevation {NeedsElevation})");
}

/// <summary>
/// The operator's enrollment-agent certificates (3.3; implementation <c>EnrollmentAgentStore</c> in <c>AdMng.Pki</c> over
/// <c>X509Store</c>, read only – nothing is ever added to or removed from a store). Tests use <c>FakeEnrollmentAgentStore</c>.
/// </summary>
public interface IEnrollmentAgentStore
{
    /// <summary>
    /// The candidates of <c>CurrentUser\My</c> and <c>LocalMachine\My</c> that are valid at <paramref name="now"/>, carry the
    /// <i>Certificate Request Agent</i> EKU and a private key, with the chain built against <paramref name="trust"/> (no
    /// downloads) and the revocation state from <paramref name="revocation"/> when given.
    /// </summary>
    Task<IReadOnlyList<EnrollmentAgentCandidate>> ListAsync(PkiTrustMaterial trust, CrlRevocationIndex? revocation, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>The certificate with its private key (the signing of the CMS), or null when it is gone. The caller disposes it.</summary>
    X509Certificate2? Open(EnrollmentAgentRef agent);
}

/// <summary>The automatic choice of the agent certificate (3.3: the scripts' rule). Pure.</summary>
public static class EnrollmentAgentSelection
{
    /// <summary>
    /// The one candidate whose subject <c>E=</c> or SAN e-mail equals the window account's <c>mail</c> (else its UPN); the
    /// remembered thumbprint first when it is still a candidate; null when none or several match (the picker).
    /// </summary>
    public static EnrollmentAgentCandidate? Choose(IReadOnlyList<EnrollmentAgentCandidate> candidates, string? rememberedThumbprint, string? operatorMail, string? operatorUpn) =>
        throw new NotImplementedException("P2a A: EnrollmentAgentSelection.Choose (3.3).");
}
