using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace WindowsNotch.UI;

/// <summary>
/// Jango himself, the notch's 3D companion (the same character as on the website): a glossy head with big eyes, pink
/// headphones and a glowing antenna. He looks where you point him, blinks, talks, listens, thinks, jumps, dances and
/// dozes. Drawn by the graphics card; whoever shows him calls <see cref="Step"/> on their own timer (20 fps is plenty).
/// Used beside the notch (<see cref="JangoWindow"/>) and asleep on the privacy screen.
/// </summary>
public sealed class JangoView : Viewport3D
{
    public enum Activity { Idle, Listening, Thinking, Talking }

    private readonly Transform3DGroup _root = new();
    private readonly AxisAngleRotation3D _yaw = new(new Vector3D(0, 1, 0), 0), _pitch = new(new Vector3D(1, 0, 0), 0), _roll = new(new Vector3D(0, 0, 1), 0);
    private readonly TranslateTransform3D _float = new();
    private readonly ScaleTransform3D _squash = new(1, 1, 1);
    private readonly ScaleTransform3D[] _eyeScale = { new(1, 1, 1), new(1, 1, 1) };
    private readonly TranslateTransform3D[] _pupil = { new(), new() };
    private readonly ScaleTransform3D _mouthScale = new(1, 0.05, 1);
    private readonly ScaleTransform3D _smileScale = new(1, 1, 1);
    private readonly SolidColorBrush _bulbBrush = new(Color.FromRgb(0xFF, 0x4F, 0x8F));
    private readonly EmissiveMaterial _bulbGlow;
    private GeometryModel3D? _mouthModel, _smileModel;
    // made once (not per frame): an open mouth glows pink so it reads on his dark face
    private static readonly Material Hidden = Frozen(new DiffuseMaterial(Brushes.Transparent));
    private static readonly Material SmileOn = Frozen(new EmissiveMaterial(Brushes.White));
    private static readonly Material MouthOn = Frozen(new MaterialGroup { Children = {
        new DiffuseMaterial(new SolidColorBrush(Color.FromRgb(0x4A, 0x0C, 0x24))),
        new EmissiveMaterial(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0x3F, 0x86))) } });
    private static Material Frozen(Material m) { m.Freeze(); return m; }
    private bool _mouthShown;

    private readonly Random _rng = new();
    private DateTime _last = DateTime.Now, _blinkAt = DateTime.Now.AddSeconds(2), _moodUntil, _jumpAt = DateTime.MinValue;
    private double _blink, _yawNow, _pitchNow, _rollNow, _open;
    private string _mood = "";

    public Activity Doing { get; set; } = Activity.Idle;

    private Model3DGroup? _head;
    private readonly Model3DGroup _outfitGroup = new();
    private string _outfit = "";
    /// <summary>Holiday clothes: "santa" (a Santa hat and a scarf), "party" (a New Year party hat and a scarf), "" = none.</summary>
    public string Outfit
    {
        get => _outfit;
        set { if (_outfit == value) return; _outfit = value ?? ""; Dress(); }
    }
    public bool Dancing { get; set; }
    public bool Sleepy { get; set; }

    public JangoView()
    {
        ClipToBounds = false;
        _bulbGlow = new EmissiveMaterial(_bulbBrush);
        Build();
    }

    /// <summary>A quick reaction: "surprised" (a jump, for notifications), "happy", "love", "wake" (a hop and a happy face).</summary>
    public void React(string mood)
    {
        _mood = mood == "wake" ? "happy" : mood;
        _moodUntil = DateTime.Now.AddMilliseconds(mood == "surprised" ? 1100 : 1400);
        if (mood is "surprised" or "wake") _jumpAt = DateTime.Now;
    }

    // ------------------------------------------------------------------ the model
    private static Material Glossy(Color c, double spec = 0.9, byte specPower = 60) => new MaterialGroup
    {
        Children = { new DiffuseMaterial(new SolidColorBrush(c)), new SpecularMaterial(new SolidColorBrush(Color.FromScRgb(1, (float)spec, (float)spec, (float)spec)), specPower) },
    };

    private static GeometryModel3D Add(Model3DGroup g, MeshGeometry3D mesh, Material m, Transform3D? t = null)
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

        head.Children.Add(_outfitGroup);
        _head = head;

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
        Children.Add(new ModelVisual3D { Content = scene });
        Camera = new PerspectiveCamera(new Point3D(0, 0.15, 8.4), new Vector3D(0, 0, -1), new Vector3D(0, 1, 0), 30);
    }

    /// <summary>Puts on (or takes off) the holiday clothes; they sit on his head group, so they move with him.</summary>
    private void Dress()
    {
        _outfitGroup.Children.Clear();
        if (_outfit.Length == 0) return;
        var white = Glossy(Color.FromRgb(0xF6, 0xF4, 0xF2), 0.15, 10);
        // a hat, tilted a little to his left, its brim resting above the headphone band
        var hatColor = _outfit == "party" ? Color.FromRgb(0xFF, 0xC4, 0x2E) : Color.FromRgb(0xD8, 0x1E, 0x32);
        var hat = new Model3DGroup
        {
            Transform = new Transform3DGroup { Children = { new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), 16)), new TranslateTransform3D(-0.18, 0.86, 0.05) } },
        };
        Add(hat, Mesh.Cone(0.66, _outfit == "party" ? 1.25 : 1.05, 40), Glossy(hatColor, 0.35, 30), new TranslateTransform3D(0, 0.1, 0));
        if (_outfit == "party")
        {
            // stripes and a gold pompom
            foreach (var (y, r) in new[] { (0.42, 0.47), (0.82, 0.25) })
                Add(hat, Mesh.Torus(r, 0.05, 40, 8, Math.PI * 2), Glossy(Color.FromRgb(0xFF, 0x3F, 0x86), 0.4, 30),
                    new Transform3DGroup { Children = { new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 90)), new TranslateTransform3D(0, y, 0) } });
            Add(hat, Mesh.Sphere(16, 12), Glossy(Color.FromRgb(0xFF, 0x3F, 0x86), 0.5, 40),
                new Transform3DGroup { Children = { new ScaleTransform3D(0.15, 0.15, 0.15), new TranslateTransform3D(0, 1.38, 0) } });
        }
        else
        {
            // the white fur brim and the pompom
            Add(hat, Mesh.Torus(0.66, 0.15, 44, 12, Math.PI * 2), white,
                new Transform3DGroup { Children = { new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 90)), new TranslateTransform3D(0, 0.1, 0) } });
            Add(hat, Mesh.Sphere(16, 12), white, new Transform3DGroup { Children = { new ScaleTransform3D(0.19, 0.19, 0.19), new TranslateTransform3D(0, 1.2, 0) } });
        }
        _outfitGroup.Children.Add(hat);

        // a cosy scarf round his neck, with one end hanging down in front
        var scarf = _outfit == "party" ? Color.FromRgb(0x7A, 0x6C, 0xFF) : Color.FromRgb(0x1E, 0x8C, 0x4E);
        var scarfMat = Glossy(scarf, 0.2, 20);
        Add(_outfitGroup, Mesh.Torus(0.78, 0.17, 48, 12, Math.PI * 2), scarfMat,
            new Transform3DGroup { Children = { new ScaleTransform3D(1.1, 1, 0.95), new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1, 0, 0), 90)), new TranslateTransform3D(0, -0.9, 0) } });
        Add(_outfitGroup, Mesh.Cylinder(0.14, 0.62, 16), scarfMat,
            new Transform3DGroup { Children = { new ScaleTransform3D(1.25, 1, 0.55), new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), -12)), new TranslateTransform3D(0.42, -1.25, 0.72) } });
        // little stripes on the hanging end
        Add(_outfitGroup, Mesh.Cylinder(0.145, 0.07, 16), white,
            new Transform3DGroup { Children = { new ScaleTransform3D(1.25, 1, 0.55), new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0, 0, 1), -12)), new TranslateTransform3D(0.465, -1.45, 0.72) } });
    }

    // ------------------------------------------------------------------ life
    /// <summary>Moves him on one frame. <paramref name="lookX"/>/<paramref name="lookY"/>: where to look, -1..1.</summary>
    public void Step(double lookX, double lookY)
    {
        var now = DateTime.Now;
        var dt = Math.Min(0.1, (now - _last).TotalSeconds);
        _last = now;
        var t = Environment.TickCount64 / 1000.0;

        var moodOn = now < _moodUntil;
        var happy = moodOn && _mood is "happy" or "love";
        var surprised = moodOn && _mood == "surprised";
        var thinking = Doing == Activity.Thinking;
        var sleepy = Sleepy && Doing == Activity.Idle && !Dancing && !moodOn;

        // head: toward the look point; thinking looks up; dancing sways to a beat; sleepy nods
        var ease = 1 - Math.Pow(0.003, dt);
        var beat = Dancing ? Math.Sin(t * Math.PI * 2 * 1.9) : 0;
        _yawNow += ((lookX * 32) + beat * 10 - _yawNow) * ease;
        _pitchNow += ((thinking ? -16 : sleepy ? 14 + Math.Sin(t * 1.3) * 4 : lookY * 18) - _pitchNow) * ease;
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
            _pupil[i].OffsetX = Math.Clamp(lookX, -1, 1) * 0.08;
            _pupil[i].OffsetY = thinking ? 0.09 : -lookY * 0.06;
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

        // antenna: glows, pulses fast while thinking, softly while listening, barely while asleep
        var glow = thinking ? 0.5 + 0.5 * Math.Sin(t * 10) : Doing == Activity.Listening ? 0.75 + 0.25 * Math.Sin(t * 4)
                 : sleepy ? 0.2 + 0.12 * Math.Sin(t * 1.2) : 0.55 + 0.15 * Math.Sin(t * 2);
        _bulbBrush.Color = Color.FromArgb((byte)(80 + glow * 175), 0xFF, 0x3F, 0x86);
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

    /// <summary>A cone along Y: base (radius r) at y = 0, tip at y = h.</summary>
    public static MeshGeometry3D Cone(double r, double h, int seg)
    {
        var m = new MeshGeometry3D();
        var slope = r / h;
        for (int j = 0; j <= seg; j++)
        {
            var a = 2 * Math.PI * j / seg;
            var n = new Vector3D(Math.Cos(a), slope, Math.Sin(a)); n.Normalize();
            m.Positions.Add(new Point3D(Math.Cos(a) * r, 0, Math.Sin(a) * r)); m.Normals.Add(n);
            m.Positions.Add(new Point3D(0, h, 0)); m.Normals.Add(n);
        }
        for (int j = 0; j < seg; j++)
        {
            int b = j * 2;
            m.TriangleIndices.Add(b); m.TriangleIndices.Add(b + 1); m.TriangleIndices.Add(b + 2);
        }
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
