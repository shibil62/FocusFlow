using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using FocusFlow.App.Sys;
using FocusFlow.App.Ui;
using FocusFlow.Data;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

/// <summary>Numeric stepper with unit text, bound to a setting.</summary>
internal sealed class Stepper : Ff
{
    private int _v; private readonly int _min, _max, _step; private readonly Func<int, string> _fmt; private readonly Action<int> _set;
    public Stepper(int value, int min, int max, int step, Func<int, string> fmt, Action<int> set) { _v = value; _min = min; _max = max; _step = step; _fmt = fmt; _set = set; Width = 150; Height = 34; Cursor = Cursors.Hand; }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        double x = e.GetPosition(this).X; int nv = x < 36 ? _v - _step : x > ActualWidth - 36 ? _v + _step : _v; nv = Math.Max(_min, Math.Min(_max, nv));
        if (nv != _v) { _v = nv; _set(nv); InvalidateVisual(); }
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Rr(dc, r, 10, Theme.SurfaceAlt, Theme.Separator, 1);
        G.DrawIcon(dc, "left", new Rect(8, 8, 18, 18), _v <= _min ? Theme.Text3 : Theme.Text2, 2); G.DrawIcon(dc, "right", new Rect(r.Width - 26, 8, 18, 18), _v >= _max ? Theme.Text3 : Theme.Text2, 2);
        G.StrIn(dc, _fmt(_v), new Rect(32, 0, r.Width - 64, r.Height), 13, FontWeights.SemiBold, Theme.Text, TextAlignment.Center);
    }
}

/// <summary>Row of colour swatches (accent colour / category colour).</summary>
internal sealed class Swatches : Ff
{
    private readonly Rgba[] _cols; private int _sel; private readonly Action<int> _pick; private readonly double _d;
    public Swatches(Rgba[] cols, int sel, Action<int> pick, double d = 24) { _cols = cols; _sel = sel; _pick = pick; _d = d; Height = d + 6; Cursor = Cursors.Hand; }
    public int Selected { get => _sel; set { _sel = value; InvalidateVisual(); } }
    protected override Size MeasureOverride(Size a) => new(_cols.Length * (_d + 8), _d + 6);
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsEnabled) return; int i = (int)(e.GetPosition(this).X / (_d + 8)); if (i >= 0 && i < _cols.Length) { _sel = i; _pick(i); InvalidateVisual(); } }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        for (int i = 0; i < _cols.Length; i++)
        {
            double x = i * (_d + 8) + 3, y = 3; dc.DrawEllipse(G.B(_cols[i]), null, new Point(x + _d / 2, y + _d / 2), _d / 2, _d / 2);
            if (i == _sel) { dc.DrawEllipse(null, G.P(Theme.Text, 2), new Point(x + _d / 2, y + _d / 2), _d / 2 + 3, _d / 2 + 3); G.DrawIcon(dc, "check", new Rect(x + _d * 0.22, y + _d * 0.22, _d * 0.56, _d * 0.56), Rgba.White, 2.4); }
        }
    }
}

internal sealed class SettingsPage : Page
{
    private readonly SettingsService _s = Ctx.S.Settings; private readonly StackPanel _cats = new();
    private Field? _newName; private int _newColor;
    private Segmented _themeSeg = null!; private Swatches _accentSw = null!; private Lbl? _themeSub, _accentSub;

