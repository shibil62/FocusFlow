using System.Text;
using FocusFlow.Data;
using FocusFlow.Models;
using FocusFlow.Utilities;

namespace FocusFlow.Services;

/// <summary>Manual and automatic backups, restore with a safety copy, and CSV/JSON export. Existing files are never overwritten.</summary>
public sealed class BackupService
{
    private readonly TaskService _tasks;
    private readonly CategoryService _cats;
    private readonly FocusService _focus;
    /// <summary>Re-reads everything after a restore (set by the composition root).</summary>
    public Action? ReloadAll;

    public BackupService(TaskService tasks, CategoryService cats, FocusService focus) { _tasks = tasks; _cats = cats; _focus = focus; }

    private static string Unique(string dir, string baseName, string ext)
    {
        var p = Path.Combine(dir, baseName + ext);
        int n = 2;
        while (File.Exists(p)) p = Path.Combine(dir, baseName + "-" + n++ + ext);
        return p;
    }
    private static string StripExt(string n) { int i = n.LastIndexOf('.'); return i > 0 ? n[..i] : n; }
    private static string Stamp() => DateTime.Now.ToString("yyyyMMdd-HHmmss");

    public string BackupNow()
    {
        var target = Unique(AppPaths.BackupDir(), "focusflow-backup-" + Stamp(), ".db");
        Database.BackupTo(target);
        return target;
    }

    public string BackupTo(string target)
    {
        var t = File.Exists(target) ? Unique(Path.GetDirectoryName(target)!, StripExt(Path.GetFileName(target)), ".db") : target;
        Database.BackupTo(t);
        return t;
    }

    /// <summary>One automatic backup per day, keeping the newest seven.</summary>
    public void AutoBackupIfNeeded()
    {
        try
        {
            var dir = AppPaths.AutoBackupDir();
            var today = Path.Combine(dir, "auto-" + DateTime.Now.ToString("yyyyMMdd") + ".db");
            if (!File.Exists(today)) Database.BackupTo(today);
            var files = Directory.GetFiles(dir).Where(p => Path.GetFileName(p).StartsWith("auto-")).OrderBy(p => Path.GetFileName(p), StringComparer.Ordinal).ToList();
            while (files.Count > 7) { File.Delete(files[0]); files.RemoveAt(0); }
        }
        catch { }
    }

    /// <summary>Restores a backup. The current data is first copied to a pre-restore file so nothing is lost.</summary>
    public string Restore(string source)
    {
        if (!Database.IsValidDatabase(source)) throw new IOException("That file is not a FocusFlow database.");
        var safety = Unique(AppPaths.BackupDir(), "pre-restore-" + Stamp(), ".db");
        Database.BackupTo(safety);
        Database.RestoreFrom(source);
        ReloadAll?.Invoke();
        return safety;
    }

    private static string Iso(long? ms) => ms == null ? "" : Json.JavaIso(Time.Dt(ms.Value)).Replace('T', ' ');
    private static string B(bool v) => v ? "true" : "false";

    public string ExportCsv(string file)
    {
        var outp = File.Exists(file) ? Unique(Path.GetDirectoryName(file)!, StripExt(Path.GetFileName(file)), ".csv") : file;
        var b = new StringBuilder("\uFEFF");
        b.Append("id,title,description,category,priority,status,scheduled_start,scheduled_end,all_day,deadline,")
         .Append("estimated_minutes,completed_at,subtasks_done,subtasks_total,recurrence,archived,notes\n");
        foreach (var t in _tasks.AllIncludingArchived())
        {
            var c = _cats.ById(t.CategoryId);
            b.Append(t.Id).Append(',').Append(Json.Csv(t.Title)).Append(',').Append(Json.Csv(t.Description)).Append(',')
             .Append(Json.Csv(c?.Name ?? "")).Append(',').Append(t.Priority.Label()).Append(',')
             .Append(t.Status.Label()).Append(',').Append(Iso(t.Start)).Append(',').Append(Iso(t.End)).Append(',')
             .Append(B(t.AllDay)).Append(',').Append(Iso(t.Deadline)).Append(',').Append(t.EstimatedMinutes).Append(',')
             .Append(Iso(t.CompletedAt)).Append(',').Append(t.SubtasksDone).Append(',').Append(t.Subtasks.Count)
             .Append(',').Append(t.Recurrence.ToDb()).Append(',').Append(B(t.Archived)).Append(',')
             .Append(Json.Csv(t.Notes)).Append('\n');
        }
        File.WriteAllText(outp, b.ToString(), new UTF8Encoding(false));
        return outp;
    }

