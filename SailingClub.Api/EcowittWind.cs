using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
namespace SailingClub.Api;

/// <summary>
/// The club's Ecowitt weather station, through Ecowitt's public API (v3, "real_time"). The keys come from the club's
/// ecowitt.net account (User profile: Private center): keep them in user-secrets or the server's secret store, never in
/// appsettings. Until all three are set the home page simply shows no wind.
/// </summary>
public class EcowittOptions
{
    public string ApplicationKey { get; set; } = "";
    public string ApiKey { get; set; } = "";
    /// <summary>The weather station's MAC address, as shown on ecowitt.net (for example 00:11:22:33:44:55).</summary>
    public string Mac { get; set; } = "";
}

/// <summary>
/// The wind at Combs now, for the home page. A singleton: the last reading is kept for a couple of minutes, so however many
/// people open the home page, Ecowitt is asked at most once every two minutes.
/// </summary>
public class EcowittWind(IOptions<EcowittOptions> options, IHttpClientFactory http, ILogger<EcowittWind> log)
{
    private static readonly TimeSpan Keep = TimeSpan.FromMinutes(2);        // a reading is reused this long
    private static readonly TimeSpan KeepFailure = TimeSpan.FromMinutes(1); // after a failure, wait this long before trying again
    private const string Url = "https://api.ecowitt.net/api/v3/device/real_time";
    private const int Knots = 8;   // Ecowitt's wind_speed_unitid for knots

    private readonly EcowittOptions o = options.Value;
    private readonly SemaphoreSlim gate = new(1, 1);
    private WindReading? last;
    private DateTimeOffset nextFetch = DateTimeOffset.MinValue;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(o.ApplicationKey) && !string.IsNullOrWhiteSpace(o.ApiKey) && !string.IsNullOrWhiteSpace(o.Mac);

    /// <summary>The latest wind reading, or null when the station is not set up or cannot be reached.</summary>
    public async Task<WindReading?> NowAsync(CancellationToken ct)
    {
        if (!IsConfigured) return null;
        if (DateTimeOffset.UtcNow < nextFetch) return last;
        await gate.WaitAsync(ct);
        try
        {
            if (DateTimeOffset.UtcNow < nextFetch) return last;   // someone else fetched it while we waited
            var reading = await FetchAsync(ct);
            // Keep showing the last good reading through a short outage; the page shows its time, so an old one is plain.
            if (reading is not null) last = reading;
            nextFetch = DateTimeOffset.UtcNow + (reading is null ? KeepFailure : Keep);
            return last;
        }
        finally { gate.Release(); }
    }

    private async Task<WindReading?> FetchAsync(CancellationToken ct)
    {
        var query = $"?application_key={Uri.EscapeDataString(o.ApplicationKey)}&api_key={Uri.EscapeDataString(o.ApiKey)}" +
                    $"&mac={Uri.EscapeDataString(o.Mac)}&call_back=wind&wind_speed_unitid={Knots}";
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var res = await http.CreateClient("Ecowitt").GetAsync(Url + query, timeout.Token);
            if (!res.IsSuccessStatusCode) { log.LogWarning("Ecowitt answered {Status}", (int)res.StatusCode); return null; }
            using var doc = await JsonDocument.ParseAsync(await res.Content.ReadAsStreamAsync(timeout.Token), cancellationToken: timeout.Token);
            var root = doc.RootElement;
            if (Number(root, "code") is not 0m)
            {
                log.LogWarning("Ecowitt refused the wind request: {Message}", root.TryGetProperty("msg", out var m) ? m.ToString() : "no message");
                return null;
            }
            if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object
                || !data.TryGetProperty("wind", out var wind)) { log.LogWarning("Ecowitt sent no wind data"); return null; }

            var speed = Value(wind, "wind_speed");
            var direction = Value(wind, "wind_direction");
            if (speed.Value is not decimal s || direction.Value is not decimal d) { log.LogWarning("Ecowitt wind data was incomplete"); return null; }
            var gust = Value(wind, "wind_gust").Value;
            var deg = (int)Math.Round(d) % 360;
            var at = speed.Time is long t ? DateTimeOffset.FromUnixTimeSeconds(t) : DateTimeOffset.UtcNow;
            return new WindReading(Math.Round(s, 1), gust is decimal g ? Math.Round(g, 1) : null, deg, Compass(deg), "kn", at);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
        {
            log.LogWarning("Could not read the wind from Ecowitt: {Error}", e.Message);
            return null;
        }
    }

    // Ecowitt writes each reading as { "time": "1700000000", "unit": "knots", "value": "3.2" }, numbers as strings.
    private static (decimal? Value, long? Time) Value(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var e) || e.ValueKind != JsonValueKind.Object) return (null, null);
        var time = Number(e, "time");
        return (Number(e, "value"), time is decimal t ? (long)t : null);
    }

    private static decimal? Number(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var e)) return null;
        if (e.ValueKind == JsonValueKind.Number && e.TryGetDecimal(out var n)) return n;
        if (e.ValueKind == JsonValueKind.String
            && decimal.TryParse(e.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var p)) return p;
        return null;
    }

    private static readonly string[] Points =
        ["N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW"];
    /// <summary>The 16-point compass name for a bearing in degrees (where the wind comes from).</summary>
    public static string Compass(int degrees) => Points[(int)Math.Round(((degrees % 360) + 360) % 360 / 22.5) % 16];
}
