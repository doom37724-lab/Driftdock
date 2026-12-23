using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace Driftdock.Sys;

/// <summary>Where the owner wants the weather for. Rounded to about a kilometre.</summary>
public sealed record Spot(string Typed, string Name, double Lat, double Lon);
public enum Skies { Clear, Partly, Cloudy, Fog, Rain, Snow, Storm }
public sealed record Day(DateOnly Date, Skies Sky, int High, int Low, int? Rain);
public sealed record Forecast(int Now, int Feels, Skies Sky, string Words, bool Light, IReadOnlyList<Day> Days);

/// <summary>
/// The weather for a ZIP code, from Open-Meteo.com. It asks nothing until the owner types a place, and then sends only that place.
/// </summary>
public sealed class Weather(Func<HttpMessageHandler>? handler = null, bool pretend = false)
{
    public const string Page = "https://open-meteo.com/";
    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(30), Again = TimeSpan.FromMinutes(5), Old = TimeSpan.FromHours(3);
    Spot? _for; DateTime _got, _tried; bool _busy;
    public Forecast? Now { get; private set; }
    public event Action? Changed;
    public static bool Celsius { get; } = RegionInfo.CurrentRegion.IsMetric;

    async Task<byte[]?> Get(string url)
    {
        try
        {
            using var c = new HttpClient(handler?.Invoke() ?? new SocketsHttpHandler { UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(10) }, true) { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1024 * 1024 };
            c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Driftdock");
            using var r = await c.GetAsync(url); return r.IsSuccessStatusCode ? await r.Content.ReadAsByteArrayAsync() : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { return null; }
    }

    /// <summary>What to look for: the first five digits of a ZIP code, a postal code, or the name of a town. Null when it can't be a place.</summary>
    internal static (string text, bool code)? Clean(string typed)
    {
        var t = string.Join(' ', typed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)); if (t.Length is < 3 or > 60) return null;
        if (t.Length == 10 && t[5] == '-' && t.Where((_, i) => i != 5).All(char.IsAsciiDigit)) t = t[..5];
        if (t.Any(c => !char.IsLetterOrDigit(c) && c is not (' ' or '-' or '\'' or '.' or ','))) return null;
        return (t, t.Any(char.IsAsciiDigit));
    }

