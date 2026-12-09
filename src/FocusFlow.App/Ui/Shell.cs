using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.Animation;
using FocusFlow.Data;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Ui;

/// <summary>Application-wide access point (replaces the Java static AppContext) plus UI helpers.</summary>
internal static class Ctx
{
    public static AppServices S = null!;
    public static MainWindow? Win;
    public static Sys.TrayIcon? Tray;
    public static Sys.DesktopWidget? Widget;

    public static void Toast(string msg, string? action = null, Action? run = null) => Win?.Toasts.Show(msg, action, run);
    public static void OpenSheet(FrameworkElement content, double width = 560) => Win?.Sheets.Open(content, width);
    public static void CloseSheet() => Win?.Sheets.Close();

    /// <summary>True when a colour theme (Midnight, Paper...) is active: those fix their own light or dark look, so the switch is locked.</summary>
    public static bool ThemeLocked => WidgetPalettes.Fixed(Theme.PaletteName) != null;

    public static void SetDark(bool dark)
    {
        if (ThemeLocked) { Toast("The " + Theme.PaletteName + " theme sets its own look. Choose Classic in Settings to switch light or dark."); return; }
        Win?.Veil();
        Theme.Apply(dark);
        S.Settings.Set(SettingKeys.Theme, dark ? "dark" : "light");
        G.ClearCaches();
        RedrawAll();
    }

    public static void ApplyAppearance()
    {
        Theme.AccentName = S.Settings.Get(SettingKeys.Accent, "Blue");
        Theme.PaletteName = S.Settings.Get(SettingKeys.AppPalette, "");
        Theme.Apply(S.Settings.Get(SettingKeys.Theme, "light") == "dark");
        G.ClearCaches();
        RedrawAll();
    }

    public static void RedrawAll()
    {
        if (Win == null) return;
        Win.Background = G.B(Theme.Bg);
        void Walk(DependencyObject d)
        {
            if (d is UIElement u) u.InvalidateVisual();
            int n = VisualTreeHelper.GetChildrenCount(d);
            for (int i = 0; i < n; i++) Walk(VisualTreeHelper.GetChild(d, i));
        }
        Walk(Win);
        Widget?.Redraw();
    }

    public static void EditTask(TaskItem? t) => Win?.Sheets.Open(new Pages.TaskDialog(t), 600);
    public static void NewTask(DateTime? start = null, DateTime? end = null) => Win?.Sheets.Open(new Pages.TaskDialog(null, start, end), 600);

    public static void Undo()
    {
        var l = S.Tasks.UndoLast();
        Toast(l == null ? "Nothing to undo" : "Undid: " + l.ToLowerInvariant());
    }
}

internal sealed class AppIconDraw
{
    /// <summary>Rounded gradient square with a ring, in the accent colours (blue by default).</summary>
    public static void Draw(DrawingContext dc, Rect r)
    {
        var a = Theme.IconA ?? Rgba.Of(0x64, 0xD2, 0xFF); var b = Theme.IconB ?? Rgba.Of(0x5E, 0x5C, 0xE6);
        var br = new LinearGradientBrush(G.C(a), G.C(b), 45);
        br.Freeze();
        dc.DrawRoundedRectangle(br, null, r, r.Width * 0.26, r.Width * 0.26);
        var c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2); double rad = r.Width * 0.27;
        dc.DrawEllipse(null, G.P(Rgba.White, r.Width * 0.11, true), c, rad, rad);
        dc.DrawEllipse(G.B(Rgba.White), null, c, r.Width * 0.065, r.Width * 0.065);
    }
}

/// <summary>Left navigation. Same geometry as Sidebar.java: 224 / 76 wide, items 40 high, gap 4, first at y=96.</summary>
internal sealed class Sidebar : FrameworkElement
{
    private const int Exp = 224, Col = 76, NavY = 96, ItemH = 40, Gap = 4, Nav = 7;
    private static readonly string[] Labels = { "Dashboard", "Calendar", "Tasks", "Focus Mode", "Analytics", "Settings", "Help" };
    private static readonly string[] Icons = { "dashboard", "calendar", "tasks", "focus", "analytics", "settings", "help" };
    private readonly SpringValue _sel, _width;
    private int _selected, _hover = -1; private bool _collapsed;
    private readonly Action<int> _onNav; private readonly Action _onNew; private readonly Action<bool> _onCollapse;

    public Sidebar(Action<int> onNav, Action onNew, bool collapsed, Action<bool> onCollapse)
    {
        _onNav = onNav; _onNew = onNew; _onCollapse = onCollapse; _collapsed = collapsed;
        _sel = new SpringValue(0, 0.35, 0.8, InvalidateVisual);
        _width = new SpringValue(collapsed ? Col : Exp, 0.4, 0.9, () => { InvalidateMeasure(); InvalidateVisual(); });
        Cursor = Cursors.Hand; ToolTipService.SetInitialShowDelay(this, 400);
    }
    public bool Collapsed => _collapsed;
    public void SetSelected(int i) { _selected = i; _sel.To(i); }
    public void SetCollapsed(bool c, bool notify) { _collapsed = c; _width.To(c ? Col : Exp); if (notify) _onCollapse(c); }

