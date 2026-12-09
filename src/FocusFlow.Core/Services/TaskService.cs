using FocusFlow.Data;
using FocusFlow.Models;
using FocusFlow.Utilities;

namespace FocusFlow.Services;

/// <summary>In-memory task cache backed by SQLite. All mutations go through here so undo and history stay consistent.</summary>
public sealed class TaskService : Notifier
{
    private readonly TaskRepository _repo;
    private readonly List<TaskItem> _cache = new();
    private readonly LinkedList<(string Label, Action Action)> _undo = new();

    public TaskService(TaskRepository repo)
    {
        _repo = repo;
        _cache.AddRange(repo.FindAll());
        // Tasks made before colours existed get a random one once, and keep it.
        foreach (var t in _cache)
            if (t.Color == null) { t.Color = RandomColor(); _repo.UpdateColor(t.Id, t.Color); }
        ExpirePastEvents();
    }

    /// <summary>"Just a date" tasks quietly move to Completed (dated on their own day) once that day is over.</summary>
    public void ExpirePastEvents()
    {
        var today = Time.Today();
        bool any = false;
        foreach (var t in _cache.ToList())
        {
            if (t.IsCompleted || !t.IsDayEvent || !(t.DeadlineDate!.Value < today)) continue;
            var c = t.Copy();
            c.Status = Status.Completed;
            c.CompletedAt = Time.Ms(t.DeadlineDate!.Value.AddHours(23).AddMinutes(59));
            Save(c);
            any = true;
        }
        if (any) Fire();
    }

    public void Reload() { _cache.Clear(); _cache.AddRange(_repo.FindAll()); _undo.Clear(); Fire(); }

    // ---------------------------------------------------------------- queries

    /// <summary>Active (non-archived) tasks. The returned objects are shared: never mutate them, Copy() first.</summary>
    public List<TaskItem> All() => _cache.Where(t => !t.Archived).ToList();
    public List<TaskItem> AllIncludingArchived() => new(_cache);
    public TaskItem? Get(long id) => _cache.FirstOrDefault(t => t.Id == id);

    public static bool IsOverdue(TaskItem t) => !t.IsCompleted && t.Deadline != null && t.Deadline < Time.Now();

    public List<TaskItem> ForDay(DateTime d) =>
        All().Where(t => t.ShowsOn(d) || t.ShowsAsDueOn(d))
             .OrderBy(t => !t.AllDay && t.Start != null)
             .ThenBy(t => t.Start ?? long.MaxValue)
             .ThenBy(t => t.Deadline ?? long.MaxValue).ToList();

    /// <summary>Unfinished tasks scheduled on an earlier day: candidates for the "move to today" suggestion.</summary>
    public List<TaskItem> RolloverCandidates()
    {
        var today = Time.Today();
        return All().Where(t => !t.IsCompleted && t.Start != null && t.LastDay()!.Value < today).OrderBy(t => t.Start!.Value).ToList();
    }

    /// <summary>java.awt.Color.HSBtoRGB, so the random-colour recipe is identical to the original.</summary>
    public static (int r, int g, int b) HsbToRgb(float hue, float saturation, float brightness)
    {
        int r = 0, g = 0, b = 0;
        if (saturation == 0) { r = g = b = (int)(brightness * 255.0f + 0.5f); }
        else
        {
            float h = (hue - (float)Math.Floor(hue)) * 6.0f;
            float f = h - (float)Math.Floor(h);
            float p = brightness * (1.0f - saturation);
            float q = brightness * (1.0f - saturation * f);
            float t = brightness * (1.0f - (saturation * (1.0f - f)));
            switch ((int)h)
            {
                case 0: r = (int)(brightness * 255.0f + 0.5f); g = (int)(t * 255.0f + 0.5f); b = (int)(p * 255.0f + 0.5f); break;
                case 1: r = (int)(q * 255.0f + 0.5f); g = (int)(brightness * 255.0f + 0.5f); b = (int)(p * 255.0f + 0.5f); break;
                case 2: r = (int)(p * 255.0f + 0.5f); g = (int)(brightness * 255.0f + 0.5f); b = (int)(t * 255.0f + 0.5f); break;
                case 3: r = (int)(p * 255.0f + 0.5f); g = (int)(q * 255.0f + 0.5f); b = (int)(brightness * 255.0f + 0.5f); break;
                case 4: r = (int)(t * 255.0f + 0.5f); g = (int)(p * 255.0f + 0.5f); b = (int)(brightness * 255.0f + 0.5f); break;
                case 5: r = (int)(brightness * 255.0f + 0.5f); g = (int)(p * 255.0f + 0.5f); b = (int)(q * 255.0f + 0.5f); break;
            }
        }
        return (r, g, b);
    }

