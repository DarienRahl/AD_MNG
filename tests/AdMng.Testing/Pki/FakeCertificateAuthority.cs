using System.Formats.Asn1;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Testing.Pki;

/// <summary>
/// An in-memory <see cref="ICertificateAuthorityClient"/> (docs/dev/p-certificate-services.md 3.8, 3.9): per CA a database of
/// requests that issues real certificates signed by <see cref="PkiSamples.IssuingCa"/> (or another issuer with its key),
/// dispositions issued / pending / denied / error (per CA, per template), retrieve, the operator's roles, the
/// enrollment-agent restrictions (none, entries, not readable), <c>0x80094009</c> for chosen requesters, approve, deny, revoke,
/// unrevoke, CRL publication and streamed views; a call can be held to test cancellation (the CA still processes a held
/// submit when <see cref="FakeCaState.ProcessHeldSubmit"/> – <i>urząd mógł wystawić certyfikat</i>). Submissions in
/// <see cref="CaRequestFormat.Pkcs7"/> are parsed as the EOBO CMS of 3.3 (PKCS#10 in <i>id-data</i>, the signed
/// <c>RequesterName</c> pair, the signer certificate). Every call is recorded. Thread-safe.
/// </summary>
public sealed class FakeCertificateAuthority : ICertificateAuthorityClient
{
    private readonly Lock _gate = new();
    private readonly List<FakeCaCall> _calls = [];
    private readonly Dictionary<CaTarget, FakeCaState> _cas = [];

    /// <param name="time">The clock of the database (default: a manual clock at <see cref="PkiSamples.Now"/>).</param>
    public FakeCertificateAuthority(TimeProvider? time = null) => Time = time ?? new ManualTimeProvider(PkiSamples.Now);

    /// <summary>The clock.</summary>
    public TimeProvider Time { get; }

    /// <summary>What <see cref="GetAvailability"/> answers.</summary>
    public CaClientAvailability Availability { get; set; } = new(CaClientState.Available) { AccountName = @"CONTOSO\jan.kowalski" };

    /// <summary>CAs whose connect fails with this kind.</summary>
    public Dictionary<CaTarget, CaErrorKind> ConnectFailures { get; } = [];

    /// <summary>Every call (oldest first).</summary>
    public IReadOnlyList<FakeCaCall> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>The sessions opened and not disposed.</summary>
    public int OpenSessions { get; private set; }

