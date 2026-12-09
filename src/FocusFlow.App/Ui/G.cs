using System.Globalization;
using System.Windows;
using System.Windows.Media;
using FocusFlow.Ui;

namespace FocusFlow.App.Ui;

/// <summary>Drawing helpers shared by every custom-painted control (cached, frozen resources).</summary>
internal static class G
{
    private static readonly Dictionary<string, Typeface> Faces = new();
    private static readonly Dictionary<(int, double), Pen> Pens = new();
    private static readonly Dictionary<string, Geometry> Geos = new();
    public static double Dpi = 1.0;

    public static Brush B(Rgba c) => WpfTheme.Brush(c);
    public static Color C(Rgba c) => WpfTheme.ToColor(c);

    public static Pen P(Rgba c, double w = 1, bool round = false)
    {
        var key = (c.Argb, w + (round ? 1000 : 0));
        if (Pens.TryGetValue(key, out var p)) return p;
        p = new Pen(B(c), w);
        if (round) { p.StartLineCap = PenLineCap.Round; p.EndLineCap = PenLineCap.Round; p.LineJoin = PenLineJoin.Round; }
        p.Freeze();
        Pens[key] = p;
        return p;
    }

    public static void ClearCaches() { Pens.Clear(); WpfTheme.ClearBrushCache(); }

    public static Typeface Face(FontWeight w, bool italic = false)
    {
        string k = Theme.Family + w.ToOpenTypeWeight() + italic;
        if (!Faces.TryGetValue(k, out var f))
            Faces[k] = f = new Typeface(new FontFamily(Theme.Family), italic ? FontStyles.Italic : FontStyles.Normal, w, FontStretches.Normal);
        return f;
    }

    public static FormattedText Text(string s, double size, FontWeight w, Rgba color, double maxW = double.PositiveInfinity, TextAlignment align = TextAlignment.Left)
    {
        var ft = new FormattedText(s ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face(w), size, B(color), Dpi)
        { TextAlignment = align, MaxTextWidth = double.IsInfinity(maxW) ? 0 : Math.Max(1, maxW), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        if (double.IsInfinity(maxW)) { ft.MaxTextWidth = 100000; ft.Trimming = TextTrimming.None; }
        return ft;
    }

    public static double Measure(string s, double size, FontWeight w) => Text(s, size, w, Rgba.Black).WidthIncludingTrailingWhitespace;

    /// <summary>Draws text with its top-left at (x, y).</summary>
    public static void Str(DrawingContext dc, string s, double x, double y, double size, FontWeight w, Rgba c, double maxW = double.PositiveInfinity)
        => dc.DrawText(Text(s, size, w, c, maxW), new Point(x, y));

    /// <summary>Draws text with its baseline at y (Java drawString convention).</summary>
    public static double Base(DrawingContext dc, string s, double x, double baseline, double size, FontWeight w, Rgba c, double maxW = double.PositiveInfinity)
    {
        var ft = Text(s, size, w, c, maxW);
        dc.DrawText(ft, new Point(x, baseline - ft.Baseline));
        return ft.WidthIncludingTrailingWhitespace;
    }

    /// <summary>Pill label (Gfx.pill): returns its width.</summary>
    public static double Pill(DrawingContext dc, double x, double y, string text, Rgba bg, Rgba fg, double size = 11)
    {
        double w = Measure(text, size, FontWeights.SemiBold) + 16;
        Rr(dc, new Rect(x, y, w, 20), 10, bg);
        StrIn(dc, text, new Rect(x, y, w, 20), size, FontWeights.SemiBold, fg, TextAlignment.Center);
        return w;
    }

    /// <summary>Draws text vertically centred in a box, left / centre / right aligned.</summary>
    public static void StrIn(DrawingContext dc, string s, Rect box, double size, FontWeight w, Rgba c, TextAlignment align = TextAlignment.Left)
    {
        var ft = Text(s, size, w, c, box.Width, align);
        dc.DrawText(ft, new Point(box.X, box.Y + (box.Height - ft.Height) / 2));
    }

    public static void Rr(DrawingContext dc, Rect r, double radius, Rgba? fill, Rgba? stroke = null, double sw = 1)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        double rad = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        dc.DrawRoundedRectangle(fill == null ? null : B(fill.Value), stroke == null ? null : P(stroke.Value, sw), r, rad, rad);
    }

    /// <summary>Soft shadow approximated by stacked translucent rounded rectangles (no blur effect, cheap on old GPUs).</summary>
    public static void Shadow(DrawingContext dc, Rect r, double radius, int spread = 8, int alpha = 40, double dy = 4)
    {
        for (int i = spread; i >= 1; i--)
        {
            double a = alpha * Math.Pow(1.0 - i / (double)(spread + 1), 2) / spread * 2.2;
            var rr = new Rect(r.X - i, r.Y - i + dy, r.Width + 2 * i, r.Height + 2 * i);
            Rr(dc, rr, radius + i, Rgba.Of(0, 0, 0, (int)Math.Max(0, Math.Min(255, a))));
        }
    }

    // ----------------------------------------------------------------- icons

