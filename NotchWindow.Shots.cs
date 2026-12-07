using System.Windows;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>
/// Two effects: screenshots fly into the notch and land on the shelf (Control → 📸 Shots), and a rainbow glow runs
/// round the screen's edges during a voice chat (Control → 🌈 Glow).
/// </summary>
public partial class NotchWindow
{
    private ScreenshotWatcher? _shots;
    private EdgeGlow? _glow;

    private void InitShotsAndGlow()
    {
        if (App.SnapshotDir != null) return;
        ShotsChip.IsChecked = _settings.ScreenshotFly;
        GlowChip.IsChecked = _settings.RainbowGlow;
        _shots = new ScreenshotWatcher(Dispatcher);
        _shots.Taken += OnScreenshot;
        _shots.Start();
        Closed += (_, _) => { _shots?.Dispose(); _glow?.Close(); };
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

    /// <summary>Follows the voice chat: on while it's connecting, listening or speaking.</summary>
    private void UpdateGlow(LiveTalkService.TalkState st)
    {
        if (st == LiveTalkService.TalkState.Off || !_settings.RainbowGlow) { _glow?.Hide(); return; }
        _glow ??= new EdgeGlow(() => _talk.MicLevel);
        _glow.State = st switch
        {
            LiveTalkService.TalkState.Speaking => EdgeGlow.Mode.Speaking,
            LiveTalkService.TalkState.Listening => EdgeGlow.Mode.Listening,
            _ => EdgeGlow.Mode.Connecting,
        };
        _glow.Show();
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
        Say(_settings.RainbowGlow ? "🌈 Rainbow glow while we talk" : "No glow while we talk", 2400, speak: false);
    }
}
