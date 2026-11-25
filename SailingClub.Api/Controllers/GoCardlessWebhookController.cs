using GoCardless;
using GoCardless.Exceptions;
using GoCardless.Resources;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace SailingClub.Api.Controllers;

/// <summary>
/// GoCardless calls this when billing requests and payments change. It cannot sign in or send our CSRF token, so it is
/// anonymous and exempt from antiforgery; instead every request must carry a valid HMAC signature made with the webhook secret.
/// </summary>
[ApiController, Route("api/webhooks/gocardless"), AllowAnonymous, IgnoreAntiforgeryToken]
public class GoCardlessWebhookController(GoCardlessService gocardless, ILogger<GoCardlessWebhookController> log) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Receive()
    {
        if (!gocardless.IsConfigured) return NotFound();

        // The signature covers the exact bytes sent, so read the raw body rather than model binding it.
        using var reader = new StreamReader(Request.Body);
        var body = await reader.ReadToEndAsync();

        IReadOnlyList<Event> events;
        try { events = WebhookParser.Parse(body, gocardless.WebhookSecret, Request.Headers["Webhook-Signature"].ToString()); }
        catch (InvalidSignatureException)
        {
            log.LogWarning("Rejected a GoCardless webhook with an invalid signature from {Ip}", HttpContext.Connection.RemoteIpAddress);
            return StatusCode(498);   // GoCardless's convention for "invalid token"
        }

        // An exception here answers 500, and GoCardless retries the whole batch; events already applied are skipped.
        foreach (var e in events) await gocardless.HandleAsync(e);
        return NoContent();
    }
}
