using FocusFlow.Data;
using FocusFlow.Models;
using FocusFlow.Utilities;

namespace FocusFlow.Services;

/// <summary>What the UI layer provides for showing a notification (toast in the app, balloon via the tray).</summary>
public interface INotificationSink
{
    void Toast(string text);
    void TrayMessage(string title, string message);
    bool IsMainWindowActive { get; }
}

/// <summary>
/// Local reminders. Every notification has a unique key stored in SQLite, so nothing fires twice, and bursts are
/// bundled into one summary. The rules in Check() are a 1:1 port of the Java service. The ONLY intended difference is
/// scheduling: the original polls every 30 s; here a single one-shot timer is armed for the next moment anything
/// can change (a start-reminder window, a deadline window, a deadline passing, 9:00, 20:00, midnight), and re-armed
/// after every change to tasks or settings. Idle CPU is therefore zero between events.
/// </summary>
public sealed class NotificationService
{
    private readonly NotificationRepository _repo;
    private readonly TaskService _tasks;
    private readonly SettingsService _settings;
    private readonly UrgencyService _urgency;
    private readonly AnalyticsService _analytics;
    private readonly INotificationSink _sink;
    private IDisposable? _timer;
    private bool _started;

    public NotificationService(NotificationRepository repo, TaskService tasks, SettingsService settings,
                               UrgencyService urgency, AnalyticsService analytics, INotificationSink sink)
    { _repo = repo; _tasks = tasks; _settings = settings; _urgency = urgency; _analytics = analytics; _sink = sink; }

    public void Start()
    {
        _repo.PruneOlderThan(Time.Now() - 90L * 24 * 3600 * 1000);
        _started = true;
        _tasks.AddListener(Reschedule);
        _settings.AddListener(Reschedule);
        // The original waits 4 s before its first check; the first check here is armed the same way.
        Arm(TimeSpan.FromSeconds(4));
    }

    public void Stop() { _started = false; _timer?.Dispose(); _timer = null; }

    private bool On(string key, bool def) => _settings.GetBool(key, def);

    private bool Deliver(string kind, string key, long? taskId, string title, string msg)
    {
        if (!_repo.TryInsert(key, taskId, kind, title + ": " + msg)) return false;
        _sink.Toast(title + "  ·  " + msg);
        if (!_sink.IsMainWindowActive) _sink.TrayMessage(title, msg);
        return true;
    }

    public void FocusFinished(FocusSession? s)
    {
        if (s == null || !On(SettingKeys.NotifyEnabled, true) || !On(SettingKeys.NotifyFocus, true)) return;
        Deliver("focus", "focus:" + s.StartedAt, s.TaskId, "Focus session complete", "You focused for " + Time.Seconds(s.ActualSeconds) + ".");
    }

    // ------------------------------------------------------------ scheduling

    private void Reschedule() { if (_started) Arm(NextWake(DateTime.Now) - DateTime.Now); }

    private void Arm(TimeSpan delay)
    {
        _timer?.Dispose();
        if (delay < TimeSpan.FromSeconds(1)) delay = TimeSpan.FromSeconds(1);
        _timer = Scheduler.After(delay, () =>
        {
            void Run()
            {
                if (!_started) return;
                bool more = Check(DateTime.Now);
                Arm(more ? TimeSpan.FromSeconds(30) : NextWake(DateTime.Now) - DateTime.Now);
            }
            if (Notifier.Dispatch == null) Run(); else Notifier.Dispatch(Run);
        });
    }

    /// <summary>The next instant at which Check() could produce something new. Pure function of tasks, settings and time.</summary>
    public DateTime NextWake(DateTime now)
    {
        int critH = _settings.GetInt(SettingKeys.CriticalHours, 24);
        int lead = _settings.GetInt(SettingKeys.NotifyLead, 10);
        var best = now.Date.AddDays(1);                                   // midnight: new day keys, expirePastEvents
        void Consider(DateTime t) { if (t > now && t < best) best = t; }
        foreach (var h in new[] { 9, 20 }) Consider(now.Date.AddHours(h));
        Consider(now.Date.AddDays(1).AddHours(9));
        foreach (var t in _tasks.All())
        {
            if (t.IsCompleted) continue;
            if (t.IsTimed) Consider(t.StartDT!.Value.AddMinutes(-lead));
            if (t.Deadline != null)
            {
                var dl = t.DeadlineDT!.Value;
                Consider(dl.AddHours(-critH));
                Consider(dl);
                Consider(dl.AddMinutes(61));
                if (t.IsDueDayOnly) Consider(t.DeadlineDate!.Value);       // "due today" turns critical at 00:00 of that day
                if (t.IsDayEvent) Consider(t.DeadlineDate!.Value.AddDays(1)); // expires after its day
            }
        }
        return best.AddSeconds(1);
    }

