using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

public static class InvoiceRules
{
    /// <summary>Sets the status from the money: nothing owed is Paid, something paid is PartPaid, otherwise Issued.</summary>
    public static void Refresh(Invoice i)
    {
        if (i.Status is InvoiceStatus.Void or InvoiceStatus.Draft) return;
        i.Status = i.Balance <= 0 ? InvoiceStatus.Paid : i.Paid > 0 ? InvoiceStatus.PartPaid : InvoiceStatus.Issued;
    }

    /// <summary>A membership is Pending until its invoice is paid in full.</summary>
    public static async Task ActivateIfPaidAsync(ClubDbContext db, Invoice i)
    {
        if (i.Status != InvoiceStatus.Paid) return;
        foreach (var m in await db.Memberships.Where(x => x.InvoiceId == i.InvoiceId && x.Status == MembershipStatus.Pending).ToListAsync())
            m.Status = MembershipStatus.Active;
    }

    /// <summary>
    /// The opposite of <see cref="ActivateIfPaidAsync"/>: once an invoice is no longer paid in full (a payment was reversed),
    /// its Active memberships go back to Pending.
    /// </summary>
    public static async Task DeactivateIfUnpaidAsync(ClubDbContext db, Invoice i)
    {
        if (i.Status is InvoiceStatus.Paid or InvoiceStatus.Void) return;
        foreach (var m in await db.Memberships.Where(x => x.InvoiceId == i.InvoiceId && x.Status == MembershipStatus.Active).ToListAsync())
            m.Status = MembershipStatus.Pending;
    }

    /// <summary>How long a member has to finish on the GoCardless pages before that attempt stops blocking a new one.</summary>
    public static readonly TimeSpan OnlineStartWindow = TimeSpan.FromHours(1);

    /// <summary>
    /// True while money may be on its way through GoCardless. Payments, discounts and voiding wait until it lands or fails,
    /// so the invoice cannot end up paid twice or discounted below what was collected.
    /// </summary>
    public static Task<bool> OnlinePaymentInFlightAsync(ClubDbContext db, int invoiceId)
    {
        var since = DateTime.UtcNow - OnlineStartWindow;
        return db.GoCardlessPayments.AnyAsync(p => p.InvoiceId == invoiceId &&
            (p.Status == GoCardlessPaymentStatus.Submitted || (p.Status == GoCardlessPaymentStatus.Started && p.CreatedAt > since)));
    }

    public const string InFlightMessage =
        "An online payment for this invoice is in progress. Wait until it is collected or fails, then try again.";

    public static InvoiceDetail ToDetail(Invoice i) => new(i.InvoiceId, $"{i.Member.LastName}, {i.Member.FirstName}",
        i.IssuedOn, i.DueOn, i.Status, i.Total, i.Paid, i.Balance,
        i.Lines.Select(l => new LineDto(l.Description, l.Amount)).ToList(),
        i.Payments.OrderBy(p => p.PaidOn).Select(p => new PaymentDto(p.PaymentId, p.PaidOn, p.Amount, p.Method, p.Reference)).ToList(),
        i.VoidReason);
}