    public SettingsPage()
    {
        var page = new StackPanel { Margin = new Thickness(28, 26, 28, 30) }; page.Children.Add(Lbl.Title("Settings"));
        var accents = Theme.AccentNames.Select(n => Theme.AccentColor(n, Theme.Dark)).ToArray();
        var pals = new List<string> { "Classic" }; pals.AddRange(WidgetPalettes.Names().Where(n => n != WidgetPalettes.MatchApp));
        var palDrop = new Dropdown(pals, Math.Max(0, pals.IndexOf(string.IsNullOrEmpty(_s.Get(SettingKeys.AppPalette, "")) ? "Classic" : _s.Get(SettingKeys.AppPalette, ""))), i => { _s.Set(SettingKeys.AppPalette, i == 0 ? "" : pals[i]); Ctx.Win?.Veil(); Ctx.ApplyAppearance(); SyncLock(); });
        var accent = new Swatches(accents, Math.Max(0, Array.IndexOf(Theme.AccentNames, _s.Get(SettingKeys.Accent, "Blue"))), i => { _s.Set(SettingKeys.Accent, Theme.AccentNames[i]); Ctx.ApplyAppearance(); });
        var theme = _themeSeg = new Segmented(new[] { "Light", "Dark" }, Theme.Dark ? 1 : 0, i => Ctx.SetDark(i == 1)); _accentSw = accent;
        page.Children.Add(Pad(Group("Appearance",
            RowSub("Theme", "Light or dark. Switches smoothly.", theme, out _themeSub), Row("Colour theme", "Matches the desktop widget colours. \"Classic\" is the plain light or dark look.", palDrop),
            RowSub("Accent colour", "For the Classic theme. Other themes bring their own.", accent, out _accentSub), Row("Reduce motion", "Replaces slides and springs with quick fades.", Tog(SettingKeys.ReduceMotion, false, v => FocusFlow.Animation.Animator.ReduceMotion = v))), 0, 16, 0, 0));
        var wp = new Dropdown(WidgetPalettes.Names(), Math.Max(0, WidgetPalettes.Names().IndexOf(_s.Get(SettingKeys.WidgetPalette, WidgetPalettes.MatchApp))), i => _s.Set(SettingKeys.WidgetPalette, WidgetPalettes.Names()[i]));
        var posBtns = new StackPanel { Orientation = Orientation.Horizontal };
        posBtns.Children.Add(new Btn("Reset position", BtnKind.Secondary, null, () => { _s.RemoveQuiet(SettingKeys.WidgetX); _s.RemoveQuiet(SettingKeys.WidgetY); Ctx.Widget?.ResetPosition(); Ctx.Toast("Widget position reset"); }) { Margin = new Thickness(0, 0, 8, 0) });
        posBtns.Children.Add(new Btn("Reset size", BtnKind.Secondary, null, () => { _s.RemoveQuiet(SettingKeys.WidgetW); _s.RemoveQuiet(SettingKeys.WidgetH); Ctx.Widget?.ResetSize(); Ctx.Toast("Widget size reset"); }));
        page.Children.Add(Pad(Group("Desktop widget",
            Row("Show the widget", "Also in the tray icon menu", Tog(SettingKeys.WidgetEnabled, true, v => Ctx.Widget?.SetVisible(v))), Row("Widget colour", "Pick a look, or follow the app", wp),
            Row("Solidity", "Lower is more see-through", Num(SettingKeys.WidgetOpacity, 92, 35, 100, 5, v => v + "%")), Row("Position and size", "Drag the widget to move it, drag its edges to resize it", posBtns)), 0, 16, 0, 0));
        page.Children.Add(Pad(Group("Deadline levels",
            Row("Approaching begins", "Days before a deadline", Num(SettingKeys.ApproachingDays, 7, 2, 60, 1, v => v + " days")), Row("Urgent begins", "Hours before a deadline", Num(SettingKeys.UrgentHours, 72, 2, 400, 1, v => v + " h")),
            Row("Critical begins", "Hours before a deadline", Num(SettingKeys.CriticalHours, 24, 1, 200, 1, v => v + " h"))), 0, 16, 0, 0));
        var ws = new Segmented(new[] { "Monday", "Sunday", "Saturday" }, new[] { "MONDAY", "SUNDAY", "SATURDAY" }.ToList().IndexOf(_s.Get(SettingKeys.WeekStart, "MONDAY")) is var wi && wi >= 0 ? wi : 0, i => _s.Set(SettingKeys.WeekStart, new[] { "MONDAY", "SUNDAY", "SATURDAY" }[i]));
        page.Children.Add(Pad(Group("Calendar", Row("Week starts on", "", ws), Row("Default task length", "Used when you click an empty slot", Num(SettingKeys.DefaultDuration, 60, 15, 480, 15, v => v + " min"))), 0, 16, 0, 0));
        page.Children.Add(Pad(Group("Notifications",
            Row("Notifications", "Master switch for reminders", Tog(SettingKeys.NotifyEnabled, true)), Row("Approaching deadlines", "When a task becomes critical", Tog(SettingKeys.NotifyDeadlines, true)),
            Row("Scheduled start", "Shortly before a scheduled task begins", Tog(SettingKeys.NotifyStart, true)), Row("Reminder lead time", "Minutes before the start", Num(SettingKeys.NotifyLead, 10, 1, 120, 5, v => v + " min")),
            Row("Overdue tasks", "A daily summary and tasks that just became overdue", Tog(SettingKeys.NotifyOverdue, true)), Row("Focus timer", "When a Power Mode session ends", Tog(SettingKeys.NotifyFocus, true)),
            Row("Daily summary", "Around 8 PM", Tog(SettingKeys.NotifyDaily, false)), Row("Weekly summary", "Sunday evening", Tog(SettingKeys.NotifyWeekly, false))), 0, 16, 0, 0));
        var dataBtns = new WrapPanel();
        void AddB(string l, string? icon, Action a) => dataBtns.Children.Add(new Btn(l, BtnKind.Secondary, icon, a) { Margin = new Thickness(0, 0, 8, 6) });
        AddB("Back up now", null, () => { try { var f = Ctx.S.Backup.BackupNow(); Ctx.Toast("Backup saved: " + System.IO.Path.GetFileName(f)); } catch (Exception e) { Ctx.Toast("Backup failed: " + e.Message); } });
        AddB("Restore…", null, Restore);
        AddB("Export CSV", null, () => Export("csv"));
        AddB("Export JSON", null, () => Export("json"));
        AddB("Open folder", null, () => { try { Process.Start("explorer.exe", AppPaths.DataDir()); } catch { } });
        page.Children.Add(Pad(Group("Your data", new RichText("Everything is stored on this computer in <b>{DATA}</b>. A backup is made automatically once a day (the last 7 are kept)."), dataBtns), 0, 16, 0, 0));
        page.Children.Add(Pad(Group("System",
            Row("Launch at Windows startup", StartupRegistry.Supported ? "Puts the widget on your desktop when you sign in (the window stays closed)" : "Only available on Windows", Startup()),
            Row("Keep running in the tray", "Closing the window hides it so reminders keep working", Tog(SettingKeys.CloseToTray, true)), Row("Start maximized", "", Tog(SettingKeys.StartMaximized, false))), 0, 16, 0, 0));
        page.Children.Add(Pad(new Section("Categories", _cats), 0, 16, 0, 0));
        Children.Add(Scroll(page));
        RebuildCategories();
        SyncLock();
    }

