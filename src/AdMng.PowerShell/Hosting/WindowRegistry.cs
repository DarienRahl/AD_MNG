using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Runtime.CompilerServices;
using AdMng.Core.PowerShell;
using AdMng.PowerShell.Commands;

namespace AdMng.PowerShell.Hosting;

/// <summary>
/// How a command finds the window it runs in (docs/dev/r1-powershell-window.md 4.3): a table inside the engine, keyed by the runspace
/// the command runs in (<see cref="Runspace.DefaultRunspace"/> on the pipeline thread). Nothing of the session hands it to a script:
/// no variable, no parameter, no member of <c>$Host</c> (its <c>PrivateData</c> is empty), and a script in ConstrainedLanguage cannot
/// read a static member of a type that is not a core type. In the trusted mode (FullLanguage) .NET reflection can read anything in the
/// process, this table included - the boundary ADR-0010 states.
/// </summary>
internal static class WindowRegistry
{
    private static readonly ConditionalWeakTable<Runspace, WindowEntry> Entries = [];

    public static void Register(Runspace runspace, WindowEntry entry) => Entries.AddOrUpdate(runspace, entry);

    public static void Remove(Runspace runspace) => Entries.Remove(runspace);

    /// <summary>The entry of <paramref name="runspace"/>, or null for a runspace no window created.</summary>
    public static WindowEntry? Find(Runspace? runspace) => runspace is not null && Entries.TryGetValue(runspace, out var entry) ? entry : null;

    /// <summary>The entry of the runspace the calling pipeline thread runs.</summary>
    public static WindowEntry? Current() => Find(Runspace.DefaultRunspace);
}

/// <summary>What the commands of one window need: its services and the bridge its replacement commands drive the engine's cmdlets through.</summary>
/// <param name="Context">The window's services; null for a session without a window.</param>
/// <param name="Bridge">
/// <c>param($command, $parameters) &amp; $command @parameters</c>, made while the session was in FullLanguage (<see cref="WindowSetupCommand"/>),
/// so that a steppable pipeline can be built from it in a constrained session. It never runs a script's text: it only binds the engine's
/// cmdlet object and the parameters a replacement command was given, and the cmdlet then runs in the caller's language mode.
/// </param>
/// <param name="PlanHost">The window's pending change plan; null when the window has none (the plan commands are not in its session).</param>
internal sealed record WindowEntry(IAdmWindowContext? Context, ScriptBlock Bridge, IPowerShellPlanHost? PlanHost);

/// <summary>
/// Runs once, while a new session is set up and before anything of the operator runs: makes the bridge of <see cref="WindowEntry"/> (a
/// script block takes the language mode of the session it is made in), hands over the session's job repository, so that the session
/// can end every job a command leaves behind, and the engine's own <c>Out-Default</c> of the session (see <see cref="WindowSetup"/>).
/// It runs on the runspace's own pipeline thread (<c>PSThreadOptions.ReuseThread</c>: every
/// command of the runspace runs there) and makes it a background thread - the engine makes it a foreground thread, and one stuck in .NET
/// code that never returns (a run the session left) would keep the program's process alive after its last window closed. Never in the
/// session's command list; invoked through its <see cref="CmdletInfo"/>.
/// </summary>
[Cmdlet(VerbsData.Initialize, "AdmWindowSession")]
internal sealed class WindowSetupCommand : PSCmdlet
{
    internal const string BridgeText = "param($command, $parameters) & $command @parameters";

    protected override void EndProcessing()
    {
        Thread.CurrentThread.IsBackground = true;
        var outDefault = SessionState.InvokeCommand.GetCmdlet(OutDefaultName)
            ?? throw new InvalidOperationException("The PowerShell session of the window has no Out-Default.");
        WriteObject(new WindowSetup(ScriptBlock.Create(BridgeText), JobRepository, outDefault));
    }

    private const string OutDefaultName = "Out-Default";
}

/// <summary>What <see cref="WindowSetupCommand"/> returns.</summary>
/// <param name="Bridge">The bridge of the replacement commands (<see cref="WindowEntry.Bridge"/>).</param>
/// <param name="Jobs">The session's job repository.</param>
/// <param name="OutDefault">
/// The engine's cmdlet <c>Out-Default</c> of the session's command table - with its snap-in <c>Microsoft.PowerShell.Core</c>, so that
/// module logging sees it as before - which ends the pipeline of every command of the window. The pipeline takes it as a command object,
/// not by its name (audit PS-12): an alias or a function the operator calls <c>Out-Default</c> (<c>Set-Alias Out-Default Out-Null
/// -Scope Global</c>) would otherwise end every later command of the window and silence it.
/// </param>
internal sealed record WindowSetup(ScriptBlock Bridge, JobRepository Jobs, CmdletInfo OutDefault);
