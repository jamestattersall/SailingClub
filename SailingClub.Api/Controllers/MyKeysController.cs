using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// A member's club keys: see them, and order one (an active member, at any time). The deposit is invoiced at once, to the
/// family's lead member, and the key is handed over once it is paid. Under /api/me so an Admin or Secretary acting for the
/// member can use it too (ActingMember).
/// </summary>
[ApiController, Route("api/me/keys"), Authorize]
public class MyKeysController(ClubDbContext db, UserManager<IdentityUser> users) : ControllerBase
{
    private Task<Member?> CurrentAsync() => ActingMember.ResolveAsync(db, users, User, Request);

    private ObjectResult NotLinked() =>
        Problem("Your login is not linked to a member record. Fill in the membership application first.", statusCode: 403);

    [HttpGet]
    public async Task<ActionResult<MyKeys>> List()
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        return await BuildAsync(m);
    }

    [HttpPost]
    public async Task<ActionResult<MyKeys>> Order()
    {
        var m = await CurrentAsync();
        if (m is null) return NotLinked();
        var today = Joining.Today;
        if (!await ClubKeys.CanOrderAsync(db, m, today))
            return Problem("Keys can be ordered once your membership for this season is paid.", statusCode: 409);

        var deposit = await ClubKeys.DepositAsync(db);
        var key = ClubKeys.Order(db, m, deposit, today);
        // Its own invoice (not tied to a season), billed to whoever pays for the member.
        var payer = await BoatCharges.PayerAsync(db, m);
        var line = new InvoiceLine { Description = ClubKeys.Describe(m), Amount = deposit };
        var invoice = new Invoice
        {
            MemberId = payer.MemberId, IssuedOn = today, DueOn = today.AddDays(30),
            Status = deposit > 0 ? InvoiceStatus.Issued : InvoiceStatus.Paid, Lines = [line]
        };
        db.Invoices.Add(invoice);
        key.InvoiceLine = line;
        await db.SaveChangesAsync();
        return await BuildAsync(m);
    }

    private async Task<MyKeys> BuildAsync(Member m)
    {
        var keys = await db.KeyRequests.AsNoTracking().Where(k => k.MemberId == m.MemberId)
            .OrderByDescending(k => k.OrderedOn).ThenByDescending(k => k.KeyRequestId)
            .Select(k => new
            {
                k.KeyRequestId, k.Deposit, k.Status, k.OrderedOn, k.KeyNumber, k.HandedOverOn, k.ReturnedOn, k.RefundedOn,
                InvoiceId = k.InvoiceLine == null ? (int?)null : k.InvoiceLine.InvoiceId,
                InvoiceStatus = db.Invoices.Where(i => k.InvoiceLine != null && i.InvoiceId == k.InvoiceLine.InvoiceId)
                    .Select(i => (InvoiceStatus?)i.Status).FirstOrDefault()
            }).ToListAsync();
        var holder = $"{m.FirstName} {m.LastName}";
        var canOrder = await ClubKeys.CanOrderAsync(db, m, Joining.Today);
        return new MyKeys(await ClubKeys.DepositAsync(db), canOrder,
            canOrder ? null : "Keys can be ordered once your membership for this season is paid.",
            keys.Select(k => new KeyView(k.KeyRequestId, holder, k.Deposit, k.Status, ClubKeys.PaymentOf(k.InvoiceId, k.InvoiceStatus),
                k.InvoiceId, k.OrderedOn, k.KeyNumber, k.HandedOverOn, k.ReturnedOn, k.RefundedOn)).ToList());
    }
}
