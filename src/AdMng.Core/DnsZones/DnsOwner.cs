using System.Buffers.Binary;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Core.Security;

namespace AdMng.Core.DnsZones;

/// <summary>
/// The security descriptor of a zone or node: the owner SID (read with the SD flags control "owner only") and, when the
/// security review asked for it, the DACL entries.
/// </summary>
internal static class DnsOwner
{
    /// <summary><c>SE_DACL_PRESENT</c>.</summary>
    private const ushort DaclPresent = 0x0004;

    /// <summary>
    /// The owner and the DACL entries of <paramref name="obj"/>. The entries are null when the descriptor has no DACL (not
    /// asked for, not readable, or a NULL DACL) - never an empty list, which means "nobody has a right".
    /// </summary>
    public static (string? Owner, IReadOnlyList<SecurityDescriptorAce>? Aces) Read(DirectoryObject obj)
    {
        if (obj.GetBytes(Attr.NtSecurityDescriptor) is not { } descriptor
            || !SecurityDescriptorSummary.TryParse(descriptor, out var summary)
            || summary is null)
        {
            return (null, null);
        }

        var dacl = (BinaryPrimitives.ReadUInt16LittleEndian(descriptor.AsSpan(2)) & DaclPresent) != 0
            && BinaryPrimitives.ReadInt32LittleEndian(descriptor.AsSpan(16)) != 0;
        return (summary.Owner, dacl ? summary.Aces : null);
    }
}
