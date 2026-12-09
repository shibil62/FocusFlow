using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FocusFlow.App.Ui;
using FocusFlow.Dashboard;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

/// <summary>Card with a title row (and optional right-aligned caption) above its body.</summary>
internal sealed class Section : Card
{
    public readonly Lbl Sub;
    public Section(string title, FrameworkElement body, bool withSub = false, double bodyTop = 12)
    {
        Padding = new Thickness(16, 14, 16, 16);
        var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var head = new DockPanel { LastChildFill = false };
        var t = new Lbl(title, 16, FontWeights.SemiBold); DockPanel.SetDock(t, Dock.Left); head.Children.Add(t);
        Sub = new Lbl("", 12, FontWeights.Normal, Role.Text2) { VerticalAlignment = VerticalAlignment.Center }; DockPanel.SetDock(Sub, Dock.Right); if (withSub) head.Children.Add(Sub);
        body.Margin = new Thickness(0, bodyTop, 0, 0); Grid.SetRow(body, 1);
        g.Children.Add(head); g.Children.Add(body); Child = g;
    }
}

/// <summary>Tinted banner (overdue / urgent / rollover) with an action button.</summary>
internal sealed class Banner : Border
{
    private readonly Rgba _tint; private readonly string _icon;
    public Banner(Rgba tint, string icon, string text, params Btn[] actions)
    {
        _tint = tint; _icon = icon; Margin = new Thickness(0, 0, 0, 8); Padding = new Thickness(16, 0, 10, 0); Height = 50;
        var dock = new DockPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var b in actions) { b.Height = 32; b.Margin = new Thickness(6, 0, 0, 0); row.Children.Add(b); }
        DockPanel.SetDock(row, Dock.Right); dock.Children.Add(row);
        dock.Children.Add(new Lbl(text, 13, FontWeights.SemiBold) { Margin = new Thickness(30, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Color = null });
        Child = dock;
    }
    protected override void OnRender(DrawingContext dc)
    {
        G.Dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var r = new Rect(0, 0, ActualWidth, ActualHeight);
        G.Rr(dc, r, 12, _tint.WithAlpha(Theme.Dark ? 0.16 : 0.10), _tint.WithAlpha(0.25), 1);
        G.DrawIcon(dc, _icon, new Rect(16, (r.Height - 18) / 2, 18, 18), _tint, 1.8);
    }
}

internal sealed class DashboardPage : Page
{
    private readonly StackPanel _stack = new() { Margin = new Thickness(28, 26, 28, 30) };
    private readonly Lbl _greeting = new("", 28, FontWeights.Bold), _date = new("", 13, FontWeights.Normal, Role.Text2), _msg = new("", 13, FontWeights.Normal, Role.Text2);
    private readonly StackPanel _alerts = new();
    private readonly StatCard _total, _done, _remaining, _overdue, _urgent, _worked, _percent;
    private readonly TaskListView _schedule = new(), _upcoming = new();
    private readonly Ring _ring = new(14); private readonly Lbl _ringNote = new("", 12, FontWeights.Normal, Role.Text2) { Align = TextAlignment.Center };
    private readonly Donut _donut = new(); private readonly BarChart _weekly = new(); private readonly LineChart _monthly = new();
    private readonly Lbl _rangeLabel = new("", 12, FontWeights.Normal, Role.Text2);
    private readonly Segmented _range; private readonly Section _schedSec, _upSec, _donutSec, _weekSec, _monthSec;
    private DateTime _customFrom = Time.Today().AddDays(-13), _customTo = Time.Today();
    private readonly HBars _statsBars = new();

    public DashboardPage()
    {
        _total = new StatCard("tasks", "Tasks today", () => Theme.Accent, StatKind.Count);
        _done = new StatCard("check", "Completed", () => Theme.Success, StatKind.Count);
        _remaining = new StatCard("clock", "Remaining", () => Theme.Accent2, StatKind.Count);
        _overdue = new StatCard("warning", "Overdue", () => Theme.Danger, StatKind.Count);
        _urgent = new StatCard("flame", "Urgent", () => Theme.Warning, StatKind.Count);
        _worked = new StatCard("focus", "Time worked", () => Theme.Accent3, StatKind.Duration);
        _percent = new StatCard("analytics", "Done today", () => Theme.Success, StatKind.Percent);
        _range = new Segmented(new[] { "Today", "Week", "Month", "Custom" }, 1, i => { if (i == 3) PickCustom(); else Refresh(); });

        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var quick = new Btn("Quick add", BtnKind.Primary, "plus", () => Ctx.NewTask()) { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) };
        DockPanel.SetDock(quick, Dock.Right); header.Children.Add(quick);
        var left = new StackPanel(); left.Children.Add(_greeting); left.Children.Add(Pad(_date, 0, 4, 0, 0)); left.Children.Add(Pad(_msg, 0, 10, 0, 0)); header.Children.Add(left);
        _stack.Children.Add(header);
        _stack.Children.Add(Pad(_alerts, 0, 14, 0, 0));

