using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Ldap;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Inventory;

/// <summary>The checks of the page <i>Kontrole</i> (docs/dev/p-certificate-services.md 3.6), in the page's order.</summary>
public enum PkiCheckKind
{
    /// <summary>Certificates that expire within the threshold – in AD.</summary>
    ExpiringInDirectory,

    /// <summary>… in the folder.</summary>
    ExpiringInFolder,

    /// <summary>… in the CA database.</summary>
    ExpiringInCaDatabase,

    /// <summary>Valid certificates of disabled accounts (<i>Odwołaj…</i>).</summary>
    ValidOnDisabledAccount,

    /// <summary>Valid certificates whose requester no longer resolves to an account.</summary>
    RequesterWithoutAccount,

    /// <summary>Several valid signing certificates for one person (a superseded one not revoked – <i>Odwołaj…</i>).</summary>
    SeveralValidSigningCertificates,

    /// <summary>A folder that belongs to another person.</summary>
    FolderOfAnotherPerson,

    /// <summary>An unreadable <c>.sig</c>.</summary>
    UnreadableSig,

    /// <summary>A <c>.pfx</c> without a <c>.sig</c> (<i>Utwórz .sig…</i>).</summary>
    PfxWithoutSig,

    /// <summary>The <c>.bak</c> copies of a person (count and age).</summary>
    BackupCopies,

    /// <summary>A published signing template with the subject supplied in the request (the impersonation warning of 3.3).</summary>
    SigningTemplateSubjectInRequest,

    /// <summary>An agent template without manager approval (the P1 ESC3 finding).</summary>
    AgentTemplateWithoutApproval,

    /// <summary>The operator's agent certificate close to expiry.</summary>
    AgentCertificateExpiring,

    /// <summary>Pending requests, oldest first.</summary>
    PendingRequests,

    /// <summary>A CRL in AD close to its <c>nextUpdate</c> (the P1 health rule).</summary>
    CrlNearNextUpdate,
}

/// <summary>Where a check row navigates (its page) – the window turns it into a <c>PkiPageRequest</c>.</summary>
public enum PkiCheckTarget
{
    InDirectory,
    InFolder,
    CaDatabase,
    Templates,
    SecurityReview,
    Overview,
    Issue,
    SigFromPfx,
}

/// <summary>
/// One row of <i>Kontrole</i> (3.6): the check, how serious, where it navigates and what it names (in memory only).
/// <see cref="ToString"/> prints the kind and counts.
/// </summary>
/// <param name="Kind">The check.</param>
/// <param name="Severity">How serious (an error first, then warnings, then notes).</param>
/// <param name="Target">The page the row navigates to.</param>
public sealed record PkiCheckRow(PkiCheckKind Kind, IssueSeverity Severity, PkiCheckTarget Target)
{
    /// <summary>The account the row names.</summary>
    public string? AccountDn { get; init; }

    /// <summary>The folder or file the row names.</summary>
    public string? Path { get; init; }

    /// <summary>The CA and request the row names.</summary>
    public CaTarget? Ca { get; init; }

    public int? RequestId { get; init; }

    /// <summary>The certificate's serial (for <i>Odwołaj…</i>).</summary>
    public string? SerialNumber { get; init; }

    /// <summary>The template's <c>cn</c>.</summary>
    public string? TemplateCn { get; init; }

    /// <summary>The finding code (agent template without approval).</summary>
    public string? FindingCode { get; init; }

    /// <summary>How many items the row stands for (copies, certificates).</summary>
    public int Count { get; init; } = 1;

    /// <summary>The age or the days left the row is sorted by.</summary>
    public int? Days { get; init; }

    /// <summary>The kind, severity and count only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{nameof(PkiCheckRow)}({Kind}, {Severity}, {Count})");
}

/// <summary>The sources of <i>Kontrole</i>: whatever the pages have read (a missing source leaves its checks out). Counts in <see cref="ToString"/>.</summary>
/// <param name="Snapshot">The window's PKI snapshot.</param>
/// <param name="Now">The window's clock.</param>
/// <param name="WarningDays">The expiry threshold.</param>
public sealed record PkiCheckInput(PkiSnapshot Snapshot, DateTimeOffset Now, int WarningDays)
{
    /// <summary>The rows of <i>W katalogu</i>, null when not read.</summary>
    public IReadOnlyList<DirectoryCertificateRow>? Directory { get; init; }

