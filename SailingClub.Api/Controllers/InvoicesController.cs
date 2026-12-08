using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

[ApiController, Route("api/invoices"), Authorize(Roles = "Admin,Treasurer")]
public class InvoicesController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<PagedResult<InvoiceListItem>> List(InvoiceStatus? status, bool overdue = false, int page = 1, int pageSize = 25)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 100);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var q = db.Invoices.AsNoTracking().AsQueryable();
        if (status is not null) q = q.Where(i => i.Status == status);
        if (overdue) q = q.Where(i => i.DueOn < today && (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartPaid));
        var total = await q.CountAsync();
        var items = await q.OrderBy(i => i.DueOn).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(i => new { i, T = i.Lines.Sum(l => l.Amount), P = i.Payments.Sum(p => p.Amount) })
            .Select(x => new InvoiceListItem(x.i.InvoiceId, x.i.Member.LastName + ", " + x.i.Member.FirstName,
                x.i.IssuedOn, x.i.DueOn, x.i.Status, x.T, x.P, x.T - x.P))
            .ToListAsync();
        return new(items, total, page, pageSize);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<InvoiceDetail>> Get(int id)
    {
        var i = await db.Invoices.AsNoTracking().Include(x => x.Member).Include(x => x.Lines).Include(x => x.Payments)
            .FirstOrDefaultAsync(x => x.InvoiceId == id);
        if (i is null) return NotFound();
        return InvoiceRules.ToDetail(i) with { OnlinePaymentPending = await InvoiceRules.OnlinePaymentInFlightAsync(db, id) };
    }

    [HttpPost("{id:int}/payments")]
    public async Task<ActionResult<InvoiceDetail>> AddPayment(int id, PaymentInput input)
    {
        var i = await LoadAsync(id);
        if (i is null) return NotFound();
        if (input.Method == PaymentMethod.GoCardless)
            return Problem("GoCardless payments are recorded automatically when the money arrives.", statusCode: 400);
        if (await InvoiceRules.OnlinePaymentInFlightAsync(db, id)) return Problem(InvoiceRules.InFlightMessage, statusCode: 409);
        if (i.Status is InvoiceStatus.Void or InvoiceStatus.Draft or InvoiceStatus.Paid)
            return Problem($"A {i.Status} invoice cannot take payments.", statusCode: 409);
        if (input.Amount > i.Balance)
            return Problem($"Payment is more than the balance of £{i.Balance:0.00}.", statusCode: 400);

        i.Payments.Add(new Payment { PaidOn = input.PaidOn, Amount = input.Amount, Method = input.Method, Reference = input.Reference });
        InvoiceRules.Refresh(i);
        await InvoiceRules.ActivateIfPaidAsync(db, i);
        await db.SaveChangesAsync();
        return InvoiceRules.ToDetail(i);
    }

    /// <summary>
    /// Cancels an invoice nobody has paid. Its Pending memberships are removed (so those members appear in the next
    /// renewals preview) and any boat storage charges on it are cleared (so the boats are billed again next time). Keys
    /// ordered on it and not yet handed over are cancelled. The invoice stays on record as Void.
    /// </summary>
    [HttpPost("{id:int}/void")]
    public async Task<ActionResult<InvoiceDetail>> Void(int id, VoidInvoiceInput input)
    {
        var i = await LoadAsync(id);
        if (i is null) return NotFound();
        if (await InvoiceRules.OnlinePaymentInFlightAsync(db, id)) return Problem(InvoiceRules.InFlightMessage, statusCode: 409);
        if (i.Status == InvoiceStatus.Void) return Problem("This invoice is already void.", statusCode: 409);
        if (i.Payments.Count > 0)
            return Problem("This invoice has payments recorded, so it cannot be voided.", statusCode: 409);

        db.Memberships.RemoveRange(await db.Memberships.Where(m => m.InvoiceId == id && m.Status == MembershipStatus.Pending).ToListAsync());
        var lineIds = i.Lines.Select(l => l.InvoiceLineId).ToList();
        db.BoatStorageCharges.RemoveRange(await db.BoatStorageCharges.Where(c => lineIds.Contains(c.InvoiceLineId)).ToListAsync());
        await ClubKeys.CancelForVoidedInvoiceAsync(db, lineIds);   // keys ordered on it were never paid for

        i.Status = InvoiceStatus.Void;
        i.VoidReason = input.Reason.Trim();
        i.VoidedOn = DateOnly.FromDateTime(DateTime.Today);
        await db.SaveChangesAsync();
        return InvoiceRules.ToDetail(i);
    }

    /// <summary>Takes a discount category off the invoice as a negative line. One discount per invoice.</summary>
    [HttpPost("{id:int}/discounts")]
    public async Task<ActionResult<InvoiceDetail>> ApplyDiscount(int id, ApplyDiscountRequest request)
    {
        var i = await LoadAsync(id);
        if (i is null) return NotFound();
        if (await InvoiceRules.OnlinePaymentInFlightAsync(db, id)) return Problem(InvoiceRules.InFlightMessage, statusCode: 409);
        if (i.Status is not (InvoiceStatus.Issued or InvoiceStatus.PartPaid))
            return Problem($"A {i.Status} invoice cannot take a discount.", statusCode: 409);
        if (i.Lines.Any(l => l.Amount < 0))
            return Problem("This invoice already has a discount. Remove it first.", statusCode: 409);

        var discount = await db.DiscountCategories.FindAsync(request.DiscountCategoryId);
        if (discount is null || !discount.IsActive) return Problem("Choose an available discount.", statusCode: 400);

        // Key deposits are refundable and donations are gifts, so a discount never reduces either.
        var amount = DiscountRules.Compute(discount, i.Total - await ClubKeys.DepositsOnAsync(db, i) - await Donations.OnInvoiceAsync(db, i));
        if (amount <= 0) return Problem("That discount would not reduce this invoice.", statusCode: 400);
        if (i.Total - amount < i.Paid)
            return Problem("That discount is bigger than what is still owed, because part of the invoice is already paid.", statusCode: 400);

        i.Lines.Add(new InvoiceLine { Description = DiscountRules.Describe(discount), Amount = -amount });
        InvoiceRules.Refresh(i);
        await InvoiceRules.ActivateIfPaidAsync(db, i);
        await db.SaveChangesAsync();
        return InvoiceRules.ToDetail(i);
    }

    [HttpDelete("{id:int}/discounts")]
    public async Task<ActionResult<InvoiceDetail>> RemoveDiscount(int id)
    {
        var i = await LoadAsync(id);
        if (i is null) return NotFound();
        if (await InvoiceRules.OnlinePaymentInFlightAsync(db, id)) return Problem(InvoiceRules.InFlightMessage, statusCode: 409);
        if (i.Status is not (InvoiceStatus.Issued or InvoiceStatus.PartPaid))
            return Problem($"A discount cannot be removed from a {i.Status} invoice.", statusCode: 409);
        var discountLines = i.Lines.Where(l => l.Amount < 0).ToList();
        if (discountLines.Count == 0) return Problem("This invoice has no discount.", statusCode: 409);

        foreach (var l in discountLines) { i.Lines.Remove(l); db.InvoiceLines.Remove(l); }
        InvoiceRules.Refresh(i);
        await db.SaveChangesAsync();
        return InvoiceRules.ToDetail(i);
    }

    private Task<Invoice?> LoadAsync(int id) =>
        db.Invoices.Include(x => x.Member).Include(x => x.Lines).Include(x => x.Payments).FirstOrDefaultAsync(x => x.InvoiceId == id);
}
