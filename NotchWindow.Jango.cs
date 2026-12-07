using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>Jango, the 3D companion beside the pill: he follows the notch, talks with the voice AI, jumps at
/// notifications, dances to music, dozes when you're away, and starts a chat when clicked.</summary>
public partial class NotchWindow
{
    private JangoWindow? _jango;
    private readonly DispatcherTimer _jangoTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private void SyncJango()
    {
        if (App.SnapshotDir != null) return;
        if (_settings.JangoEnabled && _jango == null)
        {
            _jango = new JangoWindow(JangoAnchor);
            _jango.Clicked += () => ToggleLiveTalk("jango");
            _jango.Outfit = HolidayOutfit;
            _jango.Show();
            _jangoTimer.Tick -= JangoTick;
            _jangoTimer.Tick += JangoTick;
            _jangoTimer.Start();
            JangoFromTalk(_talk.State);
        }
        else if (!_settings.JangoEnabled && _jango != null)
        {
            _jangoTimer.Stop();
            _jango.Close();
            _jango = null;
        }
        JangoChip.IsChecked = _settings.JangoEnabled;
        // the 🤖 button in the top row: dimmed with a slash while he's hidden
        JangoGlyph.Opacity = _settings.JangoEnabled ? 1 : 0.4;
        JangoOffSlash.Visibility = _settings.JangoEnabled ? Visibility.Collapsed : Visibility.Visible;
        JangoButton.ToolTip = _settings.JangoEnabled ? "Hide Jango (the 3D face beside the notch)" : "Show Jango (the 3D face beside the notch)";
    }

    /// <summary>Shows or hides Jango (from the 🤖 button, Control → Jango, or by voice).</summary>
    private void SetJango(bool on)
    {
        _settings.JangoEnabled = on;
        _settings.Save();
        SyncJango();
        Say(on ? "Jango's here 👋" : "Bye Jango 👋", 2200, speak: false);
    }

    private void JangoButton_Click(object sender, RoutedEventArgs e) => SetJango(!_settings.JangoEnabled);

    /// <summary>Where the pill is on screen (DIPs), or null when Jango should hide: full-screen apps, break and
    /// standby screens, the lock screen, the launch intro.</summary>
    private Rect? JangoAnchor()
    {
        if (_intro || _standby != null || NotchHost.Opacity < 0.5 || !IsVisible || Native.IsSessionLocked()) return null;
        try
        {
            var r = Notch.TransformToAncestor(this).TransformBounds(new Rect(0, 0, Notch.ActualWidth, Notch.ActualHeight));
            r.Offset(Left, Top);
            return r;
        }
        catch { return null; }
    }

    private void JangoTick(object? s, EventArgs e)
    {
        if (_jango == null) return;
        _jango.Dancing = _media.Current?.IsPlaying == true && !_talk.Active;
        _jango.Sleepy = Frost.IdleTime() > TimeSpan.FromMinutes(3);
    }

    private void JangoFromTalk(LiveTalkService.TalkState st)
    {
        if (_jango == null) return;
        _jango.Doing = st switch
        {
            LiveTalkService.TalkState.Speaking => JangoWindow.Activity.Talking,
            LiveTalkService.TalkState.Listening => JangoWindow.Activity.Listening,
            LiveTalkService.TalkState.Connecting => JangoWindow.Activity.Thinking,
            _ => JangoWindow.Activity.Idle,
        };
    }

    private void JangoChip_Click(object sender, RoutedEventArgs e) => SetJango(JangoChip.IsChecked == true);

    private static object[] JangoTools() => new object[]
    {
        new { name = "show_jango", description = "Show or hide Jango, the little 3D companion beside the notch (he talks when you talk, dances to music). For 'hide Jango', 'bring Jango back'.",
              parameters = Obj(new { on = Bool("true = show him, false = hide him") }, "on") },
    };

    private Task<(string, bool)?> RunJangoActionAsync(string name, JsonElement args)
    {
        if (name != "show_jango") return Task.FromResult<(string, bool)?>(null);
        _settings.JangoEnabled = ArgBool(args, "on", true);
        _settings.Save();
        SyncJango();
        return Task.FromResult<(string, bool)?>((_settings.JangoEnabled ? "Jango is back beside the notch." : "Jango is hidden (the 🤖 button at the top of the open notch brings him back).", false));
    }
}