    /// <summary>The rows of <i>W folderze</i>, null when not scanned.</summary>
    public IReadOnlyList<FolderKeyFileRow>? Folder { get; init; }

    /// <summary>Issued and pending rows of the CA databases by CA, null when not read.</summary>
    public IReadOnlyList<CaDatabaseRow>? CaRows { get; init; }

    /// <summary>
    /// The requesters of <see cref="CaRows"/> (<c>Request.RequesterName</c>, <c>DOMAIN\name</c>; keys case-insensitive) resolved to
    /// accounts by C's <c>CertificateInventoryService</c> through <see cref="CaRequesterResolver"/> (the same rules as the CA
    /// planner). Null when not resolved: <see cref="PkiCheckKind.RequesterWithoutAccount"/>
    /// and the CA rows of <see cref="PkiCheckKind.ValidOnDisabledAccount"/> are left out; a requester missing from the map counts
    /// as not resolved, one with a null <see cref="RequesterAccount.DistinguishedName"/> as resolving to no account.
    /// </summary>
    public IReadOnlyDictionary<string, RequesterAccount>? Requesters { get; init; }

    /// <summary>The P1 findings, null when not evaluated.</summary>
    public PkiEscResult? Findings { get; init; }

    /// <summary>The operator's agent certificates.</summary>
    public IReadOnlyList<EnrollmentAgentCandidate> Agents { get; init; } = [];

    /// <summary>Counts only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(PkiCheckInput)}(directory {Directory?.Count ?? -1}, folder {Folder?.Count ?? -1}, CA {CaRows?.Count ?? -1}, requesters {Requesters?.Count ?? -1}, {Agents.Count} agents)");
}

/// <summary>
/// The account a CA requester (<c>DOMAIN\name</c>) resolves to (<see cref="PkiCheckInput.Requesters"/>). In memory only;
/// <see cref="ToString"/> prints flags only.
/// </summary>
/// <param name="DistinguishedName">The account's DN, null when the requester resolves to no account (deleted, renamed, unknown domain).</param>
/// <param name="Disabled">The account is disabled.</param>
public sealed record RequesterAccount(string? DistinguishedName, bool Disabled)
{
    /// <summary>Flags only (never the DN).</summary>
    public override string ToString() => $"{nameof(RequesterAccount)}(found {DistinguishedName is not null}, disabled {Disabled})";
}

/// <summary>The rules of <i>Kontrole</i> (3.6; pure over the three sources). Problems first: severity, then the days.</summary>
public static class PkiChecks
{
    /// <summary><i>Document Signing</i> (the EKU of the signing certificates of 3.3).</summary>
    public const string DocumentSigning = "1.3.6.1.4.1.311.10.3.12";

    /// <summary>
    /// The rows of every check whose source is present, sorted: severity (errors first), then the checks in the page's order
    /// (<see cref="PkiCheckKind"/>), then the days – the fewest days left first, the oldest first for
    /// <see cref="PkiCheckKind.PendingRequests"/> and <see cref="PkiCheckKind.BackupCopies"/>. A certificate the directory rows
    /// list twice for one account (issuer and serial – <c>userCertificate</c> and a <c>userSMIMECertificate</c> bundle) counts once.
    /// The rules:
    /// <list type="bullet">
    /// <item>expiring (≤ the threshold, not expired) – in AD and the CA database without a later valid certificate of the same
    /// account (requester) and template, a person's current file in the folder (so not a <c>.sig</c> older than its <c>.pfx</c>,
    /// <see cref="FolderKeyFileRow.NewerPfxPath"/>);</item>
    /// <item>valid certificates of disabled accounts – the CA's issued rows whose requester resolves to a disabled account, the
    /// values on disabled accounts, the files of folders whose account is disabled (a person's current <c>.sig</c>, also one older
    /// than its <c>.pfx</c>: its certificate stays valid); one row per serial (the CA's row first);</item>
    /// <item>valid certificates whose requester resolves to no account (<see cref="RequesterAccount.DistinguishedName"/> null; a
    /// requester missing from <see cref="PkiCheckInput.Requesters"/> is not judged);</item>
    /// <item>several valid certificates of a signing template (<see cref="IsSigningTemplate"/>) for one requester or account: a
    /// row for every one but the newest, one row per serial (the CA's row first);</item>
    /// <item>the folder checks (another person's folder, an unreadable <c>.sig</c>, a <c>.pfx</c> without <c>.sig</c>, the
    /// <c>.bak</c> copies per person);</item>
    /// <item>a published signing template with the subject supplied in the request; the P1 finding
    /// <see cref="PkiFindingCodes.EnrollmentAgentTemplate"/>;</item>
    /// <item>the operator's agent certificates within the threshold; the pending requests; the CRLs of <c>CN=CDP</c> that
    /// <c>PkiHealth</c> calls expiring (a warning) or expired (an error).</item>
    /// </list>
    /// </summary>
    public static IReadOnlyList<PkiCheckRow> Evaluate(PkiCheckInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var context = new Context(input);
        var rows = new List<PkiCheckRow>();
        Expiring(context, rows);
        ValidOnDisabledAccounts(context, rows);
        RequestersWithoutAccount(context, rows);
        SeveralValidSigningCertificates(context, rows);
        FolderChecks(context, rows);
        TemplateChecks(context, rows);
        AgentCertificates(context, rows);
        PendingRequests(context, rows);
        Crls(context, rows);
        return Sort(rows);
    }