    protected override Size MeasureOverride(Size a) => new(Math.Round(_width.Value), double.IsInfinity(a.Height) ? 100 : a.Height);

    private int At(double y)
    {
        for (int i = 0; i < Nav; i++) { double top = NavY + i * (ItemH + Gap); if (y >= top && y < top + ItemH) return i; }
        for (int i = 0; i < 2; i++) { double top = ActualHeight - 16 - (2 - i) * (ItemH + Gap); if (y >= top && y < top + ItemH) return 10 + i; }
        return -1;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        int h = At(e.GetPosition(this).Y);
        if (h != _hover) { _hover = h; InvalidateVisual(); ToolTip = _collapsed && h >= 0 ? (h < Nav ? Labels[h] : h == 10 ? "New task" : "Expand sidebar") : null; }
    }
    protected override void OnMouseLeave(MouseEventArgs e) { _hover = -1; InvalidateVisual(); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        int h = At(e.GetPosition(this).Y);
        if (h < 0) return;
        if (h < Nav) _onNav(h); else if (h == 10) _onNew(); else if (h == 11) SetCollapsed(!_collapsed, true);
    }

    protected override void OnRender(DrawingContext dc)
    {
        G.Dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double w = ActualWidth, h = ActualHeight;
        dc.DrawRectangle(G.B(Theme.Sidebar), null, new Rect(0, 0, w, h));
        dc.DrawRectangle(G.B(Theme.Separator), null, new Rect(w - 1, 0, 1, h));
        double lp = Math.Max(0, Math.Min(1, (_width.Value - Col) / (Exp - Col)));
        double la = Math.Max(0, (lp - 0.4) / 0.6);
        AppIconDraw.Draw(dc, new Rect(21, 30, 34, 34));
        if (la > 0.02)
        {
            dc.PushOpacity(la); dc.PushClip(new RectangleGeometry(new Rect(0, 0, w - 8, h)));
            G.Str(dc, "FocusFlow", 66, 53 - 17, 17, FontWeights.Bold, Theme.Text);
            dc.Pop(); dc.Pop();
        }
        double iw = w - 24;
        double py = NavY + _sel.Value * (ItemH + Gap);
        G.Rr(dc, new Rect(12, py, iw, ItemH), 12, Theme.Accent.WithAlpha(Theme.Dark ? 0.22 : 0.13));
        for (int i = 0; i < Nav; i++) Item(dc, 12, NavY + i * (ItemH + Gap), iw, Labels[i], Icons[i], i == _selected, _hover == i, la, false);
        double by = h - 16 - 2 * (ItemH + Gap);
        G.Rr(dc, new Rect(12, by, iw, ItemH), 12, _hover == 10 ? Rgba.Mix(Theme.Accent, Rgba.White, 0.15) : Theme.Accent);
        Item(dc, 12, by, iw, "New task", "plus", false, false, la, true);
        Item(dc, 12, by + ItemH + Gap, iw, "Collapse", "sidebar", false, _hover == 11, la, false);
    }

    private static void Item(DrawingContext dc, double x, double y, double w, string label, string icon, bool active, bool hov, double la, bool onAccent)
    {
        if (hov && !active && !onAccent) G.Rr(dc, new Rect(x, y, w, ItemH), 12, Theme.Hover);
        var c = onAccent ? Theme.OnAccent : active ? Theme.Accent : Theme.Text2;
        G.DrawIcon(dc, icon, new Rect(x + 14, y + (ItemH - 20) / 2.0, 20, 20), c, 1.7);
        if (la > 0.02)
        {
            dc.PushOpacity(la); dc.PushClip(new RectangleGeometry(new Rect(x, y, w, ItemH)));
            var col = onAccent ? Theme.OnAccent : active ? Theme.Accent : Theme.Text;
            var ft = G.Text(label, 14, active || onAccent ? FontWeights.SemiBold : FontWeights.Normal, col);
            dc.DrawText(ft, new Point(x + 48, y + (ItemH - ft.Height) / 2));
            dc.Pop(); dc.Pop();
        }
    }
}

/// <summary>Hosts the current page and cross-fades between pages (240 ms ease-out, as FadePane).</summary>
internal sealed class PageHost : Grid
{
    private UIElement? _cur;
    public void Show(UIElement next, bool animate)
    {
        var old = _cur; _cur = next;
        Children.Add(next);
        if (old == null || !animate || Animator.ReduceMotion) { if (old != null) Remove(old); next.Opacity = 1; return; }
        next.Opacity = 0;
        Animator.Tween(240, v => { next.Opacity = v; old.Opacity = 1 - v; }, () => { Remove(old); next.Opacity = 1; });
    }
    private void Remove(UIElement e) { Children.Remove(e); (e as Pages.Page)?.Detach(); }
}

