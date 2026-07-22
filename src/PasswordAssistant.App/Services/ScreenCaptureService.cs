using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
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
        BitmapSource? bitmap = null;
        for (var attempt = 0; attempt < 3 && bitmap is null; attempt++)
        {
            try
            {
                if (Clipboard.ContainsImage())
                {
                    bitmap = Clipboard.GetImage();
                }
            }
            catch (COMException)
            {
                Thread.Sleep(40);
            }
        }

        if (bitmap is null)
        {
            return null;
        }

        var bytes = ImageUtilities.FromBitmapSource(bitmap);
        if (clearIfUnchanged && before == GetClipboardSequenceNumber())
        {
            try { Clipboard.Clear(); } catch (COMException) { }
        }

        return new CapturedImage(bytes);
    }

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
