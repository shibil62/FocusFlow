using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Utilities;

namespace FocusFlow.Tasks;

/// <summary>
/// Task dialog rules (TaskDialog.build / save / date-linking), independent of any controls. The WPF dialog fills a TaskForm and
/// calls Build + Validate; the original's behaviour is reproduced exactly: titles are trimmed, an empty title or an end that is not
/// after the start blocks saving, moving the start moves the end by the same amount, and an end time at or before the start means
/// "past midnight" (end date = next day) unless the end date was picked by hand.
/// </summary>
public sealed class TaskForm
{
    public TaskItem? Original;
    public string Title = "", Description = "", Notes = "";
    public long? CategoryId;                 // null or 0 = no category
    public int Priority = 1;
    public Status Status = Status.NotStarted;
    public Recurrence Recurrence = Recurrence.None;
    public bool JustADate;                   // mode selector: 0 = task, 1 = "just a date"
    public DateTime EventDate = Time.Today();
    public bool Schedule, AllDay;
    public DateTime StartDate = Time.Today(), EndDate = Time.Today(), UntilDate = Time.Today();
    public TimeSpan StartTime, EndTime;
    public bool HasDeadline, DeadlineIsDay;
    public DateTime DeadlineDate = Time.Today();
    public TimeSpan DeadlineTime;
    public int EstimateMinutes;
    public List<SubRow> Subtasks = new();

    public sealed class SubRow { public string Text = ""; public bool Done; public long? DoneAt; }
}

public static class TaskFormLogic
{
    public static TaskItem Build(TaskForm f, long nowMs)
    {
        var t = f.Original != null ? f.Original.Copy() : new TaskItem();
        t.Title = f.Title.Trim(); t.Description = f.Description.Trim(); t.Notes = f.Notes.Trim();
        t.CategoryId = f.CategoryId == null || f.CategoryId == 0 ? null : f.CategoryId;
        t.Priority = EnumLabels.PriorityOf(f.Priority);
        t.Status = f.Status; t.Recurrence = f.Recurrence;
        if (f.JustADate)
        {
            t.Start = null; t.End = null; t.AllDay = false;
            t.SetDeadlineDay(f.EventDate);
        }
        else if (f.Schedule)
        {
            var d = f.StartDate.Date;
            if (f.AllDay)
            {
                t.AllDay = true; t.SetStart(d);
                t.End = f.UntilDate.Date > d ? Time.Ms(f.UntilDate.Date) : null;
            }
            else
            {
                t.AllDay = false;
                t.SetStart(d + f.StartTime);
                t.SetEnd(f.EndDate.Date + f.EndTime);
            }
        }
        else { t.Start = null; t.End = null; t.AllDay = false; }

        if (f.JustADate) { /* deadline already set above */ }
        else if (f.HasDeadline && f.DeadlineIsDay) t.SetDeadlineDay(f.DeadlineDate);
        else if (f.HasDeadline) { t.SetDeadline(f.DeadlineDate.Date + f.DeadlineTime); t.DeadlineAllDay = false; }
        else { t.Deadline = null; t.DeadlineAllDay = false; }

        t.EstimatedMinutes = f.EstimateMinutes;
        t.Subtasks = new List<Subtask>();
        foreach (var r in f.Subtasks)
        {
            var s = r.Text.Trim();
            if (s.Length == 0) continue;
            var st = new Subtask(s, r.Done);
            st.DoneAt = !st.Done ? null : (r.DoneAt ?? nowMs);
            t.Subtasks.Add(st);
        }
        return t;
    }

    /// <summary>Error text to show, or null when the task may be saved. <paramref name="stillExists"/> is false when an edited task was deleted meanwhile.</summary>
    public static string? Validate(TaskItem t, bool stillExists = true)
    {
        if (t.Title.Length == 0) return "Give the task a title.";
        if (t.IsTimed && !(t.EndDT!.Value > t.StartDT!.Value)) return "The end time must be after the start.";
        if (!stillExists) return "This task no longer exists.";
        return null;
    }

    /// <summary>Start edited: the end moves by the same amount, so the duration is kept. Returns the new end date and time.</summary>
    public static (DateTime EndDate, TimeSpan EndTime) StartChanged(DateTime prevStart, DateTime startDate, TimeSpan startTime, DateTime endDate, TimeSpan endTime)
    {
        var now = startDate.Date + startTime;
        var end = endDate.Date + endTime + (now - prevStart);
        return (end.Date, end.TimeOfDay);
    }

    /// <summary>End time edited (and the end date not chosen by hand): later than the start means the same day, otherwise the next day.</summary>
    public static DateTime EndDateAfterEndTime(DateTime startDate, TimeSpan startTime, TimeSpan endTime) =>
        endTime > startTime ? startDate.Date : startDate.Date.AddDays(1);

    /// <summary>The hint line under the deadline (urgency estimate), as in TaskDialog.updateHint.</summary>
    public static string Hint(TaskItem built, UrgencyService urgency)
    {
        if (built.Deadline == null) return "No deadline, so urgency isn't calculated.";
        var u = urgency.Evaluate(built);
        return "Urgency " + u.Score + "/100 (" + u.Level.Label() + "). " + u.Message + " This is an estimate, not a prediction.";
    }
}
