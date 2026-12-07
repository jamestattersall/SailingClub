using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

// Reading is open to all staff (the treasurer picks boats when allocating storage); changes are Admin and Secretary only.
[ApiController, Route("api/boats"), Authorize(Roles = "Admin,Secretary,Treasurer")]
public class BoatsController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<PagedResult<BoatDto>> List(string? search, int? memberId, int? seasonId, int page = 1, int pageSize = 25)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        // Boats their owners have removed are kept for the storage history but not listed.
        var q = db.Boats.AsNoTracking().Where(b => b.Status != BoatStatus.Removed);
        if (memberId is not null) q = q.Where(b => b.OwnerMemberId == memberId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(b => b.Name.Contains(s) || (b.SailNumber != null && b.SailNumber.Contains(s))
                || b.Owner.LastName.Contains(s) || b.Owner.FirstName.Contains(s));
        }
        var total = await q.CountAsync();
        var items = await q.OrderBy(b => b.Name).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(b => new BoatDto(b.BoatId, b.OwnerMemberId, b.Owner.LastName + ", " + b.Owner.FirstName,
                b.Name, b.SailNumber, b.BoatClass, b.BoatTypeId, b.BoatType != null ? b.BoatType.Name : null,
                b.BoatType != null ? b.BoatType.AnnualStorageFee : (decimal?)null,
                b.InsurerName, b.InsurancePolicyNumber, b.InsuranceExpiresOn, b.Status,
                seasonId == null ? null
                    : db.StorageAllocations.Where(a => a.BoatId == b.BoatId && a.SeasonId == seasonId).Select(a => a.Space.Code).FirstOrDefault()))
            .ToListAsync();
        return new(items, total, page, pageSize);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<BoatDto>> Get(int id)
    {
        var b = await LoadAsync(id);
        return b is null ? NotFound() : b;
    }

    /// <summary>Adds the boat. If a season is running, its storage fee goes on the owner's (or family lead's) invoice for it.</summary>
    [HttpPost, Authorize(Roles = "Admin,Secretary")]
    public async Task<ActionResult<BoatDto>> Create(BoatInput input)
    {
        var owner = await db.Members.FindAsync(input.OwnerMemberId);
        if (owner is null) return Problem("Choose the boat's owner.", statusCode: 400);
        var type = await db.BoatTypes.FindAsync(input.BoatTypeId);
        if (type is null || !type.IsActive) return Problem("Choose an available boat type.", statusCode: 400);

        var boat = new Boat();
        Apply(boat, input);
        db.Boats.Add(boat);
        var season = await BoatCharges.SeasonOnAsync(db, DateOnly.FromDateTime(DateTime.Today));
        if (season is not null) await BoatCharges.ChargeAsync(db, boat, owner, season);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = boat.BoatId }, await LoadAsync(boat.BoatId));
    }

    [HttpPut("{id:int}"), Authorize(Roles = "Admin,Secretary")]
    public async Task<ActionResult<BoatDto>> Update(int id, BoatInput input)
    {
        var boat = await db.Boats.FindAsync(id);
        if (boat is null) return NotFound();
        var owner = await db.Members.FindAsync(input.OwnerMemberId);
        if (owner is null) return Problem("Choose the boat's owner.", statusCode: 400);
        var type = await db.BoatTypes.FindAsync(input.BoatTypeId);
        if (type is null || (!type.IsActive && boat.BoatTypeId != type.BoatTypeId)) return Problem("Choose an available boat type.", statusCode: 400);

        Apply(boat, input);
        // A boat that had no type (added before types existed) is billed as soon as it gets one.
        var season = await BoatCharges.SeasonOnAsync(db, DateOnly.FromDateTime(DateTime.Today));
        if (season is not null) await BoatCharges.ChargeAsync(db, boat, owner, season);
        await db.SaveChangesAsync();
        return await LoadAsync(id) ?? (ActionResult<BoatDto>)NotFound();
    }

    [HttpDelete("{id:int}"), Authorize(Roles = "Admin,Secretary")]
    public async Task<IActionResult> Delete(int id)
    {
        var boat = await db.Boats.FindAsync(id);
        if (boat is null) return NotFound();
        if (boat.Status == BoatStatus.Requested)
            return Problem("This boat is waiting for a space. Decline the request on the Boat park requests screen instead.", statusCode: 409);
        if (await db.StorageAllocations.AnyAsync(a => a.BoatId == id))
            return Problem("This boat has storage allocations. Release them on the Storage screen first.", statusCode: 409);
        if (await db.BoatStorageCharges.AnyAsync(c => c.BoatId == id))
            return Problem("This boat has been charged storage on an invoice. Void that invoice first if it was a mistake.", statusCode: 409);
        db.Boats.Remove(boat);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static void Apply(Boat b, BoatInput i)
    {
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        b.OwnerMemberId = i.OwnerMemberId; b.Name = i.Name.Trim();
        b.SailNumber = Clean(i.SailNumber); b.BoatClass = Clean(i.BoatClass); b.BoatTypeId = i.BoatTypeId;
        b.InsurerName = Clean(i.InsurerName); b.InsurancePolicyNumber = Clean(i.InsurancePolicyNumber);
        b.InsuranceExpiresOn = i.InsuranceExpiresOn;
    }

    private Task<BoatDto?> LoadAsync(int id) =>
        db.Boats.AsNoTracking().Where(b => b.BoatId == id)
            .Select(b => new BoatDto(b.BoatId, b.OwnerMemberId, b.Owner.LastName + ", " + b.Owner.FirstName,
                b.Name, b.SailNumber, b.BoatClass, b.BoatTypeId, b.BoatType != null ? b.BoatType.Name : null,
                b.BoatType != null ? b.BoatType.AnnualStorageFee : (decimal?)null,
                b.InsurerName, b.InsurancePolicyNumber, b.InsuranceExpiresOn, b.Status, null))
            .FirstOrDefaultAsync();
}
