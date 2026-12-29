using AdMng.Core.Model;

namespace AdMng.Core.Batch.Pending;

/// <summary>
/// An object of the pending change plan (docs/dev/r2-powershell-writes.md 5.1) as the command that added it read it. The
/// <paramref name="ObjectGuid"/> is its identity: the plan holds one entry per GUID and the composer finds the object again
/// by it when its distinguished name changed. Memory only.
/// </summary>
/// <param name="ObjectGuid">objectGUID of the object.</param>
/// <param name="DistinguishedName">Its DN when it was read.</param>
/// <param name="Name">Its <c>name</c> (the RDN value) when it was read.</param>
/// <param name="Kind">Its kind.</param>
public sealed record PendingTarget(Guid ObjectGuid, string DistinguishedName, string Name, ObjectKind Kind)
{
    /// <summary>The kind only: no DN and no name (CLAUDE.md rule 1).</summary>
    public override string ToString() => $"{nameof(PendingTarget)} {{ Kind = {Kind} }}";
}

/// <summary>One object of the pending plan and its operations, in the order the commands added them.</summary>
public sealed record PendingChange(PendingTarget Target, IReadOnlyList<BatchOperation> Operations)
{
    /// <summary>Counts and kinds only: no DN, no name, no value.</summary>
    public override string ToString() => $"{nameof(PendingChange)} {{ Kind = {Target.Kind}, Operations = {Operations.Count} }}";
}

/// <summary>
/// One object's step of <see cref="PendingChangeSet.TryUpdate"/>: <paramref name="Previous"/> is what the set held when the
/// command looked (empty: the object was not in the set), <paramref name="Next"/> what it holds afterwards (empty: the
/// object leaves the set).
/// </summary>
public sealed record PendingUpdate(PendingTarget Target, IReadOnlyList<BatchOperation> Previous, IReadOnlyList<BatchOperation> Next)
{
    /// <summary>Counts and kinds only.</summary>
    public override string ToString() =>
        $"{nameof(PendingUpdate)} {{ Kind = {Target.Kind}, Previous = {Previous.Count}, Next = {Next.Count} }}";
}
