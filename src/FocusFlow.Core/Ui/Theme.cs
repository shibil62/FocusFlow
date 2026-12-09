using FocusFlow.Models;
using FocusFlow.Services;

namespace FocusFlow.Ui;

public sealed record Palette(string Name, Rgba Bg, Rgba Text, Rgba Text2, Rgba Accent);

/// <summary>Colour sets shared by the desktop widget and the app theme (WidgetPalette).</summary>
public static class WidgetPalettes
{
    public const string MatchApp = "Match app";
    private static Palette P(string n, int bg, int t, int t2, int a) => new(n, Rgba.FromRgb(bg), Rgba.FromRgb(t), Rgba.FromRgb(t2), Rgba.FromRgb(a));
    private static readonly Palette[] Fixed_ =
    {
        P("Midnight", 0x000000, 0xFFFFFF, 0x8E8E93, 0xFF453A), P("Ocean", 0x0B1A2B, 0xEAF4FF, 0x7F9BB8, 0x3DB9FF),
        P("Forest", 0x0D1F17, 0xE9F7EF, 0x78A28B, 0x34D399),   P("Sunset", 0x2A1320, 0xFFF1E8, 0xC99AA6, 0xFF8A4C),
        P("Violet", 0x1C1433, 0xF3EEFF, 0x9C8FC4, 0xA78BFA),   P("Paper", 0xFFFFFF, 0x1D1D1F, 0x8E8E93, 0xFF3B30),
        P("Sky", 0xEAF3FF, 0x0B2545, 0x6B88AA, 0x0A84FF),      P("Blush", 0xFFF1F4, 0x3A1F29, 0xA07C88, 0xFF375F)
    };
    public static List<string> Names() { var n = Fixed_.Select(p => p.Name).ToList(); n.Add(MatchApp); return n; }
    /// <summary>A fixed palette by name, or null for "Match app" and unknown names.</summary>
    public static Palette? Fixed(string? name) => name == null ? null : Fixed_.FirstOrDefault(p => p.Name == name);
    public static Palette Get(string name)
    {
        if (name == MatchApp) return new Palette(MatchApp, Theme.Surface, Theme.Text, Theme.Text2, Theme.Accent);
        return Fixed_.FirstOrDefault(p => p.Name == name) ?? Fixed_[0];
    }
}

/// <summary>
/// Colours and the light/dark switch, ported from Theme.java (every value verified against the Java original).
/// Custom controls read these static fields at render time, so a theme change only needs a redraw.
/// </summary>
public static class Theme
{
    public static bool Dark;
    public static Rgba Bg, Surface, SurfaceAlt, Text, Text2, Text3, Separator, Accent, Sidebar, Hover;
    public static Rgba Danger, Success, Warning, Yellow;
    /// <summary>Resolved by the WPF layer from the chain below (first installed family wins).</summary>
    public static string Family = "Segoe UI";
    public static readonly string[] FontChain = { "SF Pro Display", "SF Pro Text", "Segoe UI", "Arial" };

    public static readonly string[] AccentNames = { "Blue", "Purple", "Pink", "Red", "Orange", "Green", "Teal", "Graphite" };
    private static readonly int[][] AccentRgb =
    {
        new[]{0x007AFF,0x0A84FF}, new[]{0x7D4DEB,0x9B7BFF}, new[]{0xE8398F,0xFF4FA3}, new[]{0xE5352B,0xFF5A4F},
        new[]{0xF08200,0xFF9F0A}, new[]{0x24A148,0x30D158}, new[]{0x00A5A8,0x2ED1D4}, new[]{0x5F6368,0x9AA0A6}
    };
    public static string AccentName = "Blue";
    /// <summary>Name of the colour theme ("Midnight", "Ocean"...), or "" for the classic light/dark look.</summary>
    public static string PaletteName = "";
    public static Rgba OnAccent = Rgba.White;
    public static Rgba Accent2 = Rgba.FromRgb(0x5E5CE6), Accent3 = Rgba.FromRgb(0x40C8E0);
    /// <summary>App icon gradient. Null means the original blue icon.</summary>
    public static Rgba? IconA, IconB;

    public static Rgba AccentColor(string name, bool darkMode)
    {
        for (int i = 0; i < AccentNames.Length; i++) if (AccentNames[i] == name) return Rgba.FromRgb(AccentRgb[i][darkMode ? 1 : 0]);
        return Rgba.FromRgb(AccentRgb[0][darkMode ? 1 : 0]);
    }

    /// <summary>java.awt.Color.RGBtoHSB</summary>
    public static float[] RgbToHsb(int r, int g, int b)
    {
        int cmax = Math.Max(r, Math.Max(g, b)), cmin = Math.Min(r, Math.Min(g, b));
        float brightness = cmax / 255.0f;
        float saturation = cmax != 0 ? (cmax - cmin) / (float)cmax : 0;
        float hue;
        if (saturation == 0) hue = 0;
        else
        {
            float redc = (cmax - r) / (float)(cmax - cmin), greenc = (cmax - g) / (float)(cmax - cmin), bluec = (cmax - b) / (float)(cmax - cmin);
            if (r == cmax) hue = bluec - greenc;
            else if (g == cmax) hue = 2.0f + redc - bluec;
            else hue = 4.0f + greenc - redc;
            hue /= 6.0f;
            if (hue < 0) hue += 1.0f;
        }
        return new[] { hue, saturation, brightness };
    }

    private static Rgba HueShift(Rgba c, float dh, float sMin, float bMin)
    {
        var h = RgbToHsb(c.R, c.G, c.B);
        float hue = (h[0] + dh + 1f) % 1f;
        var (r, g, b) = TaskService.HsbToRgb(hue, Math.Max(sMin, Math.Min(0.85f, h[1])), Math.Max(bMin, h[2]));
        return Rgba.Of(r, g, b);
    }

