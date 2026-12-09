using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.Animation;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Ui;

internal static class ChartMath
{
    /// <summary>1-2-5 axis step giving about four gridlines.</summary>
    public static double NiceStep(double max)
    {
        if (max <= 0) return 1;
        double raw = max / 4, mag = Math.Pow(10, Math.Floor(Math.Log10(raw))), n = raw / mag;
        double s = n <= 1 ? 1 : n <= 2 ? 2 : n <= 5 ? 5 : 10;
        return Math.Max(1, s * mag);
    }
    public static Geometry Arc(Point c, double r, double startDeg, double sweepDeg)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            double a0 = startDeg * Math.PI / 180, a1 = (startDeg + sweepDeg) * Math.PI / 180;
            ctx.BeginFigure(new Point(c.X + r * Math.Cos(a0), c.Y + r * Math.Sin(a0)), false, false);
            ctx.ArcTo(new Point(c.X + r * Math.Cos(a1), c.Y + r * Math.Sin(a1)), new Size(r, r), 0, Math.Abs(sweepDeg) > 180, sweepDeg >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
        }
        g.Freeze(); return g;
    }
}

/// <summary>Circular progress (Ring.java): rounded stroke, centre text, spring 0.8/0.95.</summary>
internal sealed class Ring : Ff
{
    private readonly SpringValue _p; private readonly double _thick; public string Big = "", Small = ""; public bool Complete;
    public Ring(double thickness) { _thick = thickness; _p = Spring(0, 0.8, 0.95); IsHitTestVisible = false; }
    public void Set(double progress, string big, string small, bool complete) { Big = big; Small = small; Complete = complete; _p.To(progress); InvalidateVisual(); }
    protected override Size MeasureOverride(Size a) => new(170, 170);
    protected override void Paint(DrawingContext dc, Rect r)
    {
        double d = Math.Min(r.Width, r.Height) - _thick - 2, rad = d / 2; var c = new Point(r.Width / 2, r.Height / 2);
        dc.DrawEllipse(null, G.P(Theme.SurfaceAlt, _thick), c, rad, rad);
        double sw = 360 * Math.Max(0, Math.Min(1, _p.Value));
        if (sw > 0.5) dc.DrawGeometry(null, G.P(Complete ? Theme.Success : Theme.Accent, _thick, true), ChartMath.Arc(c, rad, -90, Math.Min(359.9, sw)));
        double bs = Math.Max(18, rad * 0.5);
        G.StrIn(dc, Big, new Rect(0, c.Y - bs * 0.8, r.Width, bs * 1.3), bs, FontWeights.Bold, Theme.Text, TextAlignment.Center);
        G.StrIn(dc, Small, new Rect(0, c.Y + bs * 0.5, r.Width, 22), Math.Max(12, rad * 0.16), FontWeights.Normal, Theme.Text2, TextAlignment.Center);
    }
}

internal enum StatKind { Count, Duration, Percent }

/// <summary>Small stat tile: tinted icon disc, big number (counts up with a spring), caption.</summary>
internal sealed class StatCard : Ff
{
    private readonly string _icon, _label; private readonly Func<Rgba> _tint; private readonly StatKind _kind; private readonly SpringValue _v; private string _sub = "";
    public StatCard(string icon, string label, Func<Rgba> tint, StatKind kind, string sub = "") { _icon = icon; _label = label; _tint = tint; _kind = kind; _sub = sub; _v = Spring(0, 0.7, 0.95); Height = 100; IsHitTestVisible = false; }
    public void Set(double v) => _v.To(v);
    public void SetSub(string s) { _sub = s; InvalidateVisual(); }
    private string? _text;
    /// <summary>Show text (e.g. a weekday name) instead of a number.</summary>
    public void SetText(string t) { _text = t; InvalidateVisual(); }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Rr(dc, new Rect(0.5, 0.5, r.Width - 1, r.Height - 1), 14, Theme.Surface, Theme.Separator, 1);
        var tint = _tint();
        if (_icon.Length > 0)
        {
            G.Rr(dc, new Rect(14, 12, 26, 26), 13, tint.WithAlpha(0.16));
            G.DrawIcon(dc, _icon, new Rect(19, 17, 16, 16), tint, 1.8);
        }
        double v = _v.Value; string big = _kind switch
        {
            StatKind.Duration => Time.Seconds((long)Time.JavaRound(v)),
            StatKind.Percent => Time.JavaRound(v) + "%",
            _ => Time.JavaRound(v).ToString()
        };
        double top = _icon.Length > 0 ? 38 : 38;
        if (_icon.Length == 0) { G.Str(dc, _label, 14, 14, 12, FontWeights.Normal, Theme.Text2); }
        if (_text != null) { double sz = 26; while (sz > 14 && G.Measure(_text, sz, FontWeights.Bold) > r.Width - 28) sz -= 1; G.Str(dc, _text, 14, 34 + (26 - sz) / 2, sz, FontWeights.Bold, Theme.Text); }
        else G.Str(dc, big, 14, _icon.Length > 0 ? 36 : 34, 26, FontWeights.Bold, Theme.Text);
        if (_icon.Length > 0) G.Str(dc, _label, 14, 72, 12, FontWeights.Normal, Theme.Text2);
        else if (_sub.Length > 0) G.Str(dc, _sub, 14, 72, 11, FontWeights.Normal, Theme.Text3);
    }
}

