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

    public static InvoiceDetail ToDetail(Invoice i) => new(i.InvoiceId, $"{i.Member.LastName}, {i.Member.FirstName}",
        i.IssuedOn, i.DueOn, i.Status, i.Total, i.Paid, i.Balance,
        i.Lines.Select(l => new LineDto(l.Description, l.Amount)).ToList(),
        i.Payments.OrderBy(p => p.PaidOn).Select(p => new PaymentDto(p.PaymentId, p.PaidOn, p.Amount, p.Method, p.Reference)).ToList(),
        i.VoidReason);
}
