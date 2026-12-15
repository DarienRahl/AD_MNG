using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;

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
    /// <summary>The rows of every check whose source is present.</summary>
    public static IReadOnlyList<PkiCheckRow> Evaluate(PkiCheckInput input) =>
        throw new NotImplementedException("P2a B: PkiChecks.Evaluate (3.6).");
}
