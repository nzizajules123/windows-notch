using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using WindowsNotch.Services;

namespace WindowsNotch.UI;

/// <summary>
/// The privacy / standby screen: slow glowing aurora waves (in the album art's colours while music plays), a big
/// stacked clock, Jango asleep beside it, your away message, the notifications that came in (stacked like a phone's),
/// and a now-playing card. It covers every monitor and shows nothing of what was on them. Swipe up, press a key or
/// click to leave (after a while away, moving the mouse does too): Jango wakes up and the scene slides away.
/// (Windows' real lock screen runs on a protected desktop no app can draw on; this hides the screen, it doesn't lock it.)
/// </summary>
public sealed class StandbyWindow : Window
{
    private static readonly FontFamily Display = new("Segoe UI Variable Display, Segoe UI");
    private static readonly FontFamily Text = new("Segoe UI Variable Text, Segoe UI");
    private static Brush White(byte a) => new SolidColorBrush(Color.FromArgb(a, 0xFF, 0xFF, 0xFF));

    private readonly MediaService _media;
    private readonly bool _manual;
    private readonly DateTime _shownAt = DateTime.Now;
    private readonly double _h;
    private bool _closing;

    // the scene (slides up when you leave)
    private readonly Grid _scene = new();
    private readonly TranslateTransform _sceneMove = new();
    private readonly AuroraBackdrop _aurora = new();
    private readonly List<StandbyCover> _covers = new();
    private Color? _colors;

    // top line, status, clock, sleeping buddy
    private readonly TextBlock _dateLine = new();
    private readonly Border _statusChip = new();
    private readonly TextBlock _statusText = new();
    private readonly StackPanel _clock = new();
    private readonly TextBlock _hours = new(), _colon = new(), _mins = new();
    private readonly GradientStop _minA = new(AuroraBackdrop.Notch[0], 0), _minB = new(AuroraBackdrop.Notch[1], 1);
    private bool? _compact;
    private readonly Grid _buddy = new();
    private readonly ScaleTransform _buddyScale = new(1, 1);
    private readonly JangoView? _jango;
    private readonly NotchEyes? _eyes;
    private readonly Canvas _zzz = new() { IsHitTestVisible = false };
    // two heartbeats instead of a clock per animation (that redrew the whole screen up to ~60 times a second):
    // the waves cover the whole screen, so they move only 3 times a second (slowly enough that the steps don't show);
    // Jango, the z's, the hint and the dot are small and slow, so 8 times a second is plenty
    private readonly DispatcherTimer _waves = new() { Interval = TimeSpan.FromMilliseconds(333) };
    private readonly DispatcherTimer _pulse = new() { Interval = TimeSpan.FromMilliseconds(125) };   // 8 fps: he moves slowly asleep
    private DateTime _lastWaves = DateTime.Now;
    private readonly List<(TextBlock z, TranslateTransform move, double phase)> _zs = new();
    private Ellipse? _dot;
    private TranslateTransform? _hintBob;
    private DateTime _lastPulse = DateTime.Now;

