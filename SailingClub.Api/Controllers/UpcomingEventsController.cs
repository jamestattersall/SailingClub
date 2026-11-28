using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The "coming events" panel on the public home page. Anyone sees title, date, time and type. A signed-in active member
/// also gets how many duty places are still unfilled, and which duties they are on at the event.
/// </summary>
[ApiController, Route("api/upcoming-events"), AllowAnonymous]
public class UpcomingEventsController(ClubDbContext db, UserManager<IdentityUser> users) : ControllerBase
{
    [HttpGet]
    public async Task<List<UpcomingEventDto>> List()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var events = await db.ClubEvents.AsNoTracking().Include(e => e.EventType).Include(e => e.Duties)
            .Where(e => e.Date >= today && e.Date <= today.AddDays(120))
            .OrderBy(e => e.Date).ThenBy(e => e.StartTime).Take(8).ToListAsync();

        // Only the linked member of a signed-in login counts; the "act as" header is not honoured on this public page.
        var userId = User.Identity?.IsAuthenticated == true ? users.GetUserId(User) : null;
        var member = userId is null ? null
            : await db.Members.AsNoTracking().FirstOrDefaultAsync(m => m.IdentityUserId == userId && m.Status == MemberStatus.Active);

        var filled = new Dictionary<int, int>();
        var mine = new HashSet<int>();
        if (member is not null)
        {
            var slotIds = events.SelectMany(e => e.Duties).Select(d => d.DutySlotId).ToList();
            var assignments = await db.DutyAssignments.AsNoTracking().Where(a => slotIds.Contains(a.DutySlotId))
                .Select(a => new { a.DutySlotId, a.MemberId }).ToListAsync();
            filled = assignments.GroupBy(a => a.DutySlotId).ToDictionary(g => g.Key, g => g.Count());
            mine = assignments.Where(a => a.MemberId == member.MemberId).Select(a => a.DutySlotId).ToHashSet();
        }

        return events.Select(e => new UpcomingEventDto(e.ClubEventId, e.Title, e.Date, e.StartTime, e.EventType.Name,
            member is null ? null : e.Duties.Sum(d => Math.Max(0, d.RequiredCount - filled.GetValueOrDefault(d.DutySlotId))),
            member is null ? null : e.Duties.Where(d => mine.Contains(d.DutySlotId)).Select(d => d.Role).Distinct().Order().ToList())).ToList();
    }
}
