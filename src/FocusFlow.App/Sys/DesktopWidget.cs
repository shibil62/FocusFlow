using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using FocusFlow.Animation;
using FocusFlow.App.Pages;
using FocusFlow.App.Ui;
using FocusFlow.Calendar;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Sys;

/// <summary>
/// The transparent desktop calendar with the macOS-style lens (port of WidgetWindow / WidgetPanel / DesktopPin).
/// One window, one custom-drawn surface: no per-day elements. The lens, bubbles and idle motion use the same springs, timings
/// and formulas as the original. Differences by design: the 500 ms "keep above desktop" poll is replaced by a foreground-change
/// hook, and the 30 s data clock by a timer armed for the next moment a task turns critical or the date changes.
/// </summary>
internal sealed class DesktopWidget : Window
{
    public const int DefW = 588, DefH = 328, MinW = 150, MinH = 120, MaxW = 1800, MaxH = 1200;
    private readonly WidgetSurface _surface;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32.dll")] private static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll")] private static extern IntPtr FindWindowEx(IntPtr p, IntPtr c, string cls, string? title);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr h);
    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
    private IntPtr _hook, _host; private WinEventProc? _proc; private IntPtr _self;

    public DesktopWidget()
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; Topmost = false;
        ShowActivated = false; Focusable = false; UseLayoutRounding = false;
        _surface = new WidgetSurface(this); Content = _surface;
        var (w, h) = StoredSize(); Width = w; Height = h; Place();
        Ctx.S.Settings.AddListener(OnSettings);
        SourceInitialized += (_, _) => Pin();
        Closed += (_, _) => { if (_hook != IntPtr.Zero) UnhookWinEvent(_hook); _surface.Shutdown(); Ctx.S.Settings.RemoveListener(OnSettings); };
    }

    private static (double, double) StoredSize()
    {
        var s = Ctx.S.Settings; return (Math.Max(MinW, Math.Min(MaxW, s.GetInt(SettingKeys.WidgetW, DefW))), Math.Max(MinH, Math.Min(MaxH, s.GetInt(SettingKeys.WidgetH, DefH))));
    }
    private void Place()
    {
        var s = Ctx.S.Settings; int x = s.GetInt(SettingKeys.WidgetX, int.MinValue), y = s.GetInt(SettingKeys.WidgetY, int.MinValue);
        var vs = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var r = new Rect(x, y, Width, Height); var i = Rect.Intersect(vs, r);
        if (x == int.MinValue || y == int.MinValue || i.IsEmpty || i.Width < 80 || i.Height < 80) { var wa = SystemParameters.WorkArea; Left = wa.Right - Width - 24; Top = wa.Top + 40; }
        else { Left = x; Top = y; }
    }
    public void SaveBounds() { var s = Ctx.S.Settings; s.SetQuiet(SettingKeys.WidgetX, ((int)Left).ToString()); s.SetQuiet(SettingKeys.WidgetY, ((int)Top).ToString()); s.SetQuiet(SettingKeys.WidgetW, ((int)Width).ToString()); s.SetQuiet(SettingKeys.WidgetH, ((int)Height).ToString()); }
    public void ResetPosition() { var wa = SystemParameters.WorkArea; Left = wa.Right - Width - 24; Top = wa.Top + 40; }
    public void ResetSize() { Width = DefW; Height = DefH; _surface.Redraw(); }
    public void SetVisible(bool on) { if (on) { if (!IsVisible) { Show(); Pin(); } } else Hide(); }
    public void Redraw() { _surface.ApplySettings(); }
    private void OnSettings() { SetVisible(Ctx.S.Settings.GetBool(SettingKeys.WidgetEnabled, true)); _surface.ApplySettings(); }

    // ---- stay just above the desktop, below every application window (event-driven, no polling)
    private void Pin()
    {
        _self = new WindowInteropHelper(this).EnsureHandle();
        int ex = GetWindowLong(_self, -20); ex = (ex | 0x80 | 0x08000000) & ~0x00040000; SetWindowLong(_self, -20, ex);
        PlaceAboveDesktop();
        if (_hook == IntPtr.Zero) { _proc = (_, _, _, _, _, _, _) => Dispatcher.BeginInvoke(PlaceAboveDesktop); _hook = SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, _proc, 0, 0, 0); }
    }
    public void PlaceAboveDesktop()
    {
        try
        {
            if (!IsVisible || _self == IntPtr.Zero) return;
            if (_host == IntPtr.Zero || !IsWindow(_host)) _host = FindDesktopHost();
            if (_host == IntPtr.Zero) return;
            var above = GetWindow(_host, 3 /*GW_HWNDPREV*/);
            if (above == _self) return;
            SetWindowPos(_self, above != IntPtr.Zero ? above : IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        }
        catch { }
    }
    private static IntPtr FindDesktopHost()
    {
        var progman = FindWindow("Progman", null);
        if (progman != IntPtr.Zero && FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return progman;
        var workerW = IntPtr.Zero;
        while ((workerW = FindWindowEx(IntPtr.Zero, workerW, "WorkerW", null)) != IntPtr.Zero)
            if (FindWindowEx(workerW, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return workerW;
        return progman;
    }

    // ================================================================= drawing surface
    private sealed class WidgetSurface : Ff
    {
        private const int M = 14; private const int Full = 0, Compact = 1, Mini = 2;
        private enum Kind { Bubble, Check, More, Add, NewBtn, Prev, Next, Month }
        private sealed record Hit(Kind Kind, Rect R, bool Ellipse, DateTime? Date, TaskItem? Task) { public bool Contains(double x, double y) => Ellipse ? Math.Pow((x - (R.X + R.Width / 2)) / (R.Width / 2), 2) + Math.Pow((y - (R.Y + R.Height / 2)) / (R.Height / 2), 2) <= 1 : R.Contains(x, y); }

        private readonly DesktopWidget _win; private Palette _pal = WidgetPalettes.Get("Midnight"); private double _bgOpacity = 0.92;
        private double _s = 1, W = 560, H = 300, leftW = 244, rx = 266, rw = 280, gridY = 80; private int _tier = Full;
        private int _lastPxW = -1, _lastPxH = -1; private DateTime _today = Time.Today(); private DateTime? _focus, _lastFocus, _hoverDate, _pendingDate; private int _monthOffset, _page;
        private readonly Stopwatch _since = Stopwatch.StartNew(); private long _focusStartMs;
        private readonly SpringValue _f, _fx, _fy;
        private readonly Dictionary<DateTime, List<TaskItem>> _byDay = new(); private readonly HashSet<long> _hot = new(); private readonly List<Hit> _hits = new(); private Hit? _hover;
        private IDisposable? _animT, _dwellT, _leaveT, _dataT; private bool _animOn; private int _animDelay = 100;
        private Point _pressScreen; private Rect _pressBounds; private bool _dragged, _pressed; private int _resizeEdges;
        private readonly Action _listener;

        public WidgetSurface(DesktopWidget win)
        {
            _win = win; _f = Spring(0, 0.5, 0.78); _fx = Spring(0, 0.38, 0.82); _fy = Spring(0, 0.38, 0.82); _f.OnSettled(UpdateAnim);
            _listener = RefreshData; Ctx.S.Tasks.AddListener(_listener); Ctx.S.Categories.AddListener(_listener);
            ApplySettings(); System.Windows.Controls.ToolTipService.SetInitialShowDelay(this, 250);
        }
        public void Shutdown() { _animT?.Dispose(); _dwellT?.Dispose(); _leaveT?.Dispose(); _dataT?.Dispose(); Ctx.S.Tasks.RemoveListener(_listener); Ctx.S.Categories.RemoveListener(_listener); }
        public void ApplySettings()
        {
            var st = Ctx.S.Settings; _pal = WidgetPalettes.Get(st.Get(SettingKeys.WidgetPalette, "Midnight")); _bgOpacity = Math.Max(0.35, Math.Min(1.0, st.GetInt(SettingKeys.WidgetOpacity, 92) / 100.0));
            var (w, h) = StoredSizeLocal(); if (Math.Abs(_win.Width - w) > 0.5 || Math.Abs(_win.Height - h) > 0.5) { _win.Width = w; _win.Height = h; }
            RefreshData();
        }
        private static (double, double) StoredSizeLocal() => StoredSize();
        public new void Redraw() => InvalidateVisual();

        private static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));
        private static double Lerp(double a, double b, double t) => a + (b - a) * t;
        private static double EaseOutBack(double t) { double c1 = 1.70158, c3 = c1 + 1, u = t - 1; return 1 + c3 * u * u * u + c1 * u * u; }
        private Rgba OnAccent => _pal.Accent.Lum > 0.6 ? Rgba.FromRgb(0x14141A) : Rgba.White;

        // ------------------------------------------------------------- layout
        private void ComputeLayout()
        {
            double ww = Math.Max(1, ActualWidth), wh = Math.Max(1, ActualHeight);
            _s = Clamp(Math.Min(ww / (560.0 + 2 * M), wh / (300.0 + 2 * M)), 0.78, 4.0);
            W = ww / _s - 2 * M; H = wh / _s - 2 * M;
            _tier = (W >= 480 && H >= 260) ? Full : (W >= 235 && H >= 175) ? Compact : Mini;
            switch (_tier)
            {
                case Full: leftW = Clamp(W * 0.435, 200, 340); rx = leftW + 22; rw = W - rx - 14; gridY = 80; break;
                case Compact: leftW = 0; rx = 16; rw = W - 32; gridY = 70; break;
                default: leftW = 0; rx = 8; rw = W - 16; gridY = 34; break;
            }
            if ((int)ww != _lastPxW || (int)wh != _lastPxH) { _lastPxW = (int)ww; _lastPxH = (int)wh; if (_focus != null) { var c = CellCenter(_focus.Value); _fx.Snap(c.X); _fy.Snap(c.Y); } }
        }
        private DateTime MonthShown() => new DateTime(_today.Year, _today.Month, 1).AddMonths(_monthOffset);
        private DayOfWeek WeekStart() => Enum.TryParse<DayOfWeek>(Ctx.S.Settings.Get(SettingKeys.WeekStart, "MONDAY"), true, out var d) ? d : DayOfWeek.Monday;
        private DateTime GridStart() => Time.WeekStart(MonthShown(), WeekStart());
        private int Rows() { var first = MonthShown(); int offset = (int)Time.DaysBetween(GridStart(), first); return (int)Math.Ceiling((offset + DateTime.DaysInMonth(first.Year, first.Month)) / 7.0); }
        private double CellW => rw / 7.0;
        private double CellH => Math.Max(14, (H - gridY - (_tier == Full ? 16 : _tier == Compact ? 12 : 8)) / Rows());
        private double CellScale => Clamp(Math.Min(CellW / 40.0, CellH / 34.0), 0.5, 1.5);
        private Point CellCenter(DateTime d) { int idx = (int)Time.DaysBetween(GridStart(), d); return new Point(rx + (idx % 7 + 0.5) * CellW, gridY + (idx / 7 + 0.5) * CellH); }
        private DateTime? BaseDateAt(double x, double y)
        {
            double cw = CellW, ch = CellH; if (x < rx || x >= rx + rw || y < gridY || y >= gridY + ch * Rows()) return null;
            int col = (int)((x - rx) / cw), row = (int)((y - gridY) / ch); var d = GridStart().AddDays(row * 7 + col);
            return d.Month == MonthShown().Month ? d : null;
        }

        // --------------------------------------------------------------- data
        private void RefreshData()
        {
            _today = Time.Today(); _byDay.Clear(); _hot.Clear(); var start = GridStart();
            for (int i = 0; i < 42; i++) { var d = start.AddDays(i); _byDay[d] = Ctx.S.Tasks.ForDay(d); }
            if (_focus != null && !_byDay.ContainsKey(_focus.Value)) _byDay[_focus.Value] = Ctx.S.Tasks.ForDay(_focus.Value);
            if (_lastFocus != null && !_byDay.ContainsKey(_lastFocus.Value)) _byDay[_lastFocus.Value] = Ctx.S.Tasks.ForDay(_lastFocus.Value);
            foreach (var l in _byDay.Values) foreach (var t in l)
            {
                if (t.IsCompleted || t.Deadline == null) continue; var lv = Ctx.S.Urgency.Evaluate(t).Level;
                if (lv == UrgencyLevel.Critical || lv == UrgencyLevel.Overdue) _hot.Add(t.Id);
            }
            ScheduleData(); UpdateAnim(); InvalidateVisual();
        }
        /// <summary>Next moment the picture can change by itself: a task turning critical / overdue, or the date rolling over.</summary>
        private void ScheduleData()
        {
            _dataT?.Dispose(); var now = DateTime.Now; var next = now.Date.AddDays(1); int critH = Ctx.S.Settings.GetInt(SettingKeys.CriticalHours, 24);
            foreach (var t in Ctx.S.Tasks.All()) { if (t.IsCompleted || t.Deadline == null) continue; var dl = t.DeadlineDT!.Value; foreach (var c in new[] { dl.AddHours(-critH), dl, t.IsDueDayOnly ? t.DeadlineDate!.Value : dl }) if (c > now && c < next) next = c; }
            _dataT = Scheduler.After(next - now + TimeSpan.FromSeconds(1), () => Dispatcher.BeginInvoke(RefreshData));
        }
        private List<TaskItem> TasksOn(DateTime d) => _byDay.TryGetValue(d, out var l) ? l : new List<TaskItem>();

        // Repaints for idle motion (bob, urgent pulse) only while the lens is up or an urgent task exists. Idle = no timer.
        private void UpdateAnim()
        {
            bool zooming = _focus != null || _f.Value > 0.01; bool need = !Animator.ReduceMotion && (zooming || _hot.Count > 0); _animDelay = zooming ? 33 : 100;
            if (need && !_animOn) { _animOn = true; TickAnim(); } else if (!need) { _animOn = false; _animT?.Dispose(); }
        }
        private void TickAnim() { if (!_animOn) return; InvalidateVisual(); _animT?.Dispose(); _animT = Scheduler.After(TimeSpan.FromMilliseconds(_animDelay), TickAnim); }

        private void FocusOn(DateTime? d)
        {
            if (d == null) { _focus = null; _f.To(0); }
            else
            {
                ComputeLayout(); var c = CellCenter(d.Value); bool first = _focus == null && _f.Value < 0.02;
                if (_focus != d) { _page = 0; _focusStartMs = _since.ElapsedMilliseconds; }
                _focus = d; _lastFocus = d;
                if (first) { _fx.Snap(c.X); _fy.Snap(c.Y); } else { _fx.To(c.X); _fy.To(c.Y); }
                if (!_byDay.ContainsKey(d.Value)) _byDay[d.Value] = Ctx.S.Tasks.ForDay(d.Value);
                _f.To(1);
            }
            UpdateAnim(); InvalidateVisual();
        }
        private void ShiftMonth(int delta) { _monthOffset += delta; FocusOn(null); RefreshData(); }

        // -------------------------------------------------------------- input
        private int EdgesAt(Point p) { double ring = Math.Max(10, M * _s) + 2; int e = 0; if (p.X < ring) e |= 1; if (p.X > ActualWidth - ring) e |= 2; if (p.Y < ring) e |= 4; if (p.Y > ActualHeight - ring) e |= 8; return e; }
        private static Cursor CursorFor(int e) => e switch { 1 or 2 => Cursors.SizeWE, 4 or 8 => Cursors.SizeNS, 5 or 10 => Cursors.SizeNWSE, 6 or 9 => Cursors.SizeNESW, _ => Cursors.Arrow };
        private Hit? HitAt(Point p) { double x = p.X / _s - M, y = p.Y / _s - M; for (int i = _hits.Count - 1; i >= 0; i--) if (_hits[i].Contains(x, y)) return _hits[i]; return null; }

        protected override void OnMouseEnter(MouseEventArgs e) { _leaveT?.Dispose(); base.OnMouseEnter(e); }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            if (_pressed && e.LeftButton == MouseButtonState.Pressed)
            {
                var now = PointToScreen(p); double dx = now.X - _pressScreen.X, dy = now.Y - _pressScreen.Y;
                if (!_dragged && Math.Abs(dx) + Math.Abs(dy) < 4) return; _dragged = true;
                if (_resizeEdges != 0) ResizeTo(dx, dy); else { _win.Left = _pressBounds.X + dx; _win.Top = _pressBounds.Y + dy; }
                return;
            }
            ComputeLayout(); double x = p.X / _s - M, y = p.Y / _s - M; _leaveT?.Dispose();
            int edges = EdgesAt(p);
            if (edges != 0) { Cursor = CursorFor(edges); _hover = null; _hoverDate = null; _dwellT?.Dispose(); InvalidateVisual(); return; }
            var d = BaseDateAt(x, y);
            if (d != _hoverDate) { _hoverDate = d; InvalidateVisual(); }
            if (d != null)
            {
                if (d != _focus && d != _pendingDate) { _pendingDate = d; _dwellT?.Dispose(); _dwellT = Scheduler.After(TimeSpan.FromMilliseconds(_focus == null ? 70 : 110), () => { if (_pendingDate != null) FocusOn(_pendingDate); }); }
                else if (d == _focus) { _dwellT?.Dispose(); _pendingDate = null; }
            }
            else { _dwellT?.Dispose(); _pendingDate = null; }
            var h = HitAt(p); _hover = h; Cursor = h != null ? Cursors.Hand : Cursors.Arrow; ToolTip = TipFor(p, h);
        }
        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _hover = null; _hoverDate = null; _dwellT?.Dispose(); _pendingDate = null; _leaveT?.Dispose(); _leaveT = Scheduler.After(TimeSpan.FromMilliseconds(380), () => FocusOn(null)); Cursor = Cursors.Arrow; InvalidateVisual();
        }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            var p = e.GetPosition(this); _pressed = true; _pressScreen = PointToScreen(p); _pressBounds = new Rect(_win.Left, _win.Top, _win.Width, _win.Height); _dragged = false; _resizeEdges = EdgesAt(p); CaptureMouse();
        }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_pressed) return; _pressed = false; ReleaseMouseCapture();
            if (_dragged) { _win.SaveBounds(); _dragged = false; _resizeEdges = 0; _win.PlaceAboveDesktop(); return; }
            _resizeEdges = 0; Click(HitAt(e.GetPosition(this))); _win.PlaceAboveDesktop();
        }
        protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) { var p = PointToScreen(e.GetPosition(this)); Menu((int)p.X, (int)p.Y, HitAt(e.GetPosition(this))); }
        protected override void OnMouseWheel(MouseWheelEventArgs e) => ShiftMonth(e.Delta < 0 ? 1 : -1);

        private void ResizeTo(double dx, double dy)
        {
            var b = _pressBounds;
            if ((_resizeEdges & 1) != 0) { b.X += dx; b.Width -= dx; } if ((_resizeEdges & 2) != 0) b.Width += dx;
            if ((_resizeEdges & 4) != 0) { b.Y += dy; b.Height -= dy; } if ((_resizeEdges & 8) != 0) b.Height += dy;
            if (b.Width < MinW) { if ((_resizeEdges & 1) != 0) b.X -= MinW - b.Width; b.Width = MinW; }
            if (b.Height < MinH) { if ((_resizeEdges & 4) != 0) b.Y -= MinH - b.Height; b.Height = MinH; }
            b.Width = Math.Min(b.Width, MaxW); b.Height = Math.Min(b.Height, MaxH);
            _win.Left = b.X; _win.Top = b.Y; _win.Width = b.Width; _win.Height = b.Height;
        }

        private void Click(Hit? h)
        {
            if (h == null) return;
            switch (h.Kind)
            {
                case Kind.Prev: ShiftMonth(-1); break; case Kind.Next: ShiftMonth(1); break;
                case Kind.Month: _monthOffset = 0; FocusOn(null); RefreshData(); break;
                case Kind.More: _page++; _focusStartMs = _since.ElapsedMilliseconds - 200; InvalidateVisual(); break;
                case Kind.Add: case Kind.NewBtn: { var d = h.Date ?? _focus ?? _today; Ctx.Win?.ShowFromTray(); Ctx.NewTask(d.AddHours(9), d.AddHours(10)); break; }
                case Kind.Check: TaskActions.Toggle(h.Task!); break;
                case Kind.Bubble: Ctx.Win?.ShowFromTray(); TaskActions.Open(h.Task!); break;
            }
        }

        private void Menu(int sx, int sy, Hit? under)
        {
            var st = Ctx.S.Settings; var items = new List<PopMenu.Item> { new("Open FocusFlow", () => Ctx.Win?.ShowFromTray()), new("New task", () => { Ctx.Win?.ShowFromTray(); Ctx.NewTask(); }), new("", () => { }, false, true) };
            if (under?.Task != null) { var t = under.Task; items.Add(new(t.IsCompleted ? "Reopen task" : "Mark task complete", () => TaskActions.Toggle(t))); items.Add(new("Edit task…", () => { Ctx.Win?.ShowFromTray(); TaskActions.Open(t); })); items.Add(new("", () => { }, false, true)); }
            foreach (var n in WidgetPalettes.Names()) items.Add(new("Colour: " + n, () => st.Set(SettingKeys.WidgetPalette, n)));
            items.Add(new("", () => { }, false, true));
            foreach (int v in new[] { 100, 92, 80, 65, 50 }) items.Add(new(v + "% solid", () => st.Set(SettingKeys.WidgetOpacity, v)));
            items.Add(new("", () => { }, false, true));
            items.Add(new("Reset size", () => { st.RemoveQuiet(SettingKeys.WidgetW); st.RemoveQuiet(SettingKeys.WidgetH); _win.ResetSize(); }));
            items.Add(new("Hide widget", () => st.Set(SettingKeys.WidgetEnabled, false))); items.Add(new("Quit FocusFlow", () => App.Quit(), true));
            new TrayMenuWindow(items, sx, sy + 200).Show();
        }

        private string? TipFor(Point p, Hit? h)
        {
            if (h != null && h.Kind == Kind.Bubble) return h.Task!.Title;
            if (_tier == Full) return null; var d = BaseDateAt(p.X / _s - M, p.Y / _s - M); if (d == null) return null;
            var sb = new System.Text.StringBuilder(Time.DateLong(d.Value)); var l = TasksOn(d.Value); if (l.Count == 0) sb.Append("\nNothing planned"); int n = 0;
            foreach (var t in l) { if (n++ >= 6) { sb.Append("\n+ ").Append(l.Count - 6).Append(" more"); break; } string title = t.Title.Length > 36 ? t.Title[..35] + "…" : t.Title; sb.Append('\n').Append(t.IsCompleted ? "✓ " : "• ").Append(title).Append("  ").Append(Label(t, d.Value)); }
            return sb.ToString();
        }

        // ------------------------------------------------------------ painting
        protected override void Paint(DrawingContext dc, Rect r)
        {
            ComputeLayout(); _hits.Clear(); dc.DrawRectangle(Brushes.Transparent, null, r);
            dc.PushTransform(new ScaleTransform(_s, _s));
            double arc = _tier == Mini ? 22 : 34; var card = new Rect(M, M, W, H);
            var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, W + 2 * M, H + 2 * M)), new RectangleGeometry(card, arc, arc));
            dc.PushClip(outside); G.Shadow(dc, card, arc, M - 2, 76, 5); dc.Pop();
            G.Rr(dc, card, arc, _pal.Bg.WithAlpha(_bgOpacity)); G.Rr(dc, new Rect(M + 0.5, M + 0.5, W - 1, H - 1), arc, null, _pal.Text.WithAlpha(0.10), 1);
            dc.PushTransform(new TranslateTransform(M, M)); dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H), arc, arc));
            if (_tier == Full) PaintLeft(dc); PaintMonth(dc);
            dc.Pop(); dc.Pop(); dc.Pop();
        }

        private static string Label(TaskItem t, DateTime d)
        {
            if (t.IsCompleted) return "Done"; if (t.IsDayEvent) return d == Time.Today() ? "Today" : "";
            if (t.Start == null) return t.IsDueDayOnly ? (d == Time.Today() ? "Due today" : "Due") : "Due " + Time.TimeText(t.DeadlineDT!.Value);
            if (t.AllDay) return "All day"; if (t.ScheduledDate != d) return "Continues"; return Time.TimeText(t.StartDT!.Value);
        }
        private static string Ddd(DateTime d) => d.ToString("ddd", CultureInfo.InvariantCulture); private static string Mmm(DateTime d) => d.ToString("MMM", CultureInfo.InvariantCulture);

        private void PaintLeft(DrawingContext dc)
        {
            double k = Clamp(_f.Value, 0, 1.05), kc = Clamp(_f.Value, 0, 1); bool focused = _focus != null || _f.Value > 0.02;
            var d = focused && _lastFocus != null ? _lastFocus.Value : _today; var list = TasksOn(d); int open = list.Count(t => !t.IsCompleted), urgent = list.Count(t => _hot.Contains(t.Id)); const int px = 30;
            double hs = Lerp(34, 20, k), hy = Lerp(52, 40, k); hs = Math.Min(hs, (leftW - 90) / 4.4);
            string wd = Ddd(d), mo = Mmm(d); double w1 = G.Base(dc, wd, px, hy, hs, FontWeights.SemiBold, _pal.Accent); G.Base(dc, " " + mo, px + G.Measure(wd, hs, FontWeights.SemiBold), hy, hs, FontWeights.SemiBold, _pal.Text2);
            string num = d.Day.ToString(); double bigMax = Math.Min(150, (leftW - 20) / (num.Length * 0.62));
            double ns = Lerp(Clamp(Math.Min(H * 0.5, bigMax), 70, 150), 70, k), ny = Lerp(H - 64, 112, k);
            G.Base(dc, num, px - 4, ny, ns, FontWeights.SemiBold, _pal.Text); double numW = G.Measure(num, ns, FontWeights.SemiBold);
            string summary = open == 0 ? (list.Count == 0 ? "Nothing planned" : "All done") : open + (open == 1 ? " task" : " tasks") + (focused ? "" : " today");
            double sx = Lerp(px, px + numW + 12, k), sy = Lerp(H - 28, 88, k), ss = Lerp(15, 16, k);
            G.Base(dc, summary, sx, sy, ss, FontWeights.Normal, _pal.Text2);
            if (urgent > 0)
            {
                string u = urgent + " urgent";
                if (kc > 0.5) G.Base(dc, u, sx, sy + 20, 14, FontWeights.SemiBold, Theme.Danger); else G.Base(dc, u, sx + G.Measure(summary, 15, FontWeights.Normal) + 10, sy, 14, FontWeights.SemiBold, Theme.Danger);
            }
            double bx = leftW - 40, by = 14; bool hvp = _hover?.Kind == Kind.NewBtn;
            dc.DrawEllipse(G.B(_pal.Accent.WithAlpha(hvp ? 0.34 : 0.20)), null, new Point(bx + 14, by + 14), 14, 14);
            dc.DrawLine(G.P(_pal.Accent, 2, true), new Point(bx + 8.5, by + 14), new Point(bx + 19.5, by + 14)); dc.DrawLine(G.P(_pal.Accent, 2, true), new Point(bx + 14, by + 8.5), new Point(bx + 14, by + 19.5));
            _hits.Add(new Hit(Kind.NewBtn, new Rect(bx, by, 28, 28), true, d, null));
            if (kc < 0.02) return;
            PaintBubbles(dc, d, list, kc);
        }

        private void PaintBubbles(DrawingContext dc, DateTime d, List<TaskItem> list, double alpha)
        {
            double nowSec = _since.ElapsedMilliseconds / 1000.0, sinceMs = _since.ElapsedMilliseconds - _focusStartMs; bool still = Animator.ReduceMotion;
            dc.PushOpacity(Clamp(alpha, 0, 1)); const int px = 30, y0 = 138;
            if (list.Count == 0)
            {
                Pill(dc, px, y0, "Nothing planned", _pal.Text2, _pal.Text.WithAlpha(0.07));
                if (H >= 262)
                {
                    var r = new Rect(px + 8, y0 + 44, 130, 30); bool hv = _hover?.Kind == Kind.Add;
                    G.Rr(dc, r, 30, _pal.Accent.WithAlpha(hv ? 0.34 : 0.22)); G.Base(dc, "+  Add a task", r.X + 16, r.Y + 20, 13, FontWeights.SemiBold, _pal.Accent); _hits.Add(new Hit(Kind.Add, r, false, d, null));
                }
                dc.Pop(); return;
            }
            int fit = (int)Math.Max(1, Math.Min(6, (H - y0 - 10) / 34)); int per = list.Count <= fit ? list.Count : (int)Math.Max(1, Math.Min(6, (H - y0 - 34) / 34));
            int pages = (list.Count + per - 1) / per; int pg = ((_page % pages) + pages) % pages; int from = pg * per, to = Math.Min(list.Count, from + per);
            for (int i = from; i < to; i++)
            {
                var t = list[i]; int slot = i - from; double tt = still ? 1 : Clamp((sinceMs - 70.0 * slot) / 450.0, 0, 1); if (tt <= 0) continue;
                double sc = still ? 1 : EaseOutBack(tt); double bob = still ? 0 : Math.Sin(nowSec * 1.7 + slot * 1.3) * 1.8;
                double x = px + (slot % 2 == 1 ? 12 : 0), y = y0 + slot * 34 + bob; var rect = Bubble(dc, t, d, x, y, sc, tt);
                if (tt > 0.85) { _hits.Add(new Hit(Kind.Bubble, rect, false, d, t)); _hits.Add(new Hit(Kind.Check, new Rect(rect.X + 2, rect.Y + 2, 26, 26), true, d, t)); }
            }
            if (pages > 1)
            {
                int yy = y0 + per * 34 + 14; G.Base(dc, "Page " + (pg + 1) + " of " + pages + "  ·  click for more", px + 6, yy, 12, FontWeights.SemiBold, _pal.Accent);
                _hits.Add(new Hit(Kind.More, new Rect(px, yy - 14, 190, 20), false, d, null));
            }
            dc.Pop();
        }

        private Rect Bubble(DrawingContext dc, TaskItem t, DateTime d, double x, double y, double sc, double tt)
        {
            var bs = TaskVisualsModel.Base(t, Ctx.S.Categories); bool done = t.IsCompleted, isHot = _hot.Contains(t.Id); string label = Label(t, d);
            double lw = G.Measure(label, 11, FontWeights.Normal); int h = 30; int maxW = (int)(leftW - 6 - x); double tw = G.Measure(t.Title, 13, FontWeights.SemiBold);
            int want = (int)(14 + 8 + 12 + tw + 10 + lw + 14 + (isHot ? 16 : 0)); int w = Math.Min(maxW, Math.Max(120, want));
            double cx = x, cy = y + h / 2.0;
            dc.PushTransform(new TranslateTransform(cx, cy)); dc.PushTransform(new ScaleTransform(sc, sc)); dc.PushTransform(new TranslateTransform(-cx, -cy)); dc.PushOpacity(Clamp(tt * 1.6, 0, 1));
            var rect = new Rect(x, y, w, h);
            G.Rr(dc, rect, h, Rgba.Mix(_pal.Bg, bs, done ? 0.14 : 0.30));
            double pulse = isHot && !Animator.ReduceMotion ? 0.55 + 0.45 * Math.Sin(_since.ElapsedMilliseconds / 1000.0 * 4.0) : 1;
            G.Rr(dc, new Rect(x + 0.5, y + 0.5, w - 1, h - 1), h, null, isHot ? Theme.Danger.WithAlpha(0.9 * pulse) : bs.WithAlpha(0.45), isHot ? 1.6 : 1);
            dc.DrawEllipse(G.B(done ? bs.WithAlpha(0.6) : bs), null, new Point(x + 15, y + 15), 7, 7);
            if (done) G.DrawIcon(dc, "check", new Rect(x + 10, y + 10, 10, 10), Rgba.White, 2.4);
            double avail = w - 14 - 8 - 12 - 10 - lw - 14 - (isHot ? 16 : 0); int tx = (int)x + 32, ty = (int)y + 19;
            var ft = G.Text(t.Title, 13, FontWeights.SemiBold, done ? _pal.Text2 : _pal.Text, Math.Max(10, avail)); dc.DrawText(ft, new Point(tx, ty - ft.Baseline));
            if (done) dc.DrawLine(G.P(_pal.Text2, 1), new Point(tx, ty - 4), new Point(tx + Math.Min(tw, avail), ty - 4));
            G.Base(dc, label, x + w - 14 - lw - (isHot ? 16 : 0), y + 19, 11, FontWeights.Normal, isHot ? Theme.Danger : _pal.Text2);
            if (isHot) G.DrawIcon(dc, "flame", new Rect(x + w - 28, y + 8, 14, 14), Theme.Danger, 2, true);
            dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
            return rect;
        }
        private void Pill(DrawingContext dc, double x, double y, string text, Rgba fg, Rgba bg) { double w = G.Measure(text, 13, FontWeights.SemiBold) + 32; G.Rr(dc, new Rect(x, y, w, 30), 30, bg); G.Base(dc, text, x + 16, y + 20, 13, FontWeights.SemiBold, fg); }

        private void PaintMonth(DrawingContext dc)
        {
            var first = MonthShown(); bool thisYear = first.Year == _today.Year;
            string title = _tier == Mini ? Mmm(first).ToUpperInvariant() : first.ToString("MMMM", CultureInfo.InvariantCulture).ToUpperInvariant() + (thisYear ? "" : " " + first.Year);
            double tsz = _tier == Full ? 17 : _tier == Compact ? 15 : 12, ty = _tier == Full ? 38 : _tier == Compact ? 32 : 22;
            double tw = G.Base(dc, title, rx, ty, tsz, FontWeights.Bold, _pal.Accent); _hits.Add(new Hit(Kind.Month, new Rect(rx - 4, ty - 18, tw + 8, 24), false, null, null));
            if (_tier == Compact && tw < rw - 120)
            {
                double ny = ty - 18, bx = rx + rw - 82; bool hvp = _hover?.Kind == Kind.NewBtn;
                dc.DrawEllipse(G.B(_pal.Accent.WithAlpha(hvp ? 0.34 : 0.20)), null, new Point(bx + 12, ny + 12), 12, 12);
                dc.DrawLine(G.P(_pal.Accent, 1.8, true), new Point(bx + 7, ny + 12), new Point(bx + 17, ny + 12)); dc.DrawLine(G.P(_pal.Accent, 1.8, true), new Point(bx + 12, ny + 7), new Point(bx + 12, ny + 17));
                _hits.Add(new Hit(Kind.NewBtn, new Rect(bx, ny, 24, 24), true, _focus ?? _today, null));
            }
            if (_tier != Mini)
            {
                double ny = ty - 18;
                foreach (var (rc, kind, icon) in new[] { (new Rect(rx + rw - 52, ny, 24, 24), Kind.Prev, "left"), (new Rect(rx + rw - 24, ny, 24, 24), Kind.Next, "right") })
                {
                    if (_hover?.Kind == kind) dc.DrawEllipse(G.B(_pal.Text.WithAlpha(0.12)), null, new Point(rc.X + 12, rc.Y + 12), 12, 12);
                    G.DrawIcon(dc, icon, new Rect(rc.X + 5, rc.Y + 5, 14, 14), _pal.Text2, 2); _hits.Add(new Hit(kind, rc, true, null, null));
                }
            }
            double cw = CellW, ch = CellH, cs = CellScale;
            if (_tier != Mini)
            {
                var ws = WeekStart(); double fs = Clamp(13 * cs, 10, 16);
                for (int i = 0; i < 7; i++)
                {
                    var dw = (DayOfWeek)(((int)ws + i) % 7); bool we = dw == DayOfWeek.Saturday || dw == DayOfWeek.Sunday; string c = dw.ToString()[..1].ToUpperInvariant();
                    G.Base(dc, c, rx + (i + 0.5) * cw - G.Measure(c, fs, FontWeights.SemiBold) / 2, gridY - 12, fs, FontWeights.SemiBold, we ? _pal.Text2 : _pal.Text);
                }
            }
            double k = Clamp(_f.Value, 0, 1.08); bool lens = k > 0.004; double lx = _fx.Value, ly = _fy.Value; var start = GridStart();
            var cells = new List<(DateTime D, double X, double Y, double Mag, double A)>();
            for (int i = 0; i < Rows() * 7; i++)
            {
                var d = start.AddDays(i); if (d.Month != first.Month) continue; var c = CellCenter(d); double mag = 1, ppx = c.X, ppy = c.Y, al = 1;
                if (lens && _lastFocus != null)
                {
                    double dx = (c.X - lx) / cw, dy = (c.Y - ly) / ch, d2 = dx * dx + dy * dy;
                    mag = 1 + k * 1.1 * Math.Exp(-d2 / (2 * 0.85 * 0.85)); double push = 1 + k * 0.40 * Math.Exp(-d2 / (2 * 1.05 * 1.05));
                    ppx = lx + (c.X - lx) * push; ppy = ly + (c.Y - ly) * push; double rad = 14 * mag * cs;
                    ppx = Clamp(ppx, rx - 4 + rad, rx + rw + 4 - rad); ppy = Clamp(ppy, gridY - 4 + rad, H - 4 - rad);
                    al = 1 - 0.38 * Math.Min(1, k) * (1 - Math.Exp(-d2 / (2 * 1.6 * 1.6)));
                }
                cells.Add((d, ppx, ppy, mag, al));
            }
            foreach (var c in cells.OrderBy(c => c.Mag)) PaintDay(dc, c.D, c.X, c.Y, c.Mag * cs, c.A, cw, ch);
        }

        private void PaintDay(DrawingContext dc, DateTime d, double x, double y, double mag, double alpha, double cw, double ch)
        {
            dc.PushOpacity(Clamp(alpha, 0, 1)); bool isToday = d == _today, sel = d == _focus, weekend = d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday, hv = d == _hoverDate && !sel; double r = 14.5;
            dc.PushTransform(new TranslateTransform(x, y)); dc.PushTransform(new ScaleTransform(mag, mag)); double ny = -3;
            if (isToday) dc.DrawEllipse(G.B(_pal.Accent), null, new Point(0, ny), r, r);
            else if (sel) dc.DrawEllipse(G.B(_pal.Accent.WithAlpha(0.20)), null, new Point(0, ny), r, r);
            else if (hv) dc.DrawEllipse(G.B(_pal.Text.WithAlpha(0.12)), null, new Point(0, ny), r, r);
            if (sel) dc.DrawEllipse(null, G.P(isToday ? OnAccent.WithAlpha(0.85) : _pal.Accent, 1.6), new Point(0, ny), r - 0.8, r - 0.8);
            string str = d.Day.ToString(); var w = isToday || sel ? FontWeights.SemiBold : FontWeights.Normal; var col = isToday ? OnAccent : weekend ? _pal.Text2 : _pal.Text;
            var ft = G.Text(str, 15, w, col); dc.DrawText(ft, new Point(-ft.WidthIncludingTrailingWhitespace / 2, ny - ft.Height / 2));
            var list = TasksOn(d);
            if (list.Count > 0 && ch >= 17)
            {
                int n = Math.Min(3, list.Count); double gap = 6.2, x0 = -(n - 1) * gap / 2.0, dy = 14.5;
                var sorted = list.OrderBy(t => !_hot.Contains(t.Id)).ThenBy(t => t.IsCompleted).ToList();
                for (int i = 0; i < n; i++)
                {
                    var t = sorted[i]; bool h2 = _hot.Contains(t.Id); var c = h2 ? Theme.Danger : TaskVisualsModel.Base(t, Ctx.S.Categories); double a = t.IsCompleted ? 0.35 : 1;
                    if (h2 && !Animator.ReduceMotion) a = 0.6 + 0.4 * Math.Sin(_since.ElapsedMilliseconds / 1000.0 * 4.0 + i);
                    dc.DrawEllipse(G.B(c.WithAlpha(Clamp(a, 0, 1))), null, new Point(x0 + i * gap, dy), 2, 2);
                }
            }
            dc.Pop(); dc.Pop(); dc.Pop();
        }
    }
}
