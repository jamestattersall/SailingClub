using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// A member's donations: see them, and make one. Each donation made here is invoiced at once, to the donor themselves, with
/// Gift Aid if they declare they are a UK taxpayer. Under /api/me so an Admin or Secretary acting for the member can use it too
/// (ActingMember).
/// </summary>
[ApiController, Route("api/me/donations"), Authorize]
public class MyDonationsController(ClubDbContext db, UserManager<IdentityUser> users) : ControllerBase
{
    private Task<Member?> CurrentAsync() => ActingMember.ResolveAsync(db, users, User, Request);

    private ObjectResult NotLinked() =>
        Problem("Your login is not linked to a member record. Fill in the membership application first.", statusCode: 403);

    [HttpGet]
    public async Task<ActionResult<MyDonations>> List()
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        return await BuildAsync(m);
    }

    [HttpPost]
    public async Task<ActionResult<MyDonations>> Give(DonationInput input)
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        await db.Entry(m).Reference(x => x.Address).LoadAsync();
        var today = Joining.Today;
        var (donation, error) = Donations.Make(db, m, input.Amount, input.GiftAid, today);
        if (error is not null) return Problem(error, statusCode: 400);

        var line = new InvoiceLine { Description = Donations.Describe(donation!), Amount = donation!.Amount };
        db.Invoices.Add(new Invoice
        {
            MemberId = m.MemberId, IssuedOn = today, DueOn = today.AddDays(30), Status = InvoiceStatus.Issued, Lines = [line]
        });
        donation.InvoiceLine = line;
        await db.SaveChangesAsync();
        return await BuildAsync(m);
    }

    private async Task<MyDonations> BuildAsync(Member m)
    {
        var hasAddress = await db.Members.Where(x => x.MemberId == m.MemberId)
            .AnyAsync(x => x.Address != null && x.Address.Line1 != null && x.Address.Postcode != null);
        var rows = await db.Donations.AsNoTracking().Where(d => d.MemberId == m.MemberId)
            .OrderByDescending(d => d.MadeOn).ThenByDescending(d => d.DonationId)
            .Select(d => new
            {
                d.DonationId, d.Amount, d.MadeOn, d.GiftAid,
                InvoiceId = d.InvoiceLine == null ? (int?)null : d.InvoiceLine.InvoiceId,
                InvoiceStatus = db.Invoices.Where(i => d.InvoiceLine != null && i.InvoiceId == d.InvoiceLine.InvoiceId)
                    .Select(i => (InvoiceStatus?)i.Status).FirstOrDefault()
            }).ToListAsync();
        return new MyDonations(hasAddress, rows.Select(d => new DonationView(d.DonationId, d.Amount, d.MadeOn, d.GiftAid,
            ClubKeys.PaymentOf(d.InvoiceId, d.InvoiceStatus), d.InvoiceId)).ToList());
    }
}
