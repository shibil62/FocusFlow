using System.Diagnostics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.App.Ui;
using FocusFlow.Data;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

/// <summary>Wrapped paragraph with &lt;b&gt;, &lt;i&gt; and &lt;br&gt; formatting (Help and Settings notes).</summary>
internal sealed class RichText : Ff
{
    private readonly string _plain; private readonly List<(int S, int L, bool B, bool I)> _runs = new(); private readonly double _size; private readonly Role _role;
    public RichText(string html, double size = 13, Role role = Role.Text2, string? dataDir = null)
    {
        _size = size; _role = role; IsHitTestVisible = false; html = html.Replace("{DATA}", dataDir ?? AppPaths.DataDir());
        var sb = new StringBuilder(); bool b = false, i = false; int bs = 0, istart = 0;
        for (int k = 0; k < html.Length; k++)
        {
            if (html[k] == '<')
            {
                int e = html.IndexOf('>', k); string tag = html.Substring(k + 1, e - k - 1); k = e;
                switch (tag) { case "b": b = true; bs = sb.Length; break; case "/b": _runs.Add((bs, sb.Length - bs, true, false)); b = false; break; case "i": i = true; istart = sb.Length; break; case "/i": _runs.Add((istart, sb.Length - istart, false, true)); i = false; break; case "br": sb.Append('\n'); break; }
            }
            else sb.Append(html[k]);
        }
        _plain = sb.ToString();
    }
    private FormattedText Build(double w)
    {
        var ft = new FormattedText(_plain, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, G.Face(FontWeights.Normal), _size, G.B(Roles.Of(_role)), G.Dpi) { MaxTextWidth = Math.Max(50, w), LineHeight = _size * 1.5 };
        foreach (var (s, l, b, i) in _runs) { if (l <= 0) continue; if (b) { ft.SetFontWeight(FontWeights.SemiBold, s, l); ft.SetForegroundBrush(G.B(Theme.Text), s, l); } if (i) ft.SetFontStyle(FontStyles.Italic, s, l); }
        return ft;
    }
    protected override Size MeasureOverride(Size a) { G.Dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip; double w = double.IsInfinity(a.Width) ? 640 : a.Width; return new Size(w, Math.Ceiling(Build(w).Height)); }
    protected override void Paint(DrawingContext dc, Rect r) => dc.DrawText(Build(r.Width), new Point(0, 0));
}

internal sealed class HelpPage : Page
{
    public HelpPage()
    {
        var page = new StackPanel { Margin = new Thickness(28, 26, 28, 30) };
        page.Children.Add(Lbl.Title("Help"));
        page.Children.Add(Pad(new AboutCard(), 0, 16, 0, 0));
        foreach (var (title, paras) in HelpContent.Groups)
        {
            var body = new StackPanel();
            for (int i = 0; i < paras.Length; i++) body.Children.Add(Pad(new RichText(paras[i]), 0, i == 0 ? 0 : 8, 0, 0));
            page.Children.Add(Pad(new Section(title, body), 0, 16, 0, 0));
        }
        page.Children.Add(Pad(new Lbl(HelpContent.Name + " " + HelpContent.Version + "  ·  Made by " + HelpContent.Creator + "  ·  Local-first. No account, no cloud, no tracking.", 12, FontWeights.Normal, Role.Text3), 0, 18, 0, 0));
        Children.Add(Scroll(page));
    }
    public override void Refresh() { }
    protected override void Subscribe() { }
}

