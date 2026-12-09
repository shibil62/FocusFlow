using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.Animation;
using FocusFlow.App.Ui;
using FocusFlow.Calendar;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

/// <summary>Actions shared by every place a task appears (TaskActions.java).</summary>
internal static class TaskActions
{
    public static string Shorten(string s) => s.Length > 40 ? s[..38] + "…" : s;
    private static void UndoToast(string msg) => Ctx.Toast(msg, "Undo", () => Ctx.S.Tasks.UndoLast());

    public static void Open(TaskItem t) => Ctx.EditTask(Ctx.S.Tasks.Get(t.Id) ?? t);

    public static void Toggle(TaskItem t)
    {
        var cur = Ctx.S.Tasks.Get(t.Id);
        if (cur == null) return;
        if (cur.IsCompleted) { Ctx.S.Tasks.Reopen(cur); UndoToast("Reopened “" + Shorten(cur.Title) + "”"); }
        else { Ctx.S.Tasks.Complete(cur); UndoToast("Completed “" + Shorten(cur.Title) + "”"); }
    }

    public static void ConfirmDelete(TaskItem t) =>
        Ctx.OpenSheet(new ConfirmSheet("Delete this task?", "“" + Shorten(t.Title) + "” and its subtasks will be removed. You can undo right after.", "Delete", true,
            () => { Ctx.S.Tasks.Delete(t); UndoToast("Task deleted"); }), 420);

    public static void RescheduleTo(TaskItem t, DateTime target)
    {
        var c = t.Copy();
        if (t.Start == null) { c.AllDay = true; c.SetStart(target); c.End = null; }
        else if (t.AllDay)
        {
            long shift = Time.DaysBetween(t.ScheduledDate!.Value, target);
            c.SetStart(target);
            if (t.End != null) c.SetEnd(t.EndDT!.Value.AddDays(shift));
        }
        else
        {
            long dur = t.End!.Value - t.Start.Value;
            c.Start = Time.Ms(target.Date + t.StartDT!.Value.TimeOfDay);
            c.End = c.Start + dur;
        }
        Ctx.S.Tasks.SaveUndoable(c, "Rescheduled");
        UndoToast("Rescheduled to " + Time.RelativeDay(target));
    }

    public static void ExtendDeadline(TaskItem t, int days)
    {
        var b = t.DeadlineDT!.Value; var now = DateTime.Now;
        if (b < now) b = now;
        var c = t.Copy();
        if (t.IsDueDayOnly) c.SetDeadlineDay(b.Date.AddDays(days)); else c.SetDeadline(b.AddDays(days));
        Ctx.S.Tasks.SaveUndoable(c, "Deadline changed");
        UndoToast("Deadline moved to " + Time.DateShort(c.DeadlineDate!.Value));
    }

    public static void Menu(TaskItem t, UIElement anchor, Point at)
    {
        var task = Ctx.S.Tasks.Get(t.Id) ?? t; var today = Time.Today();
        var items = new List<PopMenu.Item>
        {
            new("Edit…", () => Open(task)),
            new(task.IsCompleted ? "Reopen" : "Mark complete", () => Toggle(task)),
        };
        if (!task.IsCompleted) items.Add(new("Start focus session", () => { Ctx.Win?.Navigate(3); Pages.FocusPage.PendingTask = task.Id; (Ctx.Win?.Content as Panel)?.UpdateLayout(); }));
        items.Add(new("", () => { }, false, true));
        items.Add(new("Reschedule: Today", () => RescheduleTo(task, today)));
        items.Add(new("Reschedule: Tomorrow", () => RescheduleTo(task, today.AddDays(1))));
        items.Add(new("Reschedule: Next week", () => RescheduleTo(task, today.AddDays(7))));
        if (task.Deadline != null && !task.IsCompleted)
        {
            items.Add(new("", () => { }, false, true));
            items.Add(new("Extend deadline: 1 day", () => ExtendDeadline(task, 1)));
            items.Add(new("Extend deadline: 3 days", () => ExtendDeadline(task, 3)));
            items.Add(new("Extend deadline: 1 week", () => ExtendDeadline(task, 7)));
        }
        items.Add(new("", () => { }, false, true));
        items.Add(new(task.Archived ? "Unarchive" : "Archive", () => { Ctx.S.Tasks.Archive(task, !task.Archived); UndoToast(task.Archived ? "Task restored" : "Task archived"); }));
        items.Add(new("Delete…", () => ConfirmDelete(task), true));
        PopMenu.Show(anchor, items, at);
    }
}

