namespace FocusFlow.Data;

/// <summary>
/// Single shared SQLite connection (WAL) with schema versioning. Same file layout, pragmas, schema (v3) and
/// migrations as the Java original, so the same focusflow.db opens in both. All access is serialised by a lock.
/// </summary>
public static class Database
{
    public const int SchemaVersion = 3;
    private static readonly object Gate = new();
    private static SqliteConn? _conn;
    private static string _path = "";

    public static string Path => _path;

    public static void Open(string file)
    {
        lock (Gate)
        {
#if DEBUG
            var dir = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file)) ?? "";
            if (AppPaths.IsRealDir(dir) && Environment.GetEnvironmentVariable("FOCUSFLOW_ALLOW_REAL_DB") != "1")
                throw new DataException("Development safety: refusing to open the real FocusFlow database from a debug build. " +
                                        "Copy focusflow.db into " + System.IO.Path.Combine(System.IO.Path.GetDirectoryName(dir) ?? "", AppPaths.DevFolderName) + " instead.");
#endif
            Close();
            _path = file;
            var c = new SqliteConn(file);
            try
            {
                c.BusyTimeout(5000);
                c.Exec("PRAGMA foreign_keys = ON");
                c.Exec("PRAGMA journal_mode = WAL");
                c.Exec("PRAGMA synchronous = NORMAL");
                _conn = c;
                Migrate(c);
            }
            catch { c.Dispose(); _conn = null; throw; }
        }
    }

    public static void Close()
    {
        lock (Gate)
        {
            if (_conn == null) return;
            try { _conn.Exec("PRAGMA wal_checkpoint(TRUNCATE)"); } catch { }
            _conn.Dispose();
            _conn = null;
        }
    }

    public static T Run<T>(Func<SqliteConn, T> work)
    {
        lock (Gate) { return work(_conn ?? throw new DataException("Database is not open.")); }
    }
    public static void Run(Action<SqliteConn> work) => Run<object?>(c => { work(c); return null; });

    public static T Tx<T>(Func<SqliteConn, T> work)
    {
        lock (Gate)
        {
            var c = _conn ?? throw new DataException("Database is not open.");
            c.Exec("BEGIN");
            try { var r = work(c); c.Exec("COMMIT"); return r; }
            catch { try { c.Exec("ROLLBACK"); } catch { } throw; }
        }
    }
    public static void Tx(Action<SqliteConn> work) => Tx<object?>(c => { work(c); return null; });

    /// <summary>Writes a consistent copy of the live database. The target must not already exist.</summary>
    public static void BackupTo(string target)
    {
        lock (Gate)
        {
            if (File.Exists(target)) throw new DataException("Backup target already exists: " + target);
            var c = _conn ?? throw new DataException("Database is not open.");
            c.BackupTo(target);
        }
    }

    public static bool IsValidDatabase(string file)
    {
        try
        {
            using var c = new SqliteConn(file, create: false);
            return c.ScalarLong("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('tasks','categories')") == 2;
        }
        catch { return false; }
    }

    public static void RestoreFrom(string source)
    {
        lock (Gate)
        {
            var path = _path;
            Close();
            File.Delete(path + "-wal");
            File.Delete(path + "-shm");
            File.Copy(source, path, overwrite: true);
            Open(path);
        }
    }

    // ------------------------------------------------------------------ schema

    private static void Migrate(SqliteConn c)
    {
        int v = (int)c.ScalarLong("PRAGMA user_version");
        if (v > SchemaVersion) throw new DataException("This database was created by a newer version of FocusFlow.");
        if (v < 1) ApplyV1(c);
        if (v >= 1 && v < 2) SafetyCopy("focusflow-before-colors-update.db");
        if (v < 2) ApplyV2(c);
        if (v >= 2 && v < 3) SafetyCopy("focusflow-before-widget-update.db");
        if (v < 3) ApplyV3(c);
    }

    private static void SafetyCopy(string name)
    {
        try
        {
            var bak = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(_path) ?? ".", name);
            if (File.Exists(bak)) return;
            _conn!.BackupTo(bak);
        }
        catch { }
    }

    private static bool HasColumn(SqliteConn c, string table, string col)
    {
        using var s = c.Prepare("PRAGMA table_info(" + table + ")");
        while (s.Step()) if (string.Equals(s.Text(1), col, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static void InTx(SqliteConn c, Action body)
    {
        c.Exec("BEGIN");
        try { body(); c.Exec("COMMIT"); }
        catch { try { c.Exec("ROLLBACK"); } catch { } throw; }
    }

    private static void ApplyV3(SqliteConn c) => InTx(c, () =>
    {
        if (!HasColumn(c, "tasks", "deadline_all_day")) c.Exec("ALTER TABLE tasks ADD COLUMN deadline_all_day INTEGER NOT NULL DEFAULT 0");
        c.Exec("PRAGMA user_version = 3");
    });

    private static void ApplyV2(SqliteConn c) => InTx(c, () =>
    {
        if (!HasColumn(c, "tasks", "color")) c.Exec("ALTER TABLE tasks ADD COLUMN color TEXT");
        c.Exec("PRAGMA user_version = 2");
    });

    private static void ApplyV1(SqliteConn c) => InTx(c, () =>
    {
        c.Exec(@"CREATE TABLE IF NOT EXISTS categories(
                  id INTEGER PRIMARY KEY AUTOINCREMENT,
                  name TEXT NOT NULL UNIQUE,
                  color TEXT NOT NULL,
                  sort_order INTEGER NOT NULL DEFAULT 0)");
        c.Exec(@"CREATE TABLE IF NOT EXISTS tasks(
                  id INTEGER PRIMARY KEY AUTOINCREMENT,
                  title TEXT NOT NULL,
                  description TEXT NOT NULL DEFAULT '',
                  notes TEXT NOT NULL DEFAULT '',
                  category_id INTEGER REFERENCES categories(id) ON DELETE SET NULL,
                  priority INTEGER NOT NULL DEFAULT 1,
                  status INTEGER NOT NULL DEFAULT 0,
                  scheduled_start INTEGER,
                  scheduled_end INTEGER,
                  all_day INTEGER NOT NULL DEFAULT 0,
                  deadline INTEGER,
                  estimated_minutes INTEGER NOT NULL DEFAULT 0,
                  completed_at INTEGER,
                  created_at INTEGER NOT NULL,
                  updated_at INTEGER NOT NULL,
                  archived INTEGER NOT NULL DEFAULT 0,
                  recurrence TEXT NOT NULL DEFAULT 'NONE',
                  recurrence_parent INTEGER)");
        c.Exec(@"CREATE TABLE IF NOT EXISTS subtasks(
                  id INTEGER PRIMARY KEY AUTOINCREMENT,
                  task_id INTEGER NOT NULL REFERENCES tasks(id) ON DELETE CASCADE,
                  title TEXT NOT NULL,
                  done INTEGER NOT NULL DEFAULT 0,
                  done_at INTEGER,
                  sort_order INTEGER NOT NULL DEFAULT 0)");
        c.Exec(@"CREATE TABLE IF NOT EXISTS focus_sessions(
                  id INTEGER PRIMARY KEY AUTOINCREMENT,
                  task_id INTEGER REFERENCES tasks(id) ON DELETE SET NULL,
                  started_at INTEGER NOT NULL,
                  ended_at INTEGER NOT NULL,
                  planned_seconds INTEGER NOT NULL,
                  actual_seconds INTEGER NOT NULL,
                  completed INTEGER NOT NULL DEFAULT 0)");
        c.Exec(@"CREATE TABLE IF NOT EXISTS settings(
                  key TEXT PRIMARY KEY,
                  value TEXT NOT NULL)");
        c.Exec(@"CREATE TABLE IF NOT EXISTS task_history(
                  id INTEGER PRIMARY KEY AUTOINCREMENT,
                  task_id INTEGER NOT NULL REFERENCES tasks(id) ON DELETE CASCADE,
                  event TEXT NOT NULL,
                  detail TEXT,
                  at INTEGER NOT NULL)");
        c.Exec(@"CREATE TABLE IF NOT EXISTS notifications(
                  id INTEGER PRIMARY KEY AUTOINCREMENT,
                  dedupe_key TEXT NOT NULL UNIQUE,
                  task_id INTEGER REFERENCES tasks(id) ON DELETE SET NULL,
                  kind TEXT NOT NULL,
                  message TEXT NOT NULL,
                  fired_at INTEGER NOT NULL,
                  read INTEGER NOT NULL DEFAULT 0)");
        c.Exec("CREATE INDEX IF NOT EXISTS idx_tasks_start ON tasks(scheduled_start)");
        c.Exec("CREATE INDEX IF NOT EXISTS idx_tasks_deadline ON tasks(deadline)");
        c.Exec("CREATE INDEX IF NOT EXISTS idx_tasks_status ON tasks(status)");
        c.Exec("CREATE INDEX IF NOT EXISTS idx_subtasks_task ON subtasks(task_id)");
        c.Exec("CREATE INDEX IF NOT EXISTS idx_focus_started ON focus_sessions(started_at)");
        c.Exec("CREATE INDEX IF NOT EXISTS idx_history_task ON task_history(task_id)");
        string[][] cats =
        {
            new[]{"Study","#5E5CE6"}, new[]{"College","#0A84FF"}, new[]{"Work","#FF9F0A"},
            new[]{"Personal","#30D158"}, new[]{"Exercise","#FF375F"}, new[]{"Projects","#40C8E0"}, new[]{"Other","#8E8E93"}
        };
        using (var ps = c.Prepare("INSERT OR IGNORE INTO categories(name,color,sort_order) VALUES(?,?,?)"))
        {
            int i = 0;
            foreach (var cat in cats)
            {
                ps.Text(1, cat[0]).Text(2, cat[1]).Int(3, i++);
                ps.Step();
                ps.Reset();
            }
        }
        c.Exec("PRAGMA user_version = 1");
    });
}
