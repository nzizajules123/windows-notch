using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WindowsNotch.Services;

namespace WindowsNotch.UI;

/// <summary>
/// The big sky on the privacy / standby / break screen: the real weather drawn large (a realistic sun crossing the sky
/// through the day, the moon in its real phase with a starfield at night, drifting clouds, rain with splashes, snow at
/// different depths, wind, fog, thunderstorms with lightning) and, in the holiday season, a string of twinkling
/// Christmas lights across the top, a decorated tree with a glowing star and presents, and a snowbank.
/// The tree and snowbank are drawn once and kept as a picture (they don't move); everything else is redrawn on the
/// owner's tick by calling <see cref="Step"/>.
/// </summary>
public sealed class StandbySky : Grid
{
    /// <summary>What the weather is now (null = no weather: only the holiday scene, if any).</summary>
    public Func<(Sky sky, bool windy, double f, bool night)?>? Weather { get; set; }
    /// <summary>The Christmas scene: lights, tree, snowbank, gentle snow.</summary>
    public bool Christmas { get; set; }
    /// <summary>New Year week: the lights lean gold and white.</summary>
    public bool NewYear { get; set; }

    private sealed class Flake { public double X, Y, Z, Vx, Phase; }
    private sealed class Drop { public double X, Y, Vx, Vy; }
    private sealed class Splash { public double X, Y, Age; }
    private sealed class Streak { public double X, Y, Len, V; }
    private sealed class Bulb { public double X, Y; public int Color; public double Phase; }

    private readonly Decor _decor;
    private readonly Live _live;
    private readonly Random _rng = new();
    private readonly List<Flake> _flakes = new();
    private readonly List<Drop> _drops = new();
    private readonly List<Splash> _splashes = new();
    private readonly List<Streak> _streaks = new();
    private readonly List<(double x, double y, double r, double phase)> _stars = new();
    private readonly List<Bulb> _bulbs = new();
    private readonly List<(double x, double y, int color, double phase)> _treeLights = new();
    private readonly (double x, double y, double size, double speed)[] _clouds = new (double, double, double, double)[5];
    private StreamGeometry? _wire;
    private double _w, _h, _t;
    private DateTime _flashUntil, _nextFlash = DateTime.Now.AddSeconds(4);
    private List<Point>? _bolt;

    // the tree's shape (set on resize, shared by the picture and the twinkling lights)
    private double _treeX, _groundY, _treeH, _treeW, _starY;

    private static readonly Color[] BulbColors =
    {
        Color.FromRgb(0xFF, 0x3B, 0x3B), Color.FromRgb(0xFF, 0xC8, 0x3A), Color.FromRgb(0x3C, 0xD6, 0x6E), Color.FromRgb(0x3F, 0xA8, 0xFF), Color.FromRgb(0xFF, 0x5C, 0xC8),
    };
    private static readonly Color[] GoldColors =
    {
        Color.FromRgb(0xFF, 0xD7, 0x6A), Color.FromRgb(0xFF, 0xF4, 0xD6), Color.FromRgb(0xFF, 0xB8, 0x3F), Color.FromRgb(0xFF, 0xE9, 0xA8), Color.FromRgb(0xFF, 0xC8, 0x3A),
    };

    public StandbySky()
    {
        IsHitTestVisible = false;
        _decor = new Decor(this) { CacheMode = new BitmapCache() };   // drawn once, kept as a picture
        _live = new Live(this);
        Children.Add(_decor);
        Children.Add(_live);
        SizeChanged += (_, e) => Layout(e.NewSize.Width, e.NewSize.Height);
    }

    private double R(double a, double b) => a + _rng.NextDouble() * (b - a);

