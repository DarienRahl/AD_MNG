using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// Outcomes of issuances as the issuer hands them over (docs/dev/p-certificate-services.md 3.12): each with fresh secrets – the
/// display copy of a generated password, the sealing copy and the held key where the status has them – for the tests of the
/// issuance state.
/// </summary>
internal static class IssuanceSamples
{
    /// <summary>The sample signing template.</summary>
    public static EoboTemplateRef Template { get; } = new(KeyFileTemplates.Signing, "1.3.6.1.4.1.311.21.8.1.2", 100, 3);

    /// <summary>The issuance of <paramref name="person"/> on the sample CA, with an optional previous certificate.</summary>
    public static KeyFileIssuance Issuance(KeyFilePerson person, SupersededCertificate? previous = null) => new(
        person, KeyFileSamples.IssuingCa, Template, KeyFileSamples.AgentCandidate.Agent, KeyFileSamples.Root, KeyFileNames.Layout(person))
    {
        RunTime = new DateTimeOffset(2026, 10, 13, 14, 5, 9, TimeSpan.FromHours(2)),
        Previous = previous,
    };

    /// <summary>A pending outcome (request <paramref name="requestId"/>) with its display password, sealing copy and held key.</summary>
    public static IssuanceOutcome Pending(KeyFilePerson person, int requestId, bool issuedNotRetrieved = false) =>
        new(IssuanceStatus.Pending)
        {
            Submit = new CaSubmitResult(issuedNotRetrieved ? CaSubmitDisposition.IssuedOutOfBand : CaSubmitDisposition.UnderSubmission, requestId),
            Password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength),
            SealingPassword = KeyFilePassword.Generate(KeyFilePassword.DefaultLength),
            HeldKey = KeyFileSamples.NewKey(),
            Issuance = Issuance(person),
            SubmittedAt = PkiSamples.Now.AddMinutes(-3),
        };

    /// <summary>An issued outcome with its display password (null: a typed password).</summary>
    public static IssuanceOutcome Issued(KeyFilePerson person, bool generated = true) =>
        new(IssuanceStatus.Issued)
        {
            Submit = new CaSubmitResult(CaSubmitDisposition.Issued, 31),
            Password = generated ? KeyFilePassword.Generate(KeyFilePassword.DefaultLength) : null,
            Issuance = Issuance(person),
        };

    /// <summary>An issued certificate whose files were not written: display password, sealing copy and the held key.</summary>
    public static IssuanceOutcome FilesNotWritten(KeyFilePerson person) =>
        new(IssuanceStatus.FilesNotWritten)
        {
            Submit = new CaSubmitResult(CaSubmitDisposition.Issued, 41),
            Password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength),
            SealingPassword = KeyFilePassword.Generate(KeyFilePassword.DefaultLength),
            HeldKey = KeyFileSamples.NewKey(),
            Issuance = Issuance(person),
            Files = new KeyFileWriteOutcome(false) { Error = KeyFileErrorKind.Locked },
        };

    /// <summary>What <c>RetrieveAsync</c> answers: no secrets of its own.</summary>
    public static IssuanceOutcome Retrieved(IssuanceStatus status, PendingIssuance pending, CaErrorKind? error = null) =>
        new(status)
        {
            Submit = new CaSubmitResult(status == IssuanceStatus.Pending ? CaSubmitDisposition.UnderSubmission : CaSubmitDisposition.Issued, pending.RequestId),
            Issuance = pending.Issuance,
            Error = error,
        };
}
