using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

[ApiController, Route("api/boat-types"), Authorize(Roles = "Admin,Secretary,Treasurer")]
public class BoatTypesController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<BoatTypeDto>> List() =>
        await db.BoatTypes.AsNoTracking().OrderBy(t => t.Name)
            .Select(t => new BoatTypeDto(t.BoatTypeId, t.Name, t.AnnualStorageFee, t.IsActive)).ToListAsync();

    [HttpPost, Authorize(Roles = "Admin,Treasurer")]
    public async Task<ActionResult<BoatTypeDto>> Create(BoatTypeInput input)
    {
        var name = input.Name.Trim();
        if (await db.BoatTypes.AnyAsync(t => t.Name == name)) return Problem($"A boat type called {name} already exists.", statusCode: 409);
        var t = new BoatType { Name = name, AnnualStorageFee = input.AnnualStorageFee, IsActive = input.IsActive };
        db.BoatTypes.Add(t);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(List), new BoatTypeDto(t.BoatTypeId, t.Name, t.AnnualStorageFee, t.IsActive));
    }

    /// <summary>A new fee applies to invoices raised from now on; invoices already issued are not changed.</summary>
    [HttpPut("{id:int}"), Authorize(Roles = "Admin,Treasurer")]
    public async Task<ActionResult<BoatTypeDto>> Update(int id, BoatTypeInput input)
    {
        var t = await db.BoatTypes.FindAsync(id);
        if (t is null) return NotFound();
        var name = input.Name.Trim();
        if (await db.BoatTypes.AnyAsync(x => x.Name == name && x.BoatTypeId != id)) return Problem($"A boat type called {name} already exists.", statusCode: 409);
        t.Name = name; t.AnnualStorageFee = input.AnnualStorageFee; t.IsActive = input.IsActive;
        await db.SaveChangesAsync();
        return new BoatTypeDto(t.BoatTypeId, t.Name, t.AnnualStorageFee, t.IsActive);
    }
}
