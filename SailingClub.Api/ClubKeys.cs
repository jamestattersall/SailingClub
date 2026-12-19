using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>
/// Club keys on deposit. A key is ordered when joining (the deposit goes on the joining invoice) or by an active member at
/// any time (a new invoice for the deposit, billed to the family's lead member). Admin/Treasurer hand it over once the
/// deposit is paid, record its return, and refund the deposit (KeysController). Invoices are never changed by a refund:
/// the refund is recorded on the key.
/// </summary>
public static class ClubKeys
{
    /// <summary>The deposit charged for a key ordered now.</summary>
    public static async Task<decimal> DepositAsync(ClubDbContext db) =>
        await db.ClubSettings.AsNoTracking().Select(s => (decimal?)s.KeyDeposit).FirstOrDefaultAsync() ?? ClubSettings.DefaultKeyDeposit;

    public static string Describe(Member holder) =>
        $"Club key deposit: {holder.FirstName} {holder.LastName} (refunded when the key is returned)";

    public static string Money(decimal amount) => "£" + amount.ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>A new order for a key. The deposit line is added when the member's invoice is issued. Not saved.</summary>
    public static KeyRequest Order(ClubDbContext db, Member holder, decimal deposit, DateOnly today)
    {
        var key = new KeyRequest { Member = holder, Deposit = deposit, Status = KeyStatus.Ordered, OrderedOn = today };
        db.KeyRequests.Add(key);
        return key;
    }

    /// <summary>
    /// Puts the deposit for each of the member's keys still waiting for an invoice (ordered when joining) on the invoice.
    /// Covers keys added in this same unit of work. Nothing is saved here.
    /// </summary>
    public static async Task AddWaitingDepositsAsync(ClubDbContext db, Member member, Invoice invoice)
    {
        if (db.Entry(member).State != EntityState.Added)
            await db.KeyRequests.Where(k => k.MemberId == member.MemberId && k.InvoiceLineId == null && k.Status == KeyStatus.Ordered).LoadAsync();
        foreach (var key in db.KeyRequests.Local.Where(k => k.Member == member && k.InvoiceLine == null && k.InvoiceLineId == null && k.Status == KeyStatus.Ordered))
        {
            var line = new InvoiceLine { Description = Describe(member), Amount = key.Deposit };
            invoice.Lines.Add(line);
            key.InvoiceLine = line;
        }
    }

    /// <summary>How much of the invoice is key deposits, which discounts never reduce.</summary>
    public static async Task<decimal> DepositsOnAsync(ClubDbContext db, Invoice invoice)
    {
        var lineIds = invoice.Lines.Select(l => l.InvoiceLineId).ToList();
        return await db.KeyRequests.Where(k => k.InvoiceLineId != null && lineIds.Contains(k.InvoiceLineId.Value)).SumAsync(k => (decimal?)k.Deposit) ?? 0m;
    }

    /// <summary>When an unpaid invoice is voided: keys whose deposit was on it are cancelled (they were never handed over).</summary>
    public static async Task CancelForVoidedInvoiceAsync(ClubDbContext db, IReadOnlyCollection<int> lineIds)
    {
        foreach (var key in await db.KeyRequests.Where(k => k.InvoiceLineId != null && lineIds.Contains(k.InvoiceLineId.Value)
                     && k.Status == KeyStatus.Ordered).ToListAsync())
            key.Status = KeyStatus.Cancelled;
    }

    /// <summary>Whether the deposit is paid, from its invoice (none yet while a new member waits for the boat park).</summary>
    public static KeyPayment PaymentOf(int? invoiceId, InvoiceStatus? status) => invoiceId is null ? KeyPayment.NotInvoiced : status switch
    {
        InvoiceStatus.Paid => KeyPayment.Paid,
        InvoiceStatus.Void => KeyPayment.Void,
        _ => KeyPayment.Unpaid
    };

    /// <summary>
    /// Whether the member may order a key now: they must have a paid (Active) membership for this season or a later one.
    /// New members order theirs on the join form.
    /// </summary>
    public static Task<bool> CanOrderAsync(ClubDbContext db, Member member, DateOnly today) =>
        db.Memberships.AnyAsync(x => x.MemberId == member.MemberId && x.Status == MembershipStatus.Active
            && x.Season.EndsOn >= MembershipYear.CurrentFrom(today));   // last year's still counts in January
}