/// <summary>Bottom toast with optional action (spring 0.40, 0.85; 3.5 s life, 6 s when it has an action).</summary>
internal sealed class ToastHost : Ff
{
    private string _msg = ""; private string? _action; private Action? _run;
    private readonly SpringValue _in; private IDisposable? _life; private double _actionX, _actionW;
    public ToastHost() { _in = Spring(0, 0.40, 0.85); IsHitTestVisible = false; _in.OnSettled(() => { if (_in.Target == 0) IsHitTestVisible = false; }); VerticalAlignment = VerticalAlignment.Bottom; HorizontalAlignment = HorizontalAlignment.Center; Height = 44; Margin = new Thickness(0, 0, 0, 24); }
    public void Show(string msg, string? action, Action? run)
    {
        _msg = msg; _action = action; _run = run; IsHitTestVisible = true; _in.Snap(0); _in.To(1);
        InvalidateMeasure(); InvalidateVisual();
        _life?.Dispose();
        _life = Scheduler.After(TimeSpan.FromSeconds(action != null ? 6 : 3.5), () => { _in.To(0); });
        Visibility = Visibility.Visible;
    }
    protected override Size MeasureOverride(Size a)
    {
        double w = 36 + G.Measure(_msg, 14, FontWeights.Normal) + (_action != null ? 28 + G.Measure(_action, 14, FontWeights.SemiBold) : 0);
        return new Size(Math.Min(640, Math.Ceiling(w)), 44);
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (_action != null && e.GetPosition(this).X >= _actionX - 8) { var r = _run; _life?.Dispose(); _in.To(0); r?.Invoke(); }
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        double t = Math.Max(0, Math.Min(1, _in.Value));
        if (t <= 0.01 && !_in.IsAnimating) return;
        dc.PushOpacity(t);
        dc.PushTransform(new TranslateTransform(0, (1 - _in.Value) * 30));
        var bg = Theme.Dark ? Rgba.FromRgb(0x3A3A3C) : Rgba.FromRgb(0x2C2C2E);
        G.Shadow(dc, r, 22, 8, 60, 4);
        G.Rr(dc, r, 22, bg);
        G.StrIn(dc, _msg, new Rect(18, 0, r.Width - 36 - (_action != null ? 28 + G.Measure(_action, 14, FontWeights.SemiBold) : 0), r.Height), 14, FontWeights.Normal, Rgba.White);
        if (_action != null)
        {
            _actionW = G.Measure(_action, 14, FontWeights.SemiBold); _actionX = r.Width - 18 - _actionW;
            G.StrIn(dc, _action, new Rect(_actionX, 0, _actionW, r.Height), 14, FontWeights.SemiBold, Theme.Dark ? Theme.Accent : Rgba.Mix(Theme.Accent, Rgba.White, 0.35));
        }
        dc.Pop(); dc.Pop();
    }
}

/// <summary>Modal sheet: dimmed backdrop and a card that eases in (spring 0.38, 0.90). Esc or backdrop click closes it.</summary>
internal sealed class SheetHost : Grid
{
    private readonly SpringValue _t; private FrameworkElement? _content; private Border? _card; private Rectangle_? _dim;
    public bool IsOpen => _content != null;
    public SheetHost() { Visibility = Visibility.Collapsed; _t = new SpringValue(0, 0.38, 0.90, Apply); }

    private sealed class Rectangle_ : Ff
    {
        public Action? Click;
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => Click?.Invoke();
        protected override void Paint(DrawingContext dc, Rect r) => dc.DrawRectangle(G.B(Rgba.Of(0, 0, 0, Theme.Dark ? 140 : 90)), null, r);
    }

    public void Open(FrameworkElement content, double width)
    {
        if (_content != null) CloseNow();
        _content = content;
        _dim = new Rectangle_ { Click = Close };
        _card = new Border { Child = content, Width = width, MaxHeight = 760, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 24, 0, 24) };
        Children.Add(_dim); Children.Add(_card);
        Visibility = Visibility.Visible; _t.Snap(0); Apply(); _t.To(1);
    }
    private void Apply()
    {
        if (_card == null || _dim == null) return;
        double v = Math.Max(0, Math.Min(1, _t.Value));
        _dim.Opacity = v; _card.Opacity = v;
        _card.RenderTransformOrigin = new Point(0.5, 0.5);
        double s = 0.94 + 0.06 * _t.Value;
        _card.RenderTransform = new ScaleTransform(s, s);
        _dim.InvalidateVisual();
    }
    public void Close()
    {
        if (_content == null) return;
        _t.OnSettled(() => { if (_t.Target == 0) CloseNow(); });
        _t.To(0);
    }
    private void CloseNow() { Children.Clear(); _content = null; _card = null; _dim = null; Visibility = Visibility.Collapsed; }
}
