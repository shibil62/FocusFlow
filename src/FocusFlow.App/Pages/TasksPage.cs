using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.App.Ui;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Tasks;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

/// <summary>Custom drop-down (replaces the stock combo box): rounded field + popup list.</summary>
internal sealed class Dropdown : Ff
{
    private List<string> _items; private int _sel; public Action<int>? Changed;
    public Dropdown(IEnumerable<string> items, int selected = 0, Action<int>? changed = null) { _items = items.ToList(); _sel = selected; Changed = changed; Height = 36; MinWidth = 130; Cursor = Cursors.Hand; }
    public int Selected { get => _sel; set { _sel = value; InvalidateVisual(); } }
    public void SetItems(IEnumerable<string> items, int sel) { _items = items.ToList(); _sel = Math.Min(sel, _items.Count - 1); InvalidateMeasure(); InvalidateVisual(); }
    protected override Size MeasureOverride(Size a) => new(Math.Max(MinWidth, _items.Select(i => G.Measure(i, 13, FontWeights.Normal)).DefaultIfEmpty(0).Max() + 50), 36);

    private sealed class ListView_ : Ff
    {
        private readonly List<string> _i; private readonly int _s; private readonly Action<int> _pick; private int _h = -1;
        public ListView_(List<string> i, int s, double w, Action<int> pick) { _i = i; _s = s; _pick = pick; Width = w; Height = i.Count * 32 + 12; Cursor = Cursors.Hand; }
        protected override void OnMouseMove(MouseEventArgs e) { int i = (int)((e.GetPosition(this).Y - 6) / 32); if (i != _h) { _h = i; InvalidateVisual(); } }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { int i = (int)((e.GetPosition(this).Y - 6) / 32); if (i >= 0 && i < _i.Count) _pick(i); }
        protected override void Paint(DrawingContext dc, Rect r)
        {
            G.Shadow(dc, r, 12, 10, 70, 5); G.Rr(dc, r, 12, Theme.Dark ? Rgba.Mix(Theme.Surface, Theme.Text, 0.06) : Theme.Surface, Theme.Separator, 1);
            for (int i = 0; i < _i.Count; i++)
            {
                var c = new Rect(6, 6 + i * 32, r.Width - 12, 30);
                if (i == _h) G.Rr(dc, c, 8, Theme.Hover);
                G.StrIn(dc, _i[i], new Rect(14, c.Y, c.Width - 36, 30), 13, i == _s ? FontWeights.SemiBold : FontWeights.Normal, Theme.Text);
                if (i == _s) G.DrawIcon(dc, "check", new Rect(c.Right - 24, c.Y + 7, 16, 16), Theme.Accent, 2);
            }
        }
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var pop = new Popup { StaysOpen = false, AllowsTransparency = true, PlacementTarget = this, Placement = PlacementMode.Bottom, VerticalOffset = 2 };
        var list = new ListView_(_items, _sel, Math.Max(ActualWidth, 150), i => { pop.IsOpen = false; _sel = i; InvalidateVisual(); Changed?.Invoke(i); });
        var host = (FrameworkElement)(list.Height > 320 ? new ScrollViewer { Content = list, Height = 320, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } : list);
        pop.Child = new Border { Padding = new Thickness(12), Child = host };
        pop.IsOpen = true;
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Rr(dc, r, 10, Rgba.Mix(Theme.SurfaceAlt, Theme.Text, 0.04 * Hover.Value), Theme.Separator, 1);
        G.StrIn(dc, _sel >= 0 && _sel < _items.Count ? _items[_sel] : "", new Rect(12, 0, r.Width - 38, r.Height), 13, FontWeights.Normal, Theme.Text);
        G.DrawIcon(dc, "down", new Rect(r.Width - 28, 9, 18, 18), Theme.Text3, 1.8);
    }
}

internal sealed class TasksPage : Page
{
    private readonly Field _search = new("Search tasks", 36);
    private readonly Segmented _filter = new(TasksLogic.Filters, 0);
    private readonly Dropdown _cat, _sort = new(TasksLogic.Sorts.Select(s => "Sort: " + s), 0);
    private readonly Lbl _count = new("", 13, FontWeights.Normal, Role.Text2);
    private readonly TaskListView _list = new();