    // notifications that came in while away, stacked like a phone's lock screen: the newest in full, the one before
    // tucked underneath on one line, then "6 more from Slack, Yelp, and LinkedIn"
    private readonly StackPanel _stack = new() { Width = 440, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 18) };
    private readonly List<AwayNote> _notes = new();
    private readonly List<(TextBlock label, DateTime at)> _ages = new();

    // now playing
    private readonly Border _card = new();
    private readonly ImageBrush _art = new() { Stretch = Stretch.UniformToFill };
    private readonly TextBlock _title = new(), _artist = new(), _playGlyph = new();
    private readonly Border _progress = new(), _track = new();
    private readonly EqualizerBars _eq = new() { Bars = 4, BarHeight = 12, BarWidth = 3, FrameRate = 15, Margin = new Thickness(8, 0, 0, 0) };

    // the way back
    private readonly Border _hint = new();
    private Point? _mouseStart, _dragFrom;

    private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    // synced lyrics in the middle of the screen: previous · current (big) · next
    private readonly Func<LyricsResult?>? _lyrics;
    private readonly TextBlock _lyPrev = new(), _lyNow = new(), _lyNext = new();
    private readonly StackPanel _lyBox = new();
    private readonly DispatcherTimer _lyTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private int _lyIdx = int.MinValue;

    // break mode: the screen stays until the break is over (emergency: hold Ctrl+Shift+E for 5 s)
    private readonly DateTime? _breakUntil;
    private readonly TextBlock _breakLeft = new(), _breakTip = new(), _breakWarn = new();
    private readonly StackPanel _breakBox = new();
    private bool _allowClose;
    private DateTime _lastEscape = DateTime.MinValue, _emergencySince = DateTime.MaxValue;
    private int _tipIndex;
    private static readonly string[] Tips =
    {
        "Stand up and stretch your arms and back 🧘",
        "Look at something far away for 20 seconds — your eyes will thank you 👀",
        "Drink a glass of water 💧",
        "Roll your shoulders and gently turn your neck",
        "Take five slow, deep breaths 😌",
        "Walk around the room for a minute 🚶",
        "Open a window and get some fresh air 🌿",
    };
    /// <summary>Someone clicked / pressed a key to leave the break early (time left).</summary>
    public event Action<TimeSpan>? EscapeAttempt;
    /// <summary>The break was ended with the emergency keys.</summary>
    public event Action? EmergencyExit;
    public bool IsBreak => _breakUntil != null;
    /// <summary>How many notifications came in while it was up.</summary>
    public int NoteCount => _notes.Count;
    /// <summary>Jango's holiday clothes on this screen ("santa", "party" or "").</summary>
    public string JangoOutfit { set { if (_jango != null) _jango.Outfit = value; } }

    private StandbySky? _sky;
    private Grid? _root;
    private StackPanel? _bottom;
    private double _basePulse = 125;
    private DateTime _lastSky = DateTime.Now;

    /// <summary>
    /// The big sky: the real weather drawn large and, in the holiday season, Christmas lights, a tree and snow.
    /// Everything that moves then shares one tick (10 a second, 6 on battery): each redraw of this full-screen window
    /// costs, and one combined redraw is much cheaper than several separate ones.
    /// </summary>
    public void ShowSky(Func<(Sky sky, bool windy, double f, bool night)?>? weather, bool christmas, bool newYear)
    {
        if (weather == null && !christmas) return;
        _sky = new StandbySky { Weather = weather, Christmas = christmas, NewYear = newYear };
        _root!.Children.Insert(1, _sky);   // over the waves, under the clock
        if (christmas)
        {
            // lift the hint and the cards above the snowbank
            var lift = Height * 0.06;
            _hint.Margin = new Thickness(0, 0, 0, 30 + lift);
            if (_bottom != null) _bottom.Margin = new Thickness(0, 0, 0, 86 + lift);
        }
        var (_, charging, hasBattery) = PowerService.Battery();
        _basePulse = hasBattery && !charging ? 166 : 100;
        _pulse.Interval = TimeSpan.FromMilliseconds(_basePulse);
    }

    /// <param name="manual">opened on purpose as a privacy screen: mouse moves don't close it, only a swipe, click or key</param>
    /// <param name="lyrics">the notch's synced lyrics for what's playing (shown big in the middle)</param>
    /// <param name="breakUntil">a computer break: can't be closed before this time</param>
    /// <param name="jango">show Jango asleep (otherwise the notch's sleepy eyes)</param>
    /// <param name="status">an away message, e.g. "In a meeting — back at 3:30"</param>
    public StandbyWindow(MediaService media, bool manual = false, Func<LyricsResult?>? lyrics = null, DateTime? breakUntil = null,
                         bool jango = true, string? status = null)
    {
        _media = media;
        _breakUntil = breakUntil;
        if (breakUntil != null) { manual = true; lyrics = null; }
        _lyrics = lyrics;
        _manual = manual;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        Left = 0; Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        _h = Height;
        Cursor = Cursors.None;
        Opacity = 0;

        var root = _root = new Grid();
        root.Children.Add(_aurora);
        _scene.RenderTransform = _sceneMove;
        root.Children.Add(_scene);

        // 1) date · battery, small, at the top
        _dateLine.FontFamily = Text; _dateLine.FontSize = 19; _dateLine.FontWeight = FontWeights.SemiBold; _dateLine.Foreground = White(0xD9);
        _dateLine.HorizontalAlignment = HorizontalAlignment.Center; _dateLine.VerticalAlignment = VerticalAlignment.Top;
        _dateLine.Margin = new Thickness(0, _h * 0.065, 0, 0);
        _scene.Children.Add(_dateLine);

        // 2) the middle: away message · stacked clock + sleeping Jango · lyrics / break
        var middle = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, -_h * 0.08, 0, 0) };
        BuildStatus(status);
        middle.Children.Add(_statusChip);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        BuildClock();
        row.Children.Add(_clock);
        if (jango) _jango = new JangoView { Sleepy = true };
        else _eyes = new NotchEyes();
        BuildBuddy();
        row.Children.Add(_buddy);
        middle.Children.Add(row);
        BuildLyrics();
        middle.Children.Add(_lyBox);
        if (breakUntil != null) { BuildBreak(); middle.Children.Add(_breakBox); }
        _scene.Children.Add(middle);

        // 3) bottom: notifications (counts) · now playing · the way back
        var bottom = _bottom = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 86) };
        _stack.Visibility = Visibility.Collapsed;
        _stack.Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 6, Direction = 270, Opacity = 0.35 };
        _stack.CacheMode = new BitmapCache();   // the shadow is drawn once, not on every step of the waves
        bottom.Children.Add(_stack);
        BuildCard();
        bottom.Children.Add(_card);
        _scene.Children.Add(bottom);
        BuildHint();
        _scene.Children.Add(_hint);
        Content = root;

        _clockTimer.Tick += (_, _) => { Refresh(); BreakTick(); UpdateAges(); };
        _pulse.Tick += (_, _) => Pulse();
        _waves.Tick += (_, _) => Waves();
        if (breakUntil != null)
        {
            // a break can't be closed early (Alt+F4 included) and stays in front
            Closing += (_, e) => { if (!_allowClose) e.Cancel = true; };
            Deactivated += (_, _) => { if (!_closing) Dispatcher.BeginInvoke(() => { Topmost = false; Topmost = true; Activate(); }); };
        }
        _lyTimer.Tick += (_, _) => RefreshLyrics();
        _media.Changed += Refresh;
        Loaded += (_, _) =>
        {
            Refresh();
            BreakTick();
            _clockTimer.Start();
            _pulse.Start();
            if (_sky == null) _waves.Start();   // with the sky, the waves move on the shared tick
            if (_lyrics != null) { RefreshLyrics(); _lyTimer.Start(); }
            _eyes?.SetBaseMood(EyeMood.Sleepy);
            CoverOtherMonitors();
            Activate();
            Focus();
            Enter();
        };
        Closed += (_, _) =>
        {
            _clockTimer.Stop(); _lyTimer.Stop(); _pulse.Stop(); _waves.Stop();
            _media.Changed -= Refresh;
            foreach (var c in _covers) c.Close();
        };
        WireInput();
    }

    // ------------------------------------------------------------------ building it
    private void BuildStatus(string? status)
    {
        var dot = _dot = new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(AuroraBackdrop.Notch[0]), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
        _statusText.FontFamily = Text; _statusText.FontSize = 18; _statusText.FontWeight = FontWeights.SemiBold; _statusText.Foreground = White(0xF0);
        _statusText.TextTrimming = TextTrimming.CharacterEllipsis; _statusText.MaxWidth = 640;
        _statusChip.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { dot, _statusText } };
        _statusChip.Background = White(0x1A); _statusChip.BorderBrush = White(0x2E); _statusChip.BorderThickness = new Thickness(1);
        _statusChip.CornerRadius = new CornerRadius(22); _statusChip.Padding = new Thickness(18, 9, 20, 10);
        _statusChip.HorizontalAlignment = HorizontalAlignment.Center; _statusChip.Margin = new Thickness(0, 0, 0, 14);
        SetStatus(status);
    }

    private void BuildClock()
    {
        foreach (var tb in new[] { _hours, _colon, _mins })
        {
            tb.FontFamily = Display; tb.FontWeight = FontWeights.Bold; tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.TextAlignment = TextAlignment.Center;
        }
        _hours.Foreground = new LinearGradientBrush(Color.FromArgb(0xFF, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xD0, 0xFF, 0xFF, 0xFF), 90);
        _colon.Text = ":"; _colon.Foreground = White(0xB0);
        _mins.Foreground = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1), GradientStops = { _minA, _minB } };
        _clock.Children.Add(_hours);
        _clock.Children.Add(_colon);
        _clock.Children.Add(_mins);
        _clock.VerticalAlignment = VerticalAlignment.Center;
        _clock.Effect = new DropShadowEffect { BlurRadius = 40, ShadowDepth = 0, Opacity = 0.35 };
        _clock.CacheMode = new BitmapCache();   // its glow is drawn once a minute, not on every frame of the waves
        SetCompact(false, animate: false);
    }

    /// <summary>Big and stacked normally; one smaller line when lyrics or a break need the middle of the screen.</summary>
    private void SetCompact(bool compact, bool animate = true)
    {
        if (_compact == compact) return;
        _compact = compact;
        void Apply()
        {
            var size = compact ? _h * 0.105 : _h * 0.2;
            _clock.Orientation = compact ? Orientation.Horizontal : Orientation.Vertical;
            _colon.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            foreach (var tb in new[] { _hours, _colon, _mins }) tb.FontSize = size;
            _colon.Margin = new Thickness(size * 0.02, -size * 0.08, size * 0.02, 0);
            _mins.Margin = compact ? new Thickness(0) : new Thickness(0, -size * 0.32, 0, 0);
            _buddyScale.ScaleX = _buddyScale.ScaleY = compact ? 0.62 : 1;
        }
        if (!animate) { Apply(); return; }
        var outA = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        outA.Completed += (_, _) => { Apply(); FadeIn(_clock, 320); };
        _clock.BeginAnimation(OpacityProperty, outA);
    }

    private void BuildBuddy()
    {
        var size = _h * 0.24;
        _buddy.Width = size; _buddy.Height = size;
        _buddy.VerticalAlignment = VerticalAlignment.Bottom;
        _buddy.Margin = new Thickness(size * 0.12, 0, 0, _h * 0.02);
        _buddy.LayoutTransform = _buddyScale;
        _buddy.IsHitTestVisible = false;
        if (_jango != null) { _jango.Width = size; _jango.Height = size; _buddy.Children.Add(_jango); }
        else if (_eyes != null)
        {
            _eyes.HorizontalAlignment = HorizontalAlignment.Center; _eyes.VerticalAlignment = VerticalAlignment.Center;
            _eyes.RenderTransform = new ScaleTransform(3.2, 3.2); _eyes.RenderTransformOrigin = new Point(0.5, 0.5);
            _buddy.Children.Add(_eyes);
        }
        // z z z floating up from his head
        _zzz.Width = size; _zzz.Height = size;
        for (int i = 0; i < 3; i++)
        {
            var z = new TextBlock { Text = "z", FontFamily = Display, FontWeight = FontWeights.Bold, FontSize = 16 + i * 7, Foreground = White(0xE0), Opacity = 0 };
            var move = new TranslateTransform();
            z.RenderTransform = move;
            Canvas.SetLeft(z, size * 0.78); Canvas.SetTop(z, size * 0.18);
            _zzz.Children.Add(z);
            _zs.Add((z, move, i * 1.1));
        }
        _buddy.Children.Add(_zzz);
    }

    private void BuildLyrics()
    {
        _lyBox.HorizontalAlignment = HorizontalAlignment.Center;
        _lyBox.Margin = new Thickness(60, _h * 0.04, 60, 0);
        _lyBox.MaxWidth = Math.Min(1100, Width - 120);
        _lyBox.IsHitTestVisible = false;
        _lyBox.Visibility = Visibility.Collapsed;
        foreach (var (tb, size, alpha) in new[] { (_lyPrev, 22.0, (byte)0x66), (_lyNow, 40.0, (byte)0xFF), (_lyNext, 22.0, (byte)0x80) })
        {
            tb.FontFamily = Display; tb.FontSize = size; tb.TextAlignment = TextAlignment.Center;
            tb.TextWrapping = TextWrapping.Wrap; tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.FontWeight = tb == _lyNow ? FontWeights.Bold : FontWeights.SemiBold;
            tb.Foreground = White(alpha);
            tb.Margin = new Thickness(0, tb == _lyPrev ? 0 : 10, 0, 0);
            _lyBox.Children.Add(tb);
        }
        _lyNow.Effect = new DropShadowEffect { BlurRadius = 28, ShadowDepth = 0, Opacity = 0.45, Color = Colors.White };
        _lyNow.RenderTransform = new TranslateTransform();
    }

    private void BuildBreak()
    {
        _breakBox.HorizontalAlignment = HorizontalAlignment.Center;
        _breakBox.Margin = new Thickness(60, _h * 0.03, 60, 0);
        _breakBox.IsHitTestVisible = false;
        _breakBox.Children.Add(new TextBlock
        {
            Text = "☕  Break time", FontFamily = Display, FontSize = 26, FontWeight = FontWeights.SemiBold,
            Foreground = White(0xE6), HorizontalAlignment = HorizontalAlignment.Center,
        });
        _breakLeft.FontFamily = Display; _breakLeft.FontSize = 64; _breakLeft.FontWeight = FontWeights.Bold;
        _breakLeft.HorizontalAlignment = HorizontalAlignment.Center; _breakLeft.Margin = new Thickness(0, 4, 0, 0);
        _breakLeft.Foreground = new LinearGradientBrush(Color.FromRgb(0x7F, 0xD8, 0xFF), Color.FromRgb(0xB4, 0x8C, 0xFF), 0);
        _breakBox.Children.Add(_breakLeft);
        _breakTip.FontFamily = Display; _breakTip.FontSize = 20; _breakTip.TextAlignment = TextAlignment.Center; _breakTip.TextWrapping = TextWrapping.Wrap;
        _breakTip.Foreground = White(0xCC); _breakTip.Margin = new Thickness(0, 10, 0, 0);
        _breakTip.MaxWidth = 760; _breakTip.HorizontalAlignment = HorizontalAlignment.Center;
        _breakBox.Children.Add(_breakTip);
        _breakWarn.FontFamily = Display; _breakWarn.FontSize = 16; _breakWarn.FontWeight = FontWeights.SemiBold; _breakWarn.TextAlignment = TextAlignment.Center;
        _breakWarn.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xB0, 0x40)); _breakWarn.Margin = new Thickness(0, 18, 0, 0);
        _breakWarn.HorizontalAlignment = HorizontalAlignment.Center; _breakWarn.Opacity = 0; _breakWarn.RenderTransform = new TranslateTransform();
        _breakBox.Children.Add(_breakWarn);
    }

    private static FontFamily Icons => Application.Current?.TryFindResource("IconFont") as FontFamily ?? new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

    private Border RoundButton(string glyph, double size, double glyphSize, Func<Task> click, bool filled = false)
    {
        var tb = new TextBlock { Text = glyph, FontFamily = Icons, FontSize = glyphSize, Foreground = filled ? Brushes.Black : Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var b = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = filled ? Brushes.White : White(0x00),
            Child = tb, Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, Tag = "ctl", Margin = new Thickness(4, 0, 0, 0),
        };
        b.MouseEnter += (_, _) => { if (!filled) b.Background = White(0x26); };
        b.MouseLeave += (_, _) => { if (!filled) b.Background = White(0x00); };
        b.MouseLeftButtonUp += async (_, e) => { e.Handled = true; await click(); };
        if (glyph == "") _playGlyphHost = tb;
        return b;
    }
    private TextBlock? _playGlyphHost;

    private void BuildCard()
    {
        _card.Width = 470; _card.CornerRadius = new CornerRadius(26); _card.Padding = new Thickness(14, 14, 16, 14);
        _card.Background = new SolidColorBrush(Color.FromArgb(0x66, 0x16, 0x14, 0x1E));
        _card.BorderBrush = White(0x2A); _card.BorderThickness = new Thickness(1);
        _card.HorizontalAlignment = HorizontalAlignment.Center;
        _card.Effect = new DropShadowEffect { BlurRadius = 34, ShadowDepth = 8, Direction = 270, Opacity = 0.4 };
        _card.Tag = "ctl";
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(15), Background = _art });
        var txt = new StackPanel { Margin = new Thickness(14, 1, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        _title.FontFamily = Text; _title.FontSize = 15.5; _title.FontWeight = FontWeights.SemiBold; _title.Foreground = Brushes.White; _title.TextTrimming = TextTrimming.CharacterEllipsis;
        var titleRow = new DockPanel();
        DockPanel.SetDock(_eq, Dock.Right);
        titleRow.Children.Add(_eq);
        titleRow.Children.Add(_title);
        _artist.FontFamily = Text; _artist.FontSize = 13; _artist.Foreground = White(0xB3); _artist.TextTrimming = TextTrimming.CharacterEllipsis; _artist.Margin = new Thickness(0, 1, 0, 0);
        txt.Children.Add(titleRow);
        txt.Children.Add(_artist);
        _track.Height = 4; _track.CornerRadius = new CornerRadius(2); _track.Background = White(0x30); _track.Margin = new Thickness(0, 10, 0, 0);
        _progress.HorizontalAlignment = HorizontalAlignment.Left; _progress.CornerRadius = new CornerRadius(2); _progress.Background = Brushes.White; _progress.Width = 0;
        _track.Child = _progress;
        txt.Children.Add(_track);
        Grid.SetColumn(txt, 1);
        g.Children.Add(txt);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(RoundButton("", 36, 14, () => _media.PreviousAsync()));
        controls.Children.Add(RoundButton("", 44, 17, () => _media.PlayPauseAsync(), filled: true));
        controls.Children.Add(RoundButton("", 36, 14, () => _media.NextAsync()));
        Grid.SetColumn(controls, 2);
        g.Children.Add(controls);
        _card.Child = g;
        _card.Visibility = Visibility.Collapsed;
    }

    private TextBlock? _hintText;
    private void BuildHint()
    {
        var chevron = new TextBlock { Text = "", FontFamily = Icons, FontSize = 12, Foreground = White(0xE0), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 9, 0) };
        _hintText = new TextBlock
        {
            FontFamily = Text, FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = White(0xC8), VerticalAlignment = VerticalAlignment.Center,
            Text = _breakUntil != null ? "The break ends by itself  ·  emergency only: hold Ctrl+Shift+E for 5 seconds"
                 : _manual ? "Swipe up or press any key" : "Move the mouse or press any key",
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (_breakUntil == null) row.Children.Add(chevron);
        row.Children.Add(_hintText);
        _hint.Child = row;
        _hint.Background = White(0x14); _hint.BorderBrush = White(0x22); _hint.BorderThickness = new Thickness(1);
        _hint.CornerRadius = new CornerRadius(18); _hint.Padding = new Thickness(16, 8, 18, 9);
        _hint.HorizontalAlignment = HorizontalAlignment.Center; _hint.VerticalAlignment = VerticalAlignment.Bottom; _hint.Margin = new Thickness(0, 0, 0, 30);
        _hint.IsHitTestVisible = false;
        _hint.RenderTransform = _hintBob = new TranslateTransform();
    }

    // ------------------------------------------------------------------ live content
    /// <summary>Sets (or clears, with null / "") the away message.</summary>
    public void SetStatus(string? status)
    {
        var s = (status ?? "").Trim();
        _statusText.Text = s;
        _statusChip.Visibility = s.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (s.Length > 0 && IsLoaded) FadeIn(_statusChip, 380);
    }

    /// <summary>A notification arrived while the screen is up: it goes on top of the stack.</summary>
    public void Notify(AwayNote note)
    {
        _notes.Insert(0, note);
        if (_notes.Count > 60) _notes.RemoveAt(_notes.Count - 1);
        BuildStack();
        if (_stack.Visibility != Visibility.Visible || _notes.Count == 1) FadeIn(_stack, 380);
        // the new one drops in on top
        if (_stack.Children.Count > 0 && _stack.Children[0] is Border front)
        {
            var move = new TranslateTransform(0, -14);
            front.RenderTransform = move;
            Motion.To(move, TranslateTransform.YProperty, 0, 520, Motion.Spring(0.3));
            FadeIn(front, 300);
        }
        _jango?.React("surprised");
        Lively(1300);
        _eyes?.Jump();
    }

    private static readonly Brush CardText = new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x16));
    private static readonly Brush CardSub = new SolidColorBrush(Color.FromRgb(0x2E, 0x2E, 0x34));
    private static readonly Brush CardFaint = new SolidColorBrush(Color.FromRgb(0x5C, 0x5C, 0x66));

    private void BuildStack()
    {
        _stack.Children.Clear();
        _ages.Clear();
        _stack.Visibility = _notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_notes.Count == 0) return;

        // 1) the newest, in full
        var n = _notes[0];
        var front = new Border
        {
            CornerRadius = new CornerRadius(22), Padding = new Thickness(14, 13, 16, 14),
            Background = new SolidColorBrush(Color.FromArgb(0xE0, 0xEC, 0xEC, 0xF1)),
        };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = AppIcon(n, 40, 10);
        icon.VerticalAlignment = VerticalAlignment.Top;
        g.Children.Add(icon);
        var text = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        var top = new DockPanel();
        var age = new TextBlock { FontFamily = Text, FontSize = 12, Foreground = CardFaint, Margin = new Thickness(10, 1, 0, 0) };
        DockPanel.SetDock(age, Dock.Right);
        top.Children.Add(age);
        top.Children.Add(new TextBlock { Text = TitleOf(n), FontFamily = Text, FontSize = 14.5, FontWeight = FontWeights.SemiBold, Foreground = CardText, TextTrimming = TextTrimming.CharacterEllipsis });
        _ages.Add((age, n.At));
        text.Children.Add(top);
        if (BodyOf(n) is { Length: > 0 } body)
            text.Children.Add(new TextBlock
            {
                Text = body, FontFamily = Text, FontSize = 13.5, Foreground = CardSub, TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 38, Margin = new Thickness(0, 2, 0, 0),
            });
        Grid.SetColumn(text, 1);
        g.Children.Add(text);
        front.Child = g;
        Panel.SetZIndex(front, 3);
        _stack.Children.Add(front);

        // 2) the one before, on one line, tucked under the first
        if (_notes.Count > 1)
        {
            var p = _notes[1];
            var row = new DockPanel();
            var age2 = new TextBlock { FontFamily = Text, FontSize = 11.5, Foreground = CardFaint, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            DockPanel.SetDock(age2, Dock.Right);
            row.Children.Add(age2);
            _ages.Add((age2, p.At));
            var small = AppIcon(p, 20, 6);
            small.Margin = new Thickness(0, 0, 9, 0);
            DockPanel.SetDock(small, Dock.Left);
            row.Children.Add(small);
            var line = new TextBlock { FontFamily = Text, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            line.Inlines.Add(new System.Windows.Documents.Run(TitleOf(p)) { FontWeight = FontWeights.SemiBold, Foreground = CardText });
            if (BodyOf(p) is { Length: > 0 } b2) line.Inlines.Add(new System.Windows.Documents.Run("   " + b2) { Foreground = CardSub });
            row.Children.Add(line);
            var second = new Border
            {
                CornerRadius = new CornerRadius(0, 0, 18, 18), Padding = new Thickness(14, 22, 14, 9), Margin = new Thickness(10, -14, 10, 0),
                Background = new SolidColorBrush(Color.FromArgb(0xB8, 0xDE, 0xDE, 0xE4)), Child = row,
            };
            Panel.SetZIndex(second, 2);
            _stack.Children.Add(second);
        }

        // 3) "6 more from Slack, Yelp, and LinkedIn"
        if (_notes.Count > 2)
        {
            var rest = _notes.Skip(2).ToList();
            var apps = rest.Select(x => x.App).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var names = apps.Count switch
            {
                0 => "",
                1 => apps[0],
                2 => $"{apps[0]} and {apps[1]}",
                3 => $"{apps[0]}, {apps[1]}, and {apps[2]}",
                _ => $"{apps[0]}, {apps[1]}, and others",
            };
            var more = new Border
            {
                CornerRadius = new CornerRadius(0, 0, 16, 16), Padding = new Thickness(14, 18, 14, 7), Margin = new Thickness(22, -12, 22, 0),
                Background = new SolidColorBrush(Color.FromArgb(0x8C, 0xD2, 0xD2, 0xDA)),
                Child = new TextBlock
                {
                    Text = $"{rest.Count} more" + (names.Length > 0 ? $" from {names}" : ""), FontFamily = Text, FontSize = 12.5, FontWeight = FontWeights.SemiBold,
                    Foreground = CardSub, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                },
            };
            Panel.SetZIndex(more, 1);
            _stack.Children.Add(more);
        }
        UpdateAges();
    }

    private static string TitleOf(AwayNote n) => n.Title.Length > 0 ? n.Title : n.App;
    private static string BodyOf(AwayNote n) => n.Body;

    /// <summary>The app's own icon in a rounded square, or its glyph on its colour.</summary>
    private static FrameworkElement AppIcon(AwayNote n, double size, double radius)
    {
        if (n.Icon != null)
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(radius), Background = new ImageBrush(n.Icon) { Stretch = Stretch.UniformToFill } };
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(radius), Background = new SolidColorBrush(n.Tint ?? AuroraBackdrop.Notch[0]),
            Child = new TextBlock
            {
                Text = n.Glyph.Length > 0 ? n.Glyph : "\uEA8F", FontFamily = Icons, FontSize = size * 0.48, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }

    /// <summary>"now", "12m ago", "2h ago".</summary>
    private void UpdateAges()
    {
        foreach (var (label, at) in _ages)
        {
            var m = (DateTime.Now - at).TotalMinutes;
            var t = m < 1 ? "now" : m < 60 ? $"{(int)m}m ago" : $"{(int)(m / 60)}h ago";
            if (label.Text != t) label.Text = t;
        }
    }

    private void Refresh()
    {
        var now = DateTime.Now;
        var h12 = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('h');
        _hours.Text = now.ToString(h12 ? "%h" : "HH");
        _mins.Text = now.ToString("mm");
        var (pct, charging, has) = PowerService.Battery();
        _dateLine.Text = now.ToString("dddd d MMMM") + (has ? $"     ·     {pct}%{(charging ? "  ⚡" : "")}" : "");

        var m = _media.Current;
        _card.Visibility = m != null ? Visibility.Visible : Visibility.Collapsed;
        Color? colors = null;
        if (m != null)
        {
            _title.Text = m.Title;
            _artist.Text = string.IsNullOrEmpty(m.Artist) ? m.AppName : m.Artist;
            _art.ImageSource = m.Thumbnail;
            if (_playGlyphHost != null) _playGlyphHost.Text = m.IsPlaying ? "" : "";
            _eq.IsPlaying = m.IsPlaying;
            var d = m.Duration.TotalSeconds;
            _progress.Width = d > 0 ? Math.Clamp(m.LivePosition.TotalSeconds / d, 0, 1) * _track.ActualWidth : 0;
            // the sky takes the album's colours while it plays
            if (m.IsPlaying && m.Thumbnail != null && m.Accent != Color.FromRgb(0x30, 0xD1, 0x58)) colors = m.Accent;
        }
        if (colors != _colors)
        {
            _colors = colors;
            _aurora.SetColors(colors);
            foreach (var c in _covers) c.Aurora.SetColors(colors);
            var p = colors is { } c2 ? AuroraBackdrop.FromAccent(c2) : AuroraBackdrop.Notch;
            Motion.Color(_minA, GradientStop.ColorProperty, AccentTheme.Lighter(p[0], 0.2), 1800);
            Motion.Color(_minB, GradientStop.ColorProperty, p[1], 1800);
        }
        SetCompact(_lyBox.Visibility == Visibility.Visible || _breakUntil != null, IsLoaded);
    }

    /// <summary>Counts the break down, changes the idea every 20 seconds, and closes when the break is over.</summary>
    private void BreakTick()
    {
        if (_breakUntil is not { } until) return;
        var left = until - DateTime.Now;
        if (left <= TimeSpan.Zero)
        {
            _breakLeft.Text = "0:00";
            _allowClose = true;
            Dismiss("break over");
            return;
        }
        _breakLeft.Text = $"{(int)left.TotalMinutes}:{left.Seconds:00}";
        var tip = (int)((DateTime.Now - _shownAt).TotalSeconds / 20) % Tips.Length;
        if (tip != _tipIndex || _breakTip.Text.Length == 0)
        {
            _tipIndex = tip;
            _breakTip.Text = Tips[tip];
            _breakTip.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)));
        }
    }

    private static readonly string[] Warnings =
    {
        "Not yet — the break isn't over 🙂",
        "Nice try! Your eyes and back need this 💙",
        "Still on break. Stretch while you wait 🧘",
        "Hands off the keyboard — you've earned these minutes ☕",
    };
    private int _warnCount;

    private void TriedToLeave()
    {
        var left = (_breakUntil ?? DateTime.Now) - DateTime.Now;
        Warn(Warnings[_warnCount++ % Warnings.Length] + $"  ·  {(int)left.TotalMinutes}:{left.Seconds:00} left");
        if ((DateTime.Now - _lastEscape).TotalSeconds < 8) return;   // don't nag on every key press
        _lastEscape = DateTime.Now;
        EscapeAttempt?.Invoke(left);
    }

    private void Warn(string text)
    {
        _breakWarn.Text = text;
        _breakWarn.BeginAnimation(OpacityProperty, new DoubleAnimationUsingKeyFrames
        {
            KeyFrames =
            {
                new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))),
                new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3200))),
                new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3800))),
            },
        });
        var shake = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(420) };
        foreach (var (x, ms) in new[] { (-10.0, 60), (9.0, 130), (-6.0, 200), (4.0, 270), (0.0, 420) })
            shake.KeyFrames.Add(new EasingDoubleKeyFrame(x, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms))));
        _breakWarn.RenderTransform.BeginAnimation(TranslateTransform.XProperty, shake);
    }

    /// <summary>Shows the line being sung, with the one before and after; a new line slides up and fades in.</summary>
    private void RefreshLyrics()
    {
        var m = _media.Current;
        var ly = _lyrics?.Invoke();
        if (m == null || ly == null || !ly.Synced)
        {
            _lyIdx = int.MinValue;
            if (_lyBox.Visibility == Visibility.Visible) { _lyBox.Visibility = Visibility.Collapsed; SetCompact(_breakUntil != null, IsLoaded); }
            return;
        }
        var lines = ly.Lines;
        var idx = ly.IndexAt(m.LivePosition);
        if (_lyBox.Visibility != Visibility.Visible) { _lyBox.Visibility = Visibility.Visible; SetCompact(true, IsLoaded); }
        _lyBox.Opacity = m.IsPlaying ? 1 : 0.55;
        if (idx == _lyIdx) return;
        _lyIdx = idx;
        _lyPrev.Text = idx > 0 ? lines[idx - 1].Text : "";
        _lyNow.Text = idx >= 0 ? lines[idx].Text : "♪   ♪   ♪";
        _lyNext.Text = idx + 1 < lines.Count ? lines[idx + 1].Text : "";
        _lyPrev.Visibility = _lyPrev.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _lyNext.Visibility = _lyNext.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _lyNow.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = Motion.Out });
        _lyNow.RenderTransform.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, TimeSpan.FromMilliseconds(520)) { EasingFunction = Motion.OutQuint });
    }

    /// <summary>Smooth (30 fps) for a moment while Jango jumps or wakes, then back to his sleepy 8 fps.</summary>
    private void Lively(int ms)
    {
        _pulse.Interval = TimeSpan.FromMilliseconds(33);
        _livelyUntil = DateTime.Now.AddMilliseconds(ms);
    }
    private DateTime _livelyUntil;

    /// <summary>One frame of everything that moves by itself.</summary>
    private void Waves()
    {
        var now = DateTime.Now;
        var dt = Math.Min(0.5, (now - _lastWaves).TotalSeconds);
        _lastWaves = now;
        var t = (now - _shownAt).TotalSeconds;
        _aurora.Step(t, dt);
        foreach (var c in _covers) c.Aurora.Step(t, dt);
    }

    private void Pulse()
    {
        var now = DateTime.Now;
        _lastPulse = now;
        if (now > _livelyUntil && _pulse.Interval.TotalMilliseconds < _basePulse - 1) _pulse.Interval = TimeSpan.FromMilliseconds(_basePulse);
        var t = (now - _shownAt).TotalSeconds;
        _jango?.Step(0, 0.15);
        // z z z: each rises and fades over 2.4 s, one every 1.1 s
        var size = _buddy.Width;
        foreach (var (z, move, phase) in _zs)
        {
            var u = ((t - phase) % 3.3 + 3.3) % 3.3;
            if (t < phase || u > 2.4) { z.Opacity = 0; continue; }
            z.Opacity = u < 0.6 ? u / 0.6 * 0.9 : 0.9 * (1 - (u - 0.6) / 1.8);
            move.Y = -size * 0.42 * u / 2.4;
            move.X = size * 0.18 * u / 2.4;
        }
        if (_hintBob != null && _breakUntil == null) _hintBob.Y = -2.5 - 2.5 * Math.Sin(t * Math.PI / 1.3);
        if (_dot != null) _dot.Opacity = 0.675 + 0.325 * Math.Cos(t * Math.PI / 1.1);
        if (_sky != null)
        {
            Waves();
            var dt = Math.Min(0.25, (now - _lastSky).TotalSeconds);
            _lastSky = now;
            _sky.Step(dt);
        }
    }

    // ------------------------------------------------------------------ every monitor
    private void CoverOtherMonitors()
    {
        try
        {
            foreach (var (r, primary) in Native.Monitors())
            {
                if (primary) continue;
                var c = new StandbyCover(r, _manual, OnCoverInput);
                c.Aurora.SetColors(_colors, 0);
                c.Show();
                _covers.Add(c);
            }
        }
        catch (Exception ex) { App.Log("standby covers: " + ex.Message); }
    }

    private void OnCoverInput(string what)
    {
        if (_breakUntil != null) { TriedToLeave(); Activate(); return; }
        if (Settled()) Dismiss("other screen: " + what);
    }

    // ------------------------------------------------------------------ coming and going
    /// <summary>
    /// Fades something in, then lets go of the animation. (An opacity animation that's still "holding" at 1 makes WPF draw
    /// that element, or for the window the whole screen, through an extra layer on every frame: twice the cost.)
    /// </summary>
    private static void FadeIn(UIElement el, int ms)
    {
        el.Visibility = Visibility.Visible;
        var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(ms)) { EasingFunction = Motion.Out };
        a.Completed += (_, _) => { el.BeginAnimation(OpacityProperty, null); el.Opacity = 1; };
        el.BeginAnimation(OpacityProperty, a);
    }

    private void Enter()
    {
        FadeIn(this, 500);
        _sceneMove.Y = _h * 0.06;
        Motion.To(_sceneMove, TranslateTransform.YProperty, 0, 900, Motion.OutQuint, 60);
    }

    // a short grace period so the click / shortcut that opened it doesn't close it straight away
    private bool Settled() => (DateTime.Now - _shownAt).TotalMilliseconds > 700;

    private static bool IsControl(object source)
    {
        for (var d = source as DependencyObject; d != null; d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
            if (d is FrameworkElement { Tag: "ctl" }) return true;
        return false;
    }

    private void WireInput()
    {
        PreviewKeyDown += (_, e) =>
        {
            var k = e.Key == Key.System ? e.SystemKey : e.Key;
            if (_breakUntil != null)
            {
                e.Handled = true;
                // emergency: hold Ctrl+Shift+E for 5 seconds
                var mods = Keyboard.Modifiers;
                if (k == Key.E && mods.HasFlag(ModifierKeys.Control) && mods.HasFlag(ModifierKeys.Shift))
                {
                    if (_emergencySince == DateTime.MaxValue) _emergencySince = DateTime.Now;
                    var held = (DateTime.Now - _emergencySince).TotalSeconds;
                    if (held >= 5) { EmergencyExit?.Invoke(); _allowClose = true; Dismiss("break: emergency exit"); }
                    else Warn($"Emergency exit… keep holding ({Math.Ceiling(5 - held)} s)");
                    return;
                }
                _emergencySince = DateTime.MaxValue;
                if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
                TriedToLeave();
                return;
            }
            if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            e.Handled = true;
            if (Settled()) Dismiss("key " + k);
        };
        PreviewKeyUp += (_, e) => { if (e.Key == Key.E) _emergencySince = DateTime.MaxValue; };

        // the media card's buttons work; anywhere else: swipe up (or just click) to leave
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (_closing || IsControl(e.OriginalSource)) return;
            if (_breakUntil != null) { TriedToLeave(); return; }
            _dragFrom = e.GetPosition(this);
            CaptureMouse();
        };
        PreviewMouseRightButtonDown += (_, e) =>
        {
            if (_closing || IsControl(e.OriginalSource)) return;
            if (_breakUntil != null) { TriedToLeave(); return; }
            if (Settled()) Dismiss("click");
        };
        PreviewMouseMove += (_, e) =>
        {
            if (_closing) return;
            var p = e.GetPosition(this);
            if (_dragFrom is { } from && e.LeftButton == MouseButtonState.Pressed)
            {
                var dy = p.Y - from.Y;
                _sceneMove.BeginAnimation(TranslateTransform.YProperty, null);
                _sceneMove.Y = dy < 0 ? dy * 0.7 : dy * 0.15;   // follows the finger up, resists going down
                return;
            }
            if (_manual) return;
            _mouseStart ??= p;
            if ((p - _mouseStart.Value).Length > 12 && Settled()) Dismiss("mouse");
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_dragFrom is not { } from) return;
            _dragFrom = null;
            ReleaseMouseCapture();
            var d = e.GetPosition(this) - from;
            if (d.Y < -110 || (d.Length < 10 && Settled())) { Dismiss(d.Y < -110 ? "swipe up" : "click"); return; }
            Motion.To(_sceneMove, TranslateTransform.YProperty, 0, 520, Motion.Spring(0.35));   // not far enough: spring back
        };
    }

    /// <summary>QA: renders the standby screen to an image without showing the window.</summary>
    public System.Windows.Media.Imaging.BitmapSource RenderPreview()
    {
        Refresh();
        RefreshLyrics();
        BreakTick();
        for (int i = 0; i < 40; i++) _jango?.Step(0, 0.15);
        _aurora.SetColors(_colors, 0);
        Waves();
        Pulse();
        var root = (FrameworkElement)Content;
        var size = new Size(Width, Height);
        root.Measure(size);
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        Refresh();
        root.UpdateLayout();
        for (int i = 0; i < 40; i++) _sky?.Step(0.1);   // let the snow and rain spread over the screen
        root.UpdateLayout();
        var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Width, (int)Height, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(root);
        return rtb;
    }

    /// <summary>Jango wakes up, the scene slides up and away, and it closes.</summary>
    public void Dismiss(string why = "")
    {
        if (_closing) return;
        if (_breakUntil != null && !_allowClose) return;   // breaks only end when the time is up (or by emergency)
        _closing = true;
        App.Log("standby: closing (" + why + ")");
        ReleaseMouseCapture();
        if (_jango != null) { _jango.Sleepy = false; _jango.React("wake"); Lively(2000); }
        if (_eyes != null) { _eyes.SetBaseMood(EyeMood.Happy); _eyes.Jump(); }
        _zzz.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)));
        var wait = TimeSpan.FromMilliseconds(IsVisible ? 300 : 0);
        var up = new DoubleAnimation(-_h * 0.22, TimeSpan.FromMilliseconds(420)) { BeginTime = wait, EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        _sceneMove.BeginAnimation(TranslateTransform.YProperty, up);
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(420)) { BeginTime = wait, EasingFunction = Motion.Out };
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
        foreach (var c in _covers) c.FadeOut(wait);
    }
}

