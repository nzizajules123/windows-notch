using System.Windows;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>
/// Two effects: screenshots fly into the notch and land on the shelf (Control → 📸 Shots), and a rainbow voice orb
/// sits beside the pill during a voice chat (Control → 🔮 Orb).
/// </summary>
public partial class NotchWindow
{
    private ScreenshotWatcher? _shots;
    private VoiceOrb? _orb;

    private void InitShotsAndGlow()
    {
        if (App.SnapshotDir != null) return;
        ShotsChip.IsChecked = _settings.ScreenshotFly;
        GlowChip.IsChecked = _settings.RainbowGlow;
        _shots = new ScreenshotWatcher(Dispatcher);
        _shots.Taken += OnScreenshot;
        _shots.Start();
        Closed += (_, _) => { _shots?.Dispose(); _orb?.Close(); };
    }

    private void OnScreenshot(string path)
    {
        if (!_settings.ScreenshotFly) return;
        App.Log("screenshot: " + System.IO.Path.GetFileName(path));
        void Land()
        {
            _shelf.AddPaths(new[] { path });
            Eyes.Jump();
            _jango?.React("happy");
            Say("📸 Screenshot saved to your shelf", 2600, speak: false);
        }
        // straight onto the shelf when the notch is hidden (a full-screen game, the privacy screen)
        if (JangoAnchor() is not { } pill || _standby != null) { _shelf.AddPaths(new[] { path }); return; }
        ScreenshotFly.Play(path, pill, Land);
    }

    /// <summary>Top-center anchor for the Liquid-Glass Voice Orb (stays valid while the top notch pill hides during live talk).</summary>
    private Rect? OrbAnchor()
    {
        if (_intro || _standby != null || Native.IsSessionLocked()) return null;
        try
        {
            if (IsVisible && Notch.ActualWidth > 0 && Notch.ActualHeight > 0)
            {
                var r = Notch.TransformToAncestor(this).TransformBounds(new Rect(0, 0, Notch.ActualWidth, Notch.ActualHeight));
                r.Offset(Left, Top);
                return r;
            }
        }
        catch { }
        return new Rect(SystemParameters.PrimaryScreenWidth / 2 - 110, 6, 220, 34);
    }

    private bool _notchHiddenForOrb;
    private bool OrbReplacesNotch => _talk.Active && _settings.RainbowGlow;

    /// <summary>Hides or restores the entire top notch pill, its dark shadow, glow, blur, and hot zone.</summary>
    private void SetNotchHiddenForOrb(bool hidden)
    {
        if (hidden)
        {
            var first = !_notchHiddenForOrb;
            _notchHiddenForOrb = true;
            NotchHost.IsHitTestVisible = false;
            TopHotZone.IsHitTestVisible = false;
            if (first || NotchHost.Opacity > 0.01) Motion.To(NotchHost, OpacityProperty, 0, 220);
            if (first || NotchShadow.Opacity > 0.01) Motion.To(NotchShadow, OpacityProperty, 0, 220);
            if (first || NotchGlow.Opacity > 0.01) Motion.To(NotchGlow, OpacityProperty, 0, 220);
            SetBlur(false);
            HideBubble();
            return;
        }
        _notchHiddenForOrb = false;
        NotchHost.IsHitTestVisible = true;
        TopHotZone.IsHitTestVisible = true;
        if (!_intro && _standby == null)
        {
            Motion.To(NotchHost, OpacityProperty, 1, 260);
            Motion.To(NotchShadow, OpacityProperty, _mode == Mode.Collapsed ? 0.55 : 1, 260);
            SetBlur(true);
        }
    }

    /// <summary>Follows the voice chat: hides the top notch pill and replaces it with the Liquid-Glass Voice Orb.</summary>
    private void UpdateGlow(LiveTalkService.TalkState st)
    {
        if (st == LiveTalkService.TalkState.Off || !_settings.RainbowGlow)
        {
            _orb?.Leave();
            SetNotchHiddenForOrb(false);
            return;
        }
        _orb ??= new VoiceOrb(
            OrbAnchor,
            () => _talk.MicLevel,
            () => ToggleLiveTalk("orb"),
            () => Native.IsForegroundAppMaximized(_hwnd, _orb?.Handle ?? IntPtr.Zero));
        _orb.State = st switch
        {
            LiveTalkService.TalkState.Speaking => VoiceOrb.Mode.Speaking,
            LiveTalkService.TalkState.Listening => VoiceOrb.Mode.Listening,
            _ => VoiceOrb.Mode.Connecting,
        };
        _orb.Appear();
        // Completely hide the top notch pill, its dark shadow, glow, and blur so only the Voice Orb is visible
        SetNotchHiddenForOrb(true);
    }

    private void ShotsChip_Click(object sender, RoutedEventArgs e)
    {
        _settings.ScreenshotFly = ShotsChip.IsChecked == true;
        _settings.Save();
        Say(_settings.ScreenshotFly ? "📸 Screenshots fly into the shelf" : "Screenshots stay where they are", 2400, speak: false);
    }

    private void GlowChip_Click(object sender, RoutedEventArgs e)
    {
        _settings.RainbowGlow = GlowChip.IsChecked == true;
        _settings.Save();
        UpdateGlow(_talk.State);
        Say(_settings.RainbowGlow ? "🔮 The rainbow orb shows while we talk" : "No orb while we talk", 2400, speak: false);
    }
}
