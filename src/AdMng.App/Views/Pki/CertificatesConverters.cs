using System.Globalization;
using System.Windows;
using System.Windows.Data;
using AdMng.App.Controls;
using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.Issuance;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.Views.Pki;

/// <summary>
/// The state of a row of the <i>Certyfikaty</i> window (a certificate, a CA's health, a check, a request of the CA database, an
/// issuance) → the kind of its status pill. The word of the pill always comes from the view model; the picture and the colour
/// follow from the kind (never colour alone).
/// </summary>
[ValueConversion(typeof(object), typeof(StatusPillKind))]
public sealed class CertificatePillKindConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => KindOf(value);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => DependencyProperty.UnsetValue;

    /// <summary>The pill's kind of a state; <see cref="StatusPillKind.Unknown"/> for anything else.</summary>
    internal static StatusPillKind KindOf(object? value) => value switch
    {
        CertificateState.Valid => StatusPillKind.Ok,
        CertificateState.Expiring => StatusPillKind.Attention,
        CertificateState.Expired or CertificateState.Revoked => StatusPillKind.Error,
        CertificateState.NotYetValid => StatusPillKind.Info,
        PkiHealthStatus.Ok => StatusPillKind.Ok,
        PkiHealthStatus.Expiring => StatusPillKind.Attention,
        PkiHealthStatus.Expired or PkiHealthStatus.Unavailable => StatusPillKind.Error,
        IssueSeverity.Error => StatusPillKind.Error,
        IssueSeverity.Warning => StatusPillKind.Attention,
        IssueSeverity.Info => StatusPillKind.Info,
        CaRowDisposition.Issued => StatusPillKind.Ok,
        CaRowDisposition.Pending => StatusPillKind.Attention,
        CaRowDisposition.Revoked => StatusPillKind.Info,
        CaRowDisposition.Denied or CaRowDisposition.Error => StatusPillKind.Error,
        IssuanceStatus.Issued => StatusPillKind.Ok,
        IssuanceStatus.Pending or IssuanceStatus.FilesNotWritten => StatusPillKind.Attention,
        IssuanceStatus.Denied or IssuanceStatus.Failed => StatusPillKind.Error,
        _ => StatusPillKind.Unknown,
    };
}

/// <summary>
/// A page of the <i>Certyfikaty</i> window → its picture: the key of the icon set, or with the parameter <c>Glyph</c> the glyph of
/// the monochrome style.
/// </summary>
[ValueConversion(typeof(PkiPageKind), typeof(string))]
public sealed class CertificatePageIconConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not PkiPageKind kind)
        {
            return DependencyProperty.UnsetValue;
        }

        var (icon, glyph) = IconOf(kind);
        return parameter is "Glyph" ? glyph : icon;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => DependencyProperty.UnsetValue;

    /// <summary>The picture of a page.</summary>
    internal static (string IconKey, string Glyph) IconOf(PkiPageKind kind) => kind switch
    {
        PkiPageKind.Start => (AppIcons.Home, Glyphs.WellKnown),
        PkiPageKind.Overview => (AppIcons.CertificateAuthority, Glyphs.Certificate),
        PkiPageKind.Templates => (AppIcons.CertificateTemplate, Glyphs.Certificate),
        PkiPageKind.SecurityReview => (AppIcons.SecurityReview, Glyphs.Shield),
        PkiPageKind.Readiness => (AppIcons.Readiness, Glyphs.Health),
        PkiPageKind.InDirectory => (AppIcons.Directory, Glyphs.Domain),
        PkiPageKind.InFolder => (AppIcons.Folder, Glyphs.Folder),
        PkiPageKind.CaDatabase => (AppIcons.CertificateAuthority, Glyphs.List),
        PkiPageKind.Issue => (AppIcons.Certificate, Glyphs.Certificate),
        PkiPageKind.Request => (AppIcons.Server, Glyphs.Add),
        PkiPageKind.Checks => (AppIcons.AccountReview, Glyphs.Accept),
        _ => (AppIcons.Certificate, Glyphs.Certificate),
    };
}
