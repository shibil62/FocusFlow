using FocusFlow.Utilities;

namespace FocusFlow.Models;

/// <summary>
/// A task (named TaskItem to avoid clashing with System.Threading.Tasks.Task). The scheduled work session
/// (Start/End) and the final deadline are separate concepts. Times are epoch milliseconds, as in the original.
/// </summary>
public sealed class TaskItem
{
    public static readonly string[] Palette =
    {
        "#0A84FF", "#FF375F", "#30D158", "#FF9F0A", "#BF5AF2", "#40C8E0",
        "#FFD60A", "#FF453A", "#5E5CE6", "#64D2FF", "#AC8E68", "#66D4CF"
    };

    public long Id;
    public string Title = "";
    public string Description = "";
    public string Notes = "";
    public long? CategoryId;
    public Priority Priority = Priority.Normal;
    public Status Status = Status.NotStarted;
    public long? Start;
    public long? End;
    public bool AllDay;
    public long? Deadline;
    /// <summary>True when only the due DATE matters. The stored deadline is then 11:59 PM of that day.</summary>
    public bool DeadlineAllDay;
    public int EstimatedMinutes;
    public long? CompletedAt;
    public long CreatedAt, UpdatedAt;
    public bool Archived;
    public Recurrence Recurrence = Recurrence.None;
    public long? RecurrenceParent;
    /// <summary>Own colour "#RRGGBB" or null.</summary>
    public string? Color;
    public List<Subtask> Subtasks = new();

    public bool IsCompleted => Status == Status.Completed;
    public bool IsTimed => Start != null && End != null && !AllDay;
    public bool IsScheduled => Start != null;

    public DateTime? StartDT => Time.DtOrNull(Start);
    public DateTime? EndDT => Time.DtOrNull(End);
    public DateTime? DeadlineDT => Time.DtOrNull(Deadline);
    public DateTime? ScheduledDate => Start == null ? null : Time.Dt(Start.Value).Date;
    public DateTime? DeadlineDate => Deadline == null ? null : Time.Dt(Deadline.Value).Date;

    public void SetStart(DateTime? t) => Start = Time.MsOrNull(t);
    public void SetEnd(DateTime? t) => End = Time.MsOrNull(t);
    public void SetDeadline(DateTime? t) => Deadline = Time.MsOrNull(t);
    /// <summary>Date-only deadline: due all day, ending at 11:59 PM.</summary>
    public void SetDeadlineDay(DateTime d) { Deadline = Time.Ms(d.Date.AddHours(23).AddMinutes(59)); DeadlineAllDay = true; }

    /// <summary>Last day this task is scheduled on (all-day tasks span days; timed tasks can pass midnight; ending exactly at 12:00 AM belongs to the previous day).</summary>
    public DateTime? LastDay()
    {
        var s = ScheduledDate;
        if (s == null) return null;
        if (End == null) return s;
        var e = Time.Dt(End.Value);
        if (AllDay)
        {
            var d0 = e.Date;
            return d0 > s ? d0 : s;
        }
        var d = e.Date;
        if (e.TimeOfDay == TimeSpan.Zero) d = d.AddDays(-1);
        return d > s ? d : s;
    }

    public bool CoversDay(DateTime d)
    {
        var s = ScheduledDate;
        return s != null && d.Date >= s && d.Date <= LastDay();
    }

    /// <summary>Whether the task should be DRAWN on this day (a finished task stops appearing once its completion day is over).</summary>
    public bool ShowsOn(DateTime d)
    {
        d = d.Date;
        var s = ScheduledDate;
        if (s != null)
        {
            if (!CoversDay(d)) return false;
            if (IsCompleted && CompletedAt != null)
            {
                var done = Time.Dt(CompletedAt.Value).Date;
                var lastShown = done < s ? s.Value : done;
                return d <= lastShown;
            }
            return true;
        }
        return Deadline != null && d == DeadlineDate;
    }

    public bool ShowsAsDueOn(DateTime d) =>
        IsDueDayOnly && !IsCompleted && Start != null && d.Date == DeadlineDate && !ShowsOn(d);

    public bool IsDayEvent => Start == null && IsDueDayOnly;
    public bool IsDueDayOnly => Deadline != null && DeadlineAllDay;
    public int ScheduledMinutes => IsTimed ? (int)((End!.Value - Start!.Value) / 60000) : 0;
    public int SubtasksDone => Subtasks.Count(s => s.Done);
    /// <summary>0..1, or -1 when the task has no subtasks.</summary>
    public double Progress => Subtasks.Count == 0 ? -1 : SubtasksDone / (double)Subtasks.Count;

    public TaskItem Copy()
    {
        var t = new TaskItem
        {
            Id = Id, Title = Title, Description = Description, Notes = Notes, CategoryId = CategoryId, Priority = Priority,
            Status = Status, Start = Start, End = End, AllDay = AllDay, Deadline = Deadline, DeadlineAllDay = DeadlineAllDay,
            EstimatedMinutes = EstimatedMinutes, CompletedAt = CompletedAt, CreatedAt = CreatedAt, UpdatedAt = UpdatedAt,
            Archived = Archived, Recurrence = Recurrence, RecurrenceParent = RecurrenceParent, Color = Color
        };
        foreach (var s in Subtasks) t.Subtasks.Add(s.Copy());
        return t;
    }
}