/// <summary>Grouped vertical bars with rounded tops and a 1-2-5 axis. Bars grow with a spring (0.7, 0.9).</summary>
internal sealed class BarChart : Ff
{
    private readonly SpringValue _grow; private string[] _labels = Array.Empty<string>(); private double[][] _data = Array.Empty<double[]>(); private Rgba[] _colors = Array.Empty<Rgba>();
    private int _hot = -1; private int _highlight = -1;
    public BarChart() { _grow = Spring(0, 0.7, 0.9); Height = 220; }
    public void Set(string[] labels, double[][] data, Rgba[] colors, int highlight = -1) { _labels = labels; _data = data; _colors = colors; _highlight = highlight; _grow.Snap(0); _grow.To(1); InvalidateVisual(); }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_labels.Length == 0) return; double x = e.GetPosition(this).X - 44; double cw = (ActualWidth - 56) / _labels.Length;
        int i = x < 0 ? -1 : (int)(x / cw); if (i >= _labels.Length) i = -1;
        if (i != _hot) { _hot = i; ToolTip = i >= 0 ? _labels[i] + ": " + string.Join(" / ", _data.Select(d => (long)d[i])) : null; InvalidateVisual(); }
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        if (_labels.Length == 0) return;
        double max = Math.Max(1, _data.SelectMany(d => d).DefaultIfEmpty(1).Max()); double step = ChartMath.NiceStep(max); double top = Math.Ceiling(max / step) * step;
        double l = 44, t = 14, b = 26, rr = 12; double ph = r.Height - t - b, pw = r.Width - l - rr;
        for (double v = 0; v <= top + 1e-9; v += step)
        {
            double y = t + ph - v / top * ph;
            dc.DrawLine(G.P(Theme.Separator, 1), new Point(l, y), new Point(r.Width - rr, y));
            G.StrIn(dc, ((long)v).ToString(), new Rect(0, y - 9, l - 10, 18), 11, FontWeights.Normal, Theme.Text3, TextAlignment.Right);
        }
        int n = _labels.Length, series = _data.Length; double cw = pw / n; double bw = Math.Min(18, cw * 0.5 / series);
        if (_hot >= 0) G.Rr(dc, new Rect(l + _hot * cw + 2, t, cw - 4, ph), 6, Theme.Hover);
        for (int i = 0; i < n; i++)
        {
            double cx = l + i * cw + cw / 2; double total = series * bw + (series - 1) * 3; double x0 = cx - total / 2;
            for (int s = 0; s < series; s++)
            {
                double v = _data[s][i] / top * ph * Math.Min(1.0, Math.Max(0, _grow.Value)); if (v < 0) v = 0;
                if (_data[s][i] > 0) G.Rr(dc, new Rect(x0 + s * (bw + 3), t + ph - Math.Max(v, 2), bw, Math.Max(v, 2)), bw / 2.2, _colors[s % _colors.Length]);
            }
            var lc = i == _highlight ? Theme.Accent : Theme.Text2;
            G.StrIn(dc, _labels[i], new Rect(l + i * cw, r.Height - b + 4, cw, 18), 11, i == _highlight ? FontWeights.SemiBold : FontWeights.Normal, lc, TextAlignment.Center);
        }
    }
}

