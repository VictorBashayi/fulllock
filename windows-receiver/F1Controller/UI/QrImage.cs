using System.Windows.Media.Imaging;
using QRCoder;

namespace F1Controller.UI;

/// <summary>The pairing QR as a WPF image: window-dark modules on the window's light text colour.</summary>
public static class QrImage
{
    private static readonly byte[] Dark = { 0x0E, 0x0E, 0x10, 0xFF };
    private static readonly byte[] Light = { 0xE8, 0xE8, 0xE8, 0xFF };

    public static BitmapSource Render(string text)
    {
        using var gen = new QRCodeGenerator();
        using var data = gen.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        byte[] png = new PngByteQRCode(data).GetGraphic(8, Dark, Light, drawQuietZones: true);

        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = new MemoryStream(png);
        image.EndInit();
        image.Freeze(); // the code is fixed for the run; render once, share across threads
        return image;
    }
}