    private static string? Nz(string s) => s.Length == 0 ? null : s;

    public string ExportJson(string file)
    {
        var outp = File.Exists(file) ? Unique(Path.GetDirectoryName(file)!, StripExt(Path.GetFileName(file)), ".json") : file;
        var b = new StringBuilder("{\n  \"exportedAt\": ").Append(Json.Quote(Json.JavaIso(DateTime.Now)));
        b.Append(",\n  \"categories\": [");
        bool first = true;
        foreach (var c in _cats.All())
        {
            b.Append(first ? "\n    " : ",\n    ").Append("{\"name\": ").Append(Json.Quote(c.Name)).Append(", \"color\": ").Append(Json.Quote(c.Color)).Append('}');
            first = false;
        }
        b.Append("\n  ],\n  \"tasks\": [");
        first = true;
        foreach (var t in _tasks.AllIncludingArchived())
        {
            var c = _cats.ById(t.CategoryId);
            b.Append(first ? "\n    " : ",\n    ").Append("{\"id\": ").Append(t.Id)
             .Append(", \"title\": ").Append(Json.Quote(t.Title))
             .Append(", \"description\": ").Append(Json.Quote(t.Description))
             .Append(", \"notes\": ").Append(Json.Quote(t.Notes))
             .Append(", \"category\": ").Append(Json.Quote(c?.Name))
             .Append(", \"priority\": ").Append(Json.Quote(t.Priority.Label()))
             .Append(", \"status\": ").Append(Json.Quote(t.Status.Label()))
             .Append(", \"scheduledStart\": ").Append(Json.Quote(Nz(Iso(t.Start))))
             .Append(", \"scheduledEnd\": ").Append(Json.Quote(Nz(Iso(t.End))))
             .Append(", \"allDay\": ").Append(B(t.AllDay))
             .Append(", \"deadline\": ").Append(Json.Quote(Nz(Iso(t.Deadline))))
             .Append(", \"estimatedMinutes\": ").Append(t.EstimatedMinutes)
             .Append(", \"completedAt\": ").Append(Json.Quote(Nz(Iso(t.CompletedAt))))
             .Append(", \"archived\": ").Append(B(t.Archived))
             .Append(", \"subtasks\": [");
            for (int i = 0; i < t.Subtasks.Count; i++)
            {
                var s = t.Subtasks[i];
                if (i > 0) b.Append(", ");
                b.Append("{\"title\": ").Append(Json.Quote(s.Title)).Append(", \"done\": ").Append(B(s.Done)).Append('}');
            }
            b.Append("]}");
            first = false;
        }
        b.Append("\n  ],\n  \"focusSessions\": [");
        first = true;
        foreach (var s in _focus.Sessions())
        {
            b.Append(first ? "\n    " : ",\n    ").Append("{\"taskId\": ").Append(s.TaskId == null ? "null" : s.TaskId.Value.ToString())
             .Append(", \"startedAt\": ").Append(Json.Quote(Iso(s.StartedAt)))
             .Append(", \"plannedSeconds\": ").Append(s.PlannedSeconds)
             .Append(", \"actualSeconds\": ").Append(s.ActualSeconds)
             .Append(", \"completed\": ").Append(B(s.Completed)).Append('}');
            first = false;
        }
        b.Append("\n  ]\n}\n");
        File.WriteAllText(outp, b.ToString(), new UTF8Encoding(false));
        return outp;
    }
}
