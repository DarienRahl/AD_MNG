namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// Which parts of the certificates stage the program offers: <b>one switch that the code sets</b>, never a user setting and
/// never written to the settings file (docs/dev/p-certificate-services.md 3.1, decision 22). <c>AddAdMngPki</c> registers it
/// as a singleton next to the certificate services, and everything that shows or writes a part reads it: the view models, the
/// issuance and inventory services, the settings catalog and the shell's commands. A host or a test that wants other values
/// registers its own instance before <c>AddAdMngPki</c> (a consumer built without one uses <see cref="Default"/>).
/// </summary>
public sealed record CertificateFeatures
{
    /// <summary>
    /// The owner's <c>.sig</c> key container: written by the issuance and by <i>Utwórz .sig z pliku .pfx…</i>, with its
    /// forced-password-change flag, settings card, checks and texts.
    /// <para><b>Off</b> (the owner's decision of 2026-12-25: added later, when the owner sends the application that reads
    /// <c>.sig</c> files and describes how it works): the window issues <c>.pfx</c> files only and offers nothing of
    /// <c>.sig</c>. <b>To turn it on, give this property the default <see langword="true"/></b> – then every consumer,
    /// the settings catalog included, follows.</para>
    /// <para>Reading the <c>.sig</c> files that exist is not part of the switch: they prove who a person's folder belongs to
    /// and <i>W folderze</i> lists them.</para>
    /// </summary>
    public bool SigFiles { get; init; }

    /// <summary>What this build ships.</summary>
    public static CertificateFeatures Default { get; } = new();

    /// <summary>Whether the <i>Certyfikaty</i> window has <paramref name="kind"/>'s page.</summary>
    public bool Offers(PkiPageKind kind) => SigFiles || kind != PkiPageKind.SigFromPfx;

    /// <summary>The flags only.</summary>
    public override string ToString() => $"{nameof(CertificateFeatures)}(sig files {SigFiles})";
}
