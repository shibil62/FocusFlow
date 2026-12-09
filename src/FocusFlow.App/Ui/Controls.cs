using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.Animation;
using FocusFlow.Ui;

namespace FocusFlow.App.Ui;

/// <summary>Base for all custom-painted controls: spring helpers, hover tracking, transparent hit area.</summary>
internal abstract class Ff : FrameworkElement
{
    protected SpringValue Spring(double v, double response, double damping) => new(v, response, damping, InvalidateVisual);
    protected SpringValue Hover = null!;
    public bool IsHot { get; private set; }

    protected Ff() { Hover = Spring(0, 0.25, 1.0); SnapsToDevicePixels = false; }

    protected override void OnMouseEnter(MouseEventArgs e) { IsHot = true; Hover.To(1); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(MouseEventArgs e) { IsHot = false; Hover.To(0); base.OnMouseLeave(e); }

    protected override void OnRender(DrawingContext dc)
    {
        G.Dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        Paint(dc, new Rect(RenderSize));
    }
    protected abstract void Paint(DrawingContext dc, Rect r);
    public void Redraw() => InvalidateVisual();
}

internal enum Role { Text, Text2, Text3, Accent, Danger, Success }

internal static class Roles
{
    public static Rgba Of(Role r) => r switch { Role.Text2 => Theme.Text2, Role.Text3 => Theme.Text3, Role.Accent => Theme.Accent, Role.Danger => Theme.Danger, Role.Success => Theme.Success, _ => Theme.Text };
}

/// <summary>Single-line text label that measures itself.</summary>
internal sealed class Lbl : Ff
{
    private string _t; private readonly double _size; private readonly FontWeight _w; public Role Role; public Rgba? Color;
    public TextAlignment Align = TextAlignment.Left; public bool Strike;
    public Lbl(string text, double size = 13, FontWeight? w = null, Role role = Role.Text) { _t = text; _size = size; _w = w ?? FontWeights.Normal; Role = role; IsHitTestVisible = false; }
    public static Lbl Title(string t) => new(t, 28, FontWeights.Bold);
    public static Lbl Sub(string t) => new(t, 13, FontWeights.Normal, Role.Text2);
    public static Lbl Heading(string t) => new(t, 16, FontWeights.SemiBold);
    public string Text { get => _t; set { if (_t == value) return; _t = value; InvalidateMeasure(); InvalidateVisual(); } }
    protected override Size MeasureOverride(Size a)
    {
        var ft = G.Text(_t.Length == 0 ? " " : _t, _size, _w, Theme.Text);
        double w = Math.Min(ft.WidthIncludingTrailingWhitespace + 1, double.IsInfinity(a.Width) ? 1e6 : a.Width);
        return new Size(Math.Ceiling(w), Math.Ceiling(ft.Height));
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        var c = Color ?? Roles.Of(Role);
        var ft = G.Text(_t, _size, _w, c, r.Width, Align);
        dc.DrawText(ft, new Point(0, (r.Height - ft.Height) / 2));
        if (Strike) { double y = r.Height / 2 + 1; dc.DrawLine(G.P(c, 1), new Point(0, y), new Point(Math.Min(r.Width, ft.WidthIncludingTrailingWhitespace), y)); }
    }
}

internal enum BtnKind { Primary, Secondary, Ghost, Danger }

/// <summary>Rounded button: hover spring (0.25, 1.0), press spring (0.18, 1.0) scale, as in the original Btn.</summary>
internal sealed class Btn : Ff
{
    private readonly SpringValue _press;
    public string Label; public string? Icon; public BtnKind Kind; public Action? Click; public double Radius = 10;
    public Btn(string label, BtnKind kind = BtnKind.Secondary, string? icon = null, Action? click = null)
    { Label = label; Kind = kind; Icon = icon; Click = click; _press = Spring(0, 0.18, 1.0); Cursor = Cursors.Hand; Height = 36; Focusable = false; }