internal sealed class AboutCard : Card
{
    public AboutCard()
    {
        Padding = new Thickness(22); var row = new DockPanel(); row.Children.Add(new IconBox { Width = 72, Height = 72, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 18, 0) });
        DockPanel.SetDock(row.Children[0], Dock.Left);
        var info = new StackPanel(); info.Children.Add(new Lbl(HelpContent.Name, 24, FontWeights.Bold)); info.Children.Add(new Lbl("Version " + HelpContent.Version, 14, FontWeights.SemiBold, Role.Accent) { Margin = new Thickness(0, 2, 0, 0) });
        info.Children.Add(Page.Pad(new RichText(HelpContent.Tagline), 0, 8, 0, 0));
        info.Children.Add(Page.Pad(Detail("Created by", HelpContent.Creator), 0, 14, 0, 0)); info.Children.Add(Page.Pad(Detail("Instagram", "@" + HelpContent.Instagram), 0, 4, 0, 0));
        var b = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        b.Children.Add(new Btn("Open Instagram", BtnKind.Secondary, null, () => { try { Process.Start(new ProcessStartInfo(HelpContent.InstagramUrl) { UseShellExecute = true }); } catch { } }) { Margin = new Thickness(0, 0, 8, 0) });
        b.Children.Add(new Btn("Open data folder", BtnKind.Secondary, null, () => { try { Process.Start("explorer.exe", AppPaths.DataDir()); } catch { } }));
        info.Children.Add(b); row.Children.Add(info); Child = row;
    }
    private static FrameworkElement Detail(string l, string v) { var s = new StackPanel { Orientation = Orientation.Horizontal }; s.Children.Add(new Lbl(l, 13, FontWeights.Normal, Role.Text3) { Width = 92 }); s.Children.Add(new Lbl(v, 14, FontWeights.SemiBold)); return s; }
    private sealed class IconBox : Ff { protected override void Paint(DrawingContext dc, Rect r) => AppIconDraw.Draw(dc, r); }
}

internal sealed class AnalyticsPage : Page
{
    private readonly Segmented _range = new(new[] { "7 days", "30 days", "90 days" }, 1);
    private readonly Lbl _span = Lbl.Sub("");
    private readonly StatCard[] _tiles; private readonly LineChart _daily = new(); private readonly BarChart _weekly = new(), _weekday = new(); private readonly HBars _focus = new(); private readonly StackPanel _sub = new();

    public AnalyticsPage()
    {
        _range.Changed = _ => Refresh();
        string[] labels = { "Completed tasks", "Overdue now", "Completion rate", "Average per day", "Focus time", "Most productive day", "Subtasks done" };
        _tiles = labels.Select((l, i) => new StatCard("", l, () => Theme.Accent, i == 4 ? StatKind.Duration : i == 2 ? StatKind.Percent : StatKind.Count)).ToArray();
        var page = new StackPanel { Margin = new Thickness(28, 26, 28, 30) };
        var head = new DockPanel(); _range.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(_range, Dock.Right); head.Children.Add(_range);
        var l = new StackPanel(); l.Children.Add(Lbl.Title("Analytics")); l.Children.Add(Pad(_span, 0, 4, 0, 0)); head.Children.Add(l); page.Children.Add(head);
        var grid = new DashboardPage.UniformGrid_(7, 10); foreach (var t in _tiles) grid.Children.Add(t); page.Children.Add(Pad(grid, 0, 18, 0, 0));
        page.Children.Add(Pad(DashboardPage.Cols(new[] { 1.6, 1 }, new Section("Daily productivity", _daily), new Section("Weekly productivity", _weekly)), 0, 14, 0, 0));
        page.Children.Add(Pad(DashboardPage.Cols(new[] { 1.0, 1 }, new Section("Productivity by weekday", _weekday), new Section("Focus time by category", _focus)), 0, 14, 0, 0));
        page.Children.Add(Pad(new Section("Subtask progress", _sub), 0, 14, 0, 0));
        Children.Add(Scroll(page));
    }
    protected override void Subscribe() { base.Subscribe(); Watch(Ctx.S.Focus); }

