using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using FocusFlow.Animation;
using FocusFlow.App.Ui;
using FocusFlow.Models;
using FocusFlow.Services;
using FocusFlow.Ui;
using FocusFlow.Utilities;

namespace FocusFlow.App.Pages;

/// <summary>A screen. Subscribes to service changes while shown (Attach) and releases everything when hidden (Detach).</summary>
internal abstract class Page : Grid
{
    private readonly List<(Notifier N, Action A)> _subs = new();
    protected Page() { Margin = new Thickness(0); }

    protected void Watch(Notifier n) { Action a = Refresh; n.AddListener(a); _subs.Add((n, a)); }
    protected virtual void Subscribe() { Watch(Ctx.S.Tasks); Watch(Ctx.S.Categories); }
    public virtual void Attach() { Subscribe(); Refresh(); }
    public virtual void Detach() { foreach (var (n, a) in _subs) n.RemoveListener(a); _subs.Clear(); Children.Clear(); }
    public abstract void Refresh();

    [DllImport("kernel32.dll")] private static extern bool SetProcessWorkingSetSize(IntPtr h, IntPtr min, IntPtr max);
    /// <summary>Returns freed memory to Windows after the window is hidden or minimised.</summary>
    public static void TrimMemory()
    {
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        try { SetProcessWorkingSetSize(System.Diagnostics.Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1)); } catch { }
    }

    // ---- shared UI builders

    private static ResourceDictionary? _scrollRes;
    public static ScrollViewer Scroll(UIElement content)
    {
        _scrollRes ??= (ResourceDictionary)XamlReader.Parse(ScrollXaml);
        var sv = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, CanContentScroll = false };
        sv.Resources.MergedDictionaries.Add(_scrollRes);
        return sv;
    }
    private const string ScrollXaml = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
<Style TargetType='ScrollBar'><Setter Property='Width' Value='12'/><Setter Property='Background' Value='Transparent'/>
<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'>
<Track x:Name='PART_Track' IsDirectionReversed='True'>
<Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
<Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
<Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border CornerRadius='4' Margin='3,2,3,2' Background='#55808080'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
</Track></Grid></ControlTemplate></Setter.Value></Setter></Style></ResourceDictionary>";

    public static StackPanel VStack(double gap = 0) => new() { Orientation = Orientation.Vertical };
    public static FrameworkElement Gap(double h) => new Spacer(1, h);
    public static FrameworkElement Pad(FrameworkElement e, double l, double t, double r, double b) { e.Margin = new Thickness(l, t, r, b); return e; }
}

/// <summary>Small rounded label (category / priority / status chips).</summary>
internal sealed class Chip : Ff
{
    public string Text; public Rgba Fg, Bg;
    public Chip(string text, Rgba fg, Rgba bg) { Text = text; Fg = fg; Bg = bg; IsHitTestVisible = false; VerticalAlignment = VerticalAlignment.Center; }
    protected override Size MeasureOverride(Size a) => new(Math.Ceiling(G.Measure(Text, 11, FontWeights.SemiBold) + 16), 20);
    protected override void Paint(DrawingContext dc, Rect r) { G.Rr(dc, r, 10, Bg); G.StrIn(dc, Text, r, 11, FontWeights.SemiBold, Fg, TextAlignment.Center); }
}

/// <summary>Custom context menu (no stock Windows menu): rounded surface, hover rows, optional danger items.</summary>
internal sealed class PopMenu : Ff
{
    public sealed record Item(string Label, Action Run, bool Danger = false, bool Separator = false);
    private readonly List<Item> _items; private int _hover = -1; private readonly Action _close;
    public PopMenu(List<Item> items, Action close) { _items = items; _close = close; Cursor = Cursors.Hand; Width = 190; Height = items.Sum(i => i.Separator ? 9 : 34) + 12; }
    public static void Show(UIElement anchor, List<Item> items, Point? at = null)
    {
        var pop = new Popup { StaysOpen = false, AllowsTransparency = true, PlacementTarget = anchor, Placement = PlacementMode.RelativePoint, HorizontalOffset = at?.X ?? 0, VerticalOffset = at?.Y ?? 0, PopupAnimation = PopupAnimation.None };
        var m = new PopMenu(items, () => pop.IsOpen = false);
        pop.Child = new Border { Padding = new Thickness(12), Child = m };
        pop.IsOpen = true;
    }
    private int At(double y) { double t = 6; for (int i = 0; i < _items.Count; i++) { double h = _items[i].Separator ? 9 : 34; if (y >= t && y < t + h) return i; t += h; } return -1; }
    protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.GetPosition(this).Y); if (h != _hover) { _hover = h; InvalidateVisual(); } }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { int h = At(e.GetPosition(this).Y); if (h >= 0 && !_items[h].Separator) { _close(); _items[h].Run(); } }
    protected override void Paint(DrawingContext dc, Rect r)
    {
        G.Shadow(dc, r, 12, 10, 70, 5);
        G.Rr(dc, r, 12, Theme.Dark ? Rgba.Mix(Theme.Surface, Theme.Text, 0.06) : Theme.Surface, Theme.Separator, 1);
        double y = 6;
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            if (it.Separator) { dc.DrawRectangle(G.B(Theme.Separator), null, new Rect(12, y + 4, r.Width - 24, 1)); y += 9; continue; }
            if (i == _hover) G.Rr(dc, new Rect(6, y, r.Width - 12, 32), 8, Theme.Hover);
            G.StrIn(dc, it.Label, new Rect(16, y, r.Width - 32, 32), 13, FontWeights.Normal, it.Danger ? Theme.Danger : Theme.Text);
            y += 34;
        }
    }
}
