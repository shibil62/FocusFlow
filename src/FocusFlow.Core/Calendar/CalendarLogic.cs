using System.Globalization;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.Calendar;

/// <summary>Shared look of a task on calendar surfaces (TaskVisuals.java): pastel block with a stronger bar on the left.</summary>
public static class TaskVisualsModel
{
    /// <summary>java.awt.Color.decode(String) via Integer.decode: "#RRGGBB", "0xRRGGBB", decimal, or leading-0 octal. Null when invalid.</summary>
    public static Rgba? JavaDecode(string? s)
    {
        if (string.IsNullOrEmpty(s)) return null;
        try
        {
            int i = 0; bool neg = false;
            if (s[0] == '-') { neg = true; i++; } else if (s[0] == '+') i++;
            int radix = 10;
            if (string.CompareOrdinal(s, i, "0x", 0, 2) == 0 || string.CompareOrdinal(s, i, "0X", 0, 2) == 0) { i += 2; radix = 16; }
            else if (i < s.Length && s[i] == '#') { i++; radix = 16; }
            else if (i < s.Length && s[i] == '0' && s.Length > i + 1) { i++; radix = 8; }
            if (i >= s.Length) return null;
            if (s[i] == '-' || s[i] == '+') return null;
            long v = 0;
            for (; i < s.Length; i++)
            {
                int d = DigitOf(s[i]);
                if (d < 0 || d >= radix) return null;
                v = v * radix + d;
                if (v > 0x80000000L) return null;
            }
            if (neg) v = -v;
            if (v > int.MaxValue || v < int.MinValue) return null;
            int rgb = (int)v;
            return Rgba.Of((rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);
        }
        catch { return null; }
    }
    private static int DigitOf(char c) => c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : c >= 'A' && c <= 'F' ? c - 'A' + 10 : -1;

    /// <summary>Category.awt(): the stored colour, or neutral grey when it cannot be parsed.</summary>
    public static Rgba CategoryColor(Category c) => JavaDecode(c.Color) ?? Rgba.FromRgb(0x8E8E93);

    /// <summary>The task's own colour; older tasks use their category colour, or a palette colour picked by id.</summary>
    public static Rgba Base(TaskItem t, CategoryService cats)
    {
        if (t.Color != null) { var own = JavaDecode(t.Color); if (own != null) return own.Value; }
        var c = cats.ById(t.CategoryId);
        if (c != null) return CategoryColor(c);
        long idx = ((t.Id % TaskItem.Palette.Length) + TaskItem.Palette.Length) % TaskItem.Palette.Length;   // Math.floorMod
        return JavaDecode(TaskItem.Palette[idx])!.Value;
    }

    public static Rgba Fill(Rgba b) => Rgba.Mix(Theme.Surface, b, Theme.Dark ? 0.32 : 0.20);
    public static Rgba Ink(Rgba b) => Theme.Dark ? Rgba.Mix(b, Rgba.White, 0.62) : Rgba.Mix(b, Rgba.Black, 0.52);
}

/// <summary>Month overview data (MonthGrid.setData): which tasks appear on which day, and the shape of the grid.</summary>
public sealed class MonthModel
{
    public DateTime Month = Time.Today();
    public DateTime GridStart;
    public int Rows = 6;
    public readonly Dictionary<DateTime, List<TaskItem>> ByDay = new();

