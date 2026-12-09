using FocusFlow.Models;
using FocusFlow.Utilities;

namespace FocusFlow.Data;

public sealed class TaskRepository
{
    private const string Cols = "id,title,description,notes,category_id,priority,status,scheduled_start," +
        "scheduled_end,all_day,deadline,estimated_minutes,completed_at,created_at,updated_at,archived," +
        "recurrence,recurrence_parent,color,deadline_all_day";
    private const string Insert = "INSERT INTO tasks(title,description,notes,category_id,priority,status," +
        "scheduled_start,scheduled_end,all_day,deadline,estimated_minutes,completed_at,created_at,updated_at," +
        "archived,recurrence,recurrence_parent,color,deadline_all_day) VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?,?)";
    private const string Update = "UPDATE tasks SET title=?,description=?,notes=?,category_id=?,priority=?," +
        "status=?,scheduled_start=?,scheduled_end=?,all_day=?,deadline=?,estimated_minutes=?,completed_at=?," +
        "created_at=?,updated_at=?,archived=?,recurrence=?,recurrence_parent=?,color=?,deadline_all_day=? WHERE id=?";

    public List<TaskItem> FindAll() => Database.Run(c =>
    {
        var map = new Dictionary<long, TaskItem>();
        var order = new List<TaskItem>();
        using (var s = c.Prepare("SELECT " + Cols + " FROM tasks ORDER BY id"))
            while (s.Step()) { var t = Read(s); map[t.Id] = t; order.Add(t); }
        using (var s = c.Prepare("SELECT task_id,title,done,done_at FROM subtasks ORDER BY task_id, sort_order, id"))
            while (s.Step())
            {
                if (!map.TryGetValue(s.Long(0), out var t)) continue;
                t.Subtasks.Add(new Subtask(s.Text(1) ?? "", s.Int32(2) != 0) { DoneAt = s.LongOrNull(3) });
            }
        return order;
    });

    public void Insert_(TaskItem t) => Database.Tx(c =>
    {
        using (var ps = c.Prepare(Insert)) { Bind(ps, t); ps.Step(); }
        t.Id = c.LastInsertId;
        SaveSubtasks(c, t);
    });

    public void Update_(TaskItem t) => Database.Tx(c =>
    {
        using (var ps = c.Prepare(Update)) { Bind(ps, t); ps.Int(20, t.Id); ps.Step(); }
        SaveSubtasks(c, t);
    });

    public void UpdateColor(long id, string color) => Database.Run(c =>
    {
        using var ps = c.Prepare("UPDATE tasks SET color=? WHERE id=?");
        ps.Text(1, color).Int(2, id).Step();
    });

    public void Delete(long id) => Database.Run(c =>
    {
        using var ps = c.Prepare("DELETE FROM tasks WHERE id=?");
        ps.Int(1, id).Step();
    });

    public void History(long taskId, string ev, string? detail) => Database.Run(c =>
    {
        using var ps = c.Prepare("INSERT INTO task_history(task_id,event,detail,at) VALUES(?,?,?,?)");
        ps.Int(1, taskId).Text(2, ev).Text(3, detail).Int(4, Time.Now()).Step();
    });

    private static void SaveSubtasks(SqliteConn c, TaskItem t)
    {
        using (var del = c.Prepare("DELETE FROM subtasks WHERE task_id=?")) { del.Int(1, t.Id).Step(); }
        using var ps = c.Prepare("INSERT INTO subtasks(task_id,title,done,done_at,sort_order) VALUES(?,?,?,?,?)");
        int i = 0;
        foreach (var s in t.Subtasks)
        {
            ps.Int(1, t.Id).Text(2, s.Title).Int(3, s.Done ? 1 : 0).Int(4, s.DoneAt).Int(5, i++);
            ps.Step();
            ps.Reset();
        }
    }

    private static void Bind(Stmt ps, TaskItem t)
    {
        ps.Text(1, t.Title).Text(2, t.Description ?? "").Text(3, t.Notes ?? "").Int(4, t.CategoryId)
          .Int(5, (int)t.Priority).Int(6, (int)t.Status).Int(7, t.Start).Int(8, t.End).Int(9, t.AllDay ? 1 : 0)
          .Int(10, t.Deadline).Int(11, t.EstimatedMinutes).Int(12, t.CompletedAt).Int(13, t.CreatedAt).Int(14, t.UpdatedAt)
          .Int(15, t.Archived ? 1 : 0).Text(16, t.Recurrence.ToDb()).Int(17, t.RecurrenceParent);
        if (string.IsNullOrWhiteSpace(t.Color)) ps.Null(18); else ps.Text(18, t.Color);
        ps.Int(19, t.DeadlineAllDay ? 1 : 0);
    }

