using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace AdMng.CertificateAuthority.Tests.FakeCertSrv;

// A CLR fake of certcli / certadm (CertificateAuthority.Request, .Admin, .View and the view's enumerations). The client binds late
// ('dynamic'), so public classes with the COM member names stand in for the COM objects, as the Outlook tests do. Every call is
// written to the server's log with the thread it ran on, the objects handed out and released are recorded, any member can be made
// to throw a COMException with an HRESULT, and any member can be made to hang until the test releases it.

/// <summary>One row of the fake CA database (what <c>ICertView</c> and the request and admin objects see).</summary>
public sealed class FakeDbRecord
{
    public int RequestId { get; init; }

    /// <summary><c>DB_DISP_*</c>.</summary>
    public int Disposition { get; set; }

    public DateTime? Submitted { get; init; }
    public DateTime? Resolved { get; set; }
    public string? RequesterName { get; init; }
    public string? CallerName { get; init; }
    public int StatusCode { get; set; }
    public string? Message { get; set; }
    public DateTime? RevokedWhen { get; set; }
    public DateTime? RevokedEffective { get; set; }
    public int? RevokedReason { get; set; }

    /// <summary>Lower-case hex, as the CA keeps it.</summary>
    public string? Serial { get; set; }

    public string? Template { get; init; }
    public DateTime? NotBefore { get; set; }
    public DateTime? NotAfter { get; set; }
    public string? CommonName { get; init; }
    public string? Email { get; init; }

    /// <summary>Hex pairs separated by spaces, as the CA shows it.</summary>
    public string? Hash { get; set; }

    public byte[]? Der { get; set; }

    /// <summary>The value of a schema column (null: empty).</summary>
    public object? Value(string column) => column switch
    {
        "Request.RequestID" => RequestId,
        "Request.Disposition" => Disposition,
        "Request.SubmittedWhen" => Submitted,
        "Request.ResolvedWhen" => Resolved,
        "Request.RequesterName" => RequesterName,
        "Request.CallerName" => CallerName,
        "Request.StatusCode" => StatusCode,
        "Request.DispositionMessage" => Message,
        "Request.RevokedWhen" => RevokedWhen,
        "Request.RevokedEffectiveWhen" => RevokedEffective,
        "Request.RevokedReason" => RevokedReason,
        "SerialNumber" => Serial,
        "CertificateTemplate" => Template,
        "NotBefore" => NotBefore,
        "NotAfter" => NotAfter,
        "CommonName" => CommonName,
        "EMail" => Email,
        "CertificateHash" => Hash,
        "RawCertificate" => Der,
        _ => throw new ArgumentException("Unknown column.", nameof(column)),
    };

    public override string ToString() => $"{nameof(FakeDbRecord)}({Disposition})";
}

/// <summary>A call the fake hangs in until <see cref="Release"/>.</summary>
public sealed class FakeHang
{
    private readonly ManualResetEventSlim _released = new();

    /// <summary>Completes when the call entered the fake (on the client's worker).</summary>
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Release() => _released.Set();

    internal void Wait()
    {
        Entered.TrySetResult();
        // A safety bound: a test that forgets to release never hangs the run.
        _released.Wait(TimeSpan.FromSeconds(30));
    }

    public override string ToString() => nameof(FakeHang);
}

/// <summary>
/// The fake CA behind the fake objects: its database, the operator's roles, the answer of a submit, the enrollment-agent
/// restrictions entry, and the log of calls, threads and released objects.
/// </summary>
public sealed class FakeCertServer
{
    private readonly Lock _gate = new();
    private readonly List<string> _calls = [];
    private readonly List<int> _threads = [];
    private readonly List<object> _handedOut = [];
    private readonly List<object> _released = [];
    private readonly Dictionary<string, Queue<Exception>> _failures = new(StringComparer.Ordinal);
    private readonly Dictionary<string, FakeHang> _hangs = new(StringComparer.Ordinal);
    private int _nextRequestId = 1;
    private int _nextSerial = 0x1000;

    /// <summary>The configuration string every call must carry.</summary>
    public string Config { get; init; } = @"ca01.contoso.test\Contoso Issuing CA";

    /// <summary><c>GetMyRoles</c>: Administrator | Officer | Read | Enroll by default.</summary>
    public int Roles { get; set; } = 0x303;

    /// <summary>The <c>CR_DISP_*</c> of a submit (5: taken under submission, as a standalone CA does).</summary>
    public int SubmitDisposition { get; set; } = 5;

