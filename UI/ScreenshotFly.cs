using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace WindowsNotch.UI;

/// <summary>
/// A screenshot you just took pops up in the middle of the screen with a camera flash, then shrinks and flies along a
/// curve up into the notch (where it lands on the shelf). A click-through window that lives about a second.
/// </summary>
public static class ScreenshotFly
{
    /// <param name="pill">the notch pill, screen DIPs</param>
    /// <param name="landed">called when it reaches the notch (or straight away if the picture can't be shown)</param>
    public static void Play(string path, Rect pill, Action landed)
    {
        BitmapImage img;
        try
        {
            img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;   // don't keep the file locked
            img.DecodePixelWidth = 900;
            img.UriSource = new Uri(path);
            img.EndInit();
            img.Freeze();
        }
        catch { landed(); return; }

        double W = SystemParameters.PrimaryScreenWidth, H = SystemParameters.PrimaryScreenHeight;
        var ratio = img.PixelHeight / (double)Math.Max(1, img.PixelWidth);
        double tw = W * 0.3, th = tw * ratio;
        if (th > H * 0.4) { th = H * 0.4; tw = th / ratio; }
        double sx = (W - tw) / 2, sy = H * 0.44 - th / 2;
        // the window covers the picture and the way up to the pill, nothing more
        var left = Math.Max(0, Math.Min(sx, pill.X) - 40);
        var right = Math.Min(W, Math.Max(sx + tw, pill.Right) + 40);
        var bottom = Math.Min(H, sy + th + 40);

        var card = new Border
        {
            Width = tw, Height = th, CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(3),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0xF2, 0xFF, 0xFF, 0xFF)),
            Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill },
            RenderTransformOrigin = new Point(0.5, 0.5),
        };
        var flash = new Border { Width = tw, Height = th, CornerRadius = new CornerRadius(14), Background = Brushes.White, Opacity = 0.85, IsHitTestVisible = false };
        var scale = new ScaleTransform(0.9, 0.9);
        var spin = new RotateTransform(0);
        var move = new TranslateTransform();
        card.RenderTransform = new TransformGroup { Children = { scale, spin, move } };
        flash.RenderTransform = card.RenderTransform;
        flash.RenderTransformOrigin = card.RenderTransformOrigin;
        var canvas = new Canvas();
        Canvas.SetLeft(card, sx - left); Canvas.SetTop(card, sy);
        Canvas.SetLeft(flash, sx - left); Canvas.SetTop(flash, sy);
        canvas.Children.Add(card);
        canvas.Children.Add(flash);

        var win = new Window
        {
            WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, Topmost = true,
            ShowInTaskbar = false, ShowActivated = false, ResizeMode = ResizeMode.NoResize, IsHitTestVisible = false,
            Left = left, Top = 0, Width = right - left, Height = bottom, Content = canvas,
        };
        win.SourceInitialized += (_, _) =>
            Native.AddExStyle(new WindowInteropHelper(win).Handle, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | 0x20 /*click-through*/);

        // where it ends: the middle of the pill
        var dx = pill.X + pill.Width / 2 - (sx + tw / 2);
        var dy = pill.Y + pill.Height / 2 - (sy + th / 2);
        var endScale = Math.Max(0.04, Math.Min(pill.Height * 0.9 / th, 0.12));

        DoubleAnimation A(double to, int ms, int at, IEasingFunction? ease = null, double? from = null)
        {
            var a = new DoubleAnimation { To = to, Duration = TimeSpan.FromMilliseconds(ms), BeginTime = TimeSpan.FromMilliseconds(at), EasingFunction = ease };
            if (from != null) a.From = from;
            Timeline.SetDesiredFrameRate(a, 50);
            return a;
        }
        win.Loaded += (_, _) =>
        {
            // pop in with a camera flash…
            // (one key-framed animation for the size: a second BeginAnimation on the same property would cancel the pop)
            const int go = 620, fly = 620;
            DoubleAnimationUsingKeyFrames Size()
            {
                var k = new DoubleAnimationUsingKeyFrames();
                k.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(260)), new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut }));
                k.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(go))));
                k.KeyFrames.Add(new EasingDoubleKeyFrame(endScale, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(go + fly)), new CubicEase { EasingMode = EasingMode.EaseIn }));
                Timeline.SetDesiredFrameRate(k, 50);
                return k;
            }
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Size());
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Size());
            flash.BeginAnimation(UIElement.OpacityProperty, A(0, 260, 0, new CubicEase { EasingMode = EasingMode.EaseOut }));
            // …a moment to see it, then it flies up into the notch along a curve (sideways first, then up)
            move.BeginAnimation(TranslateTransform.XProperty, A(dx, fly, go, new SineEase { EasingMode = EasingMode.EaseOut }));
            move.BeginAnimation(TranslateTransform.YProperty, A(dy, fly, go, new QuadraticEase { EasingMode = EasingMode.EaseIn }));
            spin.BeginAnimation(RotateTransform.AngleProperty, A(-10, fly, go, new SineEase { EasingMode = EasingMode.EaseInOut }));
            var fade = A(0, 140, go + fly - 120);
            fade.Completed += (_, _) => { win.Close(); landed(); };
            card.BeginAnimation(UIElement.OpacityProperty, fade);
        };
        win.Show();
    }
}
