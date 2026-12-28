using AdMng.Core.DnsZones.Changes;

namespace AdMng.Core.Batch;

/// <summary>
/// The rollback of DNS record steps (docs/dev/n2-dns-writes.md 4): the same step the other way round
/// (<see cref="DnsRecordChange.Inverse"/>), with the old bytes. The warnings of a protected name stay on the undo plan.
/// </summary>
public sealed partial class RollbackPlanner
{
    private static readonly string[] DnsProtectionCodes =
        [DnsIssueCodes.ApexRecord, DnsIssueCodes.LocatorRecord, DnsIssueCodes.DomainControllerName];

    private static void InvertDns(ObjectPlan plan, DnsRecordChange change, DateTimeOffset finishedAt, List<PlannedChange> steps, List<ValidationIssue> issues)
    {
        steps.Add(new PlannedChange { Action = ChangeAction.WriteDnsRecords, Dns = change.Inverse(finishedAt) });
        issues.AddRange(plan.Issues.Where(issue => DnsProtectionCodes.Contains(issue.Code)));
    }

    /// <summary>The cmdlets of an undo plan with DNS steps only.</summary>
    private static ObjectPlan WithDnsPowerShell(ObjectPlan rollback, string server) =>
        rollback.Changes.Count > 0 && rollback.Changes.All(c => c is { Action: ChangeAction.WriteDnsRecords, Dns: not null })
            ? rollback with
            {
                PowerShell = new PowerShellEquivalent([.. rollback.Changes.SelectMany(c => DnsPowerShell.Of(c.Dns!, server).Commands)]),
            }
            : rollback;
}
