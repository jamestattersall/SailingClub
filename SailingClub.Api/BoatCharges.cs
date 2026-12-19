using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>
/// Storage fees: every boat is charged its boat type's annual storage fee once per season, on an invoice line.
/// The BoatStorageCharge row remembers that, so renewals, new boats and sign-up never bill a boat twice.
/// </summary>
public static class BoatCharges
{
    public static string Describe(string boat, string type, string season) => $"Boat storage: {boat} ({type}) {season}";

    /// <summary>The season in force on a date. If seasons overlap, the one that ends first wins.</summary>
    public static Task<Season?> SeasonOnAsync(ClubDbContext db, DateOnly date) =>
        db.Seasons.Where(s => s.StartsOn <= date && s.EndsOn >= date).OrderBy(s => s.EndsOn).FirstOrDefaultAsync();

    /// <summary>The person invoiced for a member: the family's lead member, or the member themselves.</summary>
    public static async Task<Member> PayerAsync(ClubDbContext db, Member owner)
    {
        if (owner.HouseholdId is int familyId)
            return await db.Members.FirstOrDefaultAsync(m => m.HouseholdId == familyId && m.IsBillingContact) ?? owner;
        return owner;
    }

    /// <summary>
    /// Adds the storage fee for one boat and season, unless it is not kept at the club (a request still waiting, declined or
    /// removed), has no type, the type is free, or it was charged already.
    /// With <paramref name="into"/> the line goes on that (new) invoice; otherwise on the payer's open invoice for the
    /// season, or a new invoice. Nothing is saved here. Returns true when a charge was added.
    /// </summary>
    public static async Task<bool> ChargeAsync(ClubDbContext db, Boat boat, Member owner, Season season, Invoice? into = null)
    {
        if (boat.Status != BoatStatus.Stored) return false;
        if (boat.BoatTypeId is not int typeId) return false;
        var type = await db.BoatTypes.FindAsync(typeId);
        if (type is null || type.AnnualStorageFee <= 0) return false;
        if (db.Entry(boat).State != EntityState.Added && await db.BoatStorageCharges.AnyAsync(c => c.BoatId == boat.BoatId && c.SeasonId == season.SeasonId))
            return false;

        var invoice = into;
        if (invoice is null)
        {
            var payer = await PayerAsync(db, owner);
            invoice = await db.Invoices.Include(i => i.Lines).Include(i => i.Payments)
                .FirstOrDefaultAsync(i => i.MemberId == payer.MemberId && i.SeasonId == season.SeasonId
                    && (i.Status == InvoiceStatus.Issued || i.Status == InvoiceStatus.PartPaid));
            if (invoice is null)
            {
                var today = DateOnly.FromDateTime(DateTime.Today);
                invoice = new Invoice
                {
                    MemberId = payer.MemberId, SeasonId = season.SeasonId, IssuedOn = today,
                    DueOn = MembershipYear.PayBy(season.StartsOn) >= today ? MembershipYear.PayBy(season.StartsOn) : today.AddDays(30), Status = InvoiceStatus.Issued
                };
                db.Invoices.Add(invoice);
            }
        }
        var line = new InvoiceLine { Description = Describe(boat.Name, type.Name, season.Name), Amount = type.AnnualStorageFee };
        invoice.Lines.Add(line);
        db.BoatStorageCharges.Add(new BoatStorageCharge { Boat = boat, SeasonId = season.SeasonId, InvoiceLine = line });
        if (into is null) InvoiceRules.Refresh(invoice);
        return true;
    }
}
