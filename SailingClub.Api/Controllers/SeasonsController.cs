using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

[ApiController, Route("api/seasons"), Authorize(Roles = "Admin,Treasurer,Secretary")]
public class SeasonsController(ClubDbContext db, RenewalService renewals) : ControllerBase
{
    [HttpGet]
    public async Task<List<SeasonItem>> List() =>
        await db.Seasons.AsNoTracking().OrderBy(s => s.StartsOn)
            .Select(s => new SeasonItem(s.SeasonId, s.Name, s.StartsOn, s.EndsOn, s.RenewalOpensOn,
                db.Memberships.Count(m => m.SeasonId == s.SeasonId)))
            .ToListAsync();

    [HttpPost, Authorize(Roles = "Admin")]
    public async Task<ActionResult<SeasonItem>> Create(SeasonInput input)
    {
        if (input.EndsOn <= input.StartsOn) return Problem("The season must end after it starts.", statusCode: 400);
        if (!MembershipYear.IsYearEnd(input.EndsOn))
            return Problem("Membership years run 1 January to 31 December, as the constitution says. Set the season to end on 31 December.", statusCode: 400);
        var name = input.Name.Trim();
        if (await db.Seasons.AnyAsync(s => s.Name == name)) return Problem($"A season called {name} already exists.", statusCode: 409);
        var s = new Season { Name = name, StartsOn = input.StartsOn, EndsOn = input.EndsOn, RenewalOpensOn = input.RenewalOpensOn };
        db.Seasons.Add(s);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(List), new SeasonItem(s.SeasonId, s.Name, s.StartsOn, s.EndsOn, s.RenewalOpensOn, 0));
    }

    /// <summary>Preview what a run would do, with the discounts chosen so far. Changes nothing.</summary>
    [HttpPost("{id:int}/renewals/preview"), Authorize(Roles = "Admin,Treasurer")]
    public async Task<ActionResult<RenewalPlan>> Preview(int id, RenewalRequest? request, CancellationToken ct)
    {
        var plan = await renewals.PreviewAsync(id, request?.Discounts, ct);
        return plan is null ? NotFound() : plan;
    }

    [HttpPost("{id:int}/renewals/run"), Authorize(Roles = "Admin,Treasurer")]
    public async Task<ActionResult<RenewalResult>> Run(int id, RenewalRequest? request, CancellationToken ct)
    {
        try
        {
            var result = await renewals.RunAsync(id, request?.Discounts, ct);
            return result is null ? NotFound() : result;
        }
        catch (DbUpdateException)
        {
            // The unique (member, season) index stopped a duplicate: someone else ran or edited renewals meanwhile.
            return Problem("Memberships for this season changed while the run was in progress. Nothing was created. Preview again.", statusCode: 409);
        }
    }
}
