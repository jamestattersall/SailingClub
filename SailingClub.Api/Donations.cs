using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>
/// Donations to the club. A member gives one on the join form (it goes on the joining invoice) or from My details at any
/// time (its own invoice). Either way it is billed to the donor themselves, never to the family's lead member: a Gift Aid
/// declaration only covers the donor's own money. Discounts never reduce a donation.
/// </summary>
public static class Donations
{
    public const decimal Min = 1m, Max = 10000m;
    public const string AmountMessage = "Enter a donation between £1 and £10,000.";
    public const string NeedsAddress = "Gift Aid needs your home address. Please ask the membership secretary to add it, or donate without Gift Aid.";

    public static string Describe(Donation d) => d.GiftAid ? "Donation to the club (Gift Aid declared)" : "Donation to the club";

    /// <summary>
    /// A new donation. With Gift Aid, the donor's name and address are copied onto it as they are now (the address must be
    /// loaded or new). Returns null and an error when Gift Aid is asked for and there is no address. Not saved.
    /// </summary>
    public static (Donation? Donation, string? Error) Make(ClubDbContext db, Member donor, decimal amount, bool giftAid, DateOnly today)
    {
        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount < Min || amount > Max) return (null, AmountMessage);
        var donation = new Donation { Member = donor, Amount = amount, MadeOn = today, GiftAid = giftAid };
        if (giftAid)
        {
            var a = donor.Address;
            if (a is null || string.IsNullOrWhiteSpace(a.Line1) || string.IsNullOrWhiteSpace(a.Postcode)) return (null, NeedsAddress);
            donation.GiftAidFirstName = donor.FirstName.Trim();
            donation.GiftAidLastName = donor.LastName.Trim();
            donation.GiftAidHouse = HouseOf(a.Line1!);
            donation.GiftAidAddress = string.Join(", ", new[] { a.Line1, a.Line2, a.City }.Where(s => !string.IsNullOrWhiteSpace(s)));
            donation.GiftAidPostcode = a.Postcode!.Trim().ToUpperInvariant();
        }
        db.Donations.Add(donation);
        return (donation, null);
    }

    /// <summary>
    /// Puts each of the member's donations still waiting for an invoice (made on the join form) on the invoice. Covers
    /// donations added in this same unit of work. Nothing is saved here.
    /// </summary>
    public static async Task AddWaitingAsync(ClubDbContext db, Member member, Invoice invoice)
    {
        if (db.Entry(member).State != EntityState.Added)
            await db.Donations.Where(d => d.MemberId == member.MemberId && d.InvoiceLineId == null).LoadAsync();
        foreach (var donation in db.Donations.Local.Where(d => d.Member == member && d.InvoiceLine == null && d.InvoiceLineId == null))
        {
            var line = new InvoiceLine { Description = Describe(donation), Amount = donation.Amount };
            invoice.Lines.Add(line);
            donation.InvoiceLine = line;
        }
    }

    /// <summary>"12 High Street" gives "12", "12a Mill Lane" gives "12a"; "Rose Cottage, Mill Lane" stays whole.</summary>
    public static string HouseOf(string line1)
    {
        var m = Regex.Match(line1.Trim(), @"^(\d+[A-Za-z]?)\b");
        return m.Success ? m.Groups[1].Value : line1.Trim();
    }

    /// <summary>What Gift Aid adds to a donation: 25p for every £1 (basic rate tax).</summary>
    public static decimal GiftAidOn(decimal amount) => Math.Round(amount * 0.25m, 2, MidpointRounding.AwayFromZero);

    /// <summary>How much of the invoice is donations, which discounts never reduce.</summary>
    public static async Task<decimal> OnInvoiceAsync(ClubDbContext db, Invoice invoice)
    {
        var lineIds = invoice.Lines.Select(l => l.InvoiceLineId).ToList();
        return await db.Donations.Where(d => d.InvoiceLineId != null && lineIds.Contains(d.InvoiceLineId.Value)).SumAsync(d => (decimal?)d.Amount) ?? 0m;
    }
}