    // ------------------------------------------------------------------ rules

    /// <summary>Runs the rules at <paramref name="now"/>. Returns true when the per-check budget was used up (more may be waiting).</summary>
    public bool Check(DateTime now)
    {
        _tasks.ExpirePastEvents();
        if (!On(SettingKeys.NotifyEnabled, true)) return false;
        var today = now.Date;
        int critH = _settings.GetInt(SettingKeys.CriticalHours, 24);
        int lead = _settings.GetInt(SettingKeys.NotifyLead, 10);
        int budget = 3;
        var critical = new List<TaskItem>(); var justOver = new List<TaskItem>();
        int overdueTotal = 0;

        foreach (var t in _tasks.All())
        {
            if (t.IsCompleted) continue;
            if (On(SettingKeys.NotifyStart, true) && t.IsTimed && budget > 0)
            {
                long mins = Trunc((t.StartDT!.Value - now).TotalMinutes);
                if (mins >= 0 && mins <= lead
                    && Deliver("start", "start:" + t.Id + ":" + t.Start, t.Id, "Starting soon", t.Title + " at " + Time.TimeText(t.StartDT!.Value))) budget--;
            }
            if (t.Deadline != null)
            {
                var u = _urgency.Evaluate(t, now);
                if (u.Level == UrgencyLevel.Overdue)
                {
                    overdueTotal++;
                    if (Trunc((now - t.DeadlineDT!.Value).TotalMinutes) <= 60) justOver.Add(t);
                }
                else if (u.Level == UrgencyLevel.Critical && Trunc((t.DeadlineDT!.Value - now).TotalHours) < critH)
                    critical.Add(t);
            }
        }

        string Day(DateTime d) => d.ToString("yyyy-MM-dd");
        if (On(SettingKeys.NotifyDeadlines, true) && critical.Count > 0 && budget > 0)
        {
            if (critical.Count > 2)
            {
                if (Deliver("critical", "crit-sum:" + Day(today) + ":" + critical.Count, null, "Deadlines close",
                        critical.Count + " tasks are due within " + critH + " hours.")) budget--;
            }
            else
                foreach (var t in critical)
                {
                    string when = t.IsDueDayOnly
                        ? Time.RelativeDay(t.DeadlineDate!.Value).ToLowerInvariant()
                        : Time.RelativeDay(t.DeadlineDate!.Value).ToLowerInvariant() + " at " + Time.TimeText(t.DeadlineDT!.Value);
                    string title = t.IsDayEvent ? (t.DeadlineDate == today ? "Today" : "Coming up")
                                 : t.IsDueDayOnly && t.DeadlineDate == today ? "Due today" : "Due soon";
                    if (budget > 0 && Deliver("critical", "crit:" + t.Id + ":" + t.Deadline, t.Id, title,
                            t.Title + (t.IsDayEvent ? " is " : " is due ") + when)) budget--;
                }
        }
        if (On(SettingKeys.NotifyOverdue, true) && budget > 0)
        {
            if (justOver.Count > 2)
            {
                if (Deliver("overdue", "over-sum:" + Day(today) + ":" + justOver.Count, null, "Overdue", justOver.Count + " tasks just passed their deadline.")) budget--;
            }
            else
                foreach (var t in justOver)
                    if (budget > 0 && Deliver("overdue", "over:" + t.Id + ":" + t.Deadline, t.Id, "Overdue", t.Title + " has passed its deadline.")) budget--;
            if (overdueTotal > 0 && now.Hour >= 9 && budget > 0
                && Deliver("overdue", "over-day:" + Day(today), null, "Overdue tasks",
                    "You have " + overdueTotal + " overdue " + (overdueTotal == 1 ? "task" : "tasks") + ".")) budget--;
        }
        if (now.Hour >= 20)
        {
            if (On(SettingKeys.NotifyDaily, false))
            {
                var td = _analytics.Today();
                Deliver("summary", "daily:" + Day(today), null, "Today's summary",
                    td.Completed + " of " + td.Total + " tasks done, " + Time.Seconds(td.FocusSeconds) + " focused.");
            }
            if (On(SettingKeys.NotifyWeekly, false) && now.DayOfWeek == DayOfWeek.Sunday)
            {
                var ws = today.AddDays(-6);
                int done = _analytics.Daily(ws, today).Sum(d => d.Completed);
                Deliver("summary", "weekly:" + Day(today), null, "Weekly summary", "You completed " + done + " tasks this week.");
            }
        }
        return budget == 0;
    }

    private static long Trunc(double v) => (long)(v < 0 ? Math.Ceiling(v) : Math.Floor(v));
}
