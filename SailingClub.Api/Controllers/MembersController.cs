using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

[ApiController, Route("api/members"), Authorize(Roles = "Admin,Secretary")]
public class MembersController(ClubDbContext db, UserManager<IdentityUser> users, ILogger<MembersController> log) : ControllerBase
{
    [HttpGet]
    public async Task<PagedResult<MemberListItem>> List(string? search, MemberStatus? status, bool? noHousehold, int? qualificationId,
        int page = 1, int pageSize = 25)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var q = db.Members.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(m => m.Status == status);
        if (noHousehold == true) q = q.Where(m => m.HouseholdId == null);
        if (qualificationId is not null) q = q.Where(m => m.Qualifications.Any(x => x.QualificationId == qualificationId)); // e.g. for a duty that needs it
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(m => m.LastName.Contains(s) || m.FirstName.Contains(s) || (m.Email != null && m.Email.Contains(s))
                || (m.Address != null && m.Address.Postcode != null && m.Address.Postcode.Contains(s)));
        }
        var total = await q.CountAsync();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var items = await q.OrderBy(m => m.LastName).ThenBy(m => m.FirstName)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(m => new MemberListItem(m.MemberId, m.FirstName, m.LastName, m.Email, m.Status,
                m.Memberships.OrderByDescending(x => x.SeasonId).Select(x => x.MembershipType.Name).FirstOrDefault(),
                m.AddressId,
                m.Address == null ? null : m.Address.Line1,
                m.Address == null ? null : m.Address.Postcode,
                // Not paid up yet (e.g. a new member): no Active membership now or later, but one waiting.
                m.Status == MemberStatus.Active
                    && !m.Memberships.Any(x => x.Status == MembershipStatus.Active && x.Season.EndsOn >= today)
                    ? m.Memberships
                        .Where(x => (x.Status == MembershipStatus.Pending || x.Status == MembershipStatus.AwaitingBoatSpace) && x.Season.EndsOn >= today)
                        .OrderBy(x => x.Season.StartsOn).Select(x => (MembershipStatus?)x.Status).FirstOrDefault()
                    : null))
            .ToListAsync();
        return new(items, total, page, pageSize);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<MemberDetail>> Get(int id)
    {
        var m = await db.Members.AsNoTracking().Include(x => x.Household).FirstOrDefaultAsync(x => x.MemberId == id);
        if (m is null) return NotFound();
        return ToDetail(m, await AddressQueries.GetAsync(db, m.AddressId));
    }

    // There is no "create member" here: new members are signed up (POST api/signup/office), which also creates their
    // login, membership and invoice. Family members are added on the family's page (api/me/family).

    [HttpPut("{id:int}")]
    public async Task<ActionResult<MemberDetail>> Update(int id, MemberInput input)
    {
        var m = await db.Members.Include(x => x.Household).FirstOrDefaultAsync(x => x.MemberId == id);
        if (m is null) return NotFound();
        if (string.IsNullOrEmpty(input.RowVersion)) return Problem("RowVersion is required.", statusCode: 400);
        db.Entry(m).Property(x => x.RowVersion).OriginalValue = Convert.FromBase64String(input.RowVersion);
        // The free-renewal flags are the Admin's to set; anyone else may send them back unchanged.
        if (!User.IsInRole("Admin") && ((input.IsHonorary is bool h && h != m.IsHonorary) || (input.IsToddbrook is bool t && t != m.IsToddbrook)))
            return Problem("Only an Admin can change whether a member is honorary or Toddbrook.", statusCode: 403);
        Apply(m, input);
        if (input.IsHonorary is bool honorary) m.IsHonorary = honorary;
        if (input.IsToddbrook is bool toddbrook) m.IsToddbrook = toddbrook;
        var problem = await ApplyAddressAsync(m, input);
        if (problem is not null) return problem;
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException)
        { return Problem("Someone else changed this member. Reload the page and re-apply your edits.", statusCode: 409); }
        await AddressQueries.PruneAsync(db);
        return ToDetail(m, await AddressQueries.GetAsync(db, m.AddressId));
    }

    /// <summary>
    /// Gives a member a login (or resets it) and returns a one-time temporary password for the admin to pass on.
    /// The login is linked to the member and gets the Member role, which only reaches their own details.
    /// </summary>
    [HttpPost("{id:int}/login"), Authorize(Roles = "Admin")]
    public async Task<ActionResult<LoginCreated>> CreateLogin(int id)
    {
        var m = await db.Members.FindAsync(id);
        if (m is null) return NotFound();
        if (string.IsNullOrWhiteSpace(m.Email)) return Problem("Add an email address to this member first.", statusCode: 400);

        var password = TemporaryPassword();
        var user = m.IdentityUserId is null ? null : await users.FindByIdAsync(m.IdentityUserId);
        if (user is null)
        {
            if (await users.FindByEmailAsync(m.Email) is not null)
                return Problem("A login with this email already exists and is not linked to this member.", statusCode: 409);
            user = new IdentityUser { UserName = m.Email, Email = m.Email, EmailConfirmed = true };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded) return Problem(string.Join(" ", created.Errors.Select(e => e.Description)), statusCode: 400);
            await users.AddToRoleAsync(user, "Member");
            m.IdentityUserId = user.Id;
            await db.SaveChangesAsync();
        }
        else
        {
            var reset = await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), password);
            if (!reset.Succeeded) return Problem(string.Join(" ", reset.Errors.Select(e => e.Description)), statusCode: 400);
            await users.SetLockoutEndDateAsync(user, null); // also clears a lockout
        }
        return new LoginCreated(user.Email ?? m.Email, password);
    }

    /// <summary>
    /// Deletes a member added by mistake, with their login, memberships, duties, qualifications, group places, removed or
    /// declined boats, cancelled keys, and void or £0.00 invoices. Refused while there is anything the club must keep or settle first
    /// (other invoices, online payments, boats at the club or waiting for a space, keys): someone who has left is marked Resigned instead. The database would cascade to invoices and
    /// their payments, so these checks are what protects the accounts.
    /// </summary>
    [HttpDelete("{id:int}"), Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(int id)
    {
        try
        {
            // The member and their login go together, or not at all. Identity uses this same DbContext.
            return await Transactions.RunAsync<IActionResult>(db, async tx =>
            {
                var m = await db.Members.Include(x => x.Memberships).FirstOrDefaultAsync(x => x.MemberId == id);
                if (m is null) return NotFound();
                if (await WhyNotDeleteAsync(m) is { } reason) return Problem(reason, statusCode: 409);

                // Only void invoices, and £0.00 ones covering nobody else, are left. Other people's records may still point at them (a family's cancelled keys).
                var invoices = await db.Invoices.Include(i => i.Lines).Where(i => i.MemberId == id).ToListAsync();
                var invoiceIds = invoices.Select(i => i.InvoiceId).ToList();
                var lineIds = invoices.SelectMany(i => i.Lines).Select(l => l.InvoiceLineId).ToList();
                foreach (var x in await db.Memberships.Where(x => x.MemberId != id && x.InvoiceId != null && invoiceIds.Contains(x.InvoiceId.Value)).ToListAsync())
                    x.InvoiceId = null;
                foreach (var k in await db.KeyRequests.Where(k => k.MemberId != id && k.Status == KeyStatus.Cancelled
                             && k.InvoiceLineId != null && lineIds.Contains(k.InvoiceLineId.Value)).ToListAsync())
                    k.InvoiceLineId = null;

                // Only removed and declined boats are left. A storage charge may be on the family lead's invoice: that invoice and
                // its line (which names the boat) stay as they are; only the "already billed" marker goes with the boat.
                db.BoatStorageCharges.RemoveRange(await db.BoatStorageCharges.Where(c => c.Boat.OwnerMemberId == id).ToListAsync());
                db.Boats.RemoveRange(await db.Boats.Where(b => b.OwnerMemberId == id).ToListAsync());
                db.KeyRequests.RemoveRange(await db.KeyRequests.Where(k => k.MemberId == id).ToListAsync());
                db.Donations.RemoveRange(await db.Donations.Where(d => d.MemberId == id).ToListAsync());
                db.DutySwapOffers.RemoveRange(await db.DutySwapOffers.Where(x => x.OfferedByMemberId == id).ToListAsync());
                db.Invoices.RemoveRange(invoices);
                db.Members.Remove(m);
                await db.SaveChangesAsync();

                // A family with nobody left in it goes too.
                if (m.HouseholdId is int familyId)
                    await db.Households.Where(h => h.HouseholdId == familyId && !h.Members.Any()).ExecuteDeleteAsync();
                await AddressQueries.PruneAsync(db);

                if (m.IdentityUserId is not null && await users.FindByIdAsync(m.IdentityUserId) is { } login)
                {
                    // A staff login stays, as staff who are not members; anyone else's login is deleted.
                    var isStaff = (await users.GetRolesAsync(login)).Any(r => r != "Member");
                    var result = !isStaff ? await users.DeleteAsync(login)
                        : await users.IsInRoleAsync(login, "Member") ? await users.RemoveFromRoleAsync(login, "Member")
                        : IdentityResult.Success;
                    if (!result.Succeeded) return Problem(string.Join(" ", result.Errors.Select(e => e.Description)), statusCode: 409);
                }
                await tx.CommitAsync();
                return NoContent();
            });
        }
        catch (DbUpdateException) // includes a concurrent edit; nothing was deleted
        { return Problem("This member's records changed or are still in use, so nothing was deleted. Reload the page and try again.", statusCode: 409); }
    }

    /// <summary>Why a member cannot be deleted, in words staff can act on, or null when they can.</summary>
    private async Task<string?> WhyNotDeleteAsync(Member m)
    {
        const string resign = "If they have left the club, set their status to Resigned instead.";
        var id = m.MemberId;
        if (m.IdentityUserId is not null && m.IdentityUserId == users.GetUserId(User))
            return "You cannot delete your own member record.";
        if (await db.Payments.AnyAsync(p => db.Invoices.Any(i => i.InvoiceId == p.InvoiceId && i.MemberId == id))
            || await db.GoCardlessPayments.AnyAsync(p => p.Invoice.MemberId == id))
            return $"This member has payments on record, which the club must keep. {resign}";
        // An invoice that came to £0.00 (a free renewal, or fully discounted) never had money on it, so it goes with the member.
        var live = db.Invoices.Where(i => i.MemberId == id && i.Status != InvoiceStatus.Void);
        if (await live.AnyAsync(i => i.Lines.Sum(l => l.Amount) != 0))
            return $"This member has invoices. If they were added by mistake, void the invoices on their Invoices page first. {resign}";
        // Unless it is also somebody else's record: a family's memberships, boat storage or keys.
        if (await live.AnyAsync(i => db.Memberships.Any(x => x.InvoiceId == i.InvoiceId && x.MemberId != id)
                || i.Lines.Any(l => db.BoatStorageCharges.Any(c => c.InvoiceLineId == l.InvoiceLineId && c.Boat.OwnerMemberId != id)
                    || db.KeyRequests.Any(k => k.InvoiceLineId == l.InvoiceLineId && k.MemberId != id))))
            return $"This member has a £0.00 invoice that also covers other people, such as their family, so the club must keep it. {resign}";
        if (await db.Boats.AnyAsync(b => b.OwnerMemberId == id && (b.Status == BoatStatus.Stored || b.Status == BoatStatus.Requested)))
            return $"This member has a boat at the club or waiting for a space. Remove it on their Boats page, or give it to another owner on the Boats screen, first. {resign}";
        if (await db.KeyRequests.AnyAsync(k => k.MemberId == id && k.Status != KeyStatus.Cancelled))
            return $"This member has a club key on record, which the club must keep unless the order is cancelled on the Keys screen. {resign}";
        if (m.HouseholdId is int familyId && m.IsBillingContact && await db.Members.AnyAsync(x => x.HouseholdId == familyId && x.MemberId != id))
            return "This member is the lead of a family. Make someone else the lead member on the family's page first.";
        return null;
    }

    private static readonly string[] StaffRoles = ["Admin", "Secretary", "Treasurer"];
    private const string NoLogin = "This member has no login yet. Create one before giving them a club office role.";

    /// <summary>The club office roles the member's login has.</summary>
    [HttpGet("{id:int}/roles"), Authorize(Roles = "Admin")]
    public async Task<ActionResult<StaffRolesDto>> GetRoles(int id)
    {
        var m = await db.Members.AsNoTracking().FirstOrDefaultAsync(x => x.MemberId == id);
        if (m is null) return NotFound();
        var user = m.IdentityUserId is null ? null : await users.FindByIdAsync(m.IdentityUserId);
        if (user is null) return Problem(NoLogin, statusCode: 409);
        return await RolesOfAsync(user);
    }

    /// <summary>
    /// Sets the member's club office roles; they keep the Member role whatever is chosen. Admins cannot take the Admin role
    /// from themselves, so there is always one left. Someone signed in gets the change within a minute (see Program.cs).
    /// </summary>
    [HttpPut("{id:int}/roles"), Authorize(Roles = "Admin")]
    public async Task<ActionResult<StaffRolesDto>> SetRoles(int id, StaffRolesInput input)
    {
        var wanted = input.Roles.Distinct().ToList();
        if (wanted.Except(StaffRoles).Any()) return Problem("Choose from Admin, Secretary and Treasurer.", statusCode: 400);

        return await Transactions.RunAsync<ActionResult<StaffRolesDto>>(db, async tx =>
        {
            var m = await db.Members.FirstOrDefaultAsync(x => x.MemberId == id);
            if (m is null) return NotFound();
            var user = m.IdentityUserId is null ? null : await users.FindByIdAsync(m.IdentityUserId);
            if (user is null) return Problem(NoLogin, statusCode: 409);
            if (user.Id == users.GetUserId(User) && !wanted.Contains("Admin"))
                return Problem("You cannot take the Admin role from yourself. Ask another Admin to do it.", statusCode: 409);

            var held = await users.GetRolesAsync(user);
            var add = wanted.Append("Member").Except(held).ToList();
            var remove = held.Intersect(StaffRoles).Except(wanted).ToList();
            foreach (var change in new[] { (Roles: add, Adding: true), (Roles: remove, Adding: false) })
            {
                if (change.Roles.Count == 0) continue;
                var result = change.Adding ? await users.AddToRolesAsync(user, change.Roles) : await users.RemoveFromRolesAsync(user, change.Roles);
                if (!result.Succeeded) return Problem(string.Join(" ", result.Errors.Select(e => e.Description)), statusCode: 409);
            }
            await tx.CommitAsync();
            log.LogInformation("Login {AdminId} changed the roles of member {MemberId}: added [{Added}], removed [{Removed}]",
                users.GetUserId(User), id, string.Join(", ", add), string.Join(", ", remove));
            return await RolesOfAsync(user);
        });
    }

    private async Task<StaffRolesDto> RolesOfAsync(IdentityUser user) =>
        new((await users.GetRolesAsync(user)).Intersect(StaffRoles).Order().ToList(), user.Id == users.GetUserId(User));

    private static string TemporaryPassword()
    {
        const string lower = "abcdefghijkmnpqrstuvwxyz", upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", digits = "23456789", symbols = "!@#$%*?";
        static char Pick(string s) => s[RandomNumberGenerator.GetInt32(s.Length)];
        var chars = new List<char> { Pick(lower), Pick(upper), Pick(digits), Pick(symbols) };
        while (chars.Count < 14) chars.Add(Pick(lower + upper + digits + symbols));
        for (var i = chars.Count - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }
        return new string(chars.ToArray());
    }

    /// <summary>
    /// Sets where the member lives. A member of a family always lives where the family lives,
    /// so a change moves every family member; to move one person alone, take them out of the family first.
    /// </summary>
    private async Task<ObjectResult?> ApplyAddressAsync(Member m, MemberInput i)
    {
        Address? target;
        if (i.NewAddress is { } na)
        {
            target = new Address();
            AddressQueries.Apply(target, na);
            db.Addresses.Add(target);
        }
        else if (i.AddressId is int id)
        {
            target = await db.Addresses.FindAsync(id);
            if (target is null) return Problem("That address no longer exists. Search again.", statusCode: 400);
        }
        else
        {
            if (m.AddressId is null) return null;
            if (m.HouseholdId is not null)
                return Problem("Family members share the family's address. Remove them from the family first, or choose a different address.", statusCode: 400);
            m.Address = null; m.AddressId = null;
            return null;
        }

        m.Address = target;
        if (m.HouseholdId is int familyId)
            foreach (var other in await db.Members.Where(x => x.HouseholdId == familyId && x.MemberId != m.MemberId).ToListAsync())
                other.Address = target;
        return null;
    }

    private static void Apply(Member m, MemberInput i)
    {
        m.FirstName = i.FirstName.Trim(); m.LastName = i.LastName.Trim();
        m.Email = i.Email; m.Phone = i.Phone; m.DateOfBirth = i.DateOfBirth; m.Gender = i.Gender;
        if (i.JoinedOn is not null) m.JoinedOn = i.JoinedOn.Value;
        m.Status = i.Status;
        m.EmergencyContactName = i.EmergencyContactName; m.EmergencyContactPhone = i.EmergencyContactPhone;
        m.MedicalNotes = i.MedicalNotes;
        m.InFullTimeEducation = i.InFullTimeEducation;
    }

    private static MemberDetail ToDetail(Member m, AddressDto? address) => new(m.MemberId, m.FirstName, m.LastName, m.Email, m.Phone,
        m.DateOfBirth, m.JoinedOn, m.Status, m.EmergencyContactName, m.EmergencyContactPhone, m.MedicalNotes,
        Convert.ToBase64String(m.RowVersion), m.HouseholdId, m.Household?.Name, address, m.IdentityUserId != null, m.Gender,
        m.IsHonorary, m.IsToddbrook, m.InFullTimeEducation);
}
