using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace WindowsNotch.UI;

/// <summary>
/// The privacy screen's background: soft glowing "aurora" waves slowly drifting over near-black, in the notch's pink and
/// purple, or in the colours of the album art while music plays. Nothing of your own screen is in it, and no live blur.
/// The waves only move when the owner calls <see cref="Step"/> (a few times a second, on its own tick): they cover the
/// whole screen, so every move redraws all of it; each wave is a cached texture, so that redraw is cheap.
/// </summary>
public sealed class AuroraBackdrop : Grid
{
    public static readonly Color[] Notch =
    {
        Color.FromRgb(0xFF, 0x3F, 0x86), Color.FromRgb(0x7A, 0x6C, 0xFF), Color.FromRgb(0x2F, 0x8C, 0xFF), Color.FromRgb(0xB4, 0x3C, 0xFF),
    };

    // where each wave starts (fractions of the screen), how big, how far it wanders, how fast (seconds per sway)
    private static readonly (double x, double y, double size, double dx, double dy, double secs)[] Blobs =
    {
        (0.18, 0.22, 0.95, 0.07, 0.05, 41),
        (0.80, 0.30, 0.85, -0.06, 0.06, 47),
        (0.55, 0.85, 1.05, 0.06, -0.05, 53),
        (0.10, 0.90, 0.70, 0.05, -0.04, 37),
    };

    private readonly Canvas _canvas = new() { IsHitTestVisible = false };
    private readonly List<(Ellipse e, GradientStop core, GradientStop mid, GradientStop edge, ScaleTransform scale, TranslateTransform move, int i)> _blobs = new();
    private readonly double[,] _now = new double[4, 3], _target = new double[4, 3];

