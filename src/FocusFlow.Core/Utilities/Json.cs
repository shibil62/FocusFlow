using System.Text;

namespace FocusFlow.Utilities;

/// <summary>Tiny JSON/CSV helpers for export (same output as the Java original).</summary>
public static class Json
{
    public static string Quote(string? s)
    {
        if (s == null) return "null";
        var b = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': b.Append("\\\""); break;
                case '\\': b.Append("\\\\"); break;
                case '\n': b.Append("\\n"); break;
                case '\r': b.Append("\\r"); break;
                case '\t': b.Append("\\t"); break;
                default:
                    if (c < 0x20) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c);
                    break;
            }
        }
        return b.Append('"').ToString();
    }

    public static string Csv(string? s)
    {
        if (s == null) return "";
        if (s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r'))
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        return s;
    }

    /// <summary>java.time.LocalDateTime.toString(): seconds and fraction appear only when non-zero.</summary>
    public static string JavaIso(DateTime t)
    {
        var sb = new StringBuilder(t.ToString("yyyy-MM-dd'T'HH:mm", System.Globalization.CultureInfo.InvariantCulture));
        long nanos = (t.Ticks % TimeSpan.TicksPerSecond) * 100;
        if (t.Second > 0 || nanos > 0)
        {
            sb.Append(':').Append(t.Second.ToString("00"));
            if (nanos > 0)
            {
                if (nanos % 1_000_000 == 0) sb.Append('.').Append((nanos / 1_000_000).ToString("000"));
                else if (nanos % 1_000 == 0) sb.Append('.').Append((nanos / 1_000).ToString("000000"));
                else sb.Append('.').Append(nanos.ToString("000000000"));
            }
        }
        return sb.ToString();
    }
}
