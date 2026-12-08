using System.Windows;
using System.Windows.Media;

namespace WindowsNotch.UI;

/// <summary>Paints the realistic sun, shared by the little sky in the pill and the big one on the privacy screen.</summary>
public static class SkyPainter
{
    // ---------------------------------------------------------------- the sun
    // Like the real one: a white-hot core that goes golden at its edge, a soft corona and a wide bloom of light, and
    // faint beams that slowly turn and shimmer. Low in the sky (sunrise, sunset) it grows a little, turns orange-red,
    // and lights the bottom of the pill with a warm glow. Brushes are cached by how low the sun is (11 steps).
    public static Color Mix(Color a, Color b, double k) => Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
    public static Color A(Color c, double a) => Color.FromArgb((byte)(Math.Clamp(a, 0, 1) * 255), c.R, c.G, c.B);
    private static readonly Dictionary<(int, int), Brush[]> SunCache = new();

    /// <summary>[0] core, [1] corona, [2] bloom, [3] beam, [4] horizon glow â€” for a sun this low (0 noon â€¦ 10 horizon) and this bright.</summary>
    public static Brush[] SunBrushes(double low, double dim)
    {
        var key = ((int)Math.Round(low * 10), (int)Math.Round(dim * 10));
        if (SunCache.TryGetValue(key, out var cached)) return cached;
        var k = key.Item1 / 10.0; var d = key.Item2 / 10.0;
        // noon: white-gold; horizon: deep orange
        var hot = Mix(Color.FromRgb(0xFF, 0xFD, 0xF2), Color.FromRgb(0xFF, 0xE2, 0xB0), k);
        var edge = Mix(Color.FromRgb(0xFF, 0xD2, 0x4A), Color.FromRgb(0xFF, 0x7A, 0x2E), k);
        var halo = Mix(Color.FromRgb(0xFF, 0xB8, 0x3F), Color.FromRgb(0xFF, 0x52, 0x2E), k);
        Brush[] b =
        {
            new RadialGradientBrush { GradientOrigin = new Point(0.42, 0.4), GradientStops = { new GradientStop(A(hot, d), 0), new GradientStop(A(Mix(hot, edge, 0.5), d), 0.62), new GradientStop(A(edge, d), 0.9), new GradientStop(A(edge, 0.6 * d), 1) } },
            new RadialGradientBrush { GradientStops = { new GradientStop(A(Mix(hot, halo, 0.4), 0.75 * d), 0), new GradientStop(A(halo, 0.42 * d), 0.35), new GradientStop(A(halo, 0.12 * d), 0.7), new GradientStop(A(halo, 0), 1) } },
            new RadialGradientBrush { GradientStops = { new GradientStop(A(halo, 0.16 * d), 0), new GradientStop(A(halo, 0.05 * d), 0.6), new GradientStop(A(halo, 0), 1) } },
            new LinearGradientBrush { StartPoint = new Point(0, 0.5), EndPoint = new Point(1, 0.5), GradientStops = { new GradientStop(A(Mix(hot, halo, 0.3), 0.32 * d), 0), new GradientStop(A(halo, 0), 1) } },
            new RadialGradientBrush { GradientStops = { new GradientStop(A(Mix(halo, Color.FromRgb(0xFF, 0x3F, 0x86), 0.25), 0.4 * d), 0), new GradientStop(A(halo, 0), 1) } },
        };
        foreach (var x in b) x.Freeze();
        SunCache[key] = b;
        return b;
    }

    /// <param name="scale">1 = the pill's little sun; ~9 = the privacy screen's big one</param>
    /// <param name="horizonY">where the horizon is (the warm glow of a low sun sits on it); NaN = the bottom (H)</param>
    public static void DrawSun(DrawingContext dc, double x, double y, double f, double t, double dim, double W, double H, double scale, double horizonY = double.NaN)
    {
        var low = 1 - Math.Sin(Math.Clamp(f, 0, 1) * Math.PI);           // 0 at noon, 1 at the horizon
        var br = SunBrushes(low, dim);
        var size = (1 + 0.18 * low) * scale;                             // a bigger-looking sun near the horizon
        var thick = 1 + (scale - 1) * 0.35;                              // beams get wider, but not as fast as the sun
        var breathe = 1 + 0.05 * Math.Sin(t * 1.7);

        // the sky lights up around a low sun: a warm glow along the bottom of the pill
        var hy = double.IsNaN(horizonY) ? H : horizonY;
        if (low > 0.55) dc.DrawEllipse(br[4], null, new Point(x, hy), W * 0.32 * (low - 0.3), (double.IsNaN(horizonY) ? H * 0.75 : H * 0.22));
        dc.DrawEllipse(br[2], null, new Point(x, y), 26 * size * breathe, 26 * size * breathe);   // wide bloom
        // faint beams, slowly turning and shimmering
        for (int i = 0; i < 12; i++)
        {
            var ang = t * 0.12 + i * Math.PI / 6;
            var len = (i % 2 == 0 ? 15 : 10) * size * (0.85 + 0.15 * Math.Sin(t * 1.3 + i * 1.7));
            dc.PushTransform(new RotateTransform(ang * 180 / Math.PI, x, y));
            var bt = (i % 2 == 0 ? 1.8 : 1.2) * thick;
            dc.DrawRectangle(br[3], null, new Rect(x + 3.5 * size, y - bt / 2, len, bt));
            dc.Pop();
        }
        dc.DrawEllipse(br[1], null, new Point(x, y), 10.5 * size * breathe, 10.5 * size * breathe);   // corona
        dc.DrawEllipse(br[0], null, new Point(x, y), 4.3 * size, 4.3 * size);                          // the disc
    }
}
