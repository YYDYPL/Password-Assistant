using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Media.Imaging;

namespace PasswordAssistant.App.Services;

public static class ImageUtilities
{
    public static byte[] NormalizePng(Image source, int longestEdge = 2000)
    {
        ArgumentNullException.ThrowIfNull(source);
        var scale = Math.Min(1d, longestEdge / (double)Math.Max(source.Width, source.Height));
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.CompositingQuality = CompositingQuality.HighQuality;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.SmoothingMode = SmoothingMode.HighQuality;
            graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            graphics.DrawImage(source, new Rectangle(0, 0, width, height));
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    public static BitmapImage ToBitmapImage(byte[] pngBytes)
    {
        using var stream = new MemoryStream(pngBytes, writable: false);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    public static byte[] FromBitmapSource(BitmapSource source, int longestEdge = 2000)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));
        using var sourceStream = new MemoryStream();
        encoder.Save(sourceStream);
        sourceStream.Position = 0;
        using var image = Image.FromStream(sourceStream);
        return NormalizePng(image, longestEdge);
    }

    public static byte[] CreateSyntheticTestCredential()
    {
        using var bitmap = new Bitmap(900, 520, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.White);
        using var titleFont = new Font("Segoe UI", 26, FontStyle.Bold, GraphicsUnit.Pixel);
        using var bodyFont = new Font("Segoe UI", 21, FontStyle.Regular, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(Color.FromArgb(25, 32, 40));
        graphics.DrawString("Credential test image", titleFont, brush, 54, 54);
        graphics.DrawString("Service: Example Test", bodyFont, brush, 54, 150);
        graphics.DrawString("Username: test-user@example.invalid", bodyFont, brush, 54, 210);
        graphics.DrawString("Password: Example-Only-9274", bodyFont, brush, 54, 270);
        graphics.DrawString("Website: https://example.invalid", bodyFont, brush, 54, 330);
        return NormalizePng(bitmap);
    }
}
