using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace WindowsNotch.UI;

/// <summary>
/// A short burst of particles coming out of the notch: "snow" (soft flakes drifting down from the pill), "confetti"
/// (a happy burst) or "fireworks" (rockets that shoot out of the pill and burst into colour). A click-through window
/// that only exists while the effect plays, then closes itself.
/// </summary>
public sealed class Celebration : Window
{
    private sealed class P
    {
        public double X, Y, Vx, Vy, Size, Life, Age, Spin, Angle, Phase, PrevX, PrevY;
        public Color C;
        public int Kind;   // 0 flake / spark, 1 confetti piece, 2 rocket
    }

    private readonly string _kind;
    private readonly double _seconds;
    private readonly Point _from;   // where things come out (inside the window): the pill
    private readonly List<P> _ps = new();
    private readonly Random _rng = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Surface _surface;
    private DateTime _start = DateTime.Now, _last = DateTime.Now;
    private double _spawn, _nextRocket;
    private bool _gold;

    private static readonly Color[] Bright =
    {
        Color.FromRgb(0xFF, 0x3F, 0x86), Color.FromRgb(0xFF, 0xC4, 0x2E), Color.FromRgb(0x3F, 0xD5, 0xFF),
        Color.FromRgb(0x7A, 0x6C, 0xFF), Color.FromRgb(0x5C, 0xE6, 0x8A), Color.FromRgb(0xFF, 0x8A, 0x2B), Colors.White,
    };

    /// <summary>Plays an effect under the pill <paramref name="pill"/> (screen DIPs).</summary>
    /// <param name="kind">"snow", "confetti" or "fireworks"</param>
    /// <param name="gold">snow with some gold sparkles in it (New Year)</param>
    public static Celebration Play(Rect pill, string kind, double seconds, bool gold = false)
    {
        var (w, h) = kind switch { "fireworks" => (940.0, 540.0), "confetti" => (760.0, 460.0), _ => (460.0, 300.0) };
        var screenW = SystemParameters.PrimaryScreenWidth;
        var left = Math.Clamp(pill.X + pill.Width / 2 - w / 2, 0, Math.Max(0, screenW - w));
        var top = Math.Max(0, pill.Y + pill.Height * 0.55);
        var c = new Celebration(kind, seconds, new Point(pill.X + pill.Width / 2 - left, pill.Y + pill.Height - top), gold)
        {
            Left = left, Top = top, Width = w, Height = h,
        };
        c.Show();
        return c;
    }

    private Celebration(string kind, double seconds, Point from, bool gold)
    {
        _kind = kind; _seconds = seconds; _from = from; _gold = gold;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false;
        Content = _surface = new Surface(this);
        SourceInitialized += (_, _) =>
        {
            // clicks go straight through to whatever is underneath
            Native.AddExStyle(new WindowInteropHelper(this).Handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 0x20 /*TRANSPARENT*/);
        };
        Loaded += (_, _) =>
        {
            _start = _last = DateTime.Now;
            // fireworks cover a big area: 24 frames a second is plenty and much cheaper than 30
            if (_kind == "fireworks") _tick.Interval = TimeSpan.FromMilliseconds(42);
            if (_kind == "confetti") Burst(110);
            _tick.Tick += (_, _) => Step();
            _tick.Start();
        };
        Closed += (_, _) => _tick.Stop();
    }

    private double R(double a, double b) => a + _rng.NextDouble() * (b - a);

    private void Burst(int n)
    {
        for (int i = 0; i < n; i++)
        {
            var ang = R(Math.PI * 0.05, Math.PI * 0.95);   // out and downwards from the pill
            var sp = R(160, 520);
            _ps.Add(new P
            {
                X = _from.X + R(-20, 20), Y = _from.Y, Vx = Math.Cos(ang) * sp, Vy = Math.Sin(ang) * sp * 0.8,
                Size = R(5, 10), Life = R(2.2, 3.4), Spin = R(-9, 9), Angle = R(0, 6.28), Phase = R(0, 6.28),
                C = Bright[_rng.Next(Bright.Length)], Kind = 1,
            });
        }
    }

    private void Rocket()
    {
        var ang = R(Math.PI * 0.18, Math.PI * 0.82);
        var sp = R(300, 470);
        _ps.Add(new P
        {
            X = _from.X, Y = _from.Y, Vx = Math.Cos(ang) * sp, Vy = Math.Sin(ang) * sp, Size = 3, Life = R(0.55, 0.85),
            C = Color.FromRgb(0xFF, 0xF0, 0xC8), Kind = 2,
        });
    }

    private void Explode(P r)
    {
        var col = Bright[_rng.Next(Bright.Length)];
        var col2 = Bright[_rng.Next(Bright.Length)];
        var n = _rng.Next(64, 92);
        for (int i = 0; i < n; i++)
        {
            var ang = Math.PI * 2 * i / n + R(-0.05, 0.05);
            var sp = R(100, 250);
            _ps.Add(new P
            {
                X = r.X, Y = r.Y, PrevX = r.X, PrevY = r.Y, Vx = Math.Cos(ang) * sp, Vy = Math.Sin(ang) * sp, Size = R(2.4, 3.9),
                Life = R(1.2, 1.8), Phase = R(0, 6.28), C = i % 3 == 0 ? col2 : col, Kind = 0,
            });
        }
    }

