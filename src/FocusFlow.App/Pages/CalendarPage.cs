using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.App.Ui;
using FocusFlow.Calendar;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

/// <summary>Weekday names, date numbers and the all-day / due-date chips above the grid.</summary>
internal sealed class TimeGridHeader : Ff
{
    private readonly TimeGridModel _m; private readonly List<(Rect R, TaskItem T)> _chips = new();
    public TimeGridHeader(TimeGridModel m) { _m = m; }
    public double Wanted() { int rows = Math.Max(1, _m.AllDay.Take(_m.Days).Select(l => l.Count).DefaultIfEmpty(0).Max()); return 60 + rows * 24 + 6; }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { var p = e.GetPosition(this); foreach (var (r, t) in _chips) if (r.Contains(p)) { TaskActions.Open(t); return; } }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        _chips.Clear(); int days = _m.Days; double cw = _m.ColW((int)r.Width);
        dc.DrawRectangle(G.B(Theme.Surface), null, r);
        G.Str(dc, "all-day", 10, r.Height - 20, 10, FontWeights.Normal, Theme.Text3);
        for (int c = 0; c < days; c++)
        {
            var d = _m.First.AddDays(c); double x = TimeGridModel.Gutter + c * cw; bool today = d == Time.Today();
            G.StrIn(dc, d.ToString("ddd", CultureInfo.InvariantCulture), new Rect(x, 10, cw, 18), 12, FontWeights.Normal, today ? Theme.Accent : Theme.Text2, TextAlignment.Center);
            if (today) dc.DrawEllipse(G.B(Theme.Accent), null, new Point(x + cw / 2, 46), 14, 14);
            G.StrIn(dc, d.Day.ToString(), new Rect(x, 32, cw, 28), 15, FontWeights.SemiBold, today ? Theme.OnAccent : Theme.Text, TextAlignment.Center);
            double y = 62;
            foreach (var t in _m.AllDay[c])
            {
                var b = TaskVisualsModel.Base(t, Ctx.S.Categories); var rect = new Rect(x + 3, y, cw - 6, 20);
                bool due = t.ShowsAsDueOn(d) || (t.Start == null && t.IsDueDayOnly && !t.IsDayEvent);
                if (due) G.Rr(dc, rect, 6, null, Theme.Success, 1.2); else G.Rr(dc, rect, 6, TaskVisualsModel.Fill(b).WithAlpha(t.IsCompleted ? 0.55 : 1));
                string label = due ? "Due: " + t.Title : t.Title;
                var ft = G.Text(label, 11, FontWeights.SemiBold, due ? Theme.Success : TaskVisualsModel.Ink(b), rect.Width - 10); dc.DrawText(ft, new Point(rect.X + 6, rect.Y + (20 - ft.Height) / 2));
                _chips.Add((rect, t)); y += 24;
            }
        }
        dc.DrawRectangle(G.B(Theme.Separator), null, new Rect(0, r.Height - 1, r.Width, 1));
    }
}

