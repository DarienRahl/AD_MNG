using System.Globalization;
using AdMng.Core.Pki.Ca;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// The options of one revocation on <i>W bazie urzędu</i> (docs/dev/p-certificate-services.md 3.5): the reason among those the window
/// offers (<see cref="CaViews.OfferedReasons"/>) and the moment it takes effect – now or a chosen local date and time. The page
/// shows it as a panel over the content; nothing is planned or sent until <c>ConfirmRevocationCommand</c> opens the preview of the
/// plan (rule 5).
/// </summary>
/// <remarks>
/// <b>What the view binds</b>: <see cref="Title"/>, <see cref="Reasons"/> / <see cref="SelectedReason"/>,
/// <see cref="IsEffectiveNow"/> (two radio buttons), <see cref="EffectiveDate"/> (a date picker) and <see cref="EffectiveTimeText"/>
/// (<c>HH:mm</c>), <see cref="Error"/>; the page's <c>ConfirmRevocationCommand</c> and <c>CancelRevocationCommand</c>.
/// </remarks>
public sealed partial class CaRevocationViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly TimeProvider _time;
    private bool _rebuilding;

    internal CaRevocationViewModel(ILocalizer localizer, TimeProvider time, IReadOnlyList<CaRequestRowViewModel> rows, CaRevocationReason reason)
    {
        _localizer = localizer;
        _time = time;
        Rows = rows;
        Reasons = BuildReasons();
        SelectedReason = Reasons.FirstOrDefault(r => r.Reason == reason) ?? Reasons[0];
        var local = TimeZoneInfo.ConvertTime(time.GetUtcNow(), time.LocalTimeZone);
        EffectiveDate = local.Date;
        EffectiveTimeText = local.ToString("HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>The rows the revocation is for (the operator's selection when the panel opened).</summary>
    public IReadOnlyList<CaRequestRowViewModel> Rows { get; }

    /// <summary>"Odwołanie certyfikatów: 2".</summary>
    public string Title => _localizer.Format(L.CertificatesCa.RevocationTitle, Rows.Count);

    /// <summary>The reasons the window offers, in the UI language.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CaReasonChoice> Reasons { get; private set; }

    [ObservableProperty]
    public partial CaReasonChoice? SelectedReason { get; set; }

    /// <summary>The revocation takes effect at once; else at <see cref="EffectiveDate"/> and <see cref="EffectiveTimeText"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEffectiveLater))]
    public partial bool IsEffectiveNow { get; set; } = true;

    public bool IsEffectiveLater
    {
        get => !IsEffectiveNow;
        set => IsEffectiveNow = !value;
    }

    /// <summary>The chosen local date (the date part only counts).</summary>
    [ObservableProperty]
    public partial DateTime? EffectiveDate { get; set; }

    /// <summary>The chosen local time, <c>HH:mm</c>.</summary>
    [ObservableProperty]
    public partial string EffectiveTimeText { get; set; }

    /// <summary>Why the chosen moment cannot be used, else empty.</summary>
    [ObservableProperty]
    public partial string Error { get; private set; } = string.Empty;

    /// <summary>
    /// The effective time of the plan: null when the revocation takes effect now. False (and <see cref="Error"/> says why) when the
    /// chosen date or time cannot be read.
    /// </summary>
    internal bool TryGetEffective(out DateTimeOffset? effectiveAt)
    {
        effectiveAt = null;
        Error = string.Empty;
        if (IsEffectiveNow)
        {
            return true;
        }

        if (EffectiveDate is not { } date
            || !TimeOnly.TryParseExact(EffectiveTimeText?.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            Error = _localizer[L.CertificatesCa.RevocationBadTime];
            return false;
        }

        var local = DateTime.SpecifyKind(date.Date.Add(time.ToTimeSpan()), DateTimeKind.Unspecified);
        effectiveAt = new DateTimeOffset(local, _time.LocalTimeZone.GetUtcOffset(local));
        return true;
    }

    /// <summary>The texts again after a language switch (the chosen reason stays).</summary>
    internal void RefreshTexts()
    {
        _rebuilding = true;
        var reason = SelectedReason?.Reason;
        Reasons = BuildReasons();
        SelectedReason = Reasons.FirstOrDefault(r => r.Reason == reason) ?? Reasons[0];
        _rebuilding = false;
        Error = string.Empty;
        OnPropertyChanged(nameof(Title));
    }

    /// <summary>Counts and the reason only.</summary>
    public override string ToString() => $"{nameof(CaRevocationViewModel)}({Rows.Count} rows, {SelectedReason?.Reason})";

    private CaReasonChoice[] BuildReasons() =>
        [.. CaViews.OfferedReasons.Select(r => new CaReasonChoice(r, CertificateTexts.Reason(_localizer, r)))];

    partial void OnSelectedReasonChanged(CaReasonChoice? value)
    {
        // A combo box writes null back while its list is replaced; the choice stays.
        if (value is null && !_rebuilding && Reasons.Count > 0)
        {
            SelectedReason = Reasons[0];
        }
    }
}
