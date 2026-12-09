using System.Windows.Media;
using FocusFlow.Ui;

namespace FocusFlow.App.Ui;

/// <summary>Maps the platform-neutral Theme to frozen WPF brushes/pens/typefaces. Frozen objects are cheap and thread-safe.</summary>
internal static class WpfTheme
{
    private static readonly Dictionary<int, SolidColorBrush> Brushes = new();

    public static Color ToColor(Rgba c) => Color.FromArgb(c.A, c.R, c.G, c.B);

    public static SolidColorBrush Brush(Rgba c)
    {
        if (Brushes.TryGetValue(c.Argb, out var b)) return b;
        b = new SolidColorBrush(ToColor(c));
        b.Freeze();
        Brushes[c.Argb] = b;
        return b;
    }

    /// <summary>Call after a theme change so dead colours do not accumulate.</summary>
    public static void ClearBrushCache() => Brushes.Clear();

    /// <summary>First installed family of the original chain: SF Pro Display, SF Pro Text, Segoe UI, Arial.</summary>
    public static string ResolveFamily()
    {
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Fonts.SystemFontFamilies) installed.Add(f.Source);
        foreach (var n in Theme.FontChain) if (installed.Contains(n)) return n;
        return "Segoe UI";
    }
}
