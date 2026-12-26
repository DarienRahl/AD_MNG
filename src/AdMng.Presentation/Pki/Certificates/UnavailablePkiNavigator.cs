namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The fallback <see cref="IPkiNavigator"/> of Presentation (docs/dev/p-certificate-services.md 3.12, 3.13 item C), registered with
/// <c>TryAddScoped</c> in <c>AddAdMngPki()</c>: a host without the <i>Certyfikaty</i> window – view-model tests, and the App until item E
/// registers its <c>PkiNavigator</c> – cannot open it (<see cref="CanOpen"/> false), so the shell's entry points keep opening the P1
/// documents as tabs and the new pages' commands stay disabled.
/// </summary>
public sealed class UnavailablePkiNavigator : IPkiNavigator
{
    /// <summary>Always false: there is no window to open.</summary>
    public bool CanOpen => false;

    /// <summary>Never succeeds (a caller checks <see cref="CanOpen"/> first).</summary>
    /// <exception cref="InvalidOperationException">Always: the host has no <i>Certyfikaty</i> window.</exception>
    public void Open(PkiPageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        throw new InvalidOperationException("This host cannot show the Certificates window.");
    }

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(UnavailablePkiNavigator);
}
