using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

public record DiscountSelection(int BillToMemberId, int DiscountCategoryId);
public record RenewalRequest(List<DiscountSelection>? Discounts);
public record PlanLine(string Kind, string Name, string BillTo, int BillToMemberId, string TypeName, decimal Fee,
    decimal Storage, int BoatCount, int MemberCount, string? DiscountName, decimal Discount, decimal Net);
public record SkippedItem(string Name, string Reason);
public record RenewalPlan(int SeasonId, string SeasonName, List<PlanLine> Lines, List<SkippedItem> Skipped, decimal Total);
public record RenewalResult(int Invoices, int Memberships, decimal Total, List<SkippedItem> Skipped);

public class RenewalService(ClubDbContext db)
{
    private sealed record BoatBill(int BoatId, string Name, string TypeName, decimal Fee);
    private sealed record Draft(string Kind, string Name, List<Member> Members, MembershipType Type, Member BillTo)
    {
        /// <summary>Boats owned by the people on this invoice that have no storage charge for the season yet.</summary>
        public List<BoatBill> Boats { get; init; } = [];
        public decimal Storage => Boats.Sum(b => b.Fee);
        public decimal Base => Fee + Storage;
        /// <summary>
        /// Why the membership itself is free, or null when it is charged. Honorary members renew their own (individual)
        /// membership free, never a family's. Toddbrook members renew free, and so does a family whose billed lead is one.
        /// Boat storage is charged either way.
        /// </summary>
        public string? FreeBecause =>
            BillTo.IsToddbrook ? "Toddbrook" : Kind == "Individual" && BillTo.IsHonorary ? "honorary" : null;
        public decimal Fee => FreeBecause is null ? Type.AnnualFee : 0m;
        public string TypeLabel => FreeBecause is null ? Type.Name : $"{Type.Name} ({FreeBecause}: no fee)";
    }

    public async Task<RenewalPlan?> PreviewAsync(int seasonId, IReadOnlyList<DiscountSelection>? picks, CancellationToken ct)
    {
        var season = await db.Seasons.AsNoTracking().FirstOrDefaultAsync(s => s.SeasonId == seasonId, ct);
        if (season is null) return null;
        var (drafts, skipped) = await BuildAsync(season, ct);
        var chosen = await LoadPicksAsync(picks, ct);
        var lines = drafts.Select(d =>
        {
            var (category, amount) = DiscountFor(d, chosen);
            return new PlanLine(d.Kind, d.Name, Display(d.BillTo), d.BillTo.MemberId, d.TypeLabel, d.Fee,
                d.Storage, d.Boats.Count, d.Members.Count, category?.Name, amount, d.Base - amount);
        }).ToList();
        return new(season.SeasonId, season.Name, lines, skipped, lines.Sum(l => l.Net));
    }

    /// <summary>Creates memberships and one invoice per draft, all in a single SaveChanges (one transaction).</summary>
    public async Task<RenewalResult?> RunAsync(int seasonId, IReadOnlyList<DiscountSelection>? picks, CancellationToken ct)
    {
        var season = await db.Seasons.FirstOrDefaultAsync(s => s.SeasonId == seasonId, ct);
        if (season is null) return null;
        var (drafts, skipped) = await BuildAsync(season, ct);
        var chosen = await LoadPicksAsync(picks, ct);

        var today = DateOnly.FromDateTime(DateTime.Today);
        // Due by 31 January (in arrears after that, as the constitution says); a late run gives 30 days.
        var payBy = MembershipYear.PayBy(season.StartsOn);
        var due = payBy >= today ? payBy : today.AddDays(30);
        var total = 0m;

        foreach (var d in drafts)
        {
            var (category, discount) = DiscountFor(d, chosen);
            var net = d.Base - discount;
            total += net;

            var lines = new List<InvoiceLine>
            {
                new() { Description = $"{d.Type.Name} membership {season.Name}" + Notes(d), Amount = d.Fee }
            };
            var charges = new List<(BoatBill Boat, InvoiceLine Line)>();
            foreach (var boat in d.Boats)
            {
                var line = new InvoiceLine { Description = BoatCharges.Describe(boat.Name, boat.TypeName, season.Name), Amount = boat.Fee };
                lines.Add(line);
                charges.Add((boat, line));
            }
            if (category is not null) lines.Add(new() { Description = DiscountRules.Describe(category), Amount = -discount });

            // An invoice that owes nothing (fully discounted, or a free membership with no boats) is settled, and its
            // memberships start Active.
            var settled = net <= 0;
            var invoice = new Invoice
            {
                Member = d.BillTo, SeasonId = season.SeasonId, IssuedOn = today, DueOn = due,
                Status = settled ? InvoiceStatus.Paid : InvoiceStatus.Issued, Lines = lines
            };
            db.Invoices.Add(invoice);
            foreach (var (boat, line) in charges)
                db.BoatStorageCharges.Add(new BoatStorageCharge { BoatId = boat.BoatId, SeasonId = season.SeasonId, InvoiceLine = line });
            foreach (var m in d.Members)
                db.Memberships.Add(new Membership
                {
                    MemberId = m.MemberId, SeasonId = season.SeasonId, MembershipTypeId = d.Type.MembershipTypeId,
                    Status = settled ? MembershipStatus.Active : MembershipStatus.Pending, Invoice = invoice
                });
        }
        await db.SaveChangesAsync(ct);
        return new(drafts.Count, drafts.Sum(d => d.Members.Count), total, skipped);
    }