/// <summary>The scrolling 24-hour body with blocks, now-line, ghost and drag handling (TimeGridModel does the maths).</summary>
internal sealed class TimeGridBody : Ff
{
    private readonly TimeGridModel _m; private IDisposable? _tick; public ScrollViewer? Scroller;
    public TimeGridBody(TimeGridModel m) { _m = m; Height = 24 * TimeGridModel.HourH + 2; Loaded += (_, _) => Tick(); Unloaded += (_, _) => _tick?.Dispose(); }
    private void Tick() { _tick?.Dispose(); InvalidateVisual(); var n = DateTime.Now; _tick = Scheduler.After(TimeSpan.FromSeconds(61 - n.Second), Tick); }
    private int W => (int)ActualWidth;

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { var p = e.GetPosition(this); _m.UpdateRects(W); _m.Press((int)p.X, (int)p.Y, W); if (_m.Mode != GridMode.None) CaptureMouse(); InvalidateVisual(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
        {
            if (_m.Drag((int)p.X, (int)p.Y, W)) InvalidateVisual();
            if (Scroller != null) { var vp = e.GetPosition(Scroller); if (vp.Y < 30) Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset - 14); else if (vp.Y > Scroller.ActualHeight - 30) Scroller.ScrollToVerticalOffset(Scroller.VerticalOffset + 14); }
            return;
        }
        var h = _m.Hit((int)p.X, (int)p.Y); Cursor = h != null ? (TimeGridModel.OnResizeEdge(h, (int)p.Y) ? Cursors.SizeNS : Cursors.Hand) : (p.X >= TimeGridModel.Gutter ? Cursors.Cross : Cursors.Arrow);
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!IsMouseCaptured) return; ReleaseMouseCapture();
        var res = _m.Release(Ctx.S.Settings.GetInt(SettingKeys.DefaultDuration, 60)); InvalidateVisual();
        switch (res.Kind)
        {
            case TimeGridModel.ReleaseKind.OpenTask: TaskActions.Open(res.Task!); break;
            case TimeGridModel.ReleaseKind.Reschedule: Ctx.S.Tasks.Reschedule(res.Task!, res.Start, res.End); Ctx.Toast(res.Moved ? "Task moved" : "Task resized", "Undo", () => Ctx.S.Tasks.UndoLast()); break;
            case TimeGridModel.ReleaseKind.NewTask: Ctx.NewTask(res.Start, res.End); break;
        }
    }

    protected override void Paint(DrawingContext dc, Rect r)
    {
        int days = _m.Days, width = (int)r.Width; double cw = _m.ColW(width), hh = TimeGridModel.HourH; _m.UpdateRects(width);
        dc.DrawRectangle(G.B(Theme.Surface), null, r);
        for (int c = 0; c < days; c++) if (_m.First.AddDays(c) == Time.Today()) dc.DrawRectangle(G.B(Theme.Accent.WithAlpha(Theme.Dark ? 0.07 : 0.05)), null, new Rect(TimeGridModel.Gutter + c * cw, 0, cw, r.Height));
        for (int h = 0; h <= 24; h++)
        {
            double y = h * hh; dc.DrawLine(G.P(Theme.Separator, 1), new Point(TimeGridModel.Gutter, y), new Point(r.Width, y));
            if (h < 24) dc.DrawLine(G.P(Theme.Separator.WithAlpha(Theme.Separator.A / 2), 1), new Point(TimeGridModel.Gutter, y + hh / 2), new Point(r.Width, y + hh / 2));
            if (h > 0 && h < 24) G.StrIn(dc, Time.TimeText(DateTime.Today.AddHours(h)).Replace(":00", ""), new Rect(0, y - 9, TimeGridModel.Gutter - 8, 18), 11, FontWeights.Normal, Theme.Text3, TextAlignment.Right);
        }
        for (int c = 0; c <= days; c++) dc.DrawLine(G.P(Theme.Separator, 1), new Point(TimeGridModel.Gutter + c * cw, 0), new Point(TimeGridModel.Gutter + c * cw, r.Height));

        foreach (var p in _m.PlacedList.Where(x => !x.Deadline)) Block(dc, p);
        foreach (var p in _m.PlacedList.Where(x => x.Deadline)) Flag(dc, p, r.Width);

        if (_m.GhostStart != null && _m.GhostEnd != null)
        {
            var s = _m.GhostStart.Value; var e = _m.GhostEnd.Value;
            for (int c = 0; c < days; c++)
            {
                var d = _m.First.AddDays(c); var ds = d; var de = d.AddDays(1);
                if (e <= ds || s >= de) continue;
                var a = s > ds ? s : ds; var b = e < de ? e : de;
                double y0 = (a - ds).TotalMinutes * hh / 60, y1 = (b - ds).TotalMinutes * hh / 60;
                var rect = new Rect(TimeGridModel.Gutter + c * cw + 4, y0 + 1, cw - 8, Math.Max(18, y1 - y0 - 2));
                G.Rr(dc, rect, 6, Theme.Accent.WithAlpha(0.22), Theme.Accent, 1.5);
                if (a == s) G.Str(dc, Time.TimeText(s) + " – " + Time.TimeText(e), rect.X + 8, rect.Y + 4, 11, FontWeights.SemiBold, Theme.Accent);
            }
        }
        var now = DateTime.Now; int ci = (int)Time.DaysBetween(_m.First, now.Date);
        if (ci >= 0 && ci < days)
        {
            double y = now.TimeOfDay.TotalMinutes * hh / 60; var red = Theme.Danger;
            dc.DrawLine(G.P(red, 1.5), new Point(TimeGridModel.Gutter, y), new Point(r.Width, y));
            dc.DrawEllipse(G.B(red), null, new Point(TimeGridModel.Gutter + ci * cw, y), 4.5, 4.5);
            string tt = Time.TimeText(now); double pw = G.Measure(tt, 10, FontWeights.SemiBold) + 12; G.Rr(dc, new Rect(TimeGridModel.Gutter - pw - 4, y - 9, pw, 18), 9, red); G.StrIn(dc, tt, new Rect(TimeGridModel.Gutter - pw - 4, y - 9, pw, 18), 10, FontWeights.SemiBold, Rgba.White, TextAlignment.Center);
        }
    }

    private void Block(DrawingContext dc, Placed p)
    {
        var t = p.T; var b = TaskVisualsModel.Base(t, Ctx.S.Categories); double fade = t.IsCompleted ? 0.62 : 1; var rc = new Rect(p.R.X, p.R.Y, p.R.W, p.R.H);
        G.Rr(dc, rc, 6, TaskVisualsModel.Fill(b).WithAlpha(fade));
        dc.PushClip(new RectangleGeometry(rc, 6, 6)); dc.DrawRectangle(G.B(b.WithAlpha(fade)), null, new Rect(rc.X, rc.Y, 4, rc.Height)); dc.Pop();
        var ink = TaskVisualsModel.Ink(b).WithAlpha(fade);
        var ft = G.Text(t.Title, 12, FontWeights.SemiBold, ink, Math.Max(10, rc.Width - 18)); dc.DrawText(ft, new Point(rc.X + 10, rc.Y + 4));
        if (t.IsCompleted) dc.DrawLine(G.P(ink, 1), new Point(rc.X + 10, rc.Y + 4 + ft.Height / 2), new Point(rc.X + 10 + Math.Min(ft.WidthIncludingTrailingWhitespace, rc.Width - 18), rc.Y + 4 + ft.Height / 2));
        if (rc.Height > 38 && rc.Width > 60)
        {
            var s = _m.At(p.Col, p.StartMin); var e = _m.At(p.Col, p.EndMin);
            G.Str(dc, Time.TimeText(s) + " – " + Time.TimeText(e), rc.X + 10, rc.Y + 4 + ft.Height + 1, 11, FontWeights.Normal, ink.WithAlpha(0.8), rc.Width - 16);
        }
        if (!t.IsCompleted && Ctx.S.Urgency.Evaluate(t).IsHot && rc.Width > 40) G.DrawIcon(dc, "flame", new Rect(rc.Right - 16, rc.Y + 4, 12, 12), Theme.Danger, 2, true);
    }

    private void Flag(DrawingContext dc, Placed p, double width)
    {
        var u = Ctx.S.Urgency.Evaluate(p.T); var c = Theme.UrgencyBlend(u) ?? Theme.Warning; double y = p.R.Y + 8; double x0 = p.R.X - 1;
        var pen = new Pen(G.B(c.WithAlpha(0.7)), 1.2) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) };
        dc.DrawLine(pen, new Point(TimeGridModel.Gutter + p.Col * _m.ColW((int)width) + 6, y), new Point(x0, y));
        G.DrawIcon(dc, "flag", new Rect(p.R.X, p.R.Y, 16, 16), c, 2);
    }
}

