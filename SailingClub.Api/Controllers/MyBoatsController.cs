using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// My boats: a member's own boats. They ask the boat park manager for a space for a new boat (nothing is charged until a
/// space is allocated), keep each boat's details and insurance up to date, and remove a boat they take away (its space is
/// released, with no refund, and it is not charged at the next renewal). Under /api/me so an Admin or Secretary acting for
/// the member can use it too (ActingMember).
/// </summary>
[ApiController, Route("api/me/boats"), Authorize]
public class MyBoatsController(ClubDbContext db, UserManager<IdentityUser> users, BoatPark boatPark, Mailer mailer) : ControllerBase
{
    private Task<Member?> CurrentAsync() => ActingMember.ResolveAsync(db, users, User, Request);

    private ObjectResult NotLinked() =>
        Problem("Your login is not linked to a member record. Fill in the membership application first.", statusCode: 403);

    [HttpGet]
    public async Task<ActionResult<MyBoats>> List()
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        return await BuildAsync(m);
    }

    /// <summary>Asks the boat park manager for a space for a new boat. It is charged only once a space is allocated.</summary>
    [HttpPost]
    public async Task<ActionResult<MyBoats>> AskForSpace(MyBoatInput input)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        if (await Joining.CheckBoatTypesAsync(db, [input]) is { } error) return Problem(error, statusCode: 400);

        var boat = Joining.RequestedBoat(m, input, Joining.Today);
        db.Boats.Add(boat);
        await db.SaveChangesAsync();
        var application = await boatPark.ApplicationAsync(m.MemberId);
        await boatPark.NotifyRequestAsync(m, [boat], application?.MembershipType.Name, mailer.BaseUrl(Request));
        return await BuildAsync(m);
    }

    /// <summary>
    /// Edits a boat's name, sail number, class and insurance. The type (which sets the storage fee) can only be set once, for a
    /// boat that has none; changing it later goes through the club.
    /// </summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<MyBoats>> Update(int id, MyBoatInput input)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var boat = await db.Boats.FirstOrDefaultAsync(b => b.BoatId == id && b.OwnerMemberId == m.MemberId && b.Status != BoatStatus.Removed);
        if (boat is null) return NotFound();
        if (boat.BoatTypeId is not null && boat.BoatTypeId != input.BoatTypeId)
            return Problem("The boat type sets the storage fee, so changing it goes through the club. Please contact the boat park manager.", statusCode: 409);
        var type = await db.BoatTypes.FindAsync(input.BoatTypeId);
        if (type is null || (boat.BoatTypeId is null && !type.IsActive)) return Problem("Choose an available boat type.", statusCode: 400);

        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        boat.Name = input.Name.Trim(); boat.SailNumber = Clean(input.SailNumber); boat.BoatClass = Clean(input.BoatClass);
        boat.BoatTypeId = input.BoatTypeId; boat.InsurerName = Clean(input.InsurerName);
        boat.InsurancePolicyNumber = Clean(input.InsurancePolicyNumber); boat.InsuranceExpiresOn = input.InsuranceExpiresOn;
        // A boat kept at the club with no type (added before types existed) is billed once it has one.
        var season = await BoatCharges.SeasonOnAsync(db, Joining.Today);
        if (season is not null) await BoatCharges.ChargeAsync(db, boat, m, season);
        await db.SaveChangesAsync();
        return await BuildAsync(m);
    }

    /// <summary>Removes a boat: releases its space (no refund), or withdraws a request still waiting.</summary>
    [HttpPost("{id:int}/remove")]
    public async Task<ActionResult<MyBoats>> Remove(int id)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        if (await boatPark.RemoveAsync(m, id) is { } error) return Problem(error, statusCode: 409);
        return await BuildAsync(m);
    }

    private async Task<MyBoats> BuildAsync(Member m)
    {
        var boats = await db.Boats.AsNoTracking().Include(b => b.BoatType)
            .Where(b => b.OwnerMemberId == m.MemberId && b.Status != BoatStatus.Removed)
            .OrderBy(b => b.Status).ThenBy(b => b.Name).ToListAsync();
        var ids = boats.Select(b => b.BoatId).ToList();
        var spaces = await db.StorageAllocations.AsNoTracking().Where(a => ids.Contains(a.BoatId))
            .Select(a => new { a.BoatId, a.Season.StartsOn, Text = a.Space.Code + " (" + a.Season.Name + ")" }).ToListAsync();
        var items = boats.Select(b => new MyBoat(b.BoatId, b.Name, b.SailNumber, b.BoatClass, b.BoatTypeId, b.BoatType?.Name,
            b.BoatType?.AnnualStorageFee, b.InsurerName, b.InsurancePolicyNumber, b.InsuranceExpiresOn,
            spaces.Where(s => s.BoatId == b.BoatId).OrderByDescending(s => s.StartsOn).Select(s => s.Text).FirstOrDefault(),
            b.Status, b.RequestedOn, b.DeclineReason)).ToList();
        var types = await db.BoatTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name)
            .Select(t => new BoatTypeDto(t.BoatTypeId, t.Name, t.AnnualStorageFee, t.IsActive)).ToListAsync();
        return new MyBoats(items, types, await boatPark.ApplicationAsync(m.MemberId) is not null);
    }
}
