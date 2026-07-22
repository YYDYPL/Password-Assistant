using System.Drawing;
using WinForms = System.Windows.Forms;

namespace PasswordAssistant.App.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly WinForms.NotifyIcon _notifyIcon;

    public TrayIconService(Action show, Action lockVault, Action exit)
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("打开密码助手", null, (_, _) => show());
        menu.Items.Add("锁定保险库", null, (_, _) => lockVault());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => exit());
        _notifyIcon = new WinForms.NotifyIcon
        {
            Text = "密码助手",
            Icon = SystemIcons.Shield,
            Visible = true,
            ContextMenuStrip = menu
        };
        _notifyIcon.DoubleClick += (_, _) => show();
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.ContextMenuStrip?.Dispose();
        _notifyIcon.Dispose();
    }
}
