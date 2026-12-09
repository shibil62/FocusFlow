using FocusFlow.Models;
using FocusFlow.Utilities;

namespace FocusFlow.Services;

/// <summary>Every number here is computed from stored tasks and focus sessions (port of the Java AnalyticsService).</summary>
public sealed class AnalyticsService
{
    public sealed record DayStat(DateTime Date, int Planned, int Completed);
    public sealed record Totals(int Completed, int Pending, int Overdue, int OnTime, int Late, double Rate);
    public sealed record CatCount(Category? Category, int Count);
    public sealed record CatTime(Category? Category, long Seconds);
    public sealed record TodayStats(int Total, int Completed, int Remaining, int Overdue, int Urgent, long FocusSeconds, double Percent);
    public sealed record Progress(TaskItem Task, int Done, int Total);

    private readonly TaskService _tasks;
    private readonly CategoryService _cats;
    private readonly FocusService _focus;
    private readonly UrgencyService _urgency;

    public AnalyticsService(TaskService tasks, CategoryService cats, FocusService focus, UrgencyService urgency)
    { _tasks = tasks; _cats = cats; _focus = focus; _urgency = urgency; }

    public static DateTime PlanDate(TaskItem t)
    {
        if (t.Start != null) return t.ScheduledDate!.Value;
        if (t.Deadline != null) return t.DeadlineDate!.Value;
        return Time.Dt(t.CreatedAt).Date;
    }

    private static bool In(DateTime? d, DateTime from, DateTime to) => d != null && d.Value >= from && d.Value <= to;
    private static DateTime? CompletedDate(TaskItem t) => t.CompletedAt == null ? null : Time.Dt(t.CompletedAt.Value).Date;

    public TodayStats Today()
    {
        var today = Time.Today();
        int total = 0, done = 0, overdue = 0, urgent = 0;
        foreach (var t in _tasks.All())
        {
            bool mine = (t.Start != null ? t.ShowsOn(today) : today == PlanDate(t)) || today == CompletedDate(t);
            if (mine) { total++; if (t.IsCompleted) done++; }
            if (TaskService.IsOverdue(t)) overdue++;
            else if (!t.IsCompleted)
            {
                var l = _urgency.Evaluate(t).Level;
                if (l == UrgencyLevel.Urgent || l == UrgencyLevel.Critical) urgent++;
            }
        }
        long focusSec = _focus.SecondsBetween(today, today.AddDays(1));
        return new TodayStats(total, done, total - done, overdue, urgent, focusSec, total == 0 ? 0 : done * 100.0 / total);
    }

    public List<DayStat> Daily(DateTime from, DateTime to)
    {
        var days = new List<DateTime>();
        var idx = new Dictionary<DateTime, int>();
        for (var d = from; d <= to; d = d.AddDays(1)) { idx[d] = days.Count; days.Add(d); }
        var planned = new int[days.Count]; var completed = new int[days.Count];
        foreach (var t in _tasks.AllIncludingArchived())
        {
            var p = PlanDate(t);
            if (In(p, from, to)) planned[idx[p]]++;
            var c = CompletedDate(t);
            if (In(c, from, to)) completed[idx[c!.Value]]++;
        }
        return days.Select((d, i) => new DayStat(d, planned[i], completed[i])).ToList();
    }

    public Totals GetTotals(DateTime from, DateTime to)
    {
        int done = 0, pending = 0, overdue = 0, onTime = 0, late = 0;
        foreach (var t in _tasks.AllIncludingArchived())
        {
            if (In(PlanDate(t), from, to))
            {
                if (t.IsCompleted) done++; else pending++;
                if (TaskService.IsOverdue(t)) overdue++;
            }
            if (t.IsCompleted && t.Deadline != null && In(CompletedDate(t), from, to))
            {
                if (t.CompletedAt <= t.Deadline) onTime++; else late++;
            }
        }
        int all = done + pending;
        return new Totals(done, pending, overdue, onTime, late, all == 0 ? 0 : done * 100.0 / all);
    }