    private void Step()
    {
        var now = DateTime.Now;
        var dt = Math.Min(0.06, (now - _last).TotalSeconds);
        _last = now;
        var t = (now - _start).TotalSeconds;
        var running = t < _seconds;

        if (running && _kind == "snow")
        {
            // flakes fall out of the bottom of the pill and drift outwards
            _spawn += dt * 12;
            while (_spawn >= 1)
            {
                _spawn--;
                var gold = _gold && _rng.NextDouble() < 0.3;
                _ps.Add(new P
                {
                    X = _from.X + R(-70, 70), Y = _from.Y + R(-4, 6), Vx = R(-26, 26), Vy = R(22, 55), Size = R(2.6, 6), Life = R(5, 8),
                    Phase = R(0, 6.28), C = gold ? Color.FromRgb(0xFF, 0xD7, 0x6A) : Colors.White, Kind = 0,
                });
            }
        }
        if (running && _kind == "fireworks" && t >= _nextRocket) { Rocket(); if (_rng.NextDouble() < 0.35) Rocket(); _nextRocket = t + R(0.28, 0.55); }

        for (int i = _ps.Count - 1; i >= 0; i--)
        {
            var p = _ps[i];
            p.Age += dt;
            p.PrevX = p.X; p.PrevY = p.Y;
            switch (p.Kind)
            {
                case 2:   // rocket: slows down, then bursts
                    p.Vx *= 1 - 1.2 * dt; p.Vy *= 1 - 1.2 * dt;
                    if (p.Age >= p.Life) { Explode(p); _ps.RemoveAt(i); continue; }
                    break;
                case 1:   // confetti: falls, flutters, spins
                    p.Vy += 380 * dt; p.Vx *= 1 - 1.6 * dt; p.Vy *= 1 - 1.3 * dt;
                    p.Vx += Math.Sin(p.Age * 6 + p.Phase) * 40 * dt;
                    p.Angle += p.Spin * dt;
                    break;
                default:
                    if (_kind == "snow") { p.Vx += Math.Sin(p.Age * 1.7 + p.Phase) * 14 * dt; }
                    else { p.Vy += 120 * dt; p.Vx *= 1 - 0.9 * dt; p.Vy *= 1 - 0.9 * dt; }   // firework sparks: gravity and air
                    break;
            }
            p.X += p.Vx * dt; p.Y += p.Vy * dt;
            if (p.Age >= p.Life || p.Y > ActualHeight + 20 || p.X < -30 || p.X > ActualWidth + 30) _ps.RemoveAt(i);
        }
        _surface.InvalidateVisual();
        if (!running && _ps.Count == 0) Close();
    }

    // brushes with the fade baked in (16 steps), made once: no new pens or opacity layers per spark per frame
    private static readonly Dictionary<(Color, int), SolidColorBrush> Brushes_ = new();
    private static SolidColorBrush B(Color c, double a = 1)
    {
        var step = (int)Math.Round(Math.Clamp(a, 0, 1) * 15);
        if (!Brushes_.TryGetValue((c, step), out var b))
        {
            b = new SolidColorBrush(Color.FromArgb((byte)(c.A * step / 15), c.R, c.G, c.B));
            b.Freeze();
            Brushes_[(c, step)] = b;
        }
        return b;
    }

    /// <summary>Draws the particles (one cheap pass per frame).</summary>
    private sealed class Surface : FrameworkElement
    {
        private readonly Celebration _o;
        public Surface(Celebration o) { _o = o; IsHitTestVisible = false; }

        protected override void OnRender(DrawingContext dc)
        {
            var h = ActualHeight;
            foreach (var p in _o._ps)
            {
                double a;
                if (_o._kind == "snow")
                {
                    // fade in, and fade out over the lower part so the snow melts away before the window's edge
                    var fall = Math.Clamp((p.Y - _o._from.Y) / Math.Max(1, h - _o._from.Y), 0, 1);
                    a = Math.Min(1, p.Age * 2) * (1 - Math.Pow(fall, 1.6)) * Math.Min(1, (p.Life - p.Age) * 1.5) * 0.9;
                }
                else a = Math.Clamp((p.Life - p.Age) / 0.6, 0, 1);
                if (a <= 0.03) continue;
                switch (p.Kind)
                {
                    case 1:
                        dc.PushTransform(new RotateTransform(p.Angle * 57.3, p.X, p.Y));
                        // a flat piece that flips: its height swings with its spin
                        var flip = Math.Abs(Math.Cos(p.Age * 5 + p.Phase));
                        dc.DrawRectangle(B(p.C, a), null, new Rect(p.X - p.Size / 2, p.Y - p.Size * 0.3 * flip, p.Size, Math.Max(1, p.Size * 0.6 * flip)));
                        dc.Pop();
                        break;
                    case 2:
                        // a rocket: a bright head and a fading tail of dots
                        for (int k = 3; k >= 1; k--)
                            dc.DrawEllipse(B(p.C, 0.25 * (4 - k)), null, new Point(p.X - p.Vx * 0.018 * k, p.Y - p.Vy * 0.018 * k), 1.6, 1.6);
                        dc.DrawEllipse(B(Colors.White), null, new Point(p.X, p.Y), 2.6, 2.6);
                        break;
                    default:
                        if (_o._kind == "fireworks")
                        {
                            // a spark with a short tail; twinkles as it fades
                            var tw = p.Age > p.Life * 0.6 ? 0.55 + 0.45 * Math.Sin(p.Age * 40 + p.Phase) : 1;
                            dc.DrawEllipse(B(p.C, a * tw * 0.45), null, new Point(p.X - p.Vx * 0.035, p.Y - p.Vy * 0.035), p.Size * 0.42, p.Size * 0.42);
                            dc.DrawEllipse(B(p.C, a * tw), null, new Point(p.X, p.Y), p.Size * 0.6, p.Size * 0.6);
                        }
                        else dc.DrawEllipse(B(p.C, a), null, new Point(p.X, p.Y), p.Size / 2, p.Size / 2);
                        break;
                }
            }
        }
    }
}
