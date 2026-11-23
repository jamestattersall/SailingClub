using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>Families. A family membership covers several members at one address; the lead member is invoiced for all of them.</summary>
[ApiController, Route("api/households"), Authorize(Roles = "Admin,Secretary")]
public class HouseholdsController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<PagedResult<HouseholdListItem>> List(string? search, int page = 1, int pageSize = 25)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var q = db.Households.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim();
            q = q.Where(h => h.Name.Contains(s)
                || h.Members.Any(m => m.Address != null && m.Address.Postcode != null && m.Address.Postcode.Contains(s)));
        }
        var total = await q.CountAsync();
        var rows = await q.OrderBy(h => h.Name).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(h => new { h.HouseholdId, h.Name, Count = h.Members.Count })
            .ToListAsync();

        // A family's address is its lead member's (members share one address; see AddressMismatch on the detail).
        var ids = rows.Select(r => (int?)r.HouseholdId).ToList();
        var addressRows = await db.Members.AsNoTracking()
            .Where(m => ids.Contains(m.HouseholdId) && m.AddressId != null)
            .OrderByDescending(m => m.IsBillingContact)
            .Select(m => new { m.HouseholdId, m.Address!.Line1, m.Address.Line2, m.Address.City, m.Address.Postcode })
            .ToListAsync();
        var byFamily = addressRows.GroupBy(a => a.HouseholdId!.Value).ToDictionary(g => g.Key, g => g.First());

        var items = rows.Select(r => new HouseholdListItem(r.HouseholdId, r.Name,
            byFamily.TryGetValue(r.HouseholdId, out var a) ? AddressQueries.Format(a.Line1, a.Line2, a.City, a.Postcode) : null,
            r.Count)).ToList();
        return new(items, total, page, pageSize);
    }

    [HttpGet("{id:int}")]
    public Task<ActionResult<HouseholdDetail>> Get(int id) => Detail(id);

    [HttpPost]
    public async Task<ActionResult<HouseholdDetail>> Create(HouseholdInput input)
    {
        var h = new Household { Name = input.Name.Trim() };
        db.Households.Add(h);
        await db.SaveChangesAsync();
        return CreatedAtAction(nameof(Get), new { id = h.HouseholdId }, await LoadAsync(h.HouseholdId));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<HouseholdDetail>> Update(int id, HouseholdInput input)
    {
        var h = await db.Households.FindAsync(id);
        if (h is null) return NotFound();
        h.Name = input.Name.Trim();
        await db.SaveChangesAsync();
        return await Detail(id);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id)
    {
        var h = await db.Households.FindAsync(id);
        if (h is null) return NotFound();
        if (await db.Members.AnyAsync(m => m.HouseholdId == id))
            return Problem("Remove all members from this family before deleting it.", statusCode: 409);
        db.Households.Remove(h);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Sets the family's address for every member. If all members already share one address it is corrected in place
    /// (so anyone else living there sees the change too); otherwise a new address is created and everyone moves to it.
    /// </summary>
    [HttpPut("{id:int}/address")]
    public async Task<ActionResult<HouseholdDetail>> SetAddress(int id, AddressInput input)
    {
        if (!await db.Households.AnyAsync(h => h.HouseholdId == id)) return NotFound();
        var members = await db.Members.Where(m => m.HouseholdId == id).ToListAsync();
        if (members.Count == 0) return Problem("Add members to the family before setting its address.", statusCode: 409);

        var shared = members.Select(m => m.AddressId).Distinct().ToList();
        if (shared.Count == 1 && shared[0] is int existingId)
        {
            var a = await db.Addresses.FindAsync(existingId);
            AddressQueries.Apply(a!, input);
        }
        else
        {
            var a = new Address();
            AddressQueries.Apply(a, input);
            db.Addresses.Add(a);
            foreach (var m in members) m.Address = a;
        }
        await db.SaveChangesAsync();
        await AddressQueries.PruneAsync(db);
        return await Detail(id);
    }

    [HttpPost("{id:int}/members")]
    public async Task<ActionResult<HouseholdDetail>> AddMember(int id, AddMemberRequest request)
    {
        if (!await db.Households.AnyAsync(h => h.HouseholdId == id)) return NotFound();
        var m = await db.Members.FindAsync(request.MemberId);
        if (m is null) return Problem("Member not found.", statusCode: 404);
        if (m.HouseholdId == id) return await Detail(id);
        if (m.HouseholdId is not null)
            return Problem("That member already belongs to another family. Remove them from it first.", statusCode: 409);

        var current = await db.Members.Where(x => x.HouseholdId == id).ToListAsync();
        var familyAddresses = current.Where(x => x.AddressId != null).Select(x => x.AddressId).Distinct().ToList();
        if (familyAddresses.Count > 1)
            return Problem("This family's members have different addresses. Set one address for the family first.", statusCode: 409);

        // Everyone in a family lives at the same address.
        int? target = familyAddresses.Count == 1 ? familyAddresses[0] : m.AddressId;
        if (m.AddressId is not null && target is not null && m.AddressId != target && !request.MoveToFamilyAddress)
            return Problem($"{m.FirstName} {m.LastName} lives at a different address from this family.", statusCode: 409);

        if (target is not null)
        {
            m.AddressId = target;
            foreach (var x in current) x.AddressId = target; // fills in any member who had no address
        }
        var hasLead = current.Any(x => x.IsBillingContact);
        m.HouseholdId = id;
        m.IsBillingContact = !hasLead; // the first member becomes the lead member
        await db.SaveChangesAsync();
        await AddressQueries.PruneAsync(db);
        return await Detail(id);
    }

    [HttpDelete("{id:int}/members/{memberId:int}")]
    public async Task<ActionResult<HouseholdDetail>> RemoveMember(int id, int memberId)
    {
        var m = await db.Members.FirstOrDefaultAsync(x => x.MemberId == memberId && x.HouseholdId == id);
        if (m is null) return NotFound();
        var wasLead = m.IsBillingContact;
        m.HouseholdId = null;
        m.IsBillingContact = false; // they keep the address they have now, and share it with the family
        if (wasLead)
        {
            // Hand the lead role to the oldest remaining active member.
            var next = await db.Members.Where(x => x.HouseholdId == id && x.MemberId != memberId)
                .OrderBy(x => x.Status).ThenBy(x => x.DateOfBirth == null).ThenBy(x => x.DateOfBirth)
                .FirstOrDefaultAsync();
            if (next is not null) next.IsBillingContact = true;
        }
        await db.SaveChangesAsync();
        return await Detail(id);
    }

    [HttpPut("{id:int}/billing-contact/{memberId:int}")]
    public async Task<ActionResult<HouseholdDetail>> SetLeadMember(int id, int memberId)
    {
        var members = await db.Members.Where(x => x.HouseholdId == id).ToListAsync();
        if (members.All(x => x.MemberId != memberId)) return NotFound();
        foreach (var x in members) x.IsBillingContact = x.MemberId == memberId;
        await db.SaveChangesAsync();
        return await Detail(id);
    }

    private async Task<ActionResult<HouseholdDetail>> Detail(int id)
    {
        var d = await LoadAsync(id);
        return d is null ? NotFound() : d;
    }

    private async Task<HouseholdDetail?> LoadAsync(int id)
    {
        var h = await db.Households.AsNoTracking().FirstOrDefaultAsync(x => x.HouseholdId == id);
        if (h is null) return null;
        var rows = await db.Members.AsNoTracking().Where(m => m.HouseholdId == id)
            .OrderBy(m => m.LastName).ThenBy(m => m.FirstName)
            .Select(m => new
            {
                m.MemberId, Name = m.FirstName + " " + m.LastName, m.Status, m.IsBillingContact, m.AddressId,
                Membership = m.Memberships.OrderByDescending(s => s.Season.StartsOn).Select(s => s.MembershipType.Name).FirstOrDefault()
            })
            .ToListAsync();
        var members = rows.Select(r => new HouseholdMemberDto(r.MemberId, r.Name, r.Status, r.IsBillingContact, r.Membership)).ToList();
        var lead = rows.FirstOrDefault(r => r.IsBillingContact && r.AddressId != null) ?? rows.FirstOrDefault(r => r.AddressId != null);
        var address = await AddressQueries.GetAsync(db, lead?.AddressId);
        var mismatch = rows.Select(r => r.AddressId).Distinct().Count() > 1;
        return new(h.HouseholdId, h.Name, address, mismatch, members);
    }
}
