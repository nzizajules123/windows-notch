using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace WindowsNotch.UI;

/// <summary>
/// Jango (<see cref="JangoView"/>) sitting beside the pill: he follows the notch, looks at your mouse, and clicks go
/// through everywhere but him. Drawn by the graphics card on a 20 fps Background-priority timer, so the notch's own
/// clicks and animations always come first.
/// </summary>
public sealed class JangoWindow : Window
{
    public enum Activity { Idle, Listening, Thinking, Talking }

    private const double Size = 104;           // on screen (DIPs)
    private readonly JangoView _view = new() { Width = Size, Height = Size };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(50) };   // 20 fps (a third of the cost of 30)
    private readonly Func<Rect?> _anchor;      // where the pill is, in screen DIPs (null = hide)
    private DateTime _last = DateTime.Now;
    private double _x = double.NaN, _y = double.NaN, _lookX, _lookY;

    public Activity Doing { get => (Activity)_view.Doing; set => _view.Doing = (JangoView.Activity)value; }
    public bool Dancing { get => _view.Dancing; set => _view.Dancing = value; }
    public bool Sleepy { get => _view.Sleepy; set => _view.Sleepy = value; }
    /// <summary>Holiday clothes: "santa", "party" or "".</summary>
    public string Outfit { get => _view.Outfit; set => _view.Outfit = value; }
    /// <summary>Clicked: the window starts or stops a chat.</summary>
    public event Action? Clicked;

    public JangoWindow(Func<Rect?> anchor)
    {
        _anchor = anchor;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
        Width = Size + 8; Height = Size + 8; Left = -400; Top = -400;
        _view.Cursor = Cursors.Hand;
        _view.ToolTip = "Jango · click to talk";
        Content = new Grid { Children = { _view } };
        _view.MouseLeftButtonUp += (_, _) => { React("happy"); Clicked?.Invoke(); };
        SourceInitialized += (_, _) =>
        {
            // a tool window that never takes focus (like the notch itself)
            var h = new WindowInteropHelper(this).Handle;
            var ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
        };
        // a steady tick (CompositionTarget.Rendering would keep WPF redrawing everything at the screen's rate)
        _tick.Tick += OnFrame;
        _tick.Start();
        Closed += (_, _) => _tick.Stop();
    }

    /// <summary>A quick reaction: "surprised" (a jump, for notifications), "happy", "love".</summary>
    public void React(string mood) => _view.React(mood);

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        var dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;

        // stay beside the pill
        if (_anchor() is not { } r) { if (IsVisible) Hide(); return; }
        if (!IsVisible) Show();
        var tx = r.Right + 4;
        var ty = Math.Max(0, r.Top + r.Height / 2 - Size / 2 - 2);
        if (double.IsNaN(_x)) { _x = tx; _y = ty; }
        var k = 1 - Math.Pow(0.002, dt);
        _x += (tx - _x) * k; _y += (ty - _y) * k;
        Left = Math.Round(_x); Top = Math.Round(_y);

        // where's the mouse (relative to him, -1..1)
        if (Native.GetCursorPos(out var p))
        {
            var src = PresentationSource.FromVisual(this);
            var m = src?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
            var c = m.Transform(new Point(p.X, p.Y));
            _lookX = Math.Clamp((c.X - (Left + Width / 2)) / 600, -1, 1);
            _lookY = Math.Clamp((c.Y - (Top + Height / 2)) / 400, -1, 1);
        }
        _view.Step(_lookX, _lookY);
    }
}