    /// <summary>
    /// A template of signing certificates (3.3, 3.6): <i>Document Signing</i> among its effective EKUs, or one that fits issuance
    /// on behalf of others (schema 2 or later, one authorized signature with <i>Certificate Request Agent</i>).
    /// </summary>
    public static bool IsSigningTemplate(CertificateTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.EffectiveEku.Contains(DocumentSigning, StringComparer.Ordinal)
            || (template.SchemaVersion >= 2 && template.RaSignatures == 1
                && template.RaApplicationPolicies.Contains(PkiFlags.CertificateRequestAgent, StringComparer.Ordinal));
    }

    private static void Expiring(Context context, List<PkiCheckRow> rows)
    {
        var input = context.Input;
        if (context.Directory is { } directory)
        {
            foreach (var row in directory.Where(r => r.State == CertificateState.Expiring && r.Certificate is not null))
            {
                var certificate = row.Certificate!;
                var template = context.TemplateKey(certificate);
                var renewed = directory.Any(other => !ReferenceEquals(other, row) && other.State == CertificateState.Valid
                    && DistinguishedName.AreEqual(other.AccountDn, row.AccountDn)
                    && other.Certificate is { } newer && newer.NotAfter > certificate.NotAfter
                    && string.Equals(context.TemplateKey(newer), template, StringComparison.OrdinalIgnoreCase));
                if (!renewed)
                {
                    rows.Add(context.FromCertificate(PkiCheckKind.ExpiringInDirectory, IssueSeverity.Warning, PkiCheckTarget.InDirectory, certificate) with
                    {
                        AccountDn = row.AccountDn,
                    });
                }
            }
        }

        if (input.Folder is { } folder)
        {
            foreach (var row in folder.Where(r => r.Kind == KeyFileRowKind.Current && r.State == CertificateState.Expiring && r.Certificate is not null))
            {
                rows.Add(context.FromCertificate(PkiCheckKind.ExpiringInFolder, IssueSeverity.Warning, PkiCheckTarget.InFolder, row.Certificate!) with
                {
                    AccountDn = row.AccountDn,
                    Path = row.SigPath ?? row.FolderPath,
                });
            }
        }

        if (input.CaRows is { } caRows)
        {
            foreach (var row in caRows.Where(r => context.IsValid(r.Row) && context.DaysLeft(r.Row) is { } days && days <= input.WarningDays))
            {
                var renewed = caRows.Any(other => !ReferenceEquals(other, row) && context.IsValid(other.Row)
                    && other.Row.NotAfter > row.Row.NotAfter && context.DaysLeft(other.Row) > input.WarningDays
                    && string.Equals(other.Row.RequesterName, row.Row.RequesterName, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(other.Row.Template, row.Row.Template, StringComparison.OrdinalIgnoreCase));
                if (!renewed)
                {
                    rows.Add(context.FromCaRow(PkiCheckKind.ExpiringInCaDatabase, IssueSeverity.Warning, row));
                }
            }
        }
    }

    private static void ValidOnDisabledAccounts(Context context, List<PkiCheckRow> rows)
    {
        var input = context.Input;
        var serials = new HashSet<string>(StringComparer.Ordinal);
        if (input.CaRows is { } caRows && context.Requesters is { } requesters)
        {
            foreach (var row in caRows.Where(r => context.IsValid(r.Row)))
            {
                if (row.Row.RequesterName is { } requester && requesters.TryGetValue(requester, out var account)
                    && account is { DistinguishedName: not null, Disabled: true } && Remember(serials, row.Row.SerialNumber))
                {
                    rows.Add(context.FromCaRow(PkiCheckKind.ValidOnDisabledAccount, IssueSeverity.Warning, row));
                }
            }
        }

        if (context.Directory is { } directory)
        {
            foreach (var row in directory.Where(r => r.AccountDisabled && IsValidState(r.State) && r.Certificate is not null))
            {
                if (Remember(serials, row.Certificate!.SerialNumber))
                {
                    rows.Add(context.FromCertificate(PkiCheckKind.ValidOnDisabledAccount, IssueSeverity.Warning, PkiCheckTarget.InDirectory, row.Certificate!) with
                    {
                        AccountDn = row.AccountDn,
                    });
                }
            }
        }

        if (input.Folder is { } folder)
        {
            foreach (var row in folder.Where(r => (r.Kind == KeyFileRowKind.Current || r.NewerPfxPath is not null)
                && r.Owner == KeyFolderOwnerState.AccountDisabled && IsValidState(r.State) && r.Certificate is not null))
            {
                if (Remember(serials, row.Certificate!.SerialNumber))
                {
                    rows.Add(context.FromCertificate(PkiCheckKind.ValidOnDisabledAccount, IssueSeverity.Warning, PkiCheckTarget.InFolder, row.Certificate!) with
                    {
                        AccountDn = row.AccountDn,
                        Path = row.SigPath ?? row.FolderPath,
                    });
                }
            }
        }
    }

    private static void RequestersWithoutAccount(Context context, List<PkiCheckRow> rows)
    {
        if (context.Input.CaRows is not { } caRows || context.Requesters is not { } requesters)
        {
            return;
        }

        foreach (var row in caRows.Where(r => context.IsValid(r.Row)))
        {
            if (row.Row.RequesterName is { } requester && requesters.TryGetValue(requester, out var account) && account.DistinguishedName is null)
            {
                rows.Add(context.FromCaRow(PkiCheckKind.RequesterWithoutAccount, IssueSeverity.Warning, row));
            }
        }
    }

    /// <summary>
    /// Several valid signing certificates per requester (the CA rows) and per account (the directory, one row per certificate –
    /// <see cref="Context.Directory"/>): a row for every one but the newest. A serial gets one row: the directory leaves out an
    /// older certificate the CA part already named, but not one the CA part only saw – a CA row alone (the newer certificate
    /// from a CA the window did not read) names no duplicate, so the directory's pair still does.
    /// </summary>
    private static void SeveralValidSigningCertificates(Context context, List<PkiCheckRow> rows)
    {
        var input = context.Input;
        var named = new HashSet<string>(StringComparer.Ordinal);
        if (input.CaRows is { } caRows)
        {
            var groups = caRows
                .Where(r => context.IsValid(r.Row) && r.Row.RequesterName is not null && context.Template(r.Row.Template) is { } template && IsSigningTemplate(template))
                .GroupBy(r => (Requester: r.Row.RequesterName!.ToUpperInvariant(), Template: context.Template(r.Row.Template)!.Cn.ToUpperInvariant()));
            foreach (var group in groups)
            {
                var ordered = group.OrderByDescending(r => r.Row.NotBefore ?? r.Row.SubmittedWhen).ThenByDescending(r => r.Row.NotAfter).ToList();
                foreach (var older in ordered.Skip(1))
                {
                    Remember(named, older.Row.SerialNumber);
                    rows.Add(context.FromCaRow(PkiCheckKind.SeveralValidSigningCertificates, IssueSeverity.Warning, older) with { Count = ordered.Count });
                }
            }
        }

        if (context.Directory is { } directory)
        {
            var groups = directory
                .Where(r => IsValidState(r.State) && r.Certificate is { } certificate && context.Template(certificate) is { } template && IsSigningTemplate(template))
                .GroupBy(r => (Account: DistinguishedName.KeyOf(r.AccountDn), Template: context.Template(r.Certificate!)!.Cn.ToUpperInvariant()));
            foreach (var group in groups)
            {
                var ordered = group.OrderByDescending(r => r.Certificate!.NotBefore).ThenByDescending(r => r.Certificate!.NotAfter).ToList();
                foreach (var older in ordered.Skip(1).Where(r => Remember(named, r.Certificate!.SerialNumber)))
                {
                    rows.Add(context.FromCertificate(PkiCheckKind.SeveralValidSigningCertificates, IssueSeverity.Warning, PkiCheckTarget.InDirectory, older.Certificate!) with
                    {
                        AccountDn = older.AccountDn,
                        Count = ordered.Count,
                    });
                }
            }
        }
    }

    private static void FolderChecks(Context context, List<PkiCheckRow> rows)
    {
        if (context.Input.Folder is not { } folder)
        {
            return;
        }

        var now = context.Input.Now;
        foreach (var group in folder.GroupBy(r => r.FolderPath ?? r.FolderName, StringComparer.OrdinalIgnoreCase))
        {
            if (group.FirstOrDefault(r => r.Owner == KeyFolderOwnerState.OtherPerson) is { } other)
            {
                rows.Add(new PkiCheckRow(PkiCheckKind.FolderOfAnotherPerson, IssueSeverity.Error, PkiCheckTarget.InFolder)
                {
                    AccountDn = other.AccountDn,
                    Path = other.FolderPath ?? other.SigPath,
                    SerialNumber = other.Certificate?.SerialNumber,
                });
            }

            var backups = group.Where(r => r.Kind == KeyFileRowKind.Backup).ToList();
            var count = Math.Max(group.Select(r => r.BackupCount).DefaultIfEmpty(0).Max(), backups.Count);
            if (count > 0)
            {
                var oldest = group.Select(r => r.OldestBackup).Concat(backups.Select(r => r.LastWriteTime)).OfType<DateTimeOffset>()
                    .DefaultIfEmpty().Min();
                var first = group.First();
                rows.Add(new PkiCheckRow(PkiCheckKind.BackupCopies, IssueSeverity.Info, PkiCheckTarget.InFolder)
                {
                    AccountDn = group.Select(r => r.AccountDn).FirstOrDefault(dn => dn is not null),
                    Path = first.FolderPath,
                    Count = count,
                    Days = oldest == default ? null : (int)Math.Floor((now - oldest).TotalDays),
                });
            }
        }

        foreach (var row in folder)
        {
            if (row.Kind == KeyFileRowKind.PfxWithoutSig)
            {
                rows.Add(new PkiCheckRow(PkiCheckKind.PfxWithoutSig, IssueSeverity.Info, PkiCheckTarget.SigFromPfx)
                {
                    AccountDn = row.AccountDn,
                    Path = row.PfxPath ?? row.FolderPath,
                });
            }
            else if (row.Sig is { Status: SigReadStatus.Unreadable })
            {
                rows.Add(new PkiCheckRow(PkiCheckKind.UnreadableSig, IssueSeverity.Warning, PkiCheckTarget.InFolder)
                {
                    AccountDn = row.AccountDn,
                    Path = row.SigPath ?? row.FolderPath,
                });
            }
        }
    }

    private static void TemplateChecks(Context context, List<PkiCheckRow> rows)
    {
        var snapshot = context.Input.Snapshot;
        var published = new HashSet<string>(snapshot.EnterpriseCas.SelectMany(c => c.PublishedTemplates), StringComparer.OrdinalIgnoreCase);
        foreach (var template in snapshot.Templates.Where(t => published.Contains(t.Cn) && t.EnrolleeSuppliesSubject && IsSigningTemplate(t)))
        {
            rows.Add(new PkiCheckRow(PkiCheckKind.SigningTemplateSubjectInRequest, IssueSeverity.Warning, PkiCheckTarget.Templates) { TemplateCn = template.Cn });
        }

        if (context.Input.Findings is not { } findings)
        {
            return;
        }

        foreach (var finding in findings.Findings.Where(f => f.Code == PkiFindingCodes.EnrollmentAgentTemplate))
        {
            rows.Add(new PkiCheckRow(PkiCheckKind.AgentTemplateWithoutApproval, IssueSeverity.Warning, PkiCheckTarget.SecurityReview)
            {
                FindingCode = finding.Code,
                TemplateCn = snapshot.Templates.FirstOrDefault(t => finding.ObjectId is { } id && t.ObjectGuid == id)?.Cn,
            });
        }
    }

    private static void AgentCertificates(Context context, List<PkiCheckRow> rows)
    {
        var input = context.Input;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var agent in input.Agents)
        {
            if (!seen.Add(agent.Agent.Thumbprint) || CertificateStates.DaysLeft(agent.Certificate, input.Now) is not { } days || days > input.WarningDays)
            {
                continue;
            }

            rows.Add(context.FromCertificate(PkiCheckKind.AgentCertificateExpiring, days < 0 ? IssueSeverity.Error : IssueSeverity.Warning, PkiCheckTarget.Issue, agent.Certificate));
        }
    }

