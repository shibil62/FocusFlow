namespace FocusFlow.Models;

public sealed class Subtask
{
    public long Id;
    public string Title = "";
    public bool Done;
    public long? DoneAt;
    public Subtask() { }
    public Subtask(string title, bool done) { Title = title; Done = done; }
    public Subtask Copy() => new(Title, Done) { Id = Id, DoneAt = DoneAt };
}

public sealed class Category
{
    public long Id;
    public string Name = "";
    public string Color = "#8E8E93";
    public int SortOrder;
    public Category() { }
    public Category(long id, string name, string color) { Id = id; Name = name; Color = color; }
    public override string ToString() => Name;
}

public sealed class FocusSession
{
    public long Id;
    public long? TaskId;
    public long StartedAt, EndedAt;
    public int PlannedSeconds, ActualSeconds;
    public bool Completed;
}
