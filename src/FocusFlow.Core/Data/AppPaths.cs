namespace FocusFlow.Data;

/// <summary>
/// Locations of user data (same layout as the Java original: %APPDATA%\FocusFlow).
/// DEVELOPMENT SAFETY: unless FOCUSFLOW_DATA_DIR is set, DEBUG builds use %APPDATA%\FocusFlow-Dev and
/// Database.Open refuses to touch the real folder, so a work-in-progress build can never modify your real database.
/// </summary>
public static class AppPaths
{
    public const string RealFolderName = "FocusFlow";
    public const string DevFolderName = "FocusFlow-Dev";
    private static string? _override;

    /// <summary>For tests and the --data-dir command-line switch.</summary>
    public static void UseDirectory(string dir) => _override = dir;

    public static string RealDataDir() => Path.Combine(AppDataBase(), RealFolderName);

    public static string DataDir()
    {
        string? env = Environment.GetEnvironmentVariable("FOCUSFLOW_DATA_DIR");
        string d = !string.IsNullOrWhiteSpace(_override) ? _override!
                 : !string.IsNullOrWhiteSpace(env) ? env!
#if DEBUG
                 : Path.Combine(AppDataBase(), DevFolderName);
#else
                 : RealDataDir();
#endif
        return Ensure(d);
    }

    /// <summary>True when dir is the real %APPDATA%\FocusFlow folder.</summary>
    public static bool IsRealDir(string dir) =>
        string.Equals(Path.GetFullPath(dir).TrimEnd('\\', '/'), Path.GetFullPath(RealDataDir()).TrimEnd('\\', '/'),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static string AppDataBase()
    {
        var a = Environment.GetEnvironmentVariable("APPDATA");
        if (!string.IsNullOrWhiteSpace(a)) return a!;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
    }

    public static string DbFile() => Path.Combine(DataDir(), "focusflow.db");
    public static string BackupDir() => Ensure(Path.Combine(DataDir(), "backups"));
    public static string AutoBackupDir() => Ensure(Path.Combine(BackupDir(), "auto"));
    public static string ExportDir() => Ensure(Path.Combine(DataDir(), "exports"));
    public static string LogFile() => Path.Combine(DataDir(), "error.log");
    public static string LockFile() => Path.Combine(DataDir(), "focusflow.lock");

    private static string Ensure(string p) { try { Directory.CreateDirectory(p); } catch { } return p; }
}
