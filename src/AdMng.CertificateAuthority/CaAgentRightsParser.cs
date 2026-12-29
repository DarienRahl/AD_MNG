using System.Buffers.Binary;
using System.Text;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority;

/// <summary>
/// The CA's enrollment-agent restrictions (docs/dev/p-certificate-services.md 3.3): the configuration entry
/// <c>EnrollmentAgentRights</c> of the CA (<c>ICertAdmin2::GetConfigEntry</c>, MS-CSRA <c>GetConfigEntry</c>) – a self-relative
/// security descriptor whose DACL has one callback ACE per agent and template: <c>ACCESS_ALLOWED_CALLBACK_ACE</c> (type 9) or
/// <c>ACCESS_DENIED_CALLBACK_ACE</c> (type 10), the agent's SID, and as application data the number of target SIDs (a little-endian
/// <c>DWORD</c>), the target SIDs (users or groups; none: everyone) and the template's name or OID as a null-terminated UTF-16
/// string (empty or missing: every template). Plain allow and deny ACEs (types 0 and 1) count as every template for everyone.
/// Pure, tested on every platform.
/// <para>Which call reads the restrictions and the exact layout are lab item 4 (3.9): anything this reader does not understand is
/// <see cref="CaAgentRestrictions.NotReadable"/> (the preview says <i>nie sprawdzono</i>) – never a guess, and the CA's answer
/// <c>0x80094009</c> stays the final word. No entry (an empty value) and a descriptor without a DACL (offset 0) are
/// <see cref="CaAgentRestrictions.None"/>; a present but empty DACL allows nobody and is
/// <see cref="CaAgentRestrictionState.Entries"/> without entries (every person excluded).</para>
/// </summary>
internal static class CaAgentRightsParser
{
    private const byte AccessAllowed = 0x00;
    private const byte AccessDenied = 0x01;
    private const byte AccessAllowedCallback = 0x09;
    private const byte AccessDeniedCallback = 0x0A;
    private const int DescriptorHeaderLength = 20;
    private const int AclHeaderLength = 8;
    private const int AceHeaderLength = 4;
    private const int MaxTargets = 10_000;

    /// <summary>The restrictions of a configuration entry's value (a byte array; null or empty: none).</summary>
    public static CaAgentRestrictions Parse(object? value) => value switch
    {
        null or DBNull => CaAgentRestrictions.None,
        byte[] { Length: 0 } => CaAgentRestrictions.None,
        byte[] bytes => Parse(bytes),
        _ => CaAgentRestrictions.NotReadable,
    };

    /// <summary>The restrictions of a self-relative security descriptor; <see cref="CaAgentRestrictions.NotReadable"/> when it does not parse.</summary>
    public static CaAgentRestrictions Parse(ReadOnlySpan<byte> descriptor)
    {
        if (descriptor.IsEmpty)
        {
            return CaAgentRestrictions.None;
        }

        if (descriptor.Length < DescriptorHeaderLength || descriptor[0] != 1)
        {
            return CaAgentRestrictions.NotReadable;
        }

        var daclOffset = BinaryPrimitives.ReadInt32LittleEndian(descriptor[16..]);
        if (daclOffset == 0)
        {
            return CaAgentRestrictions.None;
        }

        if (daclOffset < DescriptorHeaderLength || daclOffset + AclHeaderLength > descriptor.Length)
        {
            return CaAgentRestrictions.NotReadable;
        }

        var acl = descriptor[daclOffset..];
        var aclSize = BinaryPrimitives.ReadUInt16LittleEndian(acl[2..]);
        var aceCount = BinaryPrimitives.ReadUInt16LittleEndian(acl[4..]);
        if (aclSize < AclHeaderLength || aclSize > acl.Length)
        {
            return CaAgentRestrictions.NotReadable;
        }

        acl = acl[..aclSize];
        var entries = new List<CaAgentRestriction>(aceCount);
        var offset = AclHeaderLength;
        for (var index = 0; index < aceCount; index++)
        {
            if (offset + AceHeaderLength > acl.Length)
            {
                return CaAgentRestrictions.NotReadable;
            }

            var type = acl[offset];
            var aceSize = BinaryPrimitives.ReadUInt16LittleEndian(acl[(offset + 2)..]);
            if (aceSize < AceHeaderLength + 4 + 8 || offset + aceSize > acl.Length)
            {
                return CaAgentRestrictions.NotReadable;
            }

            var ace = acl.Slice(offset, aceSize);
            offset += aceSize;
            if (type is not (AccessAllowed or AccessDenied or AccessAllowedCallback or AccessDeniedCallback))
            {
                return CaAgentRestrictions.NotReadable;
            }

            var body = ace[(AceHeaderLength + 4)..];
            if (!TryReadSid(body, out var agentSid, out var sidLength))
            {
                return CaAgentRestrictions.NotReadable;
            }

            var allow = type is AccessAllowed or AccessAllowedCallback;
            if (type is AccessAllowed or AccessDenied)
            {
                entries.Add(new CaAgentRestriction(agentSid, allow, null, []));
                continue;
            }

            if (!TryReadApplicationData(body[sidLength..], out var targets, out var template))
            {
                return CaAgentRestrictions.NotReadable;
            }

            entries.Add(new CaAgentRestriction(agentSid, allow, template, targets));
        }

        // A present DACL without entries restricts the agents to nobody (an empty DACL allows nothing): the CA refuses every
        // request on behalf of another person, so it is an empty list of entries – never None.
        return new CaAgentRestrictions(CaAgentRestrictionState.Entries) { Entries = entries };
    }

    private static bool TryReadApplicationData(ReadOnlySpan<byte> data, out IReadOnlyList<string> targets, out string? template)
    {
        targets = [];
        template = null;
        if (data.Length < 4)
        {
            return false;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (count > MaxTargets)
        {
            return false;
        }

        var offset = 4;
        var sids = new List<string>((int)count);
        for (var index = 0; index < count; index++)
        {
            if (!TryReadSid(data[offset..], out var sid, out var length))
            {
                return false;
            }

            sids.Add(sid);
            offset += length;
        }

        targets = sids;
        var rest = data[offset..];
        if (rest.Length < 2)
        {
            // No template string (or one padding byte): every template.
            return true;
        }

        var characters = rest[..(rest.Length & ~1)];
        var text = Encoding.Unicode.GetString(characters);
        var end = text.IndexOf('\0', StringComparison.Ordinal);
        if (end < 0)
        {
            return false;
        }

        template = end == 0 ? null : text[..end];
        return true;
    }

    private static bool TryReadSid(ReadOnlySpan<byte> data, out string sid, out int length)
    {
        sid = string.Empty;
        length = 0;
        if (data.Length < 8 || data[0] != 1)
        {
            return false;
        }

        length = 8 + (data[1] * 4);
        if (data[1] > 15 || length > data.Length)
        {
            return false;
        }

        sid = AdConvert.SidToString(data[..length]);
        return true;
    }
}
