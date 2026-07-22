using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace PasswordAssistant.App.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int QuickSearchId = 0x5311;
    private const int CaptureId = 0x5312;
    private const int WmHotkey = 0x0312;
    private HwndSource? _source;

    public event EventHandler? QuickSearchRequested;
    public event EventHandler? CaptureRequested;

    public void Attach(Window window, ApplicationSettings settings)
    {
        Detach();
        var handle = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(handle);
        _source.AddHook(WindowProc);
        if (!Register(settings.QuickSearchHotkey, QuickSearchId) || !Register(settings.CaptureHotkey, CaptureId))
        {
            Detach();
            throw new InvalidOperationException("全局快捷键已被其他应用占用，请在设置中更换。");
        }
    }

    public void Detach()
    {
        if (_source is null)
        {
            return;
        }

        UnregisterHotKey(_source.Handle, QuickSearchId);
        UnregisterHotKey(_source.Handle, CaptureId);
        _source.RemoveHook(WindowProc);
        _source = null;
    }

    public void Dispose() => Detach();

    private bool Register(string value, int id)
    {
        if (_source is null || !HotkeyGesture.TryParse(value, out var gesture))
        {
            return false;
        }

        return RegisterHotKey(_source.Handle, id, gesture.Modifiers, (uint)KeyInterop.VirtualKeyFromKey(gesture.Key));
    }

    private nint WindowProc(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != WmHotkey)
        {
            return 0;
        }

        handled = true;
        if (wParam.ToInt32() == QuickSearchId)
        {
            QuickSearchRequested?.Invoke(this, EventArgs.Empty);
        }
        else if (wParam.ToInt32() == CaptureId)
        {
            CaptureRequested?.Invoke(this, EventArgs.Empty);
        }

        return 0;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(nint hwnd, int id);
}
