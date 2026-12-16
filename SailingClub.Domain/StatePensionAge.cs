namespace SailingClub.Domain;

/// <summary>
/// UK State Pension age, from a date of birth, under the law as it stands (Pensions Act 1995 Schedule 4 as amended by the
/// Pensions Acts 2007, 2011 and 2014; see gov.uk/state-pension-age). Used by membership types for retired people, whose lower
/// age limit is "has reached State Pension age" rather than a fixed age.
/// - Born before 6 April 1960: 66 or earlier. Everyone born then reached it by April 2026, so 66 is used (only "has reached it
///   yet?" matters, and the answer is always yes).
/// - Born 6 April 1960 to 5 March 1961: 66 plus 1 to 11 months, one more month for each month of birth.
/// - Born 6 March 1961 to 5 April 1977: 67.
/// - Born 6 April 1977 to 5 April 1978: a set date between 6 May 2044 and 6 March 2046.
/// - Born on or after 6 April 1978: 68.
/// If Parliament changes the timetable, change it here.
/// </summary>
public static class StatePensionAge
{
    // Pensions Act 2007 Schedule 3: born in the year from 6 April 1977, by month of birth (each band starts on the 6th).
    private static readonly DateOnly[] Band1977 =
    [
        new(2044, 5, 6), new(2044, 7, 6), new(2044, 9, 6), new(2044, 11, 6), new(2045, 1, 6), new(2045, 3, 6),
        new(2045, 5, 6), new(2045, 7, 6), new(2045, 9, 6), new(2045, 11, 6), new(2046, 1, 6), new(2046, 3, 6)
    ];

    /// <summary>The day someone born on <paramref name="dateOfBirth"/> reaches State Pension age.</summary>
    public static DateOnly ReachedOn(DateOnly dateOfBirth)
    {
        if (dateOfBirth < new DateOnly(1960, 4, 6)) return dateOfBirth.AddYears(66);
        if (dateOfBirth < new DateOnly(1961, 3, 6)) return dateOfBirth.AddYears(66).AddMonths(BandIndex(dateOfBirth, 1960) + 1);
        if (dateOfBirth < new DateOnly(1977, 4, 6)) return dateOfBirth.AddYears(67);
        if (dateOfBirth < new DateOnly(1978, 4, 6)) return Band1977[BandIndex(dateOfBirth, 1977)];
        return dateOfBirth.AddYears(68);
    }

    /// <summary>Whether someone born on <paramref name="dateOfBirth"/> has reached State Pension age by <paramref name="on"/>.</summary>
    public static bool HasReached(DateOnly dateOfBirth, DateOnly on) => ReachedOn(dateOfBirth) <= on;

    /// <summary>
    /// State Pension age as it is on <paramref name="today"/>: that of the youngest people who have reached it, in whole years
    /// and months. For example "66 years and 4 months" in December 2026, and "67" from 2028.
    /// </summary>
    public static string Describe(DateOnly today)
    {
        // The latest date of birth that has reached it by today (it is always between 65 and 69 years ago).
        var dob = today.AddYears(-65);
        while (!HasReached(dob, today)) dob = dob.AddDays(-1);
        var reached = ReachedOn(dob);
        var months = (reached.Year - dob.Year) * 12 + reached.Month - dob.Month;
        if (reached.Day < dob.Day && reached.Day != DateTime.DaysInMonth(reached.Year, reached.Month)) months--;
        var (years, rest) = (months / 12, months % 12);
        return rest == 0 ? $"{years}" : $"{years} years and {rest} month{(rest == 1 ? "" : "s")}";
    }

    /// <summary>Which month-band (0 to 11) a date of birth falls in, for bands running 6th to 5th from 6 April of <paramref name="year"/>.</summary>
    private static int BandIndex(DateOnly dob, int year)
    {
        var month = dob.Day >= 6 ? new DateOnly(dob.Year, dob.Month, 1) : new DateOnly(dob.Year, dob.Month, 1).AddMonths(-1);
        return (month.Year - year) * 12 + month.Month - 4;
    }
}
