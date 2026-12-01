using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;

namespace WindowsNotch.UI;

/// <summary>
/// Jango, the notch's 3D companion (the same character as on the website): a glossy head with big eyes, pink
/// headphones and a glowing antenna, sitting beside the pill. He looks at your mouse, blinks, talks while the voice AI
/// speaks, listens and thinks, jumps at notifications, dances to music and dozes when you're away.
/// Built with WPF 3D, drawn at twice the size and scaled down for smooth edges; clicks go through everywhere but him.
/// </summary>
public sealed class JangoWindow : Window
{
    public enum Activity { Idle, Listening, Thinking, Talking }

    private const double Size = 104;           // on screen (DIPs)
    private const int Render = 208;            // drawn at 2× for smooth edges
    private readonly Viewport3D _view = new() { Width = Render, Height = Render, ClipToBounds = false };
    private readonly Image _image = new() { Width = Size, Height = Size, Stretch = Stretch.Fill };
    private readonly RenderTargetBitmap _rtb = new(Render, Render, 96, 96, PixelFormats.Pbgra32);

    private readonly Transform3DGroup _root = new();
    private readonly AxisAngleRotation3D _yaw = new(new Vector3D(0, 1, 0), 0), _pitch = new(new Vector3D(1, 0, 0), 0), _roll = new(new Vector3D(0, 0, 1), 0);
    private readonly TranslateTransform3D _float = new();
    private readonly ScaleTransform3D _squash = new(1, 1, 1);
    private readonly ScaleTransform3D[] _eyeScale = { new(1, 1, 1), new(1, 1, 1) };
    private readonly TranslateTransform3D[] _pupil = { new(), new() };
    private readonly ScaleTransform3D _mouthScale = new(1, 0.05, 1);
    private readonly ScaleTransform3D _smileScale = new(1, 1, 1);
    private readonly EmissiveMaterial _bulbGlow = new(new SolidColorBrush(Color.FromRgb(0xFF, 0x4F, 0x8F)));
    private GeometryModel3D? _mouthModel, _smileModel;
    // made once (not per frame): an open mouth glows pink so it reads on his dark face
    private static readonly Material Hidden = Frozen(new DiffuseMaterial(Brushes.Transparent));
    private static readonly Material SmileOn = Frozen(new EmissiveMaterial(Brushes.White));
    private static readonly Material MouthOn = Frozen(new MaterialGroup { Children = {
        new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0x4A, 0x0C, 0x24))),
        new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0x3F, 0x86))) } });
    private static Material Frozen(Material m) { m.Freeze(); return m; }
    private bool _mouthShown;

    private readonly Func<Rect?> _anchor;      // where the pill is, in screen DIPs (null = hide)
    private readonly Random _rng = new();
    private DateTime _last = DateTime.Now, _blinkAt = DateTime.Now.AddSeconds(2), _moodUntil, _jumpAt = DateTime.MinValue, _lastFrame;
    private double _blink, _yawNow, _pitchNow, _rollNow, _open, _lookX, _lookY, _x = double.NaN, _y = double.NaN;
    private string _mood = "";

    public Activity Doing { get; set; } = Activity.Idle;
    public bool Dancing { get; set; }
    public bool Sleepy { get; set; }
    /// <summary>Clicked: the window starts or stops a chat.</summary>
    public event Action? Clicked;

    public JangoWindow(Func<Rect?> anchor)
    {
        _anchor = anchor;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; ResizeMode = ResizeMode.NoResize;
        Width = Size + 8; Height = Size + 8; Left = -400; Top = -400;
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);
        _image.Source = _rtb;
        _image.Cursor = Cursors.Hand;
        _image.ToolTip = "Jango · click to talk";
        Content = new Grid { Children = { _image } };
        Build();
        _image.MouseLeftButtonUp += (_, _) => { React("happy"); Clicked?.Invoke(); };
        SourceInitialized += (_, _) =>
        {
            // a tool window that never takes focus (like the notch itself)
            var h = new WindowInteropHelper(this).Handle;
            var ex = Native.GetWindowLongPtr(h, Native.GWL_EXSTYLE).ToInt64();
            Native.SetWindowLongPtr(h, Native.GWL_EXSTYLE, new IntPtr(ex | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE));
        };
        CompositionTarget.Rendering += OnFrame;
        Closed += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    /// <summary>A quick reaction: "surprised" (a jump, for notifications), "happy", "love".</summary>
    public void React(string mood)
    {
        _mood = mood;
        _moodUntil = DateTime.Now.AddMilliseconds(mood == "surprised" ? 1100 : 1400);
        if (mood == "surprised") _jumpAt = DateTime.Now;
    }

    // ------------------------------------------------------------------ the model
    private static Material Glossy(Color c, double spec = 0.9, byte specPower = 60) => new MaterialGroup
    {
        Children = { new DiffuseMaterial(new SolidColorBrush(c)), new SpecularMaterial(new SolidColorBrush(Color.FromScRgb(1, (float)spec, (float)spec, (float)spec)), specPower) },
    };

    private GeometryModel3D Add(Model3DGroup g, MeshGeometry3D mesh, Material m, Transform3D? t = null)
    {
        var model = new GeometryModel3D(mesh, m) { BackMaterial = m, Transform = t ?? Transform3D.Identity };
        g.Children.Add(model);
        return model;
    }

    private void Build()
    {
        var head = new Model3DGroup();
        var glass = Glossy(Color.FromRgb(0x1B, 0x1B, 0x26), 0.85, 80);
        var white = Glossy(Colors.White, 0.6, 90);
        var dark = Glossy(Color.FromRgb(0x0C, 0x0C, 0x12), 0.9, 100);
        var pink = Glossy(Color.FromRgb(0xFF, 0x4F, 0x8F), 0.5, 40);

        Add(head, Mesh.Sphere(48, 36), glass, new ScaleTransform3D(1.25, 1.0, 1.05));   // the head

        for (int i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1 : 1;
            var eye = new Model3DGroup();
            Add(eye, Mesh.Sphere(28, 20), white, new ScaleTransform3D(0.3, 0.354, 0.19));
            var pupil = new Model3DGroup { Transform = _pupil[i] };
            Add(pupil, Mesh.Sphere(20, 14), dark, new Transform3DGroup { Children = { new ScaleTransform3D(0.135, 0.15, 0.07), new TranslateTransform3D(0, 0, 0.16) } });
            Add(pupil, Mesh.Sphere(10, 8), new EmissiveMaterial(Brushes.White), new Transform3DGroup { Children = { new ScaleTransform3D(0.042, 0.042, 0.042), new TranslateTransform3D(0.045, 0.06, 0.225) } });
            eye.Children.Add(pupil);
            eye.Transform = new Transform3DGroup { Children = { _eyeScale[i], new TranslateTransform3D(side * 0.43, 0.14, 0.84) } };
            head.Children.Add(eye);
        }

        // mouth: a smile at rest, open while talking
        _smileModel = Add(head, Mesh.Torus(0.15, 0.03, 40, 10, Math.PI * 0.8), SmileOn,
            new Transform3DGroup { Children = { _smileScale, new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 198)), new TranslateTransform3D(0, -0.3, 0.98) } });
        _mouthModel = Add(head, Mesh.Sphere(24, 16), Hidden,
            new Transform3DGroup { Children = { new ScaleTransform3D(0.15, 0.15, 0.06), _mouthScale, new TranslateTransform3D(0, -0.33, 0.97) } });

        // cheeks
        var blush = new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0x5F, 0x99)));
        foreach (var side in new[] { -1, 1 })
            Add(head, Mesh.Sphere(16, 10), blush, new Transform3DGroup { Children = { new ScaleTransform3D(0.13, 0.08, 0.02), new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), side * 38)), new TranslateTransform3D(side * 0.74, -0.2, 0.74) } });

        // antenna
        Add(head, Mesh.Cylinder(0.025, 0.42, 12), glass, new Transform3DGroup { Children = { new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), -10)), new TranslateTransform3D(0.12, 1.15, 0) } });
        Add(head, Mesh.Sphere(16, 12), new MaterialGroup { Children = { new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0xA8))), _bulbGlow } },
            new Transform3DGroup { Children = { new ScaleTransform3D(0.1, 0.1, 0.1), new TranslateTransform3D(0.17, 1.39, 0) } });

        // headphones
        Add(head, Mesh.Torus(1.31, 0.065, 64, 12, Math.PI), pink, new TranslateTransform3D(0, 0.02, 0));
        foreach (var side in new[] { -1, 1 })
        {
            Add(head, Mesh.Cylinder(0.3, 0.2, 32), pink, new Transform3DGroup { Children = { new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 90)), new TranslateTransform3D(side * 1.28, -0.02, 0) } });
            Add(head, Mesh.Torus(0.21, 0.06, 28, 10, Math.PI * 2), glass, new Transform3DGroup { Children = { new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 1, 0), 90)), new TranslateTransform3D(side * 1.39, -0.02, 0) } });
        }

        _root.Children.Add(_squash);
        _root.Children.Add(new RotateTransform3D(_pitch));
        _root.Children.Add(new RotateTransform3D(_yaw));
        _root.Children.Add(new RotateTransform3D(_roll));
        _root.Children.Add(_float);
        head.Transform = _root;

        var scene = new Model3DGroup
        {
            Children =
            {
                new AmbientLight(Color.FromRgb(0x46, 0x40, 0x50)),
                new DirectionalLight(Color.FromRgb(0xF2, 0xF2, 0xF6), new Vector3D(-0.45, -0.6, -1)),
                new PointLight(Color.FromRgb(0xFF, 0x4F, 0x8F), new Point3D(-3, 1.6, -1.6)) { Range = 12, ConstantAttenuation = 0.4 },
                new PointLight(Color.FromRgb(0x7A, 0x6C, 0xFF), new Point3D(3.2, -1.2, -1.4)) { Range = 12, ConstantAttenuation = 0.7 },
                head,
            },
        };
        _view.Children.Add(new ModelVisual3D { Content = scene });
        _view.Camera = new PerspectiveCamera(new Point3D(0, 0.15, 8.4), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 30);
        _view.Measure(new System.Windows.Size(Render, Render));
        _view.Arrange(new Rect(0, 0, Render, Render));
    }

    // ------------------------------------------------------------------ life
    private void OnFrame(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        if ((now - _lastFrame).TotalMilliseconds < 30) return;   // ~30 fps is plenty for him
        _lastFrame = now;
        var dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        var t = Environment.TickCount64 / 1000.0;

        // stay beside the pill
        var a = _anchor();
        if (a is not { } r) { if (IsVisible) Hide(); return; }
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
            var c = m.Transform(new System.Windows.Point(p.X, p.Y));
            _lookX = Math.Clamp((c.X - (Left + Width / 2)) / 600, -1, 1);
            _lookY = Math.Clamp((c.Y - (Top + Height / 2)) / 400, -1, 1);
        }

        var moodOn = now < _moodUntil;
        var happy = moodOn && _mood is "happy" or "love";
        var surprised = moodOn && _mood == "surprised";
        var thinking = Doing == Activity.Thinking;
        var sleepy = Sleepy && Doing == Activity.Idle && !Dancing && !moodOn;

        // head: toward the mouse; thinking looks up; dancing sways to a beat; sleepy nods
        var ease = 1 - Math.Pow(0.003, dt);
        var beat = Dancing ? Math.Sin(t * Math.PI * 2 * 1.9) : 0;
        _yawNow += ((_lookX * 32) + beat * 10 - _yawNow) * ease;
        _pitchNow += ((thinking ? -16 : sleepy ? 14 + Math.Sin(t * 1.3) * 4 : _lookY * 18) - _pitchNow) * ease;
        _rollNow += ((Dancing ? beat * 9 : thinking ? Math.Sin(t * 2) * 4 : 0) - _rollNow) * ease;
        _yaw.Angle = _yawNow; _pitch.Angle = _pitchNow; _roll.Angle = _rollNow;

        // float, bounce to music, jump at notifications
        var jump = (now - _jumpAt).TotalSeconds;
        var hop = jump < 0.6 ? Math.Sin(jump / 0.6 * Math.PI) * 0.45 : 0;
        _float.OffsetY = Math.Sin(t * 1.5) * 0.07 + (Dancing ? Math.Abs(beat) * 0.12 : 0) + hop;
        var squash = Dancing ? 1 - Math.Abs(Math.Cos(t * Math.PI * 1.9)) * 0.04 : 1;
        _squash.ScaleX = 2 - squash; _squash.ScaleY = squash;

        // pupils
        for (int i = 0; i < 2; i++)
        {
            _pupil[i].OffsetX = Math.Clamp(_lookX, -1, 1) * 0.08;
            _pupil[i].OffsetY = (thinking ? 0.09 : -_lookY * 0.06);
        }

        // blink, moods
        if (now > _blinkAt) { _blink = 1; _blinkAt = now.AddMilliseconds(2200 + _rng.Next(3800)); }
        _blink = Math.Max(0, _blink - dt * 7);
        var lid = Math.Sin(_blink * Math.PI);
        var sy = sleepy ? 0.3 : surprised ? 1.18 : happy ? 0.55 : 1;
        foreach (var s in _eyeScale) { s.ScaleX = surprised ? 1.1 : 1; s.ScaleY = Math.Max(0.08, sy * (1 - lid * 0.92)); }

        // mouth
        var target = Doing == Activity.Talking ? 0.35 + 0.65 * Math.Abs(Math.Sin(t * 13 + Math.Sin(t * 5) * 2)) : surprised ? 0.5 : 0;
        _open += (target - _open) * (1 - Math.Pow(0.0001, dt));
        var open = _open > 0.04;
        _mouthScale.ScaleY = 0.05 + _open * 0.6;
        if (open != _mouthShown)
        {
            _mouthShown = open;
            _mouthModel!.Material = open ? MouthOn : Hidden;
            _smileModel!.Material = open ? Hidden : SmileOn;
        }
        _smileScale.ScaleX = _smileScale.ScaleY = happy ? 1.25 : 1;

        // antenna: glows, pulses fast while thinking, softly while listening
        var glow = thinking ? 0.5 + 0.5 * Math.Sin(t * 10) : Doing == Activity.Listening ? 0.75 + 0.25 * Math.Sin(t * 4) : 0.55 + 0.15 * Math.Sin(t * 2);
        _bulbGlow.Brush = new SolidColorBrush(Color.FromArgb((byte)(80 + glow * 175), 0xFF, 0x3F, 0x86));

        _rtb.Clear();
        _rtb.Render(_view);
    }
}