    private static TaskItem Read(Stmt s) => new()
    {
        Id = s.Long(0), Title = s.Text(1) ?? "", Description = s.Text(2) ?? "", Notes = s.Text(3) ?? "",
        CategoryId = s.LongOrNull(4), Priority = EnumLabels.PriorityOf(s.Int32(5)), Status = EnumLabels.StatusOf(s.Int32(6)),
        Start = s.LongOrNull(7), End = s.LongOrNull(8), AllDay = s.Int32(9) != 0, Deadline = s.LongOrNull(10),
        EstimatedMinutes = s.Int32(11), CompletedAt = s.LongOrNull(12), CreatedAt = s.Long(13), UpdatedAt = s.Long(14),
        Archived = s.Int32(15) != 0, Recurrence = EnumLabels.ParseRecurrence(s.Text(16)), RecurrenceParent = s.LongOrNull(17),
        Color = s.Text(18), DeadlineAllDay = s.Int32(19) != 0
    };
}

public sealed class CategoryRepository
{
    public List<Category> FindAll() => Database.Run(c =>
    {
        var list = new List<Category>();
        using var s = c.Prepare("SELECT id,name,color,sort_order FROM categories ORDER BY sort_order, id");
        while (s.Step()) list.Add(new Category(s.Long(0), s.Text(1) ?? "", s.Text(2) ?? "#8E8E93") { SortOrder = s.Int32(3) });
        return list;
    });

    public void Insert(Category cat) => Database.Tx(c =>
    {
        using (var ps = c.Prepare("INSERT INTO categories(name,color,sort_order) VALUES(?,?,?)"))
            ps.Text(1, cat.Name).Text(2, cat.Color).Int(3, cat.SortOrder).Step();
        cat.Id = c.LastInsertId;
    });

    public void Update(Category cat) => Database.Run(c =>
    {
        using var ps = c.Prepare("UPDATE categories SET name=?, color=?, sort_order=? WHERE id=?");
        ps.Text(1, cat.Name).Text(2, cat.Color).Int(3, cat.SortOrder).Int(4, cat.Id).Step();
    });

    public void Delete(long id) => Database.Run(c =>
    {
        using var ps = c.Prepare("DELETE FROM categories WHERE id=?");
        ps.Int(1, id).Step();
    });
}

public sealed class SettingsRepository
{
    public Dictionary<string, string> LoadAll() => Database.Run(c =>
    {
        var m = new Dictionary<string, string>();
        using var s = c.Prepare("SELECT key,value FROM settings");
        while (s.Step()) m[s.Text(0) ?? ""] = s.Text(1) ?? "";
        return m;
    });

    public void Put(string key, string value) => Database.Run(c =>
    {
        using var ps = c.Prepare("INSERT OR REPLACE INTO settings(key,value) VALUES(?,?)");
        ps.Text(1, key).Text(2, value).Step();
    });

    public void Remove(string key) => Database.Run(c =>
    {
        using var ps = c.Prepare("DELETE FROM settings WHERE key=?");
        ps.Text(1, key).Step();
    });
}

public sealed class FocusRepository
{
    public void Insert(FocusSession s) => Database.Run(c =>
    {
        using (var ps = c.Prepare("INSERT INTO focus_sessions(task_id,started_at,ended_at,planned_seconds,actual_seconds,completed) VALUES(?,?,?,?,?,?)"))
            ps.Int(1, s.TaskId).Int(2, s.StartedAt).Int(3, s.EndedAt).Int(4, s.PlannedSeconds).Int(5, s.ActualSeconds).Int(6, s.Completed ? 1 : 0).Step();
        s.Id = c.LastInsertId;
    });

    public List<FocusSession> FindAll() => Database.Run(c =>
    {
        var list = new List<FocusSession>();
        using var st = c.Prepare("SELECT id,task_id,started_at,ended_at,planned_seconds,actual_seconds,completed FROM focus_sessions ORDER BY started_at DESC");
        while (st.Step())
            list.Add(new FocusSession
            {
                Id = st.Long(0), TaskId = st.LongOrNull(1), StartedAt = st.Long(2), EndedAt = st.Long(3),
                PlannedSeconds = st.Int32(4), ActualSeconds = st.Int32(5), Completed = st.Int32(6) != 0
            });
        return list;
    });

    public long SecondsBetween(long fromMs, long toMs) => Database.Run(c =>
    {
        using var ps = c.Prepare("SELECT COALESCE(SUM(actual_seconds),0) FROM focus_sessions WHERE started_at>=? AND started_at<?");
        ps.Int(1, fromMs).Int(2, toMs);
        return ps.Step() ? ps.Long(0) : 0L;
    });
}

public sealed class NotificationRepository
{
    /// <summary>Returns true when the notification is new (the key had not fired before).</summary>
    public bool TryInsert(string key, long? taskId, string kind, string message) => Database.Run(c =>
    {
        using var ps = c.Prepare("INSERT OR IGNORE INTO notifications(dedupe_key,task_id,kind,message,fired_at,read) VALUES(?,?,?,?,?,0)");
        ps.Text(1, key).Int(2, taskId).Text(3, kind).Text(4, message).Int(5, Time.Now()).Step();
        return c.Changes > 0;
    });

    public void PruneOlderThan(long ms) => Database.Run(c =>
    {
        using var ps = c.Prepare("DELETE FROM notifications WHERE fired_at<?");
        ps.Int(1, ms).Step();
    });
}
