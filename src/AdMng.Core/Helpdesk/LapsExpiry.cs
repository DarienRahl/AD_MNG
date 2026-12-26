using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// "Expire now" of a LAPS password: the current time written to each expiry attribute the computer has, as operations of the
/// change plan (rule 5). The computer changes the password at its next policy processing.
/// </summary>
public static class LapsExpiry
{
    /// <summary>The expiry attributes the computer has: the ones "Expire now" writes and the ones it needs to be writable.</summary>
    public static IReadOnlyList<string> Attributes(LapsStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        var attributes = new List<string>(2);
        if (status.WindowsExpirationValue is not null)
        {
            attributes.Add(LapsAttributes.WindowsExpiration);
        }

        if (status.LegacyExpirationValue is not null)
        {
            attributes.Add(LapsAttributes.LegacyExpiration);
        }

        return attributes;
    }

    /// <summary>
    /// One <see cref="SetValuesOperation"/> per expiry attribute the computer has and <paramref name="canWrite"/> allows
    /// (all of them without it); empty when there is none.
    /// </summary>
    public static IReadOnlyList<BatchOperation> ExpireNow(LapsStatus status, DateTimeOffset now, Func<string, bool>? canWrite = null)
    {
        var value = AdConvert.ToFileTime(now).ToString(CultureInfo.InvariantCulture);
        return [.. Attributes(status).Where(a => canWrite?.Invoke(a) != false).Select(a => new SetValuesOperation(a, [value]))];
    }
}
