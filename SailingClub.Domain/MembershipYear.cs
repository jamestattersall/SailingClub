namespace SailingClub.Domain;

/// <summary>
/// The membership year, as the constitution sets it: 1 January to 31 December. Subscriptions are due on 1 January, and a
/// member is only in arrears after 31 January, so last year's membership still counts until then (the grace month).
/// </summary>
public static class MembershipYear
{
    /// <summary>The membership year <paramref name="year"/>: 1 January to 31 December, named by the year, e.g. "2027".</summary>
    public static (DateOnly StartsOn, DateOnly EndsOn, string Name) For(int year) => (new(year, 1, 1), new(year, 12, 31), year.ToString());

    /// <summary>Membership years end on 31 December.</summary>
    public static bool IsYearEnd(DateOnly d) => d.Month == 12 && d.Day == 31;

    /// <summary>The last day to pay for the year starting <paramref name="seasonStart"/> before being in arrears: 31 January.</summary>
    public static DateOnly PayBy(DateOnly seasonStart) => seasonStart.AddMonths(1).AddDays(-1);

    /// <summary>
    /// Memberships whose year ended on or after this day still count as current today: a year that ended on 31 December
    /// counts until 31 January (the grace month). Use as <c>x.Season.EndsOn &gt;= MembershipYear.CurrentFrom(today)</c>.
    /// </summary>
    public static DateOnly CurrentFrom(DateOnly today) => today.AddMonths(-1);
}