    public override void Refresh()
    {
        var S = Ctx.S; var an = S.Analytics; int n = new[] { 7, 30, 90 }[_range.Selected]; var today = Time.Today(); var from = today.AddDays(-(n - 1));
        var first = Enum.TryParse<DayOfWeek>(S.Settings.Get(SettingKeys.WeekStart, "MONDAY"), true, out var fd) ? fd : DayOfWeek.Monday;
        _span.Text = Time.DateMed(from) + " – " + Time.DateMed(today);
        var tot = an.GetTotals(from, today); var wd = an.WeekdayCounts(from, today); int best = Array.IndexOf(wd, wd.Max());
        string[] days = { "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday" };
        _tiles[0].Set(an.TotalCompleted()); _tiles[0].SetSub("all time"); _tiles[1].Set(an.TotalOverdue()); _tiles[1].SetSub("right now");
        _tiles[2].Set(tot.Rate); _tiles[2].SetSub(tot.Completed + " of " + (tot.Completed + tot.Pending) + " planned");
        _tiles[3].Set(Math.Round(an.AvgDailyCompletion(from, today) * 10) / 10.0); _tiles[3].SetSub("tasks a day");
        _tiles[4].Set(an.FocusSeconds(from, today)); _tiles[4].SetSub("in this period");
        _tiles[5].SetText(wd.Max() == 0 ? "—" : days[best]); _tiles[5].SetSub(wd.Max() == 0 ? "no completions yet" : wd[best] + " completed");
        _tiles[6].Set(an.SubtasksDone(from, today)); _tiles[6].SetSub("in this period");
        var dl = an.Daily(from, today); _daily.Set(dl.Select(d => d.Date.ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture)).ToArray(), dl.Select(d => (double)d.Completed).ToArray());
        var wt = an.WeeklyTotals(8, first); var ws = Time.WeekStart(today, first);
        _weekly.Set(Enumerable.Range(0, 8).Select(i => i == 7 ? "Now" : ws.AddDays(-7 * (7 - i)).ToString("d MMM", System.Globalization.CultureInfo.InvariantCulture)).ToArray(), new[] { wt.Select(x => (double)x).ToArray() }, new[] { Theme.Accent });
        _weekday.Set(days.Select(d => d[..3]).ToArray(), new[] { wd.Select(x => (double)x).ToArray() }, new[] { Theme.Accent2 }, Time.Iso(today.DayOfWeek) - 1);
        _focus.Set(an.FocusByCategory(from, today).Select(c => (c.Category?.Name ?? "No category", (double)c.Seconds, c.Category == null ? Rgba.FromRgb(0x8E8E93) : FocusFlow.Calendar.TaskVisualsModel.CategoryColor(c.Category), Time.Seconds(c.Seconds))));
        _sub.Children.Clear(); var prog = an.SubtaskProgress();
        if (prog.Count == 0) _sub.Children.Add(new EmptyState("tasks", "No subtasks in progress", "Break a task into steps to track it here.", 120));
        foreach (var p in prog.Take(8)) _sub.Children.Add(new SubProgress(p));
    }
    private sealed class SubProgress : Ff
    {
        private readonly AnalyticsService.Progress _p; public SubProgress(AnalyticsService.Progress p) { _p = p; Height = 62; IsHitTestVisible = false; }
        protected override void Paint(DrawingContext dc, Rect r)
        {
            double pr = _p.Total == 0 ? 0 : _p.Done / (double)_p.Total; string right = _p.Done + " / " + _p.Total + "   " + Time.JavaRound(pr * 100) + "%";
            double rw = G.Measure(right, 13, FontWeights.SemiBold);
            G.StrIn(dc, _p.Task.Title, new Rect(0, 0, r.Width - rw - 12, 24), 14, FontWeights.SemiBold, Theme.Text); G.StrIn(dc, right, new Rect(r.Width - rw, 0, rw, 24), 13, FontWeights.SemiBold, Theme.Text2, TextAlignment.Right);
            G.Rr(dc, new Rect(0, 30, r.Width, 6), 3, Theme.SurfaceAlt); G.Rr(dc, new Rect(0, 30, Math.Max(6, r.Width * pr), 6), 3, Theme.Accent);
            var u = Ctx.S.Urgency.Evaluate(_p.Task); string cap = _p.Task.Deadline != null ? "Due " + Time.DateShort(_p.Task.DeadlineDate!.Value) + "  ·  " + u.Countdown : "No deadline";
            G.Str(dc, cap, 0, 42, 11, FontWeights.Normal, Theme.Text3);
        }
    }
}
