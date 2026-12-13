using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The club calendar. Scheduling an event copies its event type's default duties onto it; after that the event's
/// duties can be added to or removed freely, without changing the event type.
/// </summary>
[ApiController, Route("api/events"), Authorize(Roles = "Admin,Secretary")]
public class EventsController(ClubDbContext db) : ControllerBase
{
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private async Task<List<ClubEventDto>> LoadAsync(IQueryable<ClubEvent> query)
    {
        var events = await query.AsNoTracking().Include(e => e.EventType).Include(e => e.Duties).ThenInclude(d => d.Qualification)
            .OrderBy(e => e.Date).ThenBy(e => e.StartTime).ThenBy(e => e.Title).ToListAsync();
        var slotIds = events.SelectMany(e => e.Duties).Select(d => d.DutySlotId).ToList();
        var people = await db.DutyAssignments.AsNoTracking().Where(a => slotIds.Contains(a.DutySlotId))
            .Select(a => new { a.DutySlotId, a.MemberId, Name = a.Member.FirstName + " " + a.Member.LastName, a.Status }).ToListAsync();
        var memberIds = people.Select(p => p.MemberId).Distinct().ToList();
        var held = (await db.MemberQualifications.AsNoTracking().Where(x => memberIds.Contains(x.MemberId))
            .Select(x => new { x.MemberId, x.QualificationId }).ToListAsync()).Select(x => (x.MemberId, x.QualificationId)).ToHashSet();
        return events.Select(e => new ClubEventDto(e.ClubEventId, e.Title, e.Date, e.StartTime, e.Notes, e.EventTypeId, e.EventType.Name,
            e.Duties.OrderBy(d => d.Role).Select(d => new EventDutyDto(d.DutySlotId, d.Role, d.RequiredCount, d.Notes, d.QualificationId, d.Qualification?.Name,
                people.Where(p => p.DutySlotId == d.DutySlotId).OrderBy(p => p.Name)
                    .Select(p => new DutyAssignmentDto(p.MemberId, p.Name, p.Status,
                        d.QualificationId is not { } q || held.Contains((p.MemberId, q)))).ToList())).ToList())).ToList();
    }

    [HttpGet]
    public async Task<ActionResult<List<ClubEventDto>>> List(DateOnly from, DateOnly to)
    {
        if (to < from) return Problem("The end date must be on or after the start date.", statusCode: 400);
        if (to.DayNumber - from.DayNumber > 400) return Problem("Choose a range of 400 days or fewer.", statusCode: 400);
        return await LoadAsync(db.ClubEvents.Where(e => e.Date >= from && e.Date <= to));
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ClubEventDto>> Get(int id)
    {
        var list = await LoadAsync(db.ClubEvents.Where(e => e.ClubEventId == id));
        return list.Count == 0 ? NotFound() : list[0];
    }

    /// <summary>Schedules an event of the chosen type, with the type's default duties. Optionally repeats it weekly.</summary>
    [HttpPost]
    public async Task<IActionResult> Schedule(ScheduleEventInput input)
    {
        var type = await db.EventTypes.Include(t => t.DefaultDuties).FirstOrDefaultAsync(t => t.EventTypeId == input.EventTypeId && t.IsActive);
        if (type is null) return Problem("Choose an event type.", statusCode: 400);
        var last = input.RepeatWeeklyUntil ?? input.Date;
        if (last < input.Date) return Problem("The repeat end date must be on or after the event date.", statusCode: 400);
        if (last.DayNumber - input.Date.DayNumber > 400) return Problem("Repeat for 400 days or fewer.", statusCode: 400);

        var created = new List<ClubEvent>();
        for (var d = input.Date; d <= last; d = d.AddDays(7))
        {
            var ev = new ClubEvent
            {
                Title = input.Title.Trim(), Date = d, StartTime = Clean(input.StartTime), Notes = Clean(input.Notes), EventTypeId = type.EventTypeId,
                // A copy: changing these later never changes the event type, and vice versa.
                Duties = type.DefaultDuties.OrderBy(x => x.Role)
                    .Select(x => new DutySlot { Role = x.Role, RequiredCount = x.RequiredCount, Notes = x.Notes, QualificationId = x.QualificationId }).ToList()
            };
            db.ClubEvents.Add(ev);
            created.Add(ev);
        }
        await db.SaveChangesAsync();
        return Ok(new { created = created.Count, firstId = created[0].ClubEventId });
    }

    /// <summary>Changes the event's own details. Its type and duties are not affected.</summary>
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ClubEventInput input)
    {
        var ev = await db.ClubEvents.FindAsync(id);
        if (ev is null) return NotFound();
        ev.Title = input.Title.Trim(); ev.Date = input.Date; ev.StartTime = Clean(input.StartTime); ev.Notes = Clean(input.Notes);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Deletes the event, its duties and who was on them.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var ev = await db.ClubEvents.FindAsync(id);
        if (ev is null) return NotFound();
        db.ClubEvents.Remove(ev);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Adds a duty to this event only (the event type's defaults are not changed).</summary>
    [HttpPost("{id:int}/duties")]
    public async Task<IActionResult> AddDuty(int id, EventDutyInput input)
    {
        if (!await db.ClubEvents.AnyAsync(e => e.ClubEventId == id)) return NotFound();
        var role = input.Role.Trim();
        if (await db.DutySlots.AnyAsync(d => d.ClubEventId == id && d.Role == role))
            return Problem($"This event already has a {role} duty.", statusCode: 409);
        if (await QualificationRules.CheckChoiceAsync(db, input.QualificationId) is { } bad) return Problem(bad, statusCode: 400);
        db.DutySlots.Add(new DutySlot { ClubEventId = id, Role = role, RequiredCount = input.RequiredCount, Notes = Clean(input.Notes), QualificationId = input.QualificationId });
        await db.SaveChangesAsync();
        return NoContent();
    }
}