    public static string ColorFrom(float h, float s, float v)
    {
        var (r, g, b) = HsbToRgb(h, s, v);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    /// <summary>A random, good-looking colour: random hue, always vivid enough to read on both themes.</summary>
    public static string RandomColor()
    {
        var r = Random.Shared;
        return ColorFrom(r.NextSingle(), 0.60f + r.NextSingle() * 0.30f, 0.80f + r.NextSingle() * 0.20f);
    }

    // -------------------------------------------------------------- mutations

    public TaskItem Save(TaskItem edited)
    {
        long now = Time.Now();
        var old = edited.Id == 0 ? null : Get(edited.Id);
        edited.UpdatedAt = now;
        if (edited.CreatedAt == 0) edited.CreatedAt = now;

        bool becameDone = false;
        if (old != null)
        {
            if (!old.IsCompleted && edited.IsCompleted) { becameDone = true; edited.CompletedAt ??= now; }
            else if (old.IsCompleted && !edited.IsCompleted) edited.CompletedAt = null;
        }
        else if (edited.IsCompleted && edited.CompletedAt == null) edited.CompletedAt = now;

        if (old == null)
        {
            edited.Color ??= RandomColor();
            _repo.Insert_(edited);
            _cache.Add(edited);
            _repo.History(edited.Id, "created", edited.Title);
        }
        else
        {
            _repo.Update_(edited);
            _cache[_cache.IndexOf(old)] = edited;
            _repo.History(edited.Id, becameDone ? "completed" : "updated", edited.Title);
        }
        if (becameDone) SpawnNext(edited);
        Fire();
        return edited;
    }

    /// <summary>Saves and records an undo step that restores the previous version.</summary>
    public void SaveUndoable(TaskItem after, string label)
    {
        var cur = Get(after.Id);
        var before = cur?.Copy();
        Save(after);
        if (before != null) PushUndo(label, () => Save(before.Copy()));
    }

    public void Complete(TaskItem t)
    {
        var before = t.Copy();
        var c = t.Copy();
        c.Status = Status.Completed;
        Save(c);
        PushUndo("Completed", () =>
        {
            RemoveSpawned(before.Id);
            var cur = Get(before.Id);
            if (cur != null) { var x = cur.Copy(); x.Status = before.Status; Save(x); }
        });
    }

    public void Reopen(TaskItem t)
    {
        var before = t.Copy();
        var c = t.Copy();
        c.Status = c.SubtasksDone > 0 ? Status.InProgress : Status.NotStarted;
        Save(c);
        PushUndo("Reopened", () =>
        {
            var cur = Get(before.Id);
            if (cur != null) { var x = cur.Copy(); x.Status = Status.Completed; x.CompletedAt = before.CompletedAt; Save(x); }
        });
    }

    public void MarkInProgress(long id)
    {
        var t = Get(id);
        if (t != null && t.Status == Status.NotStarted) { var c = t.Copy(); c.Status = Status.InProgress; Save(c); }
    }

    /// <summary>Toggles one subtask. Returns true when every subtask is now done and the parent is still open.</summary>
    public bool ToggleSubtask(TaskItem t, int index)
    {
        var c = t.Copy();
        var s = c.Subtasks[index];
        s.Done = !s.Done;
        s.DoneAt = s.Done ? Time.Now() : null;
        if (s.Done && c.Status == Status.NotStarted) c.Status = Status.InProgress;
        Save(c);
        return c.SubtasksDone == c.Subtasks.Count && !c.IsCompleted;
    }

    public void Reschedule(TaskItem t, DateTime start, DateTime end)
    {
        var c = t.Copy();
        c.AllDay = false;
        c.SetStart(start);
        c.SetEnd(end);
        SaveUndoable(c, "Rescheduled");
    }

    public void Archive(TaskItem t, bool archived)
    {
        var c = t.Copy();
        c.Archived = archived;
        SaveUndoable(c, archived ? "Archived" : "Unarchived");
    }

    public void Delete(TaskItem t)
    {
        var snapshot = t.Copy();
        _repo.Delete(t.Id);
        _cache.RemoveAll(x => x.Id == t.Id);
        Fire();
        PushUndo("Deleted", () => { var restored = snapshot.Copy(); restored.Id = 0; Save(restored); });
    }

    private void RemoveSpawned(long parentId)
    {
        var kids = _cache.Where(t => t.RecurrenceParent == parentId && !t.IsCompleted).ToList();
        foreach (var k in kids) { _repo.Delete(k.Id); _cache.Remove(k); }
    }

    private void SpawnNext(TaskItem done)
    {
        if (done.Recurrence == Recurrence.None) return;
        if (_cache.Any(t => t.RecurrenceParent == done.Id)) return;
        var n = done.Copy();
        n.Id = 0;
        n.Status = Status.NotStarted;
        n.CompletedAt = null;
        n.CreatedAt = 0;
        n.Archived = false;
        n.RecurrenceParent = done.Id;
        foreach (var s in n.Subtasks) { s.Done = false; s.DoneAt = null; }

        var today = Time.Today();
        DateTime? refDate = done.ScheduledDate ?? done.DeadlineDate;
        int steps = 1;
        if (refDate != null)
            while (steps < 400 && done.Recurrence.Shift(refDate.Value.Date, steps).Date < today) steps++;
        if (done.Start != null) n.SetStart(done.Recurrence.Shift(done.StartDT!.Value, steps));
        if (done.End != null) n.SetEnd(done.Recurrence.Shift(done.EndDT!.Value, steps));
        if (done.Deadline != null) n.SetDeadline(done.Recurrence.Shift(done.DeadlineDT!.Value, steps));
        Save(n);
    }

    // ------------------------------------------------------------------- undo

    private void PushUndo(string label, Action action)
    {
        _undo.AddFirst((label, action));
        while (_undo.Count > 30) _undo.RemoveLast();
    }

    public bool CanUndo => _undo.Count > 0;

    /// <summary>Runs the most recent undo step and returns its label (or null when there is nothing to undo).</summary>
    public string? UndoLast()
    {
        if (_undo.Count == 0) return null;
        var u = _undo.First!.Value;
        _undo.RemoveFirst();
        u.Action();
        return u.Label;
    }
}