    /// <summary>Colour themes fix their own light or dark look and accent: grey those controls out instead of letting them do nothing.</summary>
    private void SyncLock()
    {
        bool locked = Ctx.ThemeLocked; string name = Theme.PaletteName;
        _themeSeg.SetSilently(Theme.Dark ? 1 : 0);
        _themeSeg.IsEnabled = !locked; _themeSeg.Opacity = locked ? 0.4 : 1; _themeSeg.Cursor = locked ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand;
        _accentSw.IsEnabled = !locked; _accentSw.Opacity = locked ? 0.4 : 1; _accentSw.Cursor = locked ? System.Windows.Input.Cursors.Arrow : System.Windows.Input.Cursors.Hand;
        if (_themeSub != null) _themeSub.Text = locked ? "Set by the " + name + " theme. Choose Classic to switch light or dark." : "Light or dark. Switches smoothly.";
        if (_accentSub != null) _accentSub.Text = locked ? "The " + name + " theme brings its own colours. Choose Classic to pick an accent." : "For the Classic theme. Other themes bring their own.";
    }
    protected override void Subscribe() { Watch(Ctx.S.Categories); }
    public override void Refresh() => RebuildCategories();

    private static FrameworkElement RowSub(string title, string sub, FrameworkElement control, out Lbl? subLbl)
    {
        var d = new DockPanel { Margin = new Thickness(0, 6, 0, 6), MinHeight = 38 }; control.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(control, Dock.Right); d.Children.Add(control);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; t.Children.Add(new Lbl(title, 14, FontWeights.SemiBold));
        subLbl = new Lbl(sub, 12, FontWeights.Normal, Role.Text3); t.Children.Add(subLbl); d.Children.Add(t); return d;
    }
    private static FrameworkElement Row(string title, string sub, FrameworkElement control)
    {
        var d = new DockPanel { Margin = new Thickness(0, 6, 0, 6), MinHeight = 38 }; control.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(control, Dock.Right); d.Children.Add(control);
        var t = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; t.Children.Add(new Lbl(title, 14, FontWeights.SemiBold)); if (sub.Length > 0) t.Children.Add(new Lbl(sub, 12, FontWeights.Normal, Role.Text3));
        d.Children.Add(t); return d;
    }
    private static Section Group(string title, params FrameworkElement[] rows) { var s = new StackPanel(); foreach (var r in rows) s.Children.Add(r); return new Section(title, s, false, 6); }
    private Toggle Tog(string key, bool def, Action<bool>? extra = null) => new(_s.GetBool(key, def), v => { _s.Set(key, v); extra?.Invoke(v); });
    private Stepper Num(string key, int def, int min, int max, int step, Func<int, string> fmt) => new(_s.GetInt(key, def), min, max, step, fmt, v => _s.Set(key, v));
    private FrameworkElement Startup()
    {
        var t = new Toggle(StartupRegistry.IsEnabled(), null); t.Changed = v => { bool ok = StartupRegistry.Set(v); if (!ok) { t.On = !v; Ctx.Toast("Could not change the startup setting"); } else _s.Set(SettingKeys.LaunchOnStartup, v); };
        return t;
    }
    private void Restore()
    {
        var d = new OpenFileDialog { Title = "Restore a FocusFlow backup", Filter = "FocusFlow backup (*.db)|*.db|All files (*.*)|*.*", InitialDirectory = AppPaths.BackupDir() };
        if (d.ShowDialog() != true) return; var file = d.FileName;
        Ctx.OpenSheet(new ConfirmSheet("Restore this backup?", "Your current data is saved to a backup first, then replaced by this file.", "Restore", false, () =>
        { try { var safety = Ctx.S.Backup.Restore(file); Ctx.ApplyAppearance(); Ctx.Toast("Backup restored. Previous data saved as " + System.IO.Path.GetFileName(safety)); } catch (Exception e) { Ctx.Toast("Restore failed: " + e.Message); } }), 440);
    }
    private void Export(string kind)
    {
        var d = new SaveFileDialog { Title = "Export tasks", FileName = "focusflow-tasks." + kind, Filter = kind.ToUpperInvariant() + " (*." + kind + ")|*." + kind, InitialDirectory = AppPaths.ExportDir() };
        if (d.ShowDialog() != true) return;
        try { var f = kind == "csv" ? Ctx.S.Backup.ExportCsv(d.FileName) : Ctx.S.Backup.ExportJson(d.FileName); Ctx.Toast("Exported " + System.IO.Path.GetFileName(f)); } catch (Exception e) { Ctx.Toast("Export failed: " + e.Message); }
    }

