using Microsoft.EntityFrameworkCore;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>Qualifications that duties need: choosing one for a duty, and checking a member holds it before they go on the duty.</summary>
public static class QualificationRules
{
    /// <summary>
    /// Checks a qualification chosen for a duty. It must exist, and be active unless the duty already needs it (so a duty
    /// that needs a retired qualification can still be saved). Returns a message to show, or null when it is fine.
    /// </summary>
    public static async Task<string?> CheckChoiceAsync(ClubDbContext db, int? qualificationId, int? current = null)
    {
        if (qualificationId is null || qualificationId == current) return null;
        var q = await db.Qualifications.AsNoTracking().FirstOrDefaultAsync(x => x.QualificationId == qualificationId);
        if (q is null) return "That qualification no longer exists. Reload and choose again.";
        return q.IsActive ? null : $"{q.Name} has been retired, so a duty cannot newly need it.";
    }

    /// <summary>The name of the qualification the member lacks for a duty that needs it, or null if they hold it (or none is needed).</summary>
    public static async Task<string?> MissingAsync(ClubDbContext db, int? qualificationId, int memberId)
    {
        if (qualificationId is null) return null;
        if (await db.MemberQualifications.AnyAsync(x => x.MemberId == memberId && x.QualificationId == qualificationId)) return null;
        return await db.Qualifications.Where(x => x.QualificationId == qualificationId).Select(x => x.Name).FirstAsync();
    }
}