        var stats = new UniformGrid_(7, 10); foreach (var c in new[] { _total, _done, _remaining, _overdue, _urgent, _worked, _percent }) stats.Children.Add(c);
        _stack.Children.Add(Pad(stats, 0, 8, 0, 0));

        var ringBody = new StackPanel(); _ring.HorizontalAlignment = HorizontalAlignment.Center; ringBody.Children.Add(_ring); ringBody.Children.Add(Pad(_ringNote, 0, 8, 0, 0));
        _schedSec = new Section("Today's schedule", _schedule, true);
        var progSec = new Section("Daily progress", ringBody);
        _stack.Children.Add(Pad(Cols(new[] { 2.1, 1 }, _schedSec, progSec), 0, 14, 0, 0));

        var insHead = new DockPanel { Margin = new Thickness(0, 26, 0, 12) };
        _range.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(_range, Dock.Right); insHead.Children.Add(_range);
        var il = new StackPanel(); il.Children.Add(new Lbl("Insights", 20, FontWeights.Bold)); il.Children.Add(Pad(_rangeLabel, 0, 2, 0, 0)); insHead.Children.Add(il);
        _stack.Children.Add(insHead);

        _upSec = new Section("Upcoming deadlines", _upcoming);
        _donutSec = new Section("By category", _donut);
        _stack.Children.Add(Cols(new[] { 1.4, 1 }, _upSec, _donutSec));
        _weekSec = new Section("This week", _weekly); _monthSec = new Section("This month", _monthly);
        _stack.Children.Add(Pad(Cols(new[] { 1, 1.3 }, _weekSec, _monthSec), 0, 14, 0, 0));
        _stack.Children.Add(Pad(new Section("Completion", _statsBars), 0, 14, 0, 0));
        Children.Add(Scroll(_stack));
    }

    internal static Grid Cols(double[] w, params FrameworkElement[] items)
    {
        var g = new Grid();
        for (int i = 0; i < items.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w[i], GridUnitType.Star) });
            items[i].Margin = new Thickness(i == 0 ? 0 : 7, 0, i == items.Length - 1 ? 0 : 7, 0); Grid.SetColumn(items[i], i); g.Children.Add(items[i]);
        }
        return g;
    }

    internal sealed class UniformGrid_ : Grid
    {
        public UniformGrid_(int n, double gap) { for (int i = 0; i < n; i++) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); Gap = gap; }
        private readonly double Gap;
        protected override Size MeasureOverride(Size a) { for (int i = 0; i < Children.Count; i++) { Grid.SetColumn(Children[i], i); (Children[i] as FrameworkElement)!.Margin = new Thickness(i == 0 ? 0 : Gap / 2, 0, i == ColumnDefinitions.Count - 1 ? 0 : Gap / 2, 0); } return base.MeasureOverride(a); }
    }

    protected override void Subscribe() { base.Subscribe(); Watch(Ctx.S.Focus); Watch(Ctx.S.Settings); }

    private DayOfWeek FirstDay => Enum.TryParse<DayOfWeek>(Ctx.S.Settings.Get(SettingKeys.WeekStart, "MONDAY"), true, out var d) ? d : DayOfWeek.Monday;

    private void PickCustom()
    {
        var from = _customFrom; var to = _customTo;
        var panel = new CustomRangeSheet(_customFrom, _customTo, (f, t) => { _customFrom = f; _customTo = t; Refresh(); }, () => { _range.SetSilently(1); Refresh(); });
        Ctx.OpenSheet(panel, 420);
    }

    public override void Refresh()
    {
        var S = Ctx.S; var today = Time.Today(); var t = S.Analytics.Today();
        _greeting.Text = DashboardLogic.Greeting(DateTime.Now.Hour); _date.Text = Time.DateLong(today); _msg.Text = DashboardLogic.MessageFor(t);

        _alerts.Children.Clear();
        var roll = S.Tasks.RolloverCandidates();
        foreach (var a in DashboardLogic.Alerts(t, roll, S.Settings.Get(SettingKeys.RolloverDismissed, ""), today, DashboardLogic.CriticalCount(S.Tasks, S.Urgency)))
        {
            switch (a.Kind)
            {
                case DashboardLogic.AlertKind.Rollover:
                    _alerts.Children.Add(new Banner(Theme.Accent, "calendar", a.Text,
                        new Btn("Move to today", BtnKind.Primary, null, () => { foreach (var x in roll) TaskActions.RescheduleTo(x, today); }),
                        new Btn("Dismiss", BtnKind.Secondary, null, () => S.Settings.Set(SettingKeys.RolloverDismissed, today.ToString("yyyy-MM-dd")))));
                    break;
                case DashboardLogic.AlertKind.Overdue:
                    _alerts.Children.Add(new Banner(Theme.Danger, "warning", a.Text, new Btn("Review", BtnKind.Danger, null, () => Ctx.Win?.ShowTasks(2)))); break;
                default:
                    _alerts.Children.Add(new Banner(Theme.Warning, "flame", a.Text, new Btn("Show", BtnKind.Secondary, null, () => Ctx.Win?.ShowTasks(0)))); break;
            }
        }
        _total.Set(t.Total); _done.Set(t.Completed); _remaining.Set(t.Remaining); _overdue.Set(t.Overdue); _urgent.Set(t.Urgent); _worked.Set(t.FocusSeconds); _percent.Set(t.Percent);

        var todays = S.Tasks.ForDay(today);
        _schedule.SetTasks(todays, new EmptyState("calendar", "Nothing planned for today", "Add a task to give the day some shape."));
        _schedSec.Sub.Text = DashboardLogic.ScheduleSub(todays.Count);
        var ring = DashboardLogic.Ring(t); _ring.Set(ring.Progress, ring.Big, ring.Small, ring.Complete); _ringNote.Text = ring.Note;

        var (from, to) = DashboardLogic.RangeDates(_range.Selected, today, FirstDay, _customFrom, _customTo);
        _rangeLabel.Text = DashboardLogic.RangeLabel(from, to);
        _upcoming.SetTasks(DashboardLogic.Upcoming(S.Tasks.All()), new EmptyState("flag", "No deadlines ahead", "Tasks with a deadline show up here."));
        _donut.Set(DashboardLogic.Distribution(S.Analytics, from, to).Select(d => (d.Name, d.Value, d.Color)));
        var wk = DashboardLogic.Weekly(S.Analytics, today, FirstDay);
        int hi = Array.IndexOf(wk.Labels, today.ToString("ddd", System.Globalization.CultureInfo.InvariantCulture));
        _weekly.Set(wk.Labels, new[] { wk.Planned, wk.Completed }, new[] { Theme.Accent.WithAlpha(0.35), Theme.Accent }, hi);
        var mo = DashboardLogic.Monthly(S.Analytics, today); _monthly.Set(mo.Labels, mo.Values);
        var tt = S.Analytics.GetTotals(from, to);
        _statsBars.Set(new[] { ("Completed", (double)tt.Completed, Theme.Success, tt.Completed.ToString()), ("Pending", (double)tt.Pending, Theme.Accent, tt.Pending.ToString()),
            ("Overdue", (double)tt.Overdue, Theme.Danger, tt.Overdue.ToString()), ("On time", (double)tt.OnTime, Theme.Success, tt.OnTime.ToString()), ("Late", (double)tt.Late, Theme.Warning, tt.Late.ToString()) });
    }
}

/// <summary>Custom range chooser for the dashboard insights.</summary>
internal sealed class CustomRangeSheet : Card
{
    public CustomRangeSheet(DateTime from, DateTime to, Action<DateTime, DateTime> apply, Action cancel)
    {
        Padding = new Thickness(24); var f = from; var t = to;
        var s = new StackPanel();
        s.Children.Add(new Lbl("Custom range", 17, FontWeights.Bold));
        s.Children.Add(Page.Pad(new Lbl("From", 12, FontWeights.Normal, Role.Text2), 0, 16, 0, 4)); s.Children.Add(new DateField(from, d => f = d));
        s.Children.Add(Page.Pad(new Lbl("To", 12, FontWeights.Normal, Role.Text2), 0, 12, 0, 4)); s.Children.Add(new DateField(to, d => t = d));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        row.Children.Add(new Btn("Cancel", BtnKind.Secondary, null, () => { Ctx.CloseSheet(); cancel(); }) { Margin = new Thickness(0, 0, 8, 0) });
        row.Children.Add(new Btn("Apply", BtnKind.Primary, null, () => { if (t < f) (f, t) = (t, f); Ctx.CloseSheet(); apply(f, t); }));
        s.Children.Add(row); Child = s;
    }
}
