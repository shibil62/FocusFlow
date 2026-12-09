using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FocusFlow.App.Ui;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Tasks;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

/// <summary>Create / edit task sheet. All rules (trimming, validation, date linking) come from the verified TaskFormLogic.</summary>
internal sealed class TaskDialog : Card
{
    private readonly TaskItem? _orig; private readonly TaskForm _f = new();
    private readonly Field _title = new("Task title", 40), _desc = new("Description (optional)", 64, true), _notes = new("Notes (optional)", 72, true), _est = new("Minutes", 36);
    private readonly Segmented _mode = new(new[] { "Task", "Just a date" }, 0), _prio = new(new[] { "Low", "Normal", "High", "Critical" }, 1), _status = new(new[] { "Not started", "In progress", "Completed" }, 0);
    private readonly Dropdown _cat, _rec = new(new[] { "Does not repeat", "Every day", "Every week", "Every month" }, 0);
    private readonly Toggle _sched = new(false), _allDay = new(false), _hasDl = new(false), _dlDay = new(false);
    private readonly DateField _evDate, _sDate, _eDate, _uDate, _dDate; private readonly TimeField _sTime, _eTime, _dTime;
    private readonly StackPanel _taskBlock = new(), _dateBlock = new(), _timedRow = new(), _allDayRow = new(), _dlRow = new(), _subs = new();
    private readonly Lbl _err = new("", 12, FontWeights.Normal, Role.Danger), _hint = new("", 12, FontWeights.Normal, Role.Text3);
    private readonly List<(Field F, Toggle? T, long? DoneAt)> _subRows = new();
    private DateTime _prevStart; private bool _endByHand;

    public TaskDialog(TaskItem? t, DateTime? start = null, DateTime? end = null)
    {
        _orig = t; Padding = new Thickness(0);
        var cats = Ctx.S.Categories.All(); _cat = new Dropdown(new[] { "No category" }.Concat(cats.Select(c => c.Name)), 0);
        int dur = Ctx.S.Settings.GetInt(SettingKeys.DefaultDuration, 60);
        var today = Time.Today(); var s0 = start ?? today.AddHours(9); var e0 = end ?? s0.AddMinutes(dur);
        _evDate = new DateField(today); _sDate = new DateField(s0); _eDate = new DateField(e0); _uDate = new DateField(s0); _dDate = new DateField(today);
        _sTime = new TimeField(s0.TimeOfDay); _eTime = new TimeField(e0.TimeOfDay); _dTime = new TimeField(TimeSpan.FromHours(17));
        _est.Width = 110; _est.HorizontalAlignment = HorizontalAlignment.Left;
        if (t != null) Load(t, cats); else if (start != null) { _sched.On = true; }
        _prevStart = _sDate.Value + _sTime.Value;

        var body = new StackPanel { Margin = new Thickness(26, 24, 26, 8) };
        body.Children.Add(new Lbl(t == null ? "New task" : "Edit task", 20, FontWeights.Bold));
        body.Children.Add(Page.Pad(_title, 0, 16, 0, 0));
        body.Children.Add(Page.Pad(_desc, 0, 10, 0, 0));
        body.Children.Add(Label("Type")); body.Children.Add(_mode);
        // just-a-date block
        _dateBlock.Children.Add(Label("Date")); _dateBlock.Children.Add(Left(_evDate));
        // task block
        _taskBlock.Children.Add(Row("Schedule", _sched));
        var timed = new StackPanel(); timed.Children.Add(Label("Start")); timed.Children.Add(H(_sDate, _sTime)); timed.Children.Add(Label("End")); timed.Children.Add(H(_eDate, _eTime));
        _timedRow.Children.Add(timed);
        _allDayRow.Children.Add(Label("Until")); _allDayRow.Children.Add(Left(_uDate));
        var sched = new StackPanel(); sched.Children.Add(Row("All day", _allDay)); sched.Children.Add(_timedRow); sched.Children.Add(_allDayRow); _schedBlock = sched; _taskBlock.Children.Add(sched);
        _taskBlock.Children.Add(Page.Pad(Row("Deadline", _hasDl), 0, 8, 0, 0));
        var dl = new StackPanel(); dl.Children.Add(Row("Date only (due all day)", _dlDay)); dl.Children.Add(Label("Due")); _dlTimes = H(_dDate, _dTime); dl.Children.Add(_dlTimes); _dlRow.Children.Add(dl); _taskBlock.Children.Add(_dlRow);
        body.Children.Add(_dateBlock); body.Children.Add(_taskBlock);
        body.Children.Add(Label("Priority")); body.Children.Add(_prio);
        body.Children.Add(Label("Status")); body.Children.Add(_status);
        var cr = new StackPanel { Orientation = Orientation.Horizontal }; cr.Children.Add(Stack("Category", _cat)); var rs = Stack("Repeat", _rec); rs.Margin = new Thickness(16, 0, 0, 0); cr.Children.Add(rs); var es = Stack("Estimate (min)", _est); es.Margin = new Thickness(16, 0, 0, 0); cr.Children.Add(es); body.Children.Add(cr);
        body.Children.Add(Label("Subtasks")); body.Children.Add(_subs); body.Children.Add(Page.Pad(new Btn("Add subtask", BtnKind.Ghost, "plus", () => AddSub("", false, null)), 0, 6, 0, 0));
        body.Children.Add(Label("Notes")); body.Children.Add(_notes);
        body.Children.Add(Page.Pad(_hint, 0, 12, 0, 0));

        var foot = new DockPanel { Margin = new Thickness(26, 10, 26, 22) };
        var right = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(right, Dock.Right);
        right.Children.Add(new Btn("Cancel", BtnKind.Secondary, null, Ctx.CloseSheet) { Margin = new Thickness(0, 0, 8, 0) }); right.Children.Add(new Btn(t == null ? "Add task" : "Save", BtnKind.Primary, null, Save));
        foot.Children.Add(right);
        if (t != null) { var del = new Btn("Delete", BtnKind.Ghost, "trash", () => { Ctx.CloseSheet(); TaskActions.ConfirmDelete(t); }); DockPanel.SetDock(del, Dock.Left); foot.Children.Add(del); }
        foot.Children.Add(_err);

        var outer = new DockPanel(); DockPanel.SetDock(foot, Dock.Bottom); outer.Children.Add(foot); outer.Children.Add(Page.Scroll(body));
        Child = outer;

        _mode.Changed = _ => Mode(); _sched.Changed = _ => Mode(); _allDay.Changed = _ => Mode(); _hasDl.Changed = _ => Mode(); _dlDay.Changed = _ => Mode();
        _sDate.Changed = _ => StartChanged(); _sTime.Changed = _ => StartChanged();
        _eDate.Changed = _ => _endByHand = true; _eTime.Changed = _ => { if (!_endByHand) _eDate.Set(TaskFormLogic.EndDateAfterEndTime(_sDate.Value, _sTime.Value, _eTime.Value)); UpdateHint(); };
        _title.Box.TextChanged += (_, _) => UpdateHint();
        Mode(); UpdateHint();
        Loaded += (_, _) => _title.Box.Focus();
    }
    private StackPanel _schedBlock = null!; private FrameworkElement _dlTimes = null!;

