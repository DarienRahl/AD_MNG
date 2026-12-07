namespace AdMng.Watchdog.Contracts.Configuration;

public sealed record GeneralSettings
{
    /// <summary>The installation's name in notifications and the status line. A stored configuration keeps its value: one
    /// saved before 0.18.0 says "AD Watchdog" (docs/dev/rename-sternik-ad.md, RN-D10).</summary>
    public string InstanceName { get; init; } = "Sternik Watchdog";
    public string Language { get; init; } = "pl";                 // notifications: "pl" | "en"
    /// <summary>IANA or Windows id, resolved by TimeZoneResolver (works on NLS-mode hosts such as Windows Server 2019).</summary>
    public string TimeZone { get; init; } = "Europe/Warsaw";
    public string? PublicBaseUrl { get; init; }                   // https://admng-wd.contoso.com:8443 – links; null = no links
    /// <summary>Rollout mode length after the baseline (12.5); 0 = off.</summary>
    public int RolloutDays { get; init; } = 7;
    /// <summary>Set by an admin to end rollout mode early.</summary>
    public bool RolloutEnded { get; init; }
}