    /// <summary>The status a denied or failed submit reports.</summary>
    public int SubmitStatus { get; set; } = unchecked((int)0x80094014);

    /// <summary>The value of the <c>EnrollmentAgentRights</c> entry; null: the entry does not exist.</summary>
    public object? AgentRights { get; set; }

    /// <summary>The DER every issued certificate gets (odd length on purpose: the base64 path must keep the last byte).</summary>
    public byte[] IssuedDer { get; set; } = [.. Enumerable.Range(0, 301).Select(i => (byte)(i * 7))];

    /// <summary><c>GetCertificate</c> throws (the certificate did not come back with the answer).</summary>
    public bool CertificateUnavailable { get; set; }

    public List<FakeDbRecord> Records { get; } = [];

    /// <summary>The submitted requests (decoded) with their flags and attribute strings.</summary>
    public List<(int Flags, byte[] Request, string Attributes)> Submitted { get; } = [];

    /// <summary>Every <c>RevokeCertificate</c> as sent: serial, reason, date.</summary>
    public List<(string Serial, int Reason, DateTime Date)> Revocations { get; } = [];

    /// <summary>Every <c>PublishCRLs</c> as sent: date, flags.</summary>
    public List<(DateTime Date, int Flags)> Publications { get; } = [];

    /// <summary>The views opened: result columns, restrictions (column, seek, sort, value).</summary>
    public List<FakeCertView> Views { get; } = [];

    public IReadOnlyList<string> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    public IReadOnlyList<int> Threads
    {
        get
        {
            lock (_gate)
            {
                return [.. _threads];
            }
        }
    }

    public IReadOnlyList<object> HandedOut
    {
        get
        {
            lock (_gate)
            {
                return [.. _handedOut];
            }
        }
    }

    public IReadOnlyList<object> Released
    {
        get
        {
            lock (_gate)
            {
                return [.. _released];
            }
        }
    }

    /// <summary>The managed thread ids objects were released on.</summary>
    public List<int> ReleaseThreads { get; } = [];

    /// <summary>The calls of <paramref name="member"/> ("Admin.GetMyRoles", …).</summary>
    public int CountOf(string member) => Calls.Count(call => call == member);

    /// <summary>How many objects of <typeparamref name="T"/> were handed out and not released.</summary>
    public int Outstanding<T>()
    {
        lock (_gate)
        {
            return _handedOut.Count(value => value is T) - _released.Count(value => value is T);
        }
    }

    /// <summary>Makes the next call of <paramref name="member"/> throw a COMException with <paramref name="hresult"/>.</summary>
    public void Fail(string member, int hresult, int times = 1)
    {
        lock (_gate)
        {
            if (!_failures.TryGetValue(member, out var queue))
            {
                _failures[member] = queue = new Queue<Exception>();
            }

            for (var i = 0; i < times; i++)
            {
                queue.Enqueue(new COMException("The fake CA failed.", hresult));
            }
        }
    }

    /// <summary>Makes the next call of <paramref name="member"/> throw <paramref name="exception"/>.</summary>
    public void Fail(string member, Exception exception)
    {
        lock (_gate)
        {
            if (!_failures.TryGetValue(member, out var queue))
            {
                _failures[member] = queue = new Queue<Exception>();
            }

            queue.Enqueue(exception);
        }
    }

    /// <summary>Makes the next call of <paramref name="member"/> hang until the returned hang is released.</summary>
    public FakeHang Hang(string member)
    {
        var hang = new FakeHang();
        lock (_gate)
        {
            _hangs[member] = hang;
        }

        return hang;
    }

    /// <summary>The releaser the client gets (records the object and the thread).</summary>
    public void Release(object value)
    {
        lock (_gate)
        {
            _released.Add(value);
            ReleaseThreads.Add(Environment.CurrentManagedThreadId);
        }
    }

    /// <summary>An issued row (serial lower-case, hash with spaces) as the CA keeps it.</summary>
    public FakeDbRecord AddIssued(string requester, DateTime submitted, string? template = "1.3.6.1.4.1.311.21.8.1.2", DateTime? notAfter = null)
    {
        lock (_gate)
        {
            var serial = (_nextSerial++).ToString("x8", CultureInfo.InvariantCulture);
            var record = new FakeDbRecord
            {
                RequestId = _nextRequestId++,
                Disposition = 20,
                Submitted = submitted,
                Resolved = submitted.AddMinutes(1),
                RequesterName = requester,
                CallerName = requester,
                Message = "Issued",
                Serial = "61" + serial,
                Template = template,
                NotBefore = submitted,
                NotAfter = notAfter ?? submitted.AddYears(1),
                CommonName = "Łucja Żółć",
                Email = "lucja.zolc@contoso.test",
                Hash = "ab cd ef 01 23",
                Der = IssuedDer,
            };
            Records.Add(record);
            return record;
        }
    }

