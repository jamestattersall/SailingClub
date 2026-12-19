using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

/// <summary>
/// Joining the club: checking an application, creating the member and issuing the joining invoice. Shared by the online
/// application (JoinController), staff signing someone up (SignupController) and the boat park manager's decisions (BoatPark).
/// </summary>
public static class Joining
{
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    public const string Closed = "Online sign-up is not open at the moment. Please contact the club.";

    /// <summary>Someone joining on 31 December belongs to the year that starts the next day; otherwise the year they are in.</summary>
    public static Task<Season?> SeasonAsync(ClubDbContext db) => BoatCharges.SeasonOnAsync(db, Today.AddDays(1));

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    /// <summary>Checks an application against the membership year, types and ages. Returns an error message, or null.</summary>
    public static async Task<(string? Error, int Status, Season? Season, MembershipType? Type)> CheckAsync(ClubDbContext db, JoinDetails input, DateOnly today)
    {
        var season = await SeasonAsync(db);
        if (season is null) return (Closed, 409, null, null);

        var type = await db.MembershipTypes.FirstOrDefaultAsync(t => t.MembershipTypeId == input.MembershipTypeId && t.IsActive);
        if (type is null) return ("Choose a membership type.", 400, null, null);
        if (type.HasAgeLimit)
        {
            if (input.DateOfBirth is not { } dob) return ($"A date of birth is needed for {type.Name} membership.", 400, null, null);
            if (!type.AgeFits(dob, season.StartsOn, today, input.InFullTimeEducation))
                return (type.FromStatePensionAge && type.MaxAge is null
                    ? $"{type.Name} membership is for people who have reached State Pension age. Choose another type."
                    : type.AllowsStudents && type.MaxAge is { } top
                        ? $"{type.Name} membership is for people aged {top} or under on {MembershipType.AgeDay(season.StartsOn):d MMMM yyyy}, or in full-time education. Tick \"In full-time education\" if that applies, or choose another type."
                        : $"{type.Name} membership does not fit that date of birth (ages count on {MembershipType.AgeDay(season.StartsOn):d MMMM yyyy}). Choose another type.", 400, null, null);
        }
        if (input.DateOfBirth is { } d && (d > today || d < today.AddYears(-120))) return ("Check the date of birth.", 400, null, null);
        return (null, 200, season, type);
    }

    /// <summary>Every boat has an available boat type. Returns an error message, or null.</summary>
    public static async Task<string?> CheckBoatTypesAsync(ClubDbContext db, IEnumerable<MyBoatInput> boats)
    {
        var ids = boats.Select(b => b.BoatTypeId).Distinct().ToList();
        var active = await db.BoatTypes.Where(t => ids.Contains(t.BoatTypeId) && t.IsActive).Select(t => t.BoatTypeId).ToListAsync();
        return ids.Any(id => !active.Contains(id)) ? "Choose an available boat type for each boat." : null;
    }

    /// <summary>A boat waiting for the boat park manager to allocate a space. Not saved.</summary>
    public static Boat RequestedBoat(Member owner, MyBoatInput b, DateOnly today) => new()
    {
        Owner = owner, Name = b.Name.Trim(), SailNumber = Clean(b.SailNumber), BoatClass = Clean(b.BoatClass), BoatTypeId = b.BoatTypeId,
        InsurerName = Clean(b.InsurerName), InsurancePolicyNumber = Clean(b.InsurancePolicyNumber), InsuranceExpiresOn = b.InsuranceExpiresOn,
        Status = BoatStatus.Requested, RequestedOn = today
    };

    /// <summary>
    /// The new member from an application, at a new address. A family membership makes them the lead of a new family, who
    /// pays for it; the rest of the family is added later. Not saved.
    /// </summary>
    public static Member NewMember(JoinDetails input, string email, string userId, MembershipType type, DateOnly today)
    {
        var member = new Member
        {
            FirstName = input.FirstName.Trim(), LastName = input.LastName.Trim(), Email = email, Phone = Clean(input.Phone),
            DateOfBirth = input.DateOfBirth, Gender = input.Gender, JoinedOn = today, Status = MemberStatus.Active, IdentityUserId = userId,
            InFullTimeEducation = input.InFullTimeEducation && type.AllowsStudents,
            EmergencyContactName = Clean(input.EmergencyContactName), EmergencyContactPhone = Clean(input.EmergencyContactPhone),
            Address = new Address
            {
                Line1 = input.AddressLine1.Trim(), Line2 = Clean(input.AddressLine2), City = input.City.Trim(),
                Postcode = input.Postcode.Trim().ToUpperInvariant()
            }
        };
        if (type.IsHousehold)
        {
            member.Household = new Household { Name = $"{member.LastName} family" };
            member.IsBillingContact = true;
        }
        return member;
    }

    /// <summary>
    /// Issues the joining invoice: the membership for the rest of the season (pro-rata from today), then the storage fee for
    /// each of the member's boats kept at the club and not yet charged this season. The membership goes on it, and so do any
    /// family members' memberships still waiting for this application: Pending, or Active when nothing is owed (fully
    /// discounted or free). Nothing is saved here.
    /// </summary>
    public static async Task<Invoice> IssueAsync(ClubDbContext db, Member member, Membership membership, MembershipType type, Season season, DateOnly today)
    {
        var (days, fee) = PricingRules.JoiningCharge(type.AnnualFee, today, season.EndsOn);
        var inv = CultureInfo.InvariantCulture;
        var description = days >= 365
            ? $"{type.Name} membership {season.Name}"
            : $"{type.Name} membership {season.Name}, joining {today.ToString("d MMM yyyy", inv)}: " +
              $"£{type.AnnualFee.ToString("0.00", inv)} ÷ 365 × {days} days to {season.EndsOn.ToString("d MMM yyyy", inv)}";
        var invoice = new Invoice
        {
            Member = member, SeasonId = season.SeasonId, IssuedOn = today, DueOn = today.AddDays(30),
            Status = InvoiceStatus.Issued, Lines = [new InvoiceLine { Description = description, Amount = fee }]
        };
        db.Invoices.Add(invoice);

        var isNew = db.Entry(member).State == EntityState.Added;
        if (!isNew)
        {
            // Filtered here rather than in SQL: a boat allocated a space in this same unit of work is Stored only in memory.
            var boats = await db.Boats.Where(b => b.OwnerMemberId == member.MemberId).OrderBy(b => b.Name).ToListAsync();
            foreach (var boat in boats.Where(b => b.Status == BoatStatus.Stored))
                await BoatCharges.ChargeAsync(db, boat, member, season, invoice);
        }

        await ClubKeys.AddWaitingDepositsAsync(db, member, invoice);   // a key ordered on the join form
        await Donations.AddWaitingAsync(db, member, invoice);         // a donation made on the join form

        var settled = invoice.Total <= 0;
        if (settled) invoice.Status = InvoiceStatus.Paid;
        var status = settled ? MembershipStatus.Active : MembershipStatus.Pending;
        membership.Invoice = invoice; membership.SeasonId = season.SeasonId; membership.Status = status;

        if (!isNew && member.HouseholdId is int familyId)
            foreach (var other in await db.Memberships.Where(x => x.Member.HouseholdId == familyId && x.MemberId != member.MemberId
                         && x.Status == MembershipStatus.AwaitingBoatSpace).ToListAsync())
            {
                other.Invoice = invoice; other.SeasonId = season.SeasonId; other.Status = status;
            }
        return invoice;
    }
}