    public void SetData(DateTime anyDayInMonth, DayOfWeek firstDay, List<TaskItem> tasks)
    {
        Month = anyDayInMonth.Date;
        var firstOfMonth = new DateTime(Month.Year, Month.Month, 1);
        GridStart = Time.WeekStart(firstOfMonth, firstDay);
        int offset = (int)Time.DaysBetween(GridStart, firstOfMonth);
        Rows = (int)Math.Ceiling((offset + DateTime.DaysInMonth(Month.Year, Month.Month)) / 7.0);
        ByDay.Clear();
        void Add(DateTime d, TaskItem t) { if (!ByDay.TryGetValue(d, out var l)) ByDay[d] = l = new List<TaskItem>(); l.Add(t); }
        foreach (var t in tasks)
        {
            if (t.Start != null)
            {
                var s = t.ScheduledDate!.Value; var e = t.LastDay()!.Value;
                for (var d = s; d <= e && d <= s.AddDays(90); d = d.AddDays(1))
                    if (t.ShowsOn(d)) Add(d, t);
                if (t.IsDueDayOnly && t.ShowsAsDueOn(t.DeadlineDate!.Value)) Add(t.DeadlineDate!.Value, t);
            }
            else if (t.Deadline != null) Add(t.DeadlineDate!.Value, t);
        }
        foreach (var k in ByDay.Keys.ToList())
            ByDay[k] = ByDay[k].OrderBy(t => t.Start == null).ThenBy(t => !t.AllDay).ThenBy(t => t.Start ?? 0).ToList();
    }
}

/// <summary>Calendar toolbar logic (CalendarView.java): stepping, titles, filters. Modes: 0 Day, 1 Week, 2 Month, 3 Agenda.</summary>
public static class CalendarNav
{
    public static DateTime Step(int mode, DateTime anchor, int dir) => mode switch
    {
        0 => anchor.AddDays(dir),
        1 => anchor.AddDays(7 * dir),
        2 => anchor.AddMonths(dir),
        _ => anchor.AddDays(30 * dir)
    };

    public static string MonthYear(DateTime d) => d.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

    public sealed record Titles(string Title, string Sub);

    public static Titles TitlesFor(int mode, DateTime anchor, DayOfWeek firstDay)
    {
        switch (mode)
        {
            case 0:
                return new Titles(Time.DateLong(anchor), Time.RelativeDay(anchor) == Time.DateShort(anchor) ? " " : Time.RelativeDay(anchor));
            case 1:
                var s = Time.WeekStart(anchor, firstDay);
                return new Titles(MonthYear(anchor), Time.DateShort(s) + " – " + Time.DateShort(s.AddDays(6)));
            case 2:
                return new Titles(MonthYear(anchor), " ");
            default:
                return new Titles("Agenda", "The next 30 days");
        }
    }

    /// <summary>Category index: 0 = all, else 1-based into the category list. Status index: 0 all, 1 not started, 2 in progress, 3 completed, 4 overdue.</summary>
    public static List<TaskItem> Filter(IEnumerable<TaskItem> tasks, IReadOnlyList<Category> cats, int categoryIndex, int statusIndex)
    {
        var list = new List<TaskItem>();
        foreach (var t in tasks)
        {
            if (categoryIndex > 0 && categoryIndex <= cats.Count && (t.CategoryId == null || t.CategoryId != cats[categoryIndex - 1].Id)) continue;
            bool ok = statusIndex switch
            {
                1 => t.Status == Status.NotStarted,
                2 => t.Status == Status.InProgress,
                3 => t.Status == Status.Completed,
                4 => TaskService.IsOverdue(t),
                _ => true
            };
            if (ok) list.Add(t);
        }
        return list;
    }
}

/// <summary>Agenda grouping (AgendaPanel.setData): an Overdue group, then up to 30 day groups. Pure data; the view draws it.</summary>
public static class AgendaLogic
{
    public enum GroupKind { Overdue, Today, Normal }
    public sealed record Group(string Title, List<TaskItem> Tasks, GroupKind Kind);

    public static List<Group> Build(DateTime from, List<TaskItem> tasks)
    {
        var groups = new List<Group>();
        var today = Time.Today();
        var overdue = tasks.Where(TaskService.IsOverdue).OrderBy(t => t.Deadline!.Value).ToList();
        if (overdue.Count > 0) groups.Add(new Group("Overdue", overdue, GroupKind.Overdue));
        for (int i = 0; i < 30; i++)
        {
            var d = from.Date.AddDays(i);
            var day = tasks.Where(t => !overdue.Contains(t) && (t.ShowsOn(d) || t.ShowsAsDueOn(d)))
                           .OrderBy(t => t.AllDay || t.Start == null ? 0 : 1).ThenBy(t => t.Start ?? 0).ToList();
            if (day.Count == 0) continue;
            string title = Time.RelativeDay(d) + (d == today || d == today.AddDays(1) ? " · " + Time.DateShort(d) : "");
            groups.Add(new Group(title, day, d == today ? GroupKind.Today : GroupKind.Normal));
        }
        return groups;
    }
}
