using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.Animation;
using FocusFlow.App.Ui;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

internal sealed class SessionRow : Ff
{
    private readonly FocusSession _s;
    public SessionRow(FocusSession s) { _s = s; Height = 48; Margin = new Thickness(0, 0, 0, 6); IsHitTestVisible = false; }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Rr(dc, new Rect(0.5, 0.5, r.Width - 1, r.Height - 1), 14, Theme.Surface, Theme.Separator, 1);
        G.DrawIcon(dc, _s.Completed ? "check" : "clock", new Rect(16, r.Height / 2 - 9, 18, 18), _s.Completed ? Theme.Success : Theme.Text3, 1.9);
        var t = _s.TaskId == null ? null : Ctx.S.Tasks.Get(_s.TaskId.Value);
        string dur = Time.Seconds(_s.ActualSeconds); double dw = G.Measure(dur, 13, FontWeights.SemiBold);
        G.StrIn(dc, t?.Title ?? "Free focus", new Rect(46, 0, r.Width - 46 - dw - 150, r.Height), 13, FontWeights.SemiBold, Theme.Text);
        var dt = Time.Dt(_s.StartedAt);
        G.StrIn(dc, Time.RelativeDay(dt.Date) + ", " + Time.TimeText(dt), new Rect(r.Width - dw - 160, 0, 150, r.Height), 12, FontWeights.Normal, Theme.Text2, TextAlignment.Right);
        G.StrIn(dc, dur, new Rect(r.Width - dw - 12, 0, dw, r.Height), 13, FontWeights.SemiBold, Theme.Text, TextAlignment.Right);
    }
}

/// <summary>Power Mode setup: duration presets, custom minutes, optional task, then start.</summary>
internal sealed class FocusPage : Page
{
    public static long? PendingTask;
    private static readonly int[] Presets = { 15, 25, 30, 45, 60, 90 };
    private readonly Segmented _presets; private readonly Field _minutes = new("", 36); private readonly Dropdown _task = new(new[] { "No task (free focus)" }, 0);
    private readonly StackPanel _history = new(); private readonly Lbl _today = Lbl.Sub(""); private readonly List<TaskItem> _choices = new(); private bool _syncing;

