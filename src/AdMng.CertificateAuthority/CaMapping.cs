using System.Globalization;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority;

/// <summary>The constants of the late-bound CA interfaces (<c>certcli.h</c>, <c>certadm.h</c>, <c>certview.h</c>).</summary>
internal static class CaComConstants
{
    /// <summary><c>CR_IN_BASE64</c>: the request as base64 text (see <see cref="CaMapping.SubmitFlags"/>).</summary>
    public const int InBase64 = 0x1;

    /// <summary><c>CR_OUT_BASE64</c>: a certificate as base64 text without a header.</summary>
    public const int OutBase64 = 0x1;

    /// <summary><c>CR_PROP_CATYPE</c> of <c>ICertRequest2::GetCAProperty</c> – the cheap call that proves the CA answers.</summary>
    public const int PropCaType = 10;

    /// <summary><c>PROPTYPE_LONG</c>.</summary>
    public const int PropTypeLong = 1;

    /// <summary>The <c>Reason</c> of <c>ICertAdmin::RevokeCertificate</c> that takes a hold back (<c>MAXDWORD</c>; <c>certutil -revoke … unrevoke</c>).</summary>
    public const int ReasonUnrevoke = -1;

    /// <summary><c>CVRC_COLUMN_SCHEMA</c>: <c>GetColumnIndex</c> by the schema's column name.</summary>
    public const int ColumnSchema = 0;

    /// <summary><c>CV_OUT_BASE64</c>: a binary column as base64 text.</summary>
    public const int ViewOutBase64 = 0x1;

    /// <summary><c>CV_OUT_BINARY</c>: a long, date or string column as its value.</summary>
    public const int ViewOutBinary = 0x2;

    /// <summary><c>CVR_SEEK_EQ</c>.</summary>
    public const int SeekEqual = 0x1;

    /// <summary><c>CVR_SEEK_LT</c>.</summary>
    public const int SeekLess = 0x2;

    /// <summary><c>CVR_SEEK_LE</c>.</summary>
    public const int SeekLessOrEqual = 0x4;

    /// <summary><c>CVR_SEEK_GE</c>.</summary>
    public const int SeekGreaterOrEqual = 0x8;

    /// <summary><c>CVR_SORT_NONE</c>.</summary>
    public const int SortNone = 0;

    /// <summary>The end of <c>IEnumCERTVIEWROW::Next</c> and <c>IEnumCERTVIEWCOLUMN::Next</c>.</summary>
    public const int EndOfEnumeration = -1;

    /// <summary>The CA configuration entry of the enrollment-agent restrictions (a self-relative security descriptor).</summary>
    public const string EnrollmentAgentRightsEntry = "EnrollmentAgentRights";

    /// <summary>The largest batch a view read enumerates in one worker call.</summary>
    public const int MaxBatchSize = 10_000;
}

/// <summary>One <c>ICertView::SetRestriction</c>: column, seek operator, value. <see cref="ToString"/> prints no value.</summary>
/// <param name="Column">The column name (<see cref="CaColumns"/>).</param>
/// <param name="SeekOperator">The <c>CVR_SEEK_*</c> value.</param>
/// <param name="Value">An <see cref="int"/>, a <see cref="string"/> or a UTC <see cref="DateTime"/>.</param>
internal sealed record CaRestriction(string Column, int SeekOperator, object Value)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(CaRestriction)}({Column}, {SeekOperator})");
}

