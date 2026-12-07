using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace WindowsNotch.UI;

/// <summary>
/// The AI's voice orb: a small glowing rainbow ball at the top of the screen, just left of the notch pill (Jango sits
/// on the right), shown only during a voice chat. Colours swirl inside it: slowly while connecting; while you speak it
/// swells with your voice; while the notch answers it swirls fast and sends out soft rings. A tiny click-through
/// window (cheap to draw) that follows the pill.
/// </summary>
public sealed class VoiceOrb : Window
{
    public enum Mode { Connecting, Listening, Speaking }

    private const double Box = 104;    // the window (room for the halo and the rings)
    private const double Core = 36;    // the ball itself

    private static readonly Color[] Colors_ =
    {
        Color.FromRgb(0xFF, 0x3F, 0x86), Color.FromRgb(0xFF, 0x8A, 0x2B), Color.FromRgb(0x3F, 0xD5, 0xFF), Color.FromRgb(0x7A, 0x6C, 0xFF),
    };

    private readonly Func<Rect?> _anchor;
    private readonly Func<double> _level;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly ScaleTransform _swellT = new(1, 1);
    private readonly ScaleTransform _popT = new(0.2, 0.2);
    private readonly TranslateTransform[] _blobMove = new TranslateTransform[4];
    private readonly double[] _angle = { 0, 1.6, 3.1, 4.7 };
    private readonly double[] _speed = { 1.0, -1.35, 0.8, -1.1 };
    private readonly Ellipse _halo;
    private readonly GradientStop _haloCore;
    private readonly (Ellipse ring, ScaleTransform s)[] _rings = new (Ellipse, ScaleTransform)[2];
    private readonly double[] _ringAge = { 9, 9 };
    private readonly Grid _root;
    private DateTime _last = DateTime.Now;
    private double _swell = 0.85, _x = double.NaN, _y = double.NaN, _nextRing;
    private bool _leaving;

    public Mode State { get; set; } = Mode.Connecting;

