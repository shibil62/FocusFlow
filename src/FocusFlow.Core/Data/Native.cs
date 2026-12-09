using System.Reflection;
using System.Runtime.InteropServices;

namespace FocusFlow.Data;

/// <summary>
/// Thin P/Invoke layer over SQLite. No NuGet package is needed:
///  Windows -> "sqlite3.dll" next to the exe if present (lets you pin a newer build), otherwise the OS copy "winsqlite3.dll";
///  Linux/macOS (development and tests) -> the system libsqlite3.
/// Only long-standing SQLite features are used (WAL 3.7, online backup API 3.6.11), so the OS copy is sufficient.
/// </summary>
internal static class Native
{
    private const string Lib = "sqlite3";

    static Native()
    {
        NativeLibrary.SetDllImportResolver(typeof(Native).Assembly, Resolve);
    }

    private static IntPtr Resolve(string name, Assembly asm, DllImportSearchPath? path)
    {
        if (name != Lib) return IntPtr.Zero;
        string[] candidates;
        if (OperatingSystem.IsWindows())
            candidates = new[] { Path.Combine(AppContext.BaseDirectory, "sqlite3.dll"), "winsqlite3.dll" };
        else if (OperatingSystem.IsMacOS())
            candidates = new[] { "libsqlite3.dylib" };
        else
            candidates = new[] { "libsqlite3.so.0", "libsqlite3.so" };
        foreach (var c in candidates)
            if (NativeLibrary.TryLoad(c, out var h)) return h;
        return IntPtr.Zero;
    }

    public const int OK = 0, ROW = 100, DONE = 101;
    public const int OPEN_READWRITE = 0x2, OPEN_CREATE = 0x4, OPEN_FULLMUTEX = 0x10000;
    public static readonly IntPtr Transient = new(-1);

    [DllImport(Lib)] public static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db, int flags, IntPtr vfs);
    [DllImport(Lib)] public static extern int sqlite3_close_v2(IntPtr db);
    [DllImport(Lib)] public static extern int sqlite3_busy_timeout(IntPtr db, int ms);
    [DllImport(Lib)] public static extern IntPtr sqlite3_errmsg(IntPtr db);
    [DllImport(Lib)] public static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int n, out IntPtr stmt, IntPtr tail);
    [DllImport(Lib)] public static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Lib)] public static extern int sqlite3_reset(IntPtr stmt);
    [DllImport(Lib)] public static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Lib)] public static extern int sqlite3_clear_bindings(IntPtr stmt);
    [DllImport(Lib)] public static extern int sqlite3_bind_null(IntPtr stmt, int i);
    [DllImport(Lib)] public static extern int sqlite3_bind_int64(IntPtr stmt, int i, long v);
    [DllImport(Lib)] public static extern int sqlite3_bind_text(IntPtr stmt, int i, [MarshalAs(UnmanagedType.LPUTF8Str)] string v, int n, IntPtr destructor);
    [DllImport(Lib)] public static extern long sqlite3_column_int64(IntPtr stmt, int col);
    [DllImport(Lib)] public static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
    [DllImport(Lib)] public static extern int sqlite3_column_type(IntPtr stmt, int col);
    [DllImport(Lib)] public static extern long sqlite3_last_insert_rowid(IntPtr db);
    [DllImport(Lib)] public static extern int sqlite3_changes(IntPtr db);
    [DllImport(Lib)] public static extern int sqlite3_libversion_number();
    [DllImport(Lib)] public static extern IntPtr sqlite3_backup_init(IntPtr dest, [MarshalAs(UnmanagedType.LPUTF8Str)] string destName, IntPtr src, [MarshalAs(UnmanagedType.LPUTF8Str)] string srcName);
    [DllImport(Lib)] public static extern int sqlite3_backup_step(IntPtr b, int pages);
    [DllImport(Lib)] public static extern int sqlite3_backup_finish(IntPtr b);

    public static string Err(IntPtr db) => Marshal.PtrToStringUTF8(sqlite3_errmsg(db)) ?? "unknown SQLite error";
}