    /// <param name="dim">extra darkness on top (0..1): the other monitors are plainer than the main one</param>
    public AuroraBackdrop(double dim = 0)
    {
        Background = new SolidColorBrush(Color.FromRgb(0x07, 0x06, 0x0C));
        ClipToBounds = true;
        IsHitTestVisible = false;
        Children.Add(_canvas);
        SetPalette(Notch, _now);
        SetPalette(Notch, _target);
        for (int i = 0; i < Blobs.Length; i++)
        {
            var c = Notch[i];
            var core = new GradientStop(WithA(c, 0x9A), 0);
            var mid = new GradientStop(WithA(c, 0x38), 0.45);
            var edge = new GradientStop(WithA(c, 0), 1);
            var scale = new ScaleTransform(1, 0.62);
            var move = new TranslateTransform();
            var e = new Ellipse
            {
                Fill = new RadialGradientBrush { GradientStops = { core, mid, edge } },
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new TransformGroup { Children = { scale, move } },
                // painted once into a small texture (they're soft, a quarter size looks the same) that the graphics card
                // just slides around: moving it doesn't repaint it, so a step costs almost nothing
                CacheMode = new BitmapCache(0.25),
            };
            _canvas.Children.Add(e);
            _blobs.Add((e, core, mid, edge, scale, move, i));
        }
        // keep the middle readable: darker edges, a slightly darker top and bottom
        Children.Add(new Rectangle
        {
            IsHitTestVisible = false,
            CacheMode = new BitmapCache(0.25),
            Fill = new RadialGradientBrush
            {
                RadiusX = 0.75, RadiusY = 0.75,
                GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.35), new GradientStop(Color.FromArgb(0xB0, 0, 0, 0), 1) },
            },
        });
        Children.Add(new Rectangle
        {
            IsHitTestVisible = false,
            CacheMode = new BitmapCache(0.25),
            Fill = new LinearGradientBrush(new GradientStopCollection
            {
                new(Color.FromArgb(0x55, 0, 0, 0), 0), new(Color.FromArgb(0x10, 0, 0, 0), 0.4), new(Color.FromArgb(0x70, 0, 0, 0), 1),
            }, 90),
        });
        if (dim > 0) Children.Add(new Rectangle { IsHitTestVisible = false, Fill = new SolidColorBrush(Color.FromArgb((byte)(dim * 255), 0, 0, 0)) });
        SizeChanged += (_, _) => { Layout(); Step(_t, 0); };
    }

    private static Color WithA(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    private static void SetPalette(Color[] p, double[,] into)
    {
        for (int i = 0; i < 4; i++) { into[i, 0] = p[i].R; into[i, 1] = p[i].G; into[i, 2] = p[i].B; }
    }

    private void Layout()
    {
        double w = ActualWidth, h = ActualHeight, big = Math.Max(w, h);
        foreach (var b in _blobs)
        {
            var d = Blobs[b.i];
            b.e.Width = b.e.Height = big * d.size;
            Canvas.SetLeft(b.e, w * d.x - b.e.Width / 2);
            Canvas.SetTop(b.e, h * d.y - b.e.Height / 2);
        }
    }

    /// <summary>Fades the waves to the album art's colours, or back to the notch's own with null (0 ms = at once).</summary>
    public void SetColors(Color? accent, int ms = 1800)
    {
        SetPalette(accent is { } c ? FromAccent(c) : Notch, _target);
        if (ms == 0) { Array.Copy(_target, _now, _target.Length); Paint(); }
    }

    private double _t;

    /// <summary>Moves the waves to time <paramref name="t"/> (seconds) and eases the colours <paramref name="dt"/> seconds further.</summary>
    public void Step(double t, double dt = 0.2)
    {
        _t = t;
        foreach (var b in _blobs)
        {
            var d = Blobs[b.i];
            var ph = t * Math.PI * 2 / d.secs;
            b.move.X = ActualWidth * d.dx * Math.Sin(ph);
            b.move.Y = ActualHeight * d.dy * Math.Sin(ph * 0.77 + 1.3);
            var breathe = 1 + 0.1 * Math.Sin(ph * 0.61 + b.i);
            b.scale.ScaleX = breathe;
            b.scale.ScaleY = 0.62 * breathe;
        }
        if (dt <= 0) return;
        var moved = false;
        var k = Math.Min(1, dt * 1.6);
        for (int i = 0; i < 4; i++)
            for (int c = 0; c < 3; c++)
            {
                var diff = _target[i, c] - _now[i, c];
                if (Math.Abs(diff) < 0.5) { _now[i, c] = _target[i, c]; continue; }
                _now[i, c] += diff * k;
                moved = true;
            }
        if (moved) Paint();
    }

    private void Paint()
    {
        foreach (var b in _blobs)
        {
            var c = Color.FromRgb((byte)_now[b.i, 0], (byte)_now[b.i, 1], (byte)_now[b.i, 2]);
            b.core.Color = WithA(c, 0x9A); b.mid.Color = WithA(c, 0x38); b.edge.Color = WithA(c, 0);
        }
    }

    /// <summary>Four related colours from one album colour: itself, its neighbours on the colour wheel, a paler one.</summary>
    public static Color[] FromAccent(Color c)
    {
        var (h, s, v) = ToHsv(c);
        s = Math.Max(s, 0.55); v = Math.Max(v, 0.85);   // dull covers still make a glowing sky
        return new[] { FromHsv(h, s, v), FromHsv(h + 32, s, v * 0.9), FromHsv(h - 28, s * 0.9, v), FromHsv(h + 8, s * 0.6, 1) };
    }

    private static (double h, double s, double v) ToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        double h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return ((h + 360) % 360, max == 0 ? 0 : d / max, max);
    }

    private static Color FromHsv(double h, double s, double v)
    {
        h = ((h % 360) + 360) % 360; s = Math.Clamp(s, 0, 1); v = Math.Clamp(v, 0, 1);
        double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c;
        var (r, g, b) = h < 60 ? (c, x, 0.0) : h < 120 ? (x, c, 0.0) : h < 180 ? (0.0, c, x) : h < 240 ? (0.0, x, c) : h < 300 ? (x, 0.0, c) : (c, 0.0, x);
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