/// <summary>Smooth line with gradient fill; the line is revealed left to right (spring 0.9, 0.95).</summary>
internal sealed class LineChart : Ff
{
    private readonly SpringValue _reveal; private string[] _labels = Array.Empty<string>(); private double[] _v = Array.Empty<double>();
    public LineChart() { _reveal = Spring(0, 0.9, 0.95); Height = 220; }
    public void Set(string[] labels, double[] values) { _labels = labels; _v = values; _reveal.Snap(0); _reveal.To(1); InvalidateVisual(); }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        int n = _v.Length; if (n < 2) return;
        double max = Math.Max(1, _v.Max()); double step = ChartMath.NiceStep(max); double top = Math.Ceiling(max / step) * step;
        double l = 36, t = 14, b = 26, rr = 14; double ph = r.Height - t - b, pw = r.Width - l - rr;
        for (double v = 0; v <= top + 1e-9; v += step)
        {
            double y = t + ph - v / top * ph;
            dc.DrawLine(G.P(Theme.Separator, 1), new Point(l, y), new Point(r.Width - rr, y));
            G.StrIn(dc, ((long)v).ToString(), new Rect(0, y - 9, l - 8, 18), 11, FontWeights.Normal, Theme.Text3, TextAlignment.Right);
        }
        var pts = new Point[n];
        for (int i = 0; i < n; i++) pts[i] = new Point(l + pw * i / (n - 1), t + ph - _v[i] / top * ph);
        var line = new StreamGeometry();
        using (var c = line.Open())
        {
            c.BeginFigure(pts[0], false, false);
            for (int i = 0; i < n - 1; i++)
            {
                var p0 = pts[Math.Max(0, i - 1)]; var p1 = pts[i]; var p2 = pts[i + 1]; var p3 = pts[Math.Min(n - 1, i + 2)];
                var c1 = new Point(p1.X + (p2.X - p0.X) / 6, Math.Max(t, Math.Min(t + ph, p1.Y + (p2.Y - p0.Y) / 6)));
                var c2 = new Point(p2.X - (p3.X - p1.X) / 6, Math.Max(t, Math.Min(t + ph, p2.Y - (p3.Y - p1.Y) / 6)));
                c.BezierTo(c1, c2, p2, true, false);
            }
        }
        line.Freeze();
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, l + pw * Math.Max(0, Math.Min(1.02, _reveal.Value)) + 2, r.Height)));
        var fill = new StreamGeometry();
        using (var c = fill.Open())
        {
            c.BeginFigure(new Point(pts[0].X, t + ph), true, true); c.LineTo(pts[0], false, false);
            for (int i = 0; i < n - 1; i++)
            {
                var p0 = pts[Math.Max(0, i - 1)]; var p1 = pts[i]; var p2 = pts[i + 1]; var p3 = pts[Math.Min(n - 1, i + 2)];
                c.BezierTo(new Point(p1.X + (p2.X - p0.X) / 6, Math.Max(t, Math.Min(t + ph, p1.Y + (p2.Y - p0.Y) / 6))), new Point(p2.X - (p3.X - p1.X) / 6, Math.Max(t, Math.Min(t + ph, p2.Y - (p3.Y - p1.Y) / 6))), p2, false, false);
            }
            c.LineTo(new Point(pts[n - 1].X, t + ph), false, false);
        }
        fill.Freeze();
        var grad = new LinearGradientBrush(G.C(Theme.Accent.WithAlpha(0.22)), G.C(Theme.Accent.WithAlpha(0.0)), 90); grad.Freeze();
        dc.DrawGeometry(grad, null, fill);
        dc.DrawGeometry(null, G.P(Theme.Accent, 2.2, true), line);
        dc.Pop();
        int every = Math.Max(1, (int)Math.Ceiling(n / 8.0));
        for (int i = 0; i < n; i += every) G.StrIn(dc, _labels[i], new Rect(pts[i].X - 30, r.Height - b + 4, 60, 18), 11, FontWeights.Normal, Theme.Text2, TextAlignment.Center);
    }
}