/// <summary>Simple meshes for Jango (sphere, torus, cylinder), with normals for smooth shading.</summary>
internal static class Mesh
{
    public static MeshGeometry3D Sphere(int slices, int stacks)
    {
        var m = new MeshGeometry3D();
        for (int i = 0; i <= stacks; i++)
        {
            var phi = Math.PI * i / stacks;
            for (int j = 0; j <= slices; j++)
            {
                var th = 2 * Math.PI * j / slices;
                var n = new Vector3D(Math.Sin(phi) * Math.Cos(th), Math.Cos(phi), Math.Sin(phi) * Math.Sin(th));
                m.Positions.Add((Point3D)n);
                m.Normals.Add(n);
            }
        }
        Indices(m, stacks, slices, true);
        m.Freeze();
        return m;
    }

    /// <summary>A torus in the XY plane; arc = how much of the ring (2π = whole), starting on the +X side going up.</summary>
    public static MeshGeometry3D Torus(double R, double r, int seg, int sides, double arc)
    {
        var m = new MeshGeometry3D();
        for (int i = 0; i <= seg; i++)
        {
            var u = arc * i / seg;
            var c = new Vector3D(Math.Cos(u), Math.Sin(u), 0);
            for (int j = 0; j <= sides; j++)
            {
                var v = 2 * Math.PI * j / sides;
                var n = c * Math.Cos(v) + new Vector3D(0, 0, 1) * Math.Sin(v);
                m.Positions.Add((Point3D)(c * R + n * r));
                m.Normals.Add(n);
            }
        }
        Indices(m, seg, sides, false);
        m.Freeze();
        return m;
    }

