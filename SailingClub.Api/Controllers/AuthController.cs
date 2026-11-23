using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
namespace SailingClub.Api.Controllers;

[ApiController, Route("api/auth")]
public class AuthController(SignInManager<IdentityUser> signIn, UserManager<IdentityUser> users, IAntiforgery antiforgery) : ControllerBase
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

    private async Task<object> Describe(IdentityUser u) => new { email = u.Email, roles = await users.GetRolesAsync(u) };
}
