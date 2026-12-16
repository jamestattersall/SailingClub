using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// Club groups, such as the Sailing Committee, and who is in them. Admin and Secretary keep them; members see theirs on
/// Account (/api/me/groups).
/// </summary>
[ApiController, Route("api/groups"), Authorize(Roles = "Admin,Secretary")]
public class GroupsController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<ClubGroupDto>> List() =>
        await db.ClubGroups.AsNoTracking().OrderBy(g => g.Name)
            .Select(g => new ClubGroupDto(g.ClubGroupId, g.Name, g.Description, g.Members.Count))
            .ToListAsync();

    /// <summary>A group with its members: those with a position first (in position order), then everyone else by name.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ClubGroupDetail>> Get(int id)
    {
        var g = await db.ClubGroups.AsNoTracking().FirstOrDefaultAsync(x => x.ClubGroupId == id);
        if (g is null) return NotFound();
        var members = await db.GroupMembers.AsNoTracking().Where(x => x.ClubGroupId == id)
            .OrderBy(x => x.Position == null).ThenBy(x => x.Position).ThenBy(x => x.Member.LastName).ThenBy(x => x.Member.FirstName)
            .Select(x => new GroupMemberDto(x.MemberId, x.Member.FirstName, x.Member.LastName, x.Member.Email, x.Member.Status, x.Position))
            .ToListAsync();
        return new ClubGroupDetail(g.ClubGroupId, g.Name, g.Description, members);
    }

    [HttpPost]
    public async Task<ActionResult<ClubGroupDto>> Create(ClubGroupInput input)
    {
        var name = input.Name.Trim();
        if (await db.ClubGroups.AnyAsync(g => g.Name == name)) return Problem($"There is already a group called {name}.", statusCode: 409);
        var g = new ClubGroup { Name = name, Description = Clean(input.Description) };
        db.ClubGroups.Add(g);
        await db.SaveChangesAsync();
        return new ClubGroupDto(g.ClubGroupId, g.Name, g.Description, 0);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, ClubGroupInput input)
    {
        var g = await db.ClubGroups.FindAsync(id);
        if (g is null) return NotFound();
        var name = input.Name.Trim();
        if (await db.ClubGroups.AnyAsync(x => x.Name == name && x.ClubGroupId != id)) return Problem($"There is already a group called {name}.", statusCode: 409);
        g.Name = name; g.Description = Clean(input.Description);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Deleting a group takes everyone out of it. The members themselves are not changed.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var g = await db.ClubGroups.FindAsync(id);
        if (g is null) return NotFound();
        db.ClubGroups.Remove(g);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("{id:int}/members")]
    public async Task<IActionResult> AddMember(int id, GroupMemberInput input)
    {
        if (!await db.ClubGroups.AnyAsync(g => g.ClubGroupId == id)) return NotFound();
        var m = await db.Members.AsNoTracking().FirstOrDefaultAsync(x => x.MemberId == input.MemberId);
        if (m is null) return Problem("That member could not be found.", statusCode: 404);
        if (await db.GroupMembers.AnyAsync(x => x.ClubGroupId == id && x.MemberId == input.MemberId))
            return Problem($"{m.FirstName} {m.LastName} is already in this group.", statusCode: 409);
        db.GroupMembers.Add(new GroupMember { ClubGroupId = id, MemberId = input.MemberId, Position = Clean(input.Position) });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { return Problem($"{m.FirstName} {m.LastName} is already in this group.", statusCode: 409); }
        return NoContent();
    }

    [HttpPut("{id:int}/members/{memberId:int}")]
    public async Task<IActionResult> SetPosition(int id, int memberId, GroupPositionInput input)
    {
        var x = await db.GroupMembers.FindAsync(id, memberId);
        if (x is null) return NotFound();
        x.Position = Clean(input.Position);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:int}/members/{memberId:int}")]
    public async Task<IActionResult> RemoveMember(int id, int memberId)
    {
        var x = await db.GroupMembers.FindAsync(id, memberId);
        if (x is null) return NotFound();
        db.GroupMembers.Remove(x);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
