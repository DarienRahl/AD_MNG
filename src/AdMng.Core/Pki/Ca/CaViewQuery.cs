using System.Globalization;

namespace AdMng.Core.Pki.Ca;

/// <summary>The CA database column names the views read (MS-CSRA 3.1.1.4.4, <c>certutil -view</c>; 3.5 <i>Views</i>).</summary>
public static class CaColumns
{
    public const string RequestId = "Request.RequestID";
    public const string Disposition = "Request.Disposition";
    public const string SubmittedWhen = "Request.SubmittedWhen";
    public const string ResolvedWhen = "Request.ResolvedWhen";

    /// <summary>The person on EOBO (MS-WCCE 3.2.1.4.2.1.4.4).</summary>
    public const string RequesterName = "Request.RequesterName";

    /// <summary>The agent on EOBO.</summary>
    public const string CallerName = "Request.CallerName";

    public const string StatusCode = "Request.StatusCode";
    public const string DispositionMessage = "Request.DispositionMessage";
    public const string RevokedWhen = "Request.RevokedWhen";
    public const string RevokedEffectiveWhen = "Request.RevokedEffectiveWhen";
    public const string RevokedReason = "Request.RevokedReason";
    public const string SerialNumber = "SerialNumber";

    /// <summary>The template: its OID for a v2+ template, its name for a v1 template.</summary>
    public const string CertificateTemplate = "CertificateTemplate";

    public const string NotBefore = "NotBefore";
    public const string NotAfter = "NotAfter";
    public const string CommonName = "CommonName";
    public const string Email = "EMail";
    public const string CertificateHash = "CertificateHash";

    /// <summary>The raw certificate – read only for a row's details (<see cref="CaViewQuery.IncludeCertificate"/>).</summary>
    public const string RawCertificate = "RawCertificate";

    /// <summary>The columns of every view, in this order (without <see cref="RawCertificate"/>).</summary>
    public static IReadOnlyList<string> ViewColumns { get; } =
    [
        RequestId, Disposition, SubmittedWhen, ResolvedWhen, RequesterName, CallerName, StatusCode, DispositionMessage,
        RevokedWhen, RevokedEffectiveWhen, RevokedReason, SerialNumber, CertificateTemplate, NotBefore, NotAfter, CommonName,
        Email, CertificateHash,
    ];
}

/// <summary>
/// One read of a CA database view (3.5): the view and the filters the CA applies (<c>ICertView::SetRestriction</c>) – the
/// template, the requester (exact <c>DOMAIN\name</c>), a <c>NotAfter</c> range (<i>wygasa w ciągu N dni</i>), a
/// <c>SubmittedWhen</c> range, a request ID, a serial. Rows are streamed in batches of <see cref="BatchSize"/>.
/// <see cref="ToString"/> prints the view and which filters are set.
/// </summary>
/// <param name="View">
/// The view, or null for every disposition (no <c>Request.Disposition</c> restriction): the lookups that must find a row whatever
/// it became – a row read again by its ID after an action, <i>Sprawdź w bazie urzędu</i> by requester and time, a certificate by
/// its serial (the deferred revocation of a re-issue).
/// </param>
public sealed record CaViewQuery(CaView? View)
{
    /// <summary>The template's OID (v2+) or name (v1) as the <c>CertificateTemplate</c> column holds it.</summary>
    public string? Template { get; init; }

    /// <summary>The exact <c>Request.RequesterName</c> (<c>DOMAIN\sAMAccountName</c>).</summary>
    public string? RequesterName { get; init; }

    /// <summary><c>NotAfter</c> ≥ this.</summary>
    public DateTimeOffset? NotAfterFrom { get; init; }

    /// <summary><c>NotAfter</c> &lt; this.</summary>
    public DateTimeOffset? NotAfterTo { get; init; }

    /// <summary><c>Request.SubmittedWhen</c> ≥ this.</summary>
    public DateTimeOffset? SubmittedFrom { get; init; }

    /// <summary><c>Request.SubmittedWhen</c> &lt; this.</summary>
    public DateTimeOffset? SubmittedTo { get; init; }

    /// <summary>One request.</summary>
    public int? RequestId { get; init; }

    /// <summary>One certificate by its serial number (upper-case hex).</summary>
    public string? SerialNumber { get; init; }

    /// <summary>Read <see cref="CaColumns.RawCertificate"/> too (a row's details only).</summary>
    public bool IncludeCertificate { get; init; }

    /// <summary>Rows per batch (the client enumerates a batch on its worker, then yields it).</summary>
    public int BatchSize { get; init; } = 500;

    /// <summary>The view and which filters are set (never their values).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(CaViewQuery)}({View?.ToString() ?? "every disposition"}, template {Template is not null}, requester {RequesterName is not null}, expiry {NotAfterFrom is not null || NotAfterTo is not null}, submitted {SubmittedFrom is not null || SubmittedTo is not null}, id {RequestId is not null}, serial {SerialNumber is not null})");
}

/// <summary>
/// One row of a CA database view (3.5). Live from the CA, in memory only (rule 1). <see cref="ToString"/> prints the
/// disposition only.
/// </summary>
/// <param name="RequestId"><c>Request.RequestID</c>.</param>
/// <param name="Disposition"><c>Request.Disposition</c>.</param>
public sealed record CaRow(int RequestId, CaRowDisposition Disposition)
{
    public DateTimeOffset? SubmittedWhen { get; init; }
    public DateTimeOffset? ResolvedWhen { get; init; }

    /// <summary>The person on EOBO (<c>DOMAIN\name</c>).</summary>
    public string? RequesterName { get; init; }

    /// <summary>The agent on EOBO (<c>DOMAIN\name</c>).</summary>
    public string? CallerName { get; init; }

    public int StatusCode { get; init; }
    public string? DispositionMessage { get; init; }
    public DateTimeOffset? RevokedWhen { get; init; }
    public DateTimeOffset? RevokedEffectiveWhen { get; init; }
    public CaRevocationReason? RevokedReason { get; init; }

    /// <summary>The serial number, upper-case hex.</summary>
    public string? SerialNumber { get; init; }

    /// <summary>The <c>CertificateTemplate</c> column (OID of a v2+ template, name of a v1 template).</summary>
    public string? Template { get; init; }

    public DateTimeOffset? NotBefore { get; init; }
    public DateTimeOffset? NotAfter { get; init; }
    public string? CommonName { get; init; }
    public string? Email { get; init; }

    /// <summary>The certificate hash (SHA-1, upper-case hex without spaces).</summary>
    public string? CertificateHash { get; init; }

    /// <summary>The raw certificate (only with <see cref="CaViewQuery.IncludeCertificate"/>).</summary>
    public byte[]? CertificateDer { get; init; }

    /// <summary>The disposition only (never a name, serial or hash).</summary>
    public override string ToString() => $"{nameof(CaRow)}({Disposition})";
}

/// <summary>A row with the CA it was read from (the window lists several CAs; <i>Kontrole</i>). <see cref="ToString"/> prints the disposition only.</summary>
/// <param name="Ca">The CA.</param>
/// <param name="Row">The row.</param>
public sealed record CaDatabaseRow(CaTarget Ca, CaRow Row)
{
    /// <summary>The disposition only.</summary>
    public override string ToString() => $"{nameof(CaDatabaseRow)}({Row.Disposition})";
}
