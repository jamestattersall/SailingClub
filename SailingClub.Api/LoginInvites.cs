using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>
/// Gives a member a login with no password yet and emails them a link to choose one. The link carries an Identity
/// password-reset token: it works once (the security stamp changes when the password is set) and expires after
/// <see cref="LinkLife"/>. Used for family members added with an email address.
/// </summary>
public class LoginInvites(UserManager<IdentityUser> users, Mailer mailer, ClubDbContext db, ILogger<LoginInvites> log)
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
        var link = await LinkAsync(user, request);
        if (link is null) return false;
        var body = $"Hello {firstName},\n\nYou have been added as a member of Combs Sailing Club. To sign in, choose your password by opening this link:\n\n{link}\n\n" +
                   $"The link works for {(int)LinkLife.TotalDays} days. If it runs out, use \"Forgot your password?\" on the sign-in page to get a new one.\n\n" +
                   "If you were not expecting this, you can ignore this message.";
        return await TrySendAsync(user, "Choose your password - Combs Sailing Club", body);
    }

    /// <summary>
    /// "Forgot your password?": emails the same kind of link, to choose a new password, and a six-digit code to type on the
    /// page instead (<see cref="ResetCodes"/>). The old password keeps working until the new one is saved.
    /// Returns false (and logs why) if it could not be sent.
    /// </summary>
    public async Task<bool> SendResetAsync(IdentityUser user, HttpRequest request)
    {
        var link = await LinkAsync(user, request);
        if (link is null) return false;
        var code = await ResetCodes.NewAsync(db, user);
        var body = "Hello,\n\nWe were asked to reset the password for your Combs Sailing Club login. To choose a new password, open this link:\n\n" +
                   $"{link}\n\nThe link works once, for {(int)LinkLife.TotalDays} days.\n\n" +
                   $"Or type this code on the page where you asked for this email:\n\n{code}\n\n" +
                   $"The code works for {(int)ResetCodes.Life.TotalMinutes} minutes.\n\n" +
                   "If you did not ask for this, you can ignore this message: your password has not changed.";
        return await TrySendAsync(user, "Reset your password - Combs Sailing Club", body);
    }

    private async Task<string?> LinkAsync(IdentityUser user, HttpRequest request)
    {
        var baseUrl = mailer.BaseUrl(request);
        if (baseUrl is null) { log.LogError("Cannot send a set-password link: Email:BaseUrl is not configured"); return null; }
        return $"{baseUrl}/#/set-password?email={Uri.EscapeDataString(user.Email!)}&token={await TokenAsync(user)}";
    }

    /// <summary>A password-reset token in the form POST api/auth/set-password expects (Base64Url of its UTF-8 text).</summary>
    public async Task<string> TokenAsync(IdentityUser user) =>
        WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(await users.GeneratePasswordResetTokenAsync(user)));

    private async Task<bool> TrySendAsync(IdentityUser user, string subject, string body)
    {
        try
        {
            await mailer.SendAsync(user.Email!, subject, body);
            return true;
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Could not send a set-password link to {Email}", user.Email);
            return false;
        }
    }
}