    /// <summary>The CA of <paramref name="target"/>, created on first use (issuer <see cref="PkiSamples.IssuingCa"/>).</summary>
    public FakeCaState this[CaTarget target]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(target);
            lock (_gate)
            {
                if (!_cas.TryGetValue(target, out var state))
                {
                    state = new FakeCaState(this, target, PkiSamples.IssuingCa);
                    _cas.Add(target, state);
                }

                return state;
            }
        }
    }

    /// <summary>Adds a CA that issues with <paramref name="issuer"/> (with its private key).</summary>
    public FakeCaState Add(CaTarget target, X509Certificate2 issuer)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(issuer);
        lock (_gate)
        {
            var state = new FakeCaState(this, target, issuer);
            _cas[target] = state;
            return state;
        }
    }

    public CaClientAvailability GetAvailability(IDirectorySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Availability;
    }

    public Task<ICertificateAuthoritySession> ConnectAsync(CaTarget target, IDirectorySession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();
        Record(new FakeCaCall("Connect", target, session.Info.BoundIdentity));
        if (Availability.State != CaClientState.Available)
        {
            throw new CertificateAuthorityException(CaErrorKind.NotSupported);
        }

        if (ConnectFailures.TryGetValue(target, out var kind))
        {
            throw new CertificateAuthorityException(kind);
        }

        lock (_gate)
        {
            OpenSessions++;
        }

        return Task.FromResult<ICertificateAuthoritySession>(new FakeCaSession(this, this[target], session.Info.BoundIdentity));
    }

    internal void Record(FakeCaCall call)
    {
        lock (_gate)
        {
            _calls.Add(call);
        }
    }

    internal void Closed()
    {
        lock (_gate)
        {
            OpenSessions--;
        }
    }

    /// <summary>
    /// The parts of an EOBO CMS (3.3): the PKCS#10 of <i>id-data</i>, the <c>RequesterName</c> of the signed name-value pair and
    /// the first certificate of <c>certificates</c>; null for a malformed CMS. Public so that the tests read what the program sent.
    /// </summary>
    public static FakeCmsContent? ParseCms(ReadOnlySpan<byte> cms)
    {
        try
        {
            var reader = new AsnReader(cms.ToArray(), AsnEncodingRules.BER);
            var contentInfo = reader.ReadSequence();
            if (contentInfo.ReadObjectIdentifier() != "1.2.840.113549.1.7.2")
            {
                return null;
            }

            var signedData = contentInfo.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadSequence();
            signedData.ReadInteger();
            signedData.ReadSetOf();
            var encapsulated = signedData.ReadSequence();
            var contentType = encapsulated.ReadObjectIdentifier();
            var pkcs10 = encapsulated.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0)).ReadOctetString();
            byte[]? signer = null;
            if (signedData.HasData && signedData.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 0)))
            {
                var certificates = signedData.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific, 0));
                if (certificates.HasData)
                {
                    signer = certificates.ReadEncodedValue().ToArray();
                }
            }

            if (signedData.HasData && signedData.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 1)))
            {
                signedData.ReadEncodedValue();
            }

            string? requester = null;
            var signedAttributes = new List<string>();
            var signerInfos = signedData.ReadSetOf();
            if (signerInfos.HasData)
            {
                var signerInfo = signerInfos.ReadSequence();
                signerInfo.ReadInteger();
                signerInfo.ReadEncodedValue();
                signerInfo.ReadSequence();
                if (signerInfo.HasData && signerInfo.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 0)))
                {
                    var attributes = signerInfo.ReadSetOf(new Asn1Tag(TagClass.ContextSpecific, 0));
                    while (attributes.HasData)
                    {
                        var attribute = attributes.ReadSequence();
                        var oid = attribute.ReadObjectIdentifier();
                        signedAttributes.Add(oid);
                        var values = attribute.ReadSetOf();
                        while (oid == EoboRequestBuilder.EnrollmentNameValuePairOid && values.HasData)
                        {
                            var pair = values.ReadSequence();
                            var name = pair.ReadCharacterString(UniversalTagNumber.BMPString);
                            var value = pair.ReadCharacterString(UniversalTagNumber.BMPString);
                            if (name == EoboRequestBuilder.RequesterNameAttribute)
                            {
                                requester = value;
                            }
                        }
                    }
                }
            }

            return new FakeCmsContent(contentType, pkcs10, requester, signer, signedAttributes);
        }
        catch (AsnContentException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}

/// <summary>What <see cref="FakeCertificateAuthority.ParseCms"/> found in an EOBO CMS.</summary>
/// <param name="ContentType">The <c>eContentType</c> (<i>id-data</i> expected).</param>
/// <param name="Pkcs10">The encapsulated PKCS#10 DER.</param>
/// <param name="RequesterName">The <c>RequesterName</c> of the name-value pair (both BMPString), or null.</param>
/// <param name="SignerCertificate">The first certificate of <c>certificates</c>, or null.</param>
/// <param name="SignedAttributes">The OIDs of the signed attributes, in order.</param>
public sealed record FakeCmsContent(string ContentType, byte[] Pkcs10, string? RequesterName, byte[]? SignerCertificate, IReadOnlyList<string> SignedAttributes)
{
    public override string ToString() => $"{nameof(FakeCmsContent)}({SignedAttributes.Count} signed attributes)";
}

