using System.Globalization;
using System.Net.Http;
using System.Text.Json;

namespace WindowsNotch.Services;

public enum Sky { Clear, PartlyCloudy, Cloudy, Fog, Rain, Snow, Thunder }

/// <summary>
/// The weather where you are, for the little sky inside the notch: clear / clouds / fog / rain / snow / thunder, wind,
/// temperature, day or night, and today's sunrise and sunset (so the sun can move across the pill through the day).
/// From Open-Meteo (free, no key). Where you are: the city you set by voice if any, else Windows location (when it's
/// allowed in Settings → Privacy → Location), else a rough guess from your internet connection.
/// </summary>
public sealed class WeatherService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

    public Sky Sky { get; private set; } = Sky.Clear;
    public bool Windy { get; private set; }
    public double TempC { get; private set; } = double.NaN;
    public double WindKmh { get; private set; }
    public bool IsDay { get; private set; } = true;
    public DateTime Sunrise { get; private set; } = DateTime.Today.AddHours(6);
    public DateTime Sunset { get; private set; } = DateTime.Today.AddHours(18);
    public DateTime NextSunrise { get; private set; } = DateTime.Today.AddDays(1).AddHours(6);
    public string Place { get; private set; } = "";
    public DateTime Updated { get; private set; } = DateTime.MinValue;
    public bool HasData => Updated != DateTime.MinValue;
    public event Action? Changed;

    private (double lat, double lon, string name)? _where;
    private string? _whereFor;   // the city setting the location was found for

    static WeatherService() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("WindowsNotch-Weather");

    /// <param name="city">a city the user chose ("Kigali"), or null to find it automatically</param>
    public async Task RefreshAsync(string? city)
    {
        try
        {
            if (_where == null || _whereFor != (city ?? "")) { _where = await LocateAsync(city); _whereFor = city ?? ""; }
            if (_where is not { } w) return;
            var inv = CultureInfo.InvariantCulture;
            var url = "https://api.open-meteo.com/v1/forecast?latitude=" + w.lat.ToString("0.###", inv) + "&longitude=" + w.lon.ToString("0.###", inv) +
                      "&current=temperature_2m,weather_code,wind_speed_10m,is_day&daily=sunrise,sunset&forecast_days=2&timezone=auto";
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            var cur = doc.RootElement.GetProperty("current");
            TempC = cur.GetProperty("temperature_2m").GetDouble();
            WindKmh = cur.GetProperty("wind_speed_10m").GetDouble();
            IsDay = cur.GetProperty("is_day").GetInt32() == 1;
            Sky = FromCode(cur.GetProperty("weather_code").GetInt32());
            Windy = WindKmh >= 25;
            var daily = doc.RootElement.GetProperty("daily");
            DateTime P(JsonElement a, int i) => DateTime.Parse(a[i].GetString()!, inv);
            var rises = daily.GetProperty("sunrise"); var sets = daily.GetProperty("sunset");
            Sunrise = P(rises, 0); Sunset = P(sets, 0);
            NextSunrise = rises.GetArrayLength() > 1 ? P(rises, 1) : Sunrise.AddDays(1);
            Place = w.name;
            Updated = DateTime.Now;
            App.Log($"weather: {Sky}{(Windy ? " + wind" : "")}, {TempC:0}°C{(Place.Length > 0 ? " in " + Place : "")}");
            Changed?.Invoke();
        }
        catch (Exception ex) { App.Log("weather: " + ex.Message); }
    }

    /// <summary>
    /// What the sky looks like now: the weather, wind, how far the sun (or, at night, the moon) is across its path from
    /// rising to setting (0..1), and whether it's night. Null until the first forecast arrives.
    /// </summary>
    public (Sky sky, bool windy, double f, bool night)? Snapshot()
    {
        if (!HasData) return null;
        var now = DateTime.Now;
        if (now >= Sunrise && now <= Sunset) return (Sky, Windy, (now - Sunrise) / (Sunset - Sunrise), false);
        DateTime from = now > Sunset ? Sunset : Sunset.AddDays(-1);
        DateTime to = now > Sunset ? NextSunrise : Sunrise;
        return (Sky, Windy, Math.Clamp((now - from) / (to - from), 0, 1), true);
    }

    /// <summary>WMO weather codes → what to draw.</summary>
    public static Sky FromCode(int c) => c switch
    {
        0 => Sky.Clear,
        1 or 2 => Sky.PartlyCloudy,
        3 => Sky.Cloudy,
        45 or 48 => Sky.Fog,
        >= 51 and <= 67 or >= 80 and <= 82 => Sky.Rain,
        >= 71 and <= 77 or 85 or 86 => Sky.Snow,
        >= 95 => Sky.Thunder,
        _ => Sky.Cloudy,
    };

    public string Describe() =>
        (Sky switch
        {
            Sky.Clear => IsDay ? "sunny" : "clear",
            Sky.PartlyCloudy => "partly cloudy",
            Sky.Cloudy => "cloudy",
            Sky.Fog => "foggy",
            Sky.Rain => "raining",
            Sky.Snow => "snowing",
            _ => "stormy (thunder)",
        }) + (Windy ? " and windy" : "");

    private static async Task<(double, double, string)?> LocateAsync(string? city)
    {
        // 1) the city they told us
        if (!string.IsNullOrWhiteSpace(city))
        {
            try
            {
                using var doc = JsonDocument.Parse(await Http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(city.Trim())));
                if (doc.RootElement.TryGetProperty("results", out var r) && r.GetArrayLength() > 0)
                {
                    var p = r[0];
                    return (p.GetProperty("latitude").GetDouble(), p.GetProperty("longitude").GetDouble(), p.GetProperty("name").GetString() ?? city);
                }
            }
            catch (Exception ex) { App.Log("weather: city lookup " + ex.Message); }
        }
        // 2) Windows location, when it's allowed
        try
        {
            var access = await Windows.Devices.Geolocation.Geolocator.RequestAccessAsync();
            if (access == Windows.Devices.Geolocation.GeolocationAccessStatus.Allowed)
            {
                var g = new Windows.Devices.Geolocation.Geolocator { DesiredAccuracy = Windows.Devices.Geolocation.PositionAccuracy.Default };
                var pos = await g.GetGeopositionAsync(TimeSpan.FromMinutes(30), TimeSpan.FromSeconds(8));
                return (pos.Coordinate.Point.Position.Latitude, pos.Coordinate.Point.Position.Longitude, "");
            }
        }
        catch (Exception ex) { App.Log("weather: windows location " + ex.Message); }
        // 3) a rough guess from the internet connection (city level)
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync("https://ipapi.co/json/"));
            var r = doc.RootElement;
            if (r.TryGetProperty("latitude", out var la) && la.ValueKind == JsonValueKind.Number)
                return (la.GetDouble(), r.GetProperty("longitude").GetDouble(), r.TryGetProperty("city", out var c) ? c.GetString() ?? "" : "");
        }
        catch (Exception ex) { App.Log("weather: ip location " + ex.Message); }
        return null;
    }
}