/// <summary>Month overview: rows of day cells with up to three task chips each.</summary>
internal sealed class MonthView : Ff
{
    private readonly MonthModel _m = new(); private readonly Action<DateTime> _openDay; private readonly List<(Rect R, TaskItem? T, DateTime D)> _hits = new();
    public MonthView(Action<DateTime> openDay) { _openDay = openDay; Cursor = Cursors.Hand; MinHeight = 520; }
    public void SetData(DateTime anyDay, DayOfWeek first, List<TaskItem> tasks) { _m.SetData(anyDay, first, tasks); InvalidateVisual(); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        foreach (var (r, t, d) in _hits.Where(h => h.T != null)) if (r.Contains(p)) { TaskActions.Open(t!); return; }
        foreach (var (r, t, d) in _hits.Where(h => h.T == null)) if (r.Contains(p)) { _openDay(d); return; }
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        _hits.Clear(); double head = 32, cw = r.Width / 7, ch = (r.Height - head) / _m.Rows;
        G.Rr(dc, new Rect(0.5, 0.5, r.Width - 1, r.Height - 1), 14, Theme.Surface, Theme.Separator, 1);
        for (int c = 0; c < 7; c++) G.StrIn(dc, _m.GridStart.AddDays(c).ToString("ddd", CultureInfo.InvariantCulture), new Rect(c * cw, 0, cw, head), 12, FontWeights.SemiBold, Theme.Text3, TextAlignment.Center);
        for (int i = 0; i < _m.Rows * 7; i++)
        {
            var d = _m.GridStart.AddDays(i); var cell = new Rect((i % 7) * cw, head + (i / 7) * ch, cw, ch);
            dc.DrawLine(G.P(Theme.Separator, 1), new Point(cell.X, cell.Y), new Point(cell.Right, cell.Y)); if (i % 7 > 0) dc.DrawLine(G.P(Theme.Separator, 1), new Point(cell.X, cell.Y), new Point(cell.X, cell.Bottom));
            bool other = d.Month != _m.Month.Month, today = d == Time.Today();
            _hits.Add((cell, null, d));
            if (today) { dc.DrawEllipse(G.B(Theme.Accent), null, new Point(cell.X + 22, cell.Y + 17), 12, 12); }
            G.StrIn(dc, d.Day.ToString(), new Rect(cell.X + 10, cell.Y + 5, 24, 24), 12, today ? FontWeights.Bold : FontWeights.Normal, today ? Theme.OnAccent : other ? Theme.Text3 : Theme.Text, TextAlignment.Center);
            if (!_m.ByDay.TryGetValue(d, out var list)) continue;
            int max = Math.Max(1, (int)((ch - 36) / 20)); double y = cell.Y + 32;
            for (int k = 0; k < list.Count && k < max; k++)
            {
                if (k == max - 1 && list.Count > max) { G.Str(dc, "+" + (list.Count - k) + " more", cell.X + 8, y + 2, 11, FontWeights.SemiBold, Theme.Text2); break; }
                var t = list[k]; var b = TaskVisualsModel.Base(t, Ctx.S.Categories); var chip = new Rect(cell.X + 4, y, cw - 8, 18);
                G.Rr(dc, chip, 5, TaskVisualsModel.Fill(b).WithAlpha(t.IsCompleted ? 0.55 : 1));
                var ft = G.Text(t.Title, 11, FontWeights.SemiBold, TaskVisualsModel.Ink(b), chip.Width - 10); dc.DrawText(ft, new Point(chip.X + 6, chip.Y + (18 - ft.Height) / 2));
                _hits.Add((chip, t, d)); y += 20;
            }
        }
    }
}