/// <summary>Confirm / cancel sheet (Sheet.confirm).</summary>
internal sealed class ConfirmSheet : Ff
{
    private readonly string _title, _body; private readonly Btn _cancel, _ok;
    public ConfirmSheet(string title, string body, string okLabel, bool danger, Action ok)
    {
        _title = title; _body = body; Height = 170;
        _cancel = new Btn("Cancel", BtnKind.Secondary, null, Ctx.CloseSheet);
        _ok = new Btn(okLabel, danger ? BtnKind.Danger : BtnKind.Primary, null, () => { Ctx.CloseSheet(); ok(); });
        AddVisualChild(_cancel); AddLogicalChild(_cancel); AddVisualChild(_ok); AddLogicalChild(_ok);
    }
    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int i) => i == 0 ? _cancel : _ok;
    protected override Size MeasureOverride(Size a) { _cancel.Measure(a); _ok.Measure(a); return new Size(a.Width, 170); }
    protected override Size ArrangeOverride(Size f)
    {
        _ok.Arrange(new Rect(f.Width - 24 - _ok.DesiredSize.Width, 120, _ok.DesiredSize.Width, 36));
        _cancel.Arrange(new Rect(f.Width - 24 - _ok.DesiredSize.Width - 8 - _cancel.DesiredSize.Width, 120, _cancel.DesiredSize.Width, 36));
        return f;
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Shadow(dc, r, 18, 12, 70, 6);
        G.Rr(dc, r, 18, Theme.Surface, Theme.Separator, 1);
        G.Str(dc, _title, 24, 22, 17, FontWeights.Bold, Theme.Text);
        var ft = G.Text(_body, 13, FontWeights.Normal, Theme.Text2, r.Width - 48); ft.MaxLineCount = 3; dc.DrawText(ft, new Point(24, 54));
    }
}

/// <summary>Icon + title + hint, centred (EmptyState).</summary>
internal sealed class EmptyState : Ff
{
    private readonly string _icon, _title, _hint; private readonly double _h;
    public EmptyState(string icon, string title, string hint, double h = 150) { _icon = icon; _title = title; _hint = hint; _h = h; IsHitTestVisible = false; }
    protected override Size MeasureOverride(Size a) => new(double.IsInfinity(a.Width) ? 300 : a.Width, _h);
    protected override void Paint(DrawingContext dc, Rect r)
    {
        double cx = r.Width / 2, cy = r.Height / 2 - 20;
        G.Rr(dc, new Rect(cx - 28, cy - 28, 56, 56), 28, Theme.SurfaceAlt);
        G.DrawIcon(dc, _icon, new Rect(cx - 14, cy - 14, 28, 28), Theme.Text3, 1.6);
        G.StrIn(dc, _title, new Rect(0, cy + 38, r.Width, 22), 15, FontWeights.SemiBold, Theme.Text, TextAlignment.Center);
        G.StrIn(dc, _hint, new Rect(0, cy + 60, r.Width, 20), 13, FontWeights.Normal, Theme.Text2, TextAlignment.Center);
    }
}

/// <summary>One task row, 68 px high, painted exactly like TaskRow.java.</summary>
internal sealed class TaskRowView : Ff
{
    public const double H = 68;
    private readonly TaskItem _t; private readonly Urgency _u; private readonly Category? _cat; private readonly SpringValue _check;
    private int _zone; private bool _busy;

