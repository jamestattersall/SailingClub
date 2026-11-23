using Microsoft.EntityFrameworkCore;
using SailingClub.Domain;
using SailingClub.Infrastructure;
namespace SailingClub.Api;

public static class AddressQueries
{
    public static string Format(string line1, string? line2, string? city, string? postcode) =>
        string.Join(", ", new[] { line1, line2, city, postcode }.Where(s => !string.IsNullOrWhiteSpace(s)));

    public static void Apply(Address a, AddressInput i)
    {
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        a.Line1 = i.Line1.Trim();
        a.Line2 = Clean(i.Line2);
        a.City = Clean(i.City);
        a.Postcode = Clean(i.Postcode)?.ToUpperInvariant();
    }

    public static async Task<AddressDto?> GetAsync(ClubDbContext db, int? id)
    {
        if (id is null) return null;
        var a = await db.Addresses.AsNoTracking().FirstOrDefaultAsync(x => x.AddressId == id);
        if (a is null) return null;
        var people = await db.Members.AsNoTracking().Where(m => m.AddressId == id)
            .OrderBy(m => m.LastName).ThenBy(m => m.FirstName)
            .Select(m => new AddressOccupant(m.MemberId, m.FirstName + " " + m.LastName, m.HouseholdId))
            .ToListAsync();
        return new(a.AddressId, a.Line1, a.Line2, a.City, a.Postcode, people);
    }

    /// <summary>Deletes addresses nobody lives at any more (after a move, or a member removed from an address).</summary>
    public static Task PruneAsync(ClubDbContext db) =>
        db.Addresses.Where(a => !a.Members.Any()).ExecuteDeleteAsync();
}