    private static void PendingRequests(Context context, List<PkiCheckRow> rows)
    {
        if (context.Input.CaRows is not { } caRows)
        {
            return;
        }

        foreach (var row in caRows.Where(r => r.Row.Disposition == CaRowDisposition.Pending))
        {
            rows.Add(context.FromCaRow(PkiCheckKind.PendingRequests, IssueSeverity.Info, row) with
            {
                Days = row.Row.SubmittedWhen is { } submitted ? (int)Math.Floor((context.Input.Now - submitted).TotalDays) : null,
            });
        }
    }

    private static void Crls(Context context, List<PkiCheckRow> rows)
    {
        var input = context.Input;
        foreach (var list in input.Snapshot.CrlLists)
        {
            foreach (var crl in new[] { list.Base, list.Delta })
            {
                if (crl?.Summary is not { NextUpdate: { } next } summary)
                {
                    continue;
                }

                var (status, _) = PkiHealth.CrlState(summary, input.Now);
                if (status is not (PkiHealthStatus.Expiring or PkiHealthStatus.Expired))
                {
                    continue;
                }

                var ca = list.IssuerCaGuid is { } guid && input.Snapshot.EnterpriseCas.FirstOrDefault(c => c.ObjectGuid == guid) is { } service
                    ? CaTarget.Of(service)
                    : null;
                rows.Add(new PkiCheckRow(PkiCheckKind.CrlNearNextUpdate, status == PkiHealthStatus.Expired ? IssueSeverity.Error : IssueSeverity.Warning, PkiCheckTarget.Overview)
                {
                    Ca = ca,
                    Days = (int)Math.Floor((next - input.Now).TotalDays),
                });
            }
        }
    }

