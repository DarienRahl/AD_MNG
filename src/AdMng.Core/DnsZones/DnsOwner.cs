using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Core.Security;

namespace AdMng.Core.DnsZones;

/// <summary>The owner SID of a zone or node read with the SD flags control "owner only".</summary>
internal static class DnsOwner
{
    public static string? Of(DirectoryObject obj) =>
        obj.GetBytes(Attr.NtSecurityDescriptor) is { } descriptor
        && SecurityDescriptorSummary.TryParse(descriptor, out var summary)
            ? summary?.Owner
            : null;
}
