using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WindowsNotch.UI;

/// <summary>
/// The AI's Liquid-Glass Voice Orb for Windows: a clean, physical, semi-transparent solid-liquid
/// sphere at the top-center of the screen during live AI voice chats, replacing the top notch pill
/// while you talk, with a compact frosted-glass caption pill underneath.
///
/// Matches the Android LiquidOrb.kt design:
/// - Spring-damper capillary surface-tension ripples driven by live voice energy
/// - Swirling internal iridescent liquid density lobes & soft standing-wave light ribbons
/// - Luminous core singularity, prismatic Fresnel glass rim, top-left lens specular & bottom caustic
/// - Click the orb anytime to end the live chat.
/// </summary>
public sealed class VoiceOrb : Window
{
    public enum Mode { Connecting, Listening, Speaking }

    private const double WinW = 340;
    private const double WinH = 160;
    private const double OrbCanvasSize = 104;

    private readonly Func<Rect?> _anchor;
    private readonly Func<double> _level;
    private readonly Action? _onTapStop;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly ScaleTransform _popT = new(0.25, 0.25);
    private readonly OrbCanvas _orbCanvas = new();
    private readonly TextBlock _captionText;
    private readonly Grid _root;

    private DateTime _last = DateTime.Now;
    private double _x = double.NaN, _y = double.NaN;
    private bool _leaving;

    public Mode State { get; set; } = Mode.Connecting;

    public string? Caption
    {
        get => _caption;
        set
        {
            _caption = value;
            UpdateCaptionText();
        }
    }
    private string? _caption;

