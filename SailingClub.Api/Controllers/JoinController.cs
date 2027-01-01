using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The membership application, made by someone signed in with a login that has no member record yet (see SignupController).
/// Without boats, the member, membership and invoice are created at once. With boats, the member and their requests are
/// created, the membership waits (AwaitingBoatSpace, no invoice) and the boat park manager is emailed; the invoice follows
/// their decision (BoatPark). If the boat park has no space, the applicant joins without one or cancels.
/// Always about the signed-in login itself: there is no acting for someone else here.
/// Staff logins (Admin, Secretary, Treasurer) become members the same way, from "Become a member" in the club office, or by
/// linking the member record that already has their email address (GET existing, POST link). Either way the login also
/// gets the Member role, so the member pages appear at once.
/// </summary>
[ApiController, Route("api/join"), Authorize]
public class JoinController(ClubDbContext db, UserManager<IdentityUser> users, SignInManager<IdentityUser> signIn, BoatPark boatPark, Mailer mailer) : ControllerBase
{
    private const string OfficeRoles = "Admin,Secretary,Treasurer";

    /// <summary>Gives the login the Member role if it lacks it (a staff login), and refreshes the sign-in so the role applies now.</summary>
    private async Task BecomeMemberAsync(IdentityUser user)
    {
        if (await users.IsInRoleAsync(user, "Member")) return;
        await users.AddToRoleAsync(user, "Member");
        await signIn.RefreshSignInAsync(user);
    }

    /// <summary>The member records with the login's email address (for a staff login that is not linked to one yet).</summary>
    private Task<List<Member>> SameEmailAsync(IdentityUser user) =>
        db.Members.Where(m => m.Email == user.Email && m.IdentityUserId != user.Id).ToListAsync();

    /// <summary>
    /// For a staff login with no member record: the member record that already has its email address, if there is exactly
    /// one, so it can be linked instead of joining again. Null if there is none (the membership application is next).
    /// </summary>
    [HttpGet("existing"), Authorize(Roles = OfficeRoles)]
    public async Task<ActionResult<ExistingMemberDto?>> Existing()
    {
        var (user, member) = await WhoAsync();
        if (user?.Email is null || member is not null) return Ok(null);
        var matches = await SameEmailAsync(user);
        if (matches.Count == 0) return Ok(null);
        if (matches.Count > 1) return Ok(new ExistingMemberDto(null, null, false, matches.Count));
        var m = matches[0];
        return Ok(new ExistingMemberDto(m.FirstName, m.LastName, m.IdentityUserId is not null, 1));
    }

    /// <summary>Links the staff login to the member record that has its email address (see <see cref="Existing"/>).</summary>
    [HttpPost("link"), Authorize(Roles = OfficeRoles)]
    public async Task<IActionResult> Link()
    {
        var (user, member) = await WhoAsync();
        if (user?.Email is null) return Unauthorized();
        if (member is not null) return Problem("Your login is already linked to your member record.", statusCode: 409);
        var matches = await SameEmailAsync(user);
        if (matches.Count == 0)
            return Problem("No member record has your email address. Fill in the membership application instead.", statusCode: 404);
        if (matches.Count > 1)
            return Problem("More than one member record has your email address. Give each its own email address on its member page, then try again.", statusCode: 409);
        if (matches[0].IdentityUserId is not null)
            return Problem("That member record already has its own login. Ask an Admin to remove that login, or sign in with it for your member pages.", statusCode: 409);

        matches[0].IdentityUserId = user.Id;
        await db.SaveChangesAsync();
        await BecomeMemberAsync(user);
        return NoContent();
    }

    private async Task<(IdentityUser? User, Member? Member)> WhoAsync()
    {
        var user = await users.GetUserAsync(User);
        var member = user is null ? null : await db.Members.FirstOrDefaultAsync(m => m.IdentityUserId == user.Id);
        return (user, member);
    }

    [HttpGet]
    public async Task<ActionResult<JoinStatus>> Status()
    {
        var (user, member) = await WhoAsync();
        if (user is null) return Unauthorized();
        if (member is not null)
            return new JoinStatus(member.FirstName, member.LastName, user.Email ?? "", await boatPark.StageAsync(member));
        var claims = await users.GetClaimsAsync(user);
        return new JoinStatus(claims.FirstOrDefault(c => c.Type == ClaimTypes.GivenName)?.Value ?? "",
            claims.FirstOrDefault(c => c.Type == ClaimTypes.Surname)?.Value ?? "", user.Email ?? "", JoinStage.Choose);
    }

