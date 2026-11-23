namespace SailingClub.Domain;

/// <summary>Pure discount arithmetic, kept free of the database so it can be unit tested.</summary>
public static class DiscountRules
{
    /// <summary>The amount taken off a base amount. Never more than the base, never negative.</summary>
    public static decimal Compute(DiscountCategory discount, decimal baseAmount)
    {
        if (baseAmount <= 0) return 0m;
        var raw = discount.Kind == DiscountKind.Percent
            ? Math.Round(baseAmount * discount.Amount / 100m, 2, MidpointRounding.AwayFromZero)
            : discount.Amount;
        return Math.Min(raw, baseAmount);
    }

    public static string Describe(DiscountCategory discount) => $"Discount: {discount.Name}";
}
