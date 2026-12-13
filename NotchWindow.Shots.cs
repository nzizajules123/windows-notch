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

    private bool OrbReplacesNotch => _talk.Active && _settings.RainbowGlow;

    /// <summary>Follows the voice chat: hides the top notch pill and replaces it with the Liquid-Glass Voice Orb.</summary>
    private void UpdateGlow(LiveTalkService.TalkState st)
    {
        if (st == LiveTalkService.TalkState.Off || !_settings.RainbowGlow)
        {
            _orb?.Leave();
            if (_orb != null) _orb.Caption = null;
            NotchHost.IsHitTestVisible = true;
            if (!_intro && _standby == null)
            {
                Motion.To(NotchHost, OpacityProperty, 1, 260);
                SetBlur(true);
            }
            return;
        }
        _orb ??= new VoiceOrb(OrbAnchor, () => _talk.MicLevel, () => ToggleLiveTalk("orb"));
        _orb.State = st switch
        {
            LiveTalkService.TalkState.Speaking => VoiceOrb.Mode.Speaking,
            LiveTalkService.TalkState.Listening => VoiceOrb.Mode.Listening,
            _ => VoiceOrb.Mode.Connecting,
        };
        _orb.Caption = _liveLine;
        _orb.Appear();
        // Hide the top notch pill while live voice chat is active so only the Liquid-Glass Orb remains
        NotchHost.IsHitTestVisible = false;
        Motion.To(NotchHost, OpacityProperty, 0, 220);
        SetBlur(false);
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