    public TaskRowView(TaskItem t)
    {
        _t = t; _u = Ctx.S.Urgency.Evaluate(t); _cat = Ctx.S.Categories.ById(t.CategoryId);
        _check = Spring(t.IsCompleted ? 1 : 0, 0.3, 0.7); Cursor = Cursors.Hand; Height = H; Margin = new Thickness(0, 0, 0, 8);
    }
    private int ZoneAt(Point p) => Math.Sqrt((p.X - 30) * (p.X - 30) + (p.Y - H / 2) * (p.Y - H / 2)) <= 15 ? 1 : p.X >= ActualWidth - 40 ? 2 : 0;
    protected override void OnMouseMove(MouseEventArgs e) { int z = ZoneAt(e.GetPosition(this)); if (z != _zone) { _zone = z; InvalidateVisual(); } base.OnMouseMove(e); }
    protected override void OnMouseLeave(MouseEventArgs e) { _zone = 0; base.OnMouseLeave(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this); int z = ZoneAt(p);
        if (z == 1) Toggle(); else if (z == 2) TaskActions.Menu(_t, this, new Point(ActualWidth - 190, H - 14)); else TaskActions.Open(_t);
    }
    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) => TaskActions.Menu(_t, this, e.GetPosition(this));
    private void Toggle()
    {
        if (_busy) return; _busy = true;
        _check.To(_t.IsCompleted ? 0 : 1);
        if (Animator.ReduceMotion) TaskActions.Toggle(_t); else Scheduler.After(TimeSpan.FromMilliseconds(260), () => TaskActions.Toggle(_t));
    }

    private string When()
    {
        var t = _t;
        if (t.Start == null)
        {
            if (t.Deadline == null) return "Unscheduled";
            if (t.IsDayEvent) return Time.RelativeDay(t.DeadlineDate!.Value);
            if (t.IsDueDayOnly) return "Due " + Time.RelativeDay(t.DeadlineDate!.Value) + " · All day";
            return "Due " + Time.RelativeDay(t.DeadlineDate!.Value) + ", " + Time.TimeText(t.DeadlineDT!.Value);
        }
        var d = t.ScheduledDate!.Value; var last = t.LastDay()!.Value;
        if (t.AllDay) return (last > d ? Time.RelativeDay(d) + " – " + Time.RelativeDay(last) : Time.RelativeDay(d)) + " · All day";
        if (last > d) return Time.RelativeDay(d) + ", " + Time.TimeText(t.StartDT!.Value) + " – " + Time.RelativeDay(last) + ", " + Time.TimeText(t.EndDT!.Value);
        return Time.RelativeDay(d) + ", " + Time.Range(t.StartDT!.Value, t.EndDT!.Value);
    }

    protected override void Paint(DrawingContext dc, Rect rc)
    {
        double w = rc.Width, h = rc.Height; bool done = _t.IsCompleted, hover = IsHot;
        var box = new Rect(0.5, 0.5, w - 1, h - 1);
        G.Rr(dc, box, 16, hover ? Rgba.Mix(Theme.Surface, Theme.Text, 0.03) : Theme.Surface);
        var uc = done ? (Rgba?)null : Theme.UrgencyBlend(_u);
        if (uc != null)
        {
            G.Rr(dc, box, 16, uc.Value.WithAlpha((Theme.Dark ? 0.06 : 0.04) + _u.Score / 100.0 * (Theme.Dark ? 0.16 : 0.12)));
            dc.PushClip(new RectangleGeometry(box, 16, 16)); dc.DrawRectangle(G.B(uc.Value), null, new Rect(0, 0, 4, h)); dc.Pop();
        }
        G.Rr(dc, box, 16, null, Theme.Separator, 1);

        double cx = 30, cy = h / 2; double fill = Math.Max(0, Math.Min(1, _check.Value));
        var ring = _t.Priority == Priority.Critical ? Theme.Danger : _t.Priority == Priority.High ? Theme.Warning : Theme.Text3;
        dc.DrawEllipse(null, G.P(Rgba.Mix(ring, Theme.Success, fill), 2), new Point(cx, cy), 10, 10);
        if (fill > 0.01)
        {
            double r = 10 * Math.Min(1.0, fill);
            dc.DrawEllipse(G.B(Theme.Success.WithAlpha(Math.Min(1, fill))), null, new Point(cx, cy), r, r);
            G.DrawIcon(dc, "check", new Rect(cx - 8 * fill, cy - 8 * fill, 16 * fill, 16 * fill), Rgba.White, 2.2);
        }
        else if (_zone == 1) G.DrawIcon(dc, "check", new Rect(cx - 7, cy - 7, 14, 14), Theme.Text3.WithAlpha(0.7), 2);

        double rx = w - 16 - (hover ? 28 : 0), rightW = 0;
        if (done || _u.Level != UrgencyLevel.None)
        {
            var pc = done ? Theme.Success : Theme.UrgencyColor(_u.Level);
            string label = done ? "Done" : _u.Level.Label();
            double pw = G.Measure(label, 11, FontWeights.SemiBold) + 16;
            G.Pill(dc, rx - pw, 14, label, pc.WithAlpha(0.16), Theme.Dark ? pc : Rgba.Mix(pc, Rgba.Black, 0.25));
            string sub = done ? (_t.CompletedAt != null ? Time.RelativeDay(Time.Dt(_t.CompletedAt.Value).Date) : "") : _u.Countdown;
            double sw = G.Measure(sub, 11, FontWeights.Normal);
            G.Base(dc, sub, rx - sw, 50, 11, FontWeights.Normal, Theme.Text2);
            rightW = Math.Max(pw, sw) + 16;
        }
        if (hover) G.DrawIcon(dc, "more", new Rect(w - 36, h / 2 - 10, 20, 20), _zone == 2 ? Theme.Text : Theme.Text3, 2.6);

        double tx = 54, limit = w - 16 - rightW - (hover ? 28 : 0);
        var tc = done ? Theme.Text3 : Theme.Text;
        var tft = G.Text(_t.Title, 14, FontWeights.SemiBold, tc, Math.Max(20, limit - tx));
        dc.DrawText(tft, new Point(tx, 29 - tft.Baseline));
        if (done) dc.DrawLine(G.P(tc, 1.2), new Point(tx, 24), new Point(tx + Math.Min(tft.WidthIncludingTrailingWhitespace, limit - tx), 24));

        double x = tx, my = 50;
        string when = When();
        var wft = G.Text(when, 12, FontWeights.Normal, Theme.Text2, Math.Max(40, limit - x - 60));
        dc.DrawText(wft, new Point(x, my - wft.Baseline));
        x += wft.WidthIncludingTrailingWhitespace + 10;
        if (_cat != null && x + 60 < limit)
        {
            var cc = FocusFlow.Calendar.TaskVisualsModel.CategoryColor(_cat);
            x += G.Pill(dc, x, my - 13, _cat.Name, cc.WithAlpha(0.16), FocusFlow.Calendar.TaskVisualsModel.Ink(cc)) + 6;
        }
        if ((_t.Priority == Priority.High || _t.Priority == Priority.Critical) && x + 60 < limit)
        {
            var pc = _t.Priority == Priority.Critical ? Theme.Danger : Theme.Warning;
            x += G.Pill(dc, x, my - 13, _t.Priority.Label(), pc.WithAlpha(0.16), pc) + 6;
        }
        if (_t.Subtasks.Count > 0 && x + 90 < limit)
        {
            double pr = _t.Progress;
            G.Rr(dc, new Rect(x, my - 8, 44, 4), 4, Theme.SurfaceAlt);
            G.Rr(dc, new Rect(x, my - 8, Math.Max(4, 44 * pr), 4), 4, pr >= 1 ? Theme.Success : Theme.Accent);
            string st = _t.SubtasksDone + "/" + _t.Subtasks.Count;
            G.Base(dc, st, x + 52, my, 11, FontWeights.Normal, Theme.Text2);
            x += 52 + G.Measure(st, 11, FontWeights.Normal) + 10;
        }
        if (_t.Recurrence != Recurrence.None && x + 20 < limit) G.DrawIcon(dc, "repeat", new Rect(x, my - 12, 14, 14), Theme.Text3, 1.8);
    }
}

/// <summary>Vertical list of task rows or an empty state (TaskList).</summary>
internal sealed class TaskListView : StackPanel
{
    public TaskListView() { Orientation = Orientation.Vertical; }
    public void SetTasks(IEnumerable<TaskItem> tasks, EmptyState? empty = null)
    {
        Children.Clear();
        int n = 0;
        foreach (var t in tasks) { Children.Add(new TaskRowView(t)); n++; }
        if (n == 0 && empty != null) Children.Add(empty);
    }
}
