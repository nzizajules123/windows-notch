using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>
/// Holiday mode, following the calendar: through December it's Christmas (snow drifting from the notch now and then,
/// Jango in a Santa hat and scarf, a daily "18 days to Christmas!"); after Christmas it's New Year (a party hat, "4 days
/// to 2027!", a 10-second countdown at 23:59:50 on 31 December and fireworks out of the pill at midnight).
/// Switched off with Control → 🎄 Holiday.
/// </summary>
public partial class NotchWindow
{
    private readonly DispatcherTimer _holidayTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private DateTime _nextFlurry = DateTime.Now.AddMinutes(3);
    private Celebration? _celebration;
    private DispatcherTimer? _newYearTimer;
    private int _lastCount = -1;

    /// <summary>Which season it is on a day: Christmas (1–26 December), New Year (27 December – 1 January), or none.</summary>
    internal static (string season, string outfit) Season(DateTime d) =>
        d.Month == 12 && d.Day <= 26 ? ("christmas", "santa")
        : (d.Month == 12 && d.Day >= 27) || (d.Month == 1 && d.Day == 1) ? ("newyear", "party")
        : ("", "");

    /// <summary>Jango's clothes right now ("" outside the season or with Holiday mode off).</summary>
    private string HolidayOutfit => _settings.HolidayEnabled ? Season(DateTime.Now).outfit : "";

    /// <summary>The day's greeting, about the event that's coming (or today's).</summary>
    internal static string? Greeting(DateTime d)
    {
        if (d.Month == 12 && d.Day <= 23)
        {
            var n = 25 - d.Day;
            return $"🎄 {n} days to Christmas!";
        }
        if (d.Month == 12 && d.Day == 24) return "🎄 It's Christmas Eve! Tomorrow's the big day 🎁";
        if (d.Month == 12 && d.Day == 25) return "🎅 Merry Christmas! 🎄🎁";
        if (d.Month == 12 && d.Day == 26) return "🎁 Hope you had a lovely Christmas!";
        if (d.Month == 12 && d.Day <= 30) { var n = 32 - d.Day; return $"🎆 {n} days to {d.Year + 1}!"; }
        if (d.Month == 12 && d.Day == 31) return $"🎆 Last day of {d.Year}! See you in {d.Year + 1} ✨";
        if (d.Month == 1 && d.Day == 1) return $"🎉 Happy New Year {d.Year}! 🎆";
        return null;
    }

    private void InitHoliday()
    {
        if (App.SnapshotDir != null) return;
        HolidayChip.IsChecked = _settings.HolidayEnabled;
        _holidayTimer.Tick += (_, _) => HolidayTick();
        _holidayTimer.Start();
    }

    private void HolidayTick()
    {
        var now = DateTime.Now;
        var (season, outfit) = Season(now);
        if (_jango != null) _jango.Outfit = _settings.HolidayEnabled ? outfit : "";
        if (!_settings.HolidayEnabled || season.Length == 0) return;

        // 31 December, the last minutes: get ready for the countdown
        if (now.Month == 12 && now.Day == 31 && now.Hour == 23 && now.Minute >= 58 && _newYearTimer == null) StartNewYearCountdown();

        if (JangoAnchor() == null || _standby != null || _talk.Active || Expanded || _intro) return;

        // once a day, when you're at the PC: today's greeting, with snow (or confetti, or fireworks on New Year's Day)
        var today = now.ToString("yyyy-MM-dd");
        if (_settings.HolidayGreeted != today && Frost.IdleTime() < TimeSpan.FromMinutes(1))
        {
            _settings.HolidayGreeted = today;
            _settings.Save();
            if (Greeting(now) is { } g) Say(g, 6500, speak: false);
            if (now.Month == 1 && now.Day == 1) PlayEffect("fireworks", 9);
            else if (season == "newyear") PlayEffect("confetti", 3);
            else PlayEffect("snow", now.Day == 25 ? 22 : 11);
            _nextFlurry = now.AddMinutes(Rng.Next(7, 12));
            return;
        }

        // a little snow now and then (not while you're away or watching something full screen)
        if (now >= _nextFlurry)
        {
            _nextFlurry = now.AddMinutes(Rng.Next(7, 12));
            if (Frost.IdleTime() < TimeSpan.FromMinutes(2) && !IsFullscreenForeground()) PlayEffect("snow", 9);
        }
    }

