using System.Globalization;
using SailingClub.Domain;
namespace SailingClub.Api;

/// <summary>
/// Emails about duty swaps (MeController): to the member who asked when someone accepts, and to both when the duties change
/// hands. Sent after saving; a failed email is logged and does not undo anything. A member with no email address is skipped.
/// </summary>
public class DutySwapMail(Mailer mailer, ILogger<DutySwapMail> log)
{
    /// <summary>A duty in words, e.g. "Galley at Club race day on Saturday 9 January". Its event must be loaded.</summary>
    public static string Describe(DutySlot slot) =>
        $"{slot.Role} at {slot.ClubEvent.Title} on {slot.ClubEvent.Date.ToString("dddd d MMMM", CultureInfo.GetCultureInfo("en-GB"))}"
        + (slot.ClubEvent.StartTime is { } time ? $", {time}" : "");

    /// <summary>Tells the member who asked that someone will swap, so they can choose one of that member's duties.</summary>
    public Task AcceptedAsync(Member asked, Member acceptedBy, string duty, HttpRequest request) =>
        TellAsync(asked, $"{Name(acceptedBy)} will swap a duty with you - Combs Sailing Club",
            $"{Name(acceptedBy)} has accepted your request to swap this duty:\n\n{duty}\n\n" +
            "To finish the swap, choose which of their duties you will do instead, under Duties. Until then the duty is still yours.", request);

    /// <summary>Tells both members which duty each now has.</summary>
    public async Task SwappedAsync(Member asked, string askedNowDoes, Member acceptedBy, string acceptedByNowDoes, HttpRequest request)
    {
        await TellSwappedAsync(asked, askedNowDoes, acceptedBy, acceptedByNowDoes, request);
        await TellSwappedAsync(acceptedBy, acceptedByNowDoes, asked, askedNowDoes, request);
    }

    private Task TellSwappedAsync(Member to, string nowDoes, Member other, string otherNowDoes, HttpRequest request) =>
        TellAsync(to, "Your duty has been swapped - Combs Sailing Club",
            $"You and {Name(other)} have swapped duties.\n\nYou will now do:\n{nowDoes}\n\n{Name(other)} will do:\n{otherNowDoes}", request);

    private static string Name(Member m) => $"{m.FirstName} {m.LastName}";

    private async Task TellAsync(Member to, string subject, string body, HttpRequest request)
    {
        if (string.IsNullOrWhiteSpace(to.Email)) return;
        var link = mailer.BaseUrl(request) is { } site ? $"\n\nSee your duties: {site}/#/me/duties" : "";
        try { await mailer.SendAsync(to.Email, subject, $"Hello {to.FirstName},\n\n{body}{link}\n"); }
        catch (Exception ex) { log.LogError(ex, "Could not send '{Subject}' to {To}", subject, to.Email); }
    }
}
