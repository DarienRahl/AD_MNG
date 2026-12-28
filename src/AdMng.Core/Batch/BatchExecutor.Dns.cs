using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;

namespace AdMng.Core.Batch;

/// <summary>
/// <see cref="ChangeAction.WriteDnsRecords"/> (docs/dev/n2-dns-writes.md 4): a new name is added as a <c>dnsNode</c>; an
/// existing node is read first and must hold exactly the values and the <c>dNSTombstoned</c> of the preview, then one modify
/// request deletes and adds the values (so a value removed meanwhile also fails at the DC). Nothing else is written.
/// </summary>
public sealed partial class BatchExecutor
{
    /// <summary>The message of a step whose name changed after the preview (starts with <see cref="ConflictMessagePrefix"/>).</summary>
    private const string DnsConflictMessage = ConflictMessagePrefix + ". The records of the name changed after the preview.";

    private sealed partial class Run
    {
        private static readonly string[] DnsStateAttributes = [Attr.ObjectClass, DnsAttributes.DnsRecord, DnsAttributes.DnsTombstoned];

        private async Task<StepOutcome> WriteDnsRecordsAsync(PlannedChange change, string dn)
        {
            if (change.Dns is not { } dns || (dns.Removed.Count == 0 && dns.Added.Count == 0))
            {
                return Invalid(change, "The DNS step has no records.");
            }

            return dns.CreatesNode
                ? await CreateDnsNodeAsync(change, dns, dn).ConfigureAwait(false)
                : await ModifyDnsNodeAsync(change, dns, dn).ConfigureAwait(false);
        }

        private async Task<StepOutcome> CreateDnsNodeAsync(PlannedChange change, DnsRecordChange dns, string dn)
        {
            var attributes = new Dictionary<string, IReadOnlyList<object>>(StringComparer.OrdinalIgnoreCase)
            {
                [Attr.ObjectClass] = ["top", DnsAttributes.DnsNodeClass],
                [DnsAttributes.DnsRecord] = Bytes(dns.Added),
                [DnsAttributes.DnsTombstoned] = [Flag(dns.TombstonedAfter == true)],
            };
            var created = await InvokeAsync(change.Action, async () =>
            {
                await _session.AddAsync(dn, attributes, CancellationToken.None).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
            if (created.Error is not DirectoryException { Kind: DirectoryErrorKind.AlreadyExists })
            {
                return ToOutcome(change, created);
            }

            // On a retry the node may be the one the timed-out attempt added.
            if (created.Attempts > 1)
            {
                try
                {
                    if (await HasDnsStateAsync(dn, dns.Added, dns.TombstonedAfter).ConfigureAwait(false))
                    {
                        return ToOutcome(change, created with { Value = true, Error = null });
                    }
                }
                catch (DirectoryException)
                {
                    // Keep the original error.
                }
            }

            return ToOutcome(change, created with { Error = new DirectoryException(DirectoryErrorKind.AlreadyExists, DnsConflictMessage) });
        }

        private async Task<StepOutcome> ModifyDnsNodeAsync(PlannedChange change, DnsRecordChange dns, string dn)
        {
            var modifications = new List<AttributeModification>();
            if (dns.Removed.Count > 0)
            {
                modifications.Add(new AttributeModification(DnsAttributes.DnsRecord, ModificationOperation.Delete, Bytes(dns.Removed)));
            }

            if (dns.Added.Count > 0)
            {
                modifications.Add(new AttributeModification(DnsAttributes.DnsRecord, ModificationOperation.Add, Bytes(dns.Added)));
            }

            if (dns.TombstonedBefore != dns.TombstonedAfter)
            {
                if (dns.TombstonedBefore is { } before)
                {
                    modifications.Add(AttributeModification.Delete(DnsAttributes.DnsTombstoned, Flag(before)));
                }

                if (dns.TombstonedAfter is { } after)
                {
                    modifications.Add(AttributeModification.Add(DnsAttributes.DnsTombstoned, Flag(after)));
                }
            }

            var attempts = 0;
            var attempted = await InvokeAsync(change.Action, async () =>
            {
                attempts++;

                // The attempt that timed out may have gone through.
                if (attempts > 1 && await HasDnsStateAsync(dn, dns.After, dns.TombstonedAfter).ConfigureAwait(false))
                {
                    return true;
                }

                if (!await HasDnsStateAsync(dn, dns.Expected, dns.TombstonedBefore).ConfigureAwait(false))
                {
                    throw new DirectoryException(DirectoryErrorKind.NoSuchAttribute, DnsConflictMessage);
                }

                await _session.ModifyAsync(dn, modifications, ModifyOptions.Default, CancellationToken.None).ConfigureAwait(false);
                return true;
            }).ConfigureAwait(false);
            if (attempted.Error is DirectoryException error && IsConcurrentChange(error)
                && !error.Message.StartsWith(ConflictMessagePrefix, StringComparison.Ordinal))
            {
                // A value changed between the read and the write.
                attempted = attempted with
                {
                    Error = new DirectoryException(error.Kind, $"{ConflictMessagePrefix}. {error.Message}") { Win32Error = error.Win32Error },
                };
            }

            return ToOutcome(change, attempted);
        }

        /// <summary>Whether the node is a <c>dnsNode</c> with exactly these values (in any order) and this <c>dNSTombstoned</c>.</summary>
        private async Task<bool> HasDnsStateAsync(string dn, IReadOnlyList<ReadOnlyMemory<byte>> values, bool? tombstoned)
        {
            var current = await _session.GetAsync(dn, DnsStateAttributes, CancellationToken.None).ConfigureAwait(false);
            if (current is null || !current.GetStrings(Attr.ObjectClass).Contains(DnsAttributes.DnsNodeClass, StringComparer.OrdinalIgnoreCase))
            {
                return false;
            }

            var present = DnsRecordPlanner.Values(current, out var truncated);
            if (truncated || present.Count != values.Count || current.GetBoolean(DnsAttributes.DnsTombstoned) != tombstoned)
            {
                return false;
            }

            foreach (var value in values)
            {
                var index = present.FindIndex(p => p.Span.SequenceEqual(value.Span));
                if (index < 0)
                {
                    return false;
                }

                present.RemoveAt(index);
            }

            return true;
        }

        private static IReadOnlyList<object> Bytes(IReadOnlyList<ReadOnlyMemory<byte>> values) => [.. values.Select(v => (object)v.ToArray())];

        private static string Flag(bool value) => value ? "TRUE" : "FALSE";

        /// <summary>The audit values of a DNS step: the records as readable text, and <c>dNSTombstoned</c> when it is written.</summary>
        private static IEnumerable<(string Attribute, string? Old, string? New)> DnsAuditValues(PlannedChange change)
        {
            if (change.Dns is not { } dns)
            {
                yield return (DnsAttributes.DnsRecord, null, null);
                yield break;
            }

            yield return (DnsAttributes.DnsRecord, DnsRecordText.Describe(dns.Removed), DnsRecordText.Describe(dns.Added));
            if (dns.TombstonedBefore != dns.TombstonedAfter)
            {
                yield return (DnsAttributes.DnsTombstoned,
                    dns.TombstonedBefore is { } before ? Flag(before) : null,
                    dns.TombstonedAfter is { } after ? Flag(after) : null);
            }
        }
    }
}
