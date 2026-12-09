namespace FocusFlow.Services;

/// <summary>Read-only view of settings needed by the pure logic. The SQLite-backed service implements it.</summary>
public interface ISettings
{
    string Get(string key, string def);
    int GetInt(string key, int def);
    bool GetBool(string key, bool def);
}

/// <summary>Setting keys, identical to the Java SettingsService so the existing database keeps working.</summary>
public static class SettingKeys
{
    public const string Theme = "theme", ReduceMotion = "reduceMotion", SidebarCollapsed = "sidebarCollapsed",
        ApproachingDays = "thr.approachingDays", UrgentHours = "thr.urgentHours", CriticalHours = "thr.criticalHours",
        WeekStart = "calendar.weekStart", DefaultDuration = "calendar.defaultDuration", CalMode = "calendar.mode",
        NotifyEnabled = "notify.enabled", NotifyDeadlines = "notify.deadlines", NotifyStart = "notify.start",
        NotifyOverdue = "notify.overdue", NotifyFocus = "notify.focus", NotifyDaily = "notify.daily",
        NotifyWeekly = "notify.weekly", NotifyLead = "notify.leadMinutes", CloseToTray = "window.closeToTray",
        StartMaximized = "window.startMaximized", LaunchOnStartup = "system.launchOnStartup", WindowBounds = "window.bounds",
        RolloverDismissed = "rollover.dismissedOn", FocusLastMinutes = "focus.lastMinutes", FocusActive = "focus.active",
        Accent = "appearance.accent", AppPalette = "appearance.palette", WidgetEnabled = "widget.enabled",
        WidgetPalette = "widget.palette", WidgetW = "widget.w", WidgetH = "widget.h", WidgetOpacity = "widget.opacity",
        WidgetOnTop = "widget.onTop", WidgetX = "widget.x", WidgetY = "widget.y";
}