    /// <summary>A capped cylinder along Y, centred on the origin.</summary>
    public static MeshGeometry3D Cylinder(double r, double h, int seg)
    {
        var m = new MeshGeometry3D();
        for (int i = 0; i <= 1; i++)
            for (int j = 0; j <= seg; j++)
            {
                var a = 2 * Math.PI * j / seg;
                var n = new Vector3D(Math.Cos(a), 0, Math.Sin(a));
                m.Positions.Add(new Point3D(n.X * r, (i - 0.5) * h, n.Z * r));
                m.Normals.Add(n);
            }
        Indices(m, 1, seg, false);
        foreach (var top in new[] { 0.5, -0.5 })   // caps
        {
            var center = m.Positions.Count;
            m.Positions.Add(new Point3D(0, top * h, 0)); m.Normals.Add(new Vector3D(0, Math.Sign(top), 0));
            for (int j = 0; j <= seg; j++)
            {
                var a = 2 * Math.PI * j / seg;
                m.Positions.Add(new Point3D(Math.Cos(a) * r, top * h, Math.Sin(a) * r)); m.Normals.Add(new Vector3D(0, Math.Sign(top), 0));
            }
            for (int j = 0; j < seg; j++)
            {
                m.TriangleIndices.Add(center);
                if (top > 0) { m.TriangleIndices.Add(center + j + 2); m.TriangleIndices.Add(center + j + 1); }
                else { m.TriangleIndices.Add(center + j + 1); m.TriangleIndices.Add(center + j + 2); }
            }
        }
        m.Freeze();
        return m;
    }

    private static void Indices(MeshGeometry3D m, int rows, int cols, bool sphere)
    {
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                int a = i * (cols + 1) + j, b = a + cols + 1;
                if (sphere) { m.TriangleIndices.Add(a); m.TriangleIndices.Add(a + 1); m.TriangleIndices.Add(b); m.TriangleIndices.Add(a + 1); m.TriangleIndices.Add(b + 1); m.TriangleIndices.Add(b); }
                else { m.TriangleIndices.Add(a); m.TriangleIndices.Add(b); m.TriangleIndices.Add(a + 1); m.TriangleIndices.Add(a + 1); m.TriangleIndices.Add(b); m.TriangleIndices.Add(b + 1); }
            }
    }
}
