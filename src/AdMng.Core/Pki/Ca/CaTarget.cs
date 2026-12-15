namespace AdMng.Core.Pki.Ca;

/// <summary>
/// The enterprise CA an operation goes to (docs/dev/p-certificate-services.md 3.3, 3.5): its host and CA name as the
/// configuration string <c>&lt;dNSHostName&gt;\&lt;CN of the enrollment service&gt;</c>, plus the enrollment service object it
/// came from. Two targets are equal when their configuration strings are (ordinal, case-insensitive). Rule 4: DCOM/RPC goes
/// only to the host of the CA the operator chose. <see cref="ToString"/> prints no name.
/// </summary>
/// <param name="HostName">The CA host's DNS name (<c>dNSHostName</c> of the enrollment service).</param>
/// <param name="CaName">The CA name (<c>cn</c> of the enrollment service).</param>
public sealed record CaTarget(string HostName, string CaName)
{
    /// <summary>The enrollment service's DN (the audit's object when no account is involved), null when not known.</summary>
    public string? EnrollmentServiceDn { get; init; }

    /// <summary>The enrollment service's objectGUID, null when not known.</summary>
    public Guid? ObjectGuid { get; init; }

    /// <summary><c>&lt;host&gt;\&lt;CA name&gt;</c> – the <c>-config</c> of <c>certutil</c> and the audit's <c>Server</c>.</summary>
    public string ConfigString => HostName + "\\" + CaName;

    /// <summary>The target of an enterprise CA of the snapshot; null when it has no host name.</summary>
    public static CaTarget? Of(PkiEnrollmentService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        return string.IsNullOrWhiteSpace(service.HostName)
            ? null
            : new CaTarget(service.HostName, service.Name) { EnrollmentServiceDn = service.Dn, ObjectGuid = service.ObjectGuid };
    }

    /// <summary>The same CA: the configuration strings are equal (ordinal, case-insensitive).</summary>
    public bool Equals(CaTarget? other) =>
        other is not null && string.Equals(ConfigString, other.ConfigString, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() => StringComparer.OrdinalIgnoreCase.GetHashCode(ConfigString);

    /// <summary>The GUID only (never the host or CA name).</summary>
    public override string ToString() => ObjectGuid is { } id ? $"{nameof(CaTarget)} {id:B}" : nameof(CaTarget);
}
