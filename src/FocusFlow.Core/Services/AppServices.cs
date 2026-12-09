using FocusFlow.Data;

namespace FocusFlow.Services;

/// <summary>Composition root: builds every service once (replaces the Java static AppContext).</summary>
public sealed class AppServices
{
    public SettingsService Settings = null!;
    public CategoryService Categories = null!;
    public TaskService Tasks = null!;
    public UrgencyService Urgency = null!;
    public FocusService Focus = null!;
    public AnalyticsService Analytics = null!;
    public BackupService Backup = null!;
    public NotificationService Notifications = null!;

    public static AppServices Create(string dbFile, INotificationSink sink)
    {
        Database.Open(dbFile);
        var s = new AppServices();
        s.Settings = new SettingsService(new SettingsRepository());
        s.Categories = new CategoryService(new CategoryRepository());
        s.Tasks = new TaskService(new TaskRepository());
        s.Urgency = new UrgencyService(s.Settings);
        s.Focus = new FocusService(new FocusRepository(), s.Settings, s.Tasks);
        s.Analytics = new AnalyticsService(s.Tasks, s.Categories, s.Focus, s.Urgency);
        s.Backup = new BackupService(s.Tasks, s.Categories, s.Focus);
        s.Notifications = new NotificationService(new NotificationRepository(), s.Tasks, s.Settings, s.Urgency, s.Analytics, sink);
        s.Categories.OnDeleted = s.Tasks.Reload;
        s.Backup.ReloadAll = s.ReloadAll;
        s.Focus.OnFinished = s.Notifications.FocusFinished;
        return s;
    }

    /// <summary>Re-reads everything from the database (after a restore).</summary>
    public void ReloadAll() { Settings.Reload(); Categories.Reload(); Tasks.Reload(); Focus.Reload(); }
}
