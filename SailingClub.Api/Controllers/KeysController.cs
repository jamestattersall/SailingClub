using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The office Keys page: every key ordered, the deposit for new orders, and the steps of a key's life. Hand over (once the
/// deposit is paid), record its return, then refund the deposit: through GoCardless when it was paid that way, otherwise
/// by hand (recorded here). An order not yet handed over can be cancelled: unpaid, its deposit comes off the invoice;
/// paid, it is treated as returned so the deposit can be refunded. Refunds never change invoices.
/// </summary>
[ApiController, Route("api/keys"), Authorize(Roles = "Admin,Treasurer")]
public class KeysController(ClubDbContext db, GoCardlessService gocardless) : ControllerBase
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>All keys, or (open = true) only those still needing something: ordered, handed over, or returned and not refunded.</summary>
    [HttpGet]
    public async Task<List<KeyRow>> List(bool open = true)
    {
        var q = db.KeyRequests.AsNoTracking().Include(k => k.Member).Include(k => k.InvoiceLine).AsQueryable();
        if (open) q = q.Where(k => k.Status == KeyStatus.Ordered || k.Status == KeyStatus.HandedOver || k.Status == KeyStatus.Returned);
        var keys = await q.OrderBy(k => k.Status).ThenBy(k => k.OrderedOn).ThenBy(k => k.KeyRequestId).ToListAsync();
        return await RowsAsync(keys);
    }

    [HttpGet("settings")]
    public async Task<KeySettings> Settings() => new(await ClubKeys.DepositAsync(db));

    /// <summary>The deposit for keys ordered from now on. Keys already ordered keep the deposit they were charged.</summary>
    [HttpPut("settings"), Authorize(Roles = "Admin")]
    public async Task<KeySettings> SaveSettings(KeySettingsInput input)
    {
        var settings = await db.ClubSettings.FirstOrDefaultAsync();
        if (settings is null) db.ClubSettings.Add(settings = new ClubSettings());
        settings.KeyDeposit = Math.Round(input.KeyDeposit, 2);
        await db.SaveChangesAsync();
        return new(settings.KeyDeposit);
    }

    [HttpPost("{id:int}/hand-over")]
    public async Task<ActionResult<KeyRow>> HandOver(int id, HandOverKeyInput input)
    {
        var key = await LoadAsync(id);
        if (key is null) return NotFound();
        if (key.Status != KeyStatus.Ordered) return Problem($"This key is {Describe(key.Status)}, so it cannot be handed over.", statusCode: 409);
        if (await PaymentAsync(key) != KeyPayment.Paid)
            return Problem("The deposit for this key has not been paid yet. Record the payment on the invoice first.", statusCode: 409);
        if (input.On is { } on && on > Today) return Problem("The hand-over date cannot be in the future.", statusCode: 400);

        key.Status = KeyStatus.HandedOver;
        key.KeyNumber = string.IsNullOrWhiteSpace(input.KeyNumber) ? null : input.KeyNumber.Trim();
        key.HandedOverOn = input.On ?? Today;
        await db.SaveChangesAsync();
        return await RowAsync(key);
    }

    [HttpPost("{id:int}/return")]
    public async Task<ActionResult<KeyRow>> Return(int id, ReturnKeyInput input)
    {
        var key = await LoadAsync(id);
        if (key is null) return NotFound();
        if (key.Status != KeyStatus.HandedOver) return Problem($"This key is {Describe(key.Status)}, so its return cannot be recorded.", statusCode: 409);
        if (input.On is { } on && (on > Today || on < key.HandedOverOn))
            return Problem("The return date must be between the hand-over date and today.", statusCode: 400);

        key.Status = KeyStatus.Returned;
        key.ReturnedOn = input.On ?? Today;
        await db.SaveChangesAsync();
        return await RowAsync(key);
    }

    /// <summary>
    /// Cancels an order not yet handed over. Unpaid: the deposit line comes off its invoice (the invoice is voided if that
    /// was all it billed) and the key is Cancelled. Paid: the key is treated as returned, so its deposit can be refunded.
    /// </summary>
    [HttpPost("{id:int}/cancel")]
    public async Task<ActionResult<KeyRow>> Cancel(int id)
    {
        var key = await LoadAsync(id);
        if (key is null) return NotFound();
        if (key.Status != KeyStatus.Ordered) return Problem($"This key is {Describe(key.Status)}, so the order cannot be cancelled.", statusCode: 409);

        if (key.InvoiceLine is null) { key.Status = KeyStatus.Cancelled; await db.SaveChangesAsync(); return await RowAsync(key); }

        var invoice = await db.Invoices.Include(i => i.Lines).Include(i => i.Payments).Include(i => i.Member)
            .FirstAsync(i => i.InvoiceId == key.InvoiceLine.InvoiceId);
        if (invoice.Status == InvoiceStatus.Void) { key.Status = KeyStatus.Cancelled; await db.SaveChangesAsync(); return await RowAsync(key); }
        if (invoice.Status == InvoiceStatus.Paid)
        {
            key.Status = KeyStatus.Returned;
            key.ReturnedOn = Today;
            key.Notes = "Order cancelled before the key was handed over.";
            await db.SaveChangesAsync();
            return await RowAsync(key);
        }

        if (await InvoiceRules.OnlinePaymentInFlightAsync(db, invoice.InvoiceId)) return Problem(InvoiceRules.InFlightMessage, statusCode: 409);
        var line = invoice.Lines.First(l => l.InvoiceLineId == key.InvoiceLineId);
        if (invoice.Total - line.Amount < invoice.Paid)
            return Problem("Part of this invoice is paid, and taking the deposit off would leave it overpaid. Record the key as handed over and returned, then refund it, instead.", statusCode: 409);

        key.InvoiceLine = null; key.InvoiceLineId = null;
        key.Status = KeyStatus.Cancelled;
        invoice.Lines.Remove(line);
        db.InvoiceLines.Remove(line);
        if (invoice.Lines.Count == 0 && invoice.Payments.Count == 0)
        {
            invoice.Status = InvoiceStatus.Void;
            invoice.VoidReason = "Key order cancelled";
            invoice.VoidedOn = Today;
        }
        else
        {
            InvoiceRules.Refresh(invoice);
            await InvoiceRules.ActivateIfPaidAsync(db, invoice);   // the deposit may have been all that was left to pay
        }
        await db.SaveChangesAsync();
        return await RowAsync(key);
    }

    /// <summary>Refunds a returned key's deposit through GoCardless, from the GoCardless payment that paid its invoice.</summary>
    [HttpPost("{id:int}/refund-online")]
    public async Task<ActionResult<KeyRow>> RefundOnline(int id)
    {
        var key = await LoadAsync(id);
        if (key is null) return NotFound();
        if (key.Status != KeyStatus.Returned) return Problem($"This key is {Describe(key.Status)}. Record its return before refunding the deposit.", statusCode: 409);
        if (!gocardless.IsConfigured) return Problem("GoCardless is not set up, so record the refund by hand instead.", statusCode: 409);
        var payment = await GoCardlessPaymentAsync(key);
        if (payment is null) return Problem("This deposit was not paid through GoCardless, so record the refund by hand instead.", statusCode: 409);

        string refundId;
        try { refundId = await gocardless.RefundAsync(payment.ExternalId!, key.Deposit, key); }
        catch (Exception ex) when (GoCardlessService.IsGoCardlessFailure(ex) || ex is InvalidOperationException)
        {
            await db.SaveChangesAsync();   // keep the attempt count
            return Problem($"GoCardless did not refund the deposit: {ex.Message} Check that refunds are switched on in the GoCardless dashboard, or record the refund by hand.", statusCode: 502);
        }
        key.Status = KeyStatus.Refunded;
        key.RefundedOn = Today;
        key.RefundMethod = PaymentMethod.GoCardless;
        key.RefundReference = refundId;
        key.GoCardlessRefundId = refundId;
        key.Notes = null;
        await db.SaveChangesAsync();
        return await RowAsync(key);
    }

    /// <summary>Records a deposit paid back outside the app (bank transfer, cash or cheque).</summary>
    [HttpPost("{id:int}/refund")]
    public async Task<ActionResult<KeyRow>> Refund(int id, ManualRefundInput input)
    {
        var key = await LoadAsync(id);
        if (key is null) return NotFound();
        if (key.Status != KeyStatus.Returned) return Problem($"This key is {Describe(key.Status)}. Record its return before refunding the deposit.", statusCode: 409);
        if (input.Method == PaymentMethod.GoCardless) return Problem("Use Refund through GoCardless for a GoCardless refund.", statusCode: 400);
        if (input.On is { } on && on > Today) return Problem("The refund date cannot be in the future.", statusCode: 400);

        key.Status = KeyStatus.Refunded;
        key.RefundedOn = input.On ?? Today;
        key.RefundMethod = input.Method;
        key.RefundReference = string.IsNullOrWhiteSpace(input.Reference) ? null : input.Reference.Trim();
        key.Notes = null;
        await db.SaveChangesAsync();
        return await RowAsync(key);
    }

    private Task<KeyRequest?> LoadAsync(int id) =>
        db.KeyRequests.Include(k => k.Member).Include(k => k.InvoiceLine).FirstOrDefaultAsync(k => k.KeyRequestId == id);

    private static string Describe(KeyStatus s) => s switch
    {
        KeyStatus.Ordered => "ordered",
        KeyStatus.HandedOver => "handed over",
        KeyStatus.Returned => "returned",
        KeyStatus.Refunded => "refunded",
        _ => "cancelled"
    };

    private async Task<KeyPayment> PaymentAsync(KeyRequest key)
    {
        if (key.InvoiceLine is null) return KeyPayment.NotInvoiced;
        var status = await db.Invoices.Where(i => i.InvoiceId == key.InvoiceLine.InvoiceId).Select(i => (InvoiceStatus?)i.Status).FirstOrDefaultAsync();
        return ClubKeys.PaymentOf(key.InvoiceLine.InvoiceId, status);
    }

    /// <summary>The GoCardless payment on the key's invoice big enough to refund the deposit from, if there is one.</summary>
    private async Task<Payment?> GoCardlessPaymentAsync(KeyRequest key) => key.InvoiceLine is null ? null :
        await db.Payments.AsNoTracking()
            .Where(p => p.InvoiceId == key.InvoiceLine.InvoiceId && p.Method == PaymentMethod.GoCardless && p.ExternalId != null && p.Amount >= key.Deposit)
            .OrderByDescending(p => p.Amount).FirstOrDefaultAsync();

    private async Task<KeyRow> RowAsync(KeyRequest key) => (await RowsAsync([key]))[0];

    private async Task<List<KeyRow>> RowsAsync(List<KeyRequest> keys)
    {
        var invoiceIds = keys.Where(k => k.InvoiceLine is not null).Select(k => k.InvoiceLine!.InvoiceId).Distinct().ToList();
        var invoices = await db.Invoices.AsNoTracking().Where(i => invoiceIds.Contains(i.InvoiceId))
            .Select(i => new { i.InvoiceId, i.Status, i.Member.FirstName, i.Member.LastName }).ToDictionaryAsync(i => i.InvoiceId);
        var online = gocardless.IsConfigured
            ? (await db.Payments.AsNoTracking()
                .Where(p => invoiceIds.Contains(p.InvoiceId) && p.Method == PaymentMethod.GoCardless && p.ExternalId != null)
                .Select(p => new { p.InvoiceId, p.Amount }).ToListAsync())
                .GroupBy(p => p.InvoiceId).ToDictionary(g => g.Key, g => g.Max(p => p.Amount))
            : [];

        return keys.Select(k =>
        {
            var invoiceId = k.InvoiceLine?.InvoiceId;
            var inv = invoiceId is int iid ? invoices.GetValueOrDefault(iid) : null;
            var payment = ClubKeys.PaymentOf(invoiceId, inv?.Status);
            var canRefundOnline = k.Status == KeyStatus.Returned && invoiceId is int pid && online.TryGetValue(pid, out var largest) && largest >= k.Deposit;
            return new KeyRow(k.KeyRequestId, k.MemberId, $"{k.Member.LastName}, {k.Member.FirstName}",
                inv is null ? null : $"{inv.LastName}, {inv.FirstName}", k.Deposit, k.Status, payment, invoiceId, k.OrderedOn,
                k.KeyNumber, k.HandedOverOn, k.ReturnedOn, k.RefundedOn, k.RefundMethod, k.RefundReference, k.Notes, canRefundOnline);
        }).ToList();
    }
}
