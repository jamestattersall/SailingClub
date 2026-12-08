using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>
/// The six-digit code in a "Forgot your password?" email, typed on the page instead of opening the link (which may open
/// on another device). Kept in Identity's AspNetUserTokens table, one row per login, as "hash|expires ticks|tries", with
/// the code hashed and salted with the login's id. A new email replaces the code. Because it is only six digits it lasts
/// <see cref="Life"/> and allows <see cref="Tries"/> tries; the link stays the long-lived way in.
/// </summary>
public static class ResetCodes
{
    public static readonly TimeSpan Life = TimeSpan.FromMinutes(15);
    public const int Tries = 5;
    private const string Provider = "Club", Name = "PasswordResetCode";

    private static string Hash(string userId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId}:{code}")));

    private static string Format(string hash, long expiresTicks, int tries) => $"{hash}|{expiresTicks}|{tries}";

    /// <summary>Makes a new code for the login (replacing any earlier one) and returns it, for the email.</summary>
    public static async Task<string> NewAsync(ClubDbContext db, IdentityUser user)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var value = Format(Hash(user.Id, code), DateTime.UtcNow.Add(Life).Ticks, 0);
        var updated = await db.UserTokens.Where(t => t.UserId == user.Id && t.LoginProvider == Provider && t.Name == Name)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Value, value));
        if (updated == 0)
        {
            db.UserTokens.Add(new IdentityUserToken<string> { UserId = user.Id, LoginProvider = Provider, Name = Name, Value = value });
            await db.SaveChangesAsync();
        }
        return code;
    }

    /// <summary>
    /// True if the code is the login's current one, unexpired, within its tries. A right code is used up. Each try is
    /// counted first, in one statement that only succeeds on the value just read, so tries made at the same time cannot
    /// get past the limit.
    /// </summary>
    public static async Task<bool> UseAsync(ClubDbContext db, IdentityUser user, string code)
    {
        code = new string(code.Where(char.IsAsciiDigit).ToArray());
        var row = db.UserTokens.Where(t => t.UserId == user.Id && t.LoginProvider == Provider && t.Name == Name);
        var value = await row.Select(t => t.Value).FirstOrDefaultAsync();
        var parts = value?.Split('|');
        if (code.Length != 6 || parts is not { Length: 3 } || !long.TryParse(parts[1], out var expires) || !int.TryParse(parts[2], out var tries)
            || DateTime.UtcNow.Ticks > expires || tries >= Tries)
            return false;

        var counted = await row.Where(t => t.Value == value)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.Value, Format(parts[0], expires, tries + 1)));
        if (counted == 0) return false;

        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(parts[0]), Convert.FromHexString(Hash(user.Id, code))))
            return false;
        await row.ExecuteDeleteAsync();
        return true;
    }

    /// <summary>Removes the login's code, once the password has been changed some other way (such as the link).</summary>
    public static Task ClearAsync(ClubDbContext db, IdentityUser user) =>
        db.UserTokens.Where(t => t.UserId == user.Id && t.LoginProvider == Provider && t.Name == Name).ExecuteDeleteAsync();
}
