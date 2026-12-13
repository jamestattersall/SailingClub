using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The list of qualifications members can hold and duties can need. The Admin keeps it; the Secretary reads it to choose
/// what a duty needs. Members tick theirs on Account (/api/me/qualifications).
/// </summary>
[ApiController, Route("api/qualifications"), Authorize(Roles = "Admin,Secretary")]
public class QualificationsController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<QualificationDto>> List() =>
        await db.Qualifications.AsNoTracking().OrderBy(q => q.Name)
            .Select(q => new QualificationDto(q.QualificationId, q.Name, q.IsActive,
                db.MemberQualifications.Count(m => m.QualificationId == q.QualificationId),
                db.EventTypeDuties.Count(d => d.QualificationId == q.QualificationId) + db.DutySlots.Count(d => d.QualificationId == q.QualificationId)))
            .ToListAsync();

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create(QualificationInput input)
    {
        var name = input.Name.Trim();
        if (await db.Qualifications.AnyAsync(q => q.Name == name)) return Problem($"There is already a qualification called {name}.", statusCode: 409);
        db.Qualifications.Add(new Qualification { Name = name, IsActive = input.IsActive });
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Renaming changes the name everywhere it is shown, for members who hold it and duties that need it.</summary>
    [HttpPut("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(int id, QualificationInput input)
    {
        var q = await db.Qualifications.FindAsync(id);
        if (q is null) return NotFound();
        var name = input.Name.Trim();
        if (await db.Qualifications.AnyAsync(x => x.Name == name && x.QualificationId != id))
            return Problem($"There is already a qualification called {name}.", statusCode: 409);
        q.Name = name; q.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Only a qualification nobody holds and no duty needs can be deleted. Otherwise retire it.</summary>
    [HttpDelete("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        var q = await db.Qualifications.FindAsync(id);
        if (q is null) return NotFound();
        if (await db.MemberQualifications.AnyAsync(m => m.QualificationId == id)
            || await db.EventTypeDuties.AnyAsync(d => d.QualificationId == id) || await db.DutySlots.AnyAsync(d => d.QualificationId == id))
            return Problem($"Members hold {q.Name} or duties need it, so it cannot be deleted. Untick \"Available to choose\" to retire it instead.", statusCode: 409);
        db.Qualifications.Remove(q);
        await db.SaveChangesAsync();
        return NoContent();
    }
}