/// <summary>
/// The column, disposition and time mapping of the CA client (docs/dev/p-certificate-services.md 3.5): the restrictions of a
/// <see cref="CaViewQuery"/>, a view row's values → <see cref="CaRow"/>, the <c>CR_DISP_*</c> and roles values. Pure, tested on
/// every platform.
/// <para><b>Times.</b> The CA database stores UTC (<c>FILETIME</c>); <c>ICertView</c> returns it as an OLE <c>DATE</c> without a
/// zone and <c>ICertAdmin</c> takes one the same way, so a <see cref="DateTime"/> from or to the CA is UTC (the lab confirms, 3.9
/// item 5). An empty date (the OLE zero, 1899-12-30) is no date.</para>
/// <para><b>Serials and hashes.</b> The CA keeps serial numbers as lower-case hex and certificate hashes as hex pairs separated
/// by spaces; <see cref="CaRow"/> carries both as upper-case hex without spaces (as <c>CertificateSummary</c> does), and the
/// restrictions and actions send the serial the CA's way.</para>
/// </summary>
internal static class CaMapping
{
    private static readonly DateTime OleZero = new(1899, 12, 30, 0, 0, 0, DateTimeKind.Unspecified);

    /// <summary>
    /// The <c>Flags</c> of <c>ICertRequest::Submit</c>: <c>CR_IN_BASE64</c> with the format. Late binding passes a
    /// <c>BSTR</c> counted in UTF-16 characters, so a DER of odd length cannot travel as <c>CR_IN_BINARY</c> without losing its
    /// last byte (<c>certreq</c>'s native call allocates the <c>BSTR</c> by bytes); the base64 form is the same request.
    /// </summary>
    public static int SubmitFlags(CaRequestFormat format) => CaComConstants.InBase64 | (int)format;

    /// <summary>The attribute string of a submit: <c>Name:Value</c> lines separated by <c>\n</c>.</summary>
    /// <exception cref="ArgumentException">A name or value with a line break, or a name with a colon (it would inject another attribute).</exception>
    public static string AttributeString(IReadOnlyList<CaRequestAttribute> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        foreach (var attribute in attributes)
        {
            if (string.IsNullOrWhiteSpace(attribute.Name) || attribute.Name.AsSpan().IndexOfAny(":\r\n") >= 0
                || attribute.Value.AsSpan().IndexOfAny("\r\n") >= 0)
            {
                throw new ArgumentException("A request attribute has a line break or a colon in its name.", nameof(attributes));
            }
        }

        return string.Join("\n", attributes.Select(attribute => attribute.Name + ":" + attribute.Value));
    }

    /// <summary>A <c>CR_DISP_*</c> value; an unknown one is <see cref="CaSubmitDisposition.Error"/>.</summary>
    public static CaSubmitDisposition SubmitDisposition(int value) =>
        Enum.IsDefined((CaSubmitDisposition)value) ? (CaSubmitDisposition)value : CaSubmitDisposition.Error;

    /// <summary>The <c>CA_ACCESS_*</c> bits of <c>GetMyRoles</c> (unknown bits dropped).</summary>
    public static CaRoles Roles(int value) =>
        (CaRoles)value & (CaRoles.Administrator | CaRoles.Officer | CaRoles.Auditor | CaRoles.Operator | CaRoles.Read | CaRoles.Enroll);

    /// <summary>A <see cref="CaRevocationReason"/> as <c>RevokeCertificate</c> takes it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Not a reason the CA takes for a revocation.</exception>
    public static int RevocationReason(CaRevocationReason reason) =>
        Enum.IsDefined(reason) ? (int)reason : throw new ArgumentOutOfRangeException(nameof(reason));

    /// <summary>The OLE <c>DATE</c> of an effective time (UTC), or the OLE zero – "now" for <c>RevokeCertificate</c> and "the CA's
    /// period" for <c>PublishCRLs</c>.</summary>
    public static DateTime ToCaTime(DateTimeOffset? value) =>
        value is { } time ? DateTime.SpecifyKind(time.UtcDateTime, DateTimeKind.Unspecified) : OleZero;