    private void Layout(double w, double h)
    {
        _w = w; _h = h;
        if (w < 10 || h < 10) return;
        // stars
        _stars.Clear();
        for (int i = 0; i < 150; i++) _stars.Add((R(0, w), R(0, h * 0.62), R(0.6, 1.9), R(0, 6.28)));
        // clouds
        for (int i = 0; i < _clouds.Length; i++) _clouds[i] = (R(-0.1, 1.1) * w, h * R(0.06, 0.36), h * R(0.055, 0.1), R(8, 18));
        // the tree: bottom-left, standing on the snowbank
        _groundY = h * 0.962;
        _treeH = h * 0.42;
        _treeW = _treeH * 0.64;
        _treeX = Math.Max(_treeW * 0.62, w * 0.11);
        _starY = _groundY - _treeH * 0.97;
        // the string of lights across the top: five sagging spans
        _bulbs.Clear();
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            const int spans = 5;
            var sag = h * 0.042;
            var idx = 0;
            for (int k = 0; k < spans; k++)
            {
                double x0 = w * k / spans, x1 = w * (k + 1) / spans;
                c.BeginFigure(new Point(x0, 3), false, false);
                for (int s = 1; s <= 24; s++)
                {
                    var u = s / 24.0;
                    c.LineTo(new Point(x0 + (x1 - x0) * u, 3 + sag * 4 * u * (1 - u)), true, true);
                }
                var n = (int)Math.Max(4, (x1 - x0) / 54);
                for (int b = 1; b < n; b++)
                {
                    var u = b / (double)n;
                    _bulbs.Add(new Bulb { X = x0 + (x1 - x0) * u, Y = 3 + sag * 4 * u * (1 - u), Color = idx++ % BulbColors.Length, Phase = R(0, 6.28) });
                }
            }
        }
        g.Freeze();
        _wire = g;
        // lights on the tree, along its garlands
        _treeLights.Clear();
        foreach (var (y0, hw, sag) in Garlands())
            for (int i = 0; i <= 8; i++)
            {
                var u = i / 8.0;
                var x = _treeX - hw + 2 * hw * u;
                var y = y0 + sag * 4 * u * (1 - u);
                _treeLights.Add((x, y, _rng.Next(BulbColors.Length), R(0, 6.28)));
            }
        _decor.InvalidateVisual();
    }

    /// <summary>The tree's tiers, bottom to top: (bottom y, top y, half width).</summary>
    private IEnumerable<(double bottom, double top, double half)> Tiers()
    {
        var trunk = _treeH * 0.09;
        for (int i = 0; i < 4; i++)
        {
            var bottom = _groundY - trunk - i * _treeH * 0.2;
            yield return (bottom, bottom - _treeH * (i == 3 ? 0.3 : 0.34), _treeW / 2 * (1 - i * 0.21));
        }
    }

    /// <summary>The gold garlands across the tiers: (y at the ends, half width, how much they sag).</summary>
    private IEnumerable<(double y, double half, double sag)> Garlands()
    {
        foreach (var (bottom, top, half) in Tiers().Take(3))
            yield return (bottom - (bottom - top) * 0.38, half * 0.62, _treeH * 0.035);
    }

    /// <summary>Moves everything on by <paramref name="dt"/> seconds and redraws.</summary>
    public void Step(double dt)
    {
        _t += dt;
        if (_w < 10) return;
        var w = Weather?.Invoke();
        var raining = w is { sky: Sky.Rain or Sky.Thunder };
        var snowing = w is { sky: Sky.Snow } || (Christmas && !raining);
        var windy = w is { windy: true };
        var area = _w * _h / (1920.0 * 1080);

        // clouds drift
        for (int i = 0; i < _clouds.Length; i++)
        {
            var c = _clouds[i];
            c.x += (c.speed + (windy ? 45 : 0)) * dt;
            if (c.x - c.size * 4 > _w) c.x = -c.size * 4;
            _clouds[i] = c;
        }

        // snow at different depths: near flakes big, fast and bright; far ones small, slow and faint
        var flakesWanted = snowing ? (int)((w is { sky: Sky.Snow } ? 220 : 130) * area) : 0;
        while (_flakes.Count < flakesWanted) _flakes.Add(new Flake { X = R(0, _w), Y = R(-_h, 0), Z = R(0.3, 1), Phase = R(0, 6.28) });
        for (int i = _flakes.Count - 1; i >= 0; i--)
        {
            var f = _flakes[i];
            f.Vx = Math.Sin(_t * 0.9 + f.Phase) * 22 * f.Z + (windy ? -90 * f.Z : 0);
            f.X += f.Vx * dt;
            f.Y += (24 + 70 * f.Z) * dt;
            if (f.Y > _h + 10 || f.X < -20 || f.X > _w + 20)
            {
                if (_flakes.Count > flakesWanted) { _flakes.RemoveAt(i); continue; }
                f.Y = R(-30, -5); f.X = R(0, _w + (windy ? 200 : 0));
            }
        }

        // rain, and little splashes where it lands
        var dropsWanted = raining ? (int)(240 * area) : 0;
        while (_drops.Count < dropsWanted) _drops.Add(new Drop { X = R(0, _w + 200), Y = R(-_h, 0), Vx = windy ? R(-420, -320) : R(-140, -90), Vy = R(1000, 1250) });
        for (int i = _drops.Count - 1; i >= 0; i--)
        {
            var d = _drops[i];
            d.X += d.Vx * dt; d.Y += d.Vy * dt;
            if (d.Y > _h * 0.955)
            {
                if (_splashes.Count < 60 && _rng.NextDouble() < 0.5) _splashes.Add(new Splash { X = d.X, Y = _h * R(0.955, 0.99) });
                if (_drops.Count > dropsWanted) { _drops.RemoveAt(i); continue; }
                d.Y = R(-60, -10); d.X = R(0, _w + 300);
            }
        }
        for (int i = _splashes.Count - 1; i >= 0; i--) { _splashes[i].Age += dt; if (_splashes[i].Age > 0.3) _splashes.RemoveAt(i); }

        // wind streaks
        var streaksWanted = windy ? 16 : 0;
        while (_streaks.Count < streaksWanted) _streaks.Add(new Streak { X = R(-_w, 0), Y = R(0.05, 0.9) * _h, Len = R(140, 320), V = R(700, 1000) });
        for (int i = _streaks.Count - 1; i >= 0; i--)
        {
            var s = _streaks[i];
            s.X += s.V * dt;
            if (s.X - s.Len > _w) { if (_streaks.Count > streaksWanted) { _streaks.RemoveAt(i); continue; } s.X = R(-400, -50); s.Y = R(0.05, 0.9) * _h; }
        }

        // thunder: a flash and a bolt now and then
        if (w is { sky: Sky.Thunder } && DateTime.Now >= _nextFlash)
        {
            _flashUntil = DateTime.Now.AddMilliseconds(260);
            _nextFlash = DateTime.Now.AddSeconds(R(5, 11));
            _bolt = new List<Point>();
            var x = R(_w * 0.2, _w * 0.8); var y = 0.0;
            while (y < _h * 0.5) { _bolt.Add(new Point(x, y)); x += R(-40, 40); y += R(30, 60); }
        }
        _live.InvalidateVisual();
    }

    // ------------------------------------------------------------------ brushes (made once, alpha baked in)
    private static readonly Dictionary<(Color, int), SolidColorBrush> Solid = new();
    private static SolidColorBrush B(Color c, double a)
    {
        var k = (int)Math.Round(Math.Clamp(a, 0, 1) * 24);
        if (!Solid.TryGetValue((c, k), out var b)) { b = new SolidColorBrush(Color.FromArgb((byte)(255 * k / 24), c.R, c.G, c.B)); b.Freeze(); Solid[(c, k)] = b; }
        return b;
    }
    private static readonly Dictionary<(Color, int), RadialGradientBrush> Glows = new();
    private static RadialGradientBrush G(Color c, double a)
    {
        var k = (int)Math.Round(Math.Clamp(a, 0, 1) * 24);
        if (!Glows.TryGetValue((c, k), out var b))
        {
            b = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb((byte)(255 * k / 24), c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb((byte)(110 * k / 24), c.R, c.G, c.B), 0.35), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1) } };
            b.Freeze(); Glows[(c, k)] = b;
        }
        return b;
    }
    private static readonly Dictionary<(Color, int, double), Pen> Pens = new();
    private static Pen P(Color c, double a, double width)
    {
        var k = (int)Math.Round(Math.Clamp(a, 0, 1) * 24);
        if (!Pens.TryGetValue((c, k, width), out var p)) { p = new Pen(B(c, k / 24.0), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); Pens[(c, k, width)] = p; }
        return p;
    }
    private static readonly RadialGradientBrush SoftFlake = Frz(new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), 0), new GradientStop(Color.FromArgb(0xC0, 0xFF, 0xFF, 0xFF), 0.45), new GradientStop(Color.FromArgb(0, 0xFF, 0xFF, 0xFF), 1) } });
    private static readonly RadialGradientBrush CloudLight = Frz(new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(0x3A, 0xE8, 0xEC, 0xF4), 0), new GradientStop(Color.FromArgb(0x1A, 0xE8, 0xEC, 0xF4), 0.55), new GradientStop(Color.FromArgb(0, 0xE8, 0xEC, 0xF4), 1) } });
    private static readonly RadialGradientBrush CloudDark = Frz(new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(0x48, 0x8A, 0x94, 0xA8), 0), new GradientStop(Color.FromArgb(0x22, 0x8A, 0x94, 0xA8), 0.55), new GradientStop(Color.FromArgb(0, 0x8A, 0x94, 0xA8), 1) } });
    private static readonly RadialGradientBrush MoonGlow = Frz(new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(0x50, 0xC8, 0xD2, 0xFF), 0), new GradientStop(Color.FromArgb(0x18, 0xC8, 0xD2, 0xFF), 0.4), new GradientStop(Color.FromArgb(0, 0xC8, 0xD2, 0xFF), 1) } });
    private static readonly RadialGradientBrush MoonDisc = Frz(new RadialGradientBrush { GradientOrigin = new Point(0.4, 0.35), GradientStops = { new GradientStop(Color.FromRgb(0xFD, 0xFC, 0xFF), 0), new GradientStop(Color.FromRgb(0xE4, 0xE1, 0xF2), 0.7), new GradientStop(Color.FromRgb(0xC2, 0xBE, 0xD8), 1) } });
    private static T Frz<T>(T f) where T : Freezable { f.Freeze(); return f; }

    // ------------------------------------------------------------------ what moves
    private sealed class Live : FrameworkElement
    {
        private readonly StandbySky _o;
        public Live(StandbySky o) { _o = o; IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            double W = _o._w, H = _o._h, t = _o._t;
            if (W < 10) return;
            var w = _o.Weather?.Invoke();

            if (w is { } s)
            {
                // the sun (or moon) on its arc across the sky
                // (highest at about a fifth of the way down: under the date, above the clock)
                var x = W * (0.06 + 0.88 * s.f);
                var y = H * 0.46 - Math.Sin(s.f * Math.PI) * H * 0.26;
                var bodyVisible = s.sky is Sky.Clear or Sky.PartlyCloudy or Sky.Cloudy;
                if (s.night)
                {
                    if (s.sky is Sky.Clear or Sky.PartlyCloudy)
                        foreach (var (sx, sy, sr, ph) in _o._stars)
                            dc.DrawEllipse(B(Colors.White, 0.35 + 0.35 * Math.Sin(t * (0.8 + sr) + ph)), null, new Point(sx, sy), sr, sr);
                    if (bodyVisible) DrawMoon(dc, x, y, H * 0.036, s.sky == Sky.Cloudy ? 0.55 : 1);
                }
                else if (bodyVisible)
                    SkyPainter.DrawSun(dc, x, y, s.f, t, s.sky == Sky.Cloudy ? 0.5 : 1, W, H, H / 115, H * 0.46);

                // clouds
                var n = s.sky == Sky.PartlyCloudy ? 3 : s.sky is Sky.Cloudy or Sky.Rain or Sky.Thunder or Sky.Snow ? 5 : 0;
                var cb = s.sky is Sky.Rain or Sky.Thunder ? CloudDark : CloudLight;
                for (int i = 0; i < n; i++)
                {
                    var (cx, cy, size, _) = _o._clouds[i];
                    dc.DrawEllipse(cb, null, new Point(cx, cy), size * 2.2, size);
                    dc.DrawEllipse(cb, null, new Point(cx + size * 1.4, cy + size * 0.25), size * 1.7, size * 0.8);
                    dc.DrawEllipse(cb, null, new Point(cx - size * 1.5, cy + size * 0.3), size * 1.5, size * 0.7);
                    dc.DrawEllipse(cb, null, new Point(cx + size * 0.4, cy - size * 0.45), size * 1.3, size * 0.75);
                }
                // fog
                if (s.sky == Sky.Fog)
                    for (int i = 0; i < 5; i++)
                    {
                        var span = W * 1.6;
                        var fx = ((t * (14 + i * 6) + i * span / 5) % span) - W * 0.3;
                        dc.DrawEllipse(CloudLight, null, new Point(fx, H * (0.25 + 0.14 * i)), W * 0.32, H * 0.06);
                    }
                // lightning
                if (DateTime.Now < _o._flashUntil)
                {
                    var left = (_o._flashUntil - DateTime.Now).TotalMilliseconds / 260;
                    dc.DrawRectangle(B(Colors.White, 0.16 * left), null, new Rect(0, 0, W, H));
                    if (_o._bolt is { Count: > 1 } bolt)
                        for (int i = 1; i < bolt.Count; i++)
                        {
                            dc.DrawLine(P(Color.FromRgb(0xC8, 0xD8, 0xFF), 0.3 * left, 9), bolt[i - 1], bolt[i]);
                            dc.DrawLine(P(Colors.White, 0.95 * left, 2.4), bolt[i - 1], bolt[i]);
                        }
                }
            }

            // rain + splashes
            foreach (var d in _o._drops)
                dc.DrawLine(P(Color.FromRgb(0xA9, 0xCC, 0xF5), 0.4, 1.3), new Point(d.X, d.Y), new Point(d.X - d.Vx * 0.022, d.Y - d.Vy * 0.022));
            foreach (var sp in _o._splashes)
            {
                var k = sp.Age / 0.3;
                dc.DrawEllipse(null, P(Color.FromRgb(0xC4, 0xDC, 0xF8), 0.45 * (1 - k), 1), new Point(sp.X, sp.Y), 3 + 9 * k, 1 + 2.5 * k);
            }
            // wind
            foreach (var st in _o._streaks)
                dc.DrawLine(P(Color.FromRgb(0xDC, 0xE6, 0xF2), 0.13, 1.3), new Point(st.X - st.Len, st.Y), new Point(st.X, st.Y));

            // the Christmas lights: a twinkling string across the top, the tree's lights, the star's glow
            if (_o.Christmas)
            {
                if (_o._wire != null) dc.DrawGeometry(null, P(Color.FromRgb(0x1C, 0x3A, 0x26), 1, 2.2), _o._wire);
                var colors = _o.NewYear ? GoldColors : BulbColors;
                foreach (var b in _o._bulbs)
                {
                    // a slow chase runs along the string, and each bulb breathes on its own
                    var glow = 0.55 + 0.3 * Math.Sin(t * 2.1 - b.X * 0.012) + 0.15 * Math.Sin(t * 3.3 + b.Phase);
                    var c = colors[b.Color];
                    dc.DrawEllipse(G(c, 0.55 * glow), null, new Point(b.X, b.Y + 9), 15 + 13 * glow, 15 + 13 * glow);
                    dc.DrawRectangle(B(Color.FromRgb(0x24, 0x2A, 0x26), 1), null, new Rect(b.X - 2.6, b.Y, 5.2, 4.5));   // the socket
                    dc.DrawEllipse(B(c, 0.75 + 0.25 * glow), null, new Point(b.X, b.Y + 9.5), 4.3, 6.2);
                    dc.DrawEllipse(B(Colors.White, 0.55 * glow), null, new Point(b.X - 1.3, b.Y + 7.5), 1.3, 1.9);   // a shine
                }
                foreach (var (lx, ly, ci, ph) in _o._treeLights)
                {
                    var g2 = 0.5 + 0.5 * Math.Sin(t * 2.6 + ph);
                    var c = colors[ci];
                    dc.DrawEllipse(G(c, 0.6 * g2), null, new Point(lx, ly), 9 + 6 * g2, 9 + 6 * g2);
                    dc.DrawEllipse(B(c, 0.65 + 0.35 * g2), null, new Point(lx, ly), 2.6, 2.6);
                }
                var pulse = 1 + 0.12 * Math.Sin(t * 1.8);
                dc.DrawEllipse(G(Color.FromRgb(0xFF, 0xD7, 0x6A), 0.55), null, new Point(_o._treeX, _o._starY), _o._treeH * 0.13 * pulse, _o._treeH * 0.13 * pulse);
            }

            // snow in front of everything
            foreach (var f in _o._flakes)
            {
                var r = 1.1 + 3.6 * f.Z;
                if (f.Z > 0.7) dc.DrawEllipse(SoftFlake, null, new Point(f.X, f.Y), r * 1.5, r * 1.5);
                else dc.DrawEllipse(B(Colors.White, 0.3 + 0.6 * f.Z), null, new Point(f.X, f.Y), r, r);
            }
        }

        /// <summary>The moon in its real phase (worked out from the date), glowing.</summary>
        private static void DrawMoon(DrawingContext dc, double x, double y, double r, double dim)
        {
            dc.DrawEllipse(MoonGlow, null, new Point(x, y), r * 5, r * 5);
            dc.PushOpacity(dim);
            dc.DrawEllipse(MoonDisc, null, new Point(x, y), r, r);
            // a few soft craters
            foreach (var (cx, cy, cr) in new[] { (-0.3, -0.2, 0.22), (0.25, 0.15, 0.16), (-0.05, 0.4, 0.12), (0.35, -0.35, 0.1) })
                dc.DrawEllipse(B(Color.FromRgb(0x9C, 0x98, 0xB4), 0.25), null, new Point(x + cx * r, y + cy * r), cr * r, cr * r);
            // the shadow: how much is lit depends on where we are in the 29.5-day cycle
            var days = (DateTime.UtcNow - new DateTime(2000, 1, 6, 18, 14, 0, DateTimeKind.Utc)).TotalDays;
            var phase = (days % 29.530589) / 29.530589;            // 0 new … 0.5 full … 1 new
            var lit = 1 - Math.Abs(1 - 2 * phase);                 // 0 dark … 1 full
            if (lit < 0.97)
            {
                dc.PushClip(new EllipseGeometry(new Point(x, y), r, r));
                var dx = (phase < 0.5 ? -1 : 1) * 2 * r * lit;     // waxing: lit on the right
                dc.DrawEllipse(B(Color.FromRgb(0x0B, 0x0A, 0x14), 0.88), null, new Point(x + dx, y), r * 1.02, r * 1.02);
                dc.Pop();
            }
            dc.Pop();
        }
    }

    // ------------------------------------------------------------------ what stays still (drawn once)
    private sealed class Decor : FrameworkElement
    {
        private readonly StandbySky _o;
        public Decor(StandbySky o) { _o = o; IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            if (!_o.Christmas || _o._w < 10) return;
            double W = _o._w, H = _o._h;

            // the snowbank along the bottom, with gentle bumps
            var bank = new StreamGeometry();
            using (var c = bank.Open())
            {
                c.BeginFigure(new Point(0, H), true, true);
                c.LineTo(new Point(0, H * 0.955), true, false);
                for (int i = 1; i <= 12; i++)
                {
                    var x = W * i / 12.0;
                    c.QuadraticBezierTo(new Point(x - W / 24.0, H * (0.935 + 0.012 * Math.Sin(i * 1.7))), new Point(x, H * (0.952 + 0.008 * Math.Cos(i * 2.3))), true, true);
                }
                c.LineTo(new Point(W, H), true, false);
            }
            bank.Freeze();
            dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(0xF2, 0xF4, 0xF7, 0xFF), Color.FromArgb(0xC8, 0xC9, 0xD4, 0xEC), 90), null, bank);

            var tx = _o._treeX;
            // the trunk
            var trunkH = _o._treeH * 0.09;
            dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(0x6B, 0x3F, 0x22), Color.FromRgb(0x3E, 0x22, 0x10), 0), null,
                new Rect(tx - _o._treeW * 0.06, _o._groundY - trunkH - 4, _o._treeW * 0.12, trunkH + 6), 3, 3);
            // presents under it
            void Gift(double x, double w2, double h2, Color box, Color ribbon)
            {
                var r = new Rect(x, _o._groundY - h2 + 2, w2, h2);
                dc.DrawRoundedRectangle(new LinearGradientBrush(box, Color.FromRgb((byte)(box.R * 0.7), (byte)(box.G * 0.7), (byte)(box.B * 0.7)), 90), null, r, 3, 3);
                dc.DrawRectangle(new SolidColorBrush(ribbon), null, new Rect(r.X + r.Width / 2 - w2 * 0.08, r.Y, w2 * 0.16, r.Height));
                dc.DrawRectangle(new SolidColorBrush(ribbon), null, new Rect(r.X, r.Y + r.Height * 0.38, r.Width, h2 * 0.14));
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(ribbon), 3), new Point(r.X + r.Width / 2 - w2 * 0.12, r.Y - 4), w2 * 0.12, 5);
                dc.DrawEllipse(null, new Pen(new SolidColorBrush(ribbon), 3), new Point(r.X + r.Width / 2 + w2 * 0.12, r.Y - 4), w2 * 0.12, 5);
            }
            var g = _o._treeH;
            Gift(tx - _o._treeW * 0.52, g * 0.16, g * 0.13, Color.FromRgb(0xD8, 0x2A, 0x3C), Color.FromRgb(0xFF, 0xD7, 0x6A));
            Gift(tx + _o._treeW * 0.14, g * 0.19, g * 0.11, Color.FromRgb(0x2F, 0x7C, 0xE0), Color.FromRgb(0xF4, 0xF4, 0xFF));
            Gift(tx + _o._treeW * 0.36, g * 0.12, g * 0.16, Color.FromRgb(0x2E, 0xA0, 0x5C), Color.FromRgb(0xFF, 0x4F, 0x8F));

            // the tiers, bottom first so the upper ones sit on top
            foreach (var (bottom, top, half) in _o.Tiers())
            {
                var tier = new StreamGeometry();
                using (var c = tier.Open())
                {
                    c.BeginFigure(new Point(tx, top), true, true);
                    c.QuadraticBezierTo(new Point(tx + half * 0.45, top + (bottom - top) * 0.55), new Point(tx + half, bottom), true, true);
                    c.QuadraticBezierTo(new Point(tx, bottom + (bottom - top) * 0.14), new Point(tx - half, bottom), true, true);
                    c.QuadraticBezierTo(new Point(tx - half * 0.45, top + (bottom - top) * 0.55), new Point(tx, top), true, true);
                }
                tier.Freeze();
                dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(0x2E, 0x9A, 0x55), Color.FromRgb(0x0B, 0x3E, 0x22), 20), null, tier);
                // snow along the bottom edge of each tier
                var snow = new StreamGeometry();
                using (var c = snow.Open())
                {
                    c.BeginFigure(new Point(tx - half * 0.98, bottom - 1), false, false);
                    c.QuadraticBezierTo(new Point(tx, bottom + (bottom - top) * 0.14), new Point(tx + half * 0.98, bottom - 1), true, true);
                }
                snow.Freeze();
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0xD8, 0xF4, 0xF7, 0xFF)), Math.Max(3, g * 0.014)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, snow);
            }
            // gold garlands
            foreach (var (y0, hw, sag) in _o.Garlands())
            {
                var gar = new StreamGeometry();
                using (var c = gar.Open())
                {
                    c.BeginFigure(new Point(tx - hw, y0), false, false);
                    c.QuadraticBezierTo(new Point(tx, y0 + sag * 2), new Point(tx + hw, y0), true, true);
                }
                gar.Freeze();
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0xD0, 0xFF, 0xD2, 0x6A)), 2.2), gar);
            }
            // ornaments
            var rng = new Random(7);
            var balls = new[] { Color.FromRgb(0xE0, 0x2B, 0x3E), Color.FromRgb(0xFF, 0xC2, 0x3A), Color.FromRgb(0x3F, 0x8C, 0xFF), Color.FromRgb(0xC8, 0x4C, 0xFF), Color.FromRgb(0xF4, 0xF4, 0xFF) };
            foreach (var (bottom, top, half) in _o.Tiers())
                for (int i = 0; i < 4; i++)
                {
                    var u = (i + 0.5) / 4.0;
                    var by = bottom - (bottom - top) * (0.12 + rng.NextDouble() * 0.12);
                    var spread = half * 0.8 * (1 - (bottom - by) / (bottom - top));
                    var bx = tx - spread + 2 * spread * u;
                    var c = balls[rng.Next(balls.Length)];
                    var r = g * 0.022;
                    dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb((byte)Math.Min(255, c.R + 60), (byte)Math.Min(255, c.G + 60), (byte)Math.Min(255, c.B + 60)), c) { GradientOrigin = new Point(0.35, 0.3) }, null, new Point(bx, by), r, r);
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(0xCC, 0xFF, 0xFF, 0xFF)), null, new Point(bx - r * 0.35, by - r * 0.35), r * 0.25, r * 0.25);
                }
            // the star on top
            var sr = g * 0.055;
            var star = new StreamGeometry();
            using (var c = star.Open())
            {
                for (int i = 0; i < 10; i++)
                {
                    var a = -Math.PI / 2 + i * Math.PI / 5;
                    var rr = i % 2 == 0 ? sr : sr * 0.45;
                    var p = new Point(tx + Math.Cos(a) * rr, _o._starY + Math.Sin(a) * rr);
                    if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, true);
                }
            }
            star.Freeze();
            dc.DrawGeometry(new RadialGradientBrush(Color.FromRgb(0xFF, 0xF6, 0xC8), Color.FromRgb(0xFF, 0xB8, 0x2E)), new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0xE9, 0xA0)), 1), star);
        }
    }

    /// <summary>Redraws the still parts (after the season or size changes).</summary>
    public void Refresh() => _decor.InvalidateVisual();
}
