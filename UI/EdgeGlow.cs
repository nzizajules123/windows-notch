using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace WindowsNotch.UI;

/// <summary>
/// A soft, flowing rainbow glow around the edges of the screen while you talk to the notch (like Siri's): it swells
/// with your voice while you speak and shimmers faster while the AI answers. Four thin click-through strips (not one
/// screen-sized window, which would cost far more to draw), 15 frames a second, only during a voice chat.
/// </summary>
public sealed class EdgeGlow
{
    public enum Mode { Connecting, Listening, Speaking }

    private const double T = 34;      // how far the glow reaches into the screen (DIPs)
    private const double Period = 1500;   // length of one rainbow cycle along the edge
    private static readonly Color[] Rainbow =
    {
        Color.FromRgb(0xFF, 0x3F, 0x86), Color.FromRgb(0xFF, 0x8A, 0x2B), Color.FromRgb(0xFF, 0xD2, 0x3F),
        Color.FromRgb(0x3F, 0xD5, 0xFF), Color.FromRgb(0x7A, 0x6C, 0xFF), Color.FromRgb(0xC8, 0x4C, 0xFF), Color.FromRgb(0xFF, 0x3F, 0x86),
    };

    private sealed class Strip
    {
        public Window W = null!;
        public LinearGradientBrush Fill = null!;
        public ScaleTransform Swell = null!;
        public double A, D;          // where it starts along the screen's edge, and which way it runs
        public bool Vertical;
    }

    private readonly List<Strip> _strips = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(66) };   // 15 fps: the rainbow is soft, steps don't show
    private readonly Func<double> _level;
    private DateTime _last = DateTime.Now;
    private double _phase, _swell = 0.6;
    private bool _shown;

    public Mode State { get; set; } = Mode.Connecting;

    /// <param name="level">your voice's loudness right now, 0..1</param>
    public EdgeGlow(Func<double> level)
    {
        _level = level;
        _tick.Tick += (_, _) => Step();
    }

    public void Show()
    {
        if (_shown) return;
        _shown = true;
        if (_strips.Count == 0) Build();
        foreach (var s in _strips)
        {
            s.W.Show();
            var w = s.W;
            var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(450));
            a.Completed += (_, _) => { if (_shown) { w.BeginAnimation(UIElement.OpacityProperty, null); w.Opacity = 1; } };
            w.BeginAnimation(UIElement.OpacityProperty, a);
        }
        _last = DateTime.Now;
        _tick.Start();
    }

    public void Hide()
    {
        if (!_shown) return;
        _shown = false;
        foreach (var s in _strips)
        {
            var w = s.W;
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(500));
            a.Completed += (_, _) => { if (!_shown) { w.Hide(); _tick.Stop(); } };
            w.BeginAnimation(UIElement.OpacityProperty, a);
        }
    }

    public void Close()
    {
        _tick.Stop();
        foreach (var s in _strips) s.W.Close();
        _strips.Clear();
        _shown = false;
    }

    private void Build()
    {
        double w = SystemParameters.PrimaryScreenWidth, h = SystemParameters.PrimaryScreenHeight;
        // around the screen clockwise: top (left→right), right (top→bottom), bottom (right→left), left (bottom→top)
        Add(new Rect(0, 0, w, T), false, 0, 1, new Point(0.5, 0), new Point(0.5, 1), new Point(0, 0));
        Add(new Rect(w - T, 0, T, h), true, w, 1, new Point(1, 0.5), new Point(0, 0.5), new Point(1, 0));
        Add(new Rect(0, h - T, w, T), false, 2 * w + h, -1, new Point(0.5, 1), new Point(0.5, 0), new Point(0, 1));
        Add(new Rect(0, 0, T, h), true, 2 * w + 2 * h, -1, new Point(0, 0.5), new Point(1, 0.5), new Point(0, 0));
    }

    private void Add(Rect r, bool vertical, double a, double d, Point edge, Point inner, Point origin)
    {
        var fill = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, SpreadMethod = GradientSpreadMethod.Repeat };
        for (int i = 0; i < Rainbow.Length; i++) fill.GradientStops.Add(new GradientStop(Rainbow[i], (double)i / (Rainbow.Length - 1)));
        // strongest right at the edge, fading into the screen
        var fade = new LinearGradientBrush { StartPoint = edge, EndPoint = inner };
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xF0, 0, 0, 0), 0));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x70, 0, 0, 0), 0.35));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 1));
        var swell = new ScaleTransform(1, 1);
        var rect = new Rectangle { Fill = fill, OpacityMask = fade, RenderTransformOrigin = origin, RenderTransform = swell, IsHitTestVisible = false };
        var win = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true,
            ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize, IsHitTestVisible = false,
            Left = r.X, Top = r.Y, Width = r.Width, Height = r.Height, Content = rect, Opacity = 0,
        };
        win.SourceInitialized += (_, _) =>
            Native.AddExStyle(new WindowInteropHelper(win).Handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 0x20 /*click-through*/);
        _strips.Add(new Strip { W = win, Fill = fill, Swell = swell, A = a, D = d, Vertical = vertical });
    }

    private void Step()
    {
        var now = DateTime.Now;
        var dt = Math.Min(0.2, (now - _last).TotalSeconds);
        _last = now;
        var t = Environment.TickCount64 / 1000.0;

        // flow speed and how far the glow reaches: your voice while you speak, a shimmer while it answers
        double speed, target;
        switch (State)
        {
            case Mode.Speaking: speed = 620; target = 0.75 + 0.25 * Math.Abs(Math.Sin(t * 5.3 + Math.Sin(t * 2.1))); break;
            case Mode.Listening: speed = 260; target = 0.45 + 0.55 * Math.Clamp(_level(), 0, 1); break;
            default: speed = 140; target = 0.5 + 0.12 * Math.Sin(t * 3); break;
        }
        _swell += (target - _swell) * Math.Min(1, dt * (target > _swell ? 14 : 4));   // quick to swell, slow to settle
        _phase += speed * dt;

        foreach (var s in _strips)
        {
            // colour at a point s along the screen's edge = rainbow((s − phase) / Period): place the gradient so the
            // colours run continuously round the corners
            var u0 = (_phase - s.A) / s.D;
            var u1 = (_phase - s.A + Period) / s.D;
            s.Fill.StartPoint = s.Vertical ? new Point(0, u0) : new Point(u0, 0);
            s.Fill.EndPoint = s.Vertical ? new Point(0, u1) : new Point(u1, 0);
            if (s.Vertical) s.Swell.ScaleX = _swell; else s.Swell.ScaleY = _swell;
        }
    }
}
