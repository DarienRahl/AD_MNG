using System.Globalization;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;

namespace AdMng.Core.Batch;

/// <summary>
/// Data of a <see cref="ChangeAction.WriteDnsRecords"/> step (docs/dev/n2-dns-writes.md 4; the way
/// <see cref="SysvolChange"/> carries SYSVOL steps): the <c>dnsRecord</c> values of one <c>dnsNode</c> as read, the values
/// removed and added, and <c>dNSTombstoned</c> before and after. It holds directory data and lives in memory only;
/// <see cref="ToString"/> shows counts.
/// </summary>
public sealed record DnsRecordChange
{
    /// <summary>The zone name (control characters escaped).</summary>
    public required string ZoneName { get; init; }

    /// <summary>The node name relative to the zone (<c>@</c> = the zone itself), control characters escaped.</summary>
    public required string NodeName { get; init; }

    /// <summary>The node does not exist yet: the step adds it.</summary>
    public bool CreatesNode { get; init; }

    /// <summary>All <c>dnsRecord</c> values of the node as read: the step runs only while the node holds exactly these.</summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> Expected { get; init; } = [];

    /// <summary>The values removed (each is one of <see cref="Expected"/>).</summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> Removed { get; init; } = [];

    public IReadOnlyList<ReadOnlyMemory<byte>> Added { get; init; } = [];

    /// <summary><c>dNSTombstoned</c> as read; null: the node has no such attribute (or does not exist).</summary>
    public bool? TombstonedBefore { get; init; }

    /// <summary><c>dNSTombstoned</c> after the step; equal to <see cref="TombstonedBefore"/> when it is not written.</summary>
    public bool? TombstonedAfter { get; init; }

    /// <summary>A protected name (apex, domain controller locator, domain controller): a typed confirmation is needed.</summary>
    public bool IsProtected { get; init; }

    /// <summary>The full name of the record: what the operator types to confirm.</summary>
    public string FullName => DnsRecordRules.FullName(NodeName, ZoneName);

    /// <summary>The step takes records away without putting a record in their place (a deletion, also by an undo).</summary>
    public bool IsDeletion => Removed.Any(IsRecord) && !Added.Any(IsRecord);

    /// <summary>
    /// What the operator has to type before the step runs – for a deletion or a protected name – or null. Also for the step of
    /// an undo plan.
    /// </summary>
    public string? ConfirmationText => IsProtected || IsDeletion ? FullName : null;

    /// <summary>The values of the node after the step.</summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> After
    {
        get
        {
            var after = Expected.ToList();
            foreach (var removed in Removed)
            {
                var index = after.FindIndex(value => value.Span.SequenceEqual(removed.Span));
                if (index >= 0)
                {
                    after.RemoveAt(index);
                }
            }

            after.AddRange(Added);
            return after;
        }
    }

    /// <summary>
    /// The step the other way round: expected is the state after, removed and added are swapped, so the old bytes come back
    /// exactly. The undo of a new name does not delete the object: it writes a tombstone (of <paramref name="now"/>), so that a
    /// record registered there meanwhile is a conflict, not a loss.
    /// </summary>
    public DnsRecordChange Inverse(DateTimeOffset now) => CreatesNode
        ? this with
        {
            CreatesNode = false,
            Expected = After,
            Removed = Added,
            Added = [DnsRecordEncoder.Tombstone(now)],
            TombstonedBefore = TombstonedAfter,
            TombstonedAfter = true,
        }
        : this with
        {
            Expected = After,
            Removed = Added,
            Added = Removed,
            TombstonedBefore = TombstonedAfter,
            TombstonedAfter = TombstonedBefore,
        };

    /// <summary>Counts only (no names, no values).</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"{nameof(DnsRecordChange)}(removed {Removed.Count}, added {Added.Count}{(CreatesNode ? ", new name" : string.Empty)})");

    private static bool IsRecord(ReadOnlyMemory<byte> value) => DnsRecordParser.Parse(value.Span).Type != DnsRecordType.Tombstone;
}