    /// <param name="anchor">The top-center anchor rect in screen DIPs (null = hide during lock/standby).</param>
    /// <param name="level">Current voice loudness, 0..1.</param>
    /// <param name="onTapStop">Optional callback when the user clicks the orb to stop talking.</param>
    public VoiceOrb(Func<Rect?> anchor, Func<double> level, Action? onTapStop = null)
    {
        _anchor = anchor;
        _level = level;
        _onTapStop = onTapStop;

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

        var stack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 6, 0, 0),
        };

        _orbCanvas.Width = OrbCanvasSize;
        _orbCanvas.Height = OrbCanvasSize;
        _orbCanvas.Cursor = Cursors.Hand;
        _orbCanvas.ToolTip = "Click to stop talking";
        _orbCanvas.MouseLeftButtonUp += (_, _) =>
        {
            _orbCanvas.InjectRipple();
            _onTapStop?.Invoke();
        };
        stack.Children.Add(_orbCanvas);

        _captionText = new TextBlock
        {
            Text = "Connecting…",
            Foreground = new SolidColorBrush(Color.FromArgb(0xF2, 0xF5, 0xF7, 0xFF)),
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 280,
        };

        var capPill = new Border
        {
            Margin = new Thickness(0, 2, 0, 0),
            Padding = new Thickness(12, 5, 12, 5),
            CornerRadius = new CornerRadius(14),
            HorizontalAlignment = HorizontalAlignment.Center,
            BorderThickness = new Thickness(0.9),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x45, 0xFF, 0xFF, 0xFF)),
            Background = new LinearGradientBrush(
                Color.FromArgb(0xA4, 0x14, 0x18, 0x26),
                Color.FromArgb(0xC0, 0x0A, 0x0D, 0x16),
                90),
            Child = _captionText,
        };
        stack.Children.Add(capPill);

        _root = new Grid
        {
            Width = WinW,
            Height = WinH,
            RenderTransformOrigin = new Point(0.5, 0.25),
            RenderTransform = _popT,
        };
        _root.Children.Add(stack);
        Content = _root;

        SourceInitialized += (_, _) =>
            Native.AddExStyle(new WindowInteropHelper(this).Handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        _tick.Tick += (_, _) => Step();
        Closed += (_, _) => _tick.Stop();
    }

    private void UpdateCaptionText()
    {
        if (!string.IsNullOrWhiteSpace(_caption))
        {
            _captionText.Text = _caption;
            return;
        }
        _captionText.Text = State switch
        {
            Mode.Connecting => "Connecting…",
            Mode.Speaking => "Speaking…",
            _ => "Listening…",
        };
    }

    /// <summary>Pops in smoothly at the top-center of the screen.</summary>
    public void Appear()
    {
        _leaving = false;
        UpdateCaptionText();
        if (!IsVisible) { _x = double.NaN; Show(); }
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

        // Center directly where the top notch pill sits
        var tx = r.Left + r.Width / 2.0 - WinW / 2.0;
        var ty = Math.Max(4, r.Top - 2);
        if (double.IsNaN(_x)) { _x = tx; _y = ty; }
        var k = 1 - Math.Pow(0.0005, dt);
        _x += (tx - _x) * k;
        _y += (ty - _y) * k;
        Left = Math.Round(_x);
        Top = Math.Round(_y);

        UpdateCaptionText();
        _orbCanvas.Advance(dt, State, Math.Clamp(_level(), 0, 1));
    }

    /// <summary>Custom WPF DrawingContext renderer for the clean Liquid-Glass Orb.</summary>
    private sealed class OrbCanvas : FrameworkElement
    {
        private double _phase;
        private double _energy;
        private double _energyVel;
        private double _rippleImpulse;
        private double _prevTarget;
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
                Mode.Speaking => 0.62 * (0.72 + 0.28 * Math.Abs(Math.Sin(t * 5.8 + Math.Sin(t * 2.4) * 1.4))),
                Mode.Listening => Math.Max(0.14, rawLevel),
                _ => 0.16 + 0.05 * Math.Sin(t * 2.8),
            };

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

            _phase += dt * (1.15 + _energy * 2.1);
            InvalidateVisual();
        }

        private static Color WithA(Color c, double a) =>
            Color.FromArgb((byte)Math.Clamp(a * 255, 0, 255), c.R, c.G, c.B);

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth;
            var h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            var cx = w / 2.0;
            var cy = h / 2.0;
            var e = Math.Clamp(_energy, 0, 1.25);
            var speaking = _mode == Mode.Speaking;
            var connecting = _mode == Mode.Connecting;

            var baseR = Math.Min(w, h) * (0.31 + e * 0.044);
            var wobbleAmp = baseR * ((speaking ? 0.036 : 0.018) + e * 0.040 + _rippleImpulse * 0.052);

            var cCyan = connecting ? Color.FromRgb(0x7D, 0xD3, 0xFC)
                : speaking ? Color.FromRgb(0x38, 0xF2, 0xFF)
                : Color.FromRgb(0x22, 0xD3, 0xEE);
            var cViolet = connecting ? Color.FromRgb(0xA7, 0x8B, 0xFA)
                : speaking ? Color.FromRgb(0x9B, 0x5C, 0xFF)
                : Color.FromRgb(0x63, 0x66, 0xF1);
            var cMagenta = connecting ? Color.FromRgb(0x38, 0xBD, 0xF8)
                : speaking ? Color.FromRgb(0xFF, 0x4F, 0xD8)
                : Color.FromRgb(0x34, 0xD3, 0x99);
            var cGold = Color.FromRgb(0xFF, 0xC0, 0x78);

            // 1. Soft atmospheric glow behind the glass sphere
            var auraR = baseR * 1.52;
            var auraBrush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(WithA(cCyan, 0.26 + e * 0.16), 0.0),
                    new GradientStop(WithA(cViolet, 0.15 + e * 0.10), 0.45),
                    new GradientStop(WithA(cMagenta, 0.06 + e * 0.05), 0.75),
                    new GradientStop(Colors.Transparent, 1.0),
                },
            };
            dc.DrawEllipse(auraBrush, null, new Point(cx, cy), auraR, auraR);

            // 2. Coupled capillary surface-tension contour (clean liquid circle with damped ripples)
            const int steps = 64;
            var contour = new StreamGeometry();
            using (var g = contour.Open())
            {
                for (int i = 0; i <= steps; i++)
                {
                    var a = (i / (double)steps) * Math.PI * 2.0;
                    var m2 = Math.Sin(a * 2 + _phase * 1.6) * 0.34;
                    var m3 = Math.Cos(a * 3 - _phase * 2.1) * 0.32;
                    var m4 = Math.Sin(a * 4 + _phase * 2.9) * (0.20 + _rippleImpulse * 0.22);
                    var m5 = Math.Cos(a * 5 - _phase * 3.4) * (0.14 + _rippleImpulse * 0.18);
                    var rad = baseR + wobbleAmp * (m2 + m3 + m4 + m5);
                    var pt = new Point(cx + Math.Cos(a) * rad, cy + Math.Sin(a) * rad);
                    if (i == 0) g.BeginFigure(pt, isFilled: true, isClosed: true);
                    else g.LineTo(pt, isStroked: true, isSmoothJoin: true);
                }
            }
            contour.Freeze();

            // 3. Semi-transparent crystal core + inner fluid & standing-wave design
            dc.PushClip(contour);

            var coreBrush = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.38, 0.36),
                Center = new Point(0.5, 0.5),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x6E, 0x16, 0x1F, 0x38), 0.0),
                    new GradientStop(Color.FromArgb(0xA0, 0x0D, 0x12, 0x24), 0.58),
                    new GradientStop(Color.FromArgb(0xC6, 0x07, 0x0A, 0x14), 1.0),
                },
            };
            dc.DrawRectangle(coreBrush, null, new Rect(0, 0, w, h));

            // Swirling internal liquid density lobes
            var orbitR = baseR * (0.30 + e * 0.14);
            void DrawLobe(Point p, double r, Color col, double alpha)
            {
                var lb = new RadialGradientBrush
                {
                    GradientStops =
                    {
                        new GradientStop(WithA(col, alpha), 0.0),
                        new GradientStop(WithA(col, alpha * 0.22), 0.55),
                        new GradientStop(Colors.Transparent, 1.0),
                    },
                };
                dc.DrawEllipse(lb, null, p, r, r);
            }

            DrawLobe(new Point(cx + Math.Cos(_phase * 1.05) * orbitR, cy + Math.Sin(_phase * 1.25) * orbitR), baseR * 0.92, cCyan, 0.68);
            DrawLobe(new Point(cx + Math.Cos(_phase * 0.88 + 2.09) * orbitR, cy + Math.Sin(_phase * 1.12 + 2.09) * orbitR), baseR * 0.88, cViolet, 0.66);
            DrawLobe(new Point(cx + Math.Cos(-_phase * 1.18 + 4.18) * orbitR * 0.92, cy + Math.Sin(-_phase * 0.92 + 4.18) * orbitR * 0.92), baseR * 0.80, cMagenta, 0.58);

            // Inner standing-wave light ribbons inside the liquid core
            for (int wIdx = 0; wIdx < 2; wIdx++)
            {
                var freq = wIdx == 0 ? 3.0 : 5.0;
                var amp = baseR * (0.14 + e * 0.22) * (wIdx == 0 ? 1.0 : 0.72);
                var wPhase = _phase * (wIdx == 0 ? 2.6 : -3.1) + wIdx * 1.4;
                var wGeo = new StreamGeometry();
                using (var wg = wGeo.Open())
                {
                    for (int j = 0; j <= 36; j++)
                    {
                        var u = (j / 36.0) * 2.0 - 1.0;
                        var env = Math.Max(0, 1.0 - u * u);
                        var pt = new Point(cx + u * baseR * 0.92, cy + Math.Sin(u * freq * Math.PI + wPhase) * amp * env);
                        if (j == 0) wg.BeginFigure(pt, isFilled: false, isClosed: false);
                        else wg.LineTo(pt, isStroked: true, isSmoothJoin: true);
                    }
                }
                wGeo.Freeze();
                var wBrush = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0.5),
                    EndPoint = new Point(1, 0.5),
                    GradientStops =
                    {
                        new GradientStop(Colors.Transparent, 0.0),
                        new GradientStop(WithA(wIdx == 0 ? cCyan : cMagenta, 0.62 + e * 0.25), 0.28),
                        new GradientStop(WithA(Colors.White, 0.78), 0.50),
                        new GradientStop(WithA(wIdx == 0 ? cViolet : cGold, 0.55), 0.72),
                        new GradientStop(Colors.Transparent, 1.0),
                    },
                };
                var wPen = new Pen(wBrush, 1.35 + e * 0.55) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawGeometry(null, wPen, wGeo);
            }

            // Luminous core singularity
            var coreR = baseR * (0.20 + e * 0.12) * 1.8;
            var singBrush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(WithA(Colors.White, 0.88), 0.0),
                    new GradientStop(WithA(cCyan, 0.35), 0.45),
                    new GradientStop(Colors.Transparent, 1.0),
                },
            };
            dc.DrawEllipse(singBrush, null, new Point(cx, cy), coreR, coreR);

            // Bottom-right internal refractive caustic
            var causticBrush = new RadialGradientBrush
            {
                GradientStops =
                {
                    new GradientStop(WithA(cCyan, 0.45), 0.0),
                    new GradientStop(Colors.Transparent, 1.0),
                },
            };
            dc.DrawEllipse(causticBrush, null, new Point(cx + baseR * 0.26, cy + baseR * 0.48), baseR * 0.53, baseR * 0.34);

            // Physical top-left glossy specular lens crescent
            var specBrush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(WithA(Colors.White, 0.74), 0.0),
                    new GradientStop(WithA(Colors.White, 0.16), 0.48),
                    new GradientStop(Colors.Transparent, 1.0),
                },
                new Point(0.15, 0.05),
                new Point(0.85, 0.95));
            dc.PushTransform(new RotateTransform(-20, cx - baseR * 0.17, cy - baseR * 0.48));
            dc.DrawEllipse(specBrush, null, new Point(cx - baseR * 0.17, cy - baseR * 0.48), baseR * 0.39, baseR * 0.23);
            dc.Pop();

            // Crisp specular lens pinpoint glint
            dc.DrawEllipse(new SolidColorBrush(WithA(Colors.White, 0.92)), null, new Point(cx - baseR * 0.34, cy - baseR * 0.42), baseR * 0.085, baseR * 0.085);

            dc.Pop(); // end clip

            // 4. Prismatic chromatic-dispersion Fresnel rim
            var rimBrush = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new GradientStop(WithA(Colors.White, 0.82), 0.0),
                    new GradientStop(WithA(cCyan, 0.55), 0.28),
                    new GradientStop(WithA(cViolet, 0.48), 0.55),
                    new GradientStop(WithA(cMagenta, 0.52), 0.80),
                    new GradientStop(WithA(Colors.White, 0.32), 1.0),
                },
                new Point(0, 0),
                new Point(1, 1));
            dc.DrawGeometry(null, new Pen(rimBrush, 1.45), contour);
        }
    }
}
