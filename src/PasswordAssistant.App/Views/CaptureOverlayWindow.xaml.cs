using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using DrawingRectangle = System.Drawing.Rectangle;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using Point = System.Windows.Point;

namespace PasswordAssistant.App.Views;

public partial class CaptureOverlayWindow : Window
{
    private readonly DrawingRectangle _screenBounds;
    private Point? _selectionStart;

    public CaptureOverlayWindow(BitmapImage image, DrawingRectangle screenBounds)
    {
        InitializeComponent();
        DesktopImage.Source = image;
        _screenBounds = screenBounds;
        SourceInitialized += OnSourceInitialized;
    }

    public event EventHandler<DrawingRectangle>? SelectionCompleted;
    public event EventHandler? SelectionCancelled;

    private void OnSourceInitialized(object? sender, EventArgs eventArgs)
    {
        var handle = new WindowInteropHelper(this).Handle;
        SetWindowPos(handle, HwndTopMost, _screenBounds.Left, _screenBounds.Top, _screenBounds.Width, _screenBounds.Height, SwpShowWindow);
        Activate();
        Focus();
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs eventArgs)
    {
        _selectionStart = eventArgs.GetPosition(this);
        SelectionRectangle.Visibility = Visibility.Visible;
        CaptureMouse();
        UpdateSelection(_selectionStart.Value, _selectionStart.Value);
    }

    private void OnMouseMove(object sender, MouseEventArgs eventArgs)
    {
        if (_selectionStart is { } start && eventArgs.LeftButton == MouseButtonState.Pressed)
        {
            UpdateSelection(start, eventArgs.GetPosition(this));
        }
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs eventArgs)
    {
        if (_selectionStart is not { } start)
        {
            return;
        }

        ReleaseMouseCapture();
        var end = eventArgs.GetPosition(this);
        _selectionStart = null;
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        var width = Math.Abs(end.X - start.X);
        var height = Math.Abs(end.Y - start.Y);
        var scaleX = _screenBounds.Width / Math.Max(1d, ActualWidth);
        var scaleY = _screenBounds.Height / Math.Max(1d, ActualHeight);
        SelectionCompleted?.Invoke(this, new DrawingRectangle(
            _screenBounds.Left + (int)Math.Round(left * scaleX),
            _screenBounds.Top + (int)Math.Round(top * scaleY),
            Math.Max(1, (int)Math.Round(width * scaleX)),
            Math.Max(1, (int)Math.Round(height * scaleY))));
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs eventArgs)
    {
        if (eventArgs.Key == Key.Escape)
        {
            eventArgs.Handled = true;
            SelectionCancelled?.Invoke(this, EventArgs.Empty);
        }
    }

    private void UpdateSelection(Point start, Point end)
    {
        var left = Math.Min(start.X, end.X);
        var top = Math.Min(start.Y, end.Y);
        SelectionRectangle.Width = Math.Abs(end.X - start.X);
        SelectionRectangle.Height = Math.Abs(end.Y - start.Y);
        Canvas.SetLeft(SelectionRectangle, left);
        Canvas.SetTop(SelectionRectangle, top);
    }

    private const uint SwpShowWindow = 0x0040;
    private static readonly nint HwndTopMost = new(-1);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