    private static List<PkiCheckRow> Sort(List<PkiCheckRow> rows)
    {
        static bool Oldest(PkiCheckKind kind) => kind is PkiCheckKind.PendingRequests or PkiCheckKind.BackupCopies;
        return [.. rows
            .Select((row, index) => (Row: row, Index: index))
            .OrderByDescending(r => r.Row.Severity)
            .ThenBy(r => r.Row.Kind)
            .ThenBy(r => r.Row.Days is null ? 1 : 0)
            .ThenBy(r => r.Row.Days is { } days ? (Oldest(r.Row.Kind) ? -days : days) : 0)
            .ThenBy(r => r.Index)
            .Select(r => r.Row)];
    }

    private static bool IsValidState(CertificateState state) => state is CertificateState.Valid or CertificateState.Expiring;

    /// <summary>Adds the serial to the set; false when it was there (a row of another source named it).</summary>
    private static bool Remember(HashSet<string> serials, string? serial) =>
        string.IsNullOrEmpty(serial) || serials.Add(CrlRevocationIndex.Serial(serial));

    /// <summary>The lookups the rules share: templates by OID and <c>cn</c>, the CA of a certificate, the requesters.</summary>
    private sealed class Context
    {
        private readonly Dictionary<string, CertificateTemplate> _byOid = new(StringComparer.Ordinal);
        private readonly Dictionary<string, CertificateTemplate> _byCn = new(StringComparer.OrdinalIgnoreCase);

