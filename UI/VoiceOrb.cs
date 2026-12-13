using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WindowsNotch.UI;

/// <summary>
/// Standalone floating Liquid-Aurora Voice Orb for Windows live AI voice chats.
/// Displays ONLY the orb (no notch pill, no dark backdrop, no caption box), with a rich
/// animated aurora mesh gradient that comes alive while talking, and smoothly shrinks into
/// a compact orb at the top edge whenever any app is maximized so it never blocks your view.
/// Click the orb anytime to end the live chat.
/// </summary>
public sealed class VoiceOrb : Window
{
    public enum Mode { Connecting, Listening, Speaking }

    private const double WinW = 136;
    private const double WinH = 136;
    private const double OrbCanvasSize = 128;
    private const double CompactScale = 0.44;

    private readonly Func<Rect?> _anchor;
    private readonly Func<double> _level;
    private readonly Action? _onTapStop;
    private readonly Func<bool>? _isMaximizedApp;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly ScaleTransform _popT = new(0.25, 0.25);
    private readonly ScaleTransform _sizeT = new(1.0, 1.0);
    private readonly OrbCanvas _orbCanvas = new();
    private readonly Grid _root;

    private DateTime _last = DateTime.Now;
    private double _x = double.NaN, _y = double.NaN;
    private double _compact;
    private bool _maxCached;
    private int _maxPollCounter;
    private bool _leaving;

    public IntPtr Handle { get; private set; }
    public Mode State { get; set; } = Mode.Connecting;

