using FocusFlow.Utilities;

namespace FocusFlow.Ui;

/// <summary>Platform-neutral colour (like java.awt.Color). The WPF layer converts it to System.Windows.Media.Color.</summary>
public readonly record struct Rgba(byte R, byte G, byte B, byte A = 255)
{
    public static Rgba FromRgb(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    public static Rgba Of(int r, int g, int b, int a = 255) => new((byte)r, (byte)g, (byte)b, (byte)a);
    public static readonly Rgba White = new(255, 255, 255), Black = new(0, 0, 0);
    public int Argb => (A << 24) | (R << 16) | (G << 8) | B;

    public static Rgba Parse(string hex)
    {
        hex = hex.TrimStart('#');
        return FromRgb(Convert.ToInt32(hex.Length >= 6 ? hex[..6] : hex, 16));
    }

    /// <summary>Gfx.alpha(c, a): same colour with alpha 0..255.</summary>
    public Rgba WithAlpha(int a) => this with { A = (byte)Math.Max(0, Math.Min(255, a)) };
    public Rgba WithAlpha(double a) => WithAlpha((int)Time.JavaRound(a * 255));

    /// <summary>Gfx.mix(a, b, t): linear RGB mix, alpha 255.</summary>
    public static Rgba Mix(Rgba a, Rgba b, double t)
    {
        t = Math.Max(0, Math.Min(1, t));
        return Of((int)Time.JavaRound(a.R + (b.R - a.R) * t), (int)Time.JavaRound(a.G + (b.G - a.G) * t), (int)Time.JavaRound(a.B + (b.B - a.B) * t));
    }

    /// <summary>Readable luminance, as Theme.lum.</summary>
    public double Lum => (0.2126 * R + 0.7152 * G + 0.0722 * B) / 255.0;
}