/// <summary>Plain dimmed aurora over another monitor while the privacy screen is up (nothing of that screen shows).</summary>
internal sealed class StandbyCover : Window
{
    public AuroraBackdrop Aurora { get; } = new(dim: 0.35);
    private Point? _start;

    public StandbyCover(Native.RECT r, bool manual, Action<string> input)
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; ShowActivated = false;
        Background = Brushes.Black; Cursor = Cursors.None;
        Left = r.Left; Top = r.Top; Width = 100; Height = 100;   // the real size is set in pixels below
        Content = Aurora;
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            Native.AddExStyle(h, Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
            Native.SetWindowPos(h, Native.HWND_TOPMOST, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, 0x0040 | 0x0010 /*SHOWWINDOW|NOACTIVATE*/);
        };
        Opacity = 0;
        Loaded += (_, _) =>
        {
            var a = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(500));
            a.Completed += (_, _) => { BeginAnimation(OpacityProperty, null); Opacity = 1; };   // don't keep a full-screen layer
            BeginAnimation(OpacityProperty, a);
        };
        PreviewMouseDown += (_, _) => input("click");
        PreviewMouseMove += (_, e) =>
        {
            if (manual) return;
            var p = e.GetPosition(this);
            _start ??= p;
            if ((p - _start.Value).Length > 12) input("mouse");
        };
    }

    public void FadeOut(TimeSpan after) =>
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(420)) { BeginTime = after });
}

/// <summary>A notification as the privacy screen shows it.</summary>
public sealed record AwayNote(string App, string Title, string Body, ImageSource? Icon, string Glyph, Color? Tint, DateTime At);
