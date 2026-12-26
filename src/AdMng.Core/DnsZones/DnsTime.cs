namespace AdMng.Core.DnsZones;

/// <summary>The times of <c>MS-DNSP</c>: hours since 1601-01-01 UTC (time stamps) and FILETIME (tombstones).</summary>
internal static class DnsTime
{
    private static readonly DateTimeOffset Epoch = new(1601, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly long MaxFileTime = DateTime.MaxValue.ToFileTimeUtc();
    private static readonly uint MaxHours = (uint)(DateTimeOffset.MaxValue - Epoch).TotalHours;

    /// <summary>Null for 0 (no time) and for a number beyond the calendar.</summary>
    public static DateTimeOffset? FromHours(uint hours) => hours == 0 || hours > MaxHours ? null : Epoch.AddHours(hours);

    /// <summary>Null for 0, a negative number and a number beyond the calendar.</summary>
    public static DateTimeOffset? FromFileTime(long fileTime) =>
        fileTime <= 0 || fileTime > MaxFileTime ? null : new DateTimeOffset(DateTime.FromFileTimeUtc(fileTime));
}
