namespace SailingClub.Domain;

/// <summary>How a boat's insurance stands on a given day.</summary>
public enum InsuranceState { Ok, ExpiresSoon, Expired, NotRecorded }

public static class InsuranceRules
{
    /// <summary>
    /// Expired once the expiry date has passed; ExpiresSoon when it falls within a month from today (today included);
    /// NotRecorded when there is no expiry date.
    /// </summary>
    public static InsuranceState State(DateOnly? expiresOn, DateOnly today) => expiresOn switch
    {
        null => InsuranceState.NotRecorded,
        { } d when d < today => InsuranceState.Expired,
        { } d when d <= today.AddMonths(1) => InsuranceState.ExpiresSoon,
        _ => InsuranceState.Ok
    };
}