    /// <param name="anchor">The top-center anchor rect in screen DIPs (null = hide during lock/standby).</param>
    /// <param name="level">Current voice loudness, 0..1.</param>
    /// <param name="onTapStop">Optional callback when the user clicks the orb to stop talking.</param>
    /// <param name="isMaximizedApp">Returns true when a foreground app is maximized/fullscreen so the orb shrinks.</param>
    public VoiceOrb(Func<Rect?> anchor, Func<double> level, Action? onTapStop = null, Func<bool>? isMaximizedApp = null)
    {
        _anchor = anchor;
        _level = level;
        _onTapStop = onTapStop;
        _isMaximizedApp = isMaximizedApp;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        Width = WinW;
        Height = WinH;
        Left = -600;
        Top = -600;

        _orbCanvas.Width = OrbCanvasSize;
        _orbCanvas.Height = OrbCanvasSize;
        _orbCanvas.HorizontalAlignment = HorizontalAlignment.Center;
        _orbCanvas.VerticalAlignment = VerticalAlignment.Center;
        _orbCanvas.Cursor = Cursors.Hand;
        _orbCanvas.ToolTip = "Click to stop talking";
        _orbCanvas.MouseLeftButtonUp += (_, _) =>
        {
            _orbCanvas.InjectRipple();
            _onTapStop?.Invoke();
        };

        var tg = new TransformGroup();
        tg.Children.Add(_sizeT);
        tg.Children.Add(_popT);

        _root = new Grid
        {
            Width = WinW,
            Height = WinH,
            Background = Brushes.Transparent,
            RenderTransformOrigin = new Point(0.5, 0.14),
            RenderTransform = tg,
        };
        _root.Children.Add(_orbCanvas);
        Content = _root;

        SourceInitialized += (_, _) =>
        {
            Handle = new WindowInteropHelper(this).Handle;
            Native.AddExStyle(Handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        };
        _tick.Tick += (_, _) => Step();
        Closed += (_, _) => _tick.Stop();
    }

    /// <summary>Pops in smoothly at the top-center of the screen.</summary>
    public void Appear()
    {
        _leaving = false;
        _maxCached = _isMaximizedApp?.Invoke() == true;
        if (!IsVisible)
        {
            _x = double.NaN;
            _compact = _maxCached ? 1.0 : 0.0;
            var s = 1.0 - _compact * (1.0 - CompactScale);
            _sizeT.ScaleX = s;
            _sizeT.ScaleY = s;
            Show();
        }
        Pop(1, 380, new BackEase { Amplitude = 0.35, EasingMode = EasingMode.EaseOut });
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(240)));
        _last = DateTime.Now;
        _tick.Start();
    }

    /// <summary>Shrinks away and hides.</summary>
    public void Leave()
    {
        if (!IsVisible || _leaving) return;
        _leaving = true;
        Pop(0.25, 280, new CubicEase { EasingMode = EasingMode.EaseIn });
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(280));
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
        var dt = Math.Clamp((now - _last).TotalSeconds, 0.001, 0.05);
        _last = now;

        if (_anchor() is not { } r)
        {
            _root.Visibility = Visibility.Hidden;
            return;
        }
        _root.Visibility = Visibility.Visible;

        // Poll foreground maximized state every ~165ms and smoothly resize the orb
        if (++_maxPollCounter >= 5)
        {
            _maxPollCounter = 0;
            _maxCached = _isMaximizedApp?.Invoke() == true;
        }
        var targetCompact = _maxCached ? 1.0 : 0.0;
        _compact += (targetCompact - _compact) * (1.0 - Math.Pow(0.00015, dt));
        var scale = 1.0 - _compact * (1.0 - CompactScale);
        _sizeT.ScaleX = scale;
        _sizeT.ScaleY = scale;

        // Center horizontally at the top of the screen; tuck closer to the top edge when compact
        var tx = r.Left + r.Width / 2.0 - WinW / 2.0;
        var normalY = Math.Max(0, r.Top - 8);
        var compactY = -6.0;
        var ty = normalY + (compactY - normalY) * _compact;

        if (double.IsNaN(_x)) { _x = tx; _y = ty; }
        var k = 1 - Math.Pow(0.0005, dt);
        _x += (tx - _x) * k;
        _y += (ty - _y) * k;
        Left = Math.Round(_x);
        Top = Math.Round(_y);

        _orbCanvas.Advance(dt, State, Math.Clamp(_level(), 0, 1));
    }

    /// <summary>Custom WPF DrawingContext renderer for the Liquid-Aurora Voice Orb.</summary>
    private sealed class OrbCanvas : FrameworkElement
    {
        private double _phase;
        private double _energy;
        private double _energyVel;
        private double _rippleImpulse;
        private double _prevTarget;
        private double _speakBlend;
        private double _connectBlend = 1.0;
        private Mode _mode = Mode.Connecting;

        public void InjectRipple()
        {
            _energyVel += 3.8;
            _rippleImpulse = 1.1;
        }

        public void Advance(double dt, Mode mode, double rawLevel)
        {
            _mode = mode;
            var t = Environment.TickCount64 / 1000.0;
            var target = mode switch
            {
                Mode.Speaking => 0.66 * (0.70 + 0.30 * Math.Abs(Math.Sin(t * 5.6 + Math.Sin(t * 2.3) * 1.45))),
                Mode.Listening => Math.Max(0.14, rawLevel),
                _ => 0.18 + 0.05 * Math.Sin(t * 2.6),
            };

            // Smooth palette cross-fade between Connecting, Listening, and Speaking
            var blendK = 1.0 - Math.Pow(0.002, dt);
            _speakBlend += ((mode == Mode.Speaking ? 1.0 : 0.0) - _speakBlend) * blendK;
            _connectBlend += ((mode == Mode.Connecting ? 1.0 : 0.0) - _connectBlend) * blendK;

            // Underdamped spring-damper fluid physics
            const double k = 140.0;
            const double d = 11.5;
            var acc = (target - _energy) * k - _energyVel * d;
            _energyVel += acc * dt;
            _energy = Math.Clamp(_energy + _energyVel * dt, 0, 1.3);

            var delta = target - _prevTarget;
            if (delta > 0.07) _rippleImpulse = Math.Min(1.2, _rippleImpulse + delta * 1.35);
            _prevTarget = target;
            _rippleImpulse *= Math.Max(0, 1 - dt * 3.2);

            _phase += dt * (1.25 + _energy * 2.35);
            InvalidateVisual();
        }

        private static Color WithA(Color c, double a) =>
            Color.FromArgb((byte)Math.Clamp(a * 255, 0, 255), c.R, c.G, c.B);

        private static Color Lerp(Color a, Color b, double t)
        {
            t = Math.Clamp(t, 0, 1);
            return Color.FromRgb(
                (byte)(a.R + (b.R - a.R) * t),
                (byte)(a.G + (b.G - a.G) * t),
                (byte)(a.B + (b.B - a.B) * t));
        }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth;
            var h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            var cx = w / 2.0;
            var cy = h / 2.0;
            var e = Math.Clamp(_energy, 0, 1.25);
            var sb = _speakBlend;
            var cb = _connectBlend;

            var baseR = Math.Min(w, h) * (0.305 + e * 0.042);
            var wobbleAmp = baseR * ((0.018 + sb * 0.020) + e * 0.038 + _rippleImpulse * 0.048);

            // Smoothly blended aurora palettes:
            // Listening: radiant sapphire -> sky cyan -> mint teal -> periwinkle
            // Speaking:  vivid electric violet -> neon magenta -> electric cyan -> solar coral-gold
            // Connecting: soft twilight indigo -> ice cyan -> lavender
            var cBase1 = Lerp(Color.FromRgb(0x16, 0x3B, 0x8F), Color.FromRgb(0x3B, 0x1D, 0x8F), sb);
            var cBase2 = Lerp(Color.FromRgb(0x02, 0x84, 0xC7), Color.FromRgb(0xA8, 0x24, 0xB8), sb);
            var cBase3 = Lerp(Color.FromRgb(0x0D, 0x94, 0x88), Color.FromRgb(0xEC, 0x48, 0x99), sb);
            var cBase4 = Lerp(Color.FromRgb(0x4F, 0x46, 0xE5), Color.FromRgb(0x06, 0xD6, 0xF2), sb);

            var cPrimary = Lerp(Color.FromRgb(0x38, 0xBD, 0xF8), Color.FromRgb(0x00, 0xF5, 0xFF), sb);
            var cSecondary = Lerp(Color.FromRgb(0x81, 0x8C, 0xF8), Color.FromRgb(0xFF, 0x3C, 0xAC), sb);
            var cTertiary = Lerp(Color.FromRgb(0x2D, 0xD4, 0xBF), Color.FromRgb(0x8B, 0x5C, 0xF6), sb);
            var cAccent = Lerp(Color.FromRgb(0xA5, 0xF3, 0xFC), Color.FromRgb(0xFF, 0xBE, 0x5C), sb);

            if (cb > 0.01)
            {
                cBase1 = Lerp(cBase1, Color.FromRgb(0x1E, 0x1B, 0x4B), cb);
                cBase2 = Lerp(cBase2, Color.FromRgb(0x43, 0x38, 0xCA), cb);
                cBase3 = Lerp(cBase3, Color.FromRgb(0x0E, 0xA5, 0xE9), cb);
                cPrimary = Lerp(cPrimary, Color.FromRgb(0x7D, 0xD3, 0xFC), cb);
                cSecondary = Lerp(cSecondary, Color.FromRgb(0xC0, 0x84, 0xFC), cb);
            }

            // 1. Soft vibrant outer atmospheric halo (never clips canvas bounds)
            var auraR = Math.Min(cx - 1, baseR * (1.42 + e * 0.14));
            var auraBrush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(WithA(cPrimary, 0.34 + e * 0.18), 0.0),
                    new GradientStop(WithA(cSecondary, 0.22 + e * 0.14), 0.48),
                    new GradientStop(WithA(cTertiary, 0.08 + e * 0.06), 0.78),
                    new GradientStop(Colors.Transparent, 1.0),
                },
            };
            dc.DrawEllipse(auraBrush, null, new Point(cx, cy), auraR, auraR);

            // 2. Organic coupled capillary surface-tension contour
            const int steps = 64;
            var contour = new StreamGeometry();
            using (var g = contour.Open())
            {
                for (int i = 0; i <= steps; i++)
                {
                    var a = (i / (double)steps) * Math.PI * 2.0;
                    var m2 = Math.Sin(a * 2 + _phase * 1.55) * 0.34;
                    var m3 = Math.Cos(a * 3 - _phase * 2.05) * 0.32;
                    var m4 = Math.Sin(a * 4 + _phase * 2.85) * (0.20 + _rippleImpulse * 0.22);
                    var m5 = Math.Cos(a * 5 - _phase * 3.35) * (0.14 + _rippleImpulse * 0.18);
                    var rad = baseR + wobbleAmp * (m2 + m3 + m4 + m5);
                    var pt = new Point(cx + Math.Cos(a) * rad, cy + Math.Sin(a) * rad);
                    if (i == 0) g.BeginFigure(pt, isFilled: true, isClosed: true);
                    else g.LineTo(pt, isStroked: true, isSmoothJoin: true);
                }
            }
            contour.Freeze();

            // 3. Luminous rotating aurora mesh-gradient core
            dc.PushClip(contour);

            var gradAngle = _phase * 0.65;
            var gx = Math.Cos(gradAngle) * 0.5;
            var gy = Math.Sin(gradAngle) * 0.5;
            var baseGrad = new LinearGradientBrush
            {
                StartPoint = new Point(0.5 - gx, 0.5 - gy),
                EndPoint = new Point(0.5 + gx, 0.5 + gy),
                GradientStops =
                {
                    new GradientStop(WithA(cBase1, 0.94), 0.0),
                    new GradientStop(WithA(cBase2, 0.92), 0.36),
                    new GradientStop(WithA(cBase3, 0.92), 0.70),
                    new GradientStop(WithA(cBase4, 0.95), 1.0),
                },
            };
            dc.DrawRectangle(baseGrad, null, new Rect(0, 0, w, h));

            // 4 swirling translucent aurora plasma clouds
            var orbitR = baseR * (0.34 + e * 0.16);
            void DrawCloud(Point p, double r, Color col, double alpha)
            {
                var lb = new RadialGradientBrush
                {
                    GradientStops =
                    {
                        new GradientStop(WithA(col, alpha), 0.0),
                        new GradientStop(WithA(col, alpha * 0.36), 0.52),
                        new GradientStop(Colors.Transparent, 1.0),
                    },
                };
                dc.DrawEllipse(lb, null, p, r, r);
            }

            DrawCloud(new Point(cx + Math.Cos(_phase * 1.08) * orbitR, cy + Math.Sin(_phase * 1.28) * orbitR),
                baseR * (0.94 + e * 0.10), cPrimary, 0.76 + e * 0.12);
            DrawCloud(new Point(cx + Math.Cos(_phase * 0.86 + 2.1) * orbitR, cy + Math.Sin(_phase * 1.14 + 2.1) * orbitR),
                baseR * (0.92 + e * 0.12), cSecondary, 0.74 + sb * 0.14);
            DrawCloud(new Point(cx + Math.Cos(-_phase * 1.16 + 4.2) * orbitR * 0.92, cy + Math.Sin(-_phase * 0.94 + 4.2) * orbitR * 0.92),
                baseR * 0.86, cTertiary, 0.68);
            DrawCloud(new Point(cx + Math.Cos(_phase * 1.42 + 5.2) * orbitR * 0.78, cy + Math.Sin(-_phase * 1.32 + 5.2) * orbitR * 0.78),
                baseR * (0.68 + e * 0.16), cAccent, 0.42 + sb * 0.28 + e * 0.15);

            // Subtle 3D spherical inner edge vignette (gives glass volume without making the orb dark)
            var depthBrush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.42, 0.38),
                Center = new Point(0.5, 0.5),
                GradientStops =
                {
                    new GradientStop(Colors.Transparent, 0.0),
                    new GradientStop(Colors.Transparent, 0.64),
                    new GradientStop(Color.FromArgb(0x52, 0x0B, 0x0A, 0x26), 1.0),
                },
            };
            dc.DrawRectangle(depthBrush, null, new Rect(0, 0, w, h));

            // Silky voice-reactive plasma wave ribbons (glow layer + bright inner filament)
            for (int wIdx = 0; wIdx < 2; wIdx++)
            {
                var freq = wIdx == 0 ? 2.8 : 4.4;
                var amp = baseR * (0.12 + e * 0.24) * (wIdx == 0 ? 1.0 : 0.74);
                var wPhase = _phase * (wIdx == 0 ? 2.7 : -3.2) + wIdx * 1.5;
                var wGeo = new StreamGeometry();
                using (var wg = wGeo.Open())
                {
                    for (int j = 0; j <= 36; j++)
                    {
                        var u = (j / 36.0) * 2.0 - 1.0;
                        var env = Math.Max(0, 1.0 - u * u);
                        var pt = new Point(cx + u * baseR * 0.90, cy + Math.Sin(u * freq * Math.PI + wPhase) * amp * env);
                        if (j == 0) wg.BeginFigure(pt, isFilled: false, isClosed: false);
                        else wg.LineTo(pt, isStroked: true, isSmoothJoin: true);
                    }
                }
                wGeo.Freeze();

                // Soft outer ribbon glow
                var glowBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop(Colors.Transparent, 0.0),
                        new GradientStop(WithA(wIdx == 0 ? cPrimary : cSecondary, 0.34 + e * 0.22), 0.30),
                        new GradientStop(WithA(Colors.White, 0.45 + e * 0.18), 0.50),
                        new GradientStop(WithA(wIdx == 0 ? cAccent : cTertiary, 0.32 + e * 0.18), 0.70),
                        new GradientStop(Colors.Transparent, 1.0),
                    },
                };
                var glowPen = new Pen(glowBrush, 4.2 + e * 2.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, glowPen, wGeo);

                // Crisp bright inner filament
                var coreRibbonBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop(Colors.Transparent, 0.0),
                        new GradientStop(WithA(wIdx == 0 ? cPrimary : cAccent, 0.72 + e * 0.20), 0.28),
                        new GradientStop(WithA(Colors.White, 0.92), 0.50),
                        new GradientStop(WithA(wIdx == 0 ? cSecondary : cPrimary, 0.68), 0.72),
                        new GradientStop(Colors.Transparent, 1.0),
                    },
                };
                var corePen = new Pen(coreRibbonBrush, 1.35 + e * 0.55) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, corePen, wGeo);
            }

            // Luminous pulsing heart glow
            var coreR = baseR * (0.24 + e * 0.15) * 1.65;
            var singBrush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(WithA(Colors.White, 0.78 + e * 0.16), 0.0),
                    new GradientStop(WithA(Lerp(cPrimary, cAccent, sb * 0.5), 0.42), 0.42),
                    new GradientStop(Colors.Transparent, 1.0),
                },
            };
            dc.DrawEllipse(singBrush, null, new Point(cx, cy), coreR, coreR);

            // Bottom-right internal refractive caustic
            var causticBrush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(WithA(Lerp(cPrimary, cAccent, sb * 0.45), 0.52), 0.0),
                    new GradientStop(Colors.Transparent, 1.0),
                },
            };
            dc.DrawEllipse(causticBrush, null, new Point(cx + baseR * 0.24, cy + baseR * 0.48), baseR * 0.54, baseR * 0.34);

            // Physical top-left glossy specular lens crescent
            var specBrush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(WithA(Colors.White, 0.80), 0.0),
                    new GradientStop(WithA(Colors.White, 0.22), 0.48),
                    new GradientStop(Colors.Transparent, 1.0),
                },
                new Point(0.15, 0.05),
                new Point(0.85, 0.95));
            dc.PushTransform(new RotateTransform(-22, cx - baseR * 0.18, cy - baseR * 0.48));
            dc.DrawEllipse(specBrush, null, new Point(cx - baseR * 0.18, cy - baseR * 0.48), baseR * 0.40, baseR * 0.22);
            dc.Pop();

            // Crisp specular lens pinpoint glint
            dc.DrawEllipse(new SolidColorBrush(WithA(Colors.White, 0.95)), null,
                new Point(cx - baseR * 0.34, cy - baseR * 0.42), baseR * 0.082, baseR * 0.082);

            dc.Pop(); // end clip

            // 4. Rotating iridescent chromatic Fresnel glass rim
            var rimAngle = _phase * 0.5;
            var rx = Math.Cos(rimAngle) * 0.5;
            var ry = Math.Sin(rimAngle) * 0.5;
            var rimBrush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(WithA(Colors.White, 0.88), 0.0),
                    new GradientStop(WithA(cPrimary, 0.72), 0.26),
                    new GradientStop(WithA(cSecondary, 0.68), 0.56),
                    new GradientStop(WithA(cAccent, 0.62), 0.80),
                    new GradientStop(WithA(Colors.White, 0.48), 1.0),
                },
                new Point(0.5 - rx, 0.5 - ry),
                new Point(0.5 + rx, 0.5 + ry));
            dc.DrawGeometry(null, new Pen(rimBrush, 1.55), contour);
        }
    }
}