    protected override Size MeasureOverride(Size a)
    {
        double w = 28 + (Label.Length > 0 ? G.Measure(Label, 13, FontWeights.SemiBold) : 0) + (Icon != null ? (Label.Length > 0 ? 24 : 0) : 0);
        if (Label.Length == 0) w = 36;
        return new Size(Math.Ceiling(w), 36);
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { _press.To(1); CaptureMouse(); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _press.To(0);
        if (IsMouseCaptured) { ReleaseMouseCapture(); if (IsMouseOver) Click?.Invoke(); }
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        double h = Hover.Value, p = _press.Value;
        Rgba bg, fg;
        switch (Kind)
        {
            case BtnKind.Primary: bg = Rgba.Mix(Theme.Accent, Theme.Dark ? Rgba.White : Rgba.Black, 0.10 * h); fg = Theme.OnAccent; break;
            case BtnKind.Danger: bg = Rgba.Mix(Theme.Danger, Rgba.White, 0.10 * h); fg = Rgba.White; break;
            case BtnKind.Ghost: bg = Theme.Hover.WithAlpha((int)(Theme.Hover.A * 1.0 * h)); fg = Theme.Text2; break;
            default: bg = Rgba.Mix(Theme.SurfaceAlt, Theme.Text, 0.05 * h); fg = Theme.Accent; break;
        }
        dc.PushTransform(new ScaleTransform(1 - 0.03 * p, 1 - 0.03 * p, r.Width / 2, r.Height / 2));
        if (Kind != BtnKind.Ghost || h > 0.01) G.Rr(dc, r, Radius, bg);
        double contentW = (Label.Length > 0 ? G.Measure(Label, 13, FontWeights.SemiBold) : 0) + (Icon != null ? 18 + (Label.Length > 0 ? 6 : 0) : 0);
        double x = (r.Width - contentW) / 2;
        if (Icon != null) { G.DrawIcon(dc, Icon, new Rect(x, (r.Height - 18) / 2, 18, 18), fg, 1.8); x += 24; }
        if (Label.Length > 0) G.Str(dc, Label, x, (r.Height - G.Text(Label, 13, FontWeights.SemiBold, fg).Height) / 2, 13, FontWeights.SemiBold, fg);
        dc.Pop();
    }
}

/// <summary>Pill segmented control with a sliding thumb (spring 0.30, 0.85).</summary>
internal sealed class Segmented : Ff
{
    private readonly string[] _items; private readonly SpringValue _thumb; private int _sel;
    public Action<int>? Changed;
    public Segmented(string[] items, int selected, Action<int>? changed = null)
    { _items = items; _sel = selected; Changed = changed; _thumb = Spring(selected, 0.30, 0.85); Cursor = Cursors.Hand; Height = 32; }
    public int Selected { get => _sel; set { _sel = value; _thumb.To(value); } }
    public void SetSilently(int i) { _sel = i; _thumb.Snap(i); InvalidateVisual(); }
    private double[] Widths() => _items.Select(s => G.Measure(s, 13, FontWeights.SemiBold) + 32).ToArray();
    protected override Size MeasureOverride(Size a) => new(Widths().Sum() + 6, 32);
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (!IsEnabled) return;
        double x = e.GetPosition(this).X - 3; var w = Widths();
        for (int i = 0; i < w.Length; i++) { if (x < w[i]) { if (i != _sel) { Selected = i; Changed?.Invoke(i); } return; } x -= w[i]; }
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        var w = Widths();
        G.Rr(dc, r, r.Height / 2, Theme.SurfaceAlt);
        double t = _thumb.Value; int lo = (int)Math.Floor(Math.Max(0, t)); int hi = Math.Min(w.Length - 1, lo + 1);
        double f = t - lo; double x0 = 3 + w.Take(lo).Sum(), wl = w[lo];
        double x1 = 3 + w.Take(hi).Sum(), wh = w[hi];
        double tx = x0 + (x1 - x0) * f, tw = wl + (wh - wl) * f;
        G.Rr(dc, new Rect(tx, 3, tw, r.Height - 6), (r.Height - 6) / 2, Rgba.Mix(Theme.Surface, Theme.Text, Theme.Dark ? 0.22 : 0.0));
        double x = 3;
        for (int i = 0; i < _items.Length; i++)
        {
            var c = i == _sel ? Theme.Text : Theme.Text2;
            G.StrIn(dc, _items[i], new Rect(x, 0, w[i], r.Height), 13, FontWeights.SemiBold, c, TextAlignment.Center);
            x += w[i];
        }
    }
}

/// <summary>On/off switch (spring 0.25, 0.8).</summary>
internal sealed class Toggle : Ff
{
    private readonly SpringValue _on; private bool _v; public Action<bool>? Changed;
    public Toggle(bool on, Action<bool>? changed = null) { _v = on; _on = Spring(on ? 1 : 0, 0.25, 0.8); Changed = changed; Width = 44; Height = 26; Cursor = Cursors.Hand; }
    public bool On { get => _v; set { _v = value; _on.To(value ? 1 : 0); } }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { On = !_v; Changed?.Invoke(_v); }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        double t = Math.Max(0, Math.Min(1, _on.Value));
        G.Rr(dc, r, r.Height / 2, Rgba.Mix(Theme.Dark ? Rgba.FromRgb(0x48484A) : Rgba.FromRgb(0xD1D1D6), Theme.Accent, t));
        double d = r.Height - 6, x = 3 + (r.Width - d - 6) * _on.Value;
        G.Shadow(dc, new Rect(x, 3, d, d), d / 2, 3, 30, 1);
        G.Rr(dc, new Rect(x, 3, d, d), d / 2, Rgba.White);
    }
}

/// <summary>Surface card with rounded corners and a hairline border.</summary>
internal class Card : Border
{
    public Card() { Background = null; }
    protected override void OnRender(DrawingContext dc)
    {
        G.Dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var r = new Rect(0, 0, ActualWidth, ActualHeight);
        G.Rr(dc, r, 14, Theme.Surface, Theme.Separator, 1);
        base.OnRender(dc);
    }
    public void Redraw() => InvalidateVisual();
}

internal sealed class Spacer : FrameworkElement { public Spacer(double w, double h) { Width = w; Height = h; IsHitTestVisible = false; } }

/// <summary>Thin line.</summary>
internal sealed class Divider : Ff
{
    public Divider() { Height = 1; IsHitTestVisible = false; }
    protected override void Paint(DrawingContext dc, Rect r) => dc.DrawRectangle(G.B(Theme.Separator), null, r);
}

internal sealed class Bar : Ff
{
    private readonly SpringValue _v; public Rgba? Color; public double Thickness = 6;
    public Bar(double v = 0) { _v = Spring(v, 0.5, 0.95); Height = 6; IsHitTestVisible = false; }
    public void Set(double v, bool animate = true) { if (animate) _v.To(v); else { _v.Snap(v); InvalidateVisual(); } }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Rr(dc, r, r.Height / 2, Theme.SurfaceAlt);
        double w = Math.Max(0, Math.Min(1, _v.Value)) * r.Width;
        if (w > 0) G.Rr(dc, new Rect(0, 0, Math.Max(w, r.Height), r.Height), r.Height / 2, Color ?? Theme.Accent);
    }
}
