using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using SailingClub.Domain;
namespace SailingClub.Api;

/// <summary>
/// Gives a member a login with no password yet and emails them a link to choose one. The link carries an Identity
/// password-reset token: it works once (the security stamp changes when the password is set) and expires after
/// <see cref="LinkLife"/>. Used for family members added with an email address.
/// </summary>
public class LoginInvites(UserManager<IdentityUser> users, Mailer mailer, ILogger<LoginInvites> log)
{
    public static readonly TimeSpan LinkLife = TimeSpan.FromDays(3);

    /// <summary>
    /// Creates the login (role Member) and links it to the member. The caller saves the member. Returns an error message
    /// for the person adding them, or null. Run it inside the caller's transaction so a failure leaves nothing behind.
    /// </summary>
    public async Task<(IdentityUser? User, string? Error)> CreateAsync(Member member)
    {
        if (string.IsNullOrWhiteSpace(member.Email)) return (null, "An email address is needed for a login.");
        if (await users.FindByEmailAsync(member.Email) is not null)
            return (null, "That email address already has a login with the club. Use a different one, or leave it blank.");

        var user = new IdentityUser { UserName = member.Email, Email = member.Email, EmailConfirmed = false };
        var created = await users.CreateAsync(user);   // no password: they choose it from the email
        if (!created.Succeeded) return (null, string.Join(" ", created.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, "Member");
        member.IdentityUserId = user.Id;
        return (user, null);
    }

    /// <summary>Emails the set-password link. Returns false (and logs why) if it could not be sent.</summary>
    public async Task<bool> SendAsync(IdentityUser user, string firstName, HttpRequest request)
    {
        var baseUrl = mailer.BaseUrl(request);
        if (baseUrl is null) { log.LogError("Cannot send a set-password link: Email:BaseUrl is not configured"); return false; }

        var token = WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(await users.GeneratePasswordResetTokenAsync(user)));
        var link = $"{baseUrl}/#/set-password?email={Uri.EscapeDataString(user.Email!)}&token={token}";
        var body = $"Hello {firstName},\n\nYou have been added as a member of Combs Sailing Club. To sign in, choose your password by opening this link:\n\n{link}\n\n" +
                   $"The link works for {(int)LinkLife.TotalDays} days. If it runs out, ask the club for a new one.\n\n" +
                   "If you were not expecting this, you can ignore this message.";
        try
        {
            await mailer.SendAsync(user.Email!, "Choose your password - Combs Sailing Club", body);
            return true;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Could not send a set-password link to {Email}", user.Email);
            return false;
        }
    }
}
