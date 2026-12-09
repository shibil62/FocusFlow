namespace FocusFlow.Models;

public enum Priority { Low, Normal, High, Critical }
public enum Status { NotStarted, InProgress, Completed }
public enum Recurrence { None, Daily, Weekly, Monthly }

public static class EnumLabels
{
    public static string Label(this Priority p) => p switch { Priority.Low => "Low", Priority.Normal => "Normal", Priority.High => "High", _ => "Critical" };
    public static string Label(this Status s) => s switch { Status.NotStarted => "Not Started", Status.InProgress => "In Progress", _ => "Completed" };
    public static string Label(this Recurrence r) => r switch { Recurrence.Daily => "Every day", Recurrence.Weekly => "Every week", Recurrence.Monthly => "Every month", _ => "Does not repeat" };

    /// <summary>Same clamping behaviour as Priority.of / Status.of in the Java original.</summary>
    public static Priority PriorityOf(int i) => (Priority)Math.Max(0, Math.Min(3, i));
    public static Status StatusOf(int i) => (Status)Math.Max(0, Math.Min(2, i));

    /// <summary>Stored as the enum NAME in SQLite (NONE/DAILY/...), exactly like the original.</summary>
    public static string ToDb(this Recurrence r) => r.ToString().ToUpperInvariant();
    public static Recurrence ParseRecurrence(string? s) =>
        Enum.TryParse<Recurrence>(s, ignoreCase: true, out var r) ? r : Recurrence.None;

    public static DateTime Shift(this Recurrence r, DateTime t, int times)
    {
        var x = t;
        for (int i = 0; i < times; i++)
            x = r switch { Recurrence.Daily => x.AddDays(1), Recurrence.Weekly => x.AddDays(7), Recurrence.Monthly => x.AddMonths(1), _ => x };
        return x;
    }
}
