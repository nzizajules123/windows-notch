using System.Text.Json;
using System.Windows.Media;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>Watch-and-help: the notch keeps an eye on the screen and speaks up when something's wrong.</summary>
public partial class NotchWindow
{
    private ScreenWatch? _watchSvc;
    private ScreenWatch Watch
    {
        get
        {
            if (_watchSvc != null) return _watchSvc;
            _watchSvc = new ScreenWatch(() => _talk.ApiKey) { Paused = Native.IsSessionLocked };
            _watchSvc.Found += msg => Dispatcher.BeginInvoke(() => OnWatchFound(msg));
            _watchSvc.Stopped += why => Dispatcher.BeginInvoke(() =>
            {
                Say("👀 Stopped watching your screen" + (why == "time's up" ? " (an hour is up)" : ""), 4000, speak: false);
                if (_talk.Active) _ = _talk.SayToModelAsync($"(Watch mode stopped by itself: {why}. Tell the user in a few words.)");
            });
            return _watchSvc;
        }
    }

    private static object[] WatchTools() => new object[]
    {
        new { name = "watch_screen", description = "Turn watch-and-help mode on or off: you keep an eye on the user's screen (checked every few seconds, only when it changes) and tell them when you see a clear problem — an error, a failing build, a bug or typo in code with its line, a wrong answer in homework. Use it for 'watch my screen', 'help me while I code', 'check my homework as I go', 'stop watching'. It stops by itself after the time given (default 60 min).",
              parameters = Obj(new { on = Bool("true = start watching, false = stop"), focus = Str("What they're doing / what to look out for, e.g. 'coding in Python', 'maths homework'"),
                                     minutes = Int("How long to watch (5–180, default 60)") }, "on") },
    };

    private Task<(string, bool)?> RunWatchActionAsync(string name, JsonElement args)
    {
        if (name != "watch_screen") return Task.FromResult<(string, bool)?>(null);
        if (!ArgBool(args, "on", true))
        {
            if (!Watch.On) return Task.FromResult<(string, bool)?>(("Watch mode wasn't on.", false));
            Watch.Stop();
            Say("👀 Stopped watching", 2600, speak: false);
            return Task.FromResult<(string, bool)?>(("Stopped watching the screen.", false));
        }
        if (!_talk.HasKey) return Task.FromResult<(string, bool)?>(("Watch mode needs the Gemini key.", false));
        var focus = Arg(args, "focus");
        var mins = Math.Clamp(ArgInt(args, "minutes", 60), 5, 180);
        Watch.Start(focus, mins);
        Eyes.Express(EyeMood.Surprised, 900);
        Say("👀 Watching your screen" + (focus.Length > 0 ? " · " + focus : ""), 4000, speak: false);
        return Task.FromResult<(string, bool)?>(($"Watching the screen for the next {mins} minutes" + (focus.Length > 0 ? $" ({focus})" : "") +
            ". When something is clearly wrong you'll get a note starting with \"(Watch mode\" — then tell the user briefly. Say \"stop watching\" to end it.", false));
    }

    private void OnWatchFound(string msg)
    {
        if (!Watch.On) return;
        Eyes.Express(EyeMood.Surprised, 1200);
        Eyes.Jump(1.15);
        if (_talk.Active)
        {
            // in a conversation: the notch says it in its own words
            _ = _talk.SayToModelAsync($"(Watch mode — on the user's screen you just noticed: {msg} Tell them in one short sentence and offer to help.)");
            return;
        }
        // not talking: a bubble (and the voice, if it's on) plus a card that stays in Alerts
        Say("👀 " + msg, 9000);
        ShowNotif(new NotifData("Notch is watching", "Spotted something", msg, null, "", null, Color.FromRgb(0xFF, 0x9F, 0x0A)));
    }
}