        public Context(PkiCheckInput input)
        {
            Input = input;
            foreach (var template in input.Snapshot.Templates)
            {
                if (!string.IsNullOrEmpty(template.Oid))
                {
                    _byOid.TryAdd(template.Oid, template);
                }

                _byCn.TryAdd(template.Cn, template);
            }

            if (input.Directory is { } directory)
            {
                var seen = new HashSet<(string Account, string Issuer, string Serial)>();
                Directory = [.. directory.Where(r => r.Certificate is not { } certificate
                    || seen.Add((DistinguishedName.KeyOf(r.AccountDn), certificate.Issuer.ToUpperInvariant(), CrlRevocationIndex.Serial(certificate.SerialNumber))))];
            }

            if (input.Requesters is { } requesters)
            {
                Requesters = new Dictionary<string, RequesterAccount>(StringComparer.OrdinalIgnoreCase);
                foreach (var (name, account) in requesters)
                {
                    Requesters.TryAdd(name, account);
                }
            }
        }

        public PkiCheckInput Input { get; }

        /// <summary>
        /// The rows of <i>W katalogu</i> with each certificate once per account (account, issuer and serial; the first row kept) –
        /// the same certificate in <c>userCertificate</c> and in a <c>userSMIMECertificate</c> bundle is one certificate, never
        /// "several valid" or two expiring ones; null when not read.
        /// </summary>
        public IReadOnlyList<DirectoryCertificateRow>? Directory { get; }