    private void RebuildCategories()
    {
        _cats.Children.Clear();
        foreach (var c in Ctx.S.Categories.All()) _cats.Children.Add(new CatRow(c));
        var cols = TaskItem.Palette.Select(Rgba.Parse).ToArray(); _newName = new Field("New category name", 36);
        var sw = new Swatches(cols, _newColor, i => _newColor = i, 20) { VerticalAlignment = VerticalAlignment.Center };
        void Add()
        {
            var n = _newName.Text.Trim(); if (n.Length == 0) return;
            try { Ctx.S.Categories.Add(n, TaskItem.Palette[_newColor]); Ctx.Toast("Category added"); } catch { Ctx.Toast("A category with that name already exists."); }
        }
        _newName.Box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Add(); };
        var add = new Btn("Add", BtnKind.Primary, "plus", Add) { Margin = new Thickness(10, 0, 0, 0) };
        var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(add, Dock.Right); row.Children.Add(add); DockPanel.SetDock(sw, Dock.Left); sw.Margin = new Thickness(0, 0, 10, 0); row.Children.Add(sw); row.Children.Add(_newName);
        _cats.Children.Add(row);
    }

    private sealed class CatRow : Grid
    {
        public CatRow(Category c)
        {
            Margin = new Thickness(0, 0, 0, 6); Height = 40;
            var cols = TaskItem.Palette.Select(Rgba.Parse).ToArray(); int sel = Array.FindIndex(TaskItem.Palette, p => string.Equals(p, c.Color, StringComparison.OrdinalIgnoreCase));
            var dot = new Dot(TaskVisualsModel_Color(c)); dot.Cursor = Cursors.Hand;
            dot.MouseLeftButtonUp += (_, _) =>
            {
                var pop = new Popup { StaysOpen = false, AllowsTransparency = true, PlacementTarget = dot, Placement = PlacementMode.Bottom, VerticalOffset = 4 };
                pop.Child = new Border { Padding = new Thickness(12), Child = new PickBox(cols, i => { pop.IsOpen = false; c.Color = TaskItem.Palette[i]; Ctx.S.Categories.Update(c); Ctx.S.Tasks.Reload(); }) };
                pop.IsOpen = true;
            };
            var name = new Field("", 34) { Text = c.Name };
            name.Box.LostFocus += (_, _) => { var n = name.Text.Trim(); if (n.Length > 0 && n != c.Name) { try { c.Name = n; Ctx.S.Categories.Update(c); } catch { Ctx.Toast("A category with that name already exists."); name.Text = c.Name; } } };
            var del = new Btn("", BtnKind.Ghost, "trash", () => Ctx.OpenSheet(new ConfirmSheet("Delete “" + c.Name + "”?", "Tasks in this category are kept and become uncategorised.", "Delete", true, () => Ctx.S.Categories.Delete(c.Id)), 420)) { Width = 36, Height = 34 };
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); ColumnDefinitions.Add(new ColumnDefinition()); ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            dot.Margin = new Thickness(0, 0, 10, 0); SetColumn(name, 1); SetColumn(del, 2); Children.Add(dot); Children.Add(name); Children.Add(del);
        }
        private static Rgba TaskVisualsModel_Color(Category c) => FocusFlow.Calendar.TaskVisualsModel.CategoryColor(c);
        private sealed class Dot : Ff { private readonly Rgba _c; public Dot(Rgba c) { _c = c; Width = 28; Height = 28; } protected override void Paint(DrawingContext dc, Rect r) => dc.DrawEllipse(G.B(_c), null, new Point(14, 14), 11, 11); }
        private sealed class PickBox : Ff
        {
            private readonly Rgba[] _c; private readonly Action<int> _p; public PickBox(Rgba[] c, Action<int> p) { _c = c; _p = p; Width = 6 * 34 + 20; Height = 2 * 34 + 20; Cursor = Cursors.Hand; }
            protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { var p = e.GetPosition(this); int i = (int)((p.Y - 10) / 34) * 6 + (int)((p.X - 10) / 34); if (i >= 0 && i < _c.Length) _p(i); }
            protected override void Paint(DrawingContext dc, Rect r) { G.Shadow(dc, r, 12, 10, 70, 5); G.Rr(dc, r, 12, Theme.Surface, Theme.Separator, 1); for (int i = 0; i < _c.Length; i++) dc.DrawEllipse(G.B(_c[i]), null, new Point(10 + (i % 6) * 34 + 17, 10 + (i / 6) * 34 + 17), 12, 12); }
        }
    }
}
