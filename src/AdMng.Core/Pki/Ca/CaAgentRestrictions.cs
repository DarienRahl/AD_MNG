using System.Globalization;

namespace AdMng.Core.Pki.Ca;

/// <summary>What the CA's enrollment-agent restrictions read gave (docs/dev/p-certificate-services.md 3.3).</summary>
public enum CaAgentRestrictionState
{
    /// <summary>The CA has no restrictions (the default; the preview adds the P1 ESC3 note).</summary>
    None,

    /// <summary>The CA has restriction entries (<see cref="CaAgentRestrictions.Entries"/>).</summary>
    Entries,

    /// <summary>The operator's role does not allow reading them – a result, not a failure (<i>nie sprawdzono</i>).</summary>
    NotReadable,
}

/// <summary>
/// One enrollment-agent restriction entry: an agent (a user or group SID), allowed or denied, for a template (or every
/// template) and for the people of the listed SIDs (users or groups; restrictions name templates and groups, never OUs).
/// <see cref="ToString"/> prints flags and counts only.
/// </summary>
/// <param name="AgentSid">The agent's SID (user or group).</param>
/// <param name="Allow">An allow entry (false: deny).</param>
/// <param name="Template">The template's <c>cn</c> or OID; null for every template.</param>
/// <param name="TargetSids">The SIDs the agent may (or may not) enroll for; empty for everyone.</param>
public sealed record CaAgentRestriction(string AgentSid, bool Allow, string? Template, IReadOnlyList<string> TargetSids)
{
    /// <summary>Flags and counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(CaAgentRestriction)}({(Allow ? "allow" : "deny")}, every template {Template is null}, {TargetSids.Count} targets)");
}

/// <summary>
/// A CA's enrollment-agent restrictions, read once per run by <c>GetEnrollmentAgentRestrictionsAsync</c> and decided per
/// person by <c>EnrollmentAgentRestrictionCheck</c> before any submit (3.3). The CA's answer <c>0x80094009</c> stays the final
/// word. <see cref="ToString"/> prints the state and the count.
/// </summary>
/// <param name="State">What the read gave.</param>
public sealed record CaAgentRestrictions(CaAgentRestrictionState State)
{
    /// <summary>The entries (only with <see cref="CaAgentRestrictionState.Entries"/>).</summary>
    public IReadOnlyList<CaAgentRestriction> Entries { get; init; } = [];

    /// <summary>A CA without restrictions.</summary>
    public static CaAgentRestrictions None { get; } = new(CaAgentRestrictionState.None);

    /// <summary>Restrictions the operator may not read.</summary>
    public static CaAgentRestrictions NotReadable { get; } = new(CaAgentRestrictionState.NotReadable);

    /// <summary>The state and the count.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(CaAgentRestrictions)}({State}, {Entries.Count} entries)");
}
