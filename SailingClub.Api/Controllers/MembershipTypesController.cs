using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The Membership types screen: names, annual fees, age limits, family and availability. Types are never deleted, because
/// memberships and invoices point at them; one that is no longer offered is made unavailable instead, which takes it off the
/// join form and out of the renewal run. A changed fee applies to invoices raised from then on.
/// </summary>
[ApiController, Route("api/membership-types"), Authorize(Roles = "Admin,Treasurer")]
public class MembershipTypesController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<MembershipTypeDto>> List()
    {
        var spa = StatePensionAge.Describe(DateOnly.FromDateTime(DateTime.Today));
        return await db.MembershipTypes.AsNoTracking().OrderByDescending(t => t.IsActive).ThenBy(t => t.Name)
            .Select(t => new MembershipTypeDto(t.MembershipTypeId, t.Name, t.AnnualFee, t.MinAge, t.MaxAge, t.FromStatePensionAge,
                t.FromStatePensionAge ? spa : null, t.AllowsStudents, t.IsHousehold, t.IsActive,
                db.Memberships.Count(m => m.MembershipTypeId == t.MembershipTypeId), t.Description))
            .ToListAsync();
    }

    [HttpPost]
    public async Task<ActionResult<MembershipTypeDto>> Create(MembershipTypeInput input)
    {
        var name = input.Name.Trim();
        if (Check(input, name) is { } problem) return problem;
        if (await db.MembershipTypes.AnyAsync(t => t.Name == name))
            return Problem($"A membership type called {name} already exists.", statusCode: 409);

        var t = new MembershipType();
        Apply(t, input, name);
        db.MembershipTypes.Add(t);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(List), ToDto(t, 0));
    }

    /// <summary>
    /// A new fee applies to invoices raised from now on; invoices already issued are not changed. A new name shows on past
    /// seasons' memberships too, as they use the same type. Whether a type covers a family cannot change once it is in use.
    /// </summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<MembershipTypeDto>> Update(int id, MembershipTypeInput input)
    {
        var t = await db.MembershipTypes.FindAsync(id);
        if (t is null) return NotFound();
        var name = input.Name.Trim();
        if (Check(input, name) is { } problem) return problem;
        if (await db.MembershipTypes.AnyAsync(x => x.Name == name && x.MembershipTypeId != id))
            return Problem($"A membership type called {name} already exists.", statusCode: 409);

        var used = await db.Memberships.CountAsync(m => m.MembershipTypeId == id);
        if (used > 0 && input.IsHousehold != t.IsHousehold)
            return Problem($"{t.Name} is already used by {used} membership{(used == 1 ? "" : "s")}, so whether it covers a family cannot be " +
                           "changed. Add a new membership type instead, and make this one unavailable.", statusCode: 409);

        Apply(t, input, name);
        await db.SaveChangesAsync();
        return ToDto(t, used);
    }

    private ObjectResult? Check(MembershipTypeInput input, string name)
    {
        if (name.Length == 0) return Problem("Give the membership type a name.", statusCode: 400);
        if (!input.FromStatePensionAge && input.MinAge is { } min && input.MaxAge is { } max && min > max)
            return Problem("The lowest age must not be more than the highest age.", statusCode: 400);
        return null;
    }

    private static void Apply(MembershipType t, MembershipTypeInput input, string name)
    {
        t.Name = name;
        t.AnnualFee = Math.Round(input.AnnualFee, 2, MidpointRounding.AwayFromZero);
        t.FromStatePensionAge = input.FromStatePensionAge;
        t.MinAge = input.FromStatePensionAge ? null : input.MinAge;   // State Pension age replaces a fixed lowest age
        t.MaxAge = input.MaxAge;
        t.AllowsStudents = input.MaxAge is not null && input.AllowsStudents;   // only means something with a top age
        t.IsHousehold = input.IsHousehold;
        t.IsActive = input.IsActive;
        t.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
    }

    private static MembershipTypeDto ToDto(MembershipType t, int used) =>
        new(t.MembershipTypeId, t.Name, t.AnnualFee, t.MinAge, t.MaxAge, t.FromStatePensionAge,
            t.FromStatePensionAge ? StatePensionAge.Describe(DateOnly.FromDateTime(DateTime.Today)) : null, t.AllowsStudents, t.IsHousehold, t.IsActive, used, t.Description);
}
