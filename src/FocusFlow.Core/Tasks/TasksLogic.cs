using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Utilities;

namespace FocusFlow.Tasks;

/// <summary>Tasks screen rules (TasksView.refresh / comparator): filters, search, sorting, counts and empty-state text.</summary>
public static class TasksLogic
{
    public static readonly string[] Filters = { "Active", "Today", "Overdue", "Completed", "Archived", "All" };
    public static readonly string[] Sorts = { "Urgency", "Deadline", "Scheduled", "Priority", "Newest", "Title" };

    public sealed record Result(List<TaskItem> Tasks, string Count, string? EmptyTitle, string? EmptyHint);

    /// <summary>String.trim() in Java strips every character up to U+0020.</summary>
    private static string JavaTrim(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && s[a] <= ' ') a++;
        while (b > a && s[b - 1] <= ' ') b--;
        return s.Substring(a, b - a);
    }

    public static Result Refresh(TaskService tasks, UrgencyService urgency, IReadOnlyList<Category> cats, string query, int filter, int categoryIndex, int sortIndex, DateTime today)
    {
        string q = JavaTrim(query).ToLowerInvariant();
        var all = new List<TaskItem>();
        foreach (var t in tasks.AllIncludingArchived())
        {
            if (filter == 4 ? !t.Archived : (filter != 5 && t.Archived)) continue;
            DateTime? day = t.Start != null ? t.ScheduledDate : t.Deadline != null ? t.DeadlineDate : null;
            bool ok = filter switch
            {
                0 => !t.IsCompleted,
                1 => day != null && day.Value == today,
                2 => TaskService.IsOverdue(t),
                3 => t.IsCompleted,
                _ => true
            };
            if (!ok) continue;
            if (categoryIndex > 0 && categoryIndex <= cats.Count && (t.CategoryId == null || t.CategoryId != cats[categoryIndex - 1].Id)) continue;
            if (q.Length > 0 && !(t.Title.ToLowerInvariant().Contains(q, StringComparison.Ordinal) || t.Description.ToLowerInvariant().Contains(q, StringComparison.Ordinal)
                    || t.Notes.ToLowerInvariant().Contains(q, StringComparison.Ordinal) || t.Subtasks.Any(s => s.Title.ToLowerInvariant().Contains(q, StringComparison.Ordinal)))) continue;
            all.Add(t);
        }
        var sorted = Sort(all, sortIndex, urgency);
        string count = sorted.Count + (sorted.Count == 1 ? " task" : " tasks");
        if (sorted.Count > 0) return new Result(sorted, count, null, null);
        string title, hint;
        switch (filter)
        {
            case 2: title = "Nothing is overdue"; hint = "You're on top of your deadlines."; break;
            case 3: title = "No completed tasks yet"; hint = "Finished tasks will collect here."; break;
            case 4: title = "No archived tasks"; hint = "Archive tasks you want out of the way."; break;
            default:
                title = q.Length == 0 ? "No tasks here" : "No matches";
                hint = q.Length == 0 ? "Add a task to get started." : "Try a different search or filter.";
                break;
        }
        return new Result(sorted, count, title, hint);
    }

    public static List<TaskItem> Sort(List<TaskItem> list, int sort, UrgencyService urgency)
    {
        long Dl(TaskItem t) => t.Deadline ?? long.MaxValue;
        long St(TaskItem t) => t.Start ?? long.MaxValue;
        IEnumerable<TaskItem> r = sort switch
        {
            1 => list.OrderBy(t => t.IsCompleted).ThenBy(Dl),
            2 => list.OrderBy(t => t.IsCompleted).ThenBy(St),
            3 => list.OrderBy(t => t.IsCompleted).ThenBy(t => -(int)t.Priority).ThenBy(Dl),
            4 => list.OrderBy(t => -t.CreatedAt),
            5 => list.OrderBy(t => t.Title.ToLowerInvariant(), StringComparer.Ordinal),
            _ => OrderByUrgency(list, urgency)
        };
        return r.ToList();
    }

    private static IEnumerable<TaskItem> OrderByUrgency(List<TaskItem> list, UrgencyService urgency)
    {
        // Evaluate once per task (the original evaluates inside the comparator at nearly the same instant).
        var score = list.ToDictionary(t => t, t => urgency.Evaluate(t).Score);
        return list.OrderBy(t => t.IsCompleted).ThenBy(t => -score[t]).ThenBy(t => t.Deadline ?? long.MaxValue);
    }
}