    public FocusPage()
    {
        int last = Ctx.S.Settings.GetInt(SettingKeys.FocusLastMinutes, 25); int idx = 1; for (int i = 0; i < Presets.Length; i++) if (Presets[i] == last) idx = i;
        _presets = new Segmented(new[] { "15", "25", "30", "45", "60", "90" }, idx, i => { _syncing = true; _minutes.Text = Presets[i].ToString(); _syncing = false; });
        _minutes.Text = last.ToString(); _minutes.Width = 110; _minutes.HorizontalAlignment = HorizontalAlignment.Left;
        _minutes.TextChanged += () => { if (_syncing) return; if (int.TryParse(_minutes.Text, out var v)) { int k = Array.IndexOf(Presets, v); if (k >= 0) _presets.SetSilently(k); } };
        var page = new StackPanel { Margin = new Thickness(28, 26, 28, 30) };
        page.Children.Add(Lbl.Title("Power Mode")); page.Children.Add(Pad(Lbl.Sub("One task, one timer, nothing else on screen."), 0, 2, 0, 0));
        var card = new Card { Padding = new Thickness(24), Width = 520, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 18, 0, 0) };
        var c = new StackPanel();
        c.Children.Add(Lbl.Heading("Duration")); c.Children.Add(Pad(_presets, 0, 10, 0, 0) is var p ? p : _presets);
        var cm = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        cm.Children.Add(new Lbl("Custom", 13, FontWeights.Normal, Role.Text2) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }); cm.Children.Add(_minutes); cm.Children.Add(new Lbl("min", 13, FontWeights.Normal, Role.Text2) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
        cm.Children.Add(Pad(new Btn("", BtnKind.Secondary, "left", () => Bump(-5)) { Width = 36 }, 10, 0, 0, 0)); cm.Children.Add(Pad(new Btn("", BtnKind.Secondary, "plus", () => Bump(5)) { Width = 36 }, 6, 0, 0, 0));
        c.Children.Add(cm);
        c.Children.Add(Pad(Lbl.Heading("Focus on"), 0, 22, 0, 0)); _task.HorizontalAlignment = HorizontalAlignment.Stretch; c.Children.Add(Pad(_task, 0, 10, 0, 0));
        c.Children.Add(Pad(new Lbl("Starting a session never completes the task for you.", 12, FontWeights.Normal, Role.Text3), 0, 8, 0, 0));
        var start = new Btn("Start focus session", BtnKind.Primary, "play", Begin) { Height = 46, HorizontalAlignment = HorizontalAlignment.Stretch }; c.Children.Add(Pad(start, 0, 22, 0, 0));
        card.Child = c; page.Children.Add(card);
        page.Children.Add(Pad(Lbl.Heading("Recent sessions"), 0, 26, 0, 0)); page.Children.Add(Pad(_today, 0, 2, 0, 8)); page.Children.Add(_history);
        Children.Add(Scroll(page));
    }
    private void Bump(int d) { int v = int.TryParse(_minutes.Text, out var x) ? x : 25; _minutes.Text = Math.Max(1, Math.Min(600, v + d)).ToString(); }
    protected override void Subscribe() { base.Subscribe(); Watch(Ctx.S.Focus); }
    private void Begin()
    {
        int idx = _task.Selected; long? id = idx > 0 && idx <= _choices.Count ? _choices[idx - 1].Id : null;
        int m = int.TryParse(_minutes.Text.Trim(), out var v) ? Math.Max(1, Math.Min(600, v)) : 25;
        Ctx.S.Focus.Start(m, id);
    }
    public override void Refresh()
    {
        long? sel = _task.Selected > 0 && _task.Selected <= _choices.Count ? _choices[_task.Selected - 1].Id : null;
        if (PendingTask != null) { sel = PendingTask; PendingTask = null; }
        _choices.Clear(); _choices.AddRange(Ctx.S.Tasks.All().Where(t => !t.IsCompleted).OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase));
        var names = new List<string> { "No task (free focus)" }; names.AddRange(_choices.Select(t => t.Title));
        int pick = 0; for (int i = 0; i < _choices.Count; i++) if (sel == _choices[i].Id) pick = i + 1;
        _task.SetItems(names, pick);
        long today = Ctx.S.Analytics.Today().FocusSeconds; _today.Text = today == 0 ? "No focus time yet today." : Time.Seconds(today) + " focused today.";
        _history.Children.Clear(); var all = Ctx.S.Focus.Sessions();
        if (all.Count == 0) _history.Children.Add(new EmptyState("focus", "No sessions yet", "Your finished sessions will appear here."));
        foreach (var s in all.Take(8)) _history.Children.Add(new SessionRow(s));
    }
}

/// <summary>Full-window Power Mode (ImmersivePanel.java): ambient colour blobs, ring, light digits, controls, completion burst.</summary>
internal sealed class ImmersivePanel : Ff
{
    private static readonly Rgba Bg = Rgba.FromRgb(0x07070C);
    private readonly SpringValue _appear, _done, _burst; private FocusState _last = FocusState.Idle; private int _hover = -1;
    private readonly Rect[] _hit = new Rect[6]; private IDisposable? _tick; private Action? _afterHide;

    public ImmersivePanel()
    {
        _appear = Spring(0, 0.5, 0.95); _done = Spring(0, 0.7, 0.6); _burst = Spring(0, 1.1, 1.0); Focusable = true;
        Loaded += (_, _) => Tick(); Unloaded += (_, _) => _tick?.Dispose();
    }
    // Repaints while visible (digits change each second and the ambient light drifts). Stops as soon as the panel is removed.
    private void Tick() { InvalidateVisual(); _tick?.Dispose(); _tick = Scheduler.After(TimeSpan.FromMilliseconds(Animator.ReduceMotion ? 250 : 100), Tick); }
    public void Appear() { _appear.Snap(0); _appear.To(1); }
    public void Disappear(Action after) { _afterHide = after; _appear.OnSettled(() => { if (_appear.Target == 0 && _afterHide != null) { var a = _afterHide; _afterHide = null; a(); } }); _appear.To(0); }

