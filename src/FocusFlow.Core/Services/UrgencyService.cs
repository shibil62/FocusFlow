using FocusFlow.Models;
using FocusFlow.Utilities;

namespace FocusFlow.Services;

/// <summary>
/// Deadline intelligence, ported 1:1 from the Java UrgencyService (same weights, thresholds, rounding).
///  55% time pressure, 45% workload pressure, priority nudge (low -5, normal 0, high +6, critical +12).
///  A date-only deadline is an emergency (Critical, 100) for the whole due day.
/// </summary>
public sealed class UrgencyService
{
    private readonly ISettings _settings;
    public UrgencyService(ISettings settings) => _settings = settings;

    public Urgency Evaluate(TaskItem t) => Evaluate(t, DateTime.Now);

    public Urgency Evaluate(TaskItem t, DateTime now)
    {
        if (t.IsCompleted) return new Urgency(UrgencyLevel.Done, 0, "Completed", "", false);
        if (t.Deadline == null) return new Urgency(UrgencyLevel.None, 0, "No deadline set.", "", false);

        if (t.IsDueDayOnly && t.DeadlineDate == now.Date)
        {
            if (t.IsDayEvent) return new Urgency(UrgencyLevel.Critical, 100, "This is happening today.", "Today", false);
            return new Urgency(UrgencyLevel.Critical, 100, "Due today. Finish it today.", "Due today", false);
        }

        var dl = t.DeadlineDT!.Value;
        double h = Trunc((dl - now).TotalMinutes) / 60.0;      // Duration.toMinutes() truncates toward zero
        if (h <= 0) return new Urgency(UrgencyLevel.Overdue, 100, "This task is overdue.", "Overdue by " + Span(-h), false);

        int approachDays = _settings.GetInt(SettingKeys.ApproachingDays, 7);
        int urgentH = _settings.GetInt(SettingKeys.UrgentHours, 72);
        int criticalH = _settings.GetInt(SettingKeys.CriticalHours, 24);
        double horizon = approachDays * 24.0;

        double timeComponent = 100 * Math.Pow(Math.Max(0, 1 - h / horizon), 1.5);

        double estHours = EffectiveMinutes(t) / 60.0;
        double progress = t.Progress;
        double work = progress >= 0 ? estHours * (1 - progress) : estHours;

        double committed = 0;
        if (t.IsTimed)
        {
            var s = t.StartDT!.Value; var e = t.EndDT!.Value;
            if (e > now && !(e > dl))
            {
                if (s < now) s = now;
                committed = Trunc((e - s).TotalMinutes) / 60.0;
            }
        }
        double need = Math.Max(0, work - committed);
        double available = Math.Max(0.25, h * 8.0 / 24.0);
        double ratio = need / available;
        double workComponent = 100 * Math.Min(1, ratio);

        double boost = t.Priority switch { Priority.Low => -5, Priority.Normal => 0, Priority.High => 6, _ => 12 };
        int score = (int)Time.JavaRound(Math.Max(0, Math.Min(100, 0.55 * timeComponent + 0.45 * workComponent + boost)));

        UrgencyLevel level;
        if (h > horizon) level = UrgencyLevel.Comfortable;
        else if (h > urgentH) level = UrgencyLevel.Approaching;
        else if (h > criticalH) level = UrgencyLevel.Urgent;
        else level = UrgencyLevel.Critical;

        var byScore = score >= 85 ? UrgencyLevel.Critical : score >= 65 ? UrgencyLevel.Urgent : score >= 40 ? UrgencyLevel.Approaching : UrgencyLevel.Comfortable;
        if (byScore > level) level = byScore;

        bool overloaded = ratio > 1;
        string msg;
        if (overloaded) msg = "Estimated work may exceed the time available.";
        else if (score >= 80) msg = "This task needs immediate attention.";
        else if (score >= 55) msg = "You should start this task soon.";
        else if (level >= UrgencyLevel.Approaching) msg = "Deadline approaching.";
        else msg = "Plenty of time remaining.";

        string countdown = Span(h) + " left";
        if (t.IsDueDayOnly)
        {
            long days = Time.DaysBetween(now, t.DeadlineDate!.Value);
            if (t.IsDayEvent) countdown = days == 1 ? "Tomorrow" : "In " + days + " days";
            else countdown = days == 1 ? "Due tomorrow" : "Due in " + days + " days";
        }
        return new Urgency(level, score, msg, countdown, overloaded);
    }

    private static double Trunc(double v) => v < 0 ? Math.Ceiling(v) : Math.Floor(v);

    private static int EffectiveMinutes(TaskItem t)
    {
        if (t.EstimatedMinutes > 0) return t.EstimatedMinutes;
        if (t.IsTimed) return t.ScheduledMinutes;
        return 30;
    }

    public static string Span(double hours)
    {
        long mins = Time.JavaRound(hours * 60);
        if (mins < 60) return Math.Max(1, mins) + "m";
        long h = mins / 60, m = mins % 60;
        if (h < 24) return m == 0 ? h + "h" : h + "h " + m + "m";
        long d = h / 24, rh = h % 24;
        return rh == 0 ? d + "d" : d + "d " + rh + "h";
    }
}