    public TasksPage()
    {
        _cat = new Dropdown(new[] { "All categories" }, 0);
        var stack = new StackPanel { Margin = new Thickness(28, 26, 28, 30) };
        var head = new DockPanel();
        var nb = new Btn("New task", BtnKind.Primary, "plus", () => Ctx.NewTask()) { VerticalAlignment = VerticalAlignment.Top }; DockPanel.SetDock(nb, Dock.Right); head.Children.Add(nb);
        var l = new StackPanel(); l.Children.Add(Lbl.Title("Tasks")); _count.Margin = new Thickness(0, 4, 0, 0); l.Children.Add(_count); head.Children.Add(l);
        stack.Children.Add(head);
        var tools = new DockPanel { Margin = new Thickness(0, 18, 0, 16), LastChildFill = true };
        _filter.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(_filter, Dock.Left); tools.Children.Add(_filter);
        _sort.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(_sort, Dock.Right); tools.Children.Add(_sort);
        _cat.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(_cat, Dock.Right); tools.Children.Add(_cat);
        tools.Children.Add(_search);
        stack.Children.Add(tools);
        stack.Children.Add(_list);
        Children.Add(Scroll(stack));
        _filter.Changed = _ => Refresh(); _cat.Changed = _ => Refresh(); _sort.Changed = _ => Refresh(); _search.TextChanged += Refresh;
    }

    public void SetFilter(int f) { _filter.Selected = f; Refresh(); }

    public override void Refresh()
    {
        var cats = Ctx.S.Categories.All();
        var names = new List<string> { "All categories" }; names.AddRange(cats.Select(c => c.Name));
        _cat.SetItems(names, Math.Min(_cat.Selected, names.Count - 1));
        var r = TasksLogic.Refresh(Ctx.S.Tasks, Ctx.S.Urgency, cats, _search.Text, _filter.Selected, _cat.Selected, _sort.Selected, Time.Today());
        _count.Text = r.Count;
        _list.SetTasks(r.Tasks, r.EmptyTitle == null ? null : new EmptyState("tasks", r.EmptyTitle, r.EmptyHint ?? ""));
    }
}

/// <summary>Ctrl+K quick search over all tasks.</summary>
internal sealed class SearchSheet : Card
{
    private readonly Field _q = new("Search tasks, notes and subtasks", 42); private readonly StackPanel _res = new(); private List<TaskItem> _hits = new();
    public SearchSheet()
    {
        Padding = new Thickness(20); var s = new StackPanel(); s.Children.Add(_q); _res.Margin = new Thickness(0, 12, 0, 0); s.Children.Add(_res); Child = s;
        _q.TextChanged += Update; _q.Box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter && _hits.Count > 0) Open(_hits[0]); };
        Loaded += (_, _) => _q.Box.Focus(); Update();
    }
    private void Open(TaskItem t) { Ctx.CloseSheet(); TaskActions.Open(t); }
    private void Update()
    {
        var r = TasksLogic.Refresh(Ctx.S.Tasks, Ctx.S.Urgency, Ctx.S.Categories.All(), _q.Text, 5, 0, 0, Time.Today());
        _hits = r.Tasks.Take(8).ToList(); _res.Children.Clear();
        if (_q.Text.Trim().Length == 0) { _res.Children.Add(new Lbl("Type to search. Enter opens the first result.", 12, FontWeights.Normal, Role.Text3)); return; }
        if (_hits.Count == 0) { _res.Children.Add(new EmptyState("search", "No matches", "Try different words.", 120)); return; }
        foreach (var t in _hits) _res.Children.Add(new SearchRow(t, () => Open(t)));
    }
    private sealed class SearchRow : Ff
    {
        private readonly TaskItem _t; private readonly Action _go;
        public SearchRow(TaskItem t, Action go) { _t = t; _go = go; Height = 44; Cursor = Cursors.Hand; }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => _go();
        protected override void Paint(DrawingContext dc, Rect r)
        {
            if (IsHot) G.Rr(dc, r, 10, Theme.Hover);
            var b = FocusFlow.Calendar.TaskVisualsModel.Base(_t, Ctx.S.Categories);
            G.Rr(dc, new Rect(10, 12, 4, 20), 2, b);
            G.StrIn(dc, _t.Title, new Rect(24, 0, r.Width - 150, r.Height), 14, FontWeights.SemiBold, _t.IsCompleted ? Theme.Text3 : Theme.Text);
            string d = _t.Start != null ? Time.DateShort(_t.ScheduledDate!.Value) : _t.Deadline != null ? "Due " + Time.DateShort(_t.DeadlineDate!.Value) : "";
            G.StrIn(dc, d, new Rect(r.Width - 130, 0, 120, r.Height), 12, FontWeights.Normal, Theme.Text2, TextAlignment.Right);
        }
    }
}
