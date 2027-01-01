using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SunCalcSharp;
namespace SailingClub.Api;

/// <summary>
/// The 7-day forecast for Combs Reservoir, from Open-Meteo (free for non-commercial use, no key; the page must credit them).
/// A singleton: the forecast is kept for a few minutes, so however many people open the page, Open-Meteo is asked at most
/// once in that time.
/// </summary>
public class OpenMeteoForecast(IHttpClientFactory http, ILogger<OpenMeteoForecast> log)
{
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(5);        // a forecast is reused this long
    private static readonly TimeSpan KeepFailure = TimeSpan.FromMinutes(1); // after a failure, wait this long before trying again
    private static readonly TimeSpan TooOld = TimeSpan.FromHours(3);        // through an outage, show the last one no longer than this
    private const double Latitude = 53.3123, Longitude = -1.9440;   // Combs Reservoir
    private static readonly TimeZoneInfo Uk = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
    private const int FullDays = 2;   // today and tomorrow list every hour still to come; later days just their daylight hours
    // Times come back as local clock times (Europe/London), winds in knots, visibility in metres.
    private static readonly string Url = FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={Latitude}&longitude={Longitude}") +
        "&hourly=temperature_2m,visibility,wind_speed_10m,wind_gusts_10m,wind_direction_10m,is_day&daily=sunset" +
        "&wind_speed_unit=kn&timezone=Europe%2FLondon&forecast_days=7";

    private readonly SemaphoreSlim gate = new(1, 1);
    private WeatherForecast? last;
    private DateTimeOffset nextFetch = DateTimeOffset.MinValue;

    /// <summary>The latest forecast, or null when Open-Meteo cannot be reached and there is no recent one to show.</summary>
    public async Task<WeatherForecast?> LatestAsync(CancellationToken ct)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (DateTimeOffset.UtcNow >= nextFetch)
            {
                // Not tied to this visitor's request: others may be waiting for the same forecast.
                var forecast = await FetchAsync();
                if (forecast is not null) last = forecast;
                nextFetch = DateTimeOffset.UtcNow + (forecast is null ? KeepFailure : Keep);
            }
            return last is not null && DateTimeOffset.UtcNow - last.FetchedAt < TooOld ? last : null;
        }
        finally { gate.Release(); }
    }

    private async Task<WeatherForecast?> FetchAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using var res = await http.CreateClient("OpenMeteo").GetAsync(Url, timeout.Token);
            if (!res.IsSuccessStatusCode) { log.LogWarning("Open-Meteo answered {Status}", (int)res.StatusCode); return null; }
            var data = await res.Content.ReadFromJsonAsync<Response>(Json, timeout.Token);
            var days = data is { Hourly: not null, Daily: not null } ? Days(data.Hourly, data.Daily) : [];
            if (days.Count == 0) { log.LogWarning("Open-Meteo sent no forecast"); return null; }
            return new WeatherForecast(DateTimeOffset.UtcNow, days);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogWarning("Could not read the forecast from Open-Meteo: {Error}", e.Message);
            return null;
        }
    }

    // Each day is summed up over its daylight hours, when people are on the water: a gale at 3am should not put them off.
    private static List<ForecastDay> Days(Hourly h, Daily d)
    {
        var hours = new List<(string Time, bool Daylight, ForecastHour Hour)>();
        for (var i = 0; i < h.Time.Length; i++)
        {
            if (At(h.Speed, i) is not double speed || At(h.Gusts, i) is not double gust
                || At(h.Direction, i) is not double direction || At(h.Temperature, i) is not double temperature) continue;
            var degrees = Whole(direction) % 360;
            hours.Add((h.Time[i], At(h.IsDay, i) == 1, new ForecastHour(h.Time[i][11..], Whole(speed), Whole(gust), degrees,
                EcowittWind.Compass(degrees), Whole(temperature), At(h.Visibility, i) is double v ? Whole(v) : null)));
        }

        // Written the same way as Open-Meteo's times, so they compare as text.
        var thisHour = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Uk).ToString("yyyy-MM-dd'T'HH':00'", CultureInfo.InvariantCulture);
        var days = new List<ForecastDay>();
        for (var i = 0; i < d.Time.Length && i < d.Sunset.Length; i++)
        {
            var all = hours.Where(x => x.Time.StartsWith(d.Time[i], StringComparison.Ordinal)).ToList();
            var day = all.Where(x => x.Daylight).Select(x => x.Hour).ToList();
            if (day.Count == 0) continue;
            var list = i < FullDays ? all.Where(x => string.CompareOrdinal(x.Time, thisHour) >= 0).Select(x => x.Hour).ToList() : day;
            var date = DateOnly.ParseExact(d.Time[i], "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var direction = MainDirection(day);
            days.Add(new ForecastDay(date, d.Sunset[i][11..], DuskOn(date),
                day.Min(x => x.Speed), day.Max(x => x.Speed), day.Max(x => x.Gust), direction, EcowittWind.Compass(direction),
                day.Min(x => x.Temperature), day.Max(x => x.Temperature), day.Min(x => x.Visibility), list));
        }
        return days;
    }

    // Dusk: when evening civil twilight ends (the sun 6 degrees below the horizon). Open-Meteo
    // does not give it, so it is worked out. SunCalc wants a UTC time on the day and answers in UTC.
    private static string? DuskOn(DateOnly date) =>
        SunCalc.GetTimes(date.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc), Latitude, Longitude).Dusk is DateTime dusk
            ? TimeZoneInfo.ConvertTimeFromUtc(dusk, Uk).ToString("HH':'mm", CultureInfo.InvariantCulture)
            : null;

    // The average direction, stronger hours counting for more. Bearings are added as arrows: 350 and 10 average to 0, not 180.
    private static int MainDirection(List<ForecastHour> hours)
    {
        double x = 0, y = 0;
        foreach (var h in hours)
        {
            var angle = h.Direction * Math.PI / 180;
            x += h.Speed * Math.Sin(angle);
            y += h.Speed * Math.Cos(angle);
        }
        return (Whole(Math.Atan2(x, y) * 180 / Math.PI) + 360) % 360;
    }

    private static int Whole(double n) => (int)Math.Round(n, MidpointRounding.AwayFromZero);
    private static double? At(double?[]? values, int i) => values is not null && i < values.Length ? values[i] : null;

    // Open-Meteo's answer: one list per measurement, all in step with Time ("2027-01-01T09:00").
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private record Response(Hourly? Hourly, Daily? Daily);
    private record Daily(string[] Time, string[] Sunset);
    private record Hourly(string[] Time, double?[]? IsDay,
        [property: JsonPropertyName("temperature_2m")] double?[]? Temperature,
        double?[]? Visibility,
        [property: JsonPropertyName("wind_speed_10m")] double?[]? Speed,
        [property: JsonPropertyName("wind_gusts_10m")] double?[]? Gusts,
        [property: JsonPropertyName("wind_direction_10m")] double?[]? Direction);
}
