using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;

namespace AdMng.App.Pki;

/// <summary>
/// The <c>SMSTO:</c> payload of the wizard's QR panel (docs/dev/p-certificate-services.md 3.3, decision 11) as a picture: a QR
/// code drawn into a frozen bitmap in memory only (rule 2) – no PNG, no temporary file, and no renderer of the library (it uses
/// <see cref="QRCodeGenerator"/> and <see cref="QRCodeData"/> only). Anything that is not a text, and an empty one, gives no picture.
/// Nothing is cached: every value is drawn anew and the pixel buffer is cleared once the bitmap has copied it.
/// </summary>
[ValueConversion(typeof(string), typeof(ImageSource))]
public sealed class QrCodeImageConverter : IValueConverter
{
    /// <summary>The pixels of one module of the bitmap (the view scales it with nearest neighbour).</summary>
    internal const int ModulePixels = 6;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string { Length: > 0 } payload ? Render(payload) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => DependencyProperty.UnsetValue;

    /// <summary>The QR code of <paramref name="payload"/> (error correction M), black on white with the quiet zone.</summary>
    internal static BitmapSource Render(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);

        // The module matrix includes the quiet zone of four modules around the code.
        var matrix = data.ModuleMatrix;
        var size = matrix.Count * ModulePixels;
        var pixels = new byte[size * size];
        Array.Fill(pixels, byte.MaxValue);
        for (var row = 0; row < matrix.Count; row++)
        {
            for (var column = 0; column < matrix.Count; column++)
            {
                if (!matrix[row][column])
                {
                    continue;
                }

                for (var line = 0; line < ModulePixels; line++)
                {
                    Array.Clear(pixels, ((row * ModulePixels) + line) * size + (column * ModulePixels), ModulePixels);
                }
            }
        }

        var bitmap = BitmapSource.Create(size, size, 96, 96, PixelFormats.Gray8, null, pixels, size);
        bitmap.Freeze();
        Array.Clear(pixels);
        return bitmap;
    }
}
