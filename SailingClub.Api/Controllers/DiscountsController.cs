using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

[ApiController, Route("api/discounts"), Authorize(Roles = "Admin,Treasurer")]
public class DiscountsController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<DiscountDto>> List() =>
        await db.DiscountCategories.AsNoTracking().OrderBy(d => d.Name)
            .Select(d => new DiscountDto(d.DiscountCategoryId, d.Name, d.Kind, d.Amount, d.IsActive)).ToListAsync();

    [HttpPost]
    public async Task<ActionResult<DiscountDto>> Create(DiscountInput input)
    {
        var problem = Validate(input);
        if (problem is not null) return problem;
        var d = new DiscountCategory();
        Apply(d, input);
        db.DiscountCategories.Add(d);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(List), ToDto(d));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<DiscountDto>> Update(int id, DiscountInput input)
    {
        var d = await db.DiscountCategories.FindAsync(id);
        if (d is null) return NotFound();
        var problem = Validate(input);
        if (problem is not null) return problem;
        Apply(d, input); // invoices already discounted keep the amount they were given
        await db.SaveChangesAsync();
        return ToDto(d);
    }

    private ObjectResult? Validate(DiscountInput i) =>
        i.Kind == DiscountKind.Percent && i.Amount > 100 ? Problem("A percentage discount cannot be more than 100.", statusCode: 400) : null;

    private static void Apply(DiscountCategory d, DiscountInput i) { d.Name = i.Name.Trim(); d.Kind = i.Kind; d.Amount = i.Amount; d.IsActive = i.IsActive; }
    private static DiscountDto ToDto(DiscountCategory d) => new(d.DiscountCategoryId, d.Name, d.Kind, d.Amount, d.IsActive);
}
