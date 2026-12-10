using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The wind at Combs for the public home page, from the club's Ecowitt station (see <see cref="EcowittWind"/>). Anonymous on
/// purpose: it is shown to every visitor, and the reading is cached so visitors never reach Ecowitt themselves.
/// </summary>
[ApiController, Route("api/weather"), AllowAnonymous]
public class WeatherController(EcowittWind wind) : ControllerBase
{
    /// <summary>The latest wind reading, or 204 No Content when the station is not set up or cannot be reached.</summary>
    [HttpGet("wind")]
    public async Task<ActionResult<WindReading>> Wind(CancellationToken ct) =>
        await wind.NowAsync(ct) is { } reading ? reading : NoContent();
}
