using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// Boat park requests: boats waiting for a space, from members and from people applying to join. Allocating a space charges
/// the storage fee (and, for an applicant, issues their joining invoice); declining tells the owner. See BoatPark.
/// The boat park manager uses an Admin login; the Secretary can do this too.
/// </summary>
[ApiController, Route("api/boat-requests"), Authorize(Roles = "Admin,Secretary")]
public class BoatRequestsController(ClubDbContext db, BoatPark boatPark, Mailer mailer) : ControllerBase
{
    [HttpGet]
    public async Task<BoatRequests> List()
    {
        var season = await Joining.SeasonAsync(db);
        var requests = await db.Boats.AsNoTracking().Where(b => b.Status == BoatStatus.Requested)
            .OrderBy(b => b.RequestedOn).ThenBy(b => b.BoatId)
            .Select(b => new BoatRequestItem(b.BoatId, b.Name, b.SailNumber, b.BoatClass,
                b.BoatType != null ? b.BoatType.Name : null, b.BoatType != null ? b.BoatType.AnnualStorageFee : (decimal?)null,
                b.InsurerName, b.InsurancePolicyNumber, b.InsuranceExpiresOn, b.RequestedOn,
                b.OwnerMemberId, b.Owner.LastName + ", " + b.Owner.FirstName, b.Owner.Email, b.Owner.Phone,
                db.Memberships.Where(x => x.MemberId == b.OwnerMemberId && x.Status == MembershipStatus.AwaitingBoatSpace)
                    .Select(x => x.MembershipType.Name).FirstOrDefault()))
            .ToListAsync();
        var free = season is null ? [] : await db.StorageSpaces.AsNoTracking()
            .Where(s => s.IsActive && (s.IsRack || !db.StorageAllocations.Any(a => a.StorageSpaceId == s.StorageSpaceId && a.SeasonId == season.SeasonId)))
            .OrderBy(s => s.Area).ThenBy(s => s.Code)
            .Select(s => new FreeSpace(s.StorageSpaceId, s.Code, s.Area)).ToListAsync();
        return new BoatRequests(season?.SeasonId, season?.Name, requests, free);
    }

    [HttpPost("{boatId:int}/allocate")]
    public async Task<IActionResult> Allocate(int boatId, AllocateSpaceInput input)
    {
        var (error, status) = await boatPark.AllocateAsync(boatId, input.StorageSpaceId, mailer.BaseUrl(Request));
        return error is null ? NoContent() : Problem(error, statusCode: status);
    }

    [HttpPost("{boatId:int}/decline")]
    public async Task<IActionResult> Decline(int boatId, DeclineInput input)
    {
        var (error, status) = await boatPark.DeclineAsync(boatId, input.Reason, mailer.BaseUrl(Request));
        return error is null ? NoContent() : Problem(error, statusCode: status);
    }
}
