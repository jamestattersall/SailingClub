using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>
/// Which member the portal (/api/me/*) is about. Normally the member linked to the signed-in login. An Admin may send
/// X-Act-As-Member: {memberId} to use the same screens on someone else's behalf, and so may a Secretary, who looks after
/// member records. The header is ignored for everyone else.
/// </summary>
public static class ActingMember
{
    public const string Header = "X-Act-As-Member";

    /// <summary>True when the caller may act for others (Admin, Secretary) and has asked to.</summary>
    public static bool IsActing(ClaimsPrincipal user, HttpRequest request) =>
        (user.IsInRole("Admin") || user.IsInRole("Secretary")) && request.Headers.ContainsKey(Header);

    public static async Task<Member?> ResolveAsync(ClubDbContext db, UserManager<IdentityUser> users, ClaimsPrincipal user, HttpRequest request)
    {
        if (IsActing(user, request) && int.TryParse(request.Headers[Header].ToString(), out var id))
            return await db.Members.FirstOrDefaultAsync(m => m.MemberId == id);

        var userId = users.GetUserId(user);
        return userId is null ? null : await db.Members.FirstOrDefaultAsync(m => m.IdentityUserId == userId);
    }
}
