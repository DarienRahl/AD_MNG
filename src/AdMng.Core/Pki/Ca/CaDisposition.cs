namespace AdMng.Core.Pki.Ca;

/// <summary>The disposition a submission, retrieval or resubmission answers (<c>CR_DISP_*</c>, MS-WCCE 3.2.1.4.2.1).</summary>
public enum CaSubmitDisposition
{
    Incomplete = 0,
    Error = 1,
    Denied = 2,
    Issued = 3,
    IssuedOutOfBand = 4,

    /// <summary>Taken under submission: the request pends (CA certificate manager approval).</summary>
    UnderSubmission = 5,

    Revoked = 6,
}

/// <summary>The <c>Request.Disposition</c> column of the CA database (<c>DB_DISP_*</c>; the values <c>certutil -view</c> uses).</summary>
public enum CaRowDisposition
{
    Active = 8,
    Pending = 9,
    CaCertificate = 15,
    CaCertificateChain = 16,
    KraCertificate = 17,
    Issued = 20,
    Revoked = 21,
    Error = 30,
    Denied = 31,
}

/// <summary>The views of the page <i>W bazie urzędu</i> (docs/dev/p-certificate-services.md 3.5, <i>Views</i>).</summary>
public enum CaView
{
    /// <summary><i>Wystawione</i> – disposition 20.</summary>
    Issued,

    /// <summary><i>Oczekujące</i> – disposition 9.</summary>
    Pending,

    /// <summary><i>Nieudane</i> – dispositions 30 (error) and 31 (denied).</summary>
    Failed,

    /// <summary><i>Odwołane</i> – disposition 21.</summary>
    Revoked,
}

/// <summary>The reason of a revocation (RFC 5280 <c>CRLReason</c>; <c>Request.RevokedReason</c>; <c>certutil -revoke</c>).</summary>
public enum CaRevocationReason
{
    /// <summary><i>nieokreślony</i>.</summary>
    Unspecified = 0,

    /// <summary><i>naruszenie klucza</i>.</summary>
    KeyCompromise = 1,

    CaCompromise = 2,

    /// <summary><i>zmiana przynależności</i>.</summary>
    AffiliationChanged = 3,

    /// <summary><i>zastąpiony</i> – the re-issue of decision 7.</summary>
    Superseded = 4,

    /// <summary><i>zaprzestanie działalności</i>.</summary>
    CessationOfOperation = 5,

    /// <summary><i>wstrzymanie</i> – the only reversible reason (unrevoke).</summary>
    CertificateHold = 6,

    RemoveFromCrl = 8,
    PrivilegeWithdrawn = 9,
    AaCompromise = 10,
}

/// <summary>Which CRLs <c>ICertAdmin2::PublishCRLs</c> publishes (<c>CA_CRL_BASE</c>, <c>CA_CRL_DELTA</c>).</summary>
[Flags]
public enum CaCrlPublish
{
    None = 0,
    Base = 0x1,
    Delta = 0x2,
}

/// <summary>The dispositions of the views and the reasons the window offers (3.5). Pure.</summary>
public static class CaViews
{
    /// <summary>The revocation reasons offered by <i>Odwołaj…</i> (0, 1, 3, 4, 5, 6), in this order.</summary>
    public static IReadOnlyList<CaRevocationReason> OfferedReasons { get; } =
    [
        CaRevocationReason.Unspecified, CaRevocationReason.KeyCompromise, CaRevocationReason.AffiliationChanged,
        CaRevocationReason.Superseded, CaRevocationReason.CessationOfOperation, CaRevocationReason.CertificateHold,
    ];

    /// <summary>The <c>Request.Disposition</c> values of a view.</summary>
    public static IReadOnlyList<CaRowDisposition> Dispositions(CaView view) => view switch
    {
        CaView.Issued => [CaRowDisposition.Issued],
        CaView.Pending => [CaRowDisposition.Pending],
        CaView.Failed => [CaRowDisposition.Error, CaRowDisposition.Denied],
        CaView.Revoked => [CaRowDisposition.Revoked],
        _ => throw new ArgumentOutOfRangeException(nameof(view)),
    };
}