    /// <summary>Changes whenever the icon would look different, so cached icons can be rebuilt.</summary>
    public static string IconKey() => IconA == null ? "default" : IconA.Value.Argb + "/" + IconB!.Value.Argb;

    public static void Apply(bool d)
    {
        var pal = WidgetPalettes.Fixed(PaletteName);
        if (pal != null) PaletteColors(pal); else ClassicColors(d);
        OnAccent = Accent.Lum > 0.6 ? Rgba.FromRgb(0x14141A) : Rgba.White;
        Accent2 = HueShift(Accent, 0.09f, 0.45f, 0.80f);
        Accent3 = HueShift(Accent, -0.06f, 0.45f, 0.80f);
        bool classicBlue = pal == null && AccentName == "Blue";
        if (classicBlue) { IconA = null; IconB = null; }
        else
        {
            IconA = HueShift(Rgba.Mix(Accent, Rgba.White, 0.25), -0.03f, 0.35f, 0.95f);
            IconB = HueShift(Rgba.Mix(Accent, Rgba.Black, 0.30), 0.07f, 0.55f, 0.55f);
        }
    }

    private static void ClassicColors(bool d)
    {
        Dark = d;
        if (d)
        {
            Bg = Rgba.FromRgb(0x0F0F11); Surface = Rgba.FromRgb(0x1C1C1E); SurfaceAlt = Rgba.FromRgb(0x2C2C2E);
            Text = Rgba.FromRgb(0xF5F5F7); Text2 = Rgba.FromRgb(0xA1A1A6); Text3 = Rgba.FromRgb(0x6E6E73);
            Separator = Rgba.Of(255, 255, 255, 28); Sidebar = Rgba.FromRgb(0x161618); Hover = Rgba.Of(255, 255, 255, 16);
        }
        else
        {
            Bg = Rgba.FromRgb(0xF5F5F7); Surface = Rgba.White; SurfaceAlt = Rgba.FromRgb(0xF2F2F7);
            Text = Rgba.FromRgb(0x1D1D1F); Text2 = Rgba.FromRgb(0x6E6E73); Text3 = Rgba.FromRgb(0xA1A1A6);
            Separator = Rgba.Of(0, 0, 0, 24); Sidebar = Rgba.FromRgb(0xEBEBF0); Hover = Rgba.Of(0, 0, 0, 12);
        }
        Accent = AccentColor(AccentName, d);
        StatusColors(d);
    }

    /// <summary>Builds every app colour from one of the widget palettes, so the app and the widget match exactly.</summary>
    private static void PaletteColors(Palette p)
    {
        bool d = p.Bg.Lum < 0.5;
        Dark = d;
        var t = p.Text;
        if (d)
        {
            Bg = p.Bg; Surface = Rgba.Mix(Bg, t, 0.075); SurfaceAlt = Rgba.Mix(Bg, t, 0.14); Sidebar = Rgba.Mix(Bg, t, 0.035);
        }
        else
        {
            Bg = Rgba.Mix(p.Bg, t, 0.06); Surface = Rgba.Mix(p.Bg, Rgba.White, 0.55); SurfaceAlt = Rgba.Mix(p.Bg, t, 0.07); Sidebar = Rgba.Mix(p.Bg, t, 0.10);
        }
        Text = t; Text2 = p.Text2; Text3 = Rgba.Mix(p.Text2, p.Bg, 0.45);
        Separator = Rgba.Of(t.R, t.G, t.B, d ? 30 : 26);
        Hover = Rgba.Of(t.R, t.G, t.B, d ? 18 : 14);
        Accent = p.Accent;
        StatusColors(d);
    }

    private static void StatusColors(bool d)
    {
        if (d) { Danger = Rgba.FromRgb(0xFF453A); Success = Rgba.FromRgb(0x30D158); Warning = Rgba.FromRgb(0xFF9F0A); Yellow = Rgba.FromRgb(0xFFD60A); }
        else { Danger = Rgba.FromRgb(0xFF3B30); Success = Rgba.FromRgb(0x34C759); Warning = Rgba.FromRgb(0xFF9500); Yellow = Rgba.FromRgb(0xFFCC00); }
    }

    public static Rgba UrgencyColor(UrgencyLevel l) => l switch
    {
        UrgencyLevel.Comfortable => Success, UrgencyLevel.Approaching => Yellow, UrgencyLevel.Urgent => Warning,
        UrgencyLevel.Critical => Danger, UrgencyLevel.Overdue => Dark ? Rgba.FromRgb(0xD7263D) : Rgba.FromRgb(0xA4101F),
        UrgencyLevel.Done => Success, _ => Text3
    };

    /// <summary>Colour that drifts continuously green, yellow, orange, red as the urgency score climbs. Null when not applicable.</summary>
    public static Rgba? UrgencyBlend(Urgency u)
    {
        if (u.Level == UrgencyLevel.Overdue) return UrgencyColor(UrgencyLevel.Overdue);
        if (u.Level == UrgencyLevel.None || u.Level == UrgencyLevel.Done) return null;
        Rgba[] stops = { Success, Yellow, Warning, Danger };
        double[] at = { 0, 30, 60, 90 };
        int s = u.Score;
        if (s <= at[0]) return stops[0];
        for (int i = 1; i < at.Length; i++)
            if (s <= at[i]) return Rgba.Mix(stops[i - 1], stops[i], (s - at[i - 1]) / (at[i] - at[i - 1]));
        return stops[^1];
    }
}