    /// <summary>Finds the place. The second part says whether there was an answer at all.</summary>
    public async Task<(Spot? spot, bool answered)> Find(string typed)
    {
        if (Clean(typed) is not var (text, code)) return (null, true);
        if (pretend) return (text == "10001" ? new("10001", "New York, New York", 40.71, -74.01) : null, true);
        var lands = !code ? [""] : new[] { RegionInfo.CurrentRegion.TwoLetterISORegionName, text.Length == 5 && text.All(char.IsAsciiDigit) ? "US" : "" }.Where(l => l.Length == 2).Distinct().ToArray();
        bool answered = false;
        foreach (var land in lands)
        {
            // a town may be typed as "Austin, Texas": the service wants only the town, the rest picks between the answers
            var name = code ? text : text.Split(',')[0].Trim();
            if (await Get($"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name)}&count=20&language=en{(land.Length > 0 ? "&countryCode=" + land : "")}") is not { } json) continue;
            answered = true; if (Place(json, text, code) is { } s) return (s, true);
        }
        return (null, answered);
    }
    internal static Spot? Place(byte[] json, string text, bool code)
    {
        try
        {
            using var d = JsonDocument.Parse(json); if (!d.RootElement.TryGetProperty("results", out var all)) return null;
            var state = !code && text.Contains(',') ? text[(text.IndexOf(',') + 1)..].Trim() : ""; Spot? first = null;
            foreach (var r in all.EnumerateArray())
            {
                // only a place that really has this code: a wrong town's weather is worse than none
                if (code && !(r.TryGetProperty("postcodes", out var p) && p.EnumerateArray().Any(x => string.Equals(x.GetString(), text, StringComparison.OrdinalIgnoreCase)))) continue;
                string part = r.TryGetProperty("admin1", out var a) ? a.GetString() ?? "" : "", land = r.TryGetProperty("country", out var c) ? c.GetString() ?? "" : "", name = r.GetProperty("name").GetString() ?? "";
                double lat = Math.Round(r.GetProperty("latitude").GetDouble(), 2), lon = Math.Round(r.GetProperty("longitude").GetDouble(), 2); if (name.Length == 0 || Math.Abs(lat) > 90 || Math.Abs(lon) > 180) continue;
                var s = new Spot(text, part.Length > 0 ? $"{name}, {part}" : land.Length > 0 ? $"{name}, {land}" : name, lat, lon);
                if (state.Length == 0 || part.StartsWith(state, StringComparison.OrdinalIgnoreCase) || land.StartsWith(state, StringComparison.OrdinalIgnoreCase)) return s;
                first ??= s;
            }
            return first;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>Called every second. Asks again only when the weather is half an hour old.</summary>
    public async void Look(Spot? spot)
    {
        var now = DateTime.UtcNow;
        if (spot != _for) { _for = spot; _got = _tried = default; if (Now is not null) { Now = null; Changed?.Invoke(); } }
        if (Now is not null && now - _got > Old) { Now = null; Changed?.Invoke(); }   // yesterday's weather is no weather
        if (spot is null || _busy || now - _got < Fresh || now - _tried < Again) return;
        _busy = true; _tried = now;
        try
        {
            var f = pretend ? Pretend() : await Get(Url(spot, Celsius)) is { } json ? Read(json) : null;
            if (f is null || spot != _for) return;
            Now = f; _got = DateTime.UtcNow; Changed?.Invoke();
        }
        finally { _busy = false; }
    }
    /// <summary>True when the last question got no answer.</summary>
    public bool Failed => !_busy && Now is null && _tried != default;
    internal static string Url(Spot s, bool celsius) => string.Create(CultureInfo.InvariantCulture, $"https://api.open-meteo.com/v1/forecast?latitude={s.Lat:0.##}&longitude={s.Lon:0.##}&current=temperature_2m,apparent_temperature,weather_code,is_day&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&temperature_unit={(celsius ? "celsius" : "fahrenheit")}&timezone=auto&forecast_days=6");

    internal static Forecast? Read(byte[] json)
    {
        try
        {
            using var d = JsonDocument.Parse(json); var c = d.RootElement.GetProperty("current"); var a = d.RootElement.GetProperty("daily");
            int R(JsonElement e) => (int)Math.Round(e.GetDouble(), MidpointRounding.AwayFromZero);
            var days = new List<Day>(); var dates = a.GetProperty("time"); JsonElement sky = a.GetProperty("weather_code"), high = a.GetProperty("temperature_2m_max"), low = a.GetProperty("temperature_2m_min"), rain = a.GetProperty("precipitation_probability_max");
            for (int i = 0; i < dates.GetArrayLength(); i++)
            {
                if (sky[i].ValueKind != JsonValueKind.Number || high[i].ValueKind != JsonValueKind.Number || low[i].ValueKind != JsonValueKind.Number) continue;   // the last day can still be empty
                days.Add(new(DateOnly.ParseExact(dates[i].GetString()!, "yyyy-MM-dd", CultureInfo.InvariantCulture), Meaning(R(sky[i])).sky, R(high[i]), R(low[i]), rain[i].ValueKind == JsonValueKind.Number ? R(rain[i]) : null));
            }
            var (now, words) = Meaning(R(c.GetProperty("weather_code"))); bool light = R(c.GetProperty("is_day")) == 1;
            return new(R(c.GetProperty("temperature_2m")), R(c.GetProperty("apparent_temperature")), now, words == "Sunny" && !light ? "Clear" : words, light, days);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException or ArgumentNullException) { return null; }
    }
    /// <summary>The numbers weather services use for the sky (WMO codes), in plain words.</summary>
    internal static (Skies sky, string words) Meaning(int code) => code switch
    {
        0 => (Skies.Clear, "Sunny"), 1 => (Skies.Partly, "Mostly clear"), 2 => (Skies.Partly, "Partly cloudy"), 3 => (Skies.Cloudy, "Cloudy"),
        45 or 48 => (Skies.Fog, "Fog"), 51 or 53 or 55 => (Skies.Rain, "Drizzle"), 56 or 57 or 66 or 67 => (Skies.Rain, "Freezing rain"),
        61 => (Skies.Rain, "Light rain"), 63 => (Skies.Rain, "Rain"), 65 => (Skies.Rain, "Heavy rain"), 71 or 77 => (Skies.Snow, "Light snow"), 73 => (Skies.Snow, "Snow"), 75 => (Skies.Snow, "Heavy snow"),
        80 or 81 => (Skies.Rain, "Showers"), 82 => (Skies.Rain, "Heavy showers"), 85 or 86 => (Skies.Snow, "Snow showers"), 95 => (Skies.Storm, "Thunderstorm"), 96 or 99 => (Skies.Storm, "Storm with hail"), _ => (Skies.Cloudy, "Cloudy")
    };
    static Forecast Pretend() { var t = DateOnly.FromDateTime(DateTime.Now); return new(53, 51, Skies.Partly, "Partly cloudy", true, [new(t, Skies.Partly, 59, 41, 10), new(t.AddDays(1), Skies.Rain, 55, 44, 80), new(t.AddDays(2), Skies.Storm, 51, 39, 90), new(t.AddDays(3), Skies.Clear, 48, 33, 0), new(t.AddDays(4), Skies.Snow, 34, 25, 60), new(t.AddDays(5), Skies.Fog, 41, 30, 15)]); }
}