/// <summary>Ring split into coloured segments with a legend on the right.</summary>
internal sealed class Donut : Ff
{
    private readonly SpringValue _sweep; private List<(string Name, double V, Rgba C)> _items = new();
    public Donut() { _sweep = Spring(0, 0.8, 0.95); Height = 190; IsHitTestVisible = false; }
    public void Set(IEnumerable<(string, double, Rgba)> items) { _items = items.ToList(); _sweep.Snap(0); _sweep.To(1); InvalidateVisual(); }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        double total = _items.Sum(i => i.V);
        double d = Math.Min(r.Height - 10, 150), rad = (d - 22) / 2; var c = new Point(12 + d / 2, r.Height / 2);
        if (total <= 0) { dc.DrawEllipse(null, G.P(Theme.SurfaceAlt, 20), c, rad, rad); G.StrIn(dc, "No data", new Rect(c.X - 40, c.Y - 10, 80, 20), 12, FontWeights.Normal, Theme.Text3, TextAlignment.Center); return; }
        double ang = -90, avail = 360 * Math.Min(1, Math.Max(0, _sweep.Value));
        foreach (var it in _items)
        {
            double sw = it.V / total * 360; double draw = Math.Min(sw, Math.Max(0, avail - (ang + 90)));
            if (draw > 1.2) dc.DrawGeometry(null, G.P(it.C, 20), ChartMath.Arc(c, rad, ang + 0.6, Math.Min(359.9, draw - 1.2)));
            ang += sw;
        }
        G.StrIn(dc, ((long)total).ToString(), new Rect(c.X - 40, c.Y - 20, 80, 26), 22, FontWeights.Bold, Theme.Text, TextAlignment.Center);
        G.StrIn(dc, "tasks", new Rect(c.X - 40, c.Y + 4, 80, 18), 11, FontWeights.Normal, Theme.Text2, TextAlignment.Center);
        double lx = d + 36, ly = Math.Max(6, (r.Height - _items.Take(7).Count() * 22) / 2);
        foreach (var it in _items.Take(7))
        {
            G.Rr(dc, new Rect(lx, ly + 5, 10, 10), 5, it.C);
            G.StrIn(dc, it.Name, new Rect(lx + 18, ly, Math.Max(20, r.Width - lx - 60), 20), 12, FontWeights.Normal, Theme.Text);
            G.StrIn(dc, ((long)it.V).ToString(), new Rect(r.Width - 40, ly, 36, 20), 12, FontWeights.SemiBold, Theme.Text2, TextAlignment.Right);
            ly += 22;
        }
    }
}

/// <summary>Labelled horizontal bars (focus time by category).</summary>
internal sealed class HBars : Ff
{
    private readonly SpringValue _grow; private List<(string Name, double V, Rgba C, string Text)> _items = new();
    public HBars() { _grow = Spring(0, 0.7, 0.9); IsHitTestVisible = false; }
    public void Set(IEnumerable<(string, double, Rgba, string)> items) { _items = items.ToList(); Height = Math.Max(40, _items.Count * 30 + 8); _grow.Snap(0); _grow.To(1); InvalidateMeasure(); InvalidateVisual(); }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        double max = Math.Max(1, _items.Select(i => i.V).DefaultIfEmpty(1).Max()); double y = 4;
        foreach (var it in _items)
        {
            G.StrIn(dc, it.Name, new Rect(0, y, 100, 22), 12, FontWeights.Normal, Theme.Text2);
            double bx = 104, bw = r.Width - bx - 64;
            G.Rr(dc, new Rect(bx, y + 7, bw, 8), 4, Theme.SurfaceAlt);
            G.Rr(dc, new Rect(bx, y + 7, Math.Max(8, bw * it.V / max * Math.Min(1, _grow.Value)), 8), 4, it.C);
            G.StrIn(dc, it.Text, new Rect(r.Width - 58, y, 58, 22), 12, FontWeights.SemiBold, Theme.Text, TextAlignment.Right);
            y += 30;
        }
    }
}
