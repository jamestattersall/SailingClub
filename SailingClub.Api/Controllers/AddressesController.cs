using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

[ApiController, Route("api/addresses"), Authorize(Roles = "Admin,Secretary")]
public class AddressesController(ClubDbContext db) : ControllerBase
{
    /// <summary>Find an address to share: search by street, town, postcode or the name of someone who lives there.</summary>
    [HttpGet]
    public async Task<List<AddressListItem>> Search(string? search, int take = 8)
    {
        take = Math.Clamp(take, 1, 25);
        var q = db.Addresses.AsNoTracking().Where(a => a.Members.Any());
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(a => a.Line1.Contains(s)
                || (a.City != null && a.City.Contains(s))
                || (a.Postcode != null && a.Postcode.Contains(s))
                || a.Members.Any(m => m.LastName.Contains(s) || m.FirstName.Contains(s)));
        }
        var addresses = await q.OrderBy(a => a.Postcode).ThenBy(a => a.Line1).Take(take).ToListAsync();
        var ids = addresses.Select(a => (int?)a.AddressId).ToList();
        var people = await db.Members.AsNoTracking().Where(m => ids.Contains(m.AddressId))
            .OrderBy(m => m.LastName).ThenBy(m => m.FirstName)
            .Select(m => new { m.AddressId, Name = m.FirstName + " " + m.LastName }).ToListAsync();
        return addresses.Select(a => new AddressListItem(a.AddressId,
            AddressQueries.Format(a.Line1, a.Line2, a.City, a.Postcode),
            people.Where(p => p.AddressId == a.AddressId).Select(p => p.Name).ToList())).ToList();
    }

    /// <summary>Correct an address. This changes it for everyone who lives there.</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<AddressDto>> Update(int id, AddressInput input)
    {
        var a = await db.Addresses.FindAsync(id);
        if (a is null) return NotFound();
        AddressQueries.Apply(a, input);
        await db.SaveChangesAsync();
        var dto = await AddressQueries.GetAsync(db, id);
        return dto is null ? NotFound() : dto;
    }
}
