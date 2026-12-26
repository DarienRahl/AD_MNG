using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One row of a CA database view on <i>W bazie urzędu</i> (docs/dev/p-certificate-services.md 3.5): the columns of the view as the CA
/// returned them, the template shown by its name from the snapshot, the days left of an issued certificate and the account the
/// requester resolves to. In memory only (rule 1); <see cref="ToString"/> prints the disposition only.
/// </summary>
/// <remarks>
/// <b>What the view binds</b>: <see cref="RequestId"/>, <see cref="DispositionText"/>, <see cref="SubmittedText"/>,
/// <see cref="ResolvedText"/>, <see cref="RequesterName"/> (the person on EOBO), <see cref="CallerName"/> (the agent),
/// <see cref="CommonName"/>, <see cref="Email"/>, <see cref="TemplateText"/>, <see cref="SerialNumber"/>,
/// <see cref="NotBeforeText"/>, <see cref="NotAfterText"/>, <see cref="DaysLeftText"/>, <see cref="RevokedText"/>,
/// <see cref="RevokedEffectiveText"/>, <see cref="RevokedReasonText"/>, <see cref="StatusCodeText"/>, <see cref="Message"/>,
/// <see cref="CertificateHash"/>, <see cref="AccountText"/>; sort members <see cref="SubmittedWhen"/> and <see cref="NotAfter"/>;
/// <see cref="IsExpiring"/> / <see cref="IsExpired"/> mark the row.
/// </remarks>
public sealed class CaRequestRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly DateTimeOffset _now;
    private readonly int _warningDays;
    private RequesterAccount? _account;

    internal CaRequestRowViewModel(CaTarget ca, CaRow row, string templateText, ILocalizer localizer, DateTimeOffset now, int warningDays)
    {
        Ca = ca;
        Row = row;
        TemplateText = templateText;
        _localizer = localizer;
        _now = now;
        _warningDays = warningDays;
    }

    /// <summary>The CA the row was read from.</summary>
    public CaTarget Ca { get; }

    /// <summary>The row as last read.</summary>
    public CaRow Row { get; private set; }

    public int RequestId => Row.RequestId;

    public CaRowDisposition Disposition => Row.Disposition;

    /// <summary><i>Wystawiony</i>, <i>Oczekuje</i>…</summary>
    public string DispositionText => _localizer[L.CertificatesCa.DispositionKey(Row.Disposition)];

    public DateTimeOffset? SubmittedWhen => Row.SubmittedWhen;

    public DateTimeOffset? NotAfter => Row.NotAfter;

    public string SubmittedText => Moment(Row.SubmittedWhen);

    public string ResolvedText => Moment(Row.ResolvedWhen);

    /// <summary>The person on EOBO (<c>DOMAIN\name</c>).</summary>
    public string RequesterName => Row.RequesterName ?? string.Empty;

    /// <summary>The agent on EOBO (<c>DOMAIN\name</c>).</summary>
    public string CallerName => Row.CallerName ?? string.Empty;

    public string CommonName => Row.CommonName ?? string.Empty;

    public string Email => Row.Email ?? string.Empty;

    /// <summary>The template's name from the snapshot, else the column as the CA holds it (an OID of an unknown template).</summary>
    public string TemplateText { get; }

    public string SerialNumber => Row.SerialNumber ?? string.Empty;

    public string CertificateHash => Row.CertificateHash ?? string.Empty;

    public string NotBeforeText => Day(Row.NotBefore);

    public string NotAfterText => Day(Row.NotAfter);

    public string RevokedText => Moment(Row.RevokedWhen);

    public string RevokedEffectiveText => Moment(Row.RevokedEffectiveWhen);

    public string RevokedReasonText => Row.RevokedReason is { } reason && Row.Disposition == CaRowDisposition.Revoked
        ? CertificateTexts.Reason(_localizer, reason)
        : string.Empty;

    /// <summary><c>0x80094012</c>; empty when the CA reports none.</summary>
    public string StatusCodeText => Row.StatusCode == 0
        ? string.Empty
        : "0x" + Row.StatusCode.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>The CA's disposition message as it stored it.</summary>
    public string Message => Row.DispositionMessage ?? string.Empty;

    /// <summary>Whole days to <c>NotAfter</c> of an issued certificate (negative when expired), else null.</summary>
    public int? DaysLeft => Row is { Disposition: CaRowDisposition.Issued, NotAfter: { } notAfter }
        ? (int)Math.Floor((notAfter - _now).TotalDays)
        : null;

    public string DaysLeftText => CertificateTexts.Days(_localizer, DaysLeft);

    public bool IsExpired => Row is { Disposition: CaRowDisposition.Issued, NotAfter: { } notAfter } && notAfter <= _now;

    /// <summary>Issued, still valid and within the expiry threshold.</summary>
    public bool IsExpiring => !IsExpired && DaysLeft is { } days && days <= _warningDays;

    /// <summary>A revocation with <i>wstrzymanie</i> (<c>certificateHold</c>), the one that can be undone.</summary>
    public bool IsOnHold => Row is { Disposition: CaRowDisposition.Revoked, RevokedReason: CaRevocationReason.CertificateHold };

    /// <summary>The DN of the requester's account, null when it resolves to none here.</summary>
    public string? AccountDn => _account?.DistinguishedName;

    public bool HasAccount => _account?.DistinguishedName is not null;

    public bool IsAccountDisabled => HasAccount && _account!.Disabled;

    /// <summary><i>Konto wyłączone</i>, <i>Brak konta</i> (the domain is known, no account has that name), else empty.</summary>
    public string AccountText => _account switch
    {
        null => string.Empty,
        { DistinguishedName: null } => _localizer[L.CertificatesInventory.OwnerKey(KeyFolderOwnerState.NoAccount)],
        { Disabled: true } => _localizer[L.CertificatesInventory.AccountDisabled],
        _ => string.Empty,
    };

    /// <summary>The disposition only (never a name, serial or hash).</summary>
    public override string ToString() => $"{nameof(CaRequestRowViewModel)}({Row.Disposition})";

    /// <summary>The row read again (after an action): the same instance, so that the selection stays.</summary>
    internal void Update(CaRow row)
    {
        Row = row;
        RefreshTexts();
    }

    internal void SetAccount(RequesterAccount? account)
    {
        _account = account;
        RefreshTexts();
    }

    /// <summary>Every binding again (a row read again, a resolved account, another language).</summary>
    internal void RefreshTexts() => OnPropertyChanged(string.Empty);

    /// <summary>The text filter over the loaded rows: requester, agent, name, e-mail, serial, request ID and template.</summary>
    internal bool Matches(string? filter) => CertificateTexts.Matches(
        filter, RequesterName, CallerName, CommonName, Email, SerialNumber, RequestId.ToString(CultureInfo.InvariantCulture), TemplateText);

    private string Moment(DateTimeOffset? value) => value is null ? string.Empty : PkiDisplay.Date(_localizer, value);

    private string Day(DateTimeOffset? value) => value is null ? string.Empty : PkiDisplay.Day(_localizer, value);
}

/// <summary>An enterprise CA of the CA picker. <see cref="ToString"/> prints the type only.</summary>
public sealed record CaAuthorityChoice(CaTarget Ca)
{
    /// <summary>"contoso-CA (ca01.contoso.test)".</summary>
    public string Text => Ca.HostName.Length > 0 ? $"{Ca.CaName} ({Ca.HostName})" : Ca.CaName;

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(CaAuthorityChoice);
}

/// <summary>A view of the CA database (null: every disposition).</summary>
public sealed record CaViewChoice(CaView? View, string Text)
{
    /// <summary>The view only.</summary>
    public override string ToString() => $"{nameof(CaViewChoice)}({View?.ToString() ?? "All"})";
}

/// <summary>A template of the template filter (<see cref="Value"/> null: all templates). <see cref="ToString"/> prints the type only.</summary>
public sealed record CaTemplateChoice(string? Value, string Text)
{
    /// <summary>The type only.</summary>
    public override string ToString() => nameof(CaTemplateChoice);
}

/// <summary>A revocation reason the window offers.</summary>
public sealed record CaReasonChoice(CaRevocationReason Reason, string Text)
{
    /// <summary>The reason only.</summary>
    public override string ToString() => $"{nameof(CaReasonChoice)}({Reason})";
}