    /// <summary>A pending row.</summary>
    public FakeDbRecord AddPending(string requester, DateTime submitted)
    {
        lock (_gate)
        {
            var record = new FakeDbRecord
            {
                RequestId = _nextRequestId++,
                Disposition = 9,
                Submitted = submitted,
                RequesterName = requester,
                CallerName = requester,
                Message = "Taken Under Submission",
            };
            Records.Add(record);
            return record;
        }
    }

    public override string ToString() => $"{nameof(FakeCertServer)}({Records.Count} records)";

    internal T Handed<T>(T value)
        where T : notnull
    {
        lock (_gate)
        {
            _handedOut.Add(value);
        }

        return value;
    }

    /// <summary>Records the call, then fails or hangs it as scripted.</summary>
    internal void Enter(string member, string? config = null)
    {
        FakeHang? hang;
        Exception? failure = null;
        lock (_gate)
        {
            _calls.Add(member);
            _threads.Add(Environment.CurrentManagedThreadId);
            // A hang first, then the answer (or the failure) – the late result the client drops.
            _hangs.Remove(member, out hang);
            if (_failures.TryGetValue(member, out var queue) && queue.Count > 0)
            {
                failure = queue.Dequeue();
            }
        }

        if (config is not null && config != Config)
        {
            throw new COMException("Wrong configuration string.", unchecked((int)0x80070057));
        }

        hang?.Wait();
        if (failure is not null)
        {
            throw failure;
        }
    }

    internal FakeDbRecord Find(int requestId)
    {
        lock (_gate)
        {
            return Records.FirstOrDefault(r => r.RequestId == requestId)
                ?? throw new COMException("No such request.", unchecked((int)0x80094002));
        }
    }

    internal FakeDbRecord FindSerial(string serial)
    {
        lock (_gate)
        {
            // Exact (case-sensitive) match on the CA's lower-case form: the client must send the serial the CA's way.
            return Records.FirstOrDefault(r => r.Serial == serial)
                ?? throw new COMException("No such certificate.", unchecked((int)0x80070002));
        }
    }

    internal FakeDbRecord NewRequest(string requester)
    {
        lock (_gate)
        {
            var record = new FakeDbRecord
            {
                RequestId = _nextRequestId++,
                Disposition = 9,
                Submitted = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Unspecified),
                RequesterName = requester,
                CallerName = requester,
            };
            Records.Add(record);
            return record;
        }
    }

    internal void Issue(FakeDbRecord record)
    {
        record.Disposition = 20;
        record.Serial ??= "61" + (_nextSerial++).ToString("x8", CultureInfo.InvariantCulture);
        record.Der = IssuedDer;
        record.Message = "Issued";
        record.StatusCode = 0;
        record.Hash = "ab cd ef";
        record.Resolved = new DateTime(2026, 12, 15, 10, 5, 0, DateTimeKind.Unspecified);
    }
}

/// <summary><c>CertificateAuthority.Request</c> (<c>ICertRequest3</c>).</summary>
public sealed class FakeCertRequest(FakeCertServer server)
{
    private FakeDbRecord? _last;

    public object GetCAProperty(string config, int propId, int propIndex, int propType, int flags)
    {
        server.Enter("Request.GetCAProperty", config);
        return propId == 10 && propType == 1 ? 3 : throw new COMException("Unknown property.", unchecked((int)0x80070057));
    }

    public int Submit(int flags, string request, string attributes, string config)
    {
        server.Enter("Request.Submit", config);
        if ((flags & 0xFF) != 0x1)
        {
            throw new COMException("Only base64 requests in this fake.", unchecked((int)0x80070057));
        }

        server.Submitted.Add((flags, Convert.FromBase64String(request), attributes));
        _last = server.NewRequest(@"CONTOSO\operator");
        switch (server.SubmitDisposition)
        {
            case 3:
                server.Issue(_last);
                break;
            case 2:
                _last.Disposition = 31;
                _last.StatusCode = server.SubmitStatus;
                _last.Message = "Denied by Policy Module";
                break;
            case 1:
                _last.Disposition = 30;
                _last.StatusCode = server.SubmitStatus;
                _last.Message = "Error";
                break;
            default:
                _last.Message = "Taken Under Submission";
                break;
        }

        return Disposition(_last);
    }