    private static FrameworkElement Label(string s) => Page.Pad(new Lbl(s, 12, FontWeights.SemiBold, Role.Text2), 0, 14, 0, 6);
    private static StackPanel Stack(string l, FrameworkElement e) { var s = new StackPanel(); s.Children.Add(Label(l)); s.Children.Add(e); return s; }
    private static FrameworkElement Left(FrameworkElement e) { e.HorizontalAlignment = HorizontalAlignment.Left; return e; }
    private static StackPanel H(FrameworkElement a, FrameworkElement b) { var s = new StackPanel { Orientation = Orientation.Horizontal }; b.Margin = new Thickness(8, 0, 0, 0); s.Children.Add(a); s.Children.Add(b); return s; }
    private static FrameworkElement Row(string text, Toggle t) { var d = new DockPanel { Margin = new Thickness(0, 10, 0, 0), Height = 28 }; DockPanel.SetDock(t, Dock.Right); d.Children.Add(t); d.Children.Add(new Lbl(text, 13, FontWeights.Normal) { VerticalAlignment = VerticalAlignment.Center }); return d; }

    private void Mode()
    {
        bool date = _mode.Selected == 1;
        _dateBlock.Visibility = date ? Visibility.Visible : Visibility.Collapsed; _taskBlock.Visibility = date ? Visibility.Collapsed : Visibility.Visible;
        _schedBlock.Visibility = _sched.On ? Visibility.Visible : Visibility.Collapsed;
        _timedRow.Visibility = _allDay.On ? Visibility.Collapsed : Visibility.Visible; _allDayRow.Visibility = _allDay.On ? Visibility.Visible : Visibility.Collapsed;
        _dlRow.Visibility = _hasDl.On ? Visibility.Visible : Visibility.Collapsed; _dlTimes.Visibility = _dlDay.On ? Visibility.Collapsed : Visibility.Visible;
        UpdateHint();
    }
    private void StartChanged()
    {
        var (ed, et) = TaskFormLogic.StartChanged(_prevStart, _sDate.Value, _sTime.Value, _eDate.Value, _eTime.Value);
        _eDate.Set(ed); _eTime.Set(et); _prevStart = _sDate.Value + _sTime.Value; UpdateHint();
    }