    public List<CatCount> Distribution(DateTime from, DateTime to)
    {
        var keys = new List<long>(); var counts = new Dictionary<long, int>();
        foreach (var t in _tasks.AllIncludingArchived())
            if (In(PlanDate(t), from, to))
            {
                long k = t.CategoryId ?? -1L;
                if (counts.TryGetValue(k, out var n)) counts[k] = n + 1; else { counts[k] = 1; keys.Add(k); }
            }
        return keys.Select(k => new CatCount(k < 0 ? null : _cats.ById(k), counts[k])).OrderByDescending(c => c.Count).ToList();
    }

    public List<CatTime> FocusByCategory(DateTime from, DateTime to)
    {
        long a = Time.Ms(from), b = Time.Ms(to.AddDays(1));
        var keys = new List<long>(); var secs = new Dictionary<long, long>();
        foreach (var s in _focus.Sessions())
        {
            if (s.StartedAt < a || s.StartedAt >= b) continue;
            var t = s.TaskId == null ? null : _tasks.Get(s.TaskId.Value);
            long key = t?.CategoryId ?? -1L;
            if (secs.TryGetValue(key, out var v)) secs[key] = v + s.ActualSeconds; else { secs[key] = s.ActualSeconds; keys.Add(key); }
        }
        return keys.Select(k => new CatTime(k < 0 ? null : _cats.ById(k), secs[k])).OrderByDescending(c => c.Seconds).ToList();
    }

    public long FocusSeconds(DateTime from, DateTime to) => _focus.SecondsBetween(from, to.AddDays(1));

    /// <summary>Completed tasks per weekday, Monday = index 0.</summary>
    public int[] WeekdayCounts(DateTime from, DateTime to)
    {
        var r = new int[7];
        foreach (var t in _tasks.AllIncludingArchived())
        {
            var c = CompletedDate(t);
            if (t.IsCompleted && In(c, from, to)) r[Time.Iso(c!.Value.DayOfWeek) - 1]++;
        }
        return r;
    }

    public double AvgDailyCompletion(DateTime from, DateTime to)
    {
        int n = _tasks.AllIncludingArchived().Count(t => t.IsCompleted && In(CompletedDate(t), from, to));
        long days = Math.Max(1, Time.DaysBetween(from, to) + 1);
        return n / (double)days;
    }

    public int ActiveDays(DateTime from, DateTime to) =>
        _tasks.AllIncludingArchived().Where(t => t.IsCompleted && In(CompletedDate(t), from, to)).Select(t => CompletedDate(t)!.Value).Distinct().Count();

    /// <summary>Completed task counts for the last n weeks, oldest first.</summary>
    public int[] WeeklyTotals(int n, DayOfWeek first)
    {
        var r = new int[n];
        var thisWeek = Time.WeekStart(Time.Today(), first);
        foreach (var t in _tasks.AllIncludingArchived())
        {
            var c = CompletedDate(t);
            if (!t.IsCompleted || c == null) continue;
            long idx = Time.DaysBetween(Time.WeekStart(c.Value, first), thisWeek) / 7;
            if (idx >= 0 && idx < n) r[(int)(n - 1 - idx)]++;
        }
        return r;
    }

    private static DateTime? SubDoneDate(Subtask s) => s.Done && s.DoneAt != null ? Time.Dt(s.DoneAt.Value).Date : null;

    public int SubtasksDone(DateTime from, DateTime to) =>
        _tasks.AllIncludingArchived().Sum(t => t.Subtasks.Count(s => In(SubDoneDate(s), from, to)));

    public int[] SubtasksDaily(DateTime from, DateTime to)
    {
        int days = (int)(Time.DaysBetween(from, to) + 1);
        var r = new int[days];
        foreach (var t in _tasks.AllIncludingArchived())
            foreach (var s in t.Subtasks)
            {
                var d = SubDoneDate(s);
                if (In(d, from, to)) r[(int)Time.DaysBetween(from, d!.Value)]++;
            }
        return r;
    }

    /// <summary>Open tasks that have subtasks, nearest deadline first.</summary>
    public List<Progress> SubtaskProgress() =>
        _tasks.All().Where(t => !t.IsCompleted && t.Subtasks.Count > 0)
              .Select(t => new Progress(t, t.SubtasksDone, t.Subtasks.Count))
              .OrderBy(p => p.Task.Deadline ?? long.MaxValue).ToList();

    public int TotalCompleted() => _tasks.AllIncludingArchived().Count(t => t.IsCompleted);
    public int TotalOverdue() => _tasks.All().Count(TaskService.IsOverdue);
}