    public int RetrievePending(int requestId, string config)
    {
        server.Enter("Request.RetrievePending", config);
        _last = server.Find(requestId);
        return Disposition(_last);
    }

    public int GetLastStatus()
    {
        server.Enter("Request.GetLastStatus");
        return _last?.StatusCode ?? 0;
    }

    public int GetRequestId()
    {
        server.Enter("Request.GetRequestId");
        return _last?.RequestId ?? 0;
    }

    public string GetDispositionMessage()
    {
        server.Enter("Request.GetDispositionMessage");
        return _last?.Message ?? string.Empty;
    }

    public string GetCertificate(int flags)
    {
        server.Enter("Request.GetCertificate");
        if (flags != 0x1 || server.CertificateUnavailable || _last?.Der is not { } der)
        {
            throw new COMException("No certificate.", unchecked((int)0x80094004));
        }

        // CR_OUT_BASE64 as certcli writes it: 64-character lines ended by CRLF.
        return string.Concat(Convert.ToBase64String(der).Chunk(64).Select(line => new string(line) + "\r\n"));
    }

    public override string ToString() => nameof(FakeCertRequest);

    private static int Disposition(FakeDbRecord record) => record.Disposition switch
    {
        20 => 3,
        21 => 6,
        9 => 5,
        31 => 2,
        _ => 1,
    };
}

/// <summary><c>CertificateAuthority.Admin</c> (<c>ICertAdmin2</c>).</summary>
public sealed class FakeCertAdmin(FakeCertServer server)
{
    public int GetMyRoles(string config)
    {
        server.Enter("Admin.GetMyRoles", config);
        return server.Roles;
    }

    public int ResubmitRequest(string config, int requestId)
    {
        server.Enter("Admin.ResubmitRequest", config);
        var record = server.Find(requestId);
        if (record.Disposition != 9)
        {
            throw new COMException("Bad request status.", unchecked((int)0x80094003));
        }

        server.Issue(record);
        return 3;
    }

    public void DenyRequest(string config, int requestId)
    {
        server.Enter("Admin.DenyRequest", config);
        var record = server.Find(requestId);
        if (record.Disposition != 9)
        {
            throw new COMException("Bad request status.", unchecked((int)0x80094003));
        }

        record.Disposition = 31;
        record.Message = "Denied by the officer";
    }

    public void RevokeCertificate(string config, string serialNumber, int reason, DateTime date)
    {
        server.Enter("Admin.RevokeCertificate", config);
        server.Revocations.Add((serialNumber, reason, date));
        var record = server.FindSerial(serialNumber);
        if (reason == -1)
        {
            if (record.Disposition != 21 || record.RevokedReason != 6)
            {
                throw new COMException("Bad request status.", unchecked((int)0x80094003));
            }

            record.Disposition = 20;
            return;
        }

        record.Disposition = 21;
        record.RevokedReason = reason;
        record.RevokedWhen = new DateTime(2026, 12, 15, 11, 0, 0, DateTimeKind.Unspecified);
        record.RevokedEffective = date == new DateTime(1899, 12, 30) ? record.RevokedWhen : date;
    }

    public void PublishCRLs(string config, DateTime date, int flags)
    {
        server.Enter("Admin.PublishCRLs", config);
        server.Publications.Add((date, flags));
    }

    public object GetConfigEntry(string config, string nodePath, string entryName)
    {
        server.Enter("Admin.GetConfigEntry", config);
        if (nodePath.Length != 0 || entryName != "EnrollmentAgentRights")
        {
            throw new COMException("Unknown entry.", unchecked((int)0x80070057));
        }

        return server.AgentRights ?? throw new COMException("No such entry.", unchecked((int)0x80070002));
    }

    public override string ToString() => nameof(FakeCertAdmin);
}

/// <summary><c>CertificateAuthority.View</c> (<c>ICertView2</c>).</summary>
public sealed class FakeCertView(FakeCertServer server)
{
    /// <summary>The schema's columns in the fake's order (the index <c>GetColumnIndex</c> answers).</summary>
    public static readonly IReadOnlyList<string> Schema =
    [
        "Request.RequestID", "Request.Disposition", "Request.SubmittedWhen", "Request.ResolvedWhen", "Request.RequesterName",
        "Request.CallerName", "Request.StatusCode", "Request.DispositionMessage", "Request.RevokedWhen", "Request.RevokedEffectiveWhen",
        "Request.RevokedReason", "SerialNumber", "CertificateTemplate", "NotBefore", "NotAfter", "CommonName", "EMail",
        "CertificateHash", "RawCertificate",
    ];