internal sealed class CalendarPage : Page
{
    public static DateTime Anchor = Time.Today(); public static int ModeIdx = -1;
    private readonly Lbl _title = Lbl.Title(""), _sub = Lbl.Sub(" ");
    private readonly Segmented _mode; private readonly Dropdown _cat, _status;
    private readonly Grid _content = new(); private readonly TimeGridModel _model = new(); private TimeGridHeader? _head; private TimeGridBody? _body; private ScrollViewer? _scroll;

    public CalendarPage()
    {
        if (ModeIdx < 0) ModeIdx = Math.Max(0, Math.Min(3, Ctx.S.Settings.GetInt(SettingKeys.CalMode, 1)));
        _mode = new Segmented(new[] { "Day", "Week", "Month", "Agenda" }, ModeIdx, i => { ModeIdx = i; Ctx.S.Settings.SetQuiet(SettingKeys.CalMode, i.ToString()); _scroll = null; Refresh(); });
        _cat = new Dropdown(new[] { "All categories" }, 0, _ => Refresh()); _status = new Dropdown(new[] { "All statuses", "Not started", "In progress", "Completed", "Overdue" }, 0, _ => Refresh());
        var root = new DockPanel { Margin = new Thickness(28, 26, 28, 22) };
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 14) }; DockPanel.SetDock(head, Dock.Top);
        var nav = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top }; DockPanel.SetDock(nav, Dock.Right);
        nav.Children.Add(new Btn("", BtnKind.Secondary, "left", () => Step(-1)) { Width = 36 }); nav.Children.Add(Page.Pad(new Btn("Today", BtnKind.Secondary, null, GoToday), 8, 0, 8, 0));
        nav.Children.Add(new Btn("", BtnKind.Secondary, "right", () => Step(1)) { Width = 36 }); nav.Children.Add(Page.Pad(new Btn("New task", BtnKind.Primary, "plus", () => Ctx.NewTask()), 8, 0, 0, 0));
        head.Children.Add(nav); var tl = new StackPanel(); tl.Children.Add(_title); tl.Children.Add(Pad(_sub, 0, 4, 0, 0)); head.Children.Add(tl);
        var tools = new DockPanel { Margin = new Thickness(0, 0, 0, 14) }; DockPanel.SetDock(tools, Dock.Top);
        var fr = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(fr, Dock.Right); fr.Children.Add(_cat); fr.Children.Add(Pad(_status, 8, 0, 0, 0));
        tools.Children.Add(fr); _mode.HorizontalAlignment = HorizontalAlignment.Left; tools.Children.Add(_mode);
        root.Children.Add(head); root.Children.Add(tools); root.Children.Add(_content);
        Children.Add(root);
    }
    protected override void Subscribe() { base.Subscribe(); Watch(Ctx.S.Settings); }
    private DayOfWeek FirstDay => Enum.TryParse<DayOfWeek>(Ctx.S.Settings.Get(SettingKeys.WeekStart, "MONDAY"), true, out var d) ? d : DayOfWeek.Monday;
    private void Step(int dir) { Anchor = CalendarNav.Step(ModeIdx, Anchor, dir); Refresh(); }
    public void GoToday() { Anchor = Time.Today(); Refresh(); }
    public void OpenDay(DateTime d) { Anchor = d; ModeIdx = 0; _mode.Selected = 0; Refresh(); }

    public override void Refresh()
    {
        var cats = Ctx.S.Categories.All(); var names = new List<string> { "All categories" }; names.AddRange(cats.Select(c => c.Name)); _cat.SetItems(names, _cat.Selected);
        var tasks = CalendarNav.Filter(Ctx.S.Tasks.All(), cats, _cat.Selected, _status.Selected);
        var t = CalendarNav.TitlesFor(ModeIdx, Anchor, FirstDay); _title.Text = t.Title; _sub.Text = t.Sub;
        double keep = _scroll?.VerticalOffset ?? -1;
        _content.Children.Clear(); _head = null; _body = null; _scroll = null;
        switch (ModeIdx)
        {
            case 0: case 1:
                {
                    int days = ModeIdx == 0 ? 1 : 7; var first = ModeIdx == 0 ? Anchor : Time.WeekStart(Anchor, FirstDay);
                    _model.SetData(first, days, tasks);
                    _head = new TimeGridHeader(_model) { Height = _head?.Wanted() ?? 0 }; _body = new TimeGridBody(_model);
                    _head.Height = _head.Wanted(); _head.Margin = new Thickness(0, 0, 12, 0);
                    _scroll = Scroll(_body); _body.Scroller = _scroll;
                    var g = new DockPanel(); DockPanel.SetDock(_head, Dock.Top); g.Children.Add(_head); g.Children.Add(_scroll);
                    var frame = new Card { Child = new Border { Child = g, CornerRadius = new CornerRadius(14), ClipToBounds = true }, Padding = new Thickness(1) };
                    _content.Children.Add(frame);
                    var sv = _scroll; sv.Loaded += (_, _) => sv.ScrollToVerticalOffset(keep >= 0 ? keep : Math.Max(0, (DateTime.Now.Hour - 2)) * TimeGridModel.HourH);
                    break;
                }
            case 2:
                { var mv = new MonthView(OpenDay); mv.SetData(Anchor, FirstDay, tasks); _content.Children.Add(Scroll(mv)); break; }
            default:
                {
                    var s = new StackPanel(); var groups = AgendaLogic.Build(Anchor, tasks);
                    if (groups.Count == 0) s.Children.Add(new EmptyState("calendar", "Nothing coming up", "The next 30 days are clear.", 220));
                    foreach (var gr in groups)
                    {
                        s.Children.Add(new Lbl(gr.Title, 14, FontWeights.SemiBold, gr.Kind == AgendaLogic.GroupKind.Overdue ? Role.Danger : gr.Kind == AgendaLogic.GroupKind.Today ? Role.Accent : Role.Text) { Margin = new Thickness(2, 12, 0, 8) });
                        var l = new TaskListView(); l.SetTasks(gr.Tasks); s.Children.Add(l);
                    }
                    _content.Children.Add(Scroll(s)); break;
                }
        }
    }
}
