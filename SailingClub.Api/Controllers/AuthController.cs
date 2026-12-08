using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

[ApiController, Route("api/auth")]
public class AuthController(SignInManager<IdentityUser> signIn, UserManager<IdentityUser> users, IAntiforgery antiforgery, ClubDbContext db) : ControllerBase
{
    public record LoginRequest(string Email, string Password, bool Remember);
    public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

    // Call on boot and again after login/logout (the token is bound to the current identity).
    [HttpGet("csrf"), AllowAnonymous]
    public IActionResult Csrf()
    {
        var t = antiforgery.GetAndStoreTokens(HttpContext);
        Response.Cookies.Append("XSRF-TOKEN", t.RequestToken!, new CookieOptions
        { HttpOnly = false, Secure = true, SameSite = SameSiteMode.Strict });
        return NoContent();
    }

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginRequest r)
    {
        var user = await users.FindByEmailAsync(r.Email);
        if (user is null) return Problem("Email or password is incorrect.", statusCode: 401);
        var res = await signIn.PasswordSignInAsync(user, r.Password, r.Remember, lockoutOnFailure: true);
        if (res.IsLockedOut) return Problem("Too many attempts. Try again in 15 minutes.", statusCode: 403);
        if (!res.Succeeded) return Problem("Email or password is incorrect.", statusCode: 401);
        return Ok(await Describe(user));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout() { await signIn.SignOutAsync(); return NoContent(); }

    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var user = await users.GetUserAsync(User);
        return user is null ? Unauthorized() : Ok(await Describe(user));
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest r)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Unauthorized();
        var result = await users.ChangePasswordAsync(user, r.CurrentPassword, r.NewPassword);
        if (!result.Succeeded) return Problem(string.Join(" ", result.Errors.Select(e => e.Description)), statusCode: 400);
        await signIn.RefreshSignInAsync(user);
        return NoContent();
    }

    /// <summary>
    /// "Forgot your password?": emails a link to choose a new one (see <see cref="LoginInvites.SendResetAsync"/>).
    /// The answer is the same whether or not the address has a login, so it cannot be used to find out who is a member.
    /// </summary>
    [HttpPost("forgot-password"), AllowAnonymous, EnableRateLimiting("signup")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest r, [FromServices] LoginInvites invites)
    {
        var user = await users.FindByEmailAsync(r.Email.Trim());
        if (user?.Email is not null) await invites.SendResetAsync(user, Request);   // a failure is logged; the answer stays the same
        return NoContent();
    }

    /// <summary>
    /// "Forgot your password?" with the six-digit code from the email instead of the link (see <see cref="ResetCodes"/>).
    /// A right code returns the same token the link carries, for POST set-password. Every failure gets the same answer,
    /// whether or not the address has a login.
    /// </summary>
    [HttpPost("reset-code"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> ResetCode(VerifyCodeRequest r, [FromServices] LoginInvites invites)
    {
        var user = await users.FindByEmailAsync(r.Email.Trim());
        if (user?.Email is null || !await ResetCodes.UseAsync(db, user, r.Code))
            return Problem("That code is not right, or it has expired. Check you used the code from the latest email, " +
                           "or ask for a new email.", statusCode: 400);
        return Ok(new { email = user.Email, token = await invites.TokenAsync(user) });
    }

    /// <summary>
    /// From an emailed "choose your password" link: a new login (see <see cref="LoginInvites"/>) or "Forgot your password?".
    /// Sets the password, confirms the email (the link proved they receive it), lifts any lockout and signs them in.
    /// The token works once.
    /// </summary>
    [HttpPost("set-password"), AllowAnonymous, EnableRateLimiting("login")]
    public async Task<IActionResult> SetPassword(SetPasswordRequest r)
    {
        const string gone = "This link has expired or has already been used. Use \"Forgot your password?\" on the sign-in page to get a new one, or sign in if you have already chosen a password.";
        var user = await users.FindByEmailAsync(r.Email.Trim());
        if (user is null) return Problem(gone, statusCode: 410);

        string token;
        try { token = System.Text.Encoding.UTF8.GetString(Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(r.Token.Trim())); }
        catch (FormatException) { return Problem(gone, statusCode: 410); }

        var result = await users.ResetPasswordAsync(user, token, r.Password);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == "InvalidToken")) return Problem(gone, statusCode: 410);
            return Problem(string.Join(" ", result.Errors.Select(e => e.Description)), statusCode: 400);
        }
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
        }
        await ResetCodes.ClearAsync(db, user);   // any code from the same email is no longer needed
        // Someone locked out by wrong guesses can sign in again once they have proved they own the email address.
        await users.ResetAccessFailedCountAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await signIn.SignInAsync(user, isPersistent: false);
        return Ok(await Describe(user));
    }

    // hasMember: false for a login made online whose membership application has not been sent yet (it goes to #/join).
    private async Task<object> Describe(IdentityUser u) => new
    {
        email = u.Email, roles = await users.GetRolesAsync(u),
        hasMember = await db.Members.AnyAsync(m => m.IdentityUserId == u.Id)
    };
}
