using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AdMng.Core.ActiveDirectory;

namespace AdMng.Testing;

/// <summary>
/// Helpers of the helpdesk tests (design note docs/dev/p5-helpdesk.md): LAPS passwords on computers, BitLocker recovery key
/// objects and made-up replication metadata XML in the Windows format. The builder needs the schema of
/// <c>FakeSchema.Create(…, helpdesk: true)</c> for LAPS and BitLocker.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    /// <summary>
    /// Adds a recovery key object below the computer, named like BitLocker names it
    /// (<c>2026-05-04T09:15:00+02:00{GUID}</c>).
    /// </summary>
    public string AddBitLockerKey(
        string computerDn,
        Guid recoveryGuid,
        string recoveryPassword,
        DateTimeOffset created,
        Guid? volumeGuid = null)
    {
        var name = created.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture)
            + "{" + recoveryGuid.ToString("D").ToUpperInvariant() + "}";
        return Seed(Dn("CN", name, computerDn), new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", ObjectClasses.BitLockerRecoveryInformation },
            ["msFVE-RecoveryGuid"] = recoveryGuid.ToByteArray(),
            ["msFVE-VolumeGuid"] = (volumeGuid ?? new Guid("7d4f1c36-0000-0000-0000-000000000001")).ToByteArray(),
            ["msFVE-RecoveryPassword"] = recoveryPassword,
            ["msFVE-KeyPackage"] = new byte[] { 1, 2, 3 },
            [Attr.WhenCreated] = AdConvert.ToGeneralizedTime(created),
        }, null);
    }

    /// <summary>The clear text Windows LAPS JSON (<c>msLAPS-Password</c>).</summary>
    public static string LapsJson(string account, string password, DateTimeOffset updated) =>
        JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["n"] = account,
            ["t"] = AdConvert.ToFileTime(updated).ToString("x", CultureInfo.InvariantCulture),
            ["p"] = password,
        });

    /// <summary>
    /// A made-up <c>msLAPS-EncryptedPassword</c> value: the 16 byte header and <paramref name="protectedData"/> (by default
    /// the UTF-16LE JSON, as if it were the DPAPI-NG blob: a test decryptor returns it unchanged).
    /// </summary>
    public static byte[] LapsEncryptedValue(DateTimeOffset updated, byte[] protectedData)
    {
        ArgumentNullException.ThrowIfNull(protectedData);
        var time = (ulong)AdConvert.ToFileTime(updated);
        var value = new byte[16 + protectedData.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(value, (uint)(time >> 32));
        BinaryPrimitives.WriteUInt32LittleEndian(value.AsSpan(4), unchecked((uint)time));
        BinaryPrimitives.WriteUInt32LittleEndian(value.AsSpan(8), (uint)protectedData.Length);
        protectedData.CopyTo(value, 16);
        return value;
    }

    /// <summary>The protected data of <see cref="LapsEncryptedValue"/> a test decryptor returns as the clear JSON.</summary>
    public static byte[] LapsProtectedData(string account, string password, DateTimeOffset updated) =>
        Encoding.Unicode.GetBytes(LapsJson(account, password, updated) + "\0");

    /// <summary>
    /// One <c>msDS-ReplValueMetaData</c> value as Windows writes it: a NUL at the end, DNs unescaped (<c>&amp;</c> stays raw).
    /// <paramref name="deleted"/> null writes the 1601 "never".
    /// </summary>
    public static string LinkValueMetadataXml(
        string attribute,
        string objectDn,
        int version,
        DateTimeOffset changed,
        string? dsaDn,
        Guid? invocationId = null,
        DateTimeOffset? created = null,
        DateTimeOffset? deleted = null,
        string? data = null)
    {
        static string Time(DateTimeOffset? value) =>
            (value ?? new DateTimeOffset(1601, 1, 1, 0, 0, 0, TimeSpan.Zero)).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

        return "<DS_REPL_VALUE_META_DATA>\n"
            + $"\t<pszAttributeName>{attribute}</pszAttributeName>\n"
            + $"\t<pszObjectDn>{objectDn}</pszObjectDn>\n"
            + string.Create(CultureInfo.InvariantCulture, $"\t<cbData>{data?.Length ?? 0}</cbData>\n")
            + $"\t<pbData>{data}</pbData>\n"
            + $"\t<ftimeDeleted>{Time(deleted)}</ftimeDeleted>\n"
            + $"\t<ftimeCreated>{Time(created ?? changed)}</ftimeCreated>\n"
            + string.Create(CultureInfo.InvariantCulture, $"\t<dwVersion>{version}</dwVersion>\n")
            + $"\t<ftimeLastOriginatingChange>{Time(changed)}</ftimeLastOriginatingChange>\n"
            + $"\t<uuidLastOriginatingDsaInvocationID>{invocationId:D}</uuidLastOriginatingDsaInvocationID>\n"
            + "\t<usnOriginatingChange>41022</usnOriginatingChange>\n"
            + "\t<usnLocalChange>41022</usnLocalChange>\n"
            + $"\t<pszLastOriginatingDsaDN>{dsaDn}</pszLastOriginatingDsaDN>\n"
            + "</DS_REPL_VALUE_META_DATA>\n\0";
    }
}
