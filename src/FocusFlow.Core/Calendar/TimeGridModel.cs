using FocusFlow.Models;
using FocusFlow.Utilities;

namespace FocusFlow.Calendar;

public readonly record struct IRect(int X, int Y, int W, int H)
{
    /// <summary>java.awt.Rectangle.contains(x, y)</summary>
    public bool Contains(int px, int py) => W > 0 && H > 0 && px >= X && py >= Y && px < X + W && py < Y + H;
}

public sealed class Placed
{
    public TaskItem T = null!;
    public int Col, Lane, Lanes = 1, StartMin, EndMin;
    public IRect R;
    public bool Deadline;
    /// <summary>The task also runs on the day before / after this column (it crosses midnight).</summary>
    public bool ContBefore, ContAfter;
    /// <summary>Minutes between the task's real start and the start of this segment (0 unless ContBefore).</summary>
    public int SegOffset;
}

public enum GridMode { None, PressEvent, Move, Resize, Create }

/// <summary>
/// Day/week time grid: layout of overlapping events into lanes, all-day chips, and the drag-to-create / drag-to-move /
/// drag-bottom-edge-to-resize state machine. A pure port of TimeGridPane.java (no drawing), so every placement and drag result
/// can be compared against the original. The WPF control only draws Placed and forwards mouse events here.
/// </summary>
public sealed class TimeGridModel
{
    public const int HourH = 56, Gutter = 64, Snap = 15;

    public int Days = 7;
    public DateTime First = Time.Today();
    public readonly List<Placed> PlacedList = new();
    public readonly List<TaskItem>[] AllDay = Enumerable.Range(0, 7).Select(_ => new List<TaskItem>()).ToArray();
    private List<TaskItem> _tasks = new();

    // interaction state
    public GridMode Mode = GridMode.None;
    public Placed? Pressed;
    public bool Moved;
    public DateTime? GhostStart, GhostEnd;
    public TaskItem? GhostTask;
    private int _grabMin, _pressX, _pressY;

    public void SetData(DateTime first, int days, List<TaskItem> tasks)
    {
        First = first.Date; Days = days; _tasks = tasks;
        LayoutEvents();
    }

    // ------------------------------------------------------------- layout model

    private void LayoutEvents()
    {
        PlacedList.Clear();
        foreach (var l in AllDay) l.Clear();
        for (int c = 0; c < Days; c++)
        {
            var d = First.AddDays(c);
            var day = new List<Placed>();
            foreach (var t in _tasks)
            {
                if (t.IsTimed && t.ShowsOn(d))
                {
                    // A task that crosses midnight is drawn as one piece per day it touches.
                    var dayStart = d.Date; var dayEnd = dayStart.AddDays(1);
                    var s = t.StartDT!.Value; var e = t.EndDT!.Value;
                    var segS = s > dayStart ? s : dayStart;
                    var segE = e < dayEnd ? e : dayEnd;
                    var p = new Placed { T = t, Col = c, ContBefore = s < dayStart, ContAfter = e > dayEnd };
                    p.SegOffset = p.ContBefore ? Mins(dayStart - s) : 0;
                    p.StartMin = Mins(segS - dayStart);
                    p.EndMin = Mins(segE - dayStart);
                    p.EndMin = Math.Max(p.EndMin, Math.Min(1440, p.StartMin + 20));
                    day.Add(p);
                }
                else if (t.AllDay && t.Start != null && t.ShowsOn(d)) AllDay[c].Add(t);
                else if (t.Start == null && t.Deadline != null && t.DeadlineDate == d) AllDay[c].Add(t);

                if (t.ShowsAsDueOn(d)) AllDay[c].Add(t);
                if (t.Deadline != null && !t.IsCompleted && t.Start != null && !t.AllDay && !t.IsDueDayOnly && t.DeadlineDate == d)
                {
                    var p = new Placed { T = t, Col = c, Deadline = true };
                    p.StartMin = (int)(t.DeadlineDT!.Value.TimeOfDay.TotalSeconds) / 60;
                    p.EndMin = p.StartMin;
                    PlacedList.Add(p);
                }
            }
            day = day.OrderBy(p => p.StartMin).ThenBy(p => -p.EndMin).ToList();   // stable, like List.sort
            var cluster = new List<Placed>();
            int clusterEnd = -1;
            foreach (var p in day)
            {
                if (cluster.Count > 0 && p.StartMin >= clusterEnd)
                {
                    AssignLanes(cluster);
                    cluster = new List<Placed>();
                    clusterEnd = -1;
                }
                cluster.Add(p);
                clusterEnd = Math.Max(clusterEnd, p.EndMin);
            }
            if (cluster.Count > 0) AssignLanes(cluster);
            PlacedList.AddRange(day);
        }
    }

