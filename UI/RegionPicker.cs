using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WindowsNotch.Services;

namespace WindowsNotch.UI;

/// <summary>
/// "Show me": the screen freezes, dims, and the user drags a box around the part they mean (like the snipping tool).
/// Returns that part of the screen, or null when they press Esc / right-click / wait a minute.
/// </summary>
public sealed class RegionPicker : Window
{
    private readonly BitmapSource _shot;
    private readonly RectangleGeometry _hole = new(new Rect(0, 0, 0, 0));
    private readonly Rectangle _frame;
    private readonly Border _hint;
    private readonly TaskCompletionSource<BitmapSource?> _done = new();
    private readonly System.Windows.Threading.DispatcherTimer _giveUp = new() { Interval = TimeSpan.FromSeconds(60) };
    private Point? _start;
    private BitmapSource? _result;

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);

    public static Task<BitmapSource?> PickAsync(string hint)
    {
        BitmapSource shot;
        try { shot = PcControl.CaptureScreen(); } catch { return Task.FromResult<BitmapSource?>(null); }
        var w = new RegionPicker(shot, hint);
        w.Show();
        w.Activate();
        return w._done.Task;
    }

    private RegionPicker(BitmapSource shot, string hint)
    {
        _shot = shot;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;
        Title = "Show the notch";

        var full = new RectangleGeometry(new Rect(0, 0, 1, 1));
        var dim = new Path
        {
            Fill = new SolidColorBrush(Color.FromArgb(0x8C, 0, 0, 0)),
            Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, _hole),
            IsHitTestVisible = false,
        };
        _frame = new Rectangle
        {
            Stroke = new SolidColorBrush(Color.FromRgb(0xFF, 0x3F, 0x86)), StrokeThickness = 2, RadiusX = 4, RadiusY = 4,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed, IsHitTestVisible = false,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Color.FromRgb(0xFF, 0x3F, 0x86), BlurRadius = 14, ShadowDepth = 0, Opacity = 0.8 },
        };
        _hint = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x14, 0x14, 0x18)),
            CornerRadius = new CornerRadius(18), Padding = new Thickness(18, 10, 18, 10),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 70, 0, 0),
            IsHitTestVisible = false,
            Child = new TextBlock
            {
                Foreground = Brushes.White, FontSize = 15, FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"),
                Inlines =
                {
                    new System.Windows.Documents.Run("✨ " + hint) { FontWeight = FontWeights.SemiBold },
                    new System.Windows.Documents.Run("   Esc to cancel") { Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0xA6)) },
                },
            },
        };
        var root = new Grid();
        root.Children.Add(new Image { Source = shot, Stretch = Stretch.Fill });
        root.Children.Add(dim);
        root.Children.Add(_frame);
        root.Children.Add(_hint);
        Content = root;
        // the dim layer covers everything except the hole, whatever the window's size
        root.SizeChanged += (_, e) => full.Rect = new Rect(e.NewSize);

        SourceInitialized += (_, _) =>
        {
            // cover every monitor, in real pixels (so the frozen picture lines up exactly)
            var h = new WindowInteropHelper(this).Handle;
            SetWindowPos(h, new IntPtr(-1), GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79), 0x0040 /*SHOWWINDOW*/);
        };
        MouseLeftButtonDown += (_, e) => { _start = e.GetPosition(this); CaptureMouse(); Update(_start.Value); };
        MouseMove += (_, e) => { if (_start != null) Update(e.GetPosition(this)); };
        MouseLeftButtonUp += (_, e) => Finish(e.GetPosition(this));
        MouseRightButtonUp += (_, _) => Close();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        _giveUp.Tick += (_, _) => Close();
        _giveUp.Start();
        Closed += (_, _) => { _giveUp.Stop(); _done.TrySetResult(_result); };
    }

    private Rect Sel(Point p) => new(_start!.Value, p);

    private void Update(Point p)
    {
        var r = Sel(p);
        _hole.Rect = r;
        _frame.Margin = new Thickness(r.X - 1, r.Y - 1, 0, 0);
        _frame.Width = r.Width + 2;
        _frame.Height = r.Height + 2;
        _frame.Visibility = r.Width > 2 || r.Height > 2 ? Visibility.Visible : Visibility.Collapsed;
        _hint.Opacity = r.IntersectsWith(new Rect(_hint.TranslatePoint(new Point(), this), _hint.RenderSize)) ? 0.15 : 1;
    }

    private void Finish(Point p)
    {
        if (_start == null) return;
        ReleaseMouseCapture();
        var r = Sel(p);
        _start = null;
        if (r.Width < 8 || r.Height < 8) { _frame.Visibility = Visibility.Collapsed; _hole.Rect = new Rect(0, 0, 0, 0); _hint.Opacity = 1; return; }   // a click, not a box: keep picking
        // from window units to the picture's pixels
        double sx = _shot.PixelWidth / ActualWidth, sy = _shot.PixelHeight / ActualHeight;
        var x = (int)Math.Clamp(r.X * sx, 0, _shot.PixelWidth - 1);
        var y = (int)Math.Clamp(r.Y * sy, 0, _shot.PixelHeight - 1);
        var w = (int)Math.Clamp(r.Width * sx, 1, _shot.PixelWidth - x);
        var h = (int)Math.Clamp(r.Height * sy, 1, _shot.PixelHeight - y);
        var crop = new CroppedBitmap(_shot, new Int32Rect(x, y, w, h));
        crop.Freeze();
        _result = crop;
        Close();
    }

    /// <summary>A picked area as a JPEG for Gemini: big enough to read small text, never huge.</summary>
    public static byte[] Jpeg(BitmapSource img, int maxSide = 1600)
    {
        var side = Math.Max(img.PixelWidth, img.PixelHeight);
        // tiny crops (one word, an icon) are enlarged a little so the model can read them
        var s = side > maxSide ? (double)maxSide / side : side < 400 ? Math.Min(3, 400.0 / side) : 1;
        if (s != 1) img = new TransformedBitmap(img, new ScaleTransform(s, s));
        var enc = new JpegBitmapEncoder { QualityLevel = 88 };
        enc.Frames.Add(BitmapFrame.Create(img));
        using var ms = new System.IO.MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}