    private async Task<Dictionary<int, DiscountCategory>> LoadPicksAsync(IReadOnlyList<DiscountSelection>? picks, CancellationToken ct)
    {
        if (picks is null || picks.Count == 0) return [];
        var ids = picks.Select(p => p.DiscountCategoryId).Distinct().ToList();
        var categories = await db.DiscountCategories.AsNoTracking()
            .Where(c => ids.Contains(c.DiscountCategoryId) && c.IsActive).ToDictionaryAsync(c => c.DiscountCategoryId, ct);
        return picks.Where(p => categories.ContainsKey(p.DiscountCategoryId))
            .GroupBy(p => p.BillToMemberId).ToDictionary(g => g.Key, g => categories[g.Last().DiscountCategoryId]);
    }

    private static (DiscountCategory? Category, decimal Amount) DiscountFor(Draft d, Dictionary<int, DiscountCategory> chosen)
    {
        if (!chosen.TryGetValue(d.BillTo.MemberId, out var category)) return (null, 0m);
        var amount = DiscountRules.Compute(category, d.Base);
        return amount > 0 ? (category, amount) : (null, 0m);
    }

    private async Task<(List<Draft> Drafts, List<SkippedItem> Skipped)> BuildAsync(Season season, CancellationToken ct)
    {
        var types = await db.MembershipTypes.AsNoTracking().ToListAsync(ct);
        var byId = types.ToDictionary(t => t.MembershipTypeId);
        var active = types.Where(t => t.IsActive).ToList();

        // Active members with no membership yet for this season. People whose application is still waiting for a boat space
        // have not joined yet, so they are left out.
        var members = await db.Members.Include(m => m.Household).Include(m => m.Memberships).ThenInclude(x => x.Season)
            .Where(m => m.Status == MemberStatus.Active && !m.Memberships.Any(x => x.SeasonId == season.SeasonId)
                && !m.Memberships.Any(x => x.Status == MembershipStatus.AwaitingBoatSpace))
            .ToListAsync(ct);

        // Families that already hold a family membership this season (a previous partial run or hand entry).
        var held = (await db.Memberships
            .Where(x => x.SeasonId == season.SeasonId && x.MembershipType.IsHousehold && x.Member.HouseholdId != null)
            .Select(x => x.Member.HouseholdId!.Value).Distinct().ToListAsync(ct)).ToHashSet();

        var skipped = new List<SkippedItem>();
        var resolved = new List<(Member M, MembershipType T)>();
        foreach (var m in members)
        {
            var prevId = m.Memberships.Where(x => x.Season.StartsOn < season.StartsOn)
                .OrderByDescending(x => x.Season.StartsOn).Select(x => (int?)x.MembershipTypeId).FirstOrDefault();
            var prev = prevId is null ? null : byId[prevId.Value];
            var type = PricingRules.Resolve(m, prev, active, season.StartsOn, m.HouseholdId is not null);
            if (type is null) skipped.Add(new(Display(m), "No membership type fits. Check their date of birth and the membership types."));
            else resolved.Add((m, type));
        }

        var drafts = new List<Draft>();

        // Family memberships: one invoice per family, billed to the lead member.
        foreach (var g in resolved.Where(r => r.T.IsHousehold).GroupBy(r => new { H = r.M.HouseholdId!.Value, T = r.T.MembershipTypeId }))
        {
            var first = g.First();
            var family = first.M.Household!;
            if (held.Contains(g.Key.H))
            {
                skipped.Add(new(family.Name, $"Already has a {first.T.Name} membership this season. Add the remaining people by hand."));
                continue;
            }
            var people = g.Select(x => x.M).ToList();
            var billTo = people.OrderByDescending(p => p.IsBillingContact).ThenBy(p => p.DateOfBirth ?? DateOnly.MaxValue).First();
            drafts.Add(new("Family", family.Name, people, first.T, billTo));
        }

        foreach (var r in resolved.Where(r => !r.T.IsHousehold))
            drafts.Add(new("Individual", Display(r.M), [r.M], r.T, r.M));

        // Storage fees: each boat kept at the club by someone on an invoice that is not yet charged for this season, by its
        // boat type's fee. Removed boats, and requests the boat park manager has not allocated, are not charged.
        var ownerIds = drafts.SelectMany(d => d.Members.Select(m => m.MemberId)).ToList();
        var boats = await db.Boats.AsNoTracking()
            .Where(b => ownerIds.Contains(b.OwnerMemberId) && b.Status == BoatStatus.Stored && b.BoatType != null && b.BoatType.AnnualStorageFee > 0
                && !db.BoatStorageCharges.Any(c => c.BoatId == b.BoatId && c.SeasonId == season.SeasonId))
            .OrderBy(b => b.Name)
            .Select(b => new { b.BoatId, b.OwnerMemberId, b.Name, TypeName = b.BoatType!.Name, Fee = b.BoatType.AnnualStorageFee })
            .ToListAsync(ct);
        drafts = drafts.Select(d => d with
        {
            Boats = boats.Where(b => d.Members.Any(m => m.MemberId == b.OwnerMemberId))
                .Select(b => new BoatBill(b.BoatId, b.Name, b.TypeName, b.Fee)).ToList()
        }).ToList();

        return (drafts.OrderBy(d => d.Name).ToList(), skipped);
    }

    // "(3 members)", "(honorary: no fee)", "(3 members; Toddbrook: no fee)" or nothing.
    private static string Notes(Draft d)
    {
        string?[] notes = [d.Kind == "Family" ? $"{d.Members.Count} members" : null, d.FreeBecause is { } why ? $"{why}: no fee" : null];
        var text = string.Join("; ", notes.OfType<string>());
        return text == "" ? "" : $" ({text})";
    }

    private static string Display(Member m) => $"{m.LastName}, {m.FirstName}";
}
