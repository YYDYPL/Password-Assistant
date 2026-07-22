using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using PasswordAssistant.App.Views;
using WinForms = System.Windows.Forms;

namespace PasswordAssistant.App.Services;

public sealed class CapturedImage(byte[] pngBytes) : IDisposable
{
    public byte[] PngBytes { get; } = pngBytes;
    public BitmapImage Preview { get; } = ImageUtilities.ToBitmapImage(pngBytes);

    public void Dispose() => CryptographicOperations.ZeroMemory(PngBytes);
}

public interface IScreenCaptureService
{
    Task<CapturedImage?> CaptureRegionAsync(Window owner, CancellationToken cancellationToken = default);
    CapturedImage? ReadClipboardImage(bool clearIfUnchanged = true);
    CapturedImage ReadFile(string path);
}

public sealed class ScreenCaptureService : IScreenCaptureService
{
    public async Task<CapturedImage?> CaptureRegionAsync(Window owner, CancellationToken cancellationToken = default)
    {
        var virtualBounds = WinForms.SystemInformation.VirtualScreen;
        owner.Hide();
        await Task.Delay(180, cancellationToken);

        using var desktop = new Bitmap(virtualBounds.Width, virtualBounds.Height, PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(desktop))
        {
            graphics.CopyFromScreen(virtualBounds.Left, virtualBounds.Top, 0, 0, desktop.Size, CopyPixelOperation.SourceCopy);
        }

        var overlays = new List<CaptureOverlayWindow>();
        var completion = new TaskCompletionSource<Rectangle?>(TaskCreationOptions.RunContinuationsAsynchronously);
        foreach (var screen in WinForms.Screen.AllScreens)
        {
            var sourceRectangle = new Rectangle(
                screen.Bounds.Left - virtualBounds.Left,
                screen.Bounds.Top - virtualBounds.Top,
                screen.Bounds.Width,
                screen.Bounds.Height);
            using var screenBitmap = desktop.Clone(sourceRectangle, PixelFormat.Format32bppPArgb);
            var previewBytes = ImageUtilities.NormalizePng(screenBitmap, Math.Max(screen.Bounds.Width, screen.Bounds.Height));
            var overlay = new CaptureOverlayWindow(ImageUtilities.ToBitmapImage(previewBytes), screen.Bounds);
            CryptographicOperations.ZeroMemory(previewBytes);
            overlay.SelectionCompleted += (_, selected) => completion.TrySetResult(selected);
            overlay.SelectionCancelled += (_, _) => completion.TrySetResult(null);
            overlays.Add(overlay);
        }

        using var registration = cancellationToken.Register(() => completion.TrySetCanceled(cancellationToken));
        foreach (var overlay in overlays)
        {
            overlay.Show();
        }

        Rectangle? selection;
        try
        {
            selection = await completion.Task;
        }
        finally
        {
            foreach (var overlay in overlays)
            {
                overlay.Close();
            }

            owner.Show();
            owner.Activate();
        }

        if (selection is null || selection.Value.Width < 4 || selection.Value.Height < 4)
        {
            return null;
        }

        var cropRectangle = new System.Drawing.Rectangle(
            selection.Value.Left - virtualBounds.Left,
            selection.Value.Top - virtualBounds.Top,
            selection.Value.Width,
            selection.Value.Height);
        cropRectangle.Intersect(new System.Drawing.Rectangle(System.Drawing.Point.Empty, desktop.Size));
        using var cropped = desktop.Clone(cropRectangle, PixelFormat.Format32bppPArgb);
        return new CapturedImage(ImageUtilities.NormalizePng(cropped));
    }

    public CapturedImage? ReadClipboardImage(bool clearIfUnchanged = true)
    {
        var before = GetClipboardSequenceNumber();
        byte[]? bytes = null;
        for (var attempt = 0; attempt < 5 && bytes is null; attempt++)
        {
            try
            {
                var dataObject = Clipboard.GetDataObject();
                if (dataObject is not null) bytes = ExtractImageBytes(dataObject);

                if (bytes is null && WinForms.Clipboard.ContainsImage())
                {
                    using var image = WinForms.Clipboard.GetImage();
                    if (image is not null) bytes = ImageUtilities.NormalizePng(image);
                }
            }
            catch (Exception exception) when (exception is COMException or ExternalException)
            {
                Thread.Sleep(50 * (attempt + 1));
            }
        }

        if (bytes is null)
        {
            return null;
        }

        if (clearIfUnchanged && before == GetClipboardSequenceNumber())
        {
            try { Clipboard.Clear(); } catch (COMException) { }
        }

        return new CapturedImage(bytes);
    }

    internal static byte[]? ExtractImageBytes(System.Windows.IDataObject dataObject)
    {
        ArgumentNullException.ThrowIfNull(dataObject);

        foreach (var format in new[] { "PNG", "image/png", DataFormats.Bitmap })
        {
            try
            {
                if (!dataObject.GetDataPresent(format, true)) continue;
                var bytes = NormalizeClipboardValue(dataObject.GetData(format, true));
                if (bytes is not null) return bytes;
            }
            catch (Exception exception) when (exception is COMException or ExternalException or ArgumentException)
            {
            }
        }

        if (dataObject.GetDataPresent(DataFormats.FileDrop, true) &&
            dataObject.GetData(DataFormats.FileDrop, true) is string[] paths)
        {
            var path = paths.FirstOrDefault(IsSupportedImagePath);
            if (path is not null)
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                using var image = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
                return ImageUtilities.NormalizePng(image);
            }
        }

        if (dataObject.GetDataPresent(DataFormats.Html, true) &&
            dataObject.GetData(DataFormats.Html, true) is string html)
        {
            var match = Regex.Match(
                html,
                "data:image/(?:png|jpe?g|gif|bmp);base64,(?<data>[A-Za-z0-9+/=\\r\\n]+)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            if (match.Success)
            {
                var encoded = match.Groups["data"].Value.Replace("\r", string.Empty).Replace("\n", string.Empty);
                return NormalizeClipboardValue(Convert.FromBase64String(encoded));
            }
        }

        return null;
    }

    private static byte[]? NormalizeClipboardValue(object? value)
    {
        switch (value)
        {
            case BitmapSource bitmapSource:
                return ImageUtilities.FromBitmapSource(bitmapSource);
            case Image image:
                return ImageUtilities.NormalizePng(image);
            case byte[] bytes:
                using (var stream = new MemoryStream(bytes, writable: false))
                using (var decoded = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true))
                {
                    return ImageUtilities.NormalizePng(decoded);
                }
            case Stream source:
                var originalPosition = source.CanSeek ? source.Position : 0;
                try
                {
                    if (source.CanSeek) source.Position = 0;
                    using var copy = new MemoryStream();
                    source.CopyTo(copy);
                    return NormalizeClipboardValue(copy.ToArray());
                }
                finally
                {
                    if (source.CanSeek) source.Position = originalPosition;
                }
            default:
                return null;
        }
    }

    public static bool IsSupportedImagePath(string path) =>
        new[] { ".png", ".jpg", ".jpeg", ".bmp", ".gif" }
            .Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public CapturedImage ReadFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("找不到图片文件。", path);
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var image = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
        return new CapturedImage(ImageUtilities.NormalizePng(image));
    }

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();
}
