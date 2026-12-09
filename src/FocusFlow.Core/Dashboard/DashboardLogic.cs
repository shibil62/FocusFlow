using System.Globalization;
using FocusFlow.Calendar;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.Dashboard;

/// <summary>Everything the dashboard shows, computed from services (port of DashboardView.refresh and helpers). The view only draws it.</summary>
public static class DashboardLogic
{
    public enum AlertKind { Rollover, Overdue, Critical }
    public sealed record Alert(AlertKind Kind, string Text);
    public sealed record RingInfo(double Progress, bool Complete, string Big, string Small, string Note);
    public sealed record DistItem(string Name, double Value, Rgba Color);

    public static string Greeting(int hour) => hour < 12 ? "Good morning" : hour < 18 ? "Good afternoon" : "Good evening";

    public static string MessageFor(AnalyticsService.TodayStats t)
    {
        if (t.Overdue > 0) return t.Overdue + (t.Overdue == 1 ? " task is" : " tasks are") + " overdue. Finish, reschedule or archive them when you're ready.";
        if (t.Total == 0) return "A clear day. Add something small to build momentum.";
        if (t.Remaining == 0) return "Everything planned for today is done. Nice work.";
        if (t.Completed == 0) return t.Remaining + " to do today. Start with the one that matters most.";
        return t.Completed + " done, " + t.Remaining + " to go. Keep the momentum.";
    }

    /// <summary>Banners, top to bottom. The rollover banner is hidden once dismissed for today (setting rollover.dismissedOn = yyyy-MM-dd).</summary>
    public static List<Alert> Alerts(AnalyticsService.TodayStats t, List<TaskItem> rollover, string dismissedOn, DateTime today, int criticalCount)
    {
        var l = new List<Alert>();
        if (rollover.Count > 0 && today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) != dismissedOn)
            l.Add(new Alert(AlertKind.Rollover, rollover.Count + (rollover.Count == 1 ? " unfinished task is" : " unfinished tasks are") + " scheduled on earlier days. Move them to today?"));
        if (t.Overdue > 0)
            l.Add(new Alert(AlertKind.Overdue, t.Overdue + (t.Overdue == 1 ? " overdue task needs" : " overdue tasks need") + " attention."));
        if (criticalCount > 0)
            l.Add(new Alert(AlertKind.Critical, criticalCount + (criticalCount == 1 ? " task is" : " tasks are") + " due in less than a day."));
        return l;
    }

    public static int CriticalCount(TaskService tasks, UrgencyService urgency) =>
        tasks.All().Count(x => !x.IsCompleted && urgency.Evaluate(x).Level == UrgencyLevel.Critical);

    /// <summary>Insights range: 0 Today, 1 Week, 2 Month, 3 Custom.</summary>
    public static (DateTime From, DateTime To) RangeDates(int selected, DateTime today, DayOfWeek firstDay, DateTime customFrom, DateTime customTo)
    {
        switch (selected)
        {
            case 0: return (today, today);
            case 1: { var s = Time.WeekStart(today, firstDay); return (s, s.AddDays(6)); }
            case 2: { var f = new DateTime(today.Year, today.Month, 1); return (f, f.AddDays(DateTime.DaysInMonth(today.Year, today.Month) - 1)); }
            default: return (customFrom, customTo);
        }
    }

    public static string RangeLabel(DateTime from, DateTime to) =>
        from == to ? Time.DateLong(from) : Time.DateMed(from) + " – " + Time.DateMed(to);

    public static string ScheduleSub(int count) => count == 0 ? "" : count + (count == 1 ? " task" : " tasks");

    public static RingInfo Ring(AnalyticsService.TodayStats t) => new(
        Math.Max(0, Math.Min(1, t.Percent / 100.0)), t.Percent >= 100,
        Time.JavaRound(t.Percent) + "%", t.Completed + " of " + t.Total,
        t.Total == 0 ? "Plan a task to start tracking" : t.Remaining == 0 ? "Everything planned is done" : t.Remaining + " to go today");

    /// <summary>The five nearest deadlines among unfinished tasks.</summary>
    public static List<TaskItem> Upcoming(IEnumerable<TaskItem> all) =>
        all.Where(x => !x.IsCompleted && x.Deadline != null).OrderBy(x => x.Deadline!.Value).Take(5).ToList();

    public static List<DistItem> Distribution(AnalyticsService analytics, DateTime from, DateTime to) =>
        analytics.Distribution(from, to).Select(cc => new DistItem(
            cc.Category == null ? "No category" : cc.Category.Name, cc.Count,
            cc.Category == null ? Rgba.FromRgb(0x8E8E93) : TaskVisualsModel.CategoryColor(cc.Category))).ToList();

    public sealed record WeekData(string[] Labels, double[] Planned, double[] Completed);
    public static WeekData Weekly(AnalyticsService analytics, DateTime today, DayOfWeek firstDay)
    {
        var ws = Time.WeekStart(today, firstDay);
        var days = analytics.Daily(ws, ws.AddDays(6));
        return new WeekData(days.Select(d => d.Date.ToString("ddd", CultureInfo.InvariantCulture)).ToArray(),
                            days.Select(d => (double)d.Planned).ToArray(), days.Select(d => (double)d.Completed).ToArray());
    }

    public sealed record MonthData(string[] Labels, double[] Values);
    public static MonthData Monthly(AnalyticsService analytics, DateTime today)
    {
        var first = new DateTime(today.Year, today.Month, 1);
        var md = analytics.Daily(first, first.AddDays(DateTime.DaysInMonth(today.Year, today.Month) - 1));
        return new MonthData(md.Select(d => d.Date.Day.ToString(CultureInfo.InvariantCulture)).ToArray(), md.Select(d => (double)d.Completed).ToArray());
    }
}
