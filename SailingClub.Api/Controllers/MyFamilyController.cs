using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The lead member of a family adds the rest of the family. New people share the lead's address, and are covered by the
/// family membership already held this season (the family fee is flat, so nothing extra is invoiced).
/// Someone added with an email address gets their own login and is emailed a link to choose a password; children and
/// others without email are covered by the family membership without a login.
/// </summary>
[ApiController, Route("api/me/family"), Authorize]
public class MyFamilyController(ClubDbContext db, UserManager<IdentityUser> users, LoginInvites invites) : ControllerBase
{
    private const int MaxFamilySize = 12;
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    private Task<Member?> CurrentAsync() => ActingMember.ResolveAsync(db, users, User, Request);

    [HttpGet]
    public async Task<ActionResult<MyFamily>> Get()
    {
        var me = await CurrentAsync();
        if (me is null) return Problem("Your login is not linked to a member record. Ask the secretary to set one up.", statusCode: 403);
        return await BuildAsync(me);
    }

    [HttpPost("members")]
    public async Task<ActionResult<MyFamily>> Add(FamilyMemberInput input)
    {
        var lead = await CurrentAsync();
        if (lead is null) return Problem("Your login is not linked to a member record. Ask the secretary to set one up.", statusCode: 403);
        if (lead.HouseholdId is not int familyId || !lead.IsBillingContact)
            return Problem("Only the lead member of a family can add family members.", statusCode: 403);
        if (await db.Members.CountAsync(m => m.HouseholdId == familyId) >= MaxFamilySize)
            return Problem("This family is at its limit. Please contact the club.", statusCode: 409);

        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var today = Today;
        var first = input.FirstName.Trim(); var last = input.LastName.Trim(); var email = Clean(input.Email);
        if (input.DateOfBirth is { } dob && (dob > today || dob < today.AddYears(-120))) return Problem("Check the date of birth.", statusCode: 400);
        if (email is not null && await db.Members.AnyAsync(m => m.Email == email))
            return Problem("That email address is already registered with the club. Leave it blank or contact the club.", statusCode: 409);
        if (await db.Members.AnyAsync(m => m.HouseholdId == familyId && m.FirstName == first && m.LastName == last && m.DateOfBirth == input.DateOfBirth))
            return Problem($"{first} {last} is already in your family.", statusCode: 409);

        // The family's membership this season, if it has one: the new person joins it on the same invoice.
        var season = await BoatCharges.SeasonOnAsync(db, today);
        var held = season is null ? null : await db.Memberships.Include(x => x.MembershipType)
            .FirstOrDefaultAsync(x => x.MemberId == lead.MemberId && x.SeasonId == season.SeasonId);
        if (held is not null && !held.MembershipType.IsHousehold)
            return Problem($"Your {held.MembershipType.Name} membership is not a family membership. Please contact the club about changing it.", statusCode: 409);

        // The member and their login are saved together, or not at all. Identity uses this same DbContext.
        var (login, loginError) = await Transactions.RunAsync(db, async tx =>
        {
            var member = new Member
            {
                HouseholdId = familyId, AddressId = lead.AddressId, FirstName = first, LastName = last, Email = email,
                Phone = Clean(input.Phone), DateOfBirth = input.DateOfBirth, Gender = input.Gender, JoinedOn = today, Status = MemberStatus.Active,
                EmergencyContactName = Clean(input.EmergencyContactName), EmergencyContactPhone = Clean(input.EmergencyContactPhone),
                MedicalNotes = Clean(input.MedicalNotes)
            };
            db.Members.Add(member);
            // Pending until the family's invoice is paid, then Active. AwaitingBoatSpace: the family's application has no invoice
            // yet; when it is issued, everyone waiting in the family goes on it (see Joining.IssueAsync).
            if (held is not null && held.Status is MembershipStatus.Active or MembershipStatus.Pending or MembershipStatus.AwaitingBoatSpace)
                db.Memberships.Add(new Membership
                {
                    Member = member, SeasonId = held.SeasonId, MembershipTypeId = held.MembershipTypeId,
                    InvoiceId = held.InvoiceId, Status = held.Status
                });

            IdentityUser? user = null;
            if (email is not null)
            {
                (user, var error) = await invites.CreateAsync(member);
                if (error is not null) return (null, error);
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return (user, (string?)null);
        });
        if (loginError is not null) return Problem(loginError, statusCode: 409);

        string? notice = null;
        if (login is not null)
            notice = await invites.SendAsync(login, first, Request)
                ? $"We have emailed {email} a link to choose a password."
                : $"{first} was added, but the email with their password link could not be sent. Ask the club to send it again.";
        return await BuildAsync(lead) with { Notice = notice };
    }

    private async Task<MyFamily> BuildAsync(Member me)
    {
        if (me.HouseholdId is not int familyId) return new(false, null, false, null, null, []);
        var family = await db.Households.AsNoTracking().FirstAsync(h => h.HouseholdId == familyId);
        var season = await BoatCharges.SeasonOnAsync(db, Today);
        var seasonId = season?.SeasonId ?? 0;

        var people = await db.Members.AsNoTracking().Where(m => m.HouseholdId == familyId)
            .OrderByDescending(m => m.IsBillingContact).ThenBy(m => m.FirstName)
            .Select(m => new { m.MemberId, m.FirstName, m.LastName, m.IsBillingContact, m.DateOfBirth }).ToListAsync();
        var ids = people.Select(p => p.MemberId).ToList();
        var statuses = await db.Memberships.AsNoTracking().Where(x => x.SeasonId == seasonId && ids.Contains(x.MemberId))
            .Select(x => new { x.MemberId, x.Status }).ToListAsync();

        var isLead = me.IsBillingContact;
        var address = await AddressQueries.GetAsync(db, me.AddressId);
        var addressText = address is null ? null : string.Join(", ", new[] { address.Line1, address.Line2, address.City, address.Postcode }.Where(x => !string.IsNullOrWhiteSpace(x)));
        var lead = people.FirstOrDefault(p => p.IsBillingContact);

        var members = people.Select(p => new FamilyMemberView(p.MemberId, $"{p.FirstName} {p.LastName}", p.IsBillingContact,
            isLead ? p.DateOfBirth : null, statuses.Where(x => x.MemberId == p.MemberId).Select(x => (MembershipStatus?)x.Status).FirstOrDefault())).ToList();
        return new(true, family.Name, isLead, addressText, lead?.LastName ?? me.LastName, members);
    }
}
