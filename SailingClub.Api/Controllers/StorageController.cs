using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// Where boats are kept. Storage fees are charged per boat from its boat type (see BoatCharges), not per space,
/// so allocating or releasing a space never changes an invoice.
/// </summary>
[ApiController, Route("api/storage"), Authorize(Roles = "Admin,Secretary,Treasurer")]
public class StorageController(ClubDbContext db) : ControllerBase
{
    /// <summary>Every space, with who has it for the chosen season (if anyone).</summary>
    [HttpGet("spaces")]
    public async Task<List<StorageSpaceItem>> Spaces(int? seasonId)
    {
        var spaces = await db.StorageSpaces.AsNoTracking().OrderBy(s => s.Area).ThenBy(s => s.Code).ToListAsync();
        var allocations = await db.StorageAllocations.AsNoTracking().Where(a => a.SeasonId == seasonId)
            .Select(a => new
            {
                a.StorageAllocationId, a.StorageSpaceId, a.BoatId, BoatName = a.Boat.Name,
                Owner = a.Boat.Owner.LastName + ", " + a.Boat.Owner.FirstName
            }).ToListAsync();
        return spaces.Select(s =>
        {
            var a = allocations.FirstOrDefault(x => x.StorageSpaceId == s.StorageSpaceId);
            return new StorageSpaceItem(s.StorageSpaceId, s.Code, s.Area, s.IsActive,
                a?.StorageAllocationId, a?.BoatId, a?.BoatName, a?.Owner);
        }).ToList();
    }

    [HttpPost("spaces")]
    public async Task<ActionResult<StorageSpaceItem>> CreateSpace(StorageSpaceInput input)
    {
        var code = input.Code.Trim();
        if (await db.StorageSpaces.AnyAsync(s => s.Code == code)) return Problem($"A space called {code} already exists.", statusCode: 409);
        var s = new StorageSpace { Code = code, Area = Clean(input.Area), IsActive = input.IsActive };
        db.StorageSpaces.Add(s);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Spaces), new StorageSpaceItem(s.StorageSpaceId, s.Code, s.Area, s.IsActive, null, null, null, null));
    }

    [HttpPut("spaces/{id:int}")]
    public async Task<ActionResult<StorageSpaceItem>> UpdateSpace(int id, StorageSpaceInput input)
    {
        var s = await db.StorageSpaces.FindAsync(id);
        if (s is null) return NotFound();
        var code = input.Code.Trim();
        if (await db.StorageSpaces.AnyAsync(x => x.Code == code && x.StorageSpaceId != id)) return Problem($"A space called {code} already exists.", statusCode: 409);
        s.Code = code; s.Area = Clean(input.Area); s.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return new StorageSpaceItem(s.StorageSpaceId, s.Code, s.Area, s.IsActive, null, null, null, null);
    }

    [HttpPost("allocations")]
    public async Task<IActionResult> Allocate(AllocationRequest request)
    {
        var space = await db.StorageSpaces.FindAsync(request.StorageSpaceId);
        if (space is null || !space.IsActive) return Problem("Choose an active storage space.", statusCode: 400);
        var boat = await db.Boats.FindAsync(request.BoatId);
        if (boat is null) return Problem("Boat not found.", statusCode: 400);
        var season = await db.Seasons.FindAsync(request.SeasonId);
        if (season is null) return Problem("Season not found.", statusCode: 400);

        if (await db.StorageAllocations.AnyAsync(a => a.StorageSpaceId == space.StorageSpaceId && a.SeasonId == season.SeasonId))
            return Problem($"{space.Code} is already taken for {season.Name}.", statusCode: 409);
        if (await db.StorageAllocations.AnyAsync(a => a.BoatId == boat.BoatId && a.SeasonId == season.SeasonId))
            return Problem($"{boat.Name} already has a storage space for {season.Name}.", statusCode: 409);

        db.StorageAllocations.Add(new StorageAllocation { StorageSpaceId = space.StorageSpaceId, BoatId = boat.BoatId, SeasonId = season.SeasonId });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException)
        { return Problem("That space or boat was just allocated by someone else. Reload and try again.", statusCode: 409); }
        return NoContent();
    }

    [HttpDelete("allocations/{id:int}")]
    public async Task<IActionResult> Release(int id)
    {
        var allocation = await db.StorageAllocations.FindAsync(id);
        if (allocation is null) return NotFound();
        db.StorageAllocations.Remove(allocation);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
