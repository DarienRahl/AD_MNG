using System.Buffers.Binary;
using AdMng.Core.Directory;
using AdMng.Core.Model;

namespace AdMng.Testing;

/// <summary>
/// How a modelled domain controller answers virtual list view (VLV) requests - the "estimating DC" of the fakes
/// (<see cref="FakeDirectorySession.VirtualListDc"/> and the presentation tests' in-memory session). Without a model the
/// fakes answer like the Samba lab: the window starts at the offset asked, targetPosition is that offset and contentCount
/// the real count, and any context is accepted. Active Directory documents both numbers as estimates (MS-ADTS
/// 3.1.1.3.4.1.17: contentCount is "the server's estimate"; ADS_VLV: the output offset is "the server's best estimate";
/// ADSI "How to Search Using VLV": "All of the numeric values in a VLV search are approximations"), so a model can make
/// the DC
/// <list type="bullet">
/// <item>report a position other than where the window starts (model A, <see cref="ReportedPosition"/>);</item>
/// <item>position offset windows approximately - the window really starts a few entries away from the offset asked
/// (model A', <see cref="Positioning"/>; the seek by value stays exact, the server finds the value in its index);</item>
/// <item>estimate the content count differently by request (model B, <see cref="ContentCount"/>);</item>
/// <item>drop its server contexts (model C, <see cref="KeptContexts"/>, <see cref="ForgetContexts"/>): a request with a
/// context it no longer knows fails like Samba (unavailableCriticalExtension, LDAP 12) or, with
/// <see cref="IgnoresUnknownContext"/>, like AD, which ignores the control (the session finds no VLV response).</item>
/// </list>
/// Combinations are any set of these. Thread-safe.
/// </summary>
public sealed class VirtualListDcModel
{
    private static readonly byte[] Prefix = [0x45, 0x53, 0x54];

    private readonly Lock _gate = new();
    private readonly List<int> _contexts = [];
    private int _next;
    private int _rejected;
    private int _answers;

    /// <summary>A': where an offset window really starts - (request, the start an exact DC uses, real count) → start.</summary>
    public Func<VirtualListRequest, int, int, int>? Positioning { get; init; }

    /// <summary>A: the position the DC reports - (request, real start of the window, real count) → reported offset.</summary>
    public Func<VirtualListRequest, int, int, int>? ReportedPosition { get; init; }

    /// <summary>B: the content count the DC reports - (request, real start of the window, real count) → count.</summary>
    public Func<VirtualListRequest, int, int, int>? ContentCount { get; init; }

    /// <summary>C: the server contexts the DC keeps (newest first; older ones are forgotten). Unlimited by default.</summary>
    public int KeptContexts { get; init; } = int.MaxValue;

    /// <summary>
    /// C like AD: a request with an unknown context gets no VLV response (the control is ignored) instead of Samba's
    /// unavailableCriticalExtension (LDAP 12).
    /// </summary>
    public bool IgnoresUnknownContext { get; init; }

    /// <summary>
    /// Samba's answer to an offset window asked at or past the end of the list - no entry, its position the count - instead
    /// of Active Directory's, the list's last entry (the default: the model is an AD domain controller). Both fakes leave
    /// the answer past the end to the model, so they answer it alike.
    /// </summary>
    public bool EmptyPastTheEnd { get; init; }

    /// <summary>Requests that carried a context the DC no longer knew.</summary>
    public int RejectedContexts => Volatile.Read(ref _rejected);

    /// <summary>Requests answered.</summary>
    public int Answers => Volatile.Read(ref _answers);

    /// <summary>The DC forgets every server context it issued (other lists evicted them, a timeout).</summary>
    public void ForgetContexts()
    {
        lock (_gate)
        {
            _contexts.Clear();
        }
    }

    /// <summary>Model A': windows asked at or after <paramref name="from"/> start <paramref name="shift"/> entries away.</summary>
    public static Func<VirtualListRequest, int, int, int> ShiftedFrom(int from, int shift) =>
        (window, start, _) => window.Offset >= from ? start + shift : start;

    /// <summary>
    /// The answer of the modelled DC. The fake computes the exact answer (where the window's target is and the real count)
    /// and hands over how to read entries; the model moves the window, the reported numbers and the context. An offset at
    /// or past the end of the list targets the last entry, as on AD (<see cref="EmptyPastTheEnd"/>: no entry, as on Samba),
    /// whatever <see cref="Positioning"/> does elsewhere. Entries before the target
    /// (<see cref="VirtualListRequest.BeforeCount"/>) are read from before the target where the model put it - fewer at
    /// the start of the list -, and the reported position is the target's.
    /// </summary>
    /// <param name="window">The request.</param>
    /// <param name="total">The real number of entries of the list.</param>
    /// <param name="exactStart">Where an exact DC puts the window's target: the seek target (the count when no entry follows
    /// the value), or the offset - clamped to the count or to the last entry, the model answers past the end alike.</param>
    /// <param name="take">The entries from a start (first argument), at most as many as the second argument.</param>
    public VirtualListPage Answer(VirtualListRequest window, int total, int exactStart, Func<int, int, IReadOnlyList<DirectoryObject>> take)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(take);
        lock (_gate)
        {
            if (window.ContextId is { } context && !Knows(context))
            {
                _rejected++;
                throw IgnoresUnknownContext
                    ? new DirectoryException(DirectoryErrorKind.UnsupportedControl, "The server did not return a virtual list view response.")
                    : new DirectoryException(DirectoryErrorKind.UnsupportedControl, "VirtualList failed: UnavailableCriticalExtension (LDAP 12).") { LdapResultCode = 12 };
            }

            var start = exactStart;
            if (window.SeekValue is null && window.Offset >= total)
            {
                // Past the end: AD's last entry (Samba: none, its position the count).
                start = EmptyPastTheEnd || total == 0 ? total : total - 1;
            }
            else if (window.SeekValue is null && Positioning is { } positioning && exactStart < total)
            {
                start = Math.Clamp(positioning(window, exactStart, total), 0, Math.Max(0, total - 1));
            }

            var first = Math.Max(0, start - Math.Max(0, window.BeforeCount));
            var items = take(first, start - first + Math.Max(0, window.Count));
            var reported = ReportedPosition?.Invoke(window, start, total) ?? start;
            var count = ContentCount?.Invoke(window, start, total) ?? total;
            _contexts.Insert(0, ++_next);
            if (_contexts.Count > KeptContexts)
            {
                _contexts.RemoveRange(KeptContexts, _contexts.Count - KeptContexts);
            }

            _answers++;
            var id = new byte[Prefix.Length + 4];
            Prefix.CopyTo(id, 0);
            BinaryPrimitives.WriteInt32LittleEndian(id.AsSpan(Prefix.Length), _next);
            return new VirtualListPage(items, Math.Max(0, reported), Math.Max(0, count), id);
        }
    }

    private bool Knows(byte[] context) =>
        context.Length == Prefix.Length + 4
        && context.AsSpan(0, Prefix.Length).SequenceEqual(Prefix)
        && _contexts.Contains(BinaryPrimitives.ReadInt32LittleEndian(context.AsSpan(Prefix.Length)));
}
