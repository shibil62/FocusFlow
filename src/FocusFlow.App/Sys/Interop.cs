using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using FocusFlow.App.Pages;
using FocusFlow.App.Ui;
using FocusFlow.Services;
using FocusFlow.Ui;

namespace FocusFlow.App.Sys;

/// <summary>"Launch at Windows startup" via the per-user Run key. Starts hidden (--background): only tray and widget appear.</summary>
internal static class StartupRegistry
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run", Name = "FocusFlow";
    public static bool Supported => OperatingSystem.IsWindows();
    public static bool IsEnabled() { try { using var k = Registry.CurrentUser.OpenSubKey(Key); return k?.GetValue(Name) != null; } catch { return false; } }
    public static bool Set(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            if (on) k.SetValue(Name, "\"" + Environment.ProcessPath + "\" --background"); else k.DeleteValue(Name, false);
            return true;
        }
        catch { return false; }
    }
}

/// <summary>Tray icon built straight on Shell_NotifyIcon (no WinForms): menu, click to open, balloon reminders.</summary>
internal sealed class TrayIcon : IDisposable, INotificationSink
{
    private const int WM_APP_TRAY = 0x8001, WM_LBUTTONUP = 0x0202, WM_LBUTTONDBLCLK = 0x0203, WM_RBUTTONUP = 0x0205, NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2;
    private const int NIF_MESSAGE = 1, NIF_ICON = 2, NIF_TIP = 4, NIF_INFO = 0x10, NIIF_INFO = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public int cbSize; public IntPtr hWnd; public int uID, uFlags, uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public int dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public int dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(int msg, ref NOTIFYICONDATA d);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr CreateIconIndirect(ref ICONINFO i);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bits, byte[]? data);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }

    private readonly HwndSource _src; private NOTIFYICONDATA _d; private IntPtr _icon; private bool _added; private string _iconKey = "";
    private TrayMenuWindow? _menu;

    public TrayIcon()
    {
        _src = new HwndSource(new HwndSourceParameters("FocusFlowTray") { ParentWindow = new IntPtr(-3), Width = 0, Height = 0, WindowStyle = 0 });
        _src.AddHook(WndProc);
        _d = new NOTIFYICONDATA { cbSize = Marshal.SizeOf<NOTIFYICONDATA>(), hWnd = _src.Handle, uID = 1, uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP, uCallbackMessage = WM_APP_TRAY, szTip = "FocusFlow", szInfo = "", szInfoTitle = "" };
        RefreshIcon(); _d.hIcon = _icon; _added = Shell_NotifyIcon(NIM_ADD, ref _d);
    }

    /// <summary>Re-renders the icon when the theme/accent changes (the tray icon follows the colour theme).</summary>
    public void RefreshIcon()
    {
        if (_iconKey == Theme.IconKey() && _icon != IntPtr.Zero) return; _iconKey = Theme.IconKey();
        var dv = new DrawingVisual(); using (var dc = dv.RenderOpen()) AppIconDraw.Draw(dc, new Rect(1, 1, 30, 30));
        var rtb = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32); rtb.Render(dv);
        var px = new byte[32 * 32 * 4]; rtb.CopyPixels(px, 32 * 4, 0);
        var color = CreateBitmap(32, 32, 1, 32, px); var mask = CreateBitmap(32, 32, 1, 1, new byte[32 * 4]);
        var ii = new ICONINFO { fIcon = true, hbmColor = color, hbmMask = mask }; var old = _icon; _icon = CreateIconIndirect(ref ii);
        DeleteObject(color); DeleteObject(mask);
        if (_added) { _d.hIcon = _icon; _d.uFlags = NIF_ICON; Shell_NotifyIcon(NIM_MODIFY, ref _d); }
        if (old != IntPtr.Zero) DestroyIcon(old);
    }

    private IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        if (msg == WM_APP_TRAY)
        {
            int m = (int)(l.ToInt64() & 0xFFFF);
            if (m == WM_LBUTTONUP || m == WM_LBUTTONDBLCLK) { Ctx.Win?.ShowFromTray(); handled = true; }
            else if (m == WM_RBUTTONUP) { ShowMenu(); handled = true; }
        }
        return IntPtr.Zero;
    }

    private void ShowMenu()
    {
        GetCursorPos(out var p); _menu?.Close();
        bool widgetOn = Ctx.S.Settings.GetBool(SettingKeys.WidgetEnabled, true);
        var items = new List<PopMenu.Item>
        {
            new("Open FocusFlow", () => Ctx.Win?.ShowFromTray()), new("New task", () => { Ctx.Win?.ShowFromTray(); Ctx.NewTask(); }),
            new(widgetOn ? "Hide desktop widget" : "Show desktop widget", () => { Ctx.S.Settings.Set(SettingKeys.WidgetEnabled, !widgetOn); Ctx.Widget?.SetVisible(!widgetOn); }),
            new("", () => { }, false, true), new("Quit FocusFlow", () => App.Quit(), true)
        };
        _menu = new TrayMenuWindow(items, p.X, p.Y); _menu.Show();
    }

    public void Toast(string text) => Ctx.Win?.Toasts.Show(text, null, null);
    public bool IsMainWindowActive => Ctx.Win != null && Ctx.Win.IsVisible && Ctx.Win.IsActive;
    public void TrayMessage(string title, string message)
    {
        if (!_added) return; var d = _d; d.uFlags = NIF_INFO; d.szInfoTitle = title.Length > 63 ? title[..63] : title; d.szInfo = message.Length > 255 ? message[..255] : message; d.dwInfoFlags = NIIF_INFO;
        Shell_NotifyIcon(NIM_MODIFY, ref d);
    }

    public void Dispose() { if (_added) { Shell_NotifyIcon(NIM_DELETE, ref _d); _added = false; } if (_icon != IntPtr.Zero) { DestroyIcon(_icon); _icon = IntPtr.Zero; } _src.Dispose(); }
}

/// <summary>Borderless menu window shown at the cursor for the tray icon (custom-drawn, closes when focus is lost).</summary>
internal sealed class TrayMenuWindow : Window
{
    public TrayMenuWindow(List<PopMenu.Item> items, int x, int y)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        var m = new PopMenu(items, Close); Content = new System.Windows.Controls.Border { Padding = new Thickness(12), Child = m };
        var src = PresentationSource.FromVisual(Application.Current.MainWindow ?? this); double sx = 1, sy = 1;
        var scr = SystemParameters.WorkArea; WindowStartupLocation = WindowStartupLocation.Manual;
        Left = Math.Min(x / sx, scr.Right - 230); Top = Math.Min(y / sy - 190, scr.Bottom - 230); if (Top < 0) Top = y;
        Deactivated += (_, _) => Close(); Loaded += (_, _) => Activate();
    }
}
