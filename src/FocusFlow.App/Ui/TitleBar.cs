using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.Ui;

namespace FocusFlow.App.Ui;

/// <summary>The app's own title strip (replaces the white Windows title bar so it always matches the theme).
/// Dragging, double-click to maximize and the right-click system menu come from WindowChrome; only the buttons handle input themselves.</summary>
internal sealed class TitleStrip : Ff
{
    public const double H = 32;
    public TitleStrip() { Height = H; }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        dc.DrawRectangle(G.B(Theme.Sidebar), null, r);
        dc.DrawRectangle(G.B(Theme.Separator), null, new Rect(0, r.Height - 1, r.Width, 1));
        AppIconDraw.Draw(dc, new Rect(12, 8, 16, 16));
        G.Str(dc, "FocusFlow", 36, 8, 12, FontWeights.SemiBold, Theme.Text2);
    }
}

/// <summary>Minimize / maximize-restore / close, drawn in the theme colours.</summary>
internal sealed class CaptionButtons : Ff
{
    private const double W = 46;
    private int _hover = -1, _down = -1;
    public CaptionButtons() { Width = W * 3; Height = TitleStrip.H; }

    private int At(MouseEventArgs e) { var x = e.GetPosition(this).X; int i = (int)(x / W); return i is >= 0 and < 3 ? i : -1; }
    protected override void OnMouseMove(MouseEventArgs e) { int i = At(e); if (i != _hover) { _hover = i; InvalidateVisual(); } }
    protected override void OnMouseLeave(MouseEventArgs e) { _hover = -1; _down = -1; InvalidateVisual(); base.OnMouseLeave(e); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { _down = At(e); CaptureMouse(); InvalidateVisual(); e.Handled = true; }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        int i = At(e); int d = _down; _down = -1; ReleaseMouseCapture(); InvalidateVisual(); e.Handled = true;
        if (i < 0 || i != d) return;
        var w = Window.GetWindow(this); if (w == null) return;
        if (i == 0) SystemCommands.MinimizeWindow(w);
        else if (i == 1) { if (w.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(w); else SystemCommands.MaximizeWindow(w); }
        else SystemCommands.CloseWindow(w);
    }

    protected override void Paint(DrawingContext dc, Rect r)
    {
        dc.DrawRectangle(G.B(Theme.Sidebar), null, r);
        dc.DrawRectangle(G.B(Theme.Separator), null, new Rect(0, r.Height - 1, r.Width, 1));
        bool max = Window.GetWindow(this)?.WindowState == WindowState.Maximized;
        for (int i = 0; i < 3; i++)
        {
            var cell = new Rect(i * W, 0, W, r.Height - 1);
            bool close = i == 2;
            if (_hover == i) dc.DrawRectangle(G.B(close ? Rgba.FromRgb(0xE81123) : Theme.Hover), null, cell);
            var c = close && _hover == i ? Rgba.White : Theme.Text;
            var pen = G.P(c, 1);
            double cx = Math.Floor(cell.X + W / 2) + 0.5, cy = Math.Floor(cell.Height / 2) + 0.5;
            if (i == 0) dc.DrawLine(pen, new Point(cx - 5, cy), new Point(cx + 5, cy));
            else if (i == 1 && !max) dc.DrawRectangle(null, pen, new Rect(cx - 5, cy - 5, 10, 10));
            else if (i == 1)
            {
                dc.DrawRectangle(null, pen, new Rect(cx - 5, cy - 2, 8, 8));
                dc.DrawLine(pen, new Point(cx - 2, cy - 2), new Point(cx - 2, cy - 5)); dc.DrawLine(pen, new Point(cx - 2, cy - 5), new Point(cx + 5, cy - 5));
                dc.DrawLine(pen, new Point(cx + 5, cy - 5), new Point(cx + 5, cy + 2)); dc.DrawLine(pen, new Point(cx + 5, cy + 2), new Point(cx + 3, cy + 2));
            }
            else { dc.DrawLine(pen, new Point(cx - 5, cy - 5), new Point(cx + 5, cy + 5)); dc.DrawLine(pen, new Point(cx + 5, cy - 5), new Point(cx - 5, cy + 5)); }
        }
    }
}