    private int At(Point p) { for (int i = 0; i < _hit.Length; i++) if (_hit[i].Contains(p)) return i; return -1; }
    protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.GetPosition(this)); if (h != _hover) { _hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Arrow; InvalidateVisual(); } }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => Click(At(e.GetPosition(this)));

    public void HandleKey(Key k) { if (Ctx.Win?.Sheets.IsOpen == true) return; if (k == Key.Space) Click(0); else if (k == Key.Escape) Click(3); }
    private void Click(int i)
    {
        var f = Ctx.S.Focus; var st = f.State; bool fin = st == FocusState.Finished;
        switch (i)
        {
            case 0: if (st == FocusState.Running) f.Pause(); else if (st == FocusState.Paused) f.Resume(); break;
            case 1: if (!fin) f.Reset(); break;
            case 2: case 3:
                if (fin) { f.Dismiss(); return; }
                Ctx.OpenSheet(new ConfirmSheet("End this session?", "The time you've focused so far is saved. Your task is not marked complete.", "End session", false, f.Stop), 440); break;
            case 4: if (fin) { int m = (int)(f.PlannedMs / 60000); var tid = f.TaskId; f.Dismiss(); f.Start(m, tid); } break;
            case 5: if (fin) f.Dismiss(); break;
        }
    }

    private static void Blob(DrawingContext dc, double cx, double cy, double r, Rgba c, double a)
    {
        var br = new RadialGradientBrush(G.C(c.WithAlpha(a)), G.C(c.WithAlpha(0.0))); br.Freeze();
        dc.DrawEllipse(br, null, new Point(cx, cy), r, r);
    }

    protected override void Paint(DrawingContext dc, Rect r)
    {
        double w = r.Width, h = r.Height; dc.PushOpacity(Math.Max(0, Math.Min(1, _appear.Value)));
        dc.DrawRectangle(G.B(Bg), null, r);
        double t = Animator.ReduceMotion ? 0 : (DateTime.Now.Ticks / 10000) / 9000.0;
        Blob(dc, w * (0.30 + 0.12 * Math.Sin(t)), h * (0.35 + 0.10 * Math.Cos(t * 1.3)), w * 0.55, Theme.Accent, 0.30);
        Blob(dc, w * (0.75 + 0.10 * Math.Cos(t * 0.8)), h * (0.70 + 0.10 * Math.Sin(t * 1.1)), w * 0.50, Theme.Accent2, 0.28);
        Blob(dc, w * (0.55 + 0.08 * Math.Sin(t * 1.6)), h * (0.15 + 0.08 * Math.Cos(t)), w * 0.35, Theme.Accent3, 0.14);

        var f = Ctx.S.Focus; var st = f.State;
        if (st != _last) { if (st == FocusState.Finished) { _done.Snap(0); _done.To(1); _burst.Snap(0); _burst.To(1); } _last = st; }
        for (int i = 0; i < _hit.Length; i++) _hit[i] = Rect.Empty;
        bool fin = st == FocusState.Finished, paused = st == FocusState.Paused;
        double d = Math.Min(Math.Min(w * 0.5, h * 0.5), 520), cx = w / 2, cy = h * 0.43, sw = Math.Max(8, d * 0.032);
        long planned = Math.Max(1, f.PlannedMs); double prog = fin ? 1 : Math.Min(1, f.ElapsedMs() / (double)planned);
        dc.DrawEllipse(null, G.P(Rgba.Of(255, 255, 255, 26), sw, true), new Point(cx, cy), d / 2, d / 2);
        var ring = fin ? Rgba.FromRgb(0x30D158) : paused ? Rgba.Of(255, 255, 255, 120) : Rgba.Mix(Theme.Accent, Rgba.White, 0.35);
        if (prog > 0.001)
        {
            var arc = ChartMath.Arc(new Point(cx, cy), d / 2, -90, Math.Min(359.9, 360 * prog));
            dc.DrawGeometry(null, G.P(ring.WithAlpha(0.12), sw * 2.6, true), arc);
            dc.DrawGeometry(null, G.P(ring, sw, true), arc);
        }
        var task = f.TaskId == null ? null : Ctx.S.Tasks.Get(f.TaskId.Value);
        if (fin)
        {
            double s = Math.Max(0, _done.Value), ic = d * 0.28 * Math.Min(1.2, s);
            G.DrawIcon(dc, "check", new Rect(cx - ic / 2, cy - ic / 2 - d * 0.06, ic, ic), Rgba.FromRgb(0x30D158), 2.4);
            G.StrIn(dc, "Session complete", new Rect(0, cy + d * 0.2 - 22, w, 44), d * 0.075, FontWeights.SemiBold, Rgba.White, TextAlignment.Center);
            long mins = Time.JavaRound(planned / 60000.0);
            G.StrIn(dc, "You focused for " + Time.Minutes(mins) + (task != null ? " on " + task.Title : ""), new Rect(0, cy + d * 0.29 - 14, w, 28), Math.Max(13, d * 0.04), FontWeights.Normal, Rgba.Of(255, 255, 255, 170), TextAlignment.Center);
            double b = Math.Max(0, Math.Min(1, _burst.Value));
            for (int i = 0; i < 3; i++) { double p = Math.Max(0, Math.Min(1, b * 1.25 - i * 0.12)); if (p <= 0 || p >= 1) continue; double rr = d / 2 + p * d * 0.45; dc.DrawEllipse(null, G.P(Rgba.Of(0x30, 0xD1, 0x58, (int)(150 * (1 - p))), 2), new Point(cx, cy), rr, rr); }
            double by = cy + d / 2 + 56; Button(dc, 4, cx - 150, by, 190, 48, "Start another", true); Button(dc, 5, cx + 50, by, 100, 48, "Done", false);
        }
        else
        {
            long rem = (f.RemainingMs() + 999) / 1000; TimeText(dc, rem, cx, cy - d * 0.04, d);
            string cap = task != null ? task.Title : "Focus"; double cs = Math.Max(14, d * 0.055);
            G.StrIn(dc, cap, new Rect(cx - d * 0.4, cy + d * 0.20 - 16, d * 0.8, 32), cs, FontWeights.SemiBold, Rgba.Of(255, 255, 255, 220), TextAlignment.Center);
            G.StrIn(dc, paused ? "Paused" : "of " + Time.Minutes(Time.JavaRound(planned / 60000.0)), new Rect(0, cy + d * 0.28 - 12, w, 24), Math.Max(12, d * 0.038), FontWeights.Normal, paused ? Rgba.FromRgb(0xFF9F0A) : Rgba.Of(255, 255, 255, 120), TextAlignment.Center);
            double by = cy + d / 2 + 60; Circle(dc, 1, cx - 110, by, 44, "reset"); Circle(dc, 0, cx, by, 68, paused ? "play" : "pause"); Circle(dc, 2, cx + 110, by, 44, "stop");
        }
        Circle(dc, 3, w - 52, 52, 40, "x");
        dc.Pop();
    }

    private static void TimeText(DrawingContext dc, long secs, double cx, double cy, double d)
    {
        long h = secs / 3600, m = (secs % 3600) / 60, s = secs % 60;
        string t = h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m:00}:{s:00}"; double size = d * (h > 0 ? 0.2 : 0.27);
        var w = FontWeights.Light; double digit = 0; for (char c = '0'; c <= '9'; c++) digit = Math.Max(digit, G.Measure(c.ToString(), size, w));
        double total = t.Sum(c => c == ':' ? G.Measure(":", size, w) : digit); double x = cx - total / 2;
        var probe = G.Text("0", size, w, Rgba.White); double top = cy - probe.Height / 2;
        foreach (char c in t)
        {
            double cw = c == ':' ? G.Measure(":", size, w) : digit; double own = G.Measure(c.ToString(), size, w);
            dc.DrawText(G.Text(c.ToString(), size, w, Rgba.White), new Point(x + (cw - own) / 2, top)); x += cw;
        }
    }
    private void Circle(DrawingContext dc, int idx, double cx, double cy, double size, string icon)
    {
        _hit[idx] = new Rect(cx - size / 2, cy - size / 2, size, size); bool hv = _hover == idx;
        dc.DrawEllipse(G.B(Rgba.Of(255, 255, 255, hv ? 56 : 30)), null, new Point(cx, cy), size / 2, size / 2);
        double isz = size * (idx == 0 ? 0.42 : 0.5); G.DrawIcon(dc, icon, new Rect(cx - isz / 2, cy - isz / 2, isz, isz), Rgba.White, 2, icon is "play" or "stop");
    }
    private void Button(DrawingContext dc, int idx, double x, double y, double w, double h, string label, bool primary)
    {
        _hit[idx] = new Rect(x, y, w, h); bool hv = _hover == idx;
        var bg = primary ? (hv ? Rgba.Mix(Theme.Accent, Rgba.White, 0.18) : Theme.Accent) : Rgba.Of(255, 255, 255, hv ? 56 : 30);
        G.Rr(dc, new Rect(x, y, w, h), h, bg); G.StrIn(dc, label, new Rect(x, y, w, h), 15, FontWeights.SemiBold, primary ? Theme.OnAccent : Rgba.White, TextAlignment.Center);
    }
}