    /// <summary>Plays snow / confetti / fireworks out of the pill.</summary>
    private bool PlayEffect(string kind, double seconds)
    {
        if (_celebration != null && kind != "fireworks") return false;
        var pill = JangoAnchor() ?? new Rect(SystemParameters.PrimaryScreenWidth / 2 - 90, 0, 180, 34);
        try
        {
            _celebration?.Close();
            var c = _celebration = Celebration.Play(pill, kind, seconds, gold: Season(DateTime.Now).season == "newyear");
            c.Closed += (_, _) => { if (_celebration == c) _celebration = null; };
            if (kind != "snow") _jango?.React("surprised");
            App.Log($"holiday: {kind} for {seconds:0} s");
            return true;
        }
        catch (Exception ex) { App.Log("holiday effect: " + ex.Message); return false; }
    }

    /// <summary>The last seconds of the year: 10, 9, 8… then fireworks and "Happy New Year 2027!".</summary>
    private void StartNewYearCountdown()
    {
        _newYearTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        var target = new DateTime(DateTime.Now.Year + 1, 1, 1);
        _newYearTimer.Tick += (_, _) =>
        {
            var left = (target - DateTime.Now).TotalSeconds;
            if (left > 10.5) return;
            if (left > 0)
            {
                var s = (int)Math.Ceiling(left);
                if (s != _lastCount) { _lastCount = s; Say($"🎆  {s}", 1100, speak: false); _jango?.React(s <= 3 ? "surprised" : "happy"); }
                return;
            }
            _newYearTimer!.Stop();
            _newYearTimer = null;
            _lastCount = -1;
            _settings.HolidayGreeted = target.ToString("yyyy-MM-dd");   // the New Year's Day greeting is this
            _settings.Save();
            Say($"🎆 Happy New Year {target.Year}! 🎉", 9000, speak: false);
            PlayEffect("fireworks", 14);
            App.Log("holiday: happy new year");
        };
        _newYearTimer.Start();
    }

    private void HolidayChip_Click(object sender, RoutedEventArgs e)
    {
        _settings.HolidayEnabled = HolidayChip.IsChecked == true;
        _settings.Save();
        HolidayTick();
        var (season, _) = Season(DateTime.Now);
        if (_settings.HolidayEnabled && season.Length > 0) { Say(Greeting(DateTime.Now) ?? "🎄 Holiday mode on", 3500, speak: false); PlayEffect(season == "newyear" ? "confetti" : "snow", 6); }
        else Say(_settings.HolidayEnabled ? "🎄 Holiday mode on · it shows up in December" : "Holiday mode off", 2600, speak: false);
    }

    private static object[] HolidayTools() => new object[]
    {
        new { name = "holiday_effect", description = "Play a fun effect out of the notch: snow falling, a confetti burst, or fireworks. For 'make it snow', 'let it snow', 'show me fireworks', 'celebrate', 'confetti!'. It also knows the season: Christmas and New Year greetings show by themselves in December.",
              parameters = Obj(new { effect = Choice("Which effect", "snow", "confetti", "fireworks") }, "effect") },
    };

    private Task<(string, bool)?> RunHolidayActionAsync(string name, JsonElement args)
    {
        if (name != "holiday_effect") return Task.FromResult<(string, bool)?>(null);
        var kind = Arg(args, "effect") is "confetti" or "fireworks" ? Arg(args, "effect") : "snow";
        var ok = PlayEffect(kind, kind == "snow" ? 14 : kind == "fireworks" ? 9 : 3);
        return Task.FromResult<(string, bool)?>((ok ? $"Playing {kind} out of the notch now. Say something short and cheerful." : "Another effect is still playing.", false));
    }
}
