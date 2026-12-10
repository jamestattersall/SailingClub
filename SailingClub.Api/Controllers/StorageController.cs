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
    /// <summary>
    /// Every space, with who has it for the chosen season (if anyone). A rack has a row for each boat on it, then one row
    /// with no boat (a rack always has room).
    /// </summary>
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
        var bySpace = allocations.ToLookup(a => a.StorageSpaceId);
        return spaces.SelectMany(s =>
        {
            var held = bySpace[s.StorageSpaceId].OrderBy(a => a.Owner).Select(a => new StorageSpaceItem(s.StorageSpaceId, s.Code,
                s.Area, s.IsActive, s.IsRack, a.StorageAllocationId, a.BoatId, a.BoatName, a.Owner)).ToList();
            if (held.Count == 0 || s.IsRack)
                held.Add(new StorageSpaceItem(s.StorageSpaceId, s.Code, s.Area, s.IsActive, s.IsRack, null, null, null, null));
            return held;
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
        return CreatedAtAction(nameof(Spaces), new StorageSpaceItem(s.StorageSpaceId, s.Code, s.Area, s.IsActive, s.IsRack, null, null, null, null));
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
        return new StorageSpaceItem(s.StorageSpaceId, s.Code, s.Area, s.IsActive, s.IsRack, null, null, null, null);
    }

    [HttpPost("allocations")]
    public async Task<IActionResult> Allocate(AllocationRequest request)
    {
        var space = await db.StorageSpaces.FindAsync(request.StorageSpaceId);
        if (space is null || !space.IsActive) return Problem("Choose an active storage space.", statusCode: 400);
        var boat = await db.Boats.FindAsync(request.BoatId);
        if (boat is null) return Problem("Boat not found.", statusCode: 400);
        // A request for a space is decided on the Boat park requests screen, which also charges the fee and tells the owner.
        if (boat.Status == BoatStatus.Requested)
            return Problem($"{boat.Name} is waiting for a space. Allocate it on the Boat park requests screen, so the owner is charged and told.", statusCode: 409);
        if (boat.Status != BoatStatus.Stored)
            return Problem($"{boat.Name} is no longer kept at the club ({boat.Status.ToString().ToLowerInvariant()}).", statusCode: 409);
        var season = await db.Seasons.FindAsync(request.SeasonId);
        if (season is null) return Problem("Season not found.", statusCode: 400);

        if (!space.IsRack && await db.StorageAllocations.AnyAsync(a => a.StorageSpaceId == space.StorageSpaceId && a.SeasonId == season.SeasonId))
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

    /// <summary>
    /// From the Boats page: gives a boat a space for a season, moves it to another, or (StorageSpaceId null) releases it.
    /// The same rules as Allocate: only a boat kept at the club (Stored) can be given a space; a boat waiting for one is
    /// decided on Boat park requests. Like any allocation, it never changes an invoice.
    /// </summary>
    [HttpPut("boats/{boatId:int}/space")]
    public async Task<ActionResult<BoatSpaceResult>> SetBoatSpace(int boatId, BoatSpaceRequest request)
    {
        var boat = await db.Boats.FindAsync(boatId);
        if (boat is null) return NotFound();
        var season = await db.Seasons.FindAsync(request.SeasonId);
        if (season is null) return Problem("Season not found.", statusCode: 400);
        var current = await db.StorageAllocations.Include(a => a.Space)
            .FirstOrDefaultAsync(a => a.BoatId == boatId && a.SeasonId == season.SeasonId);

        if (request.StorageSpaceId is not int spaceId)
        {
            if (current is not null) { db.StorageAllocations.Remove(current); await db.SaveChangesAsync(); }
            return new BoatSpaceResult(null);
        }

        if (boat.Status == BoatStatus.Requested)
            return Problem($"{boat.Name} is waiting for a space. Allocate it on the Boat park requests screen, so the owner is charged and told.", statusCode: 409);
        if (boat.Status != BoatStatus.Stored)
            return Problem($"{boat.Name} is not kept at the club ({boat.Status.ToString().ToLowerInvariant()}), so it cannot have a space.", statusCode: 409);
        var space = await db.StorageSpaces.FindAsync(spaceId);
        if (space is null || !space.IsActive) return Problem("Choose an active storage space.", statusCode: 400);
        if (current?.StorageSpaceId == spaceId) return new BoatSpaceResult(space.Code);
        var holder = space.IsRack ? null : await db.StorageAllocations.Where(a => a.StorageSpaceId == spaceId && a.SeasonId == season.SeasonId)
            .Select(a => a.Boat.Name).FirstOrDefaultAsync();
        if (holder is not null) return Problem($"{space.Code} is already taken for {season.Name} by {holder}.", statusCode: 409);

        if (current is not null) current.StorageSpaceId = spaceId;   // a move keeps the one allocation for the season
        else db.StorageAllocations.Add(new StorageAllocation { StorageSpaceId = spaceId, BoatId = boatId, SeasonId = season.SeasonId });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException)
        { return Problem("That space was just allocated by someone else. Reload and try again.", statusCode: 409); }
        return new BoatSpaceResult(space.Code);
    }

    /// <summary>
    /// How the storage spaces differ from the boat park plan: spaces on the plan that are not set up yet, spaces that are not
    /// on the plan (with how many boats they hold or held), and spaces whose area is different.
    /// </summary>
    [HttpGet("map-check")]
    public async Task<MapCheck> MapCheck([FromServices] IWebHostEnvironment env)
    {
        var (plan, spaces, counts) = await CompareAsync(env);
        var codes = spaces.Select(s => s.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var onPlan = plan.ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);
        return new MapCheck(
            plan.Where(p => !codes.Contains(p.Code)).Select(p => p.Code).ToList(),
            spaces.Where(s => !onPlan.ContainsKey(s.Code))
                .Select(s => new MapCheckExtra(s.StorageSpaceId, s.Code, s.Area, counts.GetValueOrDefault(s.StorageSpaceId))).ToList(),
            spaces.Count(s => onPlan.TryGetValue(s.Code, out var p) && (s.Area != p.Area || !s.IsActive || s.IsRack != p.Rack)));
    }

    /// <summary>
    /// Makes the storage spaces match the boat park plan: adds the plan's spaces that are missing, sets each space's area from
    /// the plan (and makes it active), and deletes the spaces that are not on the plan, with their allocations. Boats that
    /// lose a space keep their storage charge; give them a new space on the map's codes.
    /// </summary>
    [HttpPost("match-map"), Authorize(Roles = "Admin,Secretary")]
    public async Task<MapMatchResult> MatchMap([FromServices] IWebHostEnvironment env)
    {
        var (plan, spaces, counts) = await CompareAsync(env, tracked: true);
        var onPlan = plan.ToDictionary(p => p.Code, StringComparer.OrdinalIgnoreCase);
        int added = 0, updated = 0, deleted = 0, released = 0;

        foreach (var s in spaces)
        {
            if (onPlan.TryGetValue(s.Code, out var p))
            {
                if (s.Area == p.Area && s.IsActive && s.IsRack == p.Rack) continue;
                s.Area = p.Area; s.IsActive = true; s.IsRack = p.Rack; updated++;
            }
            else
            {
                released += counts.GetValueOrDefault(s.StorageSpaceId);
                db.StorageSpaces.Remove(s); deleted++;   // its allocations go with it (cascade delete in the database)
            }
        }
        var codes = spaces.Select(s => s.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var p in plan.Where(p => !codes.Contains(p.Code)))
        {
            db.StorageSpaces.Add(new StorageSpace { Code = p.Code, Area = p.Area, IsActive = true, IsRack = p.Rack });
            added++;
        }
        await db.SaveChangesAsync();
        return new MapMatchResult(added, updated, deleted, released);
    }

    private async Task<(List<BoatParkMap.Space> Plan, List<StorageSpace> Spaces, Dictionary<int, int> Allocations)> CompareAsync(
        IWebHostEnvironment env, bool tracked = false)
    {
        var plan = await BoatParkMap.SpacesAsync(env);
        var q = tracked ? db.StorageSpaces : db.StorageSpaces.AsNoTracking();
        var spaces = await q.OrderBy(s => s.Code).ToListAsync();
        var counts = await db.StorageAllocations.GroupBy(a => a.StorageSpaceId)
            .Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        return (plan, spaces, counts);
    }

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
