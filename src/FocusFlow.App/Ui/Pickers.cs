using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Ui;

/// <summary>Month grid used inside the date popup.</summary>
internal sealed class MonthPicker : Ff
{
    private DateTime _month, _sel; private readonly Action<DateTime> _pick; private DayOfWeek _first;
    private int _hover = -1;
    public MonthPicker(DateTime selected, Action<DateTime> pick)
    {
        _sel = selected.Date; _month = new DateTime(selected.Year, selected.Month, 1); _pick = pick; Width = 280; Height = 300; Cursor = Cursors.Hand;
        _first = Enum.TryParse<DayOfWeek>(Ctx.S.Settings.Get(FocusFlow.Services.SettingKeys.WeekStart, "MONDAY"), true, out var f) ? f : DayOfWeek.Monday;
    }
    private DateTime Start => Time.WeekStart(_month, _first);
    protected override void OnMouseMove(MouseEventArgs e) { int i = Cell(e.GetPosition(this)); if (i != _hover) { _hover = i; InvalidateVisual(); } }
    protected override void OnMouseLeave(MouseEventArgs e) { _hover = -1; base.OnMouseLeave(e); }
    private int Cell(Point p) { if (p.Y < 76 || p.X < 12 || p.X > 268) return -1; int c = (int)((p.X - 12) / 36), r = (int)((p.Y - 76) / 36); return c is < 0 or > 6 || r is < 0 or > 5 ? -1 : r * 7 + c; }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        if (p.Y < 44) { if (p.X < 56) _month = _month.AddMonths(-1); else if (p.X > 224) _month = _month.AddMonths(1); InvalidateVisual(); return; }
        int i = Cell(p); if (i >= 0) _pick(Start.AddDays(i));
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Shadow(dc, r, 14, 10, 70, 5); G.Rr(dc, r, 14, Theme.Dark ? Rgba.Mix(Theme.Surface, Theme.Text, 0.06) : Theme.Surface, Theme.Separator, 1);
        G.DrawIcon(dc, "left", new Rect(14, 14, 20, 20), Theme.Text2); G.DrawIcon(dc, "right", new Rect(r.Width - 34, 14, 20, 20), Theme.Text2);
        G.StrIn(dc, _month.ToString("MMMM yyyy", CultureInfo.InvariantCulture), new Rect(0, 10, r.Width, 28), 15, FontWeights.SemiBold, Theme.Text, TextAlignment.Center);
        var s = Start;
        for (int c = 0; c < 7; c++) G.StrIn(dc, s.AddDays(c).ToString("ddd", CultureInfo.InvariantCulture)[..2], new Rect(12 + c * 36, 48, 36, 22), 11, FontWeights.SemiBold, Theme.Text3, TextAlignment.Center);
        for (int i = 0; i < 42; i++)
        {
            var d = s.AddDays(i); var cell = new Rect(12 + (i % 7) * 36 + 2, 76 + (i / 7) * 36 + 2, 32, 32);
            bool sel = d == _sel, today = d == Time.Today(), other = d.Month != _month.Month;
            if (sel) G.Rr(dc, cell, 16, Theme.Accent);
            else if (i == _hover) G.Rr(dc, cell, 16, Theme.Hover);
            else if (today) G.Rr(dc, cell, 16, null, Theme.Accent, 1.5);
            G.StrIn(dc, d.Day.ToString(), cell, 13, sel || today ? FontWeights.SemiBold : FontWeights.Normal, sel ? Theme.OnAccent : other ? Theme.Text3 : Theme.Text, TextAlignment.Center);
        }
    }
}

/// <summary>Date input: shows "Thu, 5 Nov 2026" and opens a month popup.</summary>
internal sealed class DateField : Ff
{
    public DateTime Value; public Action<DateTime>? Changed;
    public DateField(DateTime v, Action<DateTime>? changed = null) { Value = v.Date; Changed = changed; Height = 36; MinWidth = 150; Cursor = Cursors.Hand; }
    public void Set(DateTime d) { Value = d.Date; InvalidateVisual(); }
    protected override Size MeasureOverride(Size a) => new(Math.Max(MinWidth, G.Measure(Time.DateMed(Value), 13, FontWeights.Normal) + 52), 36);
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var pop = new Popup { StaysOpen = false, AllowsTransparency = true, PlacementTarget = this, Placement = PlacementMode.Bottom, VerticalOffset = 4 };
        pop.Child = new Border { Padding = new Thickness(14), Child = new MonthPicker(Value, d => { pop.IsOpen = false; Value = d; InvalidateVisual(); Changed?.Invoke(d); }) };
        pop.IsOpen = true;
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Rr(dc, r, 10, Rgba.Mix(Theme.SurfaceAlt, Theme.Text, 0.04 * Hover.Value), Theme.Separator, 1);
        G.StrIn(dc, Time.DateMed(Value), new Rect(12, 0, r.Width - 40, r.Height), 13, FontWeights.Normal, Theme.Text);
        G.DrawIcon(dc, "calendar", new Rect(r.Width - 30, 9, 18, 18), Theme.Text3, 1.6);
    }
}

