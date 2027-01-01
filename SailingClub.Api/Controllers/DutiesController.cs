using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>Changes to one duty on an event (people needed, who is on it). Duties are added to events through /api/events. Members use /api/me/duties.</summary>
[ApiController, Route("api/duties"), Authorize(Roles = "Admin,Secretary")]
public class DutiesController(ClubDbContext db) : ControllerBase
{
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, DutySlotInput input)
    {
        var slot = await db.DutySlots.Include(s => s.Assignments).FirstOrDefaultAsync(s => s.DutySlotId == id);
        if (slot is null) return NotFound();
        if (input.RequiredCount < slot.Assignments.Count)
            return Problem($"{slot.Assignments.Count} people are already on this duty. Remove someone first.", statusCode: 409);
        var role = input.Role.Trim();
        if (await db.DutySlots.AnyAsync(x => x.ClubEventId == slot.ClubEventId && x.Role == role && x.DutySlotId != id))
            return Problem($"This event already has a {role} duty.", statusCode: 409);
        // People already on the duty stay on it even if they lack a newly needed qualification: the calendar flags them.
        if (await QualificationRules.CheckChoiceAsync(db, input.QualificationId, slot.QualificationId) is { } bad) return Problem(bad, statusCode: 400);
        slot.Role = role; slot.RequiredCount = input.RequiredCount; slot.Notes = Clean(input.Notes); slot.QualificationId = input.QualificationId;
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var slot = await db.DutySlots.FindAsync(id);
        if (slot is null) return NotFound();
        db.DutySlots.Remove(slot); // its assignments go with it
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:int}/assignments")]
    public async Task<IActionResult> Assign(int id, AssignRequest request)
    {
        var slot = await db.DutySlots.Include(s => s.Assignments).FirstOrDefaultAsync(s => s.DutySlotId == id);
        if (slot is null) return NotFound();
        var member = await db.Members.FindAsync(request.MemberId);
        if (member is null) return Problem("Member not found.", statusCode: 400);
        if (slot.Assignments.Any(a => a.MemberId == member.MemberId))
            return Problem($"{member.FirstName} {member.LastName} is already on this duty.", statusCode: 409);
        if (slot.Assignments.Count >= slot.RequiredCount)
            return Problem("This duty is full. Increase the number of people needed first.", statusCode: 409);
        if (await QualificationRules.MissingAsync(db, slot.QualificationId, member.MemberId) is { } missing)
            return Problem($"This duty needs {missing}, and {member.FirstName} {member.LastName} does not hold it. "
                + "Add it on their Account page under Qualifications first.", statusCode: 409);
        slot.Assignments.Add(new DutyAssignment { MemberId = member.MemberId, Status = DutyStatus.Assigned });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Problem("This duty just changed. Reload and try again.", statusCode: 409); }
        return NoContent();
    }

    [HttpDelete("{id:int}/assignments/{memberId:int}")]
    public async Task<IActionResult> Unassign(int id, int memberId)
    {
        var a = await db.DutyAssignments.FindAsync(id, memberId);
        if (a is null) return NotFound();
        db.DutyAssignments.Remove(a);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPut("{id:int}/assignments/{memberId:int}/status")]
    public async Task<IActionResult> SetStatus(int id, int memberId, DutyStatusRequest request)
    {
        var a = await db.DutyAssignments.FindAsync(id, memberId);
        if (a is null) return NotFound();
        a.Status = request.Status;
        // No longer up for a swap: forget who had accepted.
        if (a.Status != DutyStatus.Offered)
            db.DutySwapOffers.RemoveRange(await db.DutySwapOffers.Where(x => x.DutySlotId == id && x.MemberId == memberId).ToListAsync());
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