    [HttpPost]
    public async Task<ActionResult<JoinResult>> Apply(JoinInput input)
    {
        var (user, existing) = await WhoAsync();
        if (user is null) return Unauthorized();
        if (existing is not null)
            return Problem("You have already applied. Your application and boats are on your My details pages.", statusCode: 409);
        var email = user.Email ?? "";
        if (await db.Members.AnyAsync(m => m.Email == email))
            return Problem(User.IsInRole("Admin") || User.IsInRole("Secretary") || User.IsInRole("Treasurer")
                ? "The club already has a member record with your email address. Use \"Link it to my login\" on the Become a member page instead."
                : "The club already has a member record with your email address. Please contact the membership secretary to link it to your login.", statusCode: 409);

        var today = Joining.Today;
        var (error, status, season, type) = await Joining.CheckAsync(db, input, today);
        if (error is not null) return Problem(error, statusCode: status);
        if (await Joining.CheckBoatTypesAsync(db, input.Boats) is { } boatError) return Problem(boatError, statusCode: 400);

        var member = Joining.NewMember(input, email, user.Id, type!, today);
        db.Members.Add(member);
        var membership = new Membership
        {
            Member = member, SeasonId = season!.SeasonId, MembershipTypeId = type!.MembershipTypeId, Status = MembershipStatus.AwaitingBoatSpace
        };
        db.Memberships.Add(membership);
        if (input.OrderKey) ClubKeys.Order(db, member, await ClubKeys.DepositAsync(db), today);   // billed with the membership
        if (input.Donation is { } amount && amount > 0)   // billed with the membership too
        {
            var (_, donationError) = Donations.Make(db, member, amount, input.GiftAid, today);
            if (donationError is not null) return Problem(donationError, statusCode: 400);
        }

        if (input.Boats.Count == 0)
        {
            var invoice = await Joining.IssueAsync(db, member, membership, type, season, today);
            await db.SaveChangesAsync();
            await BecomeMemberAsync(user);   // a staff login joining
            return new JoinResult(false, invoice.InvoiceId, invoice.Total);
        }

        var boats = input.Boats.Select(b => Joining.RequestedBoat(member, b, today)).ToList();
        db.Boats.AddRange(boats);
        await db.SaveChangesAsync();
        await BecomeMemberAsync(user);
        await boatPark.NotifyRequestAsync(member, boats, type.Name, mailer.BaseUrl(Request));
        return new JoinResult(true, null, null);
    }

    /// <summary>The boat park had no space: the applicant joins without one, and their membership invoice is issued now.</summary>
    [HttpPost("without-boat-space")]
    public async Task<ActionResult<JoinResult>> WithoutBoatSpace()
    {
        var (user, member) = await WhoAsync();
        if (user is null) return Unauthorized();
        if (member is null) return Problem("You have not applied to join yet.", statusCode: 409);
        var application = await boatPark.ApplicationAsync(member.MemberId);
        if (application is null) return Problem("Your membership invoice has already been issued. See My invoices.", statusCode: 409);
        if (await boatPark.StageAsync(member) != JoinStage.BoatSpaceDeclined)
            return Problem("Your boat park request is still waiting for a decision.", statusCode: 409);
        var season = await Joining.SeasonAsync(db);
        if (season is null) return Problem(Joining.Closed, statusCode: 409);

        var invoice = await Joining.IssueAsync(db, member, application, application.MembershipType, season, Joining.Today);
        await db.SaveChangesAsync();
        return new JoinResult(false, invoice.InvoiceId, invoice.Total);
    }

    /// <summary>
    /// Withdraws an application that has no invoice yet: the member record, their boat requests and any space allocated
    /// for them are removed. The login stays, so they can apply again later.
    /// </summary>
    [HttpPost("cancel")]
    public async Task<IActionResult> Cancel()
    {
        var (user, member) = await WhoAsync();
        if (user is null) return Unauthorized();
        if (member is null) return NoContent();
        var application = await boatPark.ApplicationAsync(member.MemberId);
        if (application is null) return Problem("Your membership invoice has already been issued, so please contact the membership secretary.", statusCode: 409);
        if (member.HouseholdId is int familyId && await db.Members.AnyAsync(m => m.HouseholdId == familyId && m.MemberId != member.MemberId))
            return Problem("You have added family members, so please contact the membership secretary to cancel.", statusCode: 409);
        if (await db.Invoices.AnyAsync(i => i.MemberId == member.MemberId)
            || await db.BoatStorageCharges.AnyAsync(c => c.Boat.OwnerMemberId == member.MemberId))
            return Problem("Your application has invoices, so please contact the membership secretary to cancel.", statusCode: 409);

        var boats = await db.Boats.Where(b => b.OwnerMemberId == member.MemberId).ToListAsync();
        var ids = boats.Select(b => b.BoatId).ToList();
        var hadRequests = boats.Any(b => b.Status is BoatStatus.Requested or BoatStatus.Stored);
        db.StorageAllocations.RemoveRange(await db.StorageAllocations.Where(a => ids.Contains(a.BoatId)).ToListAsync());
        db.Boats.RemoveRange(boats);
        db.DutySwapOffers.RemoveRange(await db.DutySwapOffers.Where(x => x.OfferedByMemberId == member.MemberId).ToListAsync());
        db.DutyAssignments.RemoveRange(await db.DutyAssignments.Where(a => a.MemberId == member.MemberId).ToListAsync());
        db.Memberships.RemoveRange(await db.Memberships.Where(x => x.MemberId == member.MemberId).ToListAsync());
        db.KeyRequests.RemoveRange(await db.KeyRequests.Where(k => k.MemberId == member.MemberId).ToListAsync());   // not invoiced yet
        db.Donations.RemoveRange(await db.Donations.Where(d => d.MemberId == member.MemberId).ToListAsync());       // nor these
        var family = member.HouseholdId is int id ? await db.Households.FindAsync(id) : null;
        db.Members.Remove(member);
        if (family is not null) db.Households.Remove(family);
        await db.SaveChangesAsync();
        await AddressQueries.PruneAsync(db);

        if (hadRequests)
            await boatPark.TellBoatParkAsync($"Application withdrawn: {member.FirstName} {member.LastName}",
                $"{member.FirstName} {member.LastName} has cancelled their application to join, so their boat park request is withdrawn. " +
                "Any space you had allocated to them is free again.");
        return NoContent();
    }
}