/// <summary>One recorded call: the operation, the CA, the caller and the argument (a request ID, serial or kind).</summary>
/// <param name="Operation">Connect, Roles, Submit, Retrieve, View, Restrictions, Approve, Deny, Revoke, Unrevoke, PublishCrl, Dispose.</param>
/// <param name="Ca">The CA.</param>
/// <param name="Caller">The session's bound identity.</param>
public sealed record FakeCaCall(string Operation, CaTarget Ca, string Caller)
{
    /// <summary>A request ID, serial, reason or CRL kind as text.</summary>
    public string? Argument { get; init; }

    public override string ToString() => $"{nameof(FakeCaCall)}({Operation})";
}

/// <summary>One request of a fake CA's database.</summary>
public sealed class FakeCaRecord
{
    internal FakeCaRecord(int requestId, CaRowDisposition disposition, DateTimeOffset submitted)
    {
        RequestId = requestId;
        Disposition = disposition;
        Submitted = submitted;
    }

    public int RequestId { get; }

    public CaRowDisposition Disposition { get; internal set; }

    public DateTimeOffset Submitted { get; }

    public DateTimeOffset? Resolved { get; internal set; }

    public string? RequesterName { get; init; }

    public string? CallerName { get; init; }

    /// <summary>The <c>CertificateTemplate</c> value: the template's OID (from the request's extension) or its <c>cn</c>.</summary>
    public string? Template { get; init; }

    /// <summary>The submitted request (PKCS#10 or CMS).</summary>
    public byte[]? Request { get; init; }

    public byte[]? CertificateDer { get; internal set; }

    public int StatusCode { get; internal set; }

    public string? DispositionMessage { get; internal set; }

    public DateTimeOffset? Revoked { get; internal set; }

    public DateTimeOffset? RevokedEffective { get; internal set; }

    public CaRevocationReason? RevokedReason { get; internal set; }

    public CertificateSummary? Certificate => CertificateDer is null ? null : CertificateSummary.Of(CertificateDer);

    internal CaRow ToRow(bool includeCertificate)
    {
        var summary = Certificate;
        return new CaRow(RequestId, Disposition)
        {
            SubmittedWhen = Submitted,
            ResolvedWhen = Resolved,
            RequesterName = RequesterName,
            CallerName = CallerName,
            StatusCode = StatusCode,
            DispositionMessage = DispositionMessage,
            RevokedWhen = Revoked,
            RevokedEffectiveWhen = RevokedEffective,
            RevokedReason = RevokedReason,
            SerialNumber = summary?.SerialNumber,
            Template = Template,
            NotBefore = summary?.NotBefore,
            NotAfter = summary?.NotAfter,
            CommonName = CommonNameOf(CertificateDer),
            Email = summary?.SanEmail.FirstOrDefault(),
            CertificateHash = summary?.Thumbprint,
            CertificateDer = includeCertificate ? CertificateDer : null,
        };
    }

    private static string? CommonNameOf(byte[]? der)
    {
        if (der is null)
        {
            return null;
        }

        using var certificate = X509CertificateLoader.LoadCertificate(der);
        return certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
    }

    public override string ToString() => $"{nameof(FakeCaRecord)}({Disposition})";
}

/// <summary>
/// One fake CA: its issuer, roles, restrictions, dispositions and database. Configure before the code under test runs; read
/// <see cref="Records"/> after.
/// </summary>
public sealed class FakeCaState
{
    private readonly FakeCertificateAuthority _owner;
    private readonly Lock _gate = new();
    private readonly List<FakeCaRecord> _records = [];
    private readonly List<CaCrlPublish> _crls = [];
    private int _nextRequestId = 1;
    private long _nextSerial = 0x5A00;

    internal FakeCaState(FakeCertificateAuthority owner, CaTarget target, X509Certificate2 issuer)
    {
        _owner = owner;
        Target = target;
        Issuer = issuer;
    }

    public CaTarget Target { get; }

    /// <summary>The CA certificate with its private key.</summary>
    public X509Certificate2 Issuer { get; }