    public string? Connection { get; private set; }

    public int ResultColumnCount { get; private set; }

    public List<string> ResultColumns { get; } = [];

    public List<(string Column, int Seek, int Sort, object Value)> Restrictions { get; } = [];

    public void OpenConnection(string config)
    {
        server.Enter("View.OpenConnection", config);
        Connection = config;
        server.Views.Add(this);
    }

    public void SetResultColumnCount(int count)
    {
        server.Enter("View.SetResultColumnCount");
        ResultColumnCount = count;
    }

    public int GetColumnIndex(int resultColumn, string name)
    {
        server.Enter("View.GetColumnIndex");
        var index = Schema.ToList().FindIndex(column => string.Equals(column, name, StringComparison.OrdinalIgnoreCase));
        return resultColumn == 0 && index >= 0 ? index : throw new COMException("Unknown column.", unchecked((int)0x80070057));
    }

    public void SetResultColumn(int index)
    {
        server.Enter("View.SetResultColumn");
        ResultColumns.Add(Schema[index]);
    }

    public void SetRestriction(int index, int seekOperator, int sortOrder, object value)
    {
        server.Enter("View.SetRestriction");
        Restrictions.Add((Schema[index], seekOperator, sortOrder, value));
    }

    public object OpenView()
    {
        server.Enter("View.OpenView");
        if (ResultColumns.Count != ResultColumnCount)
        {
            throw new COMException("Result columns missing.", unchecked((int)0x8000FFFF));
        }

        var rows = server.Records.Where(Matches).ToList();
        return server.Handed(new FakeViewRows(server, rows, ResultColumns));
    }

    public override string ToString() => nameof(FakeCertView);

    private bool Matches(FakeDbRecord record) => Restrictions.All(restriction =>
    {
        var value = record.Value(restriction.Column);
        if (value is null)
        {
            return false;
        }

        var comparison = value switch
        {
            int number => number.CompareTo(Convert.ToInt32(restriction.Value, CultureInfo.InvariantCulture)),
            DateTime time => time.CompareTo((DateTime)restriction.Value),
            string text => string.CompareOrdinal(text, (string)restriction.Value),
            _ => throw new COMException("Bad restriction.", unchecked((int)0x80070057)),
        };
        return restriction.Seek switch
        {
            0x1 => comparison == 0,
            0x2 => comparison < 0,
            0x4 => comparison <= 0,
            0x8 => comparison >= 0,
            0x10 => comparison > 0,
            _ => throw new COMException("Bad seek operator.", unchecked((int)0x80070057)),
        };
    });
}

/// <summary><c>IEnumCERTVIEWROW</c>.</summary>
public sealed class FakeViewRows(FakeCertServer server, IReadOnlyList<FakeDbRecord> rows, IReadOnlyList<string> columns)
{
    private int _index = -1;

    public int Next()
    {
        server.Enter("Rows.Next");
        _index++;
        return _index < rows.Count ? _index + 1 : -1;
    }

    public object EnumCertViewColumn()
    {
        server.Enter("Rows.EnumCertViewColumn");
        return server.Handed(new FakeViewColumns(rows[_index], columns));
    }

    public override string ToString() => nameof(FakeViewRows);
}

/// <summary><c>IEnumCERTVIEWCOLUMN</c>.</summary>
public sealed class FakeViewColumns(FakeDbRecord row, IReadOnlyList<string> columns)
{
    private int _index = -1;

    public int Next()
    {
        _index++;
        return _index < columns.Count ? _index : -1;
    }

    public string GetName() => columns[_index];

    public object? GetValue(int flags)
    {
        var name = columns[_index];
        var value = row.Value(name);
        if (name == "RawCertificate")
        {
            if (flags != 0x1)
            {
                throw new COMException("Binary columns only as base64 in this fake.", unchecked((int)0x80070057));
            }

            return value is byte[] der ? Convert.ToBase64String(der, Base64FormattingOptions.InsertLineBreaks) : null;
        }

        if (value is null && name == "Request.RevokedReason")
        {
            // Some columns answer CERTSRV_E_PROPERTY_EMPTY rather than an empty value.
            throw new COMException("Empty.", unchecked((int)0x80094004));
        }

