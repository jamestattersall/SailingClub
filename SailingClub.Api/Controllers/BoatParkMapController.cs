using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// Who is kept where, for the Boat park map page. Any signed-in member sees every allocated boat; the layout itself is the
/// static plan (see <see cref="BoatParkMap"/>). Staff also see how each boat's insurance stands.
/// </summary>
[ApiController, Route("api/boat-park"), Authorize(Roles = "Admin,Secretary,Treasurer,Member")]
public class BoatParkMapController(ClubDbContext db, UserManager<IdentityUser> users) : ControllerBase
{
    [HttpGet("map")]
    public async Task<BoatParkMapData> Map(int? seasonId)
    {
        var today = Joining.Today;
        var seasons = await db.Seasons.AsNoTracking().OrderBy(s => s.StartsOn)
            .Select(s => new MapSeason(s.SeasonId, s.Name)).ToListAsync();
        // The season we are in, else the one spaces are being given out for (it covers tomorrow), else the latest.
        seasonId ??= (await BoatCharges.SeasonOnAsync(db, today) ?? await Joining.SeasonAsync(db))?.SeasonId ?? seasons.LastOrDefault()?.SeasonId;

        // My boats, and my family's, are picked out on the map.
        var userId = users.GetUserId(User);
        var me = await db.Members.AsNoTracking().Where(m => m.IdentityUserId == userId)
            .Select(m => new { m.MemberId, m.HouseholdId }).FirstOrDefaultAsync();
        var staff = User.IsInRole("Admin") || User.IsInRole("Secretary") || User.IsInRole("Treasurer");

        var taken = await db.StorageAllocations.AsNoTracking().Where(a => a.SeasonId == seasonId)
            .Select(a => new
            {
                a.StorageSpaceId, a.Boat.Name, a.Boat.SailNumber, a.Boat.BoatClass, a.Boat.InsuranceExpiresOn,
                Owner = a.Boat.Owner.FirstName + " " + a.Boat.Owner.LastName,
                a.Boat.OwnerMemberId, a.Boat.Owner.HouseholdId
            }).ToListAsync();
        var bySpace = taken.ToLookup(a => a.StorageSpaceId);
        bool Mine(int ownerId, int? householdId) =>
            me is not null && (ownerId == me.MemberId || (me.HouseholdId is not null && householdId == me.HouseholdId));

        var spaces = await db.StorageSpaces.AsNoTracking().OrderBy(s => s.Code).ToListAsync();
        return new BoatParkMapData(seasons, seasonId, spaces.Select(s =>
        {
            // A rack lists all its boats.
            if (s.IsRack)
                return new MapSpace(s.Code, s.IsActive, null, null, null, null, false, null, Rack: true,
                    Boats: bySpace[s.StorageSpaceId].OrderBy(a => a.Owner).Select(a => new MapRackBoat(a.Name, a.SailNumber, a.BoatClass,
                        a.Owner, Mine(a.OwnerMemberId, a.HouseholdId), staff ? InsuranceRules.State(a.InsuranceExpiresOn, today) : null)).ToList());
            var a = bySpace[s.StorageSpaceId].FirstOrDefault();
            if (a is null) return new MapSpace(s.Code, s.IsActive, null, null, null, null, false, null);
            return new MapSpace(s.Code, s.IsActive, a.Name, a.SailNumber, a.BoatClass, a.Owner, Mine(a.OwnerMemberId, a.HouseholdId),
                staff ? InsuranceRules.State(a.InsuranceExpiresOn, today) : null);
        }).ToList());
    }
}
