namespace FocusFlow.Models;

/// <summary>Order matters: the middle levels are compared by ordinal when escalating (same as Java).</summary>
public enum UrgencyLevel { None, Done, Comfortable, Approaching, Urgent, Critical, Overdue }

public static class UrgencyLevelExt
{
    public static string Label(this UrgencyLevel l) => l switch
    {
        UrgencyLevel.None => "No deadline", UrgencyLevel.Done => "Completed", UrgencyLevel.Comfortable => "Comfortable",
        UrgencyLevel.Approaching => "Approaching", UrgencyLevel.Urgent => "Urgent", UrgencyLevel.Critical => "Critical", _ => "Overdue"
    };
}

public sealed record Urgency(UrgencyLevel Level, int Score, string Message, string Countdown, bool Overloaded)
{
    public bool IsHot => Level is UrgencyLevel.Urgent or UrgencyLevel.Critical or UrgencyLevel.Overdue;
}
