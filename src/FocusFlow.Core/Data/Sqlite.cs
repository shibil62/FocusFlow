using System.Runtime.InteropServices;

namespace FocusFlow.Data;

public sealed class DataException : Exception
{
    public DataException(string message) : base(message) { }
}

/// <summary>One SQLite connection. Not thread-safe by itself: Database serialises all access (like the original).</summary>
public sealed class SqliteConn : IDisposable
{
    internal IntPtr Handle;

    public SqliteConn(string file, bool create = true)
    {
        int flags = Native.OPEN_READWRITE | Native.OPEN_FULLMUTEX | (create ? Native.OPEN_CREATE : 0);
        int rc = Native.sqlite3_open_v2(file, out Handle, flags, IntPtr.Zero);
        if (rc != Native.OK)
        {
            var msg = Handle == IntPtr.Zero ? "rc=" + rc : Native.Err(Handle);
            if (Handle != IntPtr.Zero) Native.sqlite3_close_v2(Handle);
            Handle = IntPtr.Zero;
            throw new DataException("Could not open the database: " + msg);
        }
    }

    public void BusyTimeout(int ms) => Native.sqlite3_busy_timeout(Handle, ms);
    public long LastInsertId => Native.sqlite3_last_insert_rowid(Handle);
    public int Changes => Native.sqlite3_changes(Handle);

    public void Exec(string sql)
    {
        using var s = Prepare(sql);
        while (s.Step()) { }
    }

    public Stmt Prepare(string sql)
    {
        int rc = Native.sqlite3_prepare_v2(Handle, sql, -1, out var st, IntPtr.Zero);
        if (rc != Native.OK) throw new DataException(Native.Err(Handle) + " [" + sql + "]");
        return new Stmt(this, st);
    }

    public long ScalarLong(string sql)
    {
        using var s = Prepare(sql);
        return s.Step() ? s.Long(0) : 0;
    }

    /// <summary>Consistent online copy using SQLite's backup API (target must not exist).</summary>
    public void BackupTo(string target)
    {
        using var dst = new SqliteConn(target);
        var b = Native.sqlite3_backup_init(dst.Handle, "main", Handle, "main");
        if (b == IntPtr.Zero) throw new DataException("Backup failed: " + Native.Err(dst.Handle));
        int rc;
        do { rc = Native.sqlite3_backup_step(b, -1); } while (rc == 5 /*BUSY*/ || rc == 6 /*LOCKED*/);
        Native.sqlite3_backup_finish(b);
        if (rc != Native.DONE) throw new DataException("Backup failed (rc=" + rc + ")");
    }

    public void Dispose()
    {
        if (Handle != IntPtr.Zero) { Native.sqlite3_close_v2(Handle); Handle = IntPtr.Zero; }
    }
}

public sealed class Stmt : IDisposable
{
    private readonly SqliteConn _c;
    private IntPtr _s;
    internal Stmt(SqliteConn c, IntPtr s) { _c = c; _s = s; }

    public Stmt Null(int i) { Check(Native.sqlite3_bind_null(_s, i)); return this; }
    public Stmt Int(int i, long v) { Check(Native.sqlite3_bind_int64(_s, i, v)); return this; }
    public Stmt Int(int i, long? v) => v is null ? Null(i) : Int(i, v.Value);
    public Stmt Bool(int i, bool v) => Int(i, v ? 1 : 0);
    public Stmt Text(int i, string? v) { if (v is null) return Null(i); Check(Native.sqlite3_bind_text(_s, i, v, -1, Native.Transient)); return this; }

    /// <summary>Steps once. Returns true when a row is available, false when finished.</summary>
    public bool Step()
    {
        int rc = Native.sqlite3_step(_s);
        if (rc == Native.ROW) return true;
        if (rc == Native.DONE) return false;
        throw new DataException(Native.Err(_c.Handle));
    }

    public long Long(int col) => Native.sqlite3_column_int64(_s, col);
    public int Int32(int col) => (int)Native.sqlite3_column_int64(_s, col);
    public bool IsNull(int col) => Native.sqlite3_column_type(_s, col) == 5;
    public long? LongOrNull(int col) => IsNull(col) ? null : Long(col);
    public string? Text(int col) => IsNull(col) ? null : Marshal.PtrToStringUTF8(Native.sqlite3_column_text(_s, col));

    public void Reset() { Native.sqlite3_reset(_s); Native.sqlite3_clear_bindings(_s); }

    private void Check(int rc) { if (rc != Native.OK) throw new DataException(Native.Err(_c.Handle)); }

    public void Dispose()
    {
        if (_s != IntPtr.Zero) { Native.sqlite3_finalize(_s); _s = IntPtr.Zero; }
    }
}
