using System.Windows;
using System.Windows.Threading;
using FocusFlow.App.Ui;
using FocusFlow.Animation;
using FocusFlow.Data;
using FocusFlow.Services;
using FocusFlow.Ui;

namespace FocusFlow.App;

/// <summary>
/// Entry point. Single instance is a named mutex plus a named event (no sockets, no polling thread): a second launch sets
/// the event, and the running copy is woken by a registered wait. Switches: --background (start hidden, tray + widget only,
/// used by "launch at startup"), --data-dir "path" (use another data folder, e.g. a COPY of your database for development).
/// STATUS: bootstrap only; there is no main window yet.
/// </summary>
internal static class App
{
    public static void Quit()
    {
        try { if (Ctx.Win != null) { Ctx.Win.ReallyClose = true; Ctx.Win.SaveBounds(); } Ctx.Widget?.Close(); Ctx.Tray?.Dispose(); Ctx.S.Notifications.Stop(); FocusFlow.Data.Database.Close(); } catch { }
        System.Windows.Application.Current.Shutdown();
    }
}

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool background = args.Contains("--background");
        int di = Array.IndexOf(args, "--data-dir");
        if (di >= 0 && di + 1 < args.Length) AppPaths.UseDirectory(args[di + 1]);

        using var mutex = new Mutex(true, @"Local\FocusFlow.SingleInstance", out bool first);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\FocusFlow.Show");
        if (!first)
        {
            if (!background) showEvent.Set();
            return 0;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        Notifier.Dispatch = a => { if (app.Dispatcher.CheckAccess()) a(); else app.Dispatcher.BeginInvoke(a); };
        Scheduler.After = (delay, action) =>
        {
            var t = new DispatcherTimer(DispatcherPriority.Background, app.Dispatcher) { Interval = delay < TimeSpan.Zero ? TimeSpan.Zero : delay };
            t.Tick += (_, _) => { t.Stop(); action(); };
            t.Start();
            return new TimerHandle(t);
        };
        AnimationHost.Install();

        try
        {
            Ctx.Tray = new Sys.TrayIcon();
            var services = AppServices.Create(AppPaths.DbFile(), Ctx.Tray);
            Ctx.S = services;
            var s = services.Settings;
            Theme.AccentName = s.Get(SettingKeys.Accent, "Blue");
            Theme.PaletteName = s.Get(SettingKeys.AppPalette, "");
            Theme.Family = WpfTheme.ResolveFamily();
            Theme.Apply("dark" == s.Get(SettingKeys.Theme, "light"));
            Animator.ReduceMotion = s.GetBool(SettingKeys.ReduceMotion, false);
            services.Backup.AutoBackupIfNeeded();
            Ctx.Win = new MainWindow();
            G.Dpi = System.Windows.Media.VisualTreeHelper.GetDpi(Ctx.Win).PixelsPerDip;
            services.Notifications.Start();
            Ctx.Widget = new Sys.DesktopWidget();
            if (s.GetBool(SettingKeys.WidgetEnabled, true)) Ctx.Widget.SetVisible(true);
            // a second launch sets this event: bring the window up (registered wait, no polling thread of our own)
            ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) => app.Dispatcher.BeginInvoke(() => Ctx.Win?.ShowFromTray()), null, -1, false);
            Microsoft.Win32.SystemEvents.PowerModeChanged += (_, e) => { if (e.Mode == Microsoft.Win32.PowerModes.Resume) app.Dispatcher.BeginInvoke(() => { services.Focus.Check(); }); };
            if (!background) Ctx.Win.Show();
        }
        catch (Exception ex)
        {
            try { System.IO.File.AppendAllText(AppPaths.LogFile(), DateTime.Now + "\n" + ex + "\n\n"); } catch { }
            MessageBox.Show("FocusFlow could not start:\n" + ex.Message + "\n\nDetails were saved to " + AppPaths.LogFile(), "FocusFlow", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }
        int rc = app.Run();
        Ctx.Tray?.Dispose();
        return rc;
    }

    private sealed class TimerHandle : IDisposable
    {
        private readonly DispatcherTimer _t;
        public TimerHandle(DispatcherTimer t) => _t = t;
        public void Dispose() => _t.Stop();
    }

    private sealed class NullSink : INotificationSink
    {
        public void Toast(string text) { }
        public void TrayMessage(string title, string message) { }
        public bool IsMainWindowActive => false;
    }
}