    /// <summary>A date from the CA (UTC; an OLE <c>DATE</c>, a <see cref="DateTime"/> or a <see cref="double"/>), or null.</summary>
    public static DateTimeOffset? FromCaTime(object? value)
    {
        DateTime time;
        switch (value)
        {
            case DateTime dateTime:
                time = dateTime;
                break;
            case DateTimeOffset offset:
                return offset;
            case double oleDate when oleDate is > -657435.0 and < 2958466.0:
                time = DateTime.FromOADate(oleDate);
                break;
            default:
                return null;
        }

        return time <= OleZero ? null : new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Utc));
    }

    /// <summary>A serial number as the CA keeps and takes it: lower-case hex, no spaces.</summary>
    public static string SerialToCa(string serialNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serialNumber);
        return Hex(serialNumber, upper: false) ?? throw new ArgumentException("The serial number is not hexadecimal.", nameof(serialNumber));
    }

    /// <summary>A serial number or hash from the CA as <see cref="CaRow"/> carries it: upper-case hex, no spaces; null when it is no hex.</summary>
    public static string? HexFromCa(object? value) => value is string text ? Hex(text, upper: true) : null;

    /// <summary>The columns a query reads (<see cref="CaColumns.ViewColumns"/>, and the raw certificate on request).</summary>
    public static IReadOnlyList<string> Columns(CaViewQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return query.IncludeCertificate ? [.. CaColumns.ViewColumns, CaColumns.RawCertificate] : CaColumns.ViewColumns;
    }

    /// <summary>
    /// The <c>GetValue</c> flags of a column: base64 for the raw certificate (a binary <c>BSTR</c> through late binding loses an
    /// odd last byte, as with <see cref="SubmitFlags"/>), the value itself for the others.
    /// </summary>
    public static int ValueFlags(string column) =>
        string.Equals(column, CaColumns.RawCertificate, StringComparison.OrdinalIgnoreCase) ? CaComConstants.ViewOutBase64 : CaComConstants.ViewOutBinary;

    /// <summary>
    /// The restrictions of <paramref name="query"/>, the CA applies them (<c>SetRestriction</c>; all of them must hold): the view's
    /// dispositions (one value: equal; a range – <i>Nieudane</i> 30 and 31 – from and to; no view: none, every disposition), the
    /// template, the requester, the expiry and submission ranges (from inclusive, to exclusive), the request ID and the serial.
    /// </summary>
    public static IReadOnlyList<CaRestriction> Restrictions(CaViewQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var restrictions = new List<CaRestriction>();
        if (query.View is { } view)
        {
            var values = CaViews.Dispositions(view).Select(d => (int)d).Order().ToList();
            if (values.Count == 1)
            {
                restrictions.Add(new CaRestriction(CaColumns.Disposition, CaComConstants.SeekEqual, values[0]));
            }
            else
            {
                restrictions.Add(new CaRestriction(CaColumns.Disposition, CaComConstants.SeekGreaterOrEqual, values[0]));
                restrictions.Add(new CaRestriction(CaColumns.Disposition, CaComConstants.SeekLessOrEqual, values[^1]));
            }
        }

        if (query.RequestId is { } requestId)
        {
            restrictions.Add(new CaRestriction(CaColumns.RequestId, CaComConstants.SeekEqual, requestId));
        }

        if (query.SerialNumber is { } serial)
        {
            restrictions.Add(new CaRestriction(CaColumns.SerialNumber, CaComConstants.SeekEqual, SerialToCa(serial)));
        }

        if (query.RequesterName is { } requester)
        {
            restrictions.Add(new CaRestriction(CaColumns.RequesterName, CaComConstants.SeekEqual, requester));
        }

        if (query.Template is { } template)
        {
            restrictions.Add(new CaRestriction(CaColumns.CertificateTemplate, CaComConstants.SeekEqual, template));
        }

        AddRange(restrictions, CaColumns.NotAfter, query.NotAfterFrom, query.NotAfterTo);
        AddRange(restrictions, CaColumns.SubmittedWhen, query.SubmittedFrom, query.SubmittedTo);
        return restrictions;
    }

    /// <summary>
    /// A view row's values by column name → <see cref="CaRow"/>; null without a request ID or disposition. The revocation
    /// columns are kept only for a revoked row (the CA leaves them set after an unrevoke).
    /// </summary>
    public static CaRow? Row(IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (Int(values, CaColumns.RequestId) is not { } requestId || Int(values, CaColumns.Disposition) is not { } disposition)
        {
            return null;
        }

        var rowDisposition = (CaRowDisposition)disposition;
        var revoked = rowDisposition == CaRowDisposition.Revoked;
        return new CaRow(requestId, rowDisposition)
        {
            SubmittedWhen = FromCaTime(Get(values, CaColumns.SubmittedWhen)),
            ResolvedWhen = FromCaTime(Get(values, CaColumns.ResolvedWhen)),
            RequesterName = Text(values, CaColumns.RequesterName),
            CallerName = Text(values, CaColumns.CallerName),
            StatusCode = Int(values, CaColumns.StatusCode) ?? 0,
            DispositionMessage = Text(values, CaColumns.DispositionMessage),
            RevokedWhen = revoked ? FromCaTime(Get(values, CaColumns.RevokedWhen)) : null,
            RevokedEffectiveWhen = revoked ? FromCaTime(Get(values, CaColumns.RevokedEffectiveWhen)) : null,
            RevokedReason = revoked && Int(values, CaColumns.RevokedReason) is { } reason ? (CaRevocationReason)reason : null,
            SerialNumber = HexFromCa(Get(values, CaColumns.SerialNumber)),
            Template = Text(values, CaColumns.CertificateTemplate),
            NotBefore = FromCaTime(Get(values, CaColumns.NotBefore)),
            NotAfter = FromCaTime(Get(values, CaColumns.NotAfter)),
            CommonName = Text(values, CaColumns.CommonName),
            Email = Text(values, CaColumns.Email),
            CertificateHash = HexFromCa(Get(values, CaColumns.CertificateHash)),
            CertificateDer = Base64(Get(values, CaColumns.RawCertificate)),
        };
    }

    /// <summary>The bytes of a base64 answer (<c>CR_OUT_BASE64</c>, <c>CV_OUT_BASE64</c>: line breaks allowed), a byte array as it
    /// is, or null.</summary>
    public static byte[]? Base64(object? value)
    {
        switch (value)
        {
            case byte[] bytes:
                return bytes;
            case string text when !string.IsNullOrWhiteSpace(text):
                var compact = string.Concat(text.Where(c => !char.IsWhiteSpace(c)));
                var buffer = new byte[compact.Length * 3 / 4 + 3];
                return Convert.TryFromBase64String(compact, buffer, out var written) ? buffer[..written] : null;
            default:
                return null;
        }
    }

    private static void AddRange(List<CaRestriction> restrictions, string column, DateTimeOffset? from, DateTimeOffset? to)
    {
        if (from is { } start)
        {
            restrictions.Add(new CaRestriction(column, CaComConstants.SeekGreaterOrEqual, ToCaTime(start)));
        }

        if (to is { } end)
        {
            restrictions.Add(new CaRestriction(column, CaComConstants.SeekLess, ToCaTime(end)));
        }
    }

    private static object? Get(IReadOnlyDictionary<string, object?> values, string column) =>
        values.TryGetValue(column, out var value) && value is not DBNull ? value : null;

    private static string? Text(IReadOnlyDictionary<string, object?> values, string column) =>
        Get(values, column) is string { Length: > 0 } text ? text : null;

    private static int? Int(IReadOnlyDictionary<string, object?> values, string column) => Get(values, column) switch
    {
        int number => number,
        long number when number is >= int.MinValue and <= uint.MaxValue => unchecked((int)number),
        uint number => unchecked((int)number),
        short number => number,
        _ => null,
    };

    private static string? Hex(string text, bool upper)
    {
        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c))
            {
                continue;
            }

            if (!char.IsAsciiHexDigit(c))
            {
                return null;
            }

            builder.Append(upper ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
        }

        return builder.Length == 0 ? null : builder.ToString();
    }
}
