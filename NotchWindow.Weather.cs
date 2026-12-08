using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using WindowsNotch.Services;
using WindowsNotch.UI;

namespace WindowsNotch;

/// <summary>
/// The sky inside the closed pill: live weather (the sun crossing the pill through the day, the moon and stars at
/// night, clouds, rain, snow, fog, wind, thunder) and Christmas snow in December. Control → 🌦️ switches the weather
/// off; Control → 🎄 the holiday snow. The AI can tell the weather and change the city it's for.
/// </summary>
public partial class NotchWindow
{
    private readonly WeatherService _weather = new();
    private readonly DispatcherTimer _weatherTimer = new() { Interval = TimeSpan.FromMinutes(15) };
    private PillSky? _sky;

    private void InitWeather()
    {
        if (App.SnapshotDir != null) return;
        WeatherChip.IsChecked = _settings.WeatherEnabled;
        _sky = new PillSky(this, SkyAnchor, _weather, () => _settings.WeatherEnabled,
                           () => _settings.HolidayEnabled && Season(DateTime.Now).season.Length > 0);
        _sky.Start();
        _weatherTimer.Tick += async (_, _) => { if (_settings.WeatherEnabled) await _weather.RefreshAsync(_settings.WeatherCity); };
        _weatherTimer.Start();
        // the first look a few seconds after start-up (not in the way of the intro)
        var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
        first.Tick += async (_, _) => { first.Stop(); if (_settings.WeatherEnabled) await _weather.RefreshAsync(_settings.WeatherCity); };
        first.Start();
        Closed += (_, _) => _sky?.Close();
    }

    /// <summary>The big sky on the privacy / standby / break screen: the weather, and Christmas in the season.</summary>
    private void ShowSkyOn(StandbyWindow screen)
    {
        var season = Season(DateTime.Now).season;
        var holiday = _settings.HolidayEnabled && season.Length > 0;
        screen.ShowSky(_settings.WeatherEnabled ? _weather.Snapshot : null, holiday, holiday && season == "newyear");
    }

    /// <summary>Where the sky goes: the closed pill (nothing while it's open, showing a notification, or hidden).</summary>
    private (Rect pill, double radius)? SkyAnchor()
    {
        if (_mode != Mode.Collapsed || _bannerOpen || _countdown > 0 || _intro) return null;
        if (JangoAnchor() is not { } r) return null;
        return (r, Notch.CornerRadius.BottomLeft);
    }

    private async void WeatherChip_Click(object sender, RoutedEventArgs e)
    {
        _settings.WeatherEnabled = WeatherChip.IsChecked == true;
        _settings.Save();
        if (!_settings.WeatherEnabled) { Say("Weather in the notch off", 2200, speak: false); return; }
        Say("🌦️ Weather in the notch on", 2200, speak: false);
        if (!_weather.HasData) await _weather.RefreshAsync(_settings.WeatherCity);
    }

    private static object[] WeatherTools() => new object[]
    {
        new { name = "weather_now", description = "The weather right now where the user is (the notch shows it as a little sky in the pill): sunny/cloudy/rain/snow/wind, temperature, sunrise and sunset. For 'what's the weather?', 'is it going to rain?', 'how hot is it?', 'when is sunset?'.",
              parameters = Obj(new { }) },
        new { name = "set_weather_city", description = "Change which city the weather is for (when the automatic location is wrong): 'set my weather to Kigali', 'use Paris for the weather'. Empty city = find it automatically again.",
              parameters = Obj(new { city = Str("The city, e.g. 'Kigali' or 'Lyon, France'; empty to go back to automatic") }, "city") },
    };

    private async Task<(string, bool)?> RunWeatherActionAsync(string name, JsonElement args)
    {
        switch (name)
        {
            case "weather_now":
                if (!_weather.HasData || DateTime.Now - _weather.Updated > TimeSpan.FromMinutes(20)) await _weather.RefreshAsync(_settings.WeatherCity);
                if (!_weather.HasData) return ("Couldn't get the weather right now (no internet, or the location couldn't be found). They can say 'set my weather city to …'.", false);
                return ($"Weather{(_weather.Place.Length > 0 ? " in " + _weather.Place : "")}: {_weather.Describe()}, {_weather.TempC:0}°C, wind {_weather.WindKmh:0} km/h. " +
                        $"Sunrise {_weather.Sunrise:HH:mm}, sunset {_weather.Sunset:HH:mm}. Tell them briefly and naturally.", false);
            case "set_weather_city":
                var city = Arg(args, "city").Trim();
                _settings.WeatherCity = city.Length > 0 ? city : null;
                _settings.Save();
                await _weather.RefreshAsync(_settings.WeatherCity);
                if (!_weather.HasData) return ($"Couldn't find the weather for \"{city}\". Ask them to check the city name.", false);
                return ($"The notch's weather is now for {(_weather.Place.Length > 0 ? _weather.Place : city.Length > 0 ? city : "where they are")}: {_weather.Describe()}, {_weather.TempC:0}°C.", false);
        }
        return null;
    }
}