/// <summary>Time input: shows "9:30 AM" and opens a scrollable list in 15-minute steps (any minute can be kept when set from code).</summary>
internal sealed class TimeField : Ff
{
    public TimeSpan Value; public Action<TimeSpan>? Changed;
    public TimeField(TimeSpan v, Action<TimeSpan>? changed = null) { Value = v; Changed = changed; Height = 36; Width = 120; Cursor = Cursors.Hand; }
    public void Set(TimeSpan t) { Value = t; InvalidateVisual(); }
    private string Txt => Time.TimeText(DateTime.Today + Value);
    private sealed class TimeList : Ff
    {
        private readonly Action<TimeSpan> _pick; private readonly TimeSpan _cur; private int _hover = -1;
        public TimeList(TimeSpan cur, Action<TimeSpan> pick) { _cur = cur; _pick = pick; Width = 130; Height = 96 * 32 + 8; Cursor = Cursors.Hand; }
        protected override void OnMouseMove(MouseEventArgs e) { int i = (int)((e.GetPosition(this).Y - 4) / 32); if (i != _hover) { _hover = i; InvalidateVisual(); } }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { int i = (int)((e.GetPosition(this).Y - 4) / 32); if (i is >= 0 and < 96) _pick(TimeSpan.FromMinutes(i * 15)); }
        protected override void Paint(DrawingContext dc, Rect r)
        {
            dc.DrawRectangle(G.B(Theme.Dark ? Rgba.Mix(Theme.Surface, Theme.Text, 0.06) : Theme.Surface), null, r);
            for (int i = 0; i < 96; i++)
            {
                var t = TimeSpan.FromMinutes(i * 15); var cell = new Rect(6, 4 + i * 32, r.Width - 12, 30); bool sel = t == _cur;
                if (sel) G.Rr(dc, cell, 8, Theme.Accent); else if (i == _hover) G.Rr(dc, cell, 8, Theme.Hover);
                G.StrIn(dc, Time.TimeText(DateTime.Today + t), cell, 13, sel ? FontWeights.SemiBold : FontWeights.Normal, sel ? Theme.OnAccent : Theme.Text, TextAlignment.Center);
            }
        }
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var pop = new Popup { StaysOpen = false, AllowsTransparency = true, PlacementTarget = this, Placement = PlacementMode.Bottom, VerticalOffset = 4 };
        var list = new TimeList(Value, t => { pop.IsOpen = false; Value = t; InvalidateVisual(); Changed?.Invoke(t); });
        var sv = new ScrollViewer { Content = list, Height = 260, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        pop.Child = new Border { Padding = new Thickness(10), Child = new Border { Child = sv, CornerRadius = new CornerRadius(14), ClipToBounds = true } };
        pop.IsOpen = true;
        int idx = (int)Math.Round(Value.TotalMinutes / 15); sv.Loaded += (_, _) => sv.ScrollToVerticalOffset(Math.Max(0, idx * 32 - 100));
    }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Rr(dc, r, 10, Rgba.Mix(Theme.SurfaceAlt, Theme.Text, 0.04 * Hover.Value), Theme.Separator, 1);
        G.StrIn(dc, Txt, new Rect(12, 0, r.Width - 36, r.Height), 13, FontWeights.Normal, Theme.Text);
        G.DrawIcon(dc, "clock", new Rect(r.Width - 28, 9, 18, 18), Theme.Text3, 1.6);
    }
}

/// <summary>Single-line text input drawn like the original (rounded, accent border when focused). Wraps a borderless TextBox.</summary>
internal sealed class Field : Grid
{
    public readonly TextBox Box = new();
    private readonly string _placeholder; private bool _focus;
    public Field(string placeholder = "", double height = 36, bool multiline = false)
    {
        _placeholder = placeholder; Height = height;
        Box.BorderThickness = new Thickness(0); Box.Background = Brushes.Transparent; Box.Foreground = G.B(Theme.Text); Box.CaretBrush = G.B(Theme.Accent);
        Box.FontFamily = new FontFamily(Theme.Family); Box.FontSize = 13.5; Box.VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center;
        Box.Margin = new Thickness(12, multiline ? 8 : 0, 12, multiline ? 8 : 0); Box.SelectionBrush = G.B(Theme.Accent.WithAlpha(0.35)); Box.FocusVisualStyle = null;
        if (multiline) { Box.AcceptsReturn = true; Box.TextWrapping = TextWrapping.Wrap; Box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
        Box.GotKeyboardFocus += (_, _) => { _focus = true; InvalidateVisual(); }; Box.LostKeyboardFocus += (_, _) => { _focus = false; InvalidateVisual(); };
        Box.TextChanged += (_, _) => { InvalidateVisual(); TextChanged?.Invoke(); };
        Children.Add(Box);
    }
    public event Action? TextChanged;
    public string Text { get => Box.Text; set => Box.Text = value; }
    protected override void OnRender(DrawingContext dc)
    {
        G.Dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var r = new Rect(0, 0, ActualWidth, ActualHeight);
        Box.Foreground = G.B(Theme.Text); Box.CaretBrush = G.B(Theme.Accent);
        G.Rr(dc, r, 10, Theme.SurfaceAlt, _focus ? Theme.Accent : Theme.Separator, _focus ? 1.5 : 1);
        if (Box.Text.Length == 0 && _placeholder.Length > 0) G.Str(dc, _placeholder, 12, Box.VerticalContentAlignment == VerticalAlignment.Top ? 9 : (r.Height - 18) / 2, 13.5, FontWeights.Normal, Theme.Text3);
    }
}