    /// <summary>Duration.toMinutes(): whole minutes, truncated toward zero.</summary>
    private static int Mins(TimeSpan t) => (int)(t.Ticks / TimeSpan.TicksPerMinute);

    private static void AssignLanes(List<Placed> cluster)
    {
        var laneEnds = new List<int>();
        foreach (var p in cluster)
        {
            int lane = -1;
            for (int i = 0; i < laneEnds.Count; i++)
                if (laneEnds[i] <= p.StartMin) { lane = i; break; }
            if (lane < 0) { laneEnds.Add(p.EndMin); lane = laneEnds.Count - 1; } else laneEnds[lane] = p.EndMin;
            p.Lane = lane;
        }
        foreach (var p in cluster) p.Lanes = laneEnds.Count;
    }

    public int ColW(int width) => Math.Max(40, (width - Gutter) / Days);

    public IRect RectOf(Placed p, int width)
    {
        int cw = ColW(width);
        if (p.Deadline)
        {
            int dy = (int)(p.StartMin * HourH / 60.0);
            return new IRect(Gutter + p.Col * cw + cw - 20, dy - 8, 16, 16);
        }
        int avail = cw - 8;
        int lw = avail / p.Lanes;
        int x = Gutter + p.Col * cw + 4 + p.Lane * lw;
        int w = p.Lanes > 1 ? lw - 2 : avail;
        int y = (int)(p.StartMin * HourH / 60.0) + 1;
        int h = Math.Max(20, (int)((p.EndMin - p.StartMin) * HourH / 60.0) - 2);
        return new IRect(x, y, w, h);
    }

    /// <summary>What the Java paint code does for every placed item before drawing it.</summary>
    public void UpdateRects(int width) { foreach (var p in PlacedList) p.R = RectOf(p, width); }

    // -------------------------------------------------------------- coordinates

    public int MinuteAt(int y, bool snap)
    {
        double m = y * 60.0 / HourH;
        int v = snap ? (int)(Time.JavaRound(m / Snap) * Snap) : (int)m;
        return Math.Max(0, Math.Min(1440, v));
    }

    /// <summary>Like MinuteAt but not limited to the day, so a drag below midnight (or above 12 AM) reaches the next (or previous) day.</summary>
    public int RawMinuteAt(int y, bool snap)
    {
        double m = y * 60.0 / HourH;
        int v = snap ? (int)(Time.JavaRound(m / Snap) * Snap) : (int)Math.Floor(m);
        return Math.Max(-1440, Math.Min(2 * 1440 + 1440, v));
    }

    public int ColAt(int x, int width) => Math.Max(0, Math.Min(Days - 1, (x - Gutter) / ColW(width)));
    public DateTime At(int col, int minute) => First.AddDays(col).Date.AddMinutes(minute);

    public Placed? Hit(int x, int y)
    {
        for (int i = PlacedList.Count - 1; i >= 0; i--) { var pl = PlacedList[i]; if (pl.Deadline && pl.R.Contains(x, y)) return pl; }
        for (int i = PlacedList.Count - 1; i >= 0; i--) { var pl = PlacedList[i]; if (!pl.Deadline && pl.R.Contains(x, y)) return pl; }
        return null;
    }

    /// <summary>True when the pointer is on the bottom edge of a resizable block (shows the resize cursor).</summary>
    public static bool OnResizeEdge(Placed h, int y) => !h.Deadline && !h.ContAfter && y > h.R.Y + h.R.H - 7 && h.R.H > 24;

    // -------------------------------------------------------------- interaction

    /// <summary>Left-button press. <paramref name="width"/> is the body width in pixels.</summary>
    public void Press(int x, int y, int width)
    {
        _pressX = x; _pressY = y; Moved = false;
        var h = Hit(x, y);
        if (h != null)
        {
            Pressed = h;
            if (h.Deadline) { Mode = GridMode.PressEvent; return; }
            _grabMin = MinuteAt(y, false) - h.StartMin;
            Mode = !h.ContAfter && y > h.R.Y + h.R.H - 7 && h.R.H > 24 ? GridMode.Resize : GridMode.PressEvent;
        }
        else if (x >= Gutter)
        {
            Mode = GridMode.Create;
            int c = ColAt(x, width);
            int s = Math.Min(1440 - Snap, MinuteAt(y, true));
            GhostStart = At(c, s);
            GhostEnd = GhostStart.Value.AddMinutes(Snap);
            GhostTask = null;
        }
    }

