using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The weather at Combs for the public pages: the wind now, from the club's Ecowitt station (see <see cref="EcowittWind"/>), and
/// the 7-day forecast (see <see cref="OpenMeteoForecast"/>). Anonymous on purpose: both are shown to every visitor, and are
/// cached so visitors never reach those services themselves.
/// </summary>
[ApiController, Route("api/weather"), AllowAnonymous]
public class WeatherController(EcowittWind wind, OpenMeteoForecast forecast) : ControllerBase
{
    /// <summary>The latest wind reading, or 204 No Content when the station is not set up or cannot be reached.</summary>
    [HttpGet("wind")]
    public async Task<ActionResult<WindReading>> Wind(CancellationToken ct) =>
        await wind.NowAsync(ct) is { } reading ? reading : NoContent();

    /// <summary>The 7-day forecast, or 503 when it cannot be reached.</summary>
    [HttpGet("forecast")]
    public async Task<ActionResult<WeatherForecast>> Forecast(CancellationToken ct) =>
        await forecast.LatestAsync(ct) is { } latest
            ? latest
            : Problem("The forecast is not available just now. Please try again in a few minutes.", statusCode: 503);
}