        public Dictionary<string, RequesterAccount>? Requesters { get; }

        /// <summary>The template of a <c>CertificateTemplate</c> column (an OID or a v1 name).</summary>
        public CertificateTemplate? Template(string? column) =>
            column is null ? null : _byOid.TryGetValue(column, out var byOid) ? byOid : _byCn.TryGetValue(column, out var byCn) ? byCn : null;

        /// <summary>The template of a certificate (the template information extension, else the v1 name).</summary>
        public CertificateTemplate? Template(CertificateSummary certificate) =>
            certificate.TemplateOid is { } oid && _byOid.TryGetValue(oid, out var byOid) ? byOid
            : certificate.TemplateName is { } name && _byCn.TryGetValue(name, out var byCn) ? byCn
            : null;

        /// <summary>What identifies a certificate's template for the renewal rule (the OID, else the v1 name).</summary>
        public string TemplateKey(CertificateSummary certificate) => certificate.TemplateOid ?? certificate.TemplateName ?? string.Empty;

        /// <summary>An issued row valid now (bounds that are not known do not exclude it).</summary>
        public bool IsValid(CaRow row) =>
            row.Disposition == CaRowDisposition.Issued
            && (row.NotBefore is not { } notBefore || notBefore <= Input.Now)
            && (row.NotAfter is not { } notAfter || notAfter >= Input.Now);

        public int? DaysLeft(CaRow row) => row.NotAfter is { } notAfter ? (int)Math.Floor((notAfter - Input.Now).TotalDays) : null;

        /// <summary>The enterprise CA of the snapshot that issued <paramref name="certificate"/> (subject and key identifier).</summary>
        public CaTarget? CaOf(CertificateSummary certificate)
        {
            foreach (var service in Input.Snapshot.EnterpriseCas)
            {
                if (service.Certificates.Any(c => c.Summary is { } ca
                    && string.Equals(ca.Subject, certificate.Issuer, StringComparison.OrdinalIgnoreCase)
                    && (ca.SubjectKeyIdentifier is null || certificate.AuthorityKeyIdentifier is null
                        || string.Equals(ca.SubjectKeyIdentifier, certificate.AuthorityKeyIdentifier, StringComparison.OrdinalIgnoreCase))))
                {
                    return CaTarget.Of(service);
                }
            }

            return null;
        }

        public PkiCheckRow FromCertificate(PkiCheckKind kind, IssueSeverity severity, PkiCheckTarget target, CertificateSummary certificate) =>
            new(kind, severity, target)
            {
                Ca = CaOf(certificate),
                SerialNumber = certificate.SerialNumber,
                TemplateCn = Template(certificate)?.Cn,
                Days = CertificateStates.DaysLeft(certificate, Input.Now),
            };

        public PkiCheckRow FromCaRow(PkiCheckKind kind, IssueSeverity severity, CaDatabaseRow row) =>
            new(kind, severity, PkiCheckTarget.CaDatabase)
            {
                Ca = row.Ca,
                RequestId = row.Row.RequestId,
                SerialNumber = row.Row.SerialNumber,
                TemplateCn = CertificateAuthorityPlanner.TemplateCn(row.Row.Template, Input.Snapshot),
                AccountDn = row.Row.RequesterName is { } requester && Requesters is { } requesters && requesters.TryGetValue(requester, out var account)
                    ? account.DistinguishedName
                    : null,
                Days = DaysLeft(row.Row),
            };
    }
}
