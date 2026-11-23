namespace SailingClub.Domain;

/// <summary>
/// Pure rules for choosing a member's membership type for a new season. No database access, so it is easy to unit test.
/// 1. Keep last season's type if it still fits (age limits, household rules).
/// 2. Otherwise pick the best-fitting individual type: age-banded types (e.g. Junior) beat open ones, then the dearer one wins
///    (so a Junior turning 18 moves to Full rather than Social).
/// Household types are only ever kept from the previous season and only for people who belong to a household.
/// </summary>
public static class PricingRules
{
    public static int AgeOn(DateOnly dateOfBirth, DateOnly on)
    {
        var age = on.Year - dateOfBirth.Year;
        if (dateOfBirth.AddYears(age) > on) age--;
        return age;
    }

    public static MembershipType? Resolve(Member member, MembershipType? previous,
        IReadOnlyList<MembershipType> activeTypes, DateOnly seasonStart, bool inHousehold)
    {
        int? age = member.DateOfBirth is { } dob ? AgeOn(dob, seasonStart) : null;

        bool Fits(MembershipType t) =>
            t.IsActive
            && (!t.IsHousehold || inHousehold)
            && (age is null || ((t.MinAge is null || age >= t.MinAge) && (t.MaxAge is null || age <= t.MaxAge)));

        if (previous is not null && Fits(previous)) return previous;

        return activeTypes
            .Where(t => !t.IsHousehold && Fits(t))
            .Where(t => age is not null || (t.MinAge is null && t.MaxAge is null)) // unknown age: never guess a banded type
            .OrderByDescending(t => t.MinAge is not null || t.MaxAge is not null)
            .ThenByDescending(t => t.AnnualFee)
            .FirstOrDefault();
    }

    /// <summary>
    /// Fee for someone joining part-way through a membership year: annual fee / 365 x days left until the season ends
    /// (seasons end on 31 January). A full year or more is simply the annual fee.
    /// </summary>
    public static (int Days, decimal Amount) JoiningCharge(decimal annualFee, DateOnly joinedOn, DateOnly seasonEnd)
    {
        var days = Math.Max(0, seasonEnd.DayNumber - joinedOn.DayNumber);
        if (days >= 365) return (365, annualFee);
        return (days, decimal.Round(annualFee * days / 365m, 2, MidpointRounding.AwayFromZero));
    }
}