    /// <summary>The operator's roles (default: every role).</summary>
    public CaRoles Roles { get; set; } = CaRoles.Administrator | CaRoles.Officer | CaRoles.Read | CaRoles.Enroll;

    /// <summary>The restrictions (default: none).</summary>
    public CaAgentRestrictions Restrictions { get; set; } = CaAgentRestrictions.None;

    /// <summary>The disposition of a new request (default: issued).</summary>
    public CaSubmitDisposition DefaultDisposition { get; set; } = CaSubmitDisposition.Issued;

    /// <summary>Dispositions by template <c>cn</c> (the attribute string) – e.g. a template with manager approval pends.</summary>
    public Dictionary<string, CaSubmitDisposition> TemplateDispositions { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Requesters (<c>DOMAIN\name</c>) the enrollment-agent restrictions refuse: denied with <c>0x80094009</c>.</summary>
    public HashSet<string> RestrictedRequesters { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The SIDs of requesters: the issued certificate gets the security extension (the CA's SID extension).</summary>
    public Dictionary<string, string> RequesterSids { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The validity of an issued certificate (capped at the issuer's <c>NotAfter</c>).</summary>
    public TimeSpan Validity { get; set; } = TimeSpan.FromDays(365);

    /// <summary>
    /// What an issued request is answered with (submit and retrieve) in place of its certificate: another certificate, or –
    /// empty – none at all. The database keeps the issued one.
    /// </summary>
    public byte[]? AnswerCertificate { get; set; }

    /// <summary>The next call (any operation) fails with this kind.</summary>
    public CaErrorKind? FailNext { get; set; }

    /// <summary>
    /// The failure of <see cref="FailNext"/> says the call was never sent (<see cref="CertificateAuthorityException.NotSent"/> – a
    /// time-out in the client's queue behind a hung call); the CA records nothing.
    /// </summary>
    public bool FailNextNotSent { get; set; }

    /// <summary>The next submit waits until its token is cancelled or <see cref="ReleaseHeldSubmit"/> lets it go on.</summary>
    public bool HoldNextSubmit { get; set; }

    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Lets a held submit go on as a normal submit – the executor's CA steps pass no token, so a Stop during a held submit is
    /// tested by stopping the run, then releasing the submit (the person in progress is finished, the next one is not started).
    /// </summary>
    public void ReleaseHeldSubmit() => _release.TrySetResult();

    internal Task Released => _release.Task;

    /// <summary>A held submit is processed by the CA all the same (recorded, issued) before the cancellation is reported.</summary>
    public bool ProcessHeldSubmit { get; set; }

    /// <summary>Completes when a submit started to wait (<see cref="HoldNextSubmit"/>).</summary>
    public TaskCompletionSource Held { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>The database (oldest first).</summary>
    public IReadOnlyList<FakeCaRecord> Records
    {
        get
        {
            lock (_gate)
            {
                return [.. _records];
            }
        }
    }

    /// <summary>The CRLs published (oldest first).</summary>
    public IReadOnlyList<CaCrlPublish> PublishedCrls
    {
        get
        {
            lock (_gate)
            {
                return [.. _crls];
            }
        }
    }

    /// <summary>Adds an issued certificate made elsewhere (by the old scripts, another operator) to the database.</summary>
    public FakeCaRecord AddIssued(byte[] certificateDer, string? requesterName, string? template, DateTimeOffset submitted, string? callerName = null)
    {
        ArgumentNullException.ThrowIfNull(certificateDer);
        lock (_gate)
        {
            var record = new FakeCaRecord(_nextRequestId++, CaRowDisposition.Issued, submitted)
            {
                RequesterName = requesterName,
                CallerName = callerName,
                Template = template,
            };
            record.CertificateDer = certificateDer;
            record.Resolved = submitted;
            _records.Add(record);
            return record;
        }
    }

    /// <summary>Adds a pending request (a PKCS#10) to the database.</summary>
    public FakeCaRecord AddPending(byte[] pkcs10, string? requesterName, string? template, DateTimeOffset submitted)
    {
        ArgumentNullException.ThrowIfNull(pkcs10);
        lock (_gate)
        {
            var record = new FakeCaRecord(_nextRequestId++, CaRowDisposition.Pending, submitted)
            {
                RequesterName = requesterName,
                Template = template,
                Request = pkcs10,
            };
            _records.Add(record);
            return record;
        }
    }

    internal DateTimeOffset Now => _owner.Time.GetUtcNow();

    internal void ThrowIfFailing()
    {
        if (FailNext is { } kind)
        {
            FailNext = null;
            var notSent = FailNextNotSent;
            FailNextNotSent = false;
            throw new CertificateAuthorityException(kind) { NotSent = notSent };
        }
    }

    internal void RequireRole(CaRoles role)
    {
        if ((Roles & role) != role)
        {
            throw new CertificateAuthorityException(role == CaRoles.Administrator ? CaErrorKind.AccessDenied : CaErrorKind.NotOfficer);
        }
    }

    internal CaSubmitResult Submit(CaSubmitRequest request, string caller)
    {
        byte[]? pkcs10;
        string? requester = null;
        if (request.Format == CaRequestFormat.Pkcs7)
        {
            var cms = FakeCertificateAuthority.ParseCms(request.Request);
            pkcs10 = cms?.Pkcs10;
            requester = cms?.RequesterName;
        }
        else
        {
            pkcs10 = request.Request;
        }

        var templateCn = request.Attributes.FirstOrDefault(a => string.Equals(a.Name, EoboRequestBuilder.CertificateTemplateAttribute, StringComparison.OrdinalIgnoreCase))?.Value;
        lock (_gate)
        {
            var record = new FakeCaRecord(_nextRequestId++, CaRowDisposition.Pending, Now)
            {
                RequesterName = requester ?? caller,
                CallerName = caller,
                Template = TemplateOid(pkcs10) ?? templateCn,
                Request = pkcs10,
            };
            _records.Add(record);
            if (pkcs10 is null)
            {
                return Resolve(record, CaRowDisposition.Error, CaStatusCodes.BadRequestStatus, "The request could not be parsed.");
            }

            if (requester is not null && RestrictedRequesters.Contains(requester))
            {
                return Resolve(record, CaRowDisposition.Denied, CaStatusCodes.RestrictedOfficer, "Restricted enrollment agent.");
            }

            var disposition = templateCn is not null && TemplateDispositions.TryGetValue(templateCn, out var byTemplate) ? byTemplate : DefaultDisposition;
            return disposition switch
            {
                CaSubmitDisposition.Issued or CaSubmitDisposition.IssuedOutOfBand => Answer(IssueLocked(record)),
                CaSubmitDisposition.UnderSubmission => new CaSubmitResult(CaSubmitDisposition.UnderSubmission, record.RequestId) { DispositionMessage = "Taken Under Submission" },
                CaSubmitDisposition.Denied => Resolve(record, CaRowDisposition.Denied, unchecked((int)0x80094014), "Denied by Policy Module"),
                _ => Resolve(record, CaRowDisposition.Error, unchecked((int)0x80094800), "Error"),
            };
        }
    }

    internal CaSubmitResult Retrieve(int requestId)
    {
        lock (_gate)
        {
            var record = Find(requestId);
            return Answer(Result(record));
        }
    }

    internal CaSubmitResult Approve(int requestId)
    {
        lock (_gate)
        {
            var record = Find(requestId);
            if (record.Disposition != CaRowDisposition.Pending)
            {
                throw new CertificateAuthorityException(CaErrorKind.CaError, CaStatusCodes.BadRequestStatus);
            }

            return IssueLocked(record);
        }
    }

    internal void Deny(int requestId)
    {
        lock (_gate)
        {
            var record = Find(requestId);
            if (record.Disposition != CaRowDisposition.Pending)
            {
                throw new CertificateAuthorityException(CaErrorKind.CaError, CaStatusCodes.BadRequestStatus);
            }

            Resolve(record, CaRowDisposition.Denied, 0, "Denied by the officer");
        }
    }

    internal void Revoke(string serialNumber, CaRevocationReason reason, DateTimeOffset? effectiveAt)
    {
        lock (_gate)
        {
            var record = FindBySerial(serialNumber);
            if (record.Disposition is not (CaRowDisposition.Issued or CaRowDisposition.Revoked)
                || (record.Disposition == CaRowDisposition.Revoked && record.RevokedReason != CaRevocationReason.CertificateHold))
            {
                throw new CertificateAuthorityException(CaErrorKind.CaError, CaStatusCodes.BadRequestStatus);
            }

            record.Disposition = CaRowDisposition.Revoked;
            record.Revoked = Now;
            record.RevokedEffective = effectiveAt ?? Now;
            record.RevokedReason = reason;
        }
    }

    internal void Unrevoke(string serialNumber)
    {
        lock (_gate)
        {
            var record = FindBySerial(serialNumber);
            if (record.Disposition != CaRowDisposition.Revoked || record.RevokedReason != CaRevocationReason.CertificateHold)
            {
                throw new CertificateAuthorityException(CaErrorKind.CaError, CaStatusCodes.BadRequestStatus);
            }

            record.Disposition = CaRowDisposition.Issued;
            record.Revoked = null;
            record.RevokedEffective = null;
            record.RevokedReason = null;
        }
    }

    internal void PublishCrl(CaCrlPublish kind)
    {
        lock (_gate)
        {
            _crls.Add(kind);
        }
    }

    internal IReadOnlyList<CaRow> Rows(CaViewQuery query)
    {
        var dispositions = query.View is { } view ? CaViews.Dispositions(view) : null;
        lock (_gate)
        {
            return [.. _records
                .Where(r => dispositions is null || dispositions.Contains(r.Disposition))
                .Where(r => query.RequestId is null || r.RequestId == query.RequestId)
                .Where(r => query.RequesterName is null || string.Equals(r.RequesterName, query.RequesterName, StringComparison.OrdinalIgnoreCase))
                .Where(r => query.Template is null || string.Equals(r.Template, query.Template, StringComparison.OrdinalIgnoreCase))
                .Where(r => query.SubmittedFrom is null || r.Submitted >= query.SubmittedFrom)
                .Where(r => query.SubmittedTo is null || r.Submitted < query.SubmittedTo)
                .Select(r => r.ToRow(query.IncludeCertificate))
                .Where(r => query.SerialNumber is null || string.Equals(r.SerialNumber, query.SerialNumber, StringComparison.OrdinalIgnoreCase))
                .Where(r => query.NotAfterFrom is null || r.NotAfter >= query.NotAfterFrom)
                .Where(r => query.NotAfterTo is null || r.NotAfter < query.NotAfterTo)];
        }
    }

    private CaSubmitResult Answer(CaSubmitResult result) => AnswerCertificate is { } other && result.IsIssued
        ? result with { CertificateDer = other.Length == 0 ? null : other }
        : result;

    private FakeCaRecord Find(int requestId) =>
        _records.FirstOrDefault(r => r.RequestId == requestId) ?? throw new CertificateAuthorityException(CaErrorKind.NotFound);

    private FakeCaRecord FindBySerial(string serialNumber) =>
        _records.FirstOrDefault(r => string.Equals(r.Certificate?.SerialNumber, serialNumber, StringComparison.OrdinalIgnoreCase))
        ?? throw new CertificateAuthorityException(CaErrorKind.NotFound);

    private CaSubmitResult Resolve(FakeCaRecord record, CaRowDisposition disposition, int statusCode, string message)
    {
        record.Disposition = disposition;
        record.Resolved = Now;
        record.StatusCode = statusCode;
        record.DispositionMessage = message;
        return Result(record);
    }

    private static CaSubmitResult Result(FakeCaRecord record) => record.Disposition switch
    {
        CaRowDisposition.Issued => new CaSubmitResult(CaSubmitDisposition.Issued, record.RequestId) { CertificateDer = record.CertificateDer, DispositionMessage = record.DispositionMessage },
        CaRowDisposition.Revoked => new CaSubmitResult(CaSubmitDisposition.Revoked, record.RequestId) { CertificateDer = record.CertificateDer },
        CaRowDisposition.Pending => new CaSubmitResult(CaSubmitDisposition.UnderSubmission, record.RequestId) { DispositionMessage = "Taken Under Submission" },
        CaRowDisposition.Denied => new CaSubmitResult(CaSubmitDisposition.Denied, record.RequestId) { StatusCode = record.StatusCode, DispositionMessage = record.DispositionMessage },
        _ => new CaSubmitResult(CaSubmitDisposition.Error, record.RequestId) { StatusCode = record.StatusCode, DispositionMessage = record.DispositionMessage },
    };

    /// <summary>Issues the record's PKCS#10 (the request's subject and extensions, signed by <see cref="Issuer"/>).</summary>
    private CaSubmitResult IssueLocked(FakeCaRecord record)
    {
        var request = CertificateRequest.LoadSigningRequest(
            record.Request ?? throw new CertificateAuthorityException(CaErrorKind.CaError),
            HashAlgorithmName.SHA256,
            CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromCertificate(Issuer, includeKeyIdentifier: true, includeIssuerAndSerial: false));
        if (record.RequesterName is { } requester && RequesterSids.TryGetValue(requester, out var sid))
        {
            request.CertificateExtensions.Add(new X509Extension("1.3.6.1.4.1.311.25.2", PkiSamples.SidExtension(sid), critical: false));
        }

        var notBefore = Now.AddMinutes(-10);
        var notAfter = Now + Validity;
        if (notAfter > Issuer.NotAfter)
        {
            notAfter = Issuer.NotAfter;
        }

        using var issuerKey = Issuer.GetRSAPrivateKey() ?? throw new InvalidOperationException("The fake CA's issuer has no RSA private key.");
        var serial = PkiSamples.Serial(Interlocked.Increment(ref _nextSerial));
        using var certificate = request.Create(Issuer.SubjectName, X509SignatureGenerator.CreateForRSA(issuerKey, RSASignaturePadding.Pkcs1), notBefore, notAfter, serial);
        record.CertificateDer = certificate.RawData;
        return Resolve(record, CaRowDisposition.Issued, 0, "Issued");
    }

    private static string? TemplateOid(byte[]? pkcs10)
    {
        if (pkcs10 is null)
        {
            return null;
        }

        try
        {
            var request = CertificateRequest.LoadSigningRequest(pkcs10, HashAlgorithmName.SHA256, CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions, RSASignaturePadding.Pkcs1);
            var extension = request.CertificateExtensions.FirstOrDefault(e => e.Oid?.Value == EoboRequestBuilder.TemplateInformationOid);
            return extension is null ? null : new AsnReader(extension.RawData, AsnEncodingRules.DER).ReadSequence().ReadObjectIdentifier();
        }
        catch (CryptographicException)
        {
            return null;
        }
        catch (AsnContentException)
        {
            return null;
        }
    }

    public override string ToString() => $"{nameof(FakeCaState)}({Records.Count} records)";
}

/// <summary>A session of <see cref="FakeCertificateAuthority"/>: every call recorded, roles enforced as the CA does.</summary>
internal sealed class FakeCaSession(FakeCertificateAuthority owner, FakeCaState state, string caller) : ICertificateAuthoritySession
{
    private int _disposed;

    public CaTarget Target => state.Target;

    public Task<CaRoles> GetMyRolesAsync(CancellationToken cancellationToken)
    {
        Begin("Roles", null, cancellationToken);
        return Task.FromResult(state.Roles);
    }

    public async Task<CaSubmitResult> SubmitAsync(CaSubmitRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        Begin("Submit", request.Format.ToString(), cancellationToken);
        if (state.HoldNextSubmit)
        {
            state.HoldNextSubmit = false;
            state.Held.TrySetResult();
            try
            {
                await state.Released.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (state.ProcessHeldSubmit)
            {
                state.Submit(request, caller);
                throw;
            }
        }

        return state.Submit(request, caller);
    }

    public Task<CaSubmitResult> RetrieveAsync(int requestId, CancellationToken cancellationToken)
    {
        Begin("Retrieve", requestId.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellationToken);
        return Task.FromResult(state.Retrieve(requestId));
    }

    public async IAsyncEnumerable<IReadOnlyList<CaRow>> ReadViewAsync(CaViewQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        Begin("View", query.View?.ToString() ?? "All", cancellationToken);
        if (!CaPermissions.CanReadDatabase(state.Roles))
        {
            throw new CertificateAuthorityException(CaErrorKind.AccessDenied);
        }

        var rows = state.Rows(query);
        for (var i = 0; i < rows.Count; i += Math.Max(1, query.BatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            yield return [.. rows.Skip(i).Take(Math.Max(1, query.BatchSize))];
        }
    }

    public Task<CaAgentRestrictions> GetEnrollmentAgentRestrictionsAsync(CancellationToken cancellationToken)
    {
        Begin("Restrictions", null, cancellationToken);
        return Task.FromResult(state.Restrictions);
    }

    public Task<CaSubmitResult> ApproveAsync(int requestId, CancellationToken cancellationToken)
    {
        Begin("Approve", requestId.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellationToken);
        state.RequireRole(CaRoles.Officer);
        return Task.FromResult(state.Approve(requestId));
    }

    public Task DenyAsync(int requestId, CancellationToken cancellationToken)
    {
        Begin("Deny", requestId.ToString(System.Globalization.CultureInfo.InvariantCulture), cancellationToken);
        state.RequireRole(CaRoles.Officer);
        state.Deny(requestId);
        return Task.CompletedTask;
    }

    public Task RevokeAsync(string serialNumber, CaRevocationReason reason, DateTimeOffset? effectiveAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serialNumber);
        Begin("Revoke", serialNumber + " " + reason, cancellationToken);
        state.RequireRole(CaRoles.Officer);
        state.Revoke(serialNumber, reason, effectiveAt);
        return Task.CompletedTask;
    }

    public Task UnrevokeAsync(string serialNumber, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serialNumber);
        Begin("Unrevoke", serialNumber, cancellationToken);
        state.RequireRole(CaRoles.Officer);
        state.Unrevoke(serialNumber);
        return Task.CompletedTask;
    }

    public Task PublishCrlAsync(CaCrlPublish kind, CancellationToken cancellationToken)
    {
        Begin("PublishCrl", kind.ToString(), cancellationToken);
        state.RequireRole(CaRoles.Administrator);
        state.PublishCrl(kind);
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            owner.Record(new FakeCaCall("Dispose", state.Target, caller));
            owner.Closed();
        }

        return ValueTask.CompletedTask;
    }

    private void Begin(string operation, string? argument, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        owner.Record(new FakeCaCall(operation, state.Target, caller) { Argument = argument });
        cancellationToken.ThrowIfCancellationRequested();
        state.ThrowIfFailing();
    }

    public override string ToString() => nameof(FakeCaSession);
}

/// <summary>Helpers for tests that read issued certificates' serials.</summary>
public static class FakeCertificateAuthorityExtensions
{
    /// <summary>The serial number of a DER certificate as the CA database shows it (upper-case hex).</summary>
    public static string SerialOf(byte[] certificateDer)
    {
        ArgumentNullException.ThrowIfNull(certificateDer);
        return CertificateSummary.Of(certificateDer)?.SerialNumber ?? throw new ArgumentException("Not a certificate.", nameof(certificateDer));
    }
}