    private static readonly Dictionary<string, string> IconPaths = new()
    {
        ["plus"] = "M12,5 L12,19 M5,12 L19,12",
        ["check"] = "M5,12.5 L10,17.5 L19,7.5",
        ["x"] = "M6,6 L18,18 M18,6 L6,18",
        ["left"] = "M14.5,6 L8.5,12 L14.5,18",
        ["right"] = "M9.5,6 L15.5,12 L9.5,18",
        ["down"] = "M6,9.5 L12,15.5 L18,9.5",
        ["dashboard"] = "M4,4 L10.5,4 L10.5,10.5 L4,10.5 Z M13.5,4 L20,4 L20,10.5 L13.5,10.5 Z M4,13.5 L10.5,13.5 L10.5,20 L4,20 Z M13.5,13.5 L20,13.5 L20,20 L13.5,20 Z",
        ["calendar"] = "M4,6.5 Q4,5 5.5,5 L18.5,5 Q20,5 20,6.5 L20,18.5 Q20,20 18.5,20 L5.5,20 Q4,20 4,18.5 Z M4,10 L20,10 M8,3 L8,7 M16,3 L16,7",
        ["tasks"] = "M9,6 L20,6 M9,12 L20,12 M9,18 L20,18 M4,6 L5,6 M4,12 L5,12 M4,18 L5,18",
        ["focus"] = "M12,3 A9,9 0 1 1 11.99,3 Z M12,9 A3,3 0 1 1 11.99,9 Z",
        ["analytics"] = "M6,20 L6,11 M12,20 L12,5 M18,20 L18,14",
        ["settings"] = "M4,8 L20,8 M4,16 L20,16 M9,5.5 L9,10.5 M15,13.5 L15,18.5",
        ["sun"] = "M12,8 A4,4 0 1 1 11.99,8 Z M12,2.5 L12,4.5 M12,19.5 L12,21.5 M2.5,12 L4.5,12 M19.5,12 L21.5,12 M5.3,5.3 L6.7,6.7 M17.3,17.3 L18.7,18.7 M5.3,18.7 L6.7,17.3 M17.3,6.7 L18.7,5.3",
        ["moon"] = "M20,14.5 A8.5,8.5 0 1 1 9.5,4 A6.5,6.5 0 0 0 20,14.5 Z",
        ["sidebar"] = "M4,6 Q4,5 5,5 L19,5 Q20,5 20,6 L20,18 Q20,19 19,19 L5,19 Q4,19 4,18 Z M9.5,5 L9.5,19",
        ["play"] = "M8,5.5 L18.5,12 L8,18.5 Z",
        ["pause"] = "M8.5,5.5 L8.5,18.5 M15.5,5.5 L15.5,18.5",
        ["stop"] = "M7,7 L17,7 L17,17 L7,17 Z",
        ["reset"] = "M5,12 A7,7 0 1 0 8,6.3 M5,4.5 L5,8.5 L9,8.5",
        ["warning"] = "M12,4 L21,19.5 L3,19.5 Z M12,10 L12,14.5 M12,16.8 L12,17.2",
        ["flame"] = "M12,3 Q16.5,8 16.5,13 A4.5,4.5 0 0 1 7.5,13 Q7.5,11 9,9.5 Q9.5,11.5 11,11.5 Q11,7 12,3 Z",
        ["clock"] = "M12,3.5 A8.5,8.5 0 1 1 11.99,3.5 Z M12,7.5 L12,12 L15,14",
        ["search"] = "M10.5,4 A6.5,6.5 0 1 1 10.49,4 Z M15.5,15.5 L20,20",
        ["trash"] = "M5,7 L19,7 M9,7 L9,4.5 L15,4.5 L15,7 M6.5,7 L7.5,19.5 L16.5,19.5 L17.5,7 M10,11 L10,16 M14,11 L14,16",
        ["archive"] = "M4,5 L20,5 L20,9 L4,9 Z M5.5,9 L5.5,19 L18.5,19 L18.5,9 M10,13 L14,13",
        ["repeat"] = "M5,11 L5,9 Q5,7 7,7 L18,7 M15,4 L18,7 L15,10 M19,13 L19,15 Q19,17 17,17 L6,17 M9,20 L6,17 L9,14",
        ["more"] = "M6,12 L6.1,12 M12,12 L12.1,12 M18,12 L18.1,12",
        ["edit"] = "M5,19 L5.8,15.2 L16,5 L19,8 L8.8,18.2 Z M14,7 L17,10",
        ["bell"] = "M6,16 Q7,14.5 7,11 A5,5 0 0 1 17,11 Q17,14.5 18,16 Z M10,19 Q12,21 14,19",
        ["help"] = "M12,3.5 A8.5,8.5 0 1 1 11.99,3.5 Z M9.5,9.5 Q9.5,7.5 12,7.5 Q14.5,7.5 14.5,9.5 Q14.5,11 12,12 L12,13.5 M12,16 L12,16.3",
        ["flag"] = "M6,20 L6,4 M6,5 L17,5 L14.5,8.5 L17,12 L6,12",
    };

    public static Geometry Icon(string name)
    {
        if (Geos.TryGetValue(name, out var g)) return g;
        g = Geometry.Parse(IconPaths.TryGetValue(name, out var d) ? d : IconPaths["x"]);
        g.Freeze();
        Geos[name] = g;
        return g;
    }

    /// <summary>Draws a 24x24 line icon scaled into <paramref name="box"/>.</summary>
    public static void DrawIcon(DrawingContext dc, string name, Rect box, Rgba color, double stroke = 1.7, bool fill = false)
    {
        double s = Math.Min(box.Width, box.Height) / 24.0;
        double ox = box.X + (box.Width - 24 * s) / 2, oy = box.Y + (box.Height - 24 * s) / 2;
        dc.PushTransform(new TranslateTransform(ox, oy));
        dc.PushTransform(new ScaleTransform(s, s));
        dc.DrawGeometry(fill ? B(color) : null, P(color, stroke, round: true), Icon(name));
        dc.Pop(); dc.Pop();
    }
}
