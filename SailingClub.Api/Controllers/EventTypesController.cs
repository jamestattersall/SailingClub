using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>Event types and the duties each one needs by default. Changing the defaults affects events scheduled from then on, not existing events.</summary>
[ApiController, Route("api/event-types"), Authorize(Roles = "Admin,Secretary")]
public class EventTypesController(ClubDbContext db) : ControllerBase
{
    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static EventTypeDto ToDto(EventType t, int events) => new(t.EventTypeId, t.Name, t.Description, t.IsActive, events,
        t.DefaultDuties.OrderBy(d => d.Role).Select(d => new DefaultDutyDto(d.Role, d.RequiredCount, d.Notes, d.QualificationId, d.Qualification?.Name)).ToList());

    [HttpGet]
    public async Task<List<EventTypeDto>> List()
    {
        var types = await db.EventTypes.AsNoTracking().Include(t => t.DefaultDuties).ThenInclude(d => d.Qualification).OrderBy(t => t.Name).ToListAsync();
        var counts = await db.ClubEvents.GroupBy(e => e.EventTypeId).Select(g => new { Id = g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.N);
        return types.Select(t => ToDto(t, counts.GetValueOrDefault(t.EventTypeId))).ToList();
    }

    private static string? CheckDuties(EventTypeInput input) =>
        input.Duties.Select(d => d.Role.Trim().ToLowerInvariant()).GroupBy(r => r).Any(g => g.Count() > 1)
            ? "Each duty can be listed once." : null;

    /// <summary>Each qualification a duty needs must exist and be active, unless the type's duties already needed it.</summary>
    private async Task<string?> CheckQualificationsAsync(EventTypeInput input, EventType? existing)
    {
        var kept = existing?.DefaultDuties.Select(d => d.QualificationId).ToHashSet() ?? [];
        foreach (var id in input.Duties.Select(d => d.QualificationId).Distinct())
            if (await QualificationRules.CheckChoiceAsync(db, id, kept.Contains(id) ? id : null) is { } bad) return bad;
        return null;
    }

    [HttpPost]
    public async Task<IActionResult> Create(EventTypeInput input)
    {
        var name = input.Name.Trim();
        if (await db.EventTypes.AnyAsync(t => t.Name == name)) return Problem($"An event type called {name} already exists.", statusCode: 409);
        if ((CheckDuties(input) ?? await CheckQualificationsAsync(input, null)) is { } bad) return Problem(bad, statusCode: 400);
        var t = new EventType { Name = name, Description = Clean(input.Description), IsActive = input.IsActive };
        foreach (var d in input.Duties)
            t.DefaultDuties.Add(new EventTypeDuty { Role = d.Role.Trim(), RequiredCount = d.RequiredCount, Notes = Clean(d.Notes), QualificationId = d.QualificationId });
        db.EventTypes.Add(t);
        await db.SaveChangesAsync();
        await db.Qualifications.LoadAsync(); // fills in each duty's qualification name for the reply
        return Ok(ToDto(t, 0));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, EventTypeInput input)
    {
        var t = await db.EventTypes.Include(x => x.DefaultDuties).FirstOrDefaultAsync(x => x.EventTypeId == id);
        if (t is null) return NotFound();
        var name = input.Name.Trim();
        if (await db.EventTypes.AnyAsync(x => x.Name == name && x.EventTypeId != id)) return Problem($"An event type called {name} already exists.", statusCode: 409);
        if ((CheckDuties(input) ?? await CheckQualificationsAsync(input, t)) is { } bad) return Problem(bad, statusCode: 400);
        t.Name = name; t.Description = Clean(input.Description); t.IsActive = input.IsActive;
        // Update in place by role (rather than delete and re-insert) so the unique (type, role) index is never hit mid-save.
        var wanted = input.Duties.ToDictionary(d => d.Role.Trim(), StringComparer.OrdinalIgnoreCase);
        foreach (var existing in t.DefaultDuties.ToList())
        {
            if (wanted.Remove(existing.Role, out var d)) { existing.Role = d.Role.Trim(); existing.RequiredCount = d.RequiredCount; existing.Notes = Clean(d.Notes); existing.QualificationId = d.QualificationId; }
            else db.EventTypeDuties.Remove(existing);
        }
        foreach (var d in wanted.Values)
            t.DefaultDuties.Add(new EventTypeDuty { Role = d.Role.Trim(), RequiredCount = d.RequiredCount, Notes = Clean(d.Notes), QualificationId = d.QualificationId });
        await db.SaveChangesAsync();
        await db.Qualifications.LoadAsync(); // fills in each duty's qualification name for the reply
        return Ok(ToDto(t, await db.ClubEvents.CountAsync(e => e.EventTypeId == id)));
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var t = await db.EventTypes.FindAsync(id);
        if (t is null) return NotFound();
        if (await db.ClubEvents.AnyAsync(e => e.EventTypeId == id))
            return Problem("Events have been scheduled with this type, so it cannot be deleted. Mark it inactive instead.", statusCode: 409);
        db.EventTypes.Remove(t);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
