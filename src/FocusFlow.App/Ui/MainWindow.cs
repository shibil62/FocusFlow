using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using FocusFlow.Animation;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Ui;

internal sealed class MainWindow : Window
{
    public readonly ToastHost Toasts = new();
    public readonly SheetHost Sheets = new();
    private readonly PageHost _host = new();
    private readonly Sidebar _sidebar;
    private readonly Grid _overlay = new();
    private readonly Grid _shell = new();
    private readonly Grid _root = new();
    private int _page = -1;
    public Pages.CalendarPage? Calendar;
    public bool ReallyClose;
    private Pages.ImmersivePanel? _immersive;

    public MainWindow()
    {
        var s = Ctx.S.Settings;
        Title = "FocusFlow"; MinWidth = 1100; MinHeight = 700; Width = 1280; Height = 820; Background = G.B(Theme.Bg);
        FontFamily = new FontFamily(Theme.Family); UseLayoutRounding = true;
        RestoreBounds_();
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = TitleStrip.H, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
        _sidebar = new Sidebar(Navigate, () => Ctx.NewTask(), s.GetBool(SettingKeys.SidebarCollapsed, false),
            c => s.SetQuiet(SettingKeys.SidebarCollapsed, c ? "true" : "false"));

        var root = _root;
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_sidebar, 0); Grid.SetColumn(_host, 1);
        content.Children.Add(_sidebar); content.Children.Add(_host);
        root.Children.Add(content);
        root.Children.Add(Sheets);
        root.Children.Add(Toasts);
        root.Children.Add(_overlay);
        _overlay.IsHitTestVisible = false;
        _shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(TitleStrip.H) });
        _shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var bar = new Grid(); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var btns = new CaptionButtons(); WindowChrome.SetIsHitTestVisibleInChrome(btns, true); Grid.SetColumn(btns, 1);
        bar.Children.Add(new TitleStrip()); bar.Children.Add(btns);
        Grid.SetRow(bar, 0); Grid.SetRow(root, 1); _shell.Children.Add(bar); _shell.Children.Add(root);
        Content = _shell;

        PreviewKeyDown += OnKeys;
        Ctx.S.Focus.AddListener(OnFocusChanged);
        Closing += OnClosing;
        Loaded += (_, _) => { Navigate(0, false); Intro(); OnFocusChanged(); };
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized) Pages.Page.TrimMemory();
            // a chrome-less maximized window overhangs the screen by the resize border: pull the content back in
            _shell.Margin = WindowState == WindowState.Maximized ? SystemParameters.WindowResizeBorderThickness : new Thickness(0);
            bar.Children[1].InvalidateVisual();
        };
    }

    // ---------------------------------------------------------- navigation

    public void Navigate(int i) => Navigate(i, true);
    public void Navigate(int i, bool animate)
    {
        if (i == _page && animate) return;
        _page = i; _sidebar.SetSelected(i);
        Calendar = null;
        Pages.Page p = i switch
        {
            0 => new Pages.DashboardPage(), 1 => (Calendar = new Pages.CalendarPage()), 2 => new Pages.TasksPage(),
            3 => new Pages.FocusPage(), 4 => new Pages.AnalyticsPage(), 5 => new Pages.SettingsPage(), _ => new Pages.HelpPage()
        };
        _host.Show(p, animate);
        p.Attach();
    }
    public void ShowTasks(int filter) { Navigate(2); if (_host.Children.Count > 0 && _host.Children[^1] is Pages.TasksPage tp) tp.SetFilter(filter); }
    public void GoToday() { Navigate(1); Calendar?.GoToday(); }
    public void ToggleSidebar() => _sidebar.SetCollapsed(!_sidebar.Collapsed, true);

    // ------------------------------------------------------- Power Mode overlay

    private void OnFocusChanged()
    {
        bool active = Ctx.S.Focus.State != FocusState.Idle;
        if (active && _immersive == null)
        {
            _immersive = new Pages.ImmersivePanel(); _root.Children.Insert(_root.Children.IndexOf(Sheets), _immersive); _immersive.Appear();
        }
        else if (!active && _immersive != null)
        {
            var p = _immersive; _immersive = null; p.Disappear(() => _root.Children.Remove(p));
        }
    }

    // ------------------------------------------------------------ keyboard

    private void OnKeys(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (_immersive != null && (e.Key == Key.Space || e.Key == Key.Escape)) { if (Sheets.IsOpen && e.Key == Key.Escape) Sheets.Close(); else _immersive.HandleKey(e.Key); e.Handled = true; return; }
        if (Sheets.IsOpen && e.Key == Key.Escape) { Sheets.Close(); e.Handled = true; return; }
        if (e.Key == Key.F1) { Navigate(6); e.Handled = true; return; }
        if (!ctrl) return;
        switch (e.Key)
        {
            case Key.N: Ctx.NewTask(); break;
            case Key.K: Ctx.OpenSheet(new Pages.SearchSheet(), 620); break;
            case Key.T: GoToday(); break;
            case Key.D: Ctx.SetDark(!Theme.Dark); break;
            case Key.B: ToggleSidebar(); break;
            case Key.OemComma: Navigate(5); break;
            case Key.Z: Ctx.Undo(); break;
            case >= Key.D1 and <= Key.D7: Navigate(e.Key - Key.D1); break;
            default: return;
        }
        e.Handled = true;
    }

    // --------------------------------------------------- window state, tray

    private void RestoreBounds_()
    {
        var v = Ctx.S.Settings.Get(SettingKeys.WindowBounds, "");
        var p = v.Split(',');
        if (p.Length >= 4 && double.TryParse(p[0], out var x) && double.TryParse(p[1], out var y) && double.TryParse(p[2], out var w) && double.TryParse(p[3], out var h))
        {
            if (x > SystemParameters.VirtualScreenLeft - 50 && y > SystemParameters.VirtualScreenTop - 50 && x < SystemParameters.VirtualScreenWidth - 100 && y < SystemParameters.VirtualScreenHeight - 100)
            { WindowStartupLocation = WindowStartupLocation.Manual; Left = x; Top = y; Width = Math.Max(MinWidth, w); Height = Math.Max(MinHeight, h); }
            if (p.Length > 4 && p[4] == "true") WindowState = WindowState.Maximized;
        }
        else if (Ctx.S.Settings.GetBool(SettingKeys.StartMaximized, false)) WindowState = WindowState.Maximized;
    }
    public void SaveBounds()
    {
        var b = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        Ctx.S.Settings.SetQuiet(SettingKeys.WindowBounds, $"{(int)b.X},{(int)b.Y},{(int)b.Width},{(int)b.Height},{(WindowState == WindowState.Maximized ? "true" : "false")}");
    }
    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SaveBounds();
        if (!ReallyClose && Ctx.S.Settings.GetBool(SettingKeys.CloseToTray, true) && Ctx.Tray != null)
        {
            e.Cancel = true; Hide(); Pages.Page.TrimMemory();
        }
    }
    public void ShowFromTray() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); Topmost = true; Topmost = false; }

    // ---------------------------------------------------- veil and intro

    private sealed class VeilLayer : Ff
    {
        public double P; public Rgba From;
        protected override void Paint(DrawingContext dc, Rect r) => dc.DrawRectangle(G.B(From.WithAlpha(1 - P)), null, r);
    }
    /// <summary>Theme-change cross-fade (340 ms): the old background fades out over the new theme.</summary>
    public void Veil()
    {
        if (Animator.ReduceMotion) return;
        var v = new VeilLayer { From = Theme.Bg, IsHitTestVisible = false }; _overlay.Children.Add(v);
        Animator.Tween(340, p => { v.P = p; v.InvalidateVisual(); }, () => _overlay.Children.Remove(v));
    }
    private sealed class IntroLayer : Ff
    {
        public double P, Hold = 1;
        protected override void Paint(DrawingContext dc, Rect r)
        {
            dc.PushOpacity(1 - P);
            dc.DrawRectangle(G.B(Theme.Bg), null, r);
            double s = 76 * (1 + 0.08 * P);
            AppIconDraw.Draw(dc, new Rect(r.Width / 2 - s / 2, r.Height / 2 - s / 2 - 10, s, s));
            G.StrIn(dc, "FocusFlow", new Rect(0, r.Height / 2 + 40, r.Width, 30), 20, FontWeights.Bold, Theme.Text, TextAlignment.Center);
            dc.Pop();
        }
    }
    private void Intro()
    {
        if (Animator.ReduceMotion) return;
        var i = new IntroLayer { IsHitTestVisible = false }; _overlay.Children.Add(i);
        Scheduler.After(TimeSpan.FromMilliseconds(450), () => Animator.Tween(500, p => { i.P = p; i.InvalidateVisual(); }, () => _overlay.Children.Remove(i)));
    }
}
