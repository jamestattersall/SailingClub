using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api.Controllers;

/// <summary>
/// The office Donations page (Admin, Treasurer): every donation in a date range, with totals, and a CSV for the Gift Aid
/// claim. A paid donation is dated when it was paid (what HMRC asks for), an unpaid one when it was made. The range
/// defaults to the current tax year (6 April to 5 April).
/// </summary>
[ApiController, Route("api/donations"), Authorize(Roles = "Admin,Treasurer")]
public class DonationsController(ClubDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DonationReport>> List(DateOnly? from, DateOnly? to, DonationFilter show = DonationFilter.All)
    {
        var (start, end, error) = Range(from, to);
        if (error is not null) return Problem(error, statusCode: 400);
        var rows = await RowsAsync(start, end, show);
        var paid = rows.Where(r => r.Payment == KeyPayment.Paid).ToList();
        var giftAid = paid.Where(r => r.GiftAid).ToList();
        return new DonationReport(start, end, rows, rows.Where(r => r.Payment != KeyPayment.Void).Sum(r => r.Amount),
            paid.Sum(r => r.Amount), giftAid.Sum(r => r.Amount), giftAid.Sum(r => r.GiftAidAmount));
    }

    /// <summary>
    /// The same list as a CSV file. The first nine columns follow HMRC's Gift Aid schedule (Title to Amount), so the rows can be
    /// pasted into it; the rest are for the club's own records.
    /// </summary>
    [HttpGet("export")]
    public async Task<IActionResult> Export(DateOnly? from, DateOnly? to, DonationFilter show = DonationFilter.All)
    {
        var (start, end, error) = Range(from, to);
        if (error is not null) return Problem(error, statusCode: 400);
        var inv = CultureInfo.InvariantCulture;
        var csv = new StringBuilder();
        Line(csv, "Title", "First name or initial", "Last name", "House name or number", "Postcode", "Aggregated donations",
            "Sponsored event", "Donation date (DD/MM/YY)", "Amount", "Gift Aid", "Gift Aid value", "Member", "Member number",
            "Made on", "Status", "Invoice", "Gift Aid address");
        foreach (var r in await RowsAsync(start, end, show))
            Line(csv, "", r.GiftAidFirstName ?? "", r.GiftAidLastName ?? "", r.GiftAidHouse ?? "", r.GiftAidPostcode ?? "", "", "",
                r.Date.ToString("dd/MM/yy", inv), r.Amount.ToString("0.00", inv), r.GiftAid ? "Yes" : "No",
                r.GiftAid ? r.GiftAidAmount.ToString("0.00", inv) : "", r.Donor, r.MemberId.ToString(inv),
                r.MadeOn.ToString("yyyy-MM-dd", inv), StatusText(r.Payment), r.InvoiceId?.ToString(inv) ?? "", r.GiftAidAddress ?? "");

        var name = $"donations-{start:yyyy-MM-dd}-to-{end:yyyy-MM-dd}{(show == DonationFilter.GiftAid ? "-gift-aid" : "")}.csv";
        // With a byte order mark, so Excel reads accented names correctly.
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray(), "text/csv", name);
    }

    private static string StatusText(KeyPayment p) => p switch
    {
        KeyPayment.Paid => "Paid", KeyPayment.Void => "Cancelled", KeyPayment.NotInvoiced => "Not invoiced yet", _ => "Unpaid"
    };

    /// <summary>The range asked for; by default the tax year we are in (6 April to 5 April).</summary>
    private static (DateOnly From, DateOnly To, string? Error) Range(DateOnly? from, DateOnly? to)
    {
        var today = Joining.Today;
        var taxYearStart = new DateOnly(today < new DateOnly(today.Year, 4, 6) ? today.Year - 1 : today.Year, 4, 6);
        var start = from ?? taxYearStart;
        var end = to ?? taxYearStart.AddYears(1).AddDays(-1);
        return end < start ? (start, end, "The end date must be on or after the start date.") : (start, end, null);
    }

    private async Task<List<DonationRow>> RowsAsync(DateOnly from, DateOnly to, DonationFilter show)
    {
        // Narrowed in SQL by the earliest date a donation in range can have (it is made before it is paid), then by its date here.
        var found = await db.Donations.AsNoTracking().Where(d => d.MadeOn <= to)
            .Select(d => new
            {
                d.DonationId, d.MemberId, Donor = d.Member.FirstName + " " + d.Member.LastName, d.MadeOn, d.Amount, d.GiftAid,
                d.GiftAidFirstName, d.GiftAidLastName, d.GiftAidHouse, d.GiftAidAddress, d.GiftAidPostcode,
                InvoiceId = d.InvoiceLine == null ? (int?)null : d.InvoiceLine.InvoiceId,
                Invoice = db.Invoices.Where(i => d.InvoiceLine != null && i.InvoiceId == d.InvoiceLine.InvoiceId)
                    .Select(i => new { i.Status, PaidOn = i.Payments.Max(p => (DateOnly?)p.PaidOn) }).FirstOrDefault()
            }).ToListAsync();

        return found
            .Select(d =>
            {
                var payment = ClubKeys.PaymentOf(d.InvoiceId, d.Invoice?.Status);
                var paidOn = payment == KeyPayment.Paid ? d.Invoice?.PaidOn ?? d.MadeOn : (DateOnly?)null;   // paid by a discount: no payment
                return new DonationRow(d.DonationId, d.MemberId, d.Donor, d.MadeOn, paidOn, paidOn ?? d.MadeOn, d.Amount, d.GiftAid,
                    d.GiftAid ? Donations.GiftAidOn(d.Amount) : 0m, payment, d.InvoiceId, d.GiftAidFirstName, d.GiftAidLastName,
                    d.GiftAidHouse, d.GiftAidAddress, d.GiftAidPostcode);
            })
            .Where(r => r.Date >= from && r.Date <= to)
            .Where(r => show switch
            {
                DonationFilter.Paid => r.Payment == KeyPayment.Paid,
                DonationFilter.GiftAid => r.Payment == KeyPayment.Paid && r.GiftAid,
                _ => true
            })
            .OrderBy(r => r.Date).ThenBy(r => r.DonationId).ToList();
    }

    /// <summary>One CSV line. Values are quoted where needed, and any that a spreadsheet would run as a formula get a leading quote.</summary>
    private static void Line(StringBuilder csv, params string[] values)
    {
        csv.AppendJoin(',', values.Select(v =>
        {
            if (v.Length > 0 && "=+-@\t\r".Contains(v[0])) v = "'" + v;
            return v.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
        }));
        csv.Append("\r\n");
    }
}