    /// <param name="anchor">the pill, in screen DIPs (null = hide)</param>
    /// <param name="level">your voice's loudness, 0..1</param>
    public VoiceOrb(Func<Rect?> anchor, Func<double> level)
    {
        _anchor = anchor;
        _level = level;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true;
        ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false;
        Width = Box; Height = Box; Left = -400; Top = -400;

        var root = _root = new Grid { Width = Box, Height = Box, IsHitTestVisible = false };

        // a soft halo in the colour that's swirling at the front
        _haloCore = new GradientStop(Color.FromArgb(0x90, 0xFF, 0x3F, 0x86), 0.25);
        _halo = new Ellipse
        {
            Width = Core * 2.5, Height = Core * 2.5,
            Fill = new RadialGradientBrush { GradientStops = { _haloCore, new GradientStop(Color.FromArgb(0, 0x7A, 0x6C, 0xFF), 1) } },
        };
        root.Children.Add(_halo);

        // rings that ripple out while the notch talks
        for (int i = 0; i < 2; i++)
        {
            var s = new ScaleTransform(1, 1);
            var ring = new Ellipse
            {
                Width = Core, Height = Core, StrokeThickness = 1.6, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = s,
                Stroke = new LinearGradientBrush(Colors_[0], Colors_[2], 45),
            };
            root.Children.Add(ring);
            _rings[i] = (ring, s);
        }

        // the ball: dark glass with colour swirling inside, a rim and a shine
        var ball = new Grid { Width = Core, Height = Core, Clip = new EllipseGeometry(new Point(Core / 2, Core / 2), Core / 2, Core / 2) };
        ball.Children.Add(new Ellipse
        {
            Fill = new RadialGradientBrush(Color.FromRgb(0x24, 0x14, 0x3A), Color.FromRgb(0x06, 0x05, 0x0E)) { GradientOrigin = new Point(0.4, 0.35) },
        });
        for (int i = 0; i < 4; i++)
        {
            var c = Colors_[i];
            _blobMove[i] = new TranslateTransform();
            ball.Children.Add(new Ellipse
            {
                Width = Core * 0.95, Height = Core * 0.95, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Fill = new RadialGradientBrush { GradientStops = { new GradientStop(Color.FromArgb(0xF0, c.R, c.G, c.B), 0), new GradientStop(Color.FromArgb(0x70, c.R, c.G, c.B), 0.45), new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 1) } },
                RenderTransform = _blobMove[i],
            });
        }
        ball.Children.Add(new Ellipse
        {
            Width = Core * 0.5, Height = Core * 0.32, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(Core * 0.16, Core * 0.1, 0, 0),
            Fill = new RadialGradientBrush(Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF), Color.FromArgb(0, 0xFF, 0xFF, 0xFF)),
        });
        ball.Children.Add(new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)), StrokeThickness = 1 });
        root.Children.Add(ball);

        root.RenderTransformOrigin = new Point(0.5, 0.5);
        root.RenderTransform = new TransformGroup { Children = { _swellT, _popT } };
        Content = root;

        SourceInitialized += (_, _) =>
            Native.AddExStyle(new WindowInteropHelper(this).Handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 0x20 /*click-through*/);
        _tick.Tick += (_, _) => Step();
        Closed += (_, _) => _tick.Stop();
    }

    /// <summary>Pops in beside the pill.</summary>
    public void Appear()
    {
        _leaving = false;
        if (!IsVisible) { _x = double.NaN; Show(); }
        Pop(1, 420, new BackEase { Amplitude = 0.45, EasingMode = EasingMode.EaseOut });
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(250)));
        _last = DateTime.Now;
        _tick.Start();
    }

    /// <summary>Shrinks away and hides.</summary>
    public void Leave()
    {
        if (!IsVisible || _leaving) return;
        _leaving = true;
        Pop(0.2, 320, new CubicEase { EasingMode = EasingMode.EaseIn });
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(320));
        fade.Completed += (_, _) => { if (_leaving) { Hide(); _tick.Stop(); } };
        BeginAnimation(OpacityProperty, fade);
    }

    private void Pop(double to, int ms, IEasingFunction ease)
    {
        _popT.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
        _popT.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease });
    }

    private void Step()
    {
        var now = DateTime.Now;
        var dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        var t = Environment.TickCount64 / 1000.0;

        // follow the pill: sit just left of it, level with its middle
        // hidden with the pill (full-screen apps, the privacy screen)
        if (_anchor() is not { } r) { _root.Visibility = Visibility.Hidden; return; }
        _root.Visibility = Visibility.Visible;
        var tx = r.Left - Core / 2 - 12 - Box / 2;
        var ty = r.Top + r.Height / 2 - Box / 2;
        if (double.IsNaN(_x)) { _x = tx; _y = ty; }
        var k = 1 - Math.Pow(0.001, dt);
        _x += (tx - _x) * k; _y += (ty - _y) * k;
        Left = Math.Round(_x); Top = Math.Round(_y);

        // how fast the colours swirl and how big the ball gets
        var level = Math.Clamp(_level(), 0, 1);
        double spin, target, reach;
        switch (State)
        {
            case Mode.Speaking: spin = 3.4; target = 1.05 + 0.14 * Math.Abs(Math.Sin(t * 6.1 + Math.Sin(t * 2.3) * 1.5)); reach = 0.3; break;
            case Mode.Listening: spin = 1.3 + level * 2.6; target = 0.92 + 0.34 * level; reach = 0.2 + level * 0.12; break;
            default: spin = 0.6; target = 0.86 + 0.05 * Math.Sin(t * 3); reach = 0.16; break;
        }
        _swell += (target - _swell) * Math.Min(1, dt * (target > _swell ? 16 : 5));   // quick to swell, slow to settle
        _swellT.ScaleX = _swellT.ScaleY = _swell;
        for (int i = 0; i < 4; i++)
        {
            _angle[i] += _speed[i] * spin * dt;
            var off = Core * (reach + 0.06 * Math.Sin(t * (1.3 + i * 0.4) + i));
            _blobMove[i].X = Math.Cos(_angle[i]) * off;
            _blobMove[i].Y = Math.Sin(_angle[i]) * off;
        }

        // the halo takes the colour of the blob nearest the front, and glows brighter as it swells
        var front = 0; var best = double.MinValue;
        for (int i = 0; i < 4; i++) if (_blobMove[i].Y > best) { best = _blobMove[i].Y; front = i; }
        var hc = Colors_[front];
        var cur = _haloCore.Color;
        _haloCore.Color = Color.FromArgb((byte)Math.Clamp(70 + (_swell - 0.85) * 300, 50, 170),
            (byte)(cur.R + (hc.R - cur.R) * dt * 3), (byte)(cur.G + (hc.G - cur.G) * dt * 3), (byte)(cur.B + (hc.B - cur.B) * dt * 3));

        // ripples while it talks
        if (State == Mode.Speaking && t >= _nextRing)
        {
            _nextRing = t + 0.65;
            var i = _ringAge[0] > _ringAge[1] ? 0 : 1;
            _ringAge[i] = 0;
        }
        for (int i = 0; i < 2; i++)
        {
            _ringAge[i] += dt;
            var a = _ringAge[i] / 1.1;
            var (ring, s) = _rings[i];
            if (a >= 1) { if (ring.Opacity != 0) ring.Opacity = 0; continue; }
            s.ScaleX = s.ScaleY = _swell * (1 + a * 1.25);
            ring.Opacity = 0.7 * (1 - a);
        }
    }
}
