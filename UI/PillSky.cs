using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using WindowsNotch.Services;

namespace WindowsNotch.UI;

/// <summary>
/// A tiny sky inside the closed notch pill: the sun travelling across it from sunrise to sunset (the moon and a few
/// stars at night), drifting clouds, rain, snow, fog, wind streaks and thunder flashes for the real weather, and gentle
/// Christmas snow in December. Its own small click-through window laid exactly over the pill (the notch's window is
/// big, and animating inside it would redraw all of it), owned by the notch so it always stays on top of the pill.
/// 15 frames a second, hidden while the notch is open or hidden.
/// </summary>
public sealed class PillSky : Window
{
    private sealed class Drop { public double X, Y, Vx, Vy, Size, Age, Life, Phase; public int Kind; }   // 0 rain, 1 snow, 2 wind

    private readonly Func<(Rect pill, double radius)?> _anchor;
    private readonly WeatherService _weather;
    private readonly Func<bool> _weatherOn, _holidaySnow;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(66) };
    private readonly List<Drop> _drops = new();
    private readonly double[] _cloudX = { 0.1, 0.55, 0.85 };
    private readonly Random _rng = new();
    private readonly Surface _surface;
    private DateTime _last = DateTime.Now, _flashUntil, _nextFlash = DateTime.Now.AddSeconds(5);
    private double _rain, _snow, _wind;
    private Rect _pill;
    private double _radius;

    /// <summary>For tests: force a sky and a time of day instead of the real ones.</summary>
    public (Sky sky, bool windy, double dayFraction, bool night)? Preview { get; set; }

    public PillSky(Window owner, Func<(Rect pill, double radius)?> anchor, WeatherService weather, Func<bool> weatherOn, Func<bool> holidaySnow)
    {
        _anchor = anchor; _weather = weather; _weatherOn = weatherOn; _holidaySnow = holidaySnow;
        Owner = owner;   // owned windows stay above their owner: the sky is always on top of the pill
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
        ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false;
        Left = -400; Top = -400; Width = 10; Height = 10;
        Content = _surface = new Surface(this);
        SourceInitialized += (_, _) =>
            Native.AddExStyle(new WindowInteropHelper(this).Handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 0x20 /*click-through*/);
        _tick.Tick += (_, _) => Step();
        Closed += (_, _) => _tick.Stop();
    }

    public void Start() => _tick.Start();

    // what to draw right now
    private (Sky sky, bool windy, double f, bool night, bool any) Now()
    {
        if (Preview is { } p) return (p.sky, p.windy, p.dayFraction, p.night, true);
        if (!_weatherOn() || !_weather.HasData) return (Sky.Clear, false, 0, false, false);
        var now = DateTime.Now;
        if (now >= _weather.Sunrise && now <= _weather.Sunset)
            return (_weather.Sky, _weather.Windy, (now - _weather.Sunrise) / (_weather.Sunset - _weather.Sunrise), false, true);
        // night: from sunset to the next sunrise (before dawn, from yesterday's sunset)
        DateTime from = now > _weather.Sunset ? _weather.Sunset : _weather.Sunset.AddDays(-1);
        DateTime to = now > _weather.Sunset ? _weather.NextSunrise : _weather.Sunrise;
        var f = Math.Clamp((now - from) / (to - from), 0, 1);
        return (_weather.Sky, _weather.Windy, f, true, true);
    }

    private void Step()
    {
        var now = DateTime.Now;
        var dt = Math.Min(0.2, (now - _last).TotalSeconds);
        _last = now;
        var w = Now();
        var holiday = _holidaySnow();
        var a = _anchor();
        if (a is not { } an || (!w.any && !holiday)) { if (IsVisible) Hide(); _drops.Clear(); return; }

        // sit exactly over the pill
        if (an.pill != _pill)
        {
            _pill = an.pill;
            Left = _pill.X; Top = _pill.Y; Width = Math.Max(1, _pill.Width); Height = Math.Max(1, _pill.Height);
        }
        _radius = an.radius;
        if (!IsVisible) Show();
        double W = _pill.Width, H = _pill.Height;

        var raining = w.any && w.sky is Sky.Rain or Sky.Thunder;
        var snowing = (w.any && w.sky == Sky.Snow) || (holiday && !raining);
        var windy = w.any && w.windy;
        var drift = windy ? 26 : 8;

        // clouds drift (faster in the wind)
        for (int i = 0; i < _cloudX.Length; i++)
        {
            _cloudX[i] += (drift * (0.6 + i * 0.25)) * dt / Math.Max(60, W);
            if (_cloudX[i] > 1.25) _cloudX[i] = -0.25;
        }

        // new drops / flakes / streaks
        if (raining)
        {
            _rain += dt * W * 0.22;
            while (_rain >= 1) { _rain--; _drops.Add(new Drop { Kind = 0, X = _rng.NextDouble() * (W + 20) - 10, Y = -4, Vx = windy ? -40 : -12, Vy = 150 + _rng.NextDouble() * 60, Size = 4 + _rng.NextDouble() * 3, Life = 1 }); }
        }
        if (snowing)
        {
            _snow += dt * W * (w.any && w.sky == Sky.Snow ? 0.06 : 0.035);
            while (_snow >= 1) { _snow--; _drops.Add(new Drop { Kind = 1, X = _rng.NextDouble() * W, Y = -2, Vx = windy ? -14 : 0, Vy = 9 + _rng.NextDouble() * 9, Size = 1.2 + _rng.NextDouble() * 1.3, Life = 8, Phase = _rng.NextDouble() * 6.28 }); }
        }
        if (windy)
        {
            _wind += dt * 2.5;
            while (_wind >= 1) { _wind--; _drops.Add(new Drop { Kind = 2, X = -20, Y = 5 + _rng.NextDouble() * (H - 10), Vx = 130 + _rng.NextDouble() * 60, Size = 10 + _rng.NextDouble() * 12, Life = 3 }); }
        }
        for (int i = _drops.Count - 1; i >= 0; i--)
        {
            var d = _drops[i];
            d.Age += dt;
            if (d.Kind == 1) d.Vx += Math.Sin(d.Age * 2 + d.Phase) * 6 * dt;
            d.X += d.Vx * dt; d.Y += d.Vy * dt;
            if (d.Y > H + 4 || d.X > W + 30 || d.X < -30 || d.Age > d.Life) _drops.RemoveAt(i);
        }

        // thunder: a flash now and then
        if (w.any && w.sky == Sky.Thunder && now >= _nextFlash)
        {
            _flashUntil = now.AddMilliseconds(_rng.Next(70, 140));
            _nextFlash = now.AddSeconds(4 + _rng.NextDouble() * 6);
        }
        _surface.InvalidateVisual();
    }

    // ---------------------------------------------------------------- drawing
    private static readonly Dictionary<(Color, int), SolidColorBrush> Brushes_ = new();
    private static SolidColorBrush B(Color c, double a)
    {
        var step = (int)Math.Round(Math.Clamp(a, 0, 1) * 20);
        if (!Brushes_.TryGetValue((c, step), out var b)) { b = new SolidColorBrush(Color.FromArgb((byte)(255 * step / 20), c.R, c.G, c.B)); b.Freeze(); Brushes_[(c, step)] = b; }
        return b;
    }
    private static readonly Dictionary<(Color, int, double), Pen> Pens = new();
    private static Pen P(Color c, double a, double width)
    {
        var step = (int)Math.Round(Math.Clamp(a, 0, 1) * 20);
        if (!Pens.TryGetValue((c, step, width), out var p)) { p = new Pen(B(c, step / 20.0), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); Pens[(c, step, width)] = p; }
        return p;
    }
    private static RadialGradientBrush Glow(Color c, double a)
    {
        var g = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1) } };
        g.Freeze();
        return g;
    }
    private static readonly RadialGradientBrush SunGlow = Glow(Color.FromRgb(0xFF, 0xB8, 0x3F), 0.55);
    private static readonly RadialGradientBrush MoonGlow = Glow(Color.FromRgb(0xC8, 0xD2, 0xFF), 0.32);
    private static readonly RadialGradientBrush CloudLight = Glow(Color.FromRgb(0xE8, 0xEC, 0xF4), 0.30);
    private static readonly RadialGradientBrush CloudDark = Glow(Color.FromRgb(0x9A, 0xA4, 0xB8), 0.34);
    private static readonly RadialGradientBrush Haze = Glow(Color.FromRgb(0xD8, 0xDC, 0xE6), 0.26);
    private static readonly Color Sun = Color.FromRgb(0xFF, 0xD2, 0x5A), Moon = Color.FromRgb(0xEE, 0xEC, 0xFF), RainC = Color.FromRgb(0x9C, 0xC9, 0xFF);

    private sealed class Surface : FrameworkElement
    {
        private readonly PillSky _o;
        private static readonly (double x, double y)[] Stars = { (0.12, 0.3), (0.27, 0.62), (0.44, 0.22), (0.63, 0.55), (0.81, 0.28), (0.92, 0.66) };
        public Surface(PillSky o) { _o = o; IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            double W = ActualWidth, H = ActualHeight;
            if (W < 4 || H < 4) return;
            var t = Environment.TickCount64 / 1000.0;
            var w = _o.Now();
            // keep everything inside the pill's rounded shape
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, W, H), _o._radius, _o._radius));

            if (w.any)
            {
                var cloudy = w.sky is Sky.Cloudy or Sky.Rain or Sky.Thunder or Sky.Snow or Sky.Fog;
                var showBody = w.sky is Sky.Clear or Sky.PartlyCloudy or Sky.Cloudy;
                // sun (or moon) on an arc across the pill: rises on the left, highest at midday, sets on the right
                var x = 12 + w.f * (W - 24);
                var y = H * 0.8 - Math.Sin(w.f * Math.PI) * H * 0.52;
                if (w.night)
                {
                    if (w.sky is Sky.Clear or Sky.PartlyCloudy)
                        for (int i = 0; i < Stars.Length; i++)
                        {
                            var tw = 0.35 + 0.35 * Math.Sin(t * (1.3 + i * 0.37) + i * 2);
                            dc.DrawEllipse(B(Colors.White, tw), null, new Point(Stars[i].x * W, Stars[i].y * H), 0.8, 0.8);
                        }
                    if (showBody)
                    {
                        var dim = w.sky == Sky.Cloudy ? 0.5 : 1;
                        dc.DrawEllipse(MoonGlow, null, new Point(x, y), 10, 10);
                        dc.DrawEllipse(B(Moon, 0.92 * dim), null, new Point(x, y), 4.4, 4.4);
                        // the dark bite that makes it a crescent (the pill is black behind it)
                        dc.DrawEllipse(B(Color.FromRgb(0x05, 0x05, 0x08), 1), null, new Point(x + 2.1, y - 1.3), 3.9, 3.9);
                    }
                }
                else if (showBody)
                {
                    var dim = w.sky == Sky.Cloudy ? 0.45 : 1;
                    dc.DrawEllipse(SunGlow, null, new Point(x, y), 12 * (0.9 + 0.1 * Math.Sin(t * 2)), 12 * (0.9 + 0.1 * Math.Sin(t * 2)));
                    // slowly turning rays
                    for (int i = 0; i < 8; i++)
                    {
                        var ang = t * 0.5 + i * Math.PI / 4;
                        dc.DrawLine(P(Sun, 0.55 * dim, 1.1), new Point(x + Math.Cos(ang) * 5.6, y + Math.Sin(ang) * 5.6), new Point(x + Math.Cos(ang) * 7.8, y + Math.Sin(ang) * 7.8));
                    }
                    dc.DrawEllipse(B(Sun, 0.95 * dim), null, new Point(x, y), 3.8, 3.8);
                }

                // clouds: soft puffs drifting across
                var nClouds = w.sky == Sky.PartlyCloudy ? 2 : cloudy ? 3 : 0;
                var brush = w.sky is Sky.Rain or Sky.Thunder ? CloudDark : CloudLight;
                for (int i = 0; i < nClouds; i++)
                {
                    var cx = _o._cloudX[i] * W; var cy = H * (0.32 + 0.12 * (i % 2));
                    dc.DrawEllipse(brush, null, new Point(cx, cy), 15, 7);
                    dc.DrawEllipse(brush, null, new Point(cx + 9, cy + 2), 11, 6);
                    dc.DrawEllipse(brush, null, new Point(cx - 9, cy + 2.5), 10, 5);
                }

                // fog: soft hazy wisps drifting through
                if (w.sky == Sky.Fog)
                    for (int i = 0; i < 3; i++)
                    {
                        var span = W + W * 0.7;
                        var cx = ((t * (7 + i * 4) + i * span / 3) % span) - W * 0.35;
                        dc.DrawEllipse(Haze, null, new Point(cx, H * (0.32 + 0.2 * i)), W * 0.34, 3.6);
                    }

                // thunder flash
                if (DateTime.Now < _o._flashUntil) dc.DrawRectangle(B(Colors.White, 0.22), null, new Rect(0, 0, W, H));
            }

            // rain, snow, wind
            foreach (var d in _o._drops)
            {
                switch (d.Kind)
                {
                    case 0:
                        var len = d.Size / Math.Max(1, Math.Abs(d.Vy)) ;
                        dc.DrawLine(P(RainC, 0.55, 1), new Point(d.X, d.Y), new Point(d.X - d.Vx * len, d.Y - d.Vy * len));
                        break;
                    case 1:
                        var fade = Math.Clamp((H - d.Y) / (H * 0.35), 0, 1);
                        dc.DrawEllipse(B(Colors.White, 0.85 * fade), null, new Point(d.X, d.Y), d.Size, d.Size);
                        break;
                    default:
                        var life = Math.Clamp(1 - d.X / Math.Max(1, W + 20), 0, 1);
                        dc.DrawLine(P(Color.FromRgb(0xDC, 0xE6, 0xF2), 0.28 * Math.Min(1, life * 1.5), 0.9), new Point(d.X, d.Y), new Point(d.X - d.Size, d.Y));
                        break;
                }
            }
            dc.Pop();
        }
    }
}