        return flags == 0x2 ? value : throw new COMException("Unexpected flags.", unchecked((int)0x80070057));
    }

    public override string ToString() => nameof(FakeViewColumns);
}

/// <summary>The object source of one session over the fake server (<see cref="ICaComObjects"/>).</summary>
internal sealed class FakeComObjects(FakeCertServer server) : ICaComObjects
{
    public bool Disposed { get; private set; }

    public object CreateRequest()
    {
        server.Enter("Create.Request");
        return server.Handed(new FakeCertRequest(server));
    }

    public object CreateAdmin()
    {
        server.Enter("Create.Admin");
        return server.Handed(new FakeCertAdmin(server));
    }

    public object CreateView()
    {
        server.Enter("Create.View");
        return server.Handed(new FakeCertView(server));
    }

    public void Dispose() => Disposed = true;

    public override string ToString() => nameof(FakeComObjects);
}

/// <summary>A transport over the fake server; <see cref="UsesWindowCredentials"/> as the test says.</summary>
internal sealed class FakeCaTransport(FakeCertServer server, bool usesWindowCredentials = false) : ICaTransport
{
    public List<FakeComObjects> Opened { get; } = [];

    public bool UsesWindowCredentials => usesWindowCredentials;

    public ICaComObjects Open(AdMng.Core.Pki.Ca.CaTarget target, AdMng.Core.Directory.IDirectorySession session)
    {
        server.Enter("Transport.Open");
        var objects = new FakeComObjects(server);
        Opened.Add(objects);
        return objects;
    }

    public override string ToString() => nameof(FakeCaTransport);
}

/// <summary>Builders of <c>EnrollmentAgentRights</c> security descriptors for the parser tests.</summary>
internal static class AgentRightsBytes
{
    /// <summary>A callback ACE (type 9 allow / 10 deny) with the target SIDs and the template.</summary>
    public static byte[] CallbackAce(bool allow, string agentSid, IReadOnlyList<string> targets, string? template)
    {
        var data = new List<byte>();
        data.AddRange(BitConverter.GetBytes((uint)targets.Count));
        foreach (var target in targets)
        {
            data.AddRange(AdMng.Core.ActiveDirectory.AdConvert.SidToBytes(target));
        }

        data.AddRange(Encoding.Unicode.GetBytes((template ?? string.Empty) + "\0"));
        return Ace(allow ? (byte)0x09 : (byte)0x0A, agentSid, [.. data]);
    }

    /// <summary>A plain allow (0) or deny (1) ACE.</summary>
    public static byte[] PlainAce(bool allow, string agentSid) => Ace(allow ? (byte)0x00 : (byte)0x01, agentSid, []);

    /// <summary>A self-relative security descriptor with a DACL of <paramref name="aces"/>.</summary>
    public static byte[] Descriptor(params byte[][] aces)
    {
        var aclSize = 8 + aces.Sum(ace => ace.Length);
        var bytes = new List<byte> { 1, 0 };
        bytes.AddRange(BitConverter.GetBytes((ushort)0x8004)); // SE_SELF_RELATIVE | SE_DACL_PRESENT
        bytes.AddRange(BitConverter.GetBytes(0)); // owner
        bytes.AddRange(BitConverter.GetBytes(0)); // group
        bytes.AddRange(BitConverter.GetBytes(0)); // SACL
        bytes.AddRange(BitConverter.GetBytes(20)); // DACL
        bytes.Add(2);
        bytes.Add(0);
        bytes.AddRange(BitConverter.GetBytes((ushort)aclSize));
        bytes.AddRange(BitConverter.GetBytes((ushort)aces.Length));
        bytes.AddRange(BitConverter.GetBytes((ushort)0));
        foreach (var ace in aces)
        {
            bytes.AddRange(ace);
        }

        return [.. bytes];
    }

    private static byte[] Ace(byte type, string sid, byte[] applicationData)
    {
        var sidBytes = AdMng.Core.ActiveDirectory.AdConvert.SidToBytes(sid);
        var size = 4 + 4 + sidBytes.Length + applicationData.Length;
        size = (size + 3) & ~3;
        var bytes = new byte[size];
        bytes[0] = type;
        bytes[1] = 0;
        BitConverter.GetBytes((ushort)size).CopyTo(bytes, 2);
        BitConverter.GetBytes(0x00000100).CopyTo(bytes, 4); // the enroll right
        sidBytes.CopyTo(bytes, 8);
        applicationData.CopyTo(bytes, 8 + sidBytes.Length);
        return bytes;
    }
}