    private void Load(TaskItem t, List<Category> cats)
    {
        _title.Text = t.Title; _desc.Text = t.Description; _notes.Text = t.Notes;
        _prio.SetSilently((int)t.Priority); _status.SetSilently((int)t.Status); _rec.Selected = (int)t.Recurrence;
        int ci = t.CategoryId == null ? 0 : cats.FindIndex(c => c.Id == t.CategoryId) + 1; _cat.Selected = Math.Max(0, ci);
        if (t.EstimatedMinutes > 0) _est.Text = t.EstimatedMinutes.ToString();
        if (t.IsDayEvent) { _mode.SetSilently(1); _evDate.Set(t.DeadlineDate!.Value); }
        else
        {
            if (t.Start != null)
            {
                _sched.On = true; var s = t.StartDT!.Value; _sDate.Set(s); _sTime.Set(s.TimeOfDay);
                if (t.AllDay) { _allDay.On = true; _uDate.Set(t.End != null ? t.EndDT!.Value.Date : s.Date); }
                else if (t.End != null) { var e = t.EndDT!.Value; _eDate.Set(e); _eTime.Set(e.TimeOfDay); _endByHand = e.Date != s.Date; }
            }
            if (t.Deadline != null) { _hasDl.On = true; _dlDay.On = t.DeadlineAllDay; _dDate.Set(t.DeadlineDate!.Value); _dTime.Set(t.DeadlineDT!.Value.TimeOfDay); }
        }
        foreach (var s in t.Subtasks) AddSub(s.Title, s.Done, s.DoneAt);
    }

    private void AddSub(string text, bool done, long? doneAt)
    {
        var f = new Field("Subtask", 34); f.Text = text; var tg = new Toggle(done) { Width = 38, Height = 22, Margin = new Thickness(0, 6, 8, 0) };
        var del = new Btn("", BtnKind.Ghost, "x", null) { Width = 34, Height = 34 };
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(tg, Dock.Left); DockPanel.SetDock(del, Dock.Right); row.Children.Add(tg); row.Children.Add(del); row.Children.Add(f);
        var entry = (f, (Toggle?)tg, doneAt); _subRows.Add(entry);
        del.Click = () => { _subs.Children.Remove(row); _subRows.Remove(entry); };
        _subs.Children.Add(row);
    }

    private TaskItem BuildTask()
    {
        var cats = Ctx.S.Categories.All(); var f = _f;
        f.Original = _orig; f.Title = _title.Text; f.Description = _desc.Text; f.Notes = _notes.Text;
        f.CategoryId = _cat.Selected <= 0 ? null : cats[_cat.Selected - 1].Id; f.Priority = _prio.Selected; f.Status = (Status)_status.Selected; f.Recurrence = (Recurrence)_rec.Selected;
        f.JustADate = _mode.Selected == 1; f.EventDate = _evDate.Value; f.Schedule = _sched.On; f.AllDay = _allDay.On;
        f.StartDate = _sDate.Value; f.StartTime = _sTime.Value; f.EndDate = _eDate.Value; f.EndTime = _eTime.Value; f.UntilDate = _uDate.Value;
        f.HasDeadline = _hasDl.On; f.DeadlineIsDay = _dlDay.On; f.DeadlineDate = _dDate.Value; f.DeadlineTime = _dTime.Value;
        f.EstimateMinutes = int.TryParse(_est.Text.Trim(), out var m) && m > 0 ? m : 0;
        f.Subtasks = _subRows.Select(r => new TaskForm.SubRow { Text = r.F.Text, Done = r.T!.On, DoneAt = r.DoneAt }).ToList();
        return TaskFormLogic.Build(f, Time.Now());
    }

    private void UpdateHint() { try { _hint.Text = TaskFormLogic.Hint(BuildTask(), Ctx.S.Urgency); } catch { } }

    private void Save()
    {
        var t = BuildTask();
        var err = TaskFormLogic.Validate(t, _orig == null || Ctx.S.Tasks.Get(_orig.Id) != null);
        if (err != null) { _err.Text = err; if (err.StartsWith("Give")) _title.Box.Focus(); return; }
        try
        {
            if (_orig == null) { Ctx.S.Tasks.Save(t); Ctx.CloseSheet(); Ctx.Toast("Task added"); }
            else { Ctx.S.Tasks.SaveUndoable(t, "Edited"); Ctx.CloseSheet(); Ctx.Toast("Task saved", "Undo", () => Ctx.S.Tasks.UndoLast()); }
        }
        catch (Exception ex) { _err.Text = "Could not save: " + ex.Message; }
    }
}