    /// <summary>Mouse drag. Returns true when the ghost changed and a redraw is needed.</summary>
    public bool Drag(int x, int y, int width)
    {
        if (Mode == GridMode.None) return false;
        double dx0 = x - _pressX, dy0 = y - _pressY;
        if (!Moved && Math.Sqrt(dx0 * dx0 + dy0 * dy0) < 5) return false;
        Moved = true;
        switch (Mode)
        {
            case GridMode.PressEvent:
            case GridMode.Move:
                {
                    if (Pressed!.Deadline) return false;
                    Mode = GridMode.Move;
                    var t = Pressed.T;
                    int dur = (int)((t.End!.Value - t.Start!.Value) / 60000);
                    // Where the dragged piece starts in the column under the mouse. Dragging past midnight (or into another
                    // column in the week view) moves the task to the next or another day.
                    int segStart = (int)(Time.JavaRound((RawMinuteAt(y, false) - _grabMin) / (double)Snap) * Snap);
                    int c = ColAt(x, width);
                    GhostStart = At(c, segStart).AddMinutes(-Pressed.SegOffset);
                    GhostEnd = GhostStart.Value.AddMinutes(dur);
                    GhostTask = t;
                    break;
                }
            case GridMode.Resize:
                {
                    var t = Pressed!.T;
                    GhostStart = t.StartDT;
                    int cm = ColAt(x, width);
                    DateTime end = cm > Pressed.Col ? At(cm, MinuteAt(y, true)) : At(Pressed.Col, RawMinuteAt(y, true));
                    if (end < GhostStart!.Value.AddMinutes(Snap)) end = GhostStart.Value.AddMinutes(Snap);
                    GhostEnd = end;
                    GhostTask = t;
                    break;
                }
            case GridMode.Create:
                {
                    int c = ColAt(x, width);
                    var day = GhostStart!.Value.Date;
                    int startCol = (int)Time.DaysBetween(First, day);
                    int sm = (int)GhostStart.Value.TimeOfDay.TotalSeconds / 60;
                    DateTime end = c > startCol ? At(c, MinuteAt(y, true)) : day.AddMinutes(Math.Max(sm + Snap, RawMinuteAt(y, true)));
                    if (end < GhostStart.Value.AddMinutes(Snap)) end = GhostStart.Value.AddMinutes(Snap);
                    GhostEnd = end;
                    break;
                }
        }
        return true;
    }

    public enum ReleaseKind { None, OpenTask, Reschedule, NewTask }
    public readonly record struct ReleaseResult(ReleaseKind Kind, TaskItem? Task, DateTime Start, DateTime End, bool Moved);

    /// <summary>Left-button release. The caller performs the action (open dialog, reschedule + "Undo" toast, new-task dialog).</summary>
    public ReleaseResult Release(int defaultDurationMinutes)
    {
        var m = Mode; var p = Pressed;
        Mode = GridMode.None; Pressed = null;
        switch (m)
        {
            case GridMode.PressEvent:
                GhostStart = GhostEnd = null; GhostTask = null;
                return p != null ? new ReleaseResult(ReleaseKind.OpenTask, p.T, default, default, false) : default;
            case GridMode.Move:
            case GridMode.Resize:
                {
                    var s = GhostStart!.Value; var en = GhostEnd!.Value; var t = GhostTask;
                    GhostStart = GhostEnd = null; GhostTask = null;
                    if (t != null && (s != t.StartDT || en != t.EndDT))
                        return new ReleaseResult(ReleaseKind.Reschedule, t, s, en, m == GridMode.Move);
                    return default;
                }
            case GridMode.Create:
                {
                    var s = GhostStart!.Value; var en = GhostEnd!.Value;
                    if (!Moved) en = s.AddMinutes(defaultDurationMinutes);
                    GhostEnd = en;
                    return new ReleaseResult(ReleaseKind.NewTask, null, s, en, Moved);
                }
        }
        return default;
    }
}
